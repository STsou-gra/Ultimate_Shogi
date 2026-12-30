using System.Collections.Generic;

// 通常魔法「落とし穴」「カウンター」と必殺魔法「ファランクス」の決まりのうち、数と形だけのもの（討伐任務・通常対局の今の決まり）。
// GameObject に依存しないので、本編（GameSystem・BossEngine）と盤面のスナップショット（BoardSimulator・SnapshotRules）の両方が使う。
// 効くのは GameModeDef.UsesBattleMagicRules の対局だけ。以前の通常対局（VersusOld）と Prototype の棋譜の再生は、前の決まりのまま進む

// 落とし穴：指定したマスに印をつけ、踏み入れた駒が落ちて消える（倒された駒からのエナジーはなし）。
// 巨大な駒（巨人・ボスの駒）と討伐任務のボスは消えず、1 ダメージを受けてしばらく動けない。翼状態・宙に浮いている相手には効かない
public static class PitfallRules
{
    public const int Damage = 1;
    public const float StuckSec = 10f;  // 動けない秒数（合戦将棋型）
    public const int StuckTurns = 5;    // 動けないターン数（本将棋型）
    public const string StuckText = "落とし穴";
}

// カウンター：しばらくの間、攻撃を無効化し、攻撃してきた相手に 1.5 倍のダメージ（切り上げ）で反撃する。
// 遠距離・範囲の攻撃は無効化するだけで、反撃しない。炎上マスと落とし穴は攻撃ではないので、ふつうに受ける
public static class CounterRules
{
    public const float Sec = 3f;        // 続く秒数（合戦将棋型）
    public const int Turns = 1;         // 続くターン数（本将棋型。使ったあと、相手の手番が終わるまで）
    public const float DamageRate = 1.5f;
    public const int BaseDamage = 1;    // 倍率をかける前のダメージ（王将の攻撃と同じ）
    public static int Damage => (int)System.Math.Ceiling(BaseDamage * DamageRate); // 1.5 → 2

    // ボス・手下の攻撃のうち、反撃できないもの（遠くから撃つ・使った者が近くにいない範囲攻撃）
    static readonly HashSet<string> Ranged = new HashSet<string>
    {
        BossAttacks.BurnId, BossAttacks.BlastId, "bow", "hiryuBreath", "moonBits", "moonLaser", "moonRay", "moonFire", "moonIce", "moonBolt", "skyBow",
        MinionRules.GunshotAttackId,
        MoonRules.OuterBit, MoonRules.Bomb, MoonRules.UnitSnipe, MoonRules.KingBit, MoonRules.Spawn,
        SkyRules.AngelBow, SkyRules.UnitSnipe, SkyRules.CherubShot, SkyRules.Spawn,
    };

    // byMinion：手下の攻撃か（小赤鬼の攻撃は、ボスの「小赤鬼号令」と同じ Id。号令そのものには反撃しない）
    public static bool CanStrikeBack(string attack, bool byMinion)
    {
        if (string.IsNullOrEmpty(attack) || Ranged.Contains(attack)) return false;
        return byMinion || attack != MinionRules.AttackId;
    }
}

// ファランクス：盾状態の王将にだけかけられ、盾が割れると終わる。
//  合戦将棋型：攻撃が、進む向きの 3 マス（剣と同じ形。斜めは角を囲む 3 マス）に当たり、ダメージ 2 倍・攻撃の間隔が半分
//  本将棋型　：手番の終わりに、相手の王将（いなければボス → 近い敵）へ 1 マス進み、その向きの 3 マスを攻撃する。ダメージ 2 倍
public static class PhalanxRules
{
    public const int DamageRate = 2;
    public const int IntervalDivisor = 2;

    // (x, y) の駒が向き (dx, dy) へ攻撃する 3 マス（盤の中だけ）
    public static List<MatchSquare> Squares(PlayerType owner, int x, int y, int dx, int dy)
    {
        int orient = PieceRules.SwordOrientOf(owner, System.Math.Sign(dx), System.Math.Sign(dy));
        if (orient < 0) return new List<MatchSquare>();
        return PieceRules.SwordSquares(owner, x, y, orient).FindAll(c => c.IsOnBoard);
    }

    // マス cells のうち、(x, y) からいちばん近いもの（縦横斜めの歩数 → 縦横の歩数の和 → 段 → 筋の順に比べる。なければ null）
    public static MatchSquare? Nearest(int x, int y, List<MatchSquare> cells)
    {
        MatchSquare? best = null;
        int bestKey = int.MaxValue;
        foreach (MatchSquare c in cells)
        {
            int ax = System.Math.Abs(c.x - x), ay = System.Math.Abs(c.y - y);
            int key = (System.Math.Max(ax, ay) * 100 + ax + ay) * 100 + c.x * BoardCells.Size + c.y;
            if (key >= bestKey) continue;
            bestKey = key;
            best = c;
        }
        return best;
    }

    public enum Way
    {
        Open,    // 進める
        Closed,  // 入れない（盤の外・自分の駒・壁・炎上など）
        Enemy,   // 敵がいる（進まずに攻撃する）
    }

    // 目標 goal へ 1 マス進む先：まっすぐ向かうマス → 縦だけ → 横だけの順に、進めるマス。
    // もう隣にいる・まっすぐ向かうマスに敵がいるなら、進まない（null）
    public static MatchSquare? StepToward(int x, int y, MatchSquare goal, System.Func<MatchSquare, Way> look)
    {
        int dx = System.Math.Sign(goal.x - x), dy = System.Math.Sign(goal.y - y);
        if (System.Math.Max(System.Math.Abs(goal.x - x), System.Math.Abs(goal.y - y)) <= 1) return null;
        List<MatchSquare> ways = new List<MatchSquare> { new MatchSquare(x + dx, y + dy) };
        if (dx != 0 && dy != 0)
        {
            ways.Add(new MatchSquare(x + dx, y));
            ways.Add(new MatchSquare(x, y + dy));
        }
        for (int i = 0; i < ways.Count; i++)
        {
            if (!ways[i].IsOnBoard) continue;
            Way w = look(ways[i]);
            if (w == Way.Open) return ways[i];
            if (w == Way.Enemy && i == 0) return null;
        }
        return null;
    }
}

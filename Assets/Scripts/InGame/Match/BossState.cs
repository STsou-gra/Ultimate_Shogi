using System.Collections.Generic;

// ボス・討伐任務の状態（Prototype の src/core/boss/state.js の state.boss・state.raid、minions.js の駒の minion）。
// プレーンなクラスで、JsonUtility でそのまま JSON にできる（BoardSnapshot・MatchSnapshot がそのまま持つ）。
// ボスは駒ではない：盤の駒の配列には入れず、Covers(x, y) で引く。
//
// 座標は GamePiece と同じ（x = 段、y = 筋）。ボスは (x, y) を「段・筋のいちばん小さいマス」として、段の方向に h・筋の方向に w マスを占める。
// 向き facingX・facingY は上下左右の単位ベクトル（段・筋）。開始時はプレイヤー側（段が小さくなる向き：facingX = -1）。
// JsonUtility は null を書けないので、「なし」は active = false・""・has〜 = false で表す

// 照準（弓・軍銃兵など、プレイヤーの駒を 1 枚選んで追う攻撃。Prototype の src/core/boss/aim.js の { target, cell, locked }）。
// JsonUtility でそのまま JSON にできるよう、「なし」は active = false・target = 0・hasCell = false で表す
[System.Serializable]
public struct AimData
{
    public bool active;      // 照準を持つか
    public int target;       // 追っている駒の番号（駒の serial。いなければ 0）
    public bool hasCell;     // 照準のマスがあるか（選べる駒がなければ false）
    public int x;            // 照準のマス（撃つマス）
    public int y;
    public bool locked;      // 固まったか（撃つ LockSecBefore 秒前から。固まったら照準のマスは動かない）

    public MatchSquare Cell => hasCell ? new MatchSquare(x, y) : MatchSquare.None;

    public override string ToString()
    {
        if (!active) return "なし";
        return $"#{target} {(hasCell ? $"({x}, {y})" : "(なし)")}{(locked ? " 固定" : "")}";
    }
}

// 炎の息が当たった駒（BossAiState.breathHits）
[System.Serializable]
public struct BreathHit
{
    public int serial;   // 駒の番号
    public int until;    // この対局の時間（tick）になるまで、同じ駒には当たらない
}

// ボスの AI の状態機械（BossEngine が進める。Prototype の state.boss.ai）
[System.Serializable]
public class BossAiState
{
    public const string Cooldown = "cooldown";    // 行動ペース（次の攻撃を選ぶまで）
    public const string Telegraph = "telegraph";  // 予告（範囲が赤く光る）
    public const string Acting = "acting";        // 続く行動（暴れ回り）
    public const string Resting = "resting";      // 続く行動のあとの休憩
    public const string Stunned = "stunned";      // 気絶（空を落ちてきた隕石が当たって体勢を崩した。何もしない）

    public string phase = Cooldown;
    public int until;                              // このフェーズが終わる対局の時間（tick）
    public string attack = "";                     // 予告中・行動中の攻撃（BossAttacks の Id。なければ ""）
    public bool hasCells;                          // 予告の範囲があるか（暴れ回りは範囲を出さない）
    public List<MatchSquare> cells = new List<MatchSquare>();   // 予告の範囲（予告を始めた時点で確定する）
    public string last = "";                       // 前回の攻撃（2 回続けない攻撃の判定。なければ ""）

    // 続く行動の途中のデータ（暴れ回り：次の 1 歩。Prototype の ai.data = { nextAt, next }）
    public bool hasData;
    public int nextAt = -1;                        // 次の 1 歩の時刻（最後の 1 歩のあとは -1）
    public bool hasNext;                           // 次の 1 歩の行き先があるか（行ける方向がなければ false）
    public MatchSquare next = MatchSquare.None;    // 次の 1 歩のあとのボスの位置（x, y）

    // 炎の息：最近当たった駒と、次に当たるようになる時刻（同じ駒には BossAttacks.BreathHitSec 秒に 1 回だけ当たる）
    public List<BreathHit> breathHits = new List<BreathHit>();

    // 予告中の照準（弓。Prototype の ai.data.aim。なければ aim.active = false）。固まったかは aim.locked（Prototype の ai.data.locked と同じ時に立つ）
    public AimData aim;

    public BossAiState Clone()
    {
        BossAiState c = (BossAiState)MemberwiseClone();
        c.cells = new List<MatchSquare>(cells);
        c.breathHits = breathHits != null ? new List<BreathHit>(breathHits) : new List<BreathHit>();
        return c;
    }
}

[System.Serializable]
public class BossState
{
    public bool active;        // ボスがいるか（討伐任務の対局だけ true）
    public string id = "";     // BossDefs の Id
    public int x;              // 占めるマスのうち、段のいちばん小さいマス
    public int y;              // 占めるマスのうち、筋のいちばん小さいマス
    public int w = 3;          // 幅（筋の方向）
    public int h = 3;          // 奥行き（段の方向）
    public int hp;
    public int maxHp;
    public int facingX = -1;   // 向き（段の方向。-1 = プレイヤー側）
    public int facingY;        // 向き（筋の方向）
    public BossAiState ai = new BossAiState();
    // 眠っている（要塞の第 1〜4 階層：盤にいない。どのマスも占めず、AI も動かず、ダメージも受けない。第 5 階層で目を覚ます）
    public bool dormant;
    // 空の始まる段（BossDef.SkyFromX。空のない盤は BoardCells.Size）。翼状態でない駒は、この段から先に入れない
    public int skyFrom = BoardCells.Size;

    // 月面要塞だけの状態（ビット・予告・氷漬けのマスなど。Match/MoonFortressEngine.cs）。ほかのボスでは使わない
    public MoonState moon = new MoonState();

    // (px, py) が空のマスか（ボスがいる対局だけ。盤の外は false）。月面要塞の第 3 階層は、回る床と中央の床のほかはすべて空
    public bool IsSky(int px, int py) => active && (px >= skyFrom || (moon != null && moon.sky && !moon.IsFloor(px, py))) && BoardCells.InBounds(px, py);

    // (px, py) が氷漬けのマスか（月面要塞の番人の氷）
    public bool IsIced(int px, int py) => active && moon != null && moon.IsIced(px, py);

    // 駒も壁も落とし穴も置けないマスか（月面要塞の、床の外の空洞と氷漬けのマス。飛竜の空は、これまでどおり別に見る）
    public bool NoPlace(int px, int py) => active && moon != null && (moon.IsIced(px, py) || (moon.sky && !moon.IsFloor(px, py)));

    public bool IsAlive => active && !dormant && (hp > 0 || AnyOtherAlive());

    // (px, py) がボスのマスか（倒れたボス・飛び立っている番人はどのマスも占めない。Prototype の bossAt）。巨天使はどの体のマスでも true
    public bool Covers(int px, int py) => BodyIndexAt(px, py) != NoBody;

    // (px, py) が、いまの体（x, y）のマスか（ほかの体は数えない）
    public bool CoversOwn(int px, int py) => active && hp > 0 && !dormant && !(moon != null && moon.airborne) && CoversAt(x, y, px, py);

    // ------------------------------------------------------------
    //  天空要塞の第 3 階層：巨天使 4 体。盤の上のボスはこの BossState 1 つなので、いまの体のほかは MoonState.bodies に入れておき、
    //  動かす・当てる体を入れ替えて（BossEngine.AsBody）、ほかのボスと同じ処理を使う。
    //  体の番号は 1 から（MoonState.bodyNo がいまの体の番号。1 体だけのボスは 0）。体の添字は、いまの体が MainBody・ほかは bodies の添字
    // ------------------------------------------------------------

    public const int MainBody = -1, NoBody = -2;
    [System.NonSerialized] public int bodyDepth; // 入れ替えの途中の深さ（0 なら、途中ではない）

    int OtherBodies => moon != null && moon.bodies != null ? moon.bodies.Count : 0;

    bool AnyOtherAlive()
    {
        for (int i = 0; i < OtherBodies; i++) if (moon.bodies[i].hp > 0) return true;
        return false;
    }

    // (px, py) にいる体の添字（いなければ NoBody）
    public int BodyIndexAt(int px, int py)
    {
        if (CoversOwn(px, py)) return MainBody;
        if (!active || dormant) return NoBody;
        for (int i = 0; i < OtherBodies; i++)
        {
            SkyBody o = moon.bodies[i];
            if (o.hp > 0 && CoversAt(o.x, o.y, px, py)) return i;
        }
        return NoBody;
    }

    // (px, py) に、いまの体のほかの体がいるか
    public bool CoversOther(int px, int py)
    {
        for (int i = 0; i < OtherBodies; i++) if (moon.bodies[i].hp > 0 && CoversAt(moon.bodies[i].x, moon.bodies[i].y, px, py)) return true;
        return false;
    }

    // (px, py) にいる体の番号（いなければ -1）
    public int BodyNoAt(int px, int py)
    {
        int i = BodyIndexAt(px, py);
        return i == NoBody ? -1 : i == MainBody ? (moon != null ? moon.bodyNo : 0) : moon.bodies[i].no;
    }

    // no 番の体の添字（いなければ NoBody）
    public int IndexOfBody(int no)
    {
        if (moon == null || moon.bodyNo == no) return MainBody;
        for (int i = 0; i < OtherBodies; i++) if (moon.bodies[i].no == no) return i;
        return NoBody;
    }

    // いまの体と bodies[i] を入れ替える（もう一度呼ぶと元に戻る）
    public void SwapBody(int i)
    {
        SkyBody o = moon.bodies[i];
        moon.bodies[i] = new SkyBody { no = moon.bodyNo, x = x, y = y, hp = hp, facingX = facingX, facingY = facingY, ai = ai, forced = moon.forced, roamNext = moon.roamNext, count = moon.count };
        moon.bodyNo = o.no;
        x = o.x;
        y = o.y;
        hp = o.hp;
        facingX = o.facingX;
        facingY = o.facingY;
        ai = o.ai;
        moon.forced = o.forced;
        moon.roamNext = o.roamNext;
        moon.count = o.count;
    }

    // いまの体が倒れていて、ほかの体が残っていれば、残っている体に替える（入れ替えの途中では呼ばない）
    public void SettleBody()
    {
        if (hp > 0) return;
        for (int i = 0; i < OtherBodies; i++)
        {
            if (moon.bodies[i].hp <= 0) continue;
            SwapBody(i);
            return;
        }
    }

    // no 番の体だけを見る BossState（表示用。いなければ、眠っているボスとして返す）
    public BossState ViewOf(int no)
    {
        int i = IndexOfBody(no);
        if (i == MainBody) return this;
        BossState v = (BossState)MemberwiseClone();
        if (i == NoBody)
        {
            v.hp = 0;
            v.dormant = true;
            v.ai = new BossAiState();
            return v;
        }
        SkyBody o = moon.bodies[i];
        v.x = o.x;
        v.y = o.y;
        v.hp = o.hp;
        v.facingX = o.facingX;
        v.facingY = o.facingY;
        v.ai = o.ai;
        return v;
    }

    // 残っている体の数・HP の合計・始めの HP の合計（1 体だけのボスは、そのボスの値）
    public int BodiesAlive
    {
        get
        {
            int n = hp > 0 ? 1 : 0;
            for (int i = 0; i < OtherBodies; i++) if (moon.bodies[i].hp > 0) n++;
            return n;
        }
    }

    public int TotalHp
    {
        get
        {
            int sum = hp;
            for (int i = 0; i < OtherBodies; i++) sum += moon.bodies[i].hp;
            return sum;
        }
    }

    public int TotalMaxHp => moon != null && moon.bodyNo > 0 ? maxHp * moon.bodyMax : maxHp;

    // (px, py) からいちばん近い体までの距離（8 方向に何マスか。体のマスなら 0）
    public int DistanceTo(int px, int py)
    {
        int best = DistanceTo(x, y, px, py);
        for (int i = 0; i < OtherBodies; i++) if (moon.bodies[i].hp > 0) best = System.Math.Min(best, DistanceTo(moon.bodies[i].x, moon.bodies[i].y, px, py));
        return best;
    }

    int DistanceTo(int bx, int by, int px, int py)
    {
        int dx = System.Math.Max(0, System.Math.Max(bx - px, px - (bx + h - 1))), dy = System.Math.Max(0, System.Math.Max(by - py, py - (by + w - 1)));
        return System.Math.Max(dx, dy);
    }

    // 月面要塞の状態の文字列（ハッシュ・比較用。月面要塞でなければ空）
    public string MoonKey() => active && moon != null && Def != null && Def.IsMoon ? moon.Key() : "";

    // JSON にない項目（月面要塞ができる前の局面）を初期値で埋める
    public void FillMissing()
    {
        if (moon == null) moon = new MoonState();
        moon = moon.Clone(); // 中のリストが null なら空のリストになる
        if (moon.forced == null) moon.forced = "";
    }

    // ボスが (bx, by) にいるとしたら (px, py) を占めるか
    public bool CoversAt(int bx, int by, int px, int py)
    {
        return px >= bx && px < bx + h && py >= by && py < by + w;
    }

    public BossDef Def => BossDefs.ById(id);

    public BossState Clone()
    {
        BossState c = (BossState)MemberwiseClone();
        c.ai = ai != null ? ai.Clone() : new BossAiState();
        c.moon = moon != null ? moon.Clone() : new MoonState();
        return c;
    }

    // ボスの定義からボスの状態を作る（Prototype の createBoss）
    public static BossState Create(BossDef def)
    {
        BossState b = new BossState
        {
            active = true, id = def.Id, x = def.StartX, y = def.StartY, w = def.W, h = def.H,
            hp = def.Hp, maxHp = def.Hp, facingX = -1, facingY = 0, skyFrom = def.SkyFromX,
        };
        b.ai.until = MatchPolicy.SecToTicks(def.CooldownSec);
        return b;
    }
}

// 討伐任務の状態（Prototype の state.raid のうち、対局中に変わる値。編成は MatchSnapshot・棋譜が持つ）
[System.Serializable]
public class RaidState
{
    public bool active;          // 討伐任務の対局か
    public int kingHits;         // 王将がボスの攻撃を受けた回数（ボスの KingMaxHits 回目で負け）
    public int minionSerial;     // 次に現れる手下の番号（現れた順。手下を動かす順・乱数を引く順を決める。Prototype の駒の id の順）
    public int nextPieceId = 1;  // 次に作る駒の番号（駒の serial。Prototype の s.nextId。作った順に 1 から振る：照準が駒を選ぶ順・追う駒を指すのに使う）

    // ---- 要塞（BossDef.IsFortress。Match/FortressEngine.cs）。要塞でなければ floor = 0 のまま
    public int floor;            // 今の階層（1〜FortressRules.BossFloor）
    public int floorKills;       // この階層で倒した番兵の数（第 1 階層：FortressRules.Floor1Kills 体で出口が開く）
    public int floorSpawned;     // この階層で現れた番兵の数（第 1 階層：Floor1Kills 体まで）
    public int floorAlive;       // 前の tick に盤上にいた番兵の数（減った分を倒した数として数える）
    public int switches;         // 第 2 階層：押したスイッチ（FortressRules.Switches の添字のビット）
    public bool gateOpen;        // 第 4 階層：番兵 3 体を同時に倒した（出口の 5一 が開いた）
    public int floorStarted;     // この階層を始めた対局の時間（tick）
    // 月面要塞（BossDef.IsMoon。Match/MoonFortressEngine.cs）か：階層は floor、出口が開いたかは gateOpen（どの階層も）。細かい状態は BossState.moon
    public bool moon;

    public RaidState Clone()
    {
        return (RaidState)MemberwiseClone();
    }
}

// ボスの席の駒（手下）の状態（Prototype の駒の minion = { next, planned, to } と gunner = { next, aim }）。
// 一定の間隔で動く手下（小赤鬼・軍歩兵）は Active、照準で撃つ手下（軍銃兵）は Gunner が true。防壁はどちらも false（番号 Serial だけ持つ）
public struct MinionData
{
    public bool Active;      // 一定の間隔で動く手下の状態を持つか（小赤鬼・軍歩兵）
    public int Serial;       // 現れた順の番号（ボスの席の駒すべて。動かす順）
    public int Next;         // 次に動く対局の時間（tick）
    public bool Planned;     // 行き先を決めたか（Next の WarnSec 秒前に決めて表示する）
    public bool HasTo;       // 行き先があるか（動けなければ false）
    public int ToX;
    public int ToY;

    public bool Gunner;      // 照準で撃つ手下の状態を持つか（軍銃兵）
    public int GunNext;      // 次に撃つ対局の時間（tick）
    public AimData Aim;      // 照準（周期の始めに選んだ駒を追い、撃つ LockSecBefore 秒前に固まる）
}

// 手下の動き方（Prototype の minions.js の PATTERNS）
public enum MinionPattern
{
    Chase,     // 周り 8 マスで、隣のプレイヤーの駒を襲うか王将へ近づく（小赤鬼）
    Forward,   // 前（プレイヤー側）へ 1 マスずつ進む（軍歩兵）
    Gunner,    // 動かずに、照準で追った駒のマスを撃つ（軍銃兵）
    None,      // 動かない（防壁）
    Cross,     // 十字（上下左右）の 4 マスで、隣のプレイヤーの駒を襲うか王将へ近づく（要塞の番兵）
    Moon,      // 月面要塞の守護プログラム（BossEngine では動かさない。Match/MoonFortressEngine.cs が種類ごとに動かす）
}

// 手下の動き方の数値（Prototype の src/defs/pieces.js の KOONI・GUNFU・GUNJU の minion）
public static class MinionRules
{
    public const float StepSec = 3f;   // 小赤鬼・軍歩兵：この秒数ごとに 1 マス動く
    public const float WarnSec = 1f;   // 行き先はこの秒数だけ前に決めて表示する
    public const string AttackId = "summon";      // 小赤鬼の攻撃が駒に当たったときの攻撃の Id（演出・ログ用）
    public const string MarchAttackId = "march";  // 軍歩兵
    public const string GunshotAttackId = "gunshot"; // 軍銃兵
    public const string SentryAttackId = "sentry";   // 番兵（要塞）

    // 軍銃兵：GunnerIntervalSec 秒ごとに照準のマスを撃つ。照準は撃つ GunnerLockSecBefore 秒前に固まる。
    // 最初に撃つのは GunnerOffsetSec + GunnerIntervalSec 秒後（テストで書き換えられるように変数で持つ）
    public const float GunnerIntervalSec = 8f;
    public const float GunnerLockSecBefore = 3f;
    public static float GunnerOffsetSec = 0f;

    public static MinionPattern PatternOf(PieceType type)
    {
        if (PieceRules.IsMoonPiece(type)) return MinionPattern.Moon;
        switch (type)
        {
            case PieceType.GunFu: return MinionPattern.Forward;
            case PieceType.GunJu: return MinionPattern.Gunner;
            case PieceType.Bouheki: return MinionPattern.None;
            case PieceType.Banpei: return MinionPattern.Cross;
            default: return MinionPattern.Chase;
        }
    }

    // 手下の攻撃が駒に当たったときの攻撃の Id
    public static string AttackIdOf(PieceType type)
    {
        switch (type)
        {
            case PieceType.GunFu: return MarchAttackId;
            case PieceType.GunJu: return GunshotAttackId;
            case PieceType.Banpei: return SentryAttackId;
            default: return AttackId;
        }
    }

    // 手下の攻撃の名前（ログ・ルール説明用）
    public static string AttackName(string attackId)
    {
        switch (attackId)
        {
            case MarchAttackId: return "軍歩兵の攻撃";
            case GunshotAttackId: return "軍銃兵の射撃";
            case SentryAttackId: return "番兵の攻撃";
            case AttackId: return null; // 小赤鬼号令（BossAttacks の名前を使う）
            default: return MoonRules.AttackName(attackId); // 月面要塞のビット・守護プログラム（それ以外は null）
        }
    }
}

// 防壁の決まり（Prototype の BOUHEKI の wall: { hp: 3, damagePerHit: 1 } と src/core/board.js の isShieldedByWall）
public static class WallRules
{
    public const int MaxHp = 3;          // 置いたときの HP
    public const int DamagePerHit = 1;   // プレイヤーの攻撃は何で当てても 1 回につきこれだけ減る

    // 防壁の後ろの守り：(x, y) のボスの席の駒が、同じ筋でそれより手前（プレイヤー側。段が小さい）にある防壁に守られているか。
    // 守られた駒は、その防壁が残っている間、プレイヤーのどの攻撃も受けない（移動の行き先・狙撃の対象・取り・消失・押し出しのどれにもならない）。
    // typeAt：(x, y) の駒の種類（駒がなければ null）
    public static bool IsShielded(System.Func<int, int, PieceType?> typeAt, int x, int y)
    {
        PieceType? q = typeAt(x, y);
        if (!q.HasValue || !PieceRules.IsMinion(q.Value)) return false;
        for (int xx = x - 1; xx >= 0; xx--)
        {
            PieceType? w = typeAt(xx, y);
            if (w.HasValue && PieceRules.IsWallPiece(w.Value)) return true;
        }
        return false;
    }
}

// プレイヤーの攻撃がボスに当たったときの種類（Prototype の damage.js の source）
public enum BossHitKind
{
    Piece,      // 駒をボスのマスへ動かした（駒の種類・成りで変わる）
    Special,    // 必殺技
    Magic,      // 魔法（魔法ごとの値）
    Explosion,  // 火薬の爆発
    Snipe,      // 狙撃
    Phalanx,    // ファランクスの突き（前の決まり）
    Bash,       // ファランクス状態の王将の攻撃（今の決まり。2 倍）
    Counter,    // カウンターの反撃（1.5 倍）
    Pitfall,    // 落とし穴にはまった
}

[System.Serializable]
public struct BossHit
{
    public BossHitKind kind;
    public PieceType piece;    // Piece：動かした駒 ／ Special：必殺技を使った駒
    public bool promoted;      // Piece：成った駒か
    public string magic;       // Magic：魔法の Id（SkillDefinition.Id。RaidRules.MagicBossDamage の表を引く）
    public bool skyfall;       // 隕石：激突せずに空へ落ちていく途中で当たった（ダメージが SkyfallDamageRate 倍になり、気絶する）
    public bool invincible;    // Piece・Bash：無敵の駒の攻撃（ダメージが InvincibleRules.DamageRate 倍になる）

    // 同じ攻撃を、無敵の駒がしたもの（on が false なら、そのまま）
    public BossHit ByInvincible(bool on)
    {
        BossHit hit = this;
        hit.invincible = on;
        return hit;
    }

    public static BossHit OfPiece(PieceType type, bool promoted) => new BossHit { kind = BossHitKind.Piece, piece = type, promoted = promoted };
    public static BossHit OfSpecial(PieceType type) => new BossHit { kind = BossHitKind.Special, piece = type };
    public static BossHit OfMagic(string skillId) => new BossHit { kind = BossHitKind.Magic, magic = skillId };
    public static BossHit OfMeteor(bool skyfall) => new BossHit { kind = BossHitKind.Magic, magic = RaidRules.MeteorId, skyfall = skyfall };
    public static readonly BossHit Explosion = new BossHit { kind = BossHitKind.Explosion };
    public static readonly BossHit Snipe = new BossHit { kind = BossHitKind.Snipe };
    public static readonly BossHit Phalanx = new BossHit { kind = BossHitKind.Phalanx };
    public static readonly BossHit Bash = new BossHit { kind = BossHitKind.Bash };
    public static readonly BossHit Counter = new BossHit { kind = BossHitKind.Counter };
    public static readonly BossHit Pitfall = new BossHit { kind = BossHitKind.Pitfall };
}

// ボスの動きの通知（演出・テスト用。Prototype の core が積むイベントのうち、ボス・手下の分）
public enum BossEventType
{
    Phase,          // フェーズが変わった（Phase・Until・Attack）
    Telegraph,      // 予告（Attack・Cells（範囲を出さない予告は null）・Sec・Until・Text）
    TelegraphUpdate,// 予告の範囲が動いた（照準が駒を追う）・固まった（Attack・Cells・Locked）
    TelegraphEnd,   // 予告の表示を消す
    Attack,         // 攻撃が当たった（Attack・Cells・Hits）
    HitPiece,       // ボスの攻撃が駒に当たった（Piece・At・Attack・Result）
    KingHit,        // 王将がボスの攻撃を受けた（Piece・Hits 回目・Max 回目で負け）
    Step,           // ボスが動いた（From・To はボスの位置。Attack）
    StepWarn,       // 次の 1 歩の行き先の表示（Cells。空なら消す。Sec）
    Shove,          // 踏まれて生き残った駒が押し出された（Piece・From・To）
    MinionSpawned,  // 手下が現れた（Piece・At・Attack）
    MinionPlanned,  // 手下が次の行き先を決めた（Piece・From・To。動けなければ HasTo = false）
    MinionStep,     // 手下が 1 マス動いた（Piece・From・To）
    MinionStrike,   // 手下がプレイヤーの駒を襲った・壁を攻撃した（Piece・Target・At。壁なら Target は null）
    Damaged,        // ボスがダメージを受けた（Amount・Hp・MaxHp・Source・At）
    Defeated,       // ボスの HP が 0 になった
    Guarded,        // 守り（守備）の間に当たって、0 ダメージで防いだ（Source・At）
    GuardStart,     // 守備を始めた（Sec）
    GuardEnd,       // 守備が終わった
    Deployed,       // 出陣命令で兵を出した（Cells：出したマス）
    GunnerAim,      // 軍銃兵の照準が変わった・固まった（Piece・HasTo・To：照準のマス・Locked）
    GunnerShot,     // 軍銃兵が照準のマスを撃った（Piece・From・At・Hits：当たった駒の数）
    WallHit,        // 防壁がプレイヤーの攻撃を受けて HP が減った（Piece・At・Hp・MaxHp・Text：攻撃の名前）。対局（GameSystem）が出す
    WallBroken,     // 防壁の HP が 0 になって崩れた（Piece・At）。対局（GameSystem）が出す
    FloorStart,     // 要塞：新しい階層に着いた（Hits：階層。Text：その階層の目標）
    FloorProgress,  // 要塞：階層の目標が進んだ（Text：何が起きたか。At：その場所。Hits・Max：倒した数・目標の数など）
    FloorOpen,      // 要塞：出口が開いた（Hits：階層。Cells：出口のマス。Text：案内）
    BreathStart,    // 炎の息を吐き始めた（Attack・Cells・Sec：吐き続ける秒数）
    BreathEnd,      // 炎の息を吐き終わって、範囲が炎上した（Attack・Cells：炎上したマス・Sec：炎上する秒数）
    Stunned,        // 体勢を崩して気絶した（At：ボスの中央のマス・Sec・Until。Text：落とし穴にはまったときだけ PitfallRules.StuckText。今の予告・行動は取り消し）
    Dragged,        // ボスがブラックホールに引き寄せられて動いた（From・To はボスの位置。攻撃ではないので、踏まれた駒は傷つかない）

    // ---- 月面要塞（Match/MoonFortressEngine.cs）
    MoonBody,       // 盤の上のボスが替わって現れた（動力源・守護プログラム・番人。Text：名前。At：中央のマス）
    MoonBodyDown,   // 動力源・守護プログラム・番人が倒れた（Text：名前。At：中央のマス。Hits：階層）
    MoonFire,       // ビット・レーザー・弾などを撃った（Attack・From：出どころ・At：着弾・Cells：範囲や軌跡・Sec：届くまでの秒数）
    MoonIsland,     // 回る床が 1 マス動いた（From・To：床の中央・Sec：かける秒数）
    MoonFloor,      // 守護プログラムのいた場所に床が現れた（Cells）
    MoonZone,       // 着弾して、炎上・氷漬け・電流のマスになった（Attack・At・Cells・Sec）
    MoonStun,       // 駒が動けなくなった（Piece・At・Sec・Hits：MoonZoneKind）
    MoonHeal,       // 王将が回復アイテムを取った（Piece・At）
    MoonBarrier,    // 月王がバリアを張った（Hp・Sec）
    MoonBarrierHit, // バリアがダメージを受けた（Amount・Hp・MaxHp・At）
    MoonBarrierEnd, // バリアが消えた（Locked：壊されたら true・時間切れなら false）
    MoonWarp,       // 番人がワープした・飛び立った・降り立った（From・To・Text）

    // ---- 天空要塞（Match/SkyFortressEngine.cs）
    WingLost,       // めった斬りを受けた駒が、翼状態を失った（Piece・At）
}

public class BossEvent
{
    public BossEventType Type;
    public string Phase;
    public string Attack;
    public int Until;
    public float Sec;
    public string Text;
    public List<MatchSquare> Cells;
    public int Hits;
    public int Max;
    public string Result;
    public object Piece;      // 駒（盤面のスナップショットでは SnapshotPiece、対局では GamePiece）
    public object Target;
    public MatchSquare From = MatchSquare.None;
    public MatchSquare To = MatchSquare.None;
    public MatchSquare At = MatchSquare.None;
    public bool HasTo;
    public int Amount;
    public int Body;          // どの体の出来事か（巨天使の番号。1 体だけのボスは 0。通知を出すとき IBossHost.Emit が入れる）
    public int Hp;
    public int MaxHp;
    public BossHit Source;
    public bool Locked;       // TelegraphUpdate・GunnerAim：照準が固まったか

    // ボスの攻撃が駒に当たった結果（Result）
    public const string Guarded = "guarded";   // 盾で防いだ（盾は割れる）
    public const string Invincible = "invincible"; // 無敵で効かない（攻撃したのが手下なら、その手下に返る）
    public const string Countered = "countered";   // カウンターで無効化した（近くからの攻撃なら、攻撃した側に反撃する）
    public const string King = "king";         // 王将の被弾
    public const string Smashed = "smashed";   // 撃破
    public const string Exploded = "exploded"; // 火薬が爆発
    public const string Endured = "endured";   // 巨人が耐えた（HP -1）
}

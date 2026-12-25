using System.Collections.Generic;
using System.Text;

// 月面要塞（要塞の EX-HARD。BossDef.IsMoon）だけが使う状態。BossState.moon に入れる（ほかのボスでは初期値のまま何も使わない）。
// 進めるのは Match/MoonFortressEngine.cs。JsonUtility でそのまま JSON にでき、棋譜の再生・盤面のシミュレーション・ハッシュ（Key）にも同じものを使う。
// 時刻はどれも対局の時間（tick。IBossHost.Now）

// 盤の外（北東・北西・南東・南西）から狙うビット。こちらからは攻撃できない
[System.Serializable]
public struct MoonOuterBit
{
    public int corner;     // どの角にいるか（MoonRules.Corners の添字）
    public int fireAt;     // 次に撃つ時刻
    public AimData aim;    // 照準（撃つ BitLockSec 秒前に止まる）
}

// これから当たる攻撃・これから起こること（予告つき）の種類
public static class MoonShotKind
{
    public const int Hit = 0;         // 範囲に当てる（剣・槍・突き・一閃など）
    public const int Bomb = 1;        // 投げられたボム（投げた駒が倒れても落ちてくる）
    public const int Slide = 2;       // 竜王型・竜馬型：線の上を走って、最初に当たった駒を攻撃する
    public const int Spawn = 3;       // 守護プログラムが現れる（そのマスにいる駒は攻撃を受ける）
    public const int Orb = 4;         // 番人の炎・氷・雷の弾（cells の順に飛び、駒に当たったところで着弾する）
    public const int Giant = 5;       // 幻影のボス駒の移動（to へ）と追撃
    public const int Beam = 6;        // 守護プログラムの細長いレーザー
}

// 予告の出ている攻撃 1 つ
[System.Serializable]
public class MoonShot
{
    public int kind;
    public string attack = "";   // 攻撃の Id（演出・ログ・駒に当たったときの名前）
    public int since;            // 予告を始めた時刻
    public int at;               // 当たる時刻（弾：次のマスへ進む時刻）
    public int source;           // 攻撃する駒の番号（倒れたら取り消し。0 なら駒によらない）
    public PieceType piece;      // Spawn：現れる駒の種類
    public MatchSquare from = MatchSquare.None;  // 出どころのマス（演出用。盤の外のこともある）
    public MatchSquare to = MatchSquare.None;    // 行き先（Slide・Giant・Spawn の中央・Orb の狙ったマス）
    public List<MatchSquare> cells = new List<MatchSquare>();  // 範囲（Orb は軌跡の順）
    public int step;             // Orb：いま何マス目まで進んだか（−1 は、まだ放っていない）

    public MoonShot Clone()
    {
        MoonShot c = (MoonShot)MemberwiseClone();
        c.cells = cells != null ? new List<MatchSquare>(cells) : new List<MatchSquare>();
        return c;
    }
}

// 氷漬け・電流のマスの種類（麻痺の種類にも使う）
public static class MoonZoneKind
{
    public const int Ice = 1;     // 氷漬け：溶けるまで入れない・通れない。着弾したときに中にいた駒は、溶けるまで動けない
    public const int Shock = 2;   // 電流：中にいた駒・入った駒がしびれて動けなくなる
}

[System.Serializable]
public class MoonZone
{
    public int kind;
    public int until;                                          // 溶ける・電流が逃げる時刻
    public List<MatchSquare> cells = new List<MatchSquare>();
    public List<int> hits = new List<int>();                   // 電流：もうしびれさせた駒の番号（同じ電流では 1 回だけ）

    public MoonZone Clone()
    {
        return new MoonZone
        {
            kind = kind, until = until,
            cells = cells != null ? new List<MatchSquare>(cells) : new List<MatchSquare>(),
            hits = hits != null ? new List<int>(hits) : new List<int>(),
        };
    }

    public bool Covers(int x, int y) => cells != null && cells.Contains(new MatchSquare(x, y));
}

// 動けなくなっている駒（表示用。動けないこと自体は、駒の「連打の間隔」cooldownUntil が受け持つ）
[System.Serializable]
public struct MoonStun
{
    public int serial;   // 駒の番号
    public int until;
    public int kind;     // MoonZoneKind
}

// 守護プログラムの駒ごとの状態（番号 serial の駒。盤から消えたら捨てる）
[System.Serializable]
public struct MoonUnit
{
    public int serial;
    public int next;     // 次に行動を決める時刻
    public int dir;      // 巨人：いま動いている向き（段の方向。-1 = 手前）
    public int second;   // 巨人：次にボムを投げるか決める時刻 ／ 盾：盾を張り直す時刻 ／ ビット：消える時刻
}

// 天空要塞の第 3 階層の巨天使のうち、いま BossState に入っていない体（BossState.SwapBody で入れ替える）
[System.Serializable]
public class SkyBody
{
    public int no;               // 体の番号（1 から）
    public int x, y;
    public int hp;
    public int facingX = -1, facingY;
    public BossAiState ai = new BossAiState();
    public string forced = "";   // 以下は MoonState の同じ名前の値
    public int roamNext;
    public int count;

    public SkyBody Clone()
    {
        SkyBody c = (SkyBody)MemberwiseClone();
        c.ai = ai != null ? ai.Clone() : new BossAiState();
        c.forced = forced ?? "";
        return c;
    }
}

[System.Serializable]
public class MoonState
{
    public bool sky;                 // 床（IsFloor）のほかはすべて空（月面要塞の第 3 階層の大空洞・天空要塞の第 1〜4 階層）
    public int islandStep = -1;      // 回り続ける床が、輪の何番目にいるか（MoonRules.Ring の添字。床がなければ -1）
    public int islandNext = -1;      // 次に 1 マス動く時刻（止まっていれば -1）
    public bool centerFloor;         // 第 3 階層：守護プログラムのいた場所に床が現れた

    // 天空要塞（Match/SkyFortressEngine.cs）：いまの階層（天空要塞でなければ 0。床の形は SkyRules.IsFloor）・第 1 階層で一段に床が現れたか・
    // 飛んでいる番人のいるあたり（表示用。版 19 までの棋譜では、巨天使の沸いてくる空の中央も。なければ None）
    public int skyFort;
    public bool skyOpened;
    public MatchSquare hover = MatchSquare.None;
    public bool oldFloor3;           // 第 3 階層が、「工」の字の床と巨天使 1 体の決まりか（版 19 までの棋譜の再生。MatchPolicy.OldSkyFloor3）
    // 第 3 階層の巨天使：いまの体の番号（1 から。巨天使がいなければ 0）・始めの数・ほかの体
    public int bodyNo;
    public int bodyMax;
    public List<SkyBody> bodies = new List<SkyBody>();

    public bool item;                // 回復アイテムがあるか（出口の右のマス）
    public bool wreck;               // 第 2 階層：動力源の残骸がある
    public bool halted;              // 第 2 階層：動力源が壊れて、残った駒が動かなくなった
    public int spawnNext = -1;       // 次に守護プログラムが沸く時刻（なければ -1）
    public int spawnSerial;          // 沸かせた数（種類・場所を順に変えるのに使う）
    public int phase;                // 第 4 階層：0 = 竜王型・竜馬型、1 = 番人が現れるのを待っている、2 = 番人と戦っている

    public List<MoonOuterBit> bits = new List<MoonOuterBit>();
    public List<MoonShot> shots = new List<MoonShot>();
    public List<MoonZone> zones = new List<MoonZone>();
    public List<MoonStun> stuns = new List<MoonStun>();
    public List<MoonUnit> units = new List<MoonUnit>();

    public string forced = "";       // ボスが次に必ず出す攻撃（続けて出す技：盾 → シールドバッシュ など。なければ ""）
    public int roamNext;             // 番人：次に 1 マス歩く時刻
    public bool airborne;            // 番人：飛び立っている（盤にいない）
    public int count;                // ボスの続く行動の残り回数（一閃・突き・回転）
    public int barrierHp;            // 月王のバリアの残り（0 ならバリアなし）
    public int barrierUntil;         // バリアが消える時刻

    public MoonState Clone()
    {
        MoonState c = (MoonState)MemberwiseClone();
        c.bits = bits != null ? new List<MoonOuterBit>(bits) : new List<MoonOuterBit>();
        c.shots = new List<MoonShot>();
        if (shots != null) foreach (MoonShot s in shots) c.shots.Add(s.Clone());
        c.zones = new List<MoonZone>();
        if (zones != null) foreach (MoonZone z in zones) c.zones.Add(z.Clone());
        c.stuns = stuns != null ? new List<MoonStun>(stuns) : new List<MoonStun>();
        c.units = units != null ? new List<MoonUnit>(units) : new List<MoonUnit>();
        c.bodies = new List<SkyBody>();
        if (bodies != null) foreach (SkyBody o in bodies) c.bodies.Add(o.Clone());
        return c;
    }

    // 回り続ける床の中央（床がなければ None）
    public MatchSquare Island => islandStep >= 0 ? MoonRules.Ring[islandStep % MoonRules.Ring.Length] : MatchSquare.None;

    // (x, y) が、第 3 階層の床（回る床・現れた中央の床）か
    public bool IsFloor(int x, int y)
    {
        if (skyFort > 0) return SkyRules.IsFloor(skyFort, skyOpened, x, y, oldFloor3);
        if (islandStep >= 0)
        {
            MatchSquare c = Island;
            if (System.Math.Abs(x - c.x) <= 1 && System.Math.Abs(y - c.y) <= 1) return true;
        }
        return centerFloor && System.Math.Abs(x - 4) <= 1 && System.Math.Abs(y - 4) <= 1;
    }

    public bool IsIced(int x, int y)
    {
        if (zones == null) return false;
        foreach (MoonZone z in zones)
        {
            if (z.kind == MoonZoneKind.Ice && z.Covers(x, y)) return true;
        }
        return false;
    }

    // 状態の文字列（ハッシュ・局面の比較用）。月面要塞の対局だけ使う
    public string Key()
    {
        StringBuilder sb = new StringBuilder();
        void Cells(List<MatchSquare> list)
        {
            foreach (MatchSquare c in list) sb.Append(c.x).Append(c.y);
        }
        void Aim(AimData a)
        {
            if (!a.active) { sb.Append('-'); return; }
            sb.Append(a.target).Append(a.hasCell ? $"@{a.x}{a.y}" : "@-").Append(a.locked ? "!" : "");
        }
        sb.Append(sky ? 's' : '-').Append(centerFloor ? 'c' : '-').Append(item ? 'i' : '-').Append(wreck ? 'w' : '-').Append(halted ? 'h' : '-').Append(airborne ? 'a' : '-');
        sb.Append(' ').Append(islandStep).Append('/').Append(islandNext).Append(' ').Append(spawnNext).Append('/').Append(spawnSerial).Append(' ').Append(phase);
        sb.Append(' ').Append(forced).Append('/').Append(roamNext).Append('/').Append(count).Append(' ').Append(barrierHp).Append('/').Append(barrierUntil);
        if (skyFort > 0) sb.Append(" F").Append(skyFort).Append(skyOpened ? 'o' : '-').Append(hover);
        foreach (MoonOuterBit b in bits)
        {
            sb.Append(" B").Append(b.corner).Append(':').Append(b.fireAt).Append(':');
            Aim(b.aim);
        }
        foreach (MoonShot s in shots)
        {
            sb.Append(" S").Append(s.kind).Append(':').Append(s.attack).Append(':').Append(s.since).Append(':').Append(s.at).Append(':').Append(s.source)
              .Append(':').Append((int)s.piece).Append(':').Append(s.from).Append(s.to).Append(':').Append(s.step).Append(':');
            Cells(s.cells);
        }
        foreach (MoonZone z in zones)
        {
            sb.Append(" Z").Append(z.kind).Append(':').Append(z.until).Append(':');
            Cells(z.cells);
            foreach (int n in z.hits) sb.Append('#').Append(n);
        }
        foreach (MoonStun p in stuns) sb.Append(" P").Append(p.serial).Append(':').Append(p.until).Append(':').Append(p.kind);
        foreach (MoonUnit u in units) sb.Append(" U").Append(u.serial).Append(':').Append(u.next).Append(':').Append(u.dir).Append(':').Append(u.second);
        if (bodyNo > 0) sb.Append(" N").Append(bodyNo).Append('/').Append(bodyMax);
        foreach (SkyBody o in bodies)
        {
            BossAiState ai = o.ai;
            sb.Append(" G").Append(o.no).Append(':').Append(o.x).Append(o.y).Append(':').Append(o.hp).Append(':').Append(o.facingX).Append(',').Append(o.facingY)
              .Append(':').Append(ai.phase).Append(':').Append(ai.until).Append(':').Append(ai.attack).Append(':').Append(ai.last).Append(':').Append(ai.nextAt)
              .Append(':').Append(ai.hasNext ? ai.next.ToString() : "-").Append(':').Append(o.forced).Append('/').Append(o.roamNext).Append('/').Append(o.count).Append(':');
            Cells(ai.cells);
            foreach (BreathHit hit in ai.breathHits) sb.Append('#').Append(hit.serial).Append('~').Append(hit.until);
        }
        return sb.ToString();
    }
}

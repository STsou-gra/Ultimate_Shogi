using System.Collections.Generic;

// 天空要塞（要塞の HARD。BossDef.IsSkyFort）の階層と、天使駒・巨天使・番人・天空王の動き。
// 土台（階層の移動・予告つきの攻撃・盤上のボスの差し替え）は月面要塞と同じエンジン（MoonFortressEngine.cs の MoonEngine）で、ここはその続き（partial）。
// 状態も MoonState を使う（MoonState.skyFort が、いまの階層の床の形）
//
//  共通  ：魔法と錬成は、はじめからすべて使える。床のないところは空で、翼状態の駒（と天使駒）だけが入れる。どの階層も、目標を果たすと 5一 が出口になる
//  第 1 階層：中央の 3×3 だけが床。翼の天使駒（弓）10 体が 1 体ずつ沸いて、空から矢を放つ。全滅させると一段が床になる（ワープか翼で渡る）
//  第 2 階層：床は「田」の字。4 つの空の真ん中の 1 マスの床に狙撃手型が 1 体ずつ。同時に戦士型（剣）が 10 体沸く
//  第 3 階層：床は「王」の字。翼の飛車型・角行型 4 体ずつを倒すと、4 つの空（3×3）から巨天使（3×3・HP 10）が 1 体ずつ、4 体沸いてくる
//            （盤の上のボスは BossState 1 つなので、4 体は入れ替えながら動かす：BossState.SwapBody・BossEngine.ForEachBody。版 19 までの棋譜は「工」の字と 1 体）
//  第 4 階層：両端の筋（二段〜八段）が空。番人（1×1・HP 30）が待ち構えている
//  第 5 階層：9×9 の盤で天空王（3×3・HP 200）。攻撃の定義は BossAttacks（sky～）
//
// 「攻撃の間隔」は前の攻撃が終わってから次に狙い始めるまで、「攻撃の速さ」は狙い始めて（予告が出て）から当たるまで。1 回の攻撃は 間隔 ＋ 速さ ごと
public static class SkyRules
{
    // ---- 天使駒（弓）・狙撃手型：間隔 5 秒・速さ 5 秒・当たる 3 秒前に照準が止まる
    public const float ShotIntervalSec = 5f, ShotSec = 5f, ShotLockSec = 3f;
    // ---- ボス（巨天使・番人・天空王）：間隔 3 秒・速さ 3 秒。弓矢だけは速さ 5 秒で、当たる 3 秒前に照準が止まる
    public const float BossIntervalSec = 3f, AttackSec = 3f, BowSec = 5f, BowLockSec = 3f;

    public static readonly string[] CrossMagic = { "Wing", "Warp" }; // 空を渡れる魔法。第 1 階層を抜けるのに、どちらかが要る（編成の画面で確かめる）
    public const float SpawnWarnSec = 1.2f;        // 天使駒の現れる場所の予告

    // ---- 第 1 階層
    public const int Floor1Angels = 10;
    public const float Floor1StartSec = 1.5f;
    public const float Floor1GapSec = 1f;          // 沸く間隔。1 体の攻撃の周期（10 秒）÷ 10 体なので、矢が重ならずに 1 秒ずつずれる
    public const float AngelStepSec = 1f;          // 王将へ 1 マス近づく間隔
    public const int AngelKeep = 2;                // 王将とこの距離を保って狙う（床には降りない）

    // ---- 第 2 階層
    public static readonly MatchSquare[] SniperCells = { new MatchSquare(6, 2), new MatchSquare(6, 6), new MatchSquare(2, 2), new MatchSquare(2, 6) };
    public const float SniperGapSec = 2.5f;        // 4 体の攻撃のずれ（周期 10 秒 ÷ 4 体）
    public const int Floor2Warriors = 10;
    public const float Floor2StartSec = 1.5f, Floor2GapSec = 1f;
    public const int WarriorSpawnDist = 4;         // 戦士型が現れるのは、王将からこの距離以上のマス
    public const float WarriorStepSec = 1.8f, WarriorWarnSec = 0.6f, SwordSec = 1.2f, WarriorRestSec = 1.8f;

    // ---- 第 3 階層
    public static readonly MatchSquare[] HishaCells = { new MatchSquare(8, 1), new MatchSquare(8, 7), new MatchSquare(4, 0), new MatchSquare(4, 8) };
    public static readonly MatchSquare[] KakuCells = { new MatchSquare(7, 3), new MatchSquare(7, 5), new MatchSquare(3, 3), new MatchSquare(3, 5) };
    public const float SlideStartSec = 2.5f, SlideEverySec = 6f, SlideGapSec = 0.75f, SlideSec = 2f; // 8 体が 0.75 秒ずつずれて走る
    public const float GiantWaitSec = 3f;          // 全滅してから巨天使が沸いてくるまで
    public static readonly MatchSquare[] Pits = { new MatchSquare(6, 1), new MatchSquare(6, 7), new MatchSquare(2, 1), new MatchSquare(2, 7) }; // 「王」の 4 つの空（3×3）の中央。巨天使が 1 体ずつ沸く
    // 4 体が好きに攻めると避けきれないので、交代で攻める（計った結果は DEVELOPMENT_PLAN.md 5-22）
    public const float GiantGapSec = 3f;           // 沸いたあと、動き出す時刻のずれ
    public const float GiantApartSec = 3f;         // だれかが狙い始めてから、ほかの巨天使が狙い始めるまで（全体では 3 秒に 1 回）
    public const int GiantNear = 1, GiantStandoff = 3; // 自分から王将の隣まで寄るのは GiantNear 体まで。ほかの巨天使は GiantStandoff マス離れて止まる（囲んで動けなくしない）
    // 版 19 までの棋譜の第 3 階層（「工」の字の床と巨天使 1 体）
    public static readonly MatchSquare[] OldHishaCells = { new MatchSquare(8, 1), new MatchSquare(8, 7), new MatchSquare(5, 0), new MatchSquare(5, 8) };
    public static readonly MatchSquare[] OldKakuCells = { new MatchSquare(7, 3), new MatchSquare(7, 5), new MatchSquare(3, 1), new MatchSquare(3, 7) };
    public static readonly MatchSquare[] OldPits = { new MatchSquare(4, 1), new MatchSquare(4, 7) };

    // ---- 巨天使・番人・天空王（攻撃の範囲は、体の大きさに合わせて広がる）
    public const float RoamSec = 1f;               // 攻撃の合間に 1 マス寄る間隔
    public const int LongReach = 3, BigLongReach = 5; // 縦斬りの長さ（1×1 ・ 3×3 の体）
    public const int BashReach = 3;
    public const float ThrustEverySec = 1.2f;
    public const int ThrustCount = 4;
    public const float SpinEverySec = 1.2f;
    public const int SpinCount = 4;
    public const float GuardSec = 3f;
    public const float FlurrySec = 5f;             // めった斬り（当たり判定は BossAttacks.BreathHitSec ＝ 1 秒に 1 回）
    public const float FlySec = 5f, FlyEverySec = 0.7f;

    // ---- 天空王の召喚・錬成
    public const float CherubIntervalSec = 3f, CherubShotSec = 3f; // 小天使：照準は狙った時から動かない
    public const int CherubMax = 2;                // 1 回に呼び出す数（1〜2）
    public const int CherubKeep = 3;               // 盤の上の小天使は、この数まで
    public static readonly PieceType[] Forges = { PieceType.SkyAngel, PieceType.SkySniper, PieceType.SkyWarrior, PieceType.SkyHisha, PieceType.SkyKaku };
    public const int ForgeKeep = 3;                // 盤の上の錬成した天使駒は、この数まで

    // 攻撃の Id（BossAttacks にない、駒の攻撃）
    public const string AngelBow = "skyAngelBow", UnitSnipe = "skyUnitSnipe", UnitSword = "skyUnitSword", Slide = "skySlide", CherubShot = "skyCherubShot", Spawn = "skySpawn";

    // 攻撃の名前（知らない Id なら null）
    public static string AttackName(string id)
    {
        switch (id)
        {
            case AngelBow: return "天使駒の弓矢";
            case UnitSnipe: return "天使駒（狙撃手）の狙撃";
            case UnitSword: return "天使駒（戦士）の剣";
            case Slide: return "天使駒の突進";
            case CherubShot: return "小天使の狙撃";
            case Spawn: return "天使駒の出現";
            default: return null;
        }
    }

    // 天空要塞だけの攻撃か（BossAttacks・駒の攻撃とも、Id が sky で始まる）
    public static bool Owns(string id) => id != null && id.StartsWith("sky", System.StringComparison.Ordinal);

    // ------------------------------------------------------------
    //  床の形
    // ------------------------------------------------------------

    public static readonly MatchSquare Exit = new MatchSquare(BoardCells.Size - 1, 4); // 5一（どの階層も同じ）
    public static MatchSquare KingStart(int floor) => floor == 1 ? new MatchSquare(4, 4) : new MatchSquare(0, 4);
    public static bool HasSky(int floor) => floor >= 1 && floor < FortressRules.BossFloor;

    // floor の階層で (x, y) が床か（それ以外は空）。opened：第 1 階層で一段に床が現れたか。oldFloor3：第 3 階層が「工」の字か（MoonState.oldFloor3）
    public static bool IsFloor(int floor, bool opened, int x, int y, bool oldFloor3 = false)
    {
        switch (floor)
        {
            case 1: return (System.Math.Abs(x - 4) <= 1 && System.Math.Abs(y - 4) <= 1) || (opened && x == Exit.x);
            case 2: return x % 4 == 0 || y % 4 == 0 || System.Array.IndexOf(SniperCells, new MatchSquare(x, y)) >= 0;
            case 3: return (oldFloor3 ? x <= 2 || x >= 6 : x % 4 == 0) || (y >= 3 && y <= 5);
            case 4: return !((y == 0 || y == BoardCells.Size - 1) && x >= 1 && x <= 7);
            default: return true;
        }
    }

    // ------------------------------------------------------------
    //  表示の文言（FortressRules から呼ぶ）
    // ------------------------------------------------------------

    public static string FloorTitle(int floor, BossDef def)
    {
        switch (floor)
        {
            case 1: return "第 1 階層　浮き石の空";
            case 2: return "第 2 階層　田の字の回廊";
            case 3: return "第 3 階層　王の字の橋";
            case 4: return "第 4 階層　番人の空中庭園";
            case FortressRules.BossFloor: return $"第 {FortressRules.BossFloor} 階層　{BossDefs.MainOf(def).PieceName}の間";
            default: return "";
        }
    }

    // 今の階層の目標。r.switches は第 3 階層で巨天使が現れたか（1 = 1 体（版 19 までの棋譜）・2 = 4 体。4 体のときは、倒した数が r.floorKills）
    public static string Objective(RaidState r, BossDef def)
    {
        if (r == null) return "";
        if (r.gateOpen) return r.floor == 1 ? $"{FortressRules.DoorOpened(r.floor)} 「翼」で奥の扉へ渡れ！" : $"{FortressRules.DoorOpened(r.floor)} 奥の扉へ進め！";
        switch (r.floor)
        {
            case 1: return $"空を舞う天使駒を倒せ！（{r.floorKills} / {Floor1Angels} 体）";
            case 2: return $"天使駒をすべて倒せ！（{r.floorKills} / {SniperCells.Length + Floor2Warriors} 体）";
            case 3: return r.switches == 0 ? $"翼の飛車と角をすべて倒せ！（{r.floorKills} / {HishaCells.Length + KakuCells.Length} 体）" : r.switches == 1 ? $"{BossDefs.SkyGiant.PieceName}を倒せ！" : $"{BossDefs.SkyGiant.PieceName}をすべて倒せ！（{r.floorKills} / {Pits.Length} 体）";
            case 4: return $"{BossDefs.SkySentinel.PieceName}を倒せ！";
            case FortressRules.BossFloor: return $"{BossDefs.MainOf(def).PieceName}を倒せ！";
            default: return "";
        }
    }

    public static string UnlockText(int floor, BossDef def)
    {
        switch (floor)
        {
            case 1: return "床の外は空。「翼」と「弓矢」で戦え！";
            case 2: return "離れた床から、狙撃手がねらっている";
            case 3: return "四方の空から、何かが来る……";
            case 4: return "番人が待ち構えている";
            case FortressRules.BossFloor: return $"{BossDefs.MainOf(def).PieceName}が目を覚ます";
            default: return "";
        }
    }
}

public static partial class MoonEngine<TPiece> where TPiece : class
{
    static bool IsSkyFort(IBossHost<TPiece> h) => h.Boss.moon.skyFort > 0;

    // ------------------------------------------------------------
    //  階層の始め（EnterFloor から。盤を片付けて、王将を置いたあと）
    // ------------------------------------------------------------

    static void EnterSkyFloor(IBossHost<TPiece> h, int floor)
    {
        MoonState m = h.Boss.moon;
        switch (floor)
        {
            case 1:
            {
                // 盤の縁の空から、1 体ずつ（場所はばらばら）
                List<MatchSquare> edge = new List<MatchSquare>();
                foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder()) if (c.x == 0 || c.y == 0 || c.x == BoardCells.Size - 1 || c.y == BoardCells.Size - 1) edge.Add(c);
                for (int i = 0; i < SkyRules.Floor1Angels; i++) AddSkySpawn(h, PieceType.SkyAngel, TakeRandom(h, edge), SkyRules.Floor1StartSec + SkyRules.Floor1GapSec * i);
                break;
            }
            case 2:
            {
                foreach (MatchSquare c in SkyRules.SniperCells) AddSkySpawn(h, PieceType.SkySniper, c, SkyRules.Floor2StartSec);
                List<MatchSquare> far = new List<MatchSquare>();
                MatchSquare king = SkyRules.KingStart(floor);
                foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder())
                {
                    if (Dist(c.x, c.y, king.x, king.y) >= SkyRules.WarriorSpawnDist && IsOpenCell(h, c.x, c.y) && System.Array.IndexOf(SkyRules.SniperCells, c) < 0) far.Add(c);
                }
                for (int i = 0; i < SkyRules.Floor2Warriors; i++) AddSkySpawn(h, PieceType.SkyWarrior, TakeRandom(h, far), SkyRules.Floor2StartSec + SkyRules.Floor2GapSec * i);
                break;
            }
            case 3:
                for (int i = 0; i < SkyRules.HishaCells.Length; i++)
                {
                    AddSkySpawn(h, PieceType.SkyHisha, (m.oldFloor3 ? SkyRules.OldHishaCells : SkyRules.HishaCells)[i], SkyRules.SpawnWarnSec);
                    AddSkySpawn(h, PieceType.SkyKaku, (m.oldFloor3 ? SkyRules.OldKakuCells : SkyRules.KakuCells)[i], SkyRules.SpawnWarnSec);
                }
                break;
            case 4:
                SetBody(h, BossDefs.SkySentinel, BossDefs.SkySentinel.StartX, BossDefs.SkySentinel.StartY);
                break;
            case FortressRules.BossFloor:
                WakeMain(h);
                break;
        }
        m.roamNext = h.Now + Ticks(SkyRules.RoamSec);
    }

    static MatchSquare TakeRandom(IBossHost<TPiece> h, List<MatchSquare> list)
    {
        int i = BossEngine<TPiece>.Pick(h, list.Count);
        MatchSquare c = list[i];
        list.RemoveAt(i);
        return c;
    }

    // 天使駒が c に現れる予告（sec 秒後。予告の表示は SpawnWarnSec 秒前から）
    static void AddSkySpawn(IBossHost<TPiece> h, PieceType type, MatchSquare c, float sec)
    {
        MoonShot s = AddShot(h, MoonShotKind.Spawn, SkyRules.Spawn, new List<MatchSquare> { c }, sec);
        s.since = System.Math.Max(h.Now, s.at - Ticks(SkyRules.SpawnWarnSec));
        s.piece = type;
        s.to = c;
    }

    // 現れる：そのマスが塞がっていれば、いちばん近い空いたマスへ（現れるときに駒を傷つけることはない）
    static void FireSkySpawn(IBossHost<TPiece> h, MoonShot s)
    {
        MatchSquare? c = IsOpenAir(h, s.to.x, s.to.y) ? s.to : NearestOpen(h, s.to, !h.Boss.IsSky(s.to.x, s.to.y));
        if (c.HasValue)
        {
            SpawnSkyUnit(h, s.piece, c.Value);
            return;
        }
        s.since = h.Now;
        s.at = h.Now + Ticks(1f);
        h.Boss.moon.shots.Add(s);
    }

    static TPiece SpawnSkyUnit(IBossHost<TPiece> h, PieceType type, MatchSquare c)
    {
        TPiece q = BossEngine<TPiece>.Spawn(h, type, c.x, c.y, SkyRules.Spawn);
        if (q == null) return null;
        h.SetWing(q, true); // 天使駒はどれも翼状態（空に入れる・炎上や落とし穴を受けない）
        RaidState r = h.Raid;
        int n = r.floorSpawned++;
        MoonUnit u = new MoonUnit { serial = h.SerialOf(q), dir = -1, next = h.Now + Ticks(SkyRules.WarriorStepSec) };
        MinionData d = h.GetMinion(q);
        switch (type)
        {
            case PieceType.SkyAngel:
                d.Gunner = true;
                d.GunNext = h.Now + Ticks(SkyRules.ShotIntervalSec + SkyRules.ShotSec);
                u.next = h.Now + Ticks(SkyRules.AngelStepSec);
                break;
            case PieceType.SkySniper:
                // 第 2 階層の 4 体は、撃つ時刻を少しずつずらす
                d.Gunner = true;
                d.GunNext = h.Now + Ticks(SkyRules.ShotIntervalSec + SkyRules.ShotSec + (r.floor == 2 ? SkyRules.SniperGapSec * (n % SkyRules.SniperCells.Length) : 0f));
                break;
            case PieceType.SkyCherub:
                d.Gunner = true;
                d.GunNext = h.Now + Ticks(SkyRules.CherubIntervalSec + SkyRules.CherubShotSec);
                break;
            case PieceType.SkyHisha:
            case PieceType.SkyKaku:
                u.next = h.Now + Ticks(SkyRules.SlideStartSec + (r.floor == 3 ? SkyRules.SlideGapSec * n : 0f));
                break;
        }
        h.SetMinion(q, d);
        h.Boss.moon.units.Add(u);
        return q;
    }

    // ------------------------------------------------------------
    //  階層の進行（毎 tick）
    // ------------------------------------------------------------

    static void TickSkyFloor(IBossHost<TPiece> h)
    {
        MoonState m = h.Boss.moon;
        RaidState r = h.Raid;
        if (r.gateOpen || r.floor > 3 || m.phase == 2) return;
        if (m.phase == 0)
        {
            int alive = m.units.FindAll(u => BossEngine<TPiece>.FindBySerial(h, u.serial) != null).Count;
            r.floorAlive = alive;
            r.floorKills = r.floorSpawned - alive;
            if (alive > 0 || m.shots.Exists(s => s.kind == MoonShotKind.Spawn)) return;
            if (r.floor != 3)
            {
                OpenExit(h);
                return;
            }
            // 第 3 階層：空から巨天使が沸いてくる（版 19 までの棋譜は、駒の少ないほうの空から 1 体だけ）
            if (m.oldFloor3)
            {
                MatchSquare[] pits = SkyRules.OldPits;
                int[] n = { PiecesIn(h, GiantRules.Cells(pits[0].x, pits[0].y)).Count, PiecesIn(h, GiantRules.Cells(pits[1].x, pits[1].y)).Count };
                m.hover = pits[n[0] != n[1] ? (n[0] < n[1] ? 0 : 1) : BossEngine<TPiece>.Pick(h, pits.Length)];
            }
            m.phase = 1;
            m.spawnNext = h.Now + Ticks(SkyRules.GiantWaitSec);
            h.Emit(new BossEvent { Type = BossEventType.FloorProgress, At = m.oldFloor3 ? m.hover : new MatchSquare(4, 4), Text = "空がざわめく…" });
            return;
        }
        if (h.Now < m.spawnNext) return;
        if (!m.oldFloor3)
        {
            RaiseGiants(h);
            return;
        }
        MatchSquare c = m.hover;
        m.phase = 2;
        m.hover = MatchSquare.None;
        r.switches = 1;
        SetBody(h, BossDefs.SkyGiant, c.x - 1, c.y - 1);
        m.roamNext = h.Boss.ai.until; // 動き出すまでは、沸いた場所にとどまる
        foreach (TPiece q in PiecesIn(h, GiantRules.Cells(c.x, c.y))) BossEngine<TPiece>.Shove(h, q, 0, c.y < 4 ? 1 : -1); // 翼でそこを飛んでいた駒は、横へ押しのけられる
        h.Emit(new BossEvent { Type = BossEventType.FloorProgress, At = c, Text = $"{BossDefs.SkyGiant.PieceName}が現れた！" });
    }

    // 4 つの空から、巨天使が 1 体ずつ沸く。動き出す時刻は GiantGapSec ずつずらす（攻撃が重ならないように）
    static void RaiseGiants(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        RaidState r = h.Raid;
        BossDef def = BossDefs.SkyGiant;
        m.phase = 2;
        r.switches = 2;
        r.floorKills = 0;
        m.bodyNo = 1;
        m.bodyMax = SkyRules.Pits.Length;
        int wake = h.Now + Ticks(MoonRules.BodyWakeSec);
        for (int i = 1; i < SkyRules.Pits.Length; i++)
        {
            MatchSquare c = SkyRules.Pits[i];
            int at = wake + Ticks(SkyRules.GiantGapSec * i);
            m.bodies.Add(new SkyBody { no = i + 1, x = c.x - 1, y = c.y - 1, hp = def.Hp, ai = new BossAiState { until = at }, roamNext = at });
        }
        SetBody(h, def, SkyRules.Pits[0].x - 1, SkyRules.Pits[0].y - 1);
        m.roamNext = b.ai.until; // 動き出すまでは、沸いた場所にとどまる
        foreach (SkyBody o in m.bodies)
        {
            h.Emit(new BossEvent { Type = BossEventType.MoonBody, Body = o.no, Text = def.PieceName, At = new MatchSquare(o.x + 1, o.y + 1), Hp = o.hp, MaxHp = def.Hp });
        }
        foreach (MatchSquare c in SkyRules.Pits)
        {
            foreach (TPiece q in PiecesIn(h, GiantRules.Cells(c.x, c.y))) BossEngine<TPiece>.Shove(h, q, 0, c.y < 4 ? 1 : -1); // 翼でそこを飛んでいた駒は、横へ押しのけられる
        }
        h.Emit(new BossEvent { Type = BossEventType.FloorProgress, At = new MatchSquare(4, 4), Text = $"{def.PieceName}が {m.bodyMax} 体現れた！" });
    }

    // 前の tick から今までに倒れた巨天使を片付ける（最後の 1 体は、ほかの途中のボスと同じ BodyDown が片付けて、出口を開ける）
    static void ClearFallenGiants(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        for (int i = m.bodies.Count - 1; i >= 0; i--)
        {
            SkyBody o = m.bodies[i];
            if (o.hp > 0) continue;
            m.bodies.RemoveAt(i);
            h.Raid.floorKills++;
            h.Emit(new BossEvent { Type = BossEventType.TelegraphEnd, Body = o.no });
            h.Emit(new BossEvent { Type = BossEventType.MoonBodyDown, Body = o.no, Text = b.Def.PieceName, At = new MatchSquare(o.x + b.h / 2, o.y + b.w / 2), Hits = h.Raid.floor });
            h.Emit(new BossEvent { Type = BossEventType.FloorProgress, At = new MatchSquare(o.x + b.h / 2, o.y + b.w / 2), Text = $"{b.Def.PieceName}を倒した（{h.Raid.floorKills} / {m.bodyMax} 体）" });
        }
    }

    // 巨天使：ほかの巨天使が狙い始めたばかりなら、GiantApartSec あくまで待つ（続けて出すと決まっている技は待たない）。
    // 盾を構えている巨天使がいれば、そのあとのシールドバッシュを狙い始めるまで待つ（バッシュが重ならないように）
    static void SpaceOut(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        if (b.ai.phase != BossAiState.Cooldown || h.Now < b.ai.until || b.moon.forced.Length > 0) return;
        foreach (SkyBody o in b.moon.bodies)
        {
            if (o.hp <= 0) continue;
            if (o.forced.Length > 0 || (o.ai.phase == BossAiState.Acting && o.ai.attack == BossAttacks.SkyGuard.Id)) b.ai.until = System.Math.Max(b.ai.until, h.Now + 1);
            else if (o.ai.phase == BossAiState.Telegraph) b.ai.until = System.Math.Max(b.ai.until, o.ai.until - Ticks(SkyRules.AttackSec - SkyRules.GiantApartSec));
        }
    }

    // 王将 (kx, ky) の隣にいる、ほかの巨天使が GiantNear 体以上か
    static bool IsCrowded(BossState b, int kx, int ky)
    {
        int n = 0;
        foreach (SkyBody o in b.moon.bodies) if (o.hp > 0 && SpanTo(b, o.x, o.y, kx, ky) < 200) n++;
        return n >= SkyRules.GiantNear;
    }

    // ------------------------------------------------------------
    //  天使駒
    // ------------------------------------------------------------

    static void TickSkyUnit(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        switch (h.TypeOf(q))
        {
            case PieceType.SkyAngel:
                TickSkyShooter(h, q, SkyRules.ShotIntervalSec, SkyRules.ShotSec, SkyRules.ShotLockSec, SkyRules.AngelBow);
                if (h.IsAlive(q)) FlyAngel(h, q, ref u);
                break;
            case PieceType.SkySniper: TickSkyShooter(h, q, SkyRules.ShotIntervalSec, SkyRules.ShotSec, SkyRules.ShotLockSec, SkyRules.UnitSnipe); break;
            case PieceType.SkyCherub: TickSkyShooter(h, q, SkyRules.CherubIntervalSec, SkyRules.CherubShotSec, SkyRules.CherubShotSec, SkyRules.CherubShot); break;
            case PieceType.SkyWarrior: TickWarrior(h, q, ref u); break;
            case PieceType.SkyHisha:
            case PieceType.SkyKaku: TickSkySlide(h, q, ref u); break;
        }
    }

    // 弓・狙撃：interval 秒休み、shot 秒前から駒を狙い、lockSec 秒前に照準が止まる（shot と同じなら、狙ったときから動かない）
    static void TickSkyShooter(IBossHost<TPiece> h, TPiece q, float interval, float shot, float lockSec, string attack)
    {
        MinionData g = h.GetMinion(q);
        if (!g.Aim.active)
        {
            if (h.Now < g.GunNext - Ticks(shot)) return;
            g.Aim = BossEngine<TPiece>.CreateAim(h);
            g.Aim.locked = lockSec >= shot;
        }
        else if (h.Now >= g.GunNext)
        {
            bool had = g.Aim.hasCell;
            MatchSquare cell = g.Aim.Cell;
            g.Aim = default;
            g.GunNext = h.Now + Ticks(interval + shot);
            h.SetMinion(q, g);
            BossEngine<TPiece>.EmitGunnerAim(h, q, g.Aim);
            if (had) Snipe(h, new MatchSquare(h.XOf(q), h.YOf(q)), cell, attack, q);
            return;
        }
        else
        {
            if (g.Aim.locked) return;
            bool moved = BossEngine<TPiece>.FollowAim(h, ref g.Aim);
            g.Aim.locked = h.Now >= g.GunNext - Ticks(lockSec);
            if (!moved && !g.Aim.locked) return;
        }
        h.SetMinion(q, g);
        BossEngine<TPiece>.EmitGunnerAim(h, q, g.Aim);
    }

    // 弓の天使駒：王将へ飛んで近づき、AngelKeep マスの距離を保つ。床のある階層では、床に降りずに空にとどまる
    static void FlyAngel(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        if (h.Now < u.next) return;
        u.next = h.Now + Ticks(SkyRules.AngelStepSec);
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        if (king == null) return;
        int x = h.XOf(q), y = h.YOf(q), kx = h.XOf(king), ky = h.YOf(king);
        int now = AngelCost(x, y, kx, ky), best = now;
        bool stayInSky = h.Boss.moon.sky;
        List<MatchSquare> list = new List<MatchSquare>();
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            int nx = x + d[0], ny = y + d[1];
            if (!IsOpenAir(h, nx, ny) || (stayInSky && !h.Boss.IsSky(nx, ny))) continue;
            int cost = AngelCost(nx, ny, kx, ky);
            if (cost > best || cost >= now) continue;
            if (cost < best) list.Clear();
            best = cost;
            list.Add(new MatchSquare(nx, ny));
        }
        if (list.Count == 0) return;
        MatchSquare to = list[BossEngine<TPiece>.Pick(h, list.Count)];
        h.Emit(new BossEvent { Type = BossEventType.MinionStep, Piece = q, From = new MatchSquare(x, y), To = to });
        h.Relocate(q, to.x, to.y);
    }

    // 王将との距離が AngelKeep からどれだけ離れているか（近すぎるのも避ける）
    static int AngelCost(int x, int y, int kx, int ky)
    {
        int d = Dist(x, y, kx, ky);
        if (d < SkyRules.AngelKeep) return (SkyRules.AngelKeep - d) * 100;
        return d == SkyRules.AngelKeep ? 0 : (d - SkyRules.AngelKeep) * 100 + System.Math.Abs(x - kx) + System.Math.Abs(y - ky);
    }

    // 戦士型：床の上を歩いて近い駒に寄り、届くところに来たら、予告してから剣（向いた側の 3 マス）で斬る
    static void TickWarrior(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        MinionData d = h.GetMinion(q);
        int x = h.XOf(q), y = h.YOf(q);
        if (!d.Planned && h.Now >= u.next - Ticks(SkyRules.WarriorWarnSec))
        {
            TPiece t = Nearest(h, x, y, 1);
            if (t != null)
            {
                DirTo(x, y, h.XOf(t), h.YOf(t), out int dx, out int dy);
                AddShot(h, MoonShotKind.Hit, SkyRules.UnitSword, SwordCells(x, y, dx, dy), SkyRules.SwordSec, q);
                u.next = h.Now + Ticks(SkyRules.SwordSec + SkyRules.WarriorRestSec);
                return;
            }
            MatchSquare? to = WalkStep(h, x, y);
            d.Planned = true;
            d.HasTo = to.HasValue;
            d.ToX = to.HasValue ? to.Value.x : -1;
            d.ToY = to.HasValue ? to.Value.y : -1;
            h.SetMinion(q, d);
            EmitPlan(h, q, d, SkyRules.WarriorWarnSec);
        }
        if (h.Now < u.next) return;
        MatchSquare? go = d.HasTo ? new MatchSquare(d.ToX, d.ToY) : (MatchSquare?)null;
        u.next = h.Now + Ticks(SkyRules.WarriorStepSec);
        ClearPlan(ref d);
        h.SetMinion(q, d);
        if (!go.HasValue || Dist(go.Value.x, go.Value.y, x, y) != 1 || !IsOpenCell(h, go.Value.x, go.Value.y)) return;
        h.Emit(new BossEvent { Type = BossEventType.MinionStep, Piece = q, From = new MatchSquare(x, y), To = go.Value });
        h.Relocate(q, go.Value.x, go.Value.y);
    }

    // 床の上を歩いて、いちばん近いプレイヤーの駒（床の道のりで数える）へ寄る 1 歩（なければ null）。
    // まっすぐ寄ると「田」の角で行き止まりになるので、駒のほうから床を広げて道のりを測る
    static MatchSquare? WalkStep(IBossHost<TPiece> h, int x, int y)
    {
        int[] far = new int[BoardCells.Size * BoardCells.Size];
        for (int i = 0; i < far.Length; i++) far[i] = int.MaxValue;
        Queue<MatchSquare> next = new Queue<MatchSquare>();
        foreach (TPiece t in BossEngine<TPiece>.AimCandidates(h))
        {
            MatchSquare c = new MatchSquare(h.XOf(t), h.YOf(t));
            far[GameHelper.CalcPanelNum(c.x, c.y)] = 0;
            next.Enqueue(c);
        }
        while (next.Count > 0)
        {
            MatchSquare c = next.Dequeue();
            int step = far[GameHelper.CalcPanelNum(c.x, c.y)] + 1;
            foreach (int[] d in BossEngine<TPiece>.Dirs)
            {
                int nx = c.x + d[0], ny = c.y + d[1];
                if (!In(nx, ny) || h.IsBlocked(nx, ny) || h.Boss.IsSky(nx, ny) || h.Boss.Covers(nx, ny)) continue;
                int i = GameHelper.CalcPanelNum(nx, ny);
                if (far[i] <= step) continue;
                far[i] = step;
                next.Enqueue(new MatchSquare(nx, ny));
            }
        }
        int now = far[GameHelper.CalcPanelNum(x, y)], best = now;
        List<MatchSquare> list = new List<MatchSquare>();
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            int nx = x + d[0], ny = y + d[1];
            if (!IsOpenCell(h, nx, ny)) continue;
            int step = far[GameHelper.CalcPanelNum(nx, ny)];
            if (step > best || step == int.MaxValue) continue;
            if (step < best) list.Clear();
            best = step;
            list.Add(new MatchSquare(nx, ny));
        }
        return list.Count > 0 ? list[BossEngine<TPiece>.Pick(h, list.Count)] : (MatchSquare?)null;
    }

    // 翼の飛車型・角行型：走る線を予告してから、線の先まで飛ぶ（空も床も通る。当たり方は月面要塞の竜王型・竜馬型と同じ FireSlide）
    static void TickSkySlide(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        if (h.Now < u.next) return;
        u.next = h.Now + Ticks(SkyRules.SlideEverySec);
        bool rook = h.TypeOf(q) == PieceType.SkyHisha;
        List<List<MatchSquare>> options = new List<List<MatchSquare>>();
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            if ((d[0] == 0 || d[1] == 0) != rook) continue;
            List<MatchSquare> ray = Line(h, h.XOf(q), h.YOf(q), d[0], d[1], BoardCells.Size);
            if (ray.Count > 0) options.Add(ray);
        }
        if (options.Count == 0) return;
        List<MatchSquare> path = options[BossEngine<TPiece>.PickAimed(h, options, o => o)];
        MoonShot s = AddShot(h, MoonShotKind.Slide, SkyRules.Slide, path, SkyRules.SlideSec, q);
        s.to = path[path.Count - 1];
    }

    // ------------------------------------------------------------
    //  巨天使・番人・天空王：体の大きさ（1×1・3×3）に合わせた範囲
    // ------------------------------------------------------------

    // 体の四角から (x, y) までの距離（隣が 1）
    static int Gap(BossState b, int x, int y) => Dist(
        System.Math.Max(b.x, System.Math.Min(b.x + b.h - 1, x)), System.Math.Max(b.y, System.Math.Min(b.y + b.w - 1, y)), x, y);

    // 体にいちばん近いプレイヤーの駒（maxGap 以内。同じ近さなら王将。いなければ null）
    static TPiece NearestToBody(IBossHost<TPiece> h, int maxGap)
    {
        TPiece best = null;
        int bestD = int.MaxValue;
        foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder())
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (!IsPlayerPiece(h, q)) continue;
            int gap = Gap(h.Boss, c.x, c.y), d = gap * 2 - (h.TypeOf(q) == PieceType.King ? 1 : 0);
            if (gap > maxGap || d >= bestD) continue;
            bestD = d;
            best = q;
        }
        return best;
    }

    // 体から (x, y) への向き。1×1 は 8 方向、3×3 は体の 4 辺のうち (x, y) のある側
    static int[] SideOf(BossState b, int x, int y)
    {
        if (b.w == 1) return DirArray(b.x, b.y, x, y);
        int dx = x < b.x ? x - b.x : x >= b.x + b.h ? x - (b.x + b.h - 1) : 0;
        int dy = y < b.y ? y - b.y : y >= b.y + b.w ? y - (b.y + b.w - 1) : 0;
        if (dx == 0 && dy == 0) return new[] { -1, 0 };
        return System.Math.Abs(dx) >= System.Math.Abs(dy) ? new[] { System.Math.Sign(dx), 0 } : new[] { 0, System.Math.Sign(dy) };
    }

    // 3×3 の体の辺（向き d）から先へ depth マス。lane：体の何列目か（from 〜 to。0〜2 が体の幅で、はみ出してもよい）
    static List<MatchSquare> Ahead(BossState b, int[] d, int depth, int from, int to)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        for (int k = 1; k <= depth; k++)
        {
            for (int lane = from; lane <= to; lane++)
            {
                int x = d[0] != 0 ? (d[0] > 0 ? b.x + b.h - 1 + k : b.x - k) : b.x + lane;
                int y = d[0] != 0 ? b.y + lane : (d[1] > 0 ? b.y + b.w - 1 + k : b.y - k);
                if (In(x, y)) res.Add(new MatchSquare(x, y));
            }
        }
        return res;
    }

    // 体が (bx, by) にいるときの、まわり 1 マス（体のマスは除く）
    static List<MatchSquare> RingOf(BossState b, int bx, int by)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        for (int x = bx + b.h; x >= bx - 1; x--)
        {
            for (int y = by - 1; y <= by + b.w; y++) if (In(x, y) && !b.CoversAt(bx, by, x, y)) res.Add(new MatchSquare(x, y));
        }
        return res;
    }

    // 縦斬りの範囲：1×1 は届く駒のいる向きへまっすぐ LongReach マス、3×3 は駒のいる列をまっすぐ BigLongReach マス（届く駒がいなければ null）
    static List<MatchSquare> LongCells(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        if (b.w == 1)
        {
            int[] d = LongSwordDir(h);
            return d != null ? Line(h, b.x, b.y, d[0], d[1], SkyRules.LongReach) : null;
        }
        List<List<MatchSquare>> options = new List<List<MatchSquare>>();
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            if (d[0] != 0 && d[1] != 0) continue;
            for (int lane = 0; lane < b.w; lane++)
            {
                List<MatchSquare> cells = Ahead(b, d, SkyRules.BigLongReach, lane, lane);
                if (PiecesIn(h, cells).Count > 0) options.Add(cells);
            }
        }
        return options.Count > 0 ? options[BossEngine<TPiece>.PickAimed(h, options, o => o)] : null;
    }

    // 攻撃の合間に、王将へ 1 マスずつ寄る（駒は踏まない）。番人は床の上だけ、3×3 の体は空の上も飛ぶ
    static void SkyRoam(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        if (b.ai.phase != BossAiState.Cooldown || m.forced.Length > 0 || h.Now < m.roamNext) return;
        m.roamNext = h.Now + Ticks(SkyRules.RoamSec);
        TPiece t = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        if (t == null) return;
        int tx = h.XOf(t), ty = h.YOf(t), gap = Gap(b, tx, ty);
        if (gap <= (IsCrowded(b, tx, ty) ? SkyRules.GiantStandoff : 1)) return;
        int now = SpanTo(b, b.x, b.y, tx, ty), best = now;
        List<int[]> ok = new List<int[]>();
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            int nx = b.x + d[0], ny = b.y + d[1];
            bool free = true;
            foreach (MatchSquare c in BossEngine<TPiece>.BossCells(b, nx, ny))
            {
                if (b.CoversOwn(c.x, c.y)) continue;
                if (b.w == 1 ? !IsOpenCell(h, c.x, c.y) : !IsOpenAir(h, c.x, c.y)) { free = false; break; }
            }
            if (!free) continue;
            int span = SpanTo(b, nx, ny, tx, ty);
            if (span >= now || span > best) continue;
            if (span < best) ok.Clear();
            best = span;
            ok.Add(d);
        }
        if (ok.Count == 0) return;
        int[] go = ok[BossEngine<TPiece>.Pick(h, ok.Count)];
        BossEngine<TPiece>.MoveBoss(h, go[0], go[1], "");
        BossEngine<TPiece>.FaceToward(h, t);
    }

    static int SpanTo(BossState b, int bx, int by, int tx, int ty)
    {
        int dx = System.Math.Max(0, System.Math.Max(bx - tx, tx - (bx + b.h - 1))), dy = System.Math.Max(0, System.Math.Max(by - ty, ty - (by + b.w - 1)));
        return System.Math.Max(dx, dy) * 100 + dx + dy;
    }

    // ------------------------------------------------------------
    //  攻撃（BossEngine の状態機械から。CanUse・AttackCells・Apply・BeginLasting・LastingTick・EndLasting の天空要塞の分）
    // ------------------------------------------------------------

    static bool CanUseSky(IBossHost<TPiece> h, string id)
    {
        switch (id)
        {
            case "skySword":
            case "skySpin":
            case "skyFlurry": return NearestToBody(h, 1) != null;
            case "skyLongSword": return LongCells(h) != null;
            case "skySummon": return Count(h, PieceType.SkyCherub) + SkyRules.CherubMax <= SkyRules.CherubKeep;
            case "skyForge":
            {
                int n = 0;
                foreach (PieceType t in SkyRules.Forges) n += Count(h, t);
                return n < SkyRules.ForgeKeep;
            }
            default: return true;
        }
    }

    static List<MatchSquare> SkyAttackCells(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        int kx = king != null ? h.XOf(king) : 0, ky = king != null ? h.YOf(king) : 4;
        switch (atk.Id)
        {
            case "skySword":
            case "skyFlurry":
            {
                TPiece t = NearestToBody(h, 1) ?? king;
                int[] d = t != null ? SideOf(b, h.XOf(t), h.YOf(t)) : new[] { -1, 0 };
                if (b.w == 1) return SwordCells(b.x, b.y, d[0], d[1]);
                if (atk.Id == "skySword") return Ahead(b, d, 2, -1, b.w); // 横薙ぎ：前の 5×2
                return Ahead(b, d, 1, 0, b.w - 1);                       // めった斬り：前の 3 マス
            }
            case "skyLongSword":
            {
                List<MatchSquare> cells = LongCells(h);
                if (cells != null) return cells;
                int[] d = SideOf(b, kx, ky);
                return b.w == 1 ? Line(h, b.x, b.y, d[0], d[1], SkyRules.LongReach) : Ahead(b, d, SkyRules.BigLongReach, 1, 1);
            }
            case "skyPhalanx":
                return ThrustCells(h, kx, ky);
            case "skyBash":
            {
                // 王将の側へまっすぐ BashReach マスまで（立てるところまで）。範囲は通り道と行き先
                int[] d = DirArray(b.x + b.h / 2, b.y + b.w / 2, kx, ky);
                int k = 0;
                while (k < SkyRules.BashReach && CanSkyStand(h, b.x + d[0] * (k + 1), b.y + d[1] * (k + 1))) k++;
                b.ai.hasNext = k > 0;
                if (k == 0) return RingOf(b, b.x, b.y); // 端に追いつめられて動けない：その場で盾を振り回す
                b.ai.next = new MatchSquare(b.x + d[0] * k, b.y + d[1] * k);
                return BossEngine<TPiece>.DashCells(b, b.ai.next.x, b.ai.next.y).FindAll(c => !b.CoversAt(b.x, b.y, c.x, c.y));
            }
            case "skySpin":
            case "skySpinMove":
                return RingOf(b, b.x, b.y);
            case "skyBow":
                b.ai.aim = BossEngine<TPiece>.CreateAim(h);
                return b.ai.aim.hasCell ? new List<MatchSquare> { b.ai.aim.Cell } : new List<MatchSquare>();
            case "skySummon":
            {
                // 上のほう（四段目より奥）の空いたマスへ、1〜2 体が降りてくる
                List<MatchSquare> cand = new List<MatchSquare>();
                foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder()) if (c.x >= 5 && IsOpenCell(h, c.x, c.y)) cand.Add(c);
                List<MatchSquare> res = new List<MatchSquare>();
                int n = 1 + BossEngine<TPiece>.Pick(h, SkyRules.CherubMax);
                while (res.Count < n && cand.Count > 0) res.Add(TakeRandom(h, cand));
                return res;
            }
            case "skyForge":
            {
                // 体から 2 マス以内の空いたマス
                List<MatchSquare> cand = new List<MatchSquare>();
                foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder()) if (Gap(b, c.x, c.y) <= 2 && IsOpenCell(h, c.x, c.y)) cand.Add(c);
                return cand.Count > 0 ? new List<MatchSquare> { TakeRandom(h, cand) } : new List<MatchSquare>();
            }
            default: // 飛び立つ・盾
                return null;
        }
    }

    // ファランクスの突き：1×1 は王将の側へまっすぐ 3 マス、3×3 は前の 3×2 マス
    static List<MatchSquare> ThrustCells(IBossHost<TPiece> h, int kx, int ky)
    {
        BossState b = h.Boss;
        int[] d = SideOf(b, kx, ky);
        return b.w == 1 ? Line(h, b.x, b.y, d[0], d[1], SkyRules.LongReach) : Ahead(b, d, 2, 0, b.w - 1);
    }

    static void ApplySky(IBossHost<TPiece> h, BossAttackDef atk, List<MatchSquare> cells)
    {
        BossState b = h.Boss;
        switch (atk.Id)
        {
            case "skyBash":
                if (b.ai.hasNext && CanSkyStand(h, b.ai.next.x, b.ai.next.y)) BossEngine<TPiece>.JumpBoss(h, b.ai.next.x, b.ai.next.y, atk.Id, cells);
                else BossEngine<TPiece>.HitCells(h, cells, atk.Id);
                return;
            case "skyBow":
                if (cells.Count == 0) return;
                h.Emit(new BossEvent { Type = BossEventType.MoonFire, Attack = atk.Id, From = Center(b), At = cells[0], Cells = new List<MatchSquare>(cells) });
                BossEngine<TPiece>.HitCells(h, cells, atk.Id);
                return;
            case "skySummon":
            case "skyForge":
                foreach (MatchSquare c in cells)
                {
                    MatchSquare? to = IsOpenCell(h, c.x, c.y) ? c : NearestOpen(h, c, true);
                    if (to.HasValue) SpawnSkyUnit(h, atk.Id == "skySummon" ? PieceType.SkyCherub : SkyRules.Forges[BossEngine<TPiece>.Pick(h, SkyRules.Forges.Length)], to.Value);
                }
                return;
            default:
                BossEngine<TPiece>.HitCells(h, cells, atk.Id);
                return;
        }
    }

    static void BeginSkyLasting(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        switch (atk.Id)
        {
            case "skyPhalanx":
                m.count = SkyRules.ThrustCount;
                BossEngine<TPiece>.HitCells(h, b.ai.cells, atk.Id);
                m.count--;
                break;
            case "skySpinMove":
                m.count = SkyRules.SpinCount;
                BossEngine<TPiece>.HitCells(h, b.ai.cells, atk.Id);
                break;
            case "skyFlash":
            case "skyFly":
                m.count = atk.Id == "skyFlash" ? 1 : int.MaxValue;
                m.airborne = true;
                m.hover = Center(b);
                h.Emit(new BossEvent { Type = BossEventType.MoonWarp, Attack = atk.Id, From = Center(b), To = MatchSquare.None, Text = "飛び立つ" });
                break;
        }
        PlanSkyLasting(h, atk);
    }

    // 続く行動の、次の 1 回を決めて表示する
    static void PlanSkyLasting(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        b.ai.hasNext = false;
        b.ai.hasCells = false;
        b.ai.cells = new List<MatchSquare>();
        if (m.count <= 0)
        {
            b.ai.nextAt = -1;
            return;
        }
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        int kx = king != null ? h.XOf(king) : 0, ky = king != null ? h.YOf(king) : 4;
        if (atk.Id == "skyFly")
        {
            // 飛び回る：王将の上あたりを、マスからマスへ（盤にはいないので、攻撃も当たり判定もない）
            List<MatchSquare> cand = new List<MatchSquare>();
            foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder()) if (c != m.hover && Dist(c.x, c.y, kx, ky) <= 3) cand.Add(c);
            if (cand.Count > 0) m.hover = TakeRandom(h, cand);
            b.ai.nextAt = h.Now + Ticks(SkyRules.FlyEverySec);
            return;
        }
        float sec;
        List<MatchSquare> cells;
        switch (atk.Id)
        {
            case "skyPhalanx":
                sec = SkyRules.ThrustEverySec;
                BossEngine<TPiece>.FaceToward(h, king);
                cells = ThrustCells(h, kx, ky);
                break;
            case "skyFlash":
            {
                // 1 段（1×9）か 1 筋（9×1）のどれか
                sec = SkyRules.AttackSec;
                List<List<MatchSquare>> lines = AllLines();
                cells = lines[BossEngine<TPiece>.PickAimed(h, lines, o => o)];
                break;
            }
            default:
            {
                // 旋回移動：王将の方へ 1 マス（塞がっていれば、その場で回る）
                sec = SkyRules.SpinEverySec;
                int[] d = DirArray(b.x + b.h / 2, b.y + b.w / 2, kx, ky);
                foreach (int[] way in new[] { d, new[] { d[0], 0 }, new[] { 0, d[1] } })
                {
                    if ((way[0] == 0 && way[1] == 0) || !CanSkyStand(h, b.x + way[0], b.y + way[1])) continue;
                    b.ai.hasNext = true;
                    b.ai.next = new MatchSquare(b.x + way[0], b.y + way[1]);
                    break;
                }
                cells = RingOf(b, b.x, b.y);
                if (b.ai.hasNext)
                {
                    cells = RingOf(b, b.ai.next.x, b.ai.next.y);
                    cells.AddRange(BossEngine<TPiece>.BossCells(b, b.ai.next.x, b.ai.next.y));
                }
                break;
            }
        }
        b.ai.nextAt = h.Now + Ticks(sec);
        b.ai.hasCells = true;
        b.ai.cells = cells;
        h.Emit(new BossEvent { Type = BossEventType.StepWarn, Attack = atk.Id, Sec = sec, HasTo = b.ai.hasNext, To = b.ai.next, Cells = new List<MatchSquare>(cells) });
    }

    static void SkyLastingTick(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        if (b.ai.nextAt < 0 || h.Now < b.ai.nextAt) return;
        if (atk.Id != "skyFly")
        {
            List<MatchSquare> cells = b.ai.cells;
            TPiece trampled = null;
            if (atk.Id == "skyFlash") h.Emit(new BossEvent { Type = BossEventType.MoonFire, Attack = atk.Id, From = cells[0], At = cells[cells.Count - 1], Cells = new List<MatchSquare>(cells) });
            if (atk.Id == "skySpinMove" && b.ai.hasNext && CanSkyStand(h, b.ai.next.x, b.ai.next.y))
            {
                // 踏まれた王将は攻撃を受けて押し出される。同じ 1 歩の回転斬りには、もう当たらない
                TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
                if (king != null && !b.CoversOwn(h.XOf(king), h.YOf(king)) && b.CoversAt(b.ai.next.x, b.ai.next.y, h.XOf(king), h.YOf(king))) trampled = king;
                BossEngine<TPiece>.MoveBoss(h, b.ai.next.x - b.x, b.ai.next.y - b.y, atk.Id);
                cells = RingOf(b, b.x, b.y);
            }
            BossEngine<TPiece>.HitCells(h, cells, atk.Id, trampled);
            m.count--;
        }
        PlanSkyLasting(h, atk);
    }

    static void EndSkyLasting(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        m.count = 0;
        if (atk.Id == "skyGuard") m.forced = "skyBash"; // 盾のあとは、すぐにシールドバッシュ
        if (m.airborne)
        {
            // 一閃は元のマスへ戻り、飛び回ったあとは別の床へ降りる（塞がっていれば、いちばん近い床へ）
            MatchSquare back = new MatchSquare(b.x, b.y);
            MatchSquare? to = atk.Id == "skyFly" ? FreeCell(h, 2) ?? FreeCell(h, 1) : IsOpenCell(h, back.x, back.y) ? back : NearestOpen(h, back, true);
            if (to.HasValue)
            {
                b.x = to.Value.x;
                b.y = to.Value.y;
            }
            m.airborne = false;
            m.hover = MatchSquare.None;
            BossEngine<TPiece>.FaceToward(h, BossEngine<TPiece>.FindKing(h, PlayerType.Player1));
            h.Emit(new BossEvent { Type = BossEventType.MoonWarp, Attack = atk.Id, From = MatchSquare.None, To = new MatchSquare(b.x, b.y), Text = "降り立つ" });
        }
        h.Emit(new BossEvent { Type = BossEventType.StepWarn, Cells = new List<MatchSquare>(), Sec = 0f });
    }

    // めった斬りを受けた駒（盾・無敵で防いだときは除く）は、魔法「翼」の翼状態を失う。空の上にいたら、いちばん近い床へ落ちる
    public static void StripWing(IBossHost<TPiece> h, TPiece q)
    {
        if (!h.IsAlive(q) || !h.SetWing(q, false)) return;
        MatchSquare at = new MatchSquare(h.XOf(q), h.YOf(q));
        h.Emit(new BossEvent { Type = BossEventType.WingLost, Piece = q, At = at });
        if (h.Boss.IsSky(at.x, at.y) && !h.HasWing(q)) BossEngine<TPiece>.Shove(h, q, 0, 0);
    }

    // ------------------------------------------------------------
    //  盤を読む
    // ------------------------------------------------------------

    // 盤上のボスが (x, y) に立てるか（1×1 の番人は床の上だけ。3×3 の巨天使は、翼で空の上にもいられる）
    static bool CanSkyStand(IBossHost<TPiece> h, int x, int y) => BossEngine<TPiece>.CanBossStand(h, x, y) && (h.Boss.w > 1 || !h.Boss.IsSky(x, y));

    // 翼のある敵が入れるマスか（空も含めて、駒もボスも壁もないマス）
    static bool IsOpenAir(IBossHost<TPiece> h, int x, int y) => In(x, y) && h.PieceAt(x, y) == null && !h.IsBlocked(x, y) && !h.Boss.Covers(x, y);

    // c にいちばん近い空いたマス（floorOnly なら床だけ。なければ null）
    static MatchSquare? NearestOpen(IBossHost<TPiece> h, MatchSquare c, bool floorOnly)
    {
        MatchSquare? best = null;
        int bestD = int.MaxValue;
        foreach (MatchSquare q in BossEngine<TPiece>.BoardOrder())
        {
            if (floorOnly ? !IsOpenCell(h, q.x, q.y) : !IsOpenAir(h, q.x, q.y)) continue;
            int d = BossEngine<TPiece>.ShoveDistance(q.x, q.y, c.x, c.y);
            if (d >= bestD) continue;
            bestD = d;
            best = q;
        }
        return best;
    }

    // 9 つの段（1×9）と 9 つの筋（9×1）
    static List<List<MatchSquare>> AllLines()
    {
        List<List<MatchSquare>> lines = new List<List<MatchSquare>>();
        for (int i = 0; i < BoardCells.Size; i++)
        {
            List<MatchSquare> row = new List<MatchSquare>(), column = new List<MatchSquare>();
            for (int k = 0; k < BoardCells.Size; k++)
            {
                row.Add(new MatchSquare(i, k));
                column.Add(new MatchSquare(BoardCells.Size - 1 - k, i));
            }
            lines.Add(row);
            lines.Add(column);
        }
        return lines;
    }
}

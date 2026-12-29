using System.Collections.Generic;

// 月面要塞（要塞の EX-HARD。BossDef.IsMoon）の階層と、ホログラムの守護プログラムの動き。ほかの要塞は Match/FortressEngine.cs。
// 対局（GamePiece）と盤面のシミュレーション（SnapshotPiece）の両方が、BossEngine と同じく IBossHost を通して同じこのエンジンを使う。
//
//  共通  ：魔法と錬成は、はじめからすべて使える。盤の外の 4 つの角のビットが錬成した駒（いなければ王将）を狙い撃つ（階層ごとに 1 つずつ減る。出口が開くと止まる）。
//          目標を果たすと出口（5一。第 3 階層は中央）が開き、その右のマスに回復アイテム（王将の HP ＋ 超常魔法をもう一度）が出る
//  第 1 階層：巨人型を 10 体倒す（盤上は 3 体まで。倒すと上から補充）。縦に行き来して踏みつけ、ときどき 3×3 のボムを投げる
//  第 2 階層：中央の動力源（3×3・HP 50）を壊す。壊すまで守護プログラム（剣・狙撃手・盾・槍）が沸き続け、壊すと残骸が残って、残った駒は動かなくなる
//  第 3 階層：3×3 の床だけの大空洞。床は中央の守護プログラム（3×3・HP 100）のまわりを回り続ける。倒すと中央に床が現れる
//  第 4 階層：中央から始まり、竜王型（上下左右の奥）・竜馬型（四隅）を全滅させると、番人（1×1・HP 75）がランダムなマスに現れる
//  第 5 階層：月王（HP 300）。攻撃の定義は BossAttacks（moon～）
//
// 盤の上のボスは BossState 1 つだけで、階層に合わせて定義（BossDefs.MoonCore など）を替える（SetBody）。予告つきの攻撃は MoonState.shots に入れ、時刻が来たら当てる
public static class MoonRules
{
    // ---- 盤の外のビット
    public static readonly MatchSquare[] Corners = { new MatchSquare(9, 9), new MatchSquare(9, -1), new MatchSquare(-1, 9), new MatchSquare(-1, -1) }; // 北東・北西・南東・南西
    public static readonly string[] CornerNames = { "北東", "北西", "南東", "南西" };
    public static int BitsOn(int floor) => floor >= 1 && floor <= 4 ? 5 - floor : 0; // 第 1 階層 4 つ 〜 第 4 階層 1 つ
    public const float BitIntervalSec = 5f;    // 撃つ間隔（狙い始めてから当たるまでも同じ）
    public const float BitLockSec = 3f;        // 当たるこの秒数前に、照準が止まる
    public const float BitGapSec = 1.25f;      // ビットごとのずれ（同時に撃たない）
    public const float BitStartSec = 1.5f;     // 階層に着いてから、最初に狙い始めるまで

    // ---- 出口と回復アイテム
    public const float ExitDelaySec = 1f;      // 出口が開いてから、入れるようになるまで（出口のマスに立っていても、いきなり飛ばされないように）
    public static MatchSquare ExitOf(int floor) => floor == 3 ? new MatchSquare(4, 4) : new MatchSquare(BoardCells.Size - 1, 4); // 第 3 階層は中央、ほかは 5一
    public static MatchSquare ItemOf(int floor) => new MatchSquare(ExitOf(floor).x, ExitOf(floor).y + 1);                         // 出口の右のマス
    public static MatchSquare KingStart(int floor) => floor == 4 ? new MatchSquare(4, 4) : floor == 3 ? new MatchSquare(1, 4) : new MatchSquare(0, 4);

    // ---- 第 1 階層：巨人型
    public const int Floor1Kills = 10;
    public const int Floor1MaxAlive = 3;
    public static readonly int[] GiantLanes = { 4, 1, 7 };  // 縦に動く列（中央の筋）
    public const int GiantTopX = 7, GiantBottomX = 2;       // 行き来する中央の段（いちばん手前の段までは来ない）
    public const float GiantStepSec = 1.8f, GiantWarnSec = 0.9f;
    public const float GiantSpawnSec = 1.5f;                // 現れる場所の予告
    public const float BombEverySec = 6f, BombSec = 2f;     // ボムを投げるか決める間隔・投げてから爆発するまで
    public const int BombChance = 60;                       // 投げる確率（％）

    // ---- 第 2 階層：動力源と守護プログラム
    public const int SpawnMax = 6;
    public const float SpawnEverySec = 3f, SpawnWarnSec = 1.2f;
    public static readonly PieceType[] Soldiers = { PieceType.MoonSword, PieceType.MoonSniper, PieceType.MoonShield, PieceType.MoonSpear };
    public const float SoldierStepSec = 1.5f, SoldierWarnSec = 0.6f;   // 要塞の番兵（3 秒ごと・1 秒前）より速い
    public const float SoldierRestSec = 1.2f;                          // 攻撃のあとの間
    public const float SwordSec = 0.8f, SpearSec = 1f, ShieldSec = 0.8f; // 攻撃の予告
    public const int SpearReach = 3;
    public const float ShieldAgainSec = 7f;                            // 盾の守護プログラムが、割られた盾を張り直すまで
    public const float SniperIntervalSec = 5f, SniperLockSec = 1.5f;   // 軍銃兵（8 秒ごと・3 秒前に固定）より速い

    // ---- 第 3 階層：回り続ける床。床の中央が動く輪（中央から 3 マス離れた 24 マス。手前の中央から右回り＝画面では反時計回り）
    public static readonly MatchSquare[] Ring = BuildRing();
    public const float IslandStepSec = 1.25f, IslandStartSec = 3f;

    static MatchSquare[] BuildRing()
    {
        List<MatchSquare> res = new List<MatchSquare>();
        int x = 1, y = 4;
        int[][] legs = { new[] { 0, 1, 3 }, new[] { 1, 0, 6 }, new[] { 0, -1, 6 }, new[] { -1, 0, 6 }, new[] { 0, 1, 3 } };
        foreach (int[] leg in legs)
        {
            for (int i = 0; i < leg[2]; i++)
            {
                res.Add(new MatchSquare(x, y));
                x += leg[0];
                y += leg[1];
            }
        }
        return res.ToArray();
    }

    // ---- 第 4 階層：竜王型・竜馬型
    public static readonly MatchSquare[] RyuouCells = { new MatchSquare(8, 4), new MatchSquare(0, 4), new MatchSquare(4, 0), new MatchSquare(4, 8) };
    public static readonly MatchSquare[] RyumaCells = { new MatchSquare(8, 0), new MatchSquare(8, 8), new MatchSquare(0, 0), new MatchSquare(0, 8) };
    public const float DragonStartSec = 2f, DragonEverySec = 5.6f, DragonGapSec = 0.7f, DragonSec = 1.2f;
    public const float SentinelWaitSec = 1.5f;     // 全滅してから番人が現れるまで

    // ---- 番人
    public const float RoamSec = 0.45f;            // 攻撃の合間に 1 マス歩く間隔
    public const int BashReach = 3, LongSwordReach = 3;
    public const float ThrustEverySec = 0.9f;
    public const int ThrustCount = 5;
    public const float FlashEverySec = 1.1f;
    public const int FlashCount = 5;
    public const float SpinEverySec = 0.8f;
    public const int SpinCount = 5;
    public const int WallMax = 6;                  // 盤の上の壁がこの数以上なら、もう建てない
    public const float OrbCellSec = 0.1f;          // 弾が 1 マス飛ぶ秒数
    public const float FireSec = 5f;               // 炎上マス
    public const float IceSec = 3f;                // 氷漬けのマス（中にいた駒も同じ時間動けない）
    public const float ShockSec = 4f;              // 電流のマス
    public const float ParalyzeSec = 2f;           // 電流に触れた駒がしびれている時間（電流が消えても残る）

    // ---- 月王
    public const int KingBitMax = 4;
    public const float KingBitAimSec = 1f;         // 狙ってから当たるまで（照準は狙った時から動かない）
    public const float KingBitGapSec = 0f;         // 撃ってから次に狙うまで（0 なら 1 秒ごとに撃つ）
    public const float KingBitLifeSec = 10f;       // 壊さなくても、この時間で消える
    public const int BarrierHp = 20;
    public const float BarrierSec = 10f;
    public static readonly PieceType[] Phantoms = { PieceType.MoonAkaoni, PieceType.MoonDaishogun, PieceType.MoonMaou, PieceType.MoonHiryu };
    public const float PhantomEverySec = 3f, PhantomSec = 1.2f;

    public const float BodyWakeSec = 2f;           // 動力源・守護プログラム・番人が現れてから、動き出すまで

    // 攻撃の Id（BossAttacks にない、駒やビットの攻撃）
    public const string OuterBit = "moonOuterBit", Bomb = "moonBomb", GiantStep = "moonGiantStep", UnitSword = "moonUnitSword", UnitSpear = "moonUnitSpear",
        UnitShield = "moonUnitShield", UnitSnipe = "moonUnitSnipe", Slide = "moonSlide", Spawn = "moonSpawn", KingBit = "moonKingBit", Phantom = "moonPhantom";

    // 攻撃の名前（知らない Id なら null）
    public static string AttackName(string id)
    {
        switch (id)
        {
            case OuterBit: return "ビットの狙撃";
            case Bomb: return "ボム";
            case GiantStep: return "巨人型の踏みつけ";
            case UnitSword: return "剣の守護プログラム";
            case UnitSpear: return "槍の守護プログラム";
            case UnitShield: return "盾の守護プログラム";
            case UnitSnipe: return "狙撃手の守護プログラム";
            case Slide: return "竜の守護プログラム";
            case Spawn: return "守護プログラムの出現";
            case KingBit: return "月王のビット";
            case Phantom: return "幻影のボス駒";
            default: return SkyRules.AttackName(id);
        }
    }

    // ------------------------------------------------------------
    //  表示の文言（FortressRules から呼ぶ。天空要塞は SkyRules）
    // ------------------------------------------------------------

    static bool IsSkyFort(BossDef def) => def != null && def.IsSkyFort;

    public static string FloorTitle(int floor, BossDef def)
    {
        if (IsSkyFort(def)) return SkyRules.FloorTitle(floor, def);
        switch (floor)
        {
            case 1: return "第 1 階層　巨人の格納庫";
            case 2: return "第 2 階層　動力炉";
            case 3: return "第 3 階層　大空洞";
            case 4: return "第 4 階層　番人の間";
            case FortressRules.BossFloor: return $"第 {FortressRules.BossFloor} 階層　{BossDefs.MainOf(def).PieceName}の間";
            default: return "";
        }
    }

    // 今の階層の目標。r.switches は第 4 階層で番人が現れたか
    public static string Objective(RaidState r, BossDef def)
    {
        if (r == null) return "";
        if (IsSkyFort(def)) return SkyRules.Objective(r, def);
        if (r.gateOpen) return $"{FortressRules.DoorOpened(r.floor)} {(r.floor == 3 ? "中央" : "奥")}の扉へ進め！";
        switch (r.floor)
        {
            case 1: return $"巨人型を倒せ！（{System.Math.Min(r.floorKills, Floor1Kills)} / {Floor1Kills} 体）";
            case 2: return "中央の動力源を壊せ！";
            case 3: return "回る床の上から、中央の敵を倒せ！ 隕石がよく効く";
            case 4: return r.switches == 0 ? "竜王型と竜馬型をすべて倒せ！" : "番人を倒せ！";
            case FortressRules.BossFloor: return $"{BossDefs.MainOf(def).PieceName}を倒せ！";
            default: return "";
        }
    }

    public static string UnlockText(int floor, BossDef def)
    {
        if (IsSkyFort(def)) return SkyRules.UnlockText(floor, def);
        switch (floor)
        {
            case 1: return "盤の外から、ビットがねらっている";
            case 2: return "動力源を壊すまで、敵が湧き続ける";
            case 3: return "ビットは残り 2 つ。床の外は底のない空洞だ";
            case 4: return "ビットは残り 1 つ";
            case FortressRules.BossFloor: return $"{BossDefs.MainOf(def).PieceName}が目を覚ます";
            default: return "";
        }
    }

    // 盤の全マスのうち、床のあるマス（添字は GameHelper.CalcPanelNum）。wreck：中央に動力源の残骸がある
    public static bool[] OpenCells(bool wreck)
    {
        bool[] res = new bool[BoardCells.Size * BoardCells.Size];
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++) res[GameHelper.CalcPanelNum(x, y)] = !(wreck && System.Math.Abs(x - 4) <= 1 && System.Math.Abs(y - 4) <= 1);
        }
        return res;
    }
}

public static partial class MoonEngine<TPiece> where TPiece : class // 天空要塞の分は SkyFortressEngine.cs
{
    static int Ticks(float sec) => MatchPolicy.SecToTicks(sec);
    static bool In(int x, int y) => BoardCells.InBounds(x, y);
    static int Dist(int ax, int ay, int bx, int by) => System.Math.Max(System.Math.Abs(ax - bx), System.Math.Abs(ay - by));

    // ------------------------------------------------------------
    //  始め・階層の移動
    // ------------------------------------------------------------

    // 対局の始め（FortressEngine.Begin から）
    public static void Begin(IBossHost<TPiece> h)
    {
        h.Raid.moon = true;
        EnterFloor(h, 1);
    }

    // floor の階層を始める：王将以外の自分の駒を持ち駒に戻し、敵の駒を消し、床を直して、王将を階層の始めのマスへ置く
    public static void EnterFloor(IBossHost<TPiece> h, int floor)
    {
        RaidState r = h.Raid;
        BossState b = h.Boss;
        TPiece king = null;
        List<TPiece> others = new List<TPiece>();
        foreach (TPiece q in AllPieces(h))
        {
            if (king == null && h.OwnerOf(q) == PlayerType.Player1 && h.TypeOf(q) == PieceType.King) king = q;
            else others.Add(q);
        }
        foreach (TPiece q in others)
        {
            if (!h.IsAlive(q)) continue;
            if (h.OwnerOf(q) == PlayerType.Player1) h.ReturnToHand(q);
            else h.Destroy(q);
        }
        bool sky = b.Def.IsSkyFort;
        b.moon = new MoonState();
        if (sky)
        {
            b.moon.skyFort = floor;
            b.moon.oldFloor3 = h.OldSkyFloor3;
            b.moon.sky = SkyRules.HasSky(floor);
        }
        SleepMain(h);
        h.SetFloorCells(MoonRules.OpenCells(false));
        MatchSquare start = sky ? SkyRules.KingStart(floor) : MoonRules.KingStart(floor);
        if (king != null && h.IsAlive(king) && (h.XOf(king) != start.x || h.YOf(king) != start.y)) h.Relocate(king, start.x, start.y);

        r.floor = floor;
        r.floorKills = 0;
        r.floorSpawned = 0;
        r.floorAlive = 0;
        r.switches = 0;
        r.gateOpen = false;
        r.floorStarted = h.Now;
        if (sky)
        {
            EnterSkyFloor(h, floor);
            h.Emit(new BossEvent { Type = BossEventType.FloorStart, Hits = floor, Text = MoonRules.Objective(r, b.Def) });
            return;
        }
        int n = MoonRules.BitsOn(floor);
        for (int i = 0; i < n; i++)
        {
            b.moon.bits.Add(new MoonOuterBit { corner = i, fireAt = h.Now + Ticks(MoonRules.BitStartSec + MoonRules.BitIntervalSec + MoonRules.BitGapSec * i) });
        }

        switch (floor)
        {
            case 2:
                SetBody(h, BossDefs.MoonCore, 3, 3);
                b.moon.spawnNext = h.Now + Ticks(MoonRules.BodyWakeSec);
                break;
            case 3:
                b.moon.sky = true;
                b.moon.islandStep = 0;
                b.moon.islandNext = h.Now + Ticks(MoonRules.IslandStartSec);
                SetBody(h, BossDefs.MoonGuardian, 3, 3);
                break;
            case 4:
                for (int i = 0; i < 8; i++)
                {
                    bool rook = i < 4;
                    MatchSquare c = rook ? MoonRules.RyuouCells[i] : MoonRules.RyumaCells[i - 4];
                    AddSpawn(h, rook ? PieceType.MoonRyuou : PieceType.MoonRyuma, c, 0.8f);
                }
                break;
            case FortressRules.BossFloor:
                WakeMain(h);
                break;
        }
        if (floor == 1) FillGiants(h);
        h.Emit(new BossEvent { Type = BossEventType.FloorStart, Hits = floor, Text = MoonRules.Objective(r, b.Def) });
    }

    // 盤の上のボスを def にして (x, y) に置く
    static void SetBody(IBossHost<TPiece> h, BossDef def, int x, int y)
    {
        BossState b = h.Boss;
        b.id = def.Id;
        b.w = def.W;
        b.h = def.H;
        b.x = x;
        b.y = y;
        b.hp = def.Hp;
        b.maxHp = def.Hp;
        b.facingX = -1;
        b.facingY = 0;
        b.dormant = false;
        b.ai = new BossAiState { until = h.Now + Ticks(def.IsMoonBody ? MoonRules.BodyWakeSec : FortressRules.WakeSec) };
        h.Emit(new BossEvent { Type = BossEventType.MoonBody, Text = def.PieceName, At = Center(b), Hp = b.hp, MaxHp = b.maxHp });
    }

    // 盤の上にボスがいない間：月王（最上階で待っている）を眠らせておく
    static void SleepMain(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossDef main = BossDefs.MainOf(b.Def);
        b.id = main.Id;
        b.w = main.W;
        b.h = main.H;
        b.x = main.StartX;
        b.y = main.StartY;
        b.hp = main.Hp;
        b.maxHp = main.Hp;
        b.dormant = true;
        b.moon.bodyNo = 0;
        b.moon.bodies.Clear();
        b.ai = new BossAiState { until = h.Now };
    }

    static void WakeMain(IBossHost<TPiece> h)
    {
        BossDef main = BossDefs.MainOf(h.Boss.Def);
        SetBody(h, main, main.StartX, main.StartY);
    }

    static MatchSquare Center(BossState b) => new MatchSquare(b.x + b.h / 2, b.y + b.w / 2);

    // ------------------------------------------------------------
    //  1 tick（BossEngine.Tick から）
    // ------------------------------------------------------------

    public static void Tick(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        BossState b = h.Boss;
        if (r.floor <= 0) return;
        MoonState m = b.moon;
        // 前の tick のあとの行動で、途中のボス（動力源など）が倒れていたら、階層を進める
        if (m.bodies.Count > 0) ClearFallenGiants(h);
        if (b.Def.IsMoonBody && b.hp <= 0) BodyDown(h);

        m.units.RemoveAll(u => BossEngine<TPiece>.FindBySerial(h, u.serial) == null); // 倒された駒の分を捨てる
        m.stuns.RemoveAll(s => s.until <= h.Now);
        m.zones.RemoveAll(z => z.until <= h.Now);
        TickIsland(h);
        TickBits(h);
        TickShots(h);
        TickShock(h);
        if (!m.halted) TickUnits(h);
        if (IsSkyFort(h)) TickSkyFloor(h);
        else switch (r.floor)
        {
            case 1: TickFloor1(h); break;
            case 2: TickFloor2(h); break;
            case 4: TickFloor4(h); break;
        }
        if (h.IsOver) return;
        if (m.barrierHp > 0 && h.Now >= m.barrierUntil) EndBarrier(h, false);
        if (!b.dormant && b.hp > 0 && b.Def.Attacks.Length > 0)
        {
            BossEngine<TPiece>.ForEachBody(h, () =>
            {
                if (m.bodies.Count > 0) SpaceOut(h);
                Roam(h);
                BossEngine<TPiece>.TickAi(h);
            });
            BossEngine<TPiece>.SpringTraps(h);
        }
        if (r.gateOpen) TickExit(h);
    }

    // 途中のボスが倒れた：出口を開ける
    static void BodyDown(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        h.Emit(new BossEvent { Type = BossEventType.TelegraphEnd });
        h.Emit(new BossEvent { Type = BossEventType.MoonBodyDown, Text = b.Def.PieceName, At = Center(b), Hits = h.Raid.floor });
        if (h.Raid.floor == 2 && !IsSkyFort(h))
        {
            m.wreck = true;
            m.halted = true; // 残った守護プログラムは、出力が止まって動かなくなる
        }
        if (h.Raid.floor == 3 && !IsSkyFort(h)) m.centerFloor = true;
        SleepMain(h);
        OpenExit(h);
    }

    // 出口を開けて、回復アイテムを置く。ビットと飛んでくる攻撃は止まり、壊れた床は直る（破壊砲で道が切れていても、出口まで歩けるように）
    static void OpenExit(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        MoonState m = h.Boss.moon;
        if (r.gateOpen) return;
        r.gateOpen = true;
        m.bits.Clear();
        m.shots.Clear();
        m.zones.Clear();
        m.spawnNext = h.Now + Ticks(MoonRules.ExitDelaySec);
        m.islandNext = -1;
        m.item = !IsSkyFort(h);
        m.skyOpened = IsSkyFort(h);
        h.SetFloorCells(MoonRules.OpenCells(m.wreck));
        if (m.skyFort == 1)
        {
            // 天空要塞の第 1 階層：一段（9一〜1一）に床が現れる
            List<MatchSquare> row = new List<MatchSquare>();
            for (int y = 0; y < BoardCells.Size; y++) row.Add(new MatchSquare(SkyRules.Exit.x, y));
            h.Emit(new BossEvent { Type = BossEventType.MoonFloor, At = SkyRules.Exit, Cells = row });
        }
        if (m.centerFloor)
        {
            List<MatchSquare> floor = GiantRules.Cells(4, 4);
            h.Emit(new BossEvent { Type = BossEventType.MoonFloor, At = new MatchSquare(4, 4), Cells = floor });
        }
        h.Emit(new BossEvent
        {
            Type = BossEventType.FloorOpen, Hits = r.floor, Cells = new List<MatchSquare> { ExitOf(h) }, Text = MoonRules.Objective(r, h.Boss.Def),
        });
    }

    // 出口が開いたあと：回復アイテムを取る・次の階層へ
    static MatchSquare ExitOf(IBossHost<TPiece> h) => IsSkyFort(h) ? SkyRules.Exit : MoonRules.ExitOf(h.Raid.floor);

    static void TickExit(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        MoonState m = h.Boss.moon;
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        if (king == null) return;
        MatchSquare at = new MatchSquare(h.XOf(king), h.YOf(king));
        if (m.item && at == MoonRules.ItemOf(r.floor))
        {
            m.item = false;
            r.kingHits = 0;
            h.RestoreTranscendent();
            h.Emit(new BossEvent { Type = BossEventType.MoonHeal, Piece = king, At = at });
        }
        if (at == ExitOf(h) && h.Now >= m.spawnNext) EnterFloor(h, r.floor + 1);
    }

    // ------------------------------------------------------------
    //  盤の外のビット
    // ------------------------------------------------------------

    static void TickBits(IBossHost<TPiece> h)
    {
        MoonState m = h.Boss.moon;
        for (int i = 0; i < m.bits.Count; i++)
        {
            MoonOuterBit bit = m.bits[i];
            if (h.Now < bit.fireAt - Ticks(MoonRules.BitIntervalSec)) continue; // まだ狙い始めない
            if (h.Now >= bit.fireAt)
            {
                MatchSquare cell = bit.aim.Cell;
                bool had = bit.aim.active && bit.aim.hasCell;
                bit.aim = default;
                bit.fireAt += Ticks(MoonRules.BitIntervalSec);
                m.bits[i] = bit;
                if (had) Snipe(h, MoonRules.Corners[bit.corner], cell, MoonRules.OuterBit, null, bit.corner + 1);
                if (h.IsOver) return;
            }
            if (!bit.aim.locked)
            {
                FollowBitTarget(h, ref bit.aim);
                if (h.Now >= bit.fireAt - Ticks(MoonRules.BitLockSec)) bit.aim.locked = true;
            }
            m.bits[i] = bit;
        }
    }

    // ビットの照準：錬成した駒（王将以外の駒）がいれば、そのどれか。いなければ王将を追う
    static void FollowBitTarget(IBossHost<TPiece> h, ref AimData aim)
    {
        TPiece t = aim.active ? BossEngine<TPiece>.FindBySerial(h, aim.target) : null;
        if (t != null && h.OwnerOf(t) != PlayerType.Player1) t = null;
        if (t == null || h.TypeOf(t) == PieceType.King)
        {
            List<TPiece> all = BossEngine<TPiece>.AimCandidates(h);
            List<TPiece> forged = all.FindAll(q => h.TypeOf(q) != PieceType.King);
            if (forged.Count > 0) t = forged[BossEngine<TPiece>.Pick(h, forged.Count)];
            else if (t == null && all.Count > 0) t = all[0];
        }
        aim.active = true;
        aim.target = t != null ? h.SerialOf(t) : 0;
        if (t == null) return;
        aim.hasCell = true;
        aim.x = h.XOf(t);
        aim.y = h.YOf(t);
    }

    // (x, y) を撃ち抜く：プレイヤーの駒がいれば攻撃を受ける。いなければ壁に当たる
    static void Snipe(IBossHost<TPiece> h, MatchSquare from, MatchSquare cell, string attack, TPiece by, int shooter = 0)
    {
        TPiece q = h.PieceAt(cell.x, cell.y);
        bool hit = q != null && h.OwnerOf(q) == PlayerType.Player1;
        h.Emit(new BossEvent { Type = BossEventType.MoonFire, Attack = attack, Piece = by, From = from, At = cell, Hits = hit ? 1 : 0, Amount = shooter });
        if (hit) BossEngine<TPiece>.HitPiece(h, q, attack, by);
        else if (h.CanHitWall(cell.x, cell.y)) h.HitWallCell(cell.x, cell.y, MoonRules.AttackName(attack));
    }

    // ------------------------------------------------------------
    //  予告つきの攻撃（MoonState.shots）
    // ------------------------------------------------------------

    static MoonShot AddShot(IBossHost<TPiece> h, int kind, string attack, List<MatchSquare> cells, float sec, TPiece source = null)
    {
        MoonShot s = new MoonShot { kind = kind, attack = attack, since = h.Now, at = h.Now + Ticks(sec), cells = cells, source = source != null ? h.SerialOf(source) : 0 };
        if (source != null) s.from = new MatchSquare(h.XOf(source), h.YOf(source));
        h.Boss.moon.shots.Add(s);
        return s;
    }

    // 守護プログラムが現れる予告（3×3 の駒は c が中央）
    static void AddSpawn(IBossHost<TPiece> h, PieceType type, MatchSquare c, float sec)
    {
        List<MatchSquare> cells = PieceRules.IsGiant(type) ? GiantRules.Cells(c.x, c.y) : new List<MatchSquare> { c };
        MoonShot s = AddShot(h, MoonShotKind.Spawn, MoonRules.Spawn, cells, sec);
        s.piece = type;
        s.to = c;
    }

    static void TickShots(IBossHost<TPiece> h)
    {
        MoonState m = h.Boss.moon;
        foreach (MoonShot s in new List<MoonShot>(m.shots))
        {
            if (!m.shots.Contains(s)) continue;
            TPiece src = s.source > 0 ? BossEngine<TPiece>.FindBySerial(h, s.source) : null;
            if (s.source > 0 && src == null)
            {
                m.shots.Remove(s); // 攻撃する駒が倒れた
                continue;
            }
            if (src != null && h.IsStuck(src))
            {
                m.shots.Remove(s); // 攻撃する駒が落とし穴にはまった
                continue;
            }
            if (h.Now < s.at) continue;
            if (s.kind == MoonShotKind.Orb)
            {
                TickOrb(h, s);
                continue;
            }
            m.shots.Remove(s);
            switch (s.kind)
            {
                case MoonShotKind.Spawn when IsSkyFort(h): FireSkySpawn(h, s); break;
                case MoonShotKind.Spawn: FireSpawn(h, s); break;
                case MoonShotKind.Slide: FireSlide(h, s, src); break;
                case MoonShotKind.Giant: FirePhantom(h, s, src); break;
                case MoonShotKind.Beam:
                    h.Emit(new BossEvent { Type = BossEventType.MoonFire, Attack = s.attack, From = s.from, At = s.cells[s.cells.Count - 1], Cells = new List<MatchSquare>(s.cells) });
                    BossEngine<TPiece>.HitCells(h, s.cells, s.attack);
                    break;
                default: BossEngine<TPiece>.HitCells(h, s.cells, s.attack, null, src); break;
            }
            if (h.IsOver) return;
        }
    }

    // ボス自身の予告（気絶したとき・倒れたときに取り消す）
    public static void CancelBossShots(BossState b)
    {
        if (b != null && b.moon != null) b.moon.shots.RemoveAll(s => s.kind == MoonShotKind.Beam);
    }

    // 守護プログラムが現れる：そのマスにいる駒は攻撃を受ける。まだ塞がっていれば、少し待ってもう一度（第 2 階層は出てこない）
    static void FireSpawn(IBossHost<TPiece> h, MoonShot s)
    {
        MoonState m = h.Boss.moon;
        if (s.cells.Exists(c => IsPlayerPiece(h, h.PieceAt(c.x, c.y)))) BossEngine<TPiece>.HitCells(h, s.cells, s.attack);
        foreach (MatchSquare c in s.cells)
        {
            if (h.CanHitWall(c.x, c.y)) while (h.CanHitWall(c.x, c.y)) h.HitWallCell(c.x, c.y, MoonRules.AttackName(s.attack)); // 壁は押しのける
        }
        if (s.cells.Exists(c => !IsOpenCell(h, c.x, c.y)))
        {
            if (h.Raid.floor == 2) return;
            s.since = h.Now;
            s.at = h.Now + Ticks(1f);
            m.shots.Add(s);
            return;
        }
        SpawnUnit(h, s.piece, s.to);
    }

    static TPiece SpawnUnit(IBossHost<TPiece> h, PieceType type, MatchSquare c)
    {
        TPiece q = BossEngine<TPiece>.Spawn(h, type, c.x, c.y, MoonRules.Spawn);
        if (q == null) return null;
        MoonState m = h.Boss.moon;
        MoonUnit u = new MoonUnit { serial = h.SerialOf(q), dir = -1, next = h.Now + Ticks(MoonRules.SoldierStepSec) };
        MinionData d = h.GetMinion(q);
        switch (type)
        {
            case PieceType.MoonGiant:
                h.Raid.floorSpawned++;
                d.Active = true;
                d.Next = h.Now + Ticks(MoonRules.GiantStepSec);
                u.second = h.Now + Ticks(MoonRules.BombEverySec * (0.6f + 0.2f * (h.Raid.floorSpawned % 3)));
                break;
            case PieceType.MoonRyuou:
            case PieceType.MoonRyuma:
                h.Raid.floorSpawned++;
                u.next = h.Now + Ticks(MoonRules.DragonStartSec + MoonRules.DragonGapSec * (h.Raid.floorSpawned - 1));
                break;
            case PieceType.MoonShield:
                h.RaiseShield(q);
                u.second = -1;
                break;
            case PieceType.MoonSniper:
                d.Gunner = true;
                d.GunNext = h.Now + Ticks(MoonRules.SniperIntervalSec);
                d.Aim = BossEngine<TPiece>.CreateAim(h);
                break;
            case PieceType.MoonAkaoni:
            case PieceType.MoonDaishogun:
            case PieceType.MoonMaou:
            case PieceType.MoonHiryu:
                u.next = h.Now + Ticks(MoonRules.PhantomEverySec * 0.5f);
                break;
        }
        h.SetMinion(q, d);
        m.units.Add(u);
        return q;
    }

    // ------------------------------------------------------------
    //  守護プログラムの駒
    // ------------------------------------------------------------

    static void TickUnits(IBossHost<TPiece> h)
    {
        MoonState m = h.Boss.moon;
        foreach (MoonUnit before in new List<MoonUnit>(m.units))
        {
            TPiece q = BossEngine<TPiece>.FindBySerial(h, before.serial);
            if (q == null) continue;
            MoonUnit u = before;
            if (h.IsStuck(q)) HoldStuck(h, q, ref u); // 落とし穴にはまっている巨大な駒は、何もできない
            else switch (h.TypeOf(q))
            {
                case PieceType t when PieceRules.IsSkyPiece(t): TickSkyUnit(h, q, ref u); break;
                case PieceType.MoonGiant: TickGiant(h, q, ref u); break;
                case PieceType.MoonSniper: TickSniper(h, q); break;
                case PieceType.MoonSword:
                case PieceType.MoonShield:
                case PieceType.MoonSpear: TickSoldier(h, q, ref u); break;
                case PieceType.MoonRyuou:
                case PieceType.MoonRyuma: TickDragon(h, q, ref u); break;
                case PieceType.MoonBit: TickKingBit(h, q, ref u); break;
                default: TickPhantom(h, q, ref u); break;
            }
            int i = m.units.FindIndex(k => k.serial == before.serial);
            if (i >= 0) m.units[i] = u;
            if (h.IsOver) return;
        }
    }

    // 落とし穴にはまっている間：次に動く時刻を先へ送る（抜け出してから、残りの時間を数え直す。行き先の予告は消す）
    static void HoldStuck(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        u.next++;
        if (u.second > 0) u.second++;
        MinionData d = h.GetMinion(q);
        if (!d.Active) return;
        d.Next = System.Math.Max(d.Next + 1, h.Now + Ticks(MoonRules.GiantWarnSec));
        bool planned = d.Planned;
        ClearPlan(ref d);
        h.SetMinion(q, d);
        if (planned) EmitPlan(h, q, d, 0f);
    }

    // 巨人型：縦に 1 マスずつ行き来し、行く手の駒を踏みつける。ときどきボムを投げる
    static void TickGiant(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        MinionData d = h.GetMinion(q);
        int x = h.XOf(q), y = h.YOf(q);
        if (!d.Planned && h.Now >= d.Next - Ticks(MoonRules.GiantWarnSec))
        {
            if (!CanGiantGo(h, q, x + u.dir, y)) u.dir = -u.dir;
            bool go = CanGiantGo(h, q, x + u.dir, y);
            d.Planned = true;
            d.HasTo = go;
            d.ToX = go ? x + u.dir : -1;
            d.ToY = go ? y : -1;
            h.SetMinion(q, d);
            EmitPlan(h, q, d, MoonRules.GiantWarnSec);
        }
        if (h.Now >= d.Next)
        {
            MatchSquare? to = d.HasTo ? new MatchSquare(d.ToX, d.ToY) : (MatchSquare?)null;
            d.Next = h.Now + Ticks(MoonRules.GiantStepSec);
            ClearPlan(ref d);
            h.SetMinion(q, d);
            if (to.HasValue && Dist(to.Value.x, to.Value.y, x, y) == 1) StepGiant(h, q, to.Value, MoonRules.GiantStep);
            if (!h.IsAlive(q)) return;
        }
        if (h.Now < u.second) return;
        u.second = h.Now + Ticks(MoonRules.BombEverySec);
        if (BossEngine<TPiece>.Pick(h, 100) >= MoonRules.BombChance) return;
        List<TPiece> targets = BossEngine<TPiece>.AimCandidates(h);
        if (targets.Count == 0) return;
        TPiece t = targets[BossEngine<TPiece>.Pick(h, targets.Count)];
        MatchSquare at = new MatchSquare(h.XOf(t), h.YOf(t));
        MoonShot s = AddShot(h, MoonShotKind.Bomb, MoonRules.Bomb, Area(at, 1), MoonRules.BombSec);
        s.from = new MatchSquare(h.XOf(q), h.YOf(q));
        s.to = at;
        h.Emit(new BossEvent { Type = BossEventType.MoonFire, Attack = MoonRules.Bomb, Piece = q, From = s.from, At = at, Cells = new List<MatchSquare>(s.cells), Sec = MoonRules.BombSec });
    }

    // 巨人型が中央 (x, y) へ進めるか：行き来する範囲の中で、ほかの守護プログラム・破壊マスがない（壁とプレイヤーの駒は、攻撃するので進む）
    static bool CanGiantGo(IBossHost<TPiece> h, TPiece q, int x, int y)
    {
        if (x < MoonRules.GiantBottomX || x > MoonRules.GiantTopX) return false;
        foreach (MatchSquare c in GiantRules.Cells(x, y))
        {
            if (!In(c.x, c.y) || (h.IsBlocked(c.x, c.y) && !h.CanHitWall(c.x, c.y))) return false;
            TPiece o = h.PieceAt(c.x, c.y);
            if (o != null && o != q && h.OwnerOf(o) != PlayerType.Player1) return false;
        }
        return true;
    }

    // 3×3 の駒 q を中央 to へ 1 マス進める：新しく入るマスの駒・壁を攻撃し、空いたら進む
    static void StepGiant(IBossHost<TPiece> h, TPiece q, MatchSquare to, string attack)
    {
        int x = h.XOf(q), y = h.YOf(q);
        List<MatchSquare> front = GiantRules.Cells(to.x, to.y).FindAll(c => !GiantRules.Covers(x, y, c.x, c.y));
        Strike(h, q, front, attack);
        if (!h.IsAlive(q) || !BossEngine<TPiece>.GiantFits(h, q, to.x, to.y, false)) return;
        h.Emit(new BossEvent { Type = BossEventType.MinionStep, Piece = q, From = new MatchSquare(x, y), To = to });
        h.Relocate(q, to.x, to.y);
    }

    // 駒 by が、範囲のプレイヤーの駒と壁を攻撃する（無敵の駒への攻撃は by に返る）
    static void Strike(IBossHost<TPiece> h, TPiece by, List<MatchSquare> cells, string attack)
    {
        List<TPiece> done = new List<TPiece>();
        foreach (MatchSquare c in cells)
        {
            TPiece t = h.PieceAt(c.x, c.y);
            if (t == null) { if (h.CanHitWall(c.x, c.y)) h.HitWallCell(c.x, c.y, MoonRules.AttackName(attack)); continue; }
            if (h.OwnerOf(t) != PlayerType.Player1 || done.Contains(t)) continue;
            done.Add(t);
            h.Emit(new BossEvent { Type = BossEventType.MinionStrike, Piece = by, Target = t, At = c });
            BossEngine<TPiece>.HitPiece(h, t, attack, by);
            if (!h.IsAlive(by)) return;
        }
    }

    static void EmitPlan(IBossHost<TPiece> h, TPiece q, MinionData d, float sec)
    {
        h.Emit(new BossEvent
        {
            Type = BossEventType.MinionPlanned, Piece = q, From = new MatchSquare(h.XOf(q), h.YOf(q)), HasTo = d.HasTo,
            To = d.HasTo ? new MatchSquare(d.ToX, d.ToY) : MatchSquare.None, Sec = sec,
        });
    }

    static void ClearPlan(ref MinionData d)
    {
        d.Planned = false;
        d.HasTo = false;
        d.ToX = -1;
        d.ToY = -1;
    }

    // 剣・盾・槍の守護プログラム：近い駒へ 1 マスずつ寄り、届くところに来たら予告してから攻撃する
    static void TickSoldier(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        PieceType type = h.TypeOf(q);
        if (type == PieceType.MoonShield)
        {
            // 盾が割られたら、しばらくして張り直す
            if (h.HasShield(q)) u.second = -1;
            else if (u.second < 0) u.second = h.Now + Ticks(MoonRules.ShieldAgainSec);
            else if (h.Now >= u.second) h.RaiseShield(q);
        }
        MinionData d = h.GetMinion(q);
        int x = h.XOf(q), y = h.YOf(q);
        if (!d.Planned && h.Now >= u.next - Ticks(MoonRules.SoldierWarnSec))
        {
            List<MatchSquare> attack = SoldierAttack(h, q, type, out string id, out float sec);
            if (attack != null)
            {
                AddShot(h, MoonShotKind.Hit, id, attack, sec, q);
                u.next = h.Now + Ticks(sec + MoonRules.SoldierRestSec);
                return;
            }
            MatchSquare? to = Approach(h, x, y, type == PieceType.MoonSpear);
            d.Planned = true;
            d.HasTo = to.HasValue;
            d.ToX = to.HasValue ? to.Value.x : -1;
            d.ToY = to.HasValue ? to.Value.y : -1;
            h.SetMinion(q, d);
            EmitPlan(h, q, d, MoonRules.SoldierWarnSec);
        }
        if (h.Now < u.next) return;
        MatchSquare? go = d.HasTo ? new MatchSquare(d.ToX, d.ToY) : (MatchSquare?)null;
        u.next = h.Now + Ticks(MoonRules.SoldierStepSec);
        ClearPlan(ref d);
        h.SetMinion(q, d);
        if (!go.HasValue || Dist(go.Value.x, go.Value.y, x, y) != 1 || !IsOpenCell(h, go.Value.x, go.Value.y)) return;
        h.Emit(new BossEvent { Type = BossEventType.MinionStep, Piece = q, From = new MatchSquare(x, y), To = go.Value });
        h.Relocate(q, go.Value.x, go.Value.y);
    }

    // 剣・盾・槍が今の場所から攻撃できる駒がいれば、その範囲（いなければ null）
    static List<MatchSquare> SoldierAttack(IBossHost<TPiece> h, TPiece q, PieceType type, out string id, out float sec)
    {
        int x = h.XOf(q), y = h.YOf(q);
        id = type == PieceType.MoonSword ? MoonRules.UnitSword : type == PieceType.MoonShield ? MoonRules.UnitShield : MoonRules.UnitSpear;
        sec = type == PieceType.MoonSword ? MoonRules.SwordSec : type == PieceType.MoonShield ? MoonRules.ShieldSec : MoonRules.SpearSec;
        bool spear = type == PieceType.MoonSpear;
        List<List<MatchSquare>> options = new List<List<MatchSquare>>();
        foreach (int[] dir in BossEngine<TPiece>.Dirs)
        {
            if (spear && dir[0] != 0 && dir[1] != 0) continue; // 槍は上下左右だけ
            List<MatchSquare> line = Line(h, x, y, dir[0], dir[1], spear ? MoonRules.SpearReach : 1);
            if (!line.Exists(c => IsPlayerPiece(h, h.PieceAt(c.x, c.y)))) continue;
            options.Add(type == PieceType.MoonSword ? SwordCells(x, y, dir[0], dir[1]) : line);
        }
        return options.Count > 0 ? options[BossEngine<TPiece>.PickAimed(h, options, o => o)] : null;
    }

    // いちばん近いプレイヤーの駒へ 1 マス寄るマス（空いた安全なマスだけ。cross なら上下左右だけ。なければ null）
    static MatchSquare? Approach(IBossHost<TPiece> h, int x, int y, bool cross)
    {
        TPiece t = Nearest(h, x, y);
        if (t == null) return null;
        int tx = h.XOf(t), ty = h.YOf(t);
        int now = BossEngine<TPiece>.ShoveDistance(x, y, tx, ty), best = int.MaxValue;
        List<MatchSquare> list = new List<MatchSquare>();
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            if (cross && d[0] != 0 && d[1] != 0) continue;
            int nx = x + d[0], ny = y + d[1];
            if (!IsOpenCell(h, nx, ny) || BossEngine<TPiece>.Avoids(h, nx, ny)) continue;
            int dist = BossEngine<TPiece>.ShoveDistance(nx, ny, tx, ty);
            if (dist >= now + 100 || dist > best) continue;
            if (dist < best) list.Clear();
            best = dist;
            list.Add(new MatchSquare(nx, ny));
        }
        return list.Count > 0 ? list[BossEngine<TPiece>.Pick(h, list.Count)] : (MatchSquare?)null;
    }

    // 狙撃手：照準で駒を追い、固まってから撃つ（軍銃兵と同じ動きで、間隔が短い）
    static void TickSniper(IBossHost<TPiece> h, TPiece q)
    {
        MinionData g = h.GetMinion(q);
        if (h.Now >= g.GunNext)
        {
            bool had = g.Aim.active && g.Aim.hasCell;
            MatchSquare cell = g.Aim.Cell;
            if (had) Snipe(h, new MatchSquare(h.XOf(q), h.YOf(q)), cell, MoonRules.UnitSnipe, q);
            if (!h.IsAlive(q)) return;
            g.GunNext = h.Now + Ticks(MoonRules.SniperIntervalSec);
            g.Aim = BossEngine<TPiece>.CreateAim(h);
        }
        else if (!g.Aim.active) g.Aim = BossEngine<TPiece>.CreateAim(h);
        else if (!g.Aim.locked && h.Now >= g.GunNext - Ticks(MoonRules.SniperLockSec)) g.Aim.locked = true;
        else if (!BossEngine<TPiece>.FollowAim(h, ref g.Aim))
        {
            h.SetMinion(q, g);
            return;
        }
        h.SetMinion(q, g);
        BossEngine<TPiece>.EmitGunnerAim(h, q, g.Aim);
    }

    // 竜王型・竜馬型：走る線を予告してから、線の先まで走る（最初に当たった駒を攻撃して、空けばそのマスで止まる）
    static void TickDragon(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        if (h.Now < u.next) return;
        u.next = h.Now + Ticks(MoonRules.DragonEverySec);
        bool rook = h.TypeOf(q) == PieceType.MoonRyuou;
        int x = h.XOf(q), y = h.YOf(q);
        List<List<MatchSquare>> options = new List<List<MatchSquare>>();
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            bool straight = d[0] == 0 || d[1] == 0;
            List<MatchSquare> ray = Line(h, x, y, d[0], d[1], straight == rook ? BoardCells.Size : 1);
            if (ray.Count == 0) continue;
            if (straight != rook && !IsPlayerPiece(h, h.PieceAt(ray[0].x, ray[0].y))) continue; // 走らない向きは、隣の駒を取るときだけ
            options.Add(ray);
        }
        if (options.Count == 0) return;
        List<MatchSquare> path = options[BossEngine<TPiece>.PickAimed(h, options, o => o)];
        MoonShot s = AddShot(h, MoonShotKind.Slide, MoonRules.Slide, path, MoonRules.DragonSec, q);
        s.to = path[path.Count - 1];
    }

    static void FireSlide(IBossHost<TPiece> h, MoonShot s, TPiece q)
    {
        if (q == null || h.XOf(q) != s.from.x || h.YOf(q) != s.from.y) return;
        MatchSquare to = s.from;
        bool CanStop(MatchSquare c) => IsSkyFort(h) ? IsOpenAir(h, c.x, c.y) : IsOpenCell(h, c.x, c.y); // 天使駒は、空の上も飛んで、空の上にも止まれる
        foreach (MatchSquare c in s.cells)
        {
            if (h.CanHitWall(c.x, c.y)) { h.HitWallCell(c.x, c.y, MoonRules.AttackName(s.attack)); break; }
            TPiece t = h.PieceAt(c.x, c.y);
            if (t != null)
            {
                if (h.OwnerOf(t) != PlayerType.Player1) break;
                Strike(h, q, new List<MatchSquare> { c }, s.attack);
                if (!h.IsAlive(q)) return;
                if (CanStop(c)) to = c;
                break;
            }
            if (!CanStop(c)) break;
            to = c;
        }
        if (to == s.from) return;
        h.Emit(new BossEvent { Type = BossEventType.MinionStep, Piece = q, From = s.from, To = to, Attack = s.attack });
        h.Relocate(q, to.x, to.y);
    }

    // 月王のビット：駒 1 枚のいるマスを狙い（狙ったあとは動かない）、KingBitAimSec 秒後に撃つのをくり返す
    static void TickKingBit(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        if (h.Now >= u.second)
        {
            h.Destroy(q);
            return;
        }
        MinionData g = h.GetMinion(q);
        if (g.Aim.active)
        {
            if (h.Now < g.GunNext) return;
            bool had = g.Aim.hasCell;
            MatchSquare cell = g.Aim.Cell;
            g.Aim = default;
            h.SetMinion(q, g);
            u.next = h.Now + Ticks(MoonRules.KingBitGapSec);
            if (had) Snipe(h, new MatchSquare(h.XOf(q), h.YOf(q)), cell, MoonRules.KingBit, q);
            if (!h.IsAlive(q)) return;
        }
        if (h.Now < u.next) return;
        g.Gunner = true;
        g.Aim = BossEngine<TPiece>.CreateAim(h);
        g.Aim.locked = true;
        g.GunNext = h.Now + Ticks(MoonRules.KingBitAimSec);
        h.SetMinion(q, g);
        BossEngine<TPiece>.EmitGunnerAim(h, q, g.Aim);
    }

    // 幻影のボス駒：錬成駒のボスの駒と同じ動き（GiantRules.Moves）で動き、同じ追撃をする
    static void TickPhantom(IBossHost<TPiece> h, TPiece q, ref MoonUnit u)
    {
        if (h.Now < u.next) return;
        u.next = h.Now + Ticks(MoonRules.PhantomEverySec);
        PieceType type = h.TypeOf(q);
        int x = h.XOf(q), y = h.YOf(q);
        List<MatchSquare> moves = GiantRules.Moves(type, PlayerType.Player2, x, y, (px, py) => OccupantAt(h, px, py),
            (px, py) => h.IsBlocked(px, py) || h.Boss.IsIced(px, py), (px, py) => BossEngine<TPiece>.Avoids(h, px, py));
        if (moves.Count == 0) return;
        MatchSquare to = moves[BossEngine<TPiece>.PickAimed(h, moves, c => PhantomCells(type, x, y, c))];
        MoonShot s = AddShot(h, MoonShotKind.Giant, MoonRules.Phantom, PhantomCells(type, x, y, to), MoonRules.PhantomSec, q);
        s.to = to;
    }

    static GiantRules.Occupant OccupantAt(IBossHost<TPiece> h, int x, int y)
    {
        if (h.Boss.Covers(x, y)) return GiantRules.Occupant.Barrier;
        TPiece o = h.PieceAt(x, y);
        if (o == null) return GiantRules.Occupant.Empty;
        if (h.OwnerOf(o) != PlayerType.Player1) return GiantRules.Occupant.Own;
        PieceType t = h.TypeOf(o);
        return t == PieceType.King ? GiantRules.Occupant.King : PieceRules.IsExplosive(t) ? GiantRules.Occupant.Bomb : GiantRules.Occupant.Enemy;
    }

    // 幻影のボス駒が to へ動くときに攻撃するマス：移動で入るマスと、動いた先からの追撃
    static List<MatchSquare> PhantomCells(PieceType type, int x, int y, MatchSquare to)
    {
        List<MatchSquare> res = GiantRules.HitCells(type, x, y, to).FindAll(c => In(c.x, c.y));
        MatchSquare c2 = GiantRules.CenterAfter(x, y, to);
        foreach (MatchSquare c in GiantRules.StrikeCells(type, PlayerType.Player2, c2.x, c2.y))
        {
            if (!res.Contains(c)) res.Add(c);
        }
        return res;
    }

    static void FirePhantom(IBossHost<TPiece> h, MoonShot s, TPiece q)
    {
        if (q == null || h.XOf(q) != s.from.x || h.YOf(q) != s.from.y) return;
        PieceType type = h.TypeOf(q);
        MatchSquare center = GiantRules.CenterAfter(s.from.x, s.from.y, s.to);
        Strike(h, q, GiantRules.HitCells(type, s.from.x, s.from.y, s.to).FindAll(c => In(c.x, c.y)), s.attack);
        if (!h.IsAlive(q)) return;
        List<MatchSquare> land = GiantRules.Cells(center.x, center.y);
        foreach (MatchSquare c in land)
        {
            TPiece t = h.PieceAt(c.x, c.y);
            if (IsPlayerPiece(h, t)) PushOut(h, t, System.Math.Sign(center.x - s.from.x), System.Math.Sign(center.y - s.from.y), land); // 生き残った駒（王将など）は突き飛ばす
        }
        if (!BossEngine<TPiece>.GiantFits(h, q, center.x, center.y, false)) return;
        h.Emit(new BossEvent { Type = BossEventType.MinionStep, Piece = q, From = s.from, To = center, Attack = s.attack });
        h.Relocate(q, center.x, center.y);
        if (!h.IsAlive(q)) return;
        List<MatchSquare> strike = GiantRules.StrikeCells(type, PlayerType.Player2, center.x, center.y);
        if (strike.Count > 0) BossEngine<TPiece>.HitCells(h, strike, s.attack, null, q);
    }

    // 駒 t を (dx, dy) の向きへ、範囲 cells の外の空いたマスまで突き飛ばす（なければ、いちばん近い空いたマス）
    static void PushOut(IBossHost<TPiece> h, TPiece t, int dx, int dy, List<MatchSquare> cells)
    {
        if (PieceRules.IsGiant(h.TypeOf(t))) return;
        int x = h.XOf(t), y = h.YOf(t);
        MatchSquare? to = null;
        for (int k = 1; k < BoardCells.Size && !to.HasValue; k++)
        {
            MatchSquare c = new MatchSquare(x + dx * k, y + dy * k);
            if (!In(c.x, c.y)) break;
            if (!cells.Contains(c) && BossEngine<TPiece>.IsFree(h, t, c.x, c.y, true)) to = c;
        }
        int best = int.MaxValue;
        if (!to.HasValue)
        {
            foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder())
            {
                if (cells.Contains(c) || !BossEngine<TPiece>.IsFree(h, t, c.x, c.y, true)) continue;
                int d = BossEngine<TPiece>.ShoveDistance(c.x, c.y, x, y);
                if (d >= best) continue;
                best = d;
                to = c;
            }
        }
        if (!to.HasValue) return;
        h.Emit(new BossEvent { Type = BossEventType.Shove, Piece = t, From = new MatchSquare(x, y), To = to.Value });
        h.Relocate(t, to.Value.x, to.Value.y);
    }

    // ------------------------------------------------------------
    //  第 1 階層
    // ------------------------------------------------------------

    static void TickFloor1(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        if (r.gateOpen) return;
        int alive = Count(h, PieceType.MoonGiant), kills = r.floorSpawned - alive;
        r.floorAlive = alive;
        if (kills > r.floorKills)
        {
            r.floorKills = kills;
            h.Emit(new BossEvent { Type = BossEventType.FloorProgress, Hits = kills, Max = MoonRules.Floor1Kills, Text = $"巨人型を倒した（{kills} / {MoonRules.Floor1Kills}）" });
        }
        if (kills >= MoonRules.Floor1Kills) OpenExit(h);
        else FillGiants(h);
    }

    // 盤上（と現れる予告）が 3 体になるまで、空いている列の上に巨人型を出す（全部で 10 体）
    static void FillGiants(IBossHost<TPiece> h)
    {
        MoonState m = h.Boss.moon;
        foreach (int lane in MoonRules.GiantLanes)
        {
            int pending = m.shots.FindAll(s => s.kind == MoonShotKind.Spawn).Count;
            if (m.spawnSerial >= MoonRules.Floor1Kills || Count(h, PieceType.MoonGiant) + pending >= MoonRules.Floor1MaxAlive) return;
            if (m.shots.Exists(s => s.kind == MoonShotKind.Spawn && s.to.y == lane)) continue;
            if (AllPieces(h).Exists(q => h.TypeOf(q) == PieceType.MoonGiant && h.YOf(q) == lane)) continue;
            m.spawnSerial++;
            AddSpawn(h, PieceType.MoonGiant, new MatchSquare(MoonRules.GiantTopX, lane), MoonRules.GiantSpawnSec);
        }
    }

    // ------------------------------------------------------------
    //  第 2 階層
    // ------------------------------------------------------------

    static void TickFloor2(IBossHost<TPiece> h)
    {
        MoonState m = h.Boss.moon;
        if (h.Raid.gateOpen || h.Now < m.spawnNext) return;
        m.spawnNext = h.Now + Ticks(MoonRules.SpawnEverySec);
        int alive = 0;
        foreach (PieceType t in MoonRules.Soldiers) alive += Count(h, t);
        alive += m.shots.FindAll(s => s.kind == MoonShotKind.Spawn).Count;
        if (alive >= MoonRules.SpawnMax) return;
        // 始めの 4 体は 1 種類ずつ。そのあとはランダム
        PieceType type = m.spawnSerial < MoonRules.Soldiers.Length ? MoonRules.Soldiers[m.spawnSerial] : MoonRules.Soldiers[BossEngine<TPiece>.Pick(h, MoonRules.Soldiers.Length)];
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        // 動力源のまわり（なければ盤のどこか）の、王将から 2 マス以上離れた空いたマス
        foreach (int ring in new[] { 2, 9 })
        {
            List<MatchSquare> cand = new List<MatchSquare>();
            foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder())
            {
                if (Dist(c.x, c.y, 4, 4) > ring || !IsOpenCell(h, c.x, c.y) || h.IsHazard(c.x, c.y)) continue;
                if (king != null && Dist(c.x, c.y, h.XOf(king), h.YOf(king)) < 2) continue;
                if (m.shots.Exists(s => s.kind == MoonShotKind.Spawn && s.to == c)) continue;
                cand.Add(c);
            }
            if (cand.Count == 0) continue;
            m.spawnSerial++;
            AddSpawn(h, type, cand[BossEngine<TPiece>.Pick(h, cand.Count)], MoonRules.SpawnWarnSec);
            return;
        }
    }

    // ------------------------------------------------------------
    //  第 3 階層：回り続ける床
    // ------------------------------------------------------------

    static void TickIsland(IBossHost<TPiece> h)
    {
        MoonState m = h.Boss.moon;
        if (m.islandStep < 0 || m.islandNext < 0 || h.Now < m.islandNext) return;
        MatchSquare from = m.Island;
        int next = (m.islandStep + 1) % MoonRules.Ring.Length;
        MatchSquare to = MoonRules.Ring[next];
        int dx = to.x - from.x, dy = to.y - from.y;
        List<MatchSquare> before = GiantRules.Cells(from.x, from.y), after = GiantRules.Cells(to.x, to.y);
        // 床の 9 マスは進む向きへ 1 マス。新しく床になる 3 マスに浮いていた駒（翼状態）は、床の抜けた 3 マスへ
        List<MatchSquare> src = new List<MatchSquare>(before), dst = before.ConvertAll(c => new MatchSquare(c.x + dx, c.y + dy));
        List<MatchSquare> lead = after.FindAll(c => !before.Contains(c)), trail = before.FindAll(c => !after.Contains(c));
        src.AddRange(lead);
        dst.AddRange(trail);
        m.islandStep = next;
        m.islandNext = h.Now + Ticks(MoonRules.IslandStepSec);
        h.ShiftCells(src, dst);
        // 床の上のマスを狙っているビットの照準も、床と一緒に動く
        for (int i = 0; i < m.bits.Count; i++)
        {
            MoonOuterBit bit = m.bits[i];
            if (!bit.aim.hasCell || !before.Contains(bit.aim.Cell)) continue;
            bit.aim.x += dx;
            bit.aim.y += dy;
            m.bits[i] = bit;
        }
        h.Emit(new BossEvent { Type = BossEventType.MoonIsland, From = from, To = to, Sec = MoonRules.IslandStepSec });
    }

    // 今から ticks 後までに、床が動くマス数（段・筋）
    static MatchSquare IslandDrift(IBossHost<TPiece> h, int ticks)
    {
        MoonState m = h.Boss.moon;
        if (m.islandStep < 0 || m.islandNext < 0 || h.Now + ticks < m.islandNext) return new MatchSquare(0, 0);
        int n = 1 + (h.Now + ticks - m.islandNext) / Ticks(MoonRules.IslandStepSec);
        MatchSquare a = m.Island, b = MoonRules.Ring[(m.islandStep + n) % MoonRules.Ring.Length];
        return new MatchSquare(b.x - a.x, b.y - a.y);
    }

    // ------------------------------------------------------------
    //  第 4 階層
    // ------------------------------------------------------------

    static void TickFloor4(IBossHost<TPiece> h)
    {
        MoonState m = h.Boss.moon;
        RaidState r = h.Raid;
        if (r.gateOpen || m.phase == 2) return;
        if (m.phase == 0)
        {
            int alive = Count(h, PieceType.MoonRyuou) + Count(h, PieceType.MoonRyuma);
            r.floorAlive = alive;
            r.floorKills = r.floorSpawned - alive;
            if (alive > 0 || m.shots.Exists(s => s.kind == MoonShotKind.Spawn)) return;
            m.phase = 1;
            m.spawnNext = h.Now + Ticks(MoonRules.SentinelWaitSec);
            return;
        }
        if (h.Now < m.spawnNext) return;
        MatchSquare? c = FreeCell(h, 3) ?? FreeCell(h, 1);
        if (!c.HasValue) return;
        m.phase = 2;
        r.switches = 1;
        SetBody(h, BossDefs.MoonSentinel, c.Value.x, c.Value.y);
        h.Emit(new BossEvent { Type = BossEventType.FloorProgress, At = c.Value, Text = "番人が現れた！" });
    }

    // 王将から minDist マス以上離れた、空いた安全なマスからランダムに 1 つ（なければ null）。maxDist 以下に限ることもできる
    static MatchSquare? FreeCell(IBossHost<TPiece> h, int minDist, int maxDist = BoardCells.Size)
    {
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        List<MatchSquare> cand = new List<MatchSquare>();
        foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder())
        {
            int d = king != null ? Dist(c.x, c.y, h.XOf(king), h.YOf(king)) : minDist;
            if (d < minDist || d > maxDist || !IsOpenCell(h, c.x, c.y) || h.IsHazard(c.x, c.y)) continue;
            cand.Add(c);
        }
        return cand.Count > 0 ? cand[BossEngine<TPiece>.Pick(h, cand.Count)] : (MatchSquare?)null;
    }

    // 番人：攻撃の合間に歩く（王将へ寄る。隣まで来たら、まわりを動く）
    static void Roam(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        if (IsSkyFort(h))
        {
            SkyRoam(h);
            return;
        }
        if (b.id != BossDefs.MoonSentinel.Id || b.ai.phase != BossAiState.Cooldown || m.forced.Length > 0 || h.Now < m.roamNext) return;
        m.roamNext = h.Now + Ticks(MoonRules.RoamSec);
        TPiece t = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        if (t == null) return;
        int tx = h.XOf(t), ty = h.YOf(t), now = Dist(b.x, b.y, tx, ty);
        List<int[]> ok = new List<int[]>();
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            int x = b.x + d[0], y = b.y + d[1];
            if (!IsOpenCell(h, x, y)) continue;
            int dist = Dist(x, y, tx, ty);
            if (dist < now || (now <= 2 && dist <= 2)) ok.Add(d);
        }
        if (ok.Count == 0) return;
        int[] go = ok[BossEngine<TPiece>.Pick(h, ok.Count)];
        BossEngine<TPiece>.MoveBoss(h, go[0], go[1], "");
        BossEngine<TPiece>.FaceToward(h, t);
    }

    // ------------------------------------------------------------
    //  ボスの攻撃（BossEngine の状態機械から）
    // ------------------------------------------------------------

    // 今その攻撃を選べるか（届く相手がいない剣・もう張っているバリアなどは選ばない）
    public static bool CanUse(IBossHost<TPiece> h, string id)
    {
        if (SkyRules.Owns(id)) return CanUseSky(h, id);
        BossState b = h.Boss;
        MoonState m = b.moon;
        switch (id)
        {
            case "moonSword":
            case "moonSpin":
                return Nearest(h, b.x, b.y, 1) != null;
            case "moonLongSword":
                return LongSwordDir(h) != null;
            case "moonWall":
            {
                int walls = 0;
                foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder()) if (h.CanHitWall(c.x, c.y)) walls++;
                return walls < MoonRules.WallMax && WallCells(h).Count > 0;
            }
            case "moonIce":
            case "moonBolt":
                return !KingStunned(h); // 動けない王将に、氷・雷を重ねない（ずっと動けないままにしない）
            case "moonBits": return Count(h, PieceType.MoonBit) == 0;
            case "moonBarrier": return m.barrierHp <= 0;
            case "moonForge":
            {
                foreach (PieceType t in MoonRules.Phantoms) if (Count(h, t) > 0) return false;
                return PhantomPlaces(h).Count > 0;
            }
            default: return true;
        }
    }

    static bool KingStunned(IBossHost<TPiece> h)
    {
        foreach (MoonStun s in h.Boss.moon.stuns)
        {
            TPiece q = BossEngine<TPiece>.FindBySerial(h, s.serial);
            if (q != null && h.TypeOf(q) == PieceType.King) return true;
        }
        return false;
    }

    // 攻撃の範囲（予告を始めるとき。null なら範囲を出さない）
    public static List<MatchSquare> AttackCells(IBossHost<TPiece> h, BossAttackDef atk)
    {
        if (SkyRules.Owns(atk.Id)) return SkyAttackCells(h, atk);
        BossState b = h.Boss;
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        int kx = king != null ? h.XOf(king) : 0, ky = king != null ? h.YOf(king) : 4;
        switch (atk.Id)
        {
            // ---- 月王
            case "moonBits":
            {
                // 体に接するまわりの空いたマスから、1〜4 マス
                int n = 1 + BossEngine<TPiece>.Pick(h, MoonRules.KingBitMax);
                List<MatchSquare> cand = new List<MatchSquare>();
                foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder())
                {
                    if (c.x < b.x - 1 || c.x > b.x + b.h || c.y < b.y - 1 || c.y > b.y + b.w || !IsOpenCell(h, c.x, c.y)) continue;
                    cand.Add(c);
                }
                List<MatchSquare> res = new List<MatchSquare>();
                while (res.Count < n && cand.Count > 0)
                {
                    int i = BossEngine<TPiece>.Pick(h, cand.Count);
                    res.Add(cand[i]);
                    cand.RemoveAt(i);
                }
                return res;
            }
            case "moonLaser":
            {
                // 王将のいる 3 筋（縦）か 3 段（横）。盤の端では、破壊砲と同じく 3 列が盤に収まるようにずらす
                List<List<MatchSquare>> options = new List<List<MatchSquare>> { BandCells(b, kx, ky, false), BandCells(b, kx, ky, true) };
                return options[BossEngine<TPiece>.PickAimed(h, options, o => o)];
            }
            case "moonForge":
            {
                List<MatchSquare> places = PhantomPlaces(h);
                if (places.Count == 0) return new List<MatchSquare>();
                b.ai.hasNext = true;
                b.ai.next = places[BossEngine<TPiece>.Pick(h, places.Count)];
                return GiantRules.Cells(b.ai.next.x, b.ai.next.y);
            }
            // ---- 守護プログラム（第 3 階層）
            case "moonRay":
            {
                // 放つときに王将がいるはずのマス（床の動きを先読み）へ向けて 1 本。HP が半分を切ると、床のほかのマスへもう 1 本
                MatchSquare drift = b.moon.IsFloor(kx, ky) ? IslandDrift(h, Ticks(atk.TelegraphSec)) : new MatchSquare(0, 0);
                AddRay(h, atk, new MatchSquare(kx + drift.x, ky + drift.y));
                if (b.hp * 2 <= b.maxHp)
                {
                    MatchSquare c = b.moon.Island;
                    List<MatchSquare> cells = GiantRules.Cells(c.x + drift.x, c.y + drift.y).FindAll(q => q != new MatchSquare(kx + drift.x, ky + drift.y));
                    AddRay(h, atk, cells[BossEngine<TPiece>.Pick(h, cells.Count)]);
                }
                return null;
            }
            case "moonCharge":
                return ChargeCells(h, atk, kx, ky);
            // ---- 番人
            case "moonSword":
            {
                TPiece t = Nearest(h, b.x, b.y, 1) ?? king;
                if (t == null) return new List<MatchSquare>();
                DirTo(b.x, b.y, h.XOf(t), h.YOf(t), out int dx, out int dy);
                return SwordCells(b.x, b.y, dx, dy);
            }
            case "moonLongSword":
            {
                int[] d = LongSwordDir(h) ?? DirArray(b.x, b.y, kx, ky);
                return Line(h, b.x, b.y, d[0], d[1], MoonRules.LongSwordReach);
            }
            case "moonBash":
            {
                int[] d = DirArray(b.x, b.y, kx, ky);
                List<MatchSquare> line = Line(h, b.x, b.y, d[0], d[1], MoonRules.BashReach);
                b.ai.hasNext = line.Count > 0;
                if (line.Count > 0) b.ai.next = line[line.Count - 1];
                return line;
            }
            case "moonPhalanx":
            {
                int[] d = DirArray(b.x, b.y, kx, ky);
                return Line(h, b.x, b.y, d[0], d[1], MoonRules.LongSwordReach);
            }
            case "moonSpin":
            case "moonSpinMove":
                return Around(b.x, b.y);
            case "moonWall":
                return WallCells(h);
            case "moonWarp":
            {
                MatchSquare? c = FreeCell(h, 1, 2) ?? FreeCell(h, 1);
                b.ai.hasNext = c.HasValue;
                if (!c.HasValue) return new List<MatchSquare>();
                b.ai.next = c.Value;
                return new List<MatchSquare> { c.Value };
            }
            case "moonFire":
            case "moonIce":
            case "moonBolt":
            {
                // 王将（ときどき、ほかの駒）のいるマスへ。範囲は軌跡と、着弾したときの 3×3
                List<TPiece> targets = BossEngine<TPiece>.AimCandidates(h);
                TPiece t = king != null && (targets.Count < 2 || BossEngine<TPiece>.Pick(h, 3) > 0) ? king : targets.Count > 0 ? targets[BossEngine<TPiece>.Pick(h, targets.Count)] : null;
                if (t == null) return new List<MatchSquare>();
                b.ai.hasNext = true;
                b.ai.next = new MatchSquare(h.XOf(t), h.YOf(t));
                List<MatchSquare> res = Area(b.ai.next, 1);
                foreach (MatchSquare c in PieceRules.ArrowPath(b.x, b.y, b.ai.next.x, b.ai.next.y)) if (!res.Contains(c)) res.Add(c);
                return res;
            }
            default: // 飛び立つ・盾・バリア
                return null;
        }
    }

    // 一発の攻撃（予告が終わったとき）
    public static void Apply(IBossHost<TPiece> h, BossAttackDef atk, List<MatchSquare> cells)
    {
        if (SkyRules.Owns(atk.Id))
        {
            ApplySky(h, atk, cells);
            return;
        }
        BossState b = h.Boss;
        MoonState m = b.moon;
        MatchSquare me = Center(b);
        switch (atk.Id)
        {
            case "moonBits":
            {
                int n = 0;
                foreach (MatchSquare c in cells)
                {
                    if (!IsOpenCell(h, c.x, c.y)) continue;
                    TPiece q = SpawnUnit(h, PieceType.MoonBit, c);
                    if (q == null) continue;
                    int i = m.units.FindIndex(u => u.serial == h.SerialOf(q));
                    MoonUnit unit = m.units[i];
                    unit.next = h.Now + Ticks(0.25f * n++); // 同時に撃たないように、少しずつずらす
                    unit.second = h.Now + Ticks(MoonRules.KingBitLifeSec);
                    m.units[i] = unit;
                }
                return;
            }
            case "moonBarrier":
                m.barrierHp = MoonRules.BarrierHp;
                m.barrierUntil = h.Now + Ticks(MoonRules.BarrierSec);
                h.Emit(new BossEvent { Type = BossEventType.MoonBarrier, Attack = atk.Id, At = me, Hp = m.barrierHp, MaxHp = MoonRules.BarrierHp, Sec = MoonRules.BarrierSec });
                m.forced = BossEngine<TPiece>.ChooseAttack(h) ?? ""; // すぐに別の行動へ移る
                return;
            case "moonForge":
            {
                PieceType type = MoonRules.Phantoms[BossEngine<TPiece>.Pick(h, MoonRules.Phantoms.Length)];
                List<MatchSquare> places = PhantomPlaces(h);
                if (places.Count == 0) return;
                MatchSquare c = b.ai.hasNext && places.Contains(b.ai.next) ? b.ai.next : places[BossEngine<TPiece>.Pick(h, places.Count)];
                SpawnUnit(h, type, c);
                return;
            }
            case "moonRay":
                return; // レーザーは予告（shots）のまま放たれる
            case "moonCharge":
                h.Emit(new BossEvent { Type = BossEventType.MoonFire, Attack = atk.Id, From = me, At = new MatchSquare(b.ai.next.x + 1, b.ai.next.y + 1), Cells = new List<MatchSquare>(cells) });
                BossEngine<TPiece>.HitCells(h, cells, atk.Id);
                return;
            case "moonBash":
            {
                // まっすぐ突っ込む（途中が塞がっていれば、その手前まで）
                MatchSquare? stop = null;
                foreach (MatchSquare c in cells)
                {
                    if (!BossEngine<TPiece>.CanBossStand(h, c.x, c.y)) break;
                    stop = c;
                }
                if (stop.HasValue) BossEngine<TPiece>.JumpBoss(h, stop.Value.x, stop.Value.y, atk.Id, cells);
                else BossEngine<TPiece>.HitCells(h, cells, atk.Id);
                return;
            }
            case "moonWall":
                foreach (MatchSquare c in cells) if (IsOpenCell(h, c.x, c.y)) h.BuildWall(c.x, c.y);
                return;
            case "moonWarp":
            {
                MatchSquare? to = b.ai.hasNext && IsOpenCell(h, b.ai.next.x, b.ai.next.y) ? b.ai.next : FreeCell(h, 1, 2) ?? FreeCell(h, 1);
                if (!to.HasValue) return;
                b.x = to.Value.x;
                b.y = to.Value.y;
                BossEngine<TPiece>.FaceToward(h, BossEngine<TPiece>.FindKing(h, PlayerType.Player1));
                h.Emit(new BossEvent { Type = BossEventType.MoonWarp, From = me, To = to.Value, Text = "ワープ" });
                m.forced = Nearest(h, b.x, b.y, 1) != null ? "moonSword" : LongSwordDir(h) != null ? "moonLongSword" : "";
                return;
            }
            case "moonFire":
            case "moonIce":
            case "moonBolt":
            {
                if (!b.ai.hasNext) return;
                List<MatchSquare> path = PieceRules.ArrowPath(b.x, b.y, b.ai.next.x, b.ai.next.y);
                if (path.Count == 0) path.Add(b.ai.next);
                MoonShot s = AddShot(h, MoonShotKind.Orb, atk.Id, path, MoonRules.OrbCellSec);
                s.from = me;
                s.to = b.ai.next;
                s.step = -1;
                h.Emit(new BossEvent { Type = BossEventType.MoonFire, Attack = atk.Id, From = me, At = s.to, Cells = new List<MatchSquare>(path), Sec = MoonRules.OrbCellSec * path.Count });
                return;
            }
            default:
                BossEngine<TPiece>.HitCells(h, cells, atk.Id);
                return;
        }
    }

    // 続く行動の始め（ファランクス・一閃・旋回突撃）
    public static void BeginLasting(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        b.ai.hasData = true;
        if (SkyRules.Owns(atk.Id))
        {
            BeginSkyLasting(h, atk);
            return;
        }
        switch (atk.Id)
        {
            case "moonPhalanx":
                m.count = MoonRules.ThrustCount;
                BossEngine<TPiece>.HitCells(h, b.ai.cells, atk.Id);
                m.count--;
                PlanLasting(h, atk);
                break;
            case "moonFlash":
                m.count = MoonRules.FlashCount;
                m.airborne = true;
                h.Emit(new BossEvent { Type = BossEventType.MoonWarp, From = Center(b), To = MatchSquare.None, Text = "飛び立つ" });
                PlanLasting(h, atk);
                break;
            case "moonSpinMove":
                m.count = MoonRules.SpinCount;
                BossEngine<TPiece>.HitCells(h, b.ai.cells, atk.Id);
                PlanLasting(h, atk);
                break;
        }
    }

    // 続く行動の、次の 1 回の範囲を決めて表示する
    static void PlanLasting(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        b.ai.hasNext = false;
        if (m.count <= 0)
        {
            b.ai.nextAt = -1;
            b.ai.hasCells = false;
            b.ai.cells = new List<MatchSquare>();
            return;
        }
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        int kx = king != null ? h.XOf(king) : 0, ky = king != null ? h.YOf(king) : 4;
        float sec = MoonRules.SpinEverySec;
        List<MatchSquare> cells;
        switch (atk.Id)
        {
            case "moonPhalanx":
            {
                sec = MoonRules.ThrustEverySec;
                BossEngine<TPiece>.FaceToward(h, king);
                int[] d = DirArray(b.x, b.y, kx, ky);
                cells = Line(h, b.x, b.y, d[0], d[1], MoonRules.LongSwordReach);
                break;
            }
            case "moonFlash":
            {
                // 9 段・9 筋のどれか（駒のいる列ほど選ばれやすい）
                sec = MoonRules.FlashEverySec;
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
                cells = lines[BossEngine<TPiece>.PickAimed(h, lines, o => o)];
                break;
            }
            default:
            {
                // 旋回突撃：王将の方へ 1 マス（塞がっていれば、その場で回る）
                int[] d = DirArray(b.x, b.y, kx, ky);
                bool go = false;
                foreach (int[] way in new[] { d, new[] { d[0], 0 }, new[] { 0, d[1] } })
                {
                    if ((way[0] == 0 && way[1] == 0) || !BossEngine<TPiece>.CanBossStand(h, b.x + way[0], b.y + way[1])) continue;
                    d = way;
                    go = true;
                    break;
                }
                b.ai.hasNext = go;
                if (go) b.ai.next = new MatchSquare(b.x + d[0], b.y + d[1]);
                cells = go ? Area(b.ai.next, 1) : Around(b.x, b.y);
                break;
            }
        }
        b.ai.nextAt = h.Now + Ticks(sec);
        b.ai.hasCells = true;
        b.ai.cells = cells;
        h.Emit(new BossEvent { Type = BossEventType.StepWarn, Attack = atk.Id, Sec = sec, HasTo = b.ai.hasNext, To = b.ai.next, Cells = new List<MatchSquare>(cells) });
    }

    // 続く行動の毎 tick
    public static void LastingTick(IBossHost<TPiece> h, BossAttackDef atk)
    {
        if (SkyRules.Owns(atk.Id))
        {
            SkyLastingTick(h, atk);
            return;
        }
        BossState b = h.Boss;
        MoonState m = b.moon;
        if (b.ai.nextAt < 0 || h.Now < b.ai.nextAt) return;
        List<MatchSquare> cells = b.ai.cells;
        TPiece trampled = null;
        if (atk.Id == "moonFlash") h.Emit(new BossEvent { Type = BossEventType.MoonFire, Attack = atk.Id, From = cells[0], At = cells[cells.Count - 1], Cells = new List<MatchSquare>(cells) });
        if (atk.Id == "moonSpinMove" && b.ai.hasNext && BossEngine<TPiece>.CanBossStand(h, b.ai.next.x, b.ai.next.y))
        {
            // 踏まれた駒は攻撃を受けて、隣へ押し出される。同じ 1 歩の回転斬りには、もう当たらない
            if (!h.OldMoonSpin) trampled = h.PieceAt(b.ai.next.x, b.ai.next.y);
            BossEngine<TPiece>.MoveBoss(h, b.ai.next.x - b.x, b.ai.next.y - b.y, atk.Id);
            cells = Around(b.x, b.y);
        }
        BossEngine<TPiece>.HitCells(h, cells, atk.Id, trampled);
        m.count--;
        PlanLasting(h, atk);
    }

    // 続く行動の終わり
    public static void EndLasting(IBossHost<TPiece> h, BossAttackDef atk)
    {
        if (SkyRules.Owns(atk.Id))
        {
            EndSkyLasting(h, atk);
            return;
        }
        BossState b = h.Boss;
        MoonState m = b.moon;
        m.count = 0;
        if (atk.Id == "moonGuard") m.forced = "moonBash"; // 盾のあとは、すぐにシールドバッシュ
        if (atk.Id == "moonFlash")
        {
            MatchSquare? c = FreeCell(h, 2) ?? FreeCell(h, 1);
            if (c.HasValue)
            {
                b.x = c.Value.x;
                b.y = c.Value.y;
            }
            m.airborne = false;
            h.Emit(new BossEvent { Type = BossEventType.MoonWarp, From = MatchSquare.None, To = new MatchSquare(b.x, b.y), Text = "降り立つ" });
        }
        h.Emit(new BossEvent { Type = BossEventType.StepWarn, Cells = new List<MatchSquare>(), Sec = 0f });
    }

    // ------------------------------------------------------------
    //  細光線・突進（第 3 階層の守護プログラム）
    // ------------------------------------------------------------

    static void AddRay(IBossHost<TPiece> h, BossAttackDef atk, MatchSquare aim)
    {
        BossState b = h.Boss;
        MatchSquare c = Center(b);
        int dx = aim.x - c.x, dy = aim.y - c.y, n = System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dy));
        if (n == 0) return;
        List<MatchSquare> ray = new List<MatchSquare>();
        for (int k = 1; ; k++)
        {
            int x = c.x + BossEngine<TPiece>.RoundDiv(dx * k, n), y = c.y + BossEngine<TPiece>.RoundDiv(dy * k, n);
            if (!In(x, y)) break;
            if (!b.CoversAt(b.x, b.y, x, y)) ray.Add(new MatchSquare(x, y));
        }
        if (ray.Count == 0) return;
        MoonShot s = AddShot(h, MoonShotKind.Beam, atk.Id, ray, atk.TelegraphSec);
        s.from = c;
        s.to = aim;
    }

    // 突進の範囲：突っ込む先（3×3）と通り道。突っ込むときの床の 9 マスのうち、3 マス以上は空くものから選ぶ（王将がいるはずのマスに当たるものほど選ばれやすい）
    static List<MatchSquare> ChargeCells(IBossHost<TPiece> h, BossAttackDef atk, int kx, int ky)
    {
        BossState b = h.Boss;
        MoonState m = b.moon;
        MatchSquare drift = IslandDrift(h, Ticks(atk.TelegraphSec));
        MatchSquare c = m.Island;
        List<MatchSquare> floor = GiantRules.Cells(c.x + drift.x, c.y + drift.y);
        MatchSquare king = new MatchSquare(kx + drift.x, ky + drift.y);
        List<MatchSquare> places = new List<MatchSquare>();
        List<int> weights = new List<int>();
        int total = 0;
        foreach (MatchSquare p in BossEngine<TPiece>.BoardOrder())
        {
            if ((p.x == b.x && p.y == b.y) || p.x + b.h > BoardCells.Size || p.y + b.w > BoardCells.Size) continue;
            List<MatchSquare> path = BossEngine<TPiece>.DashCells(b, p.x, p.y);
            int hit = floor.FindAll(q => path.Contains(q)).Count;
            if (hit < 2 || hit > 6) continue;
            int w = path.Contains(king) ? 6 : 1;
            places.Add(p);
            weights.Add(w);
            total += w;
        }
        if (places.Count == 0) return new List<MatchSquare>();
        int r = BossEngine<TPiece>.Pick(h, total), at = places.Count - 1;
        for (int i = 0; i < weights.Count; i++)
        {
            r -= weights[i];
            if (r >= 0) continue;
            at = i;
            break;
        }
        b.ai.hasNext = true;
        b.ai.next = places[at];
        return BossEngine<TPiece>.DashCells(b, places[at].x, places[at].y);
    }

    // ------------------------------------------------------------
    //  番人の弾（炎・氷・雷）と、氷漬け・電流のマス
    // ------------------------------------------------------------

    // 弾を 1 マス進める：プレイヤーの駒・壁に当たるか、狙ったマスに着いたら着弾する
    static void TickOrb(IBossHost<TPiece> h, MoonShot s)
    {
        s.step++;
        s.at = h.Now + Ticks(MoonRules.OrbCellSec);
        MatchSquare c = s.cells[s.step];
        if (s.step < s.cells.Count - 1 && !IsPlayerPiece(h, h.PieceAt(c.x, c.y)) && !h.CanHitWall(c.x, c.y)) return;
        MoonState m = h.Boss.moon;
        m.shots.Remove(s);
        List<MatchSquare> area = Area(c, 1);
        float sec;
        if (s.attack == "moonFire")
        {
            sec = MoonRules.FireSec;
            BossEngine<TPiece>.HitCells(h, area, s.attack);
            foreach (MatchSquare q in area) h.Ignite(q.x, q.y, Ticks(sec)); // すでにいる駒には影響しない。あとから入った駒が消失する（王将は HP -1。炎の中から歩いて出るなら減らない）
        }
        else if (s.attack == "moonIce")
        {
            sec = MoonRules.IceSec;
            m.zones.Add(new MoonZone { kind = MoonZoneKind.Ice, until = h.Now + Ticks(sec), cells = area });
            foreach (TPiece q in PiecesIn(h, area)) Stun(h, q, sec, MoonZoneKind.Ice);
        }
        else
        {
            sec = MoonRules.ShockSec;
            m.zones.Add(new MoonZone { kind = MoonZoneKind.Shock, until = h.Now + Ticks(sec), cells = area });
        }
        h.Emit(new BossEvent { Type = BossEventType.MoonZone, Attack = s.attack, At = c, Cells = area, Sec = sec });
    }

    // 電流のマスにいる駒をしびれさせる（同じ電流では 1 枚につき 1 回）
    static void TickShock(IBossHost<TPiece> h)
    {
        foreach (MoonZone z in h.Boss.moon.zones)
        {
            if (z.kind != MoonZoneKind.Shock) continue;
            foreach (TPiece q in PiecesIn(h, z.cells))
            {
                int serial = h.SerialOf(q);
                if (z.hits.Contains(serial) || h.HasWing(q)) continue;
                z.hits.Add(serial);
                Stun(h, q, MoonRules.ParalyzeSec, MoonZoneKind.Shock);
            }
        }
    }

    // 駒を sec 秒動けなくする（無敵の駒には効かない）
    static void Stun(IBossHost<TPiece> h, TPiece q, float sec, int kind)
    {
        if (h.IsInvincible(q)) return;
        MoonState m = h.Boss.moon;
        int serial = h.SerialOf(q);
        h.Immobilize(q, Ticks(sec));
        m.stuns.RemoveAll(s => s.serial == serial && s.until <= h.Now + Ticks(sec));
        m.stuns.Add(new MoonStun { serial = serial, until = h.Now + Ticks(sec), kind = kind });
        h.Emit(new BossEvent { Type = BossEventType.MoonStun, Piece = q, At = new MatchSquare(h.XOf(q), h.YOf(q)), Sec = sec, Hits = kind });
    }

    // ------------------------------------------------------------
    //  月王のバリア
    // ------------------------------------------------------------

    // バリアがダメージ amount を受ける。受けた分を返す（余った分は、月王には届かない）
    public static int HitBarrier(IBossHost<TPiece> h, int amount, BossHit hit, MatchSquare at)
    {
        MoonState m = h.Boss.moon;
        int got = System.Math.Min(m.barrierHp, amount);
        if (got <= 0) return 0;
        m.barrierHp -= got;
        h.Emit(new BossEvent { Type = BossEventType.MoonBarrierHit, Amount = got, Hp = m.barrierHp, MaxHp = MoonRules.BarrierHp, Source = hit, At = at });
        if (m.barrierHp <= 0) EndBarrier(h, true);
        return got;
    }

    static void EndBarrier(IBossHost<TPiece> h, bool broken)
    {
        MoonState m = h.Boss.moon;
        m.barrierHp = 0;
        m.barrierUntil = 0;
        h.Emit(new BossEvent { Type = BossEventType.MoonBarrierEnd, At = Center(h.Boss), Locked = broken });
    }

    // ------------------------------------------------------------
    //  盤を読む
    // ------------------------------------------------------------

    static List<TPiece> AllPieces(IBossHost<TPiece> h)
    {
        List<TPiece> res = new List<TPiece>();
        foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder())
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (q != null && !res.Contains(q)) res.Add(q);
        }
        return res;
    }

    static int Count(IBossHost<TPiece> h, PieceType type) => AllPieces(h).FindAll(q => h.TypeOf(q) == type).Count;

    static bool IsPlayerPiece(IBossHost<TPiece> h, TPiece q) => q != null && h.OwnerOf(q) == PlayerType.Player1;

    // 範囲にいるプレイヤーの駒（巨人は 1 回だけ）
    static List<TPiece> PiecesIn(IBossHost<TPiece> h, List<MatchSquare> cells)
    {
        List<TPiece> res = new List<TPiece>();
        foreach (MatchSquare c in cells)
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (IsPlayerPiece(h, q) && !res.Contains(q)) res.Add(q);
        }
        return res;
    }

    // 駒もボスもいない、入れるマスか（炎上・落とし穴は見ない）
    static bool IsOpenCell(IBossHost<TPiece> h, int x, int y)
    {
        return In(x, y) && h.PieceAt(x, y) == null && !h.IsBlocked(x, y) && !h.Boss.Covers(x, y) && !h.Boss.IsSky(x, y) && !h.Boss.IsIced(x, y);
    }

    // (x, y) にいちばん近いプレイヤーの駒（maxDist 以内。同じ近さなら王将、そのあとは盤の順。いなければ null）
    static TPiece Nearest(IBossHost<TPiece> h, int x, int y, int maxDist = BoardCells.Size)
    {
        TPiece best = null;
        int bestD = int.MaxValue;
        foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder())
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (!IsPlayerPiece(h, q)) continue;
            int d = Dist(x, y, c.x, c.y) * 2 - (h.TypeOf(q) == PieceType.King ? 1 : 0);
            if (Dist(x, y, c.x, c.y) > maxDist || d >= bestD) continue;
            bestD = d;
            best = q;
        }
        return best;
    }

    // (x, y) から (tx, ty) への向き（8 方向に丸める。同じマスなら手前）
    static void DirTo(int x, int y, int tx, int ty, out int dx, out int dy)
    {
        int vx = tx - x, vy = ty - y, ax = System.Math.Abs(vx), ay = System.Math.Abs(vy);
        dx = 2 * ax >= ay ? System.Math.Sign(vx) : 0;
        dy = 2 * ay >= ax ? System.Math.Sign(vy) : 0;
        if (dx == 0 && dy == 0) dx = -1;
    }

    static int[] DirArray(int x, int y, int tx, int ty)
    {
        DirTo(x, y, tx, ty, out int dx, out int dy);
        return new[] { dx, dy };
    }

    // (x, y) から (dx, dy) の向きへまっすぐ、最大 reach マス（破壊マス・守護プログラムの手前まで。壁は、そのマスまで）
    static List<MatchSquare> Line(IBossHost<TPiece> h, int x, int y, int dx, int dy, int reach)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        for (int k = 1; k <= reach; k++)
        {
            int cx = x + dx * k, cy = y + dy * k;
            if (!In(cx, cy) || h.Boss.Covers(cx, cy)) break;
            if (h.CanHitWall(cx, cy)) { res.Add(new MatchSquare(cx, cy)); break; }
            if (h.IsBlocked(cx, cy)) break;
            TPiece q = h.PieceAt(cx, cy);
            if (q != null && !IsPlayerPiece(h, q)) break;
            res.Add(new MatchSquare(cx, cy));
        }
        return res;
    }

    // 魔法「剣」と同じ、(dx, dy) の側の 3 マス
    static List<MatchSquare> SwordCells(int x, int y, int dx, int dy)
    {
        return PieceRules.SwordSquares(PlayerType.Player2, x, y, PieceRules.SwordOrientOf(PlayerType.Player2, dx, dy)).FindAll(c => In(c.x, c.y));
    }

    static List<MatchSquare> Around(int x, int y)
    {
        List<MatchSquare> res = Area(new MatchSquare(x, y), 1);
        res.Remove(new MatchSquare(x, y));
        return res;
    }

    static List<MatchSquare> Area(MatchSquare c, int r)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        for (int x = c.x + r; x >= c.x - r; x--)
        {
            for (int y = c.y - r; y <= c.y + r; y++) if (In(x, y)) res.Add(new MatchSquare(x, y));
        }
        return res;
    }

    // (x, y) を通る 3 筋（縦）か 3 段（横）の帯（魔法「破壊砲」と同じ形。ボスの体のマスは除く）
    static List<MatchSquare> BandCells(BossState b, int x, int y, bool horizontal)
    {
        int mid = System.Math.Max(1, System.Math.Min(BoardCells.Size - 2, horizontal ? x : y));
        List<MatchSquare> res = new List<MatchSquare>();
        for (int a = 0; a < BoardCells.Size; a++)
        {
            for (int k = -1; k <= 1; k++)
            {
                MatchSquare c = horizontal ? new MatchSquare(mid - k, a) : new MatchSquare(BoardCells.Size - 1 - a, mid + k);
                if (!b.CoversAt(b.x, b.y, c.x, c.y)) res.Add(c);
            }
        }
        return res;
    }

    // 番人からまっすぐ 3 マス以内にプレイヤーの駒がいる向き（いちばん近い駒。いなければ null）
    static int[] LongSwordDir(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        int[] best = null;
        int bestAt = int.MaxValue;
        foreach (int[] d in BossEngine<TPiece>.Dirs)
        {
            int at = Line(h, b.x, b.y, d[0], d[1], MoonRules.LongSwordReach).FindIndex(c => IsPlayerPiece(h, h.PieceAt(c.x, c.y)));
            if (at < 0 || at >= bestAt) continue;
            bestAt = at;
            best = d;
        }
        return best;
    }

    // 壁を建てるマス：王将の側の 3 マスのうち、空いているマス
    static List<MatchSquare> WallCells(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        if (king == null) return new List<MatchSquare>();
        DirTo(b.x, b.y, h.XOf(king), h.YOf(king), out int dx, out int dy);
        return SwordCells(b.x, b.y, dx, dy).FindAll(c => IsOpenCell(h, c.x, c.y) && h.IsPlainCell(c.x, c.y));
    }

    // 幻影のボス駒（3×3）を出せる中央のマス
    static List<MatchSquare> PhantomPlaces(IBossHost<TPiece> h)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        foreach (MatchSquare c in BossEngine<TPiece>.BoardOrder(1))
        {
            if (!GiantRules.Cells(c.x, c.y).Exists(q => !IsOpenCell(h, q.x, q.y) || !h.IsPlainCell(q.x, q.y))) res.Add(c);
        }
        return res;
    }
}

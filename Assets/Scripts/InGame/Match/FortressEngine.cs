using System.Collections.Generic;

// 要塞（アドベンチャー形式のボス。BossDefs.Yousai・BossDef.IsFortress）の階層の決まり（FortressRules）と進行（FortressEngine）。
// 対局（GameSystem.Boss.cs の BossHostImpl）と盤面のシミュレーション（BoardSimulator.Boss.cs の SnapshotBossHost）の両方が、
// BossEngine.Tick から同じこの進行を使う（盤の読み書きだけを IBossHost で受け持つ）。MonoBehaviour に依存しない。
//
// 座標は GamePiece と同じ（x = 段：九段 = 0・一段 = 8、y = 筋：9筋 = 0・1筋 = 8）。5九 = (0, 4)、5一 = (8, 4)。
// 階層の形は盤のマスの状態で表す：階層にないマスは「破壊」（入れない・打てない・ワープできない。見た目は FortressView が奈落で覆う）。
//
//  ・始め：プレイヤーは王将 1 枚（5九）。ボス（大魔王）は眠っていて盤にいない（BossState.dormant）。第 1 階層から
//  ・階層を進む：目標を果たして（RaidState の floorKills・switches・gateOpen）王将が出口のマスに入ると、次の階層へ。
//    そのとき、盤上の王将以外のプレイヤーの駒は持ち駒に戻り（成りは元に戻る）、ボスの席の駒は消え、王将は 5九 に戻る
//  ・第 1 階層（4〜6筋の縦 9 マスの回廊）：番兵が合わせて 10 体現れる（盤上は 3 体まで。倒されるたびに、王将から離れたランダムのマスに現れる）。
//    番兵は 3 秒ごとに十字の方向へ 1 マス動き、隣のプレイヤーの駒を襲う（王将は被弾）。プレイヤーの攻撃一撃で倒れ、倒すと歩が持ち駒に入る。
//    10 体倒すと出口（一段の 3 マス）が開く
//  ・第 2 階層：回廊 ＋ 左右の道（8筋・2筋の六段〜四段）。道の上（8四・2四）がスイッチ。プレイヤーの駒が乗ると押される（押したまま）。
//    2 つとも押すと出口が開く。道は回廊とつながっておらず、ワープもできないので、持ち駒の歩を道に置いて進ませる（スイッチに直接置いてもよい）。
//    歩が足りなくならないように、着いたときに 2 枚までそろえ、押していない道に駒がなく歩もなければ 1 枚足す
//  ・第 3 階層：回廊 ＋ 2二・8二（番兵が 1 体ずつ。動かない）＋ 2八・8八（空き）。錬成が使える。狙撃手で 2 体とも倒すと出口が開く
//  ・第 4 階層：4七〜6九の 3×3 ＋ 4一・5一・6一。4八・5八・6八に門の番兵（動かない）。魔法の剣・ワープが使える。
//    番兵は 3 体同時に（同じ tick に）倒さないと、空いた持ち場にすぐ現れ直す。3 体同時に倒すと門が開き、出口は 5一 だけ（ワープで飛ぶ）
//  ・第 5 階層：9×9 の盤。大魔王が目を覚ます（BossEngine の攻撃：進撃・跳躍・斬り払い）。すべての力が使える。大魔王を倒せば討伐成功
//  ・使える力：持ち駒を置く（錬成メニュー）はいつでも。錬成は第 3 階層から。魔法は第 4 階層で剣・ワープだけ、第 5 階層ですべて
//    （GameSystem・BoardSimulator の錬成・魔法の判定が FortressRules を見る）
public static class FortressRules
{
    public const int BossFloor = 5;         // 大魔王と戦う階層（最後）
    public const int Floor1Kills = 10;      // 第 1 階層：倒す番兵の数（現れる数も同じ）
    public const int Floor1MaxAlive = 3;    // 第 1 階層：盤上に同時にいる番兵の数
    public const int Floor2StartPawns = 2;  // 第 2 階層：着いたときにそろえる歩の数
    public const float WakeSec = 3f;        // 第 5 階層：着いてから大魔王が最初の攻撃を選ぶまで
    public const PieceType Sentry = PieceType.Banpei;
    public const int CorridorMinY = 3;      // 回廊（6筋〜4筋）
    public const int CorridorMaxY = 5;

    public static readonly MatchSquare KingStart = new MatchSquare(0, 4);   // 5九

    // 第 2 階層：スイッチ（8四・2四）と、その道（8筋・2筋の六段〜四段）
    public static readonly MatchSquare[] Switches = { new MatchSquare(5, 1), new MatchSquare(5, 7) };
    public const int AllSwitches = (1 << 2) - 1;
    public const int RoadMinX = 3;
    public const int RoadMaxX = 5;

    // 第 3 階層：狙撃手で倒す番兵（2二・8二）と、空きマス（2八・8八）
    public static readonly MatchSquare[] Floor3Enemies = { new MatchSquare(7, 7), new MatchSquare(7, 1) };
    public static readonly MatchSquare[] Floor3Pads = { new MatchSquare(1, 7), new MatchSquare(1, 1) };

    // 第 4 階層：門の番兵の持ち場（4八・5八・6八）と出口（5一）
    public static readonly MatchSquare[] Floor4Guards = { new MatchSquare(1, 5), new MatchSquare(1, 4), new MatchSquare(1, 3) };
    public static readonly MatchSquare Floor4Exit = new MatchSquare(8, 4);

    // ------------------------------------------------------------
    //  階層の形
    // ------------------------------------------------------------

    // floor の階層に (x, y) のマスがあるか（第 5 階層・要塞でない（floor 0）は盤の全部）
    public static bool IsOpen(int floor, int x, int y)
    {
        if (!BoardCells.InBounds(x, y)) return false;
        bool corridor = y >= CorridorMinY && y <= CorridorMaxY;
        switch (floor)
        {
            case 1:
                return corridor;
            case 2:
                return corridor || (IsRoadColumn(y) && x >= RoadMinX && x <= RoadMaxX);
            case 3:
                return corridor || Contains(Floor3Enemies, x, y) || Contains(Floor3Pads, x, y);
            case 4:
                return (x <= 2 && corridor) || (x == BoardCells.Size - 1 && corridor);
            default:
                return true;
        }
    }

    // 盤の全マスの「階層にあるか」（添字は GameHelper.CalcPanelNum）
    public static bool[] OpenCells(int floor)
    {
        bool[] res = new bool[BoardCells.Size * BoardCells.Size];
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++) res[GameHelper.CalcPanelNum(x, y)] = IsOpen(floor, x, y);
        }
        return res;
    }

    static bool IsRoadColumn(int y) => y == Switches[0].y || y == Switches[1].y;

    // 第 2 階層の道のマス（スイッチのマスも含む）なら、そのスイッチの番号。道でなければ -1
    public static int RoadOf(int floor, int x, int y)
    {
        if (floor != 2 || x < RoadMinX || x > RoadMaxX) return -1;
        for (int i = 0; i < Switches.Length; i++)
        {
            if (Switches[i].y == y) return i;
        }
        return -1;
    }

    // (x, y) がスイッチのマスなら、その番号（第 2 階層だけ。なければ -1）
    public static int SwitchAt(int floor, int x, int y)
    {
        if (floor != 2) return -1;
        for (int i = 0; i < Switches.Length; i++)
        {
            if (Switches[i].x == x && Switches[i].y == y) return i;
        }
        return -1;
    }

    // 出口のマス（第 1〜3 階層：一段の 3 マス ／ 第 4 階層：5一 だけ ／ 第 5 階層：なし）
    public static bool IsExit(int floor, int x, int y)
    {
        if (floor >= 1 && floor <= 3) return x == BoardCells.Size - 1 && y >= CorridorMinY && y <= CorridorMaxY;
        if (floor == 4) return x == Floor4Exit.x && y == Floor4Exit.y;
        return false;
    }

    public static List<MatchSquare> ExitCells(int floor)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        for (int y = 0; y < BoardCells.Size; y++)
        {
            if (IsExit(floor, BoardCells.Size - 1, y)) res.Add(new MatchSquare(BoardCells.Size - 1, y));
        }
        return res;
    }

    // 出口が開いているか（その階層の目標を果たした）
    public static bool ExitOpen(RaidState r)
    {
        if (r == null) return false;
        if (r.moon) return r.gateOpen;
        switch (r.floor)
        {
            case 1: return r.floorKills >= Floor1Kills;
            case 2: return (r.switches & AllSwitches) == AllSwitches;
            case 3: return r.floorKills >= Floor3Enemies.Length;
            case 4: return r.gateOpen;
            default: return false;
        }
    }

    static bool Contains(MatchSquare[] list, int x, int y)
    {
        foreach (MatchSquare c in list)
        {
            if (c.x == x && c.y == y) return true;
        }
        return false;
    }

    // ------------------------------------------------------------
    //  使える力（floor 0 = 要塞でない → 制限なし）
    // ------------------------------------------------------------

    public const int ForgeFloor = 3;   // 錬成が使えるようになる階層
    public const int MagicFloor = 4;   // 魔法（剣・ワープ）が使えるようになる階層
    public static readonly string[] Floor4Magic = { "Sword", "Warp" };

    // 錬成できない理由（できるなら null）。持ち駒を置くのは、どの階層でもできる
    public static string ForgeBlockReason(int floor)
    {
        if (floor <= 0 || floor >= ForgeFloor) return null;
        return $"第 {floor} 階層では錬成できない（第 {ForgeFloor} 階層から。持ち駒は置ける）";
    }

    // 魔法 skillId を使えない理由（使えるなら null）
    public static string MagicBlockReason(int floor, string skillId)
    {
        if (floor <= 0 || floor >= BossFloor) return null;
        if (floor < MagicFloor) return $"第 {floor} 階層では魔法を使えない（第 {MagicFloor} 階層から）";
        if (System.Array.IndexOf(Floor4Magic, skillId) >= 0) return null;
        return $"第 {MagicFloor} 階層で使える魔法は剣・ワープだけ（第 {BossFloor} 階層からすべて）";
    }

    // ------------------------------------------------------------
    //  表示（HUD・案内文）。def は要塞の定義（難易度で要塞とボスの名前が変わる）
    // ------------------------------------------------------------

    // 階層の名前（FloorTitle）は仮なので、画面には番号だけを出す（2026-12-26）。名前を決めたら true にする
    public static readonly bool ShowFloorNames = false;

    // 画面に出す階層の見出し（ボスのパネル・階層に着いたときの通知）
    public static string FloorHeading(int floor, BossDef def) => ShowFloorNames ? FloorTitle(floor, def) : $"第 {floor} 階層";

    // 名前つきの見出し
    public static string FloorTitle(int floor, BossDef def)
    {
        if (def != null && def.IsMoon) return MoonRules.FloorTitle(floor, def);
        switch (floor)
        {
            case 1: return "第 1 階層　番兵の回廊";
            case 2: return "第 2 階層　スイッチの回廊";
            case 3: return "第 3 階層　狙撃の回廊";
            case 4: return "第 4 階層　剣の門";
            case BossFloor: return $"第 {BossFloor} 階層　{def.PieceName}の間";
            default: return "";
        }
    }

    // floor の階層の出口が開いたときの言葉（階層の名前は入れない）
    public static string DoorOpened(int floor) => $"第 {floor + 1} 階層への扉が開いた！";

    // 今の目標（進み具合つき）
    public static string Objective(RaidState r, BossDef def)
    {
        if (r == null) return "";
        if (r.moon) return MoonRules.Objective(r, def);
        bool open = ExitOpen(r);
        switch (r.floor)
        {
            case 1:
                return open ? $"{DoorOpened(r.floor)} 一番上（一段）の 3 マスへ進め"
                            : $"番兵を倒せ（{System.Math.Min(r.floorKills, Floor1Kills)} / {Floor1Kills} 体）。倒すと歩が持ち駒に入る";
            case 2:
            {
                int n = 0;
                for (int i = 0; i < Switches.Length; i++)
                {
                    if ((r.switches & (1 << i)) != 0) n++;
                }
                return open ? $"{DoorOpened(r.floor)} 一番上（一段）の 3 マスへ進め"
                            : $"持ち駒の歩を左右の道に置いて、スイッチを押せ（{n} / {Switches.Length}）";
            }
            case 3:
                return open ? $"{DoorOpened(r.floor)} 一番上（一段）の 3 マスへ進め"
                            : $"狙撃手を錬成して置き、離れたマスの番兵を倒せ（{System.Math.Min(r.floorKills, Floor3Enemies.Length)} / {Floor3Enemies.Length} 体）";
            case 4:
                return open ? $"{DoorOpened(r.floor)} 魔法「ワープ」で 5一 へ飛べ"
                            : "門の番兵 3 体を「剣」でまとめて倒せ！";
            case BossFloor:
                return $"{def.PieceName}を倒せ！ すべての力が使える";
            default:
                return "";
        }
    }

    // 着いたときの案内（解けた封印）
    public static string UnlockText(int floor, BossDef def)
    {
        if (def != null && def.IsMoon) return MoonRules.UnlockText(floor, def);
        switch (floor)
        {
            case 1: return $"王将 1 枚で{def.Name}に乗り込んだ。魔法と錬成は封印されている（持ち駒は錬成メニューから置ける）";
            case 2: return "道は回廊とつながっていない。持ち駒の歩を道に置こう";
            case 3: return "錬成の封印が解けた！";
            case 4: return "魔法「剣」「ワープ」の封印が解けた！";
            case BossFloor: return $"すべての封印が解けた！ {def.PieceName}が目を覚ます";
            default: return "";
        }
    }
}

public static class FortressEngine<TPiece> where TPiece : class
{
    static int Ticks(float sec) => MatchPolicy.SecToTicks(sec);

    // 要塞の対局か（ボスが要塞で、階層が始まっている）
    public static bool IsActive(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossDef def = b != null ? b.Def : null;
        return def != null && def.IsFortress && h.Raid != null && h.Raid.floor > 0;
    }

    // 対局の始め（SetupRaid のあと）：ボスを眠らせて第 1 階層から始める
    public static void Begin(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        if (b == null || h.Raid == null) return;
        if (b.Def != null && b.Def.IsMoon)
        {
            MoonEngine<TPiece>.Begin(h);
            return;
        }
        b.dormant = true;
        EnterFloor(h, 1);
    }

    // 1 tick 進める（BossEngine.Tick から。ボスが眠っている階層だけ。番兵はその前に BossEngine が動かす）
    public static void Tick(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        if (r == null || r.floor <= 0 || r.floor >= FortressRules.BossFloor || h.IsOver) return;

        bool wasOpen = FortressRules.ExitOpen(r);
        CountKills(h);
        switch (r.floor)
        {
            case 1: FillFloor1(h); break;
            case 2: TickSwitches(h); break;
            case 4: TickGate(h); break;
        }
        r.floorAlive = CountSentries(h);
        if (!wasOpen && FortressRules.ExitOpen(r))
        {
            h.Emit(new BossEvent
            {
                Type = BossEventType.FloorOpen, Hits = r.floor, Cells = ExitList(r.floor), Text = FortressRules.Objective(r, h.Boss.Def),
            });
        }

        // 王将が開いた出口に入ったら、次の階層へ
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        if (king != null && FortressRules.ExitOpen(r) && FortressRules.IsExit(r.floor, h.XOf(king), h.YOf(king)))
        {
            EnterFloor(h, r.floor + 1);
        }
    }

    static List<MatchSquare> ExitList(int floor)
    {
        return floor == 4 ? new List<MatchSquare> { FortressRules.Floor4Exit } : FortressRules.ExitCells(floor);
    }

    // ------------------------------------------------------------
    //  階層を始める
    // ------------------------------------------------------------

    // floor の階層を始める：ボスの席の駒を消し、王将以外のプレイヤーの駒を持ち駒に戻し、王将を 5九 へ、マスを階層の形にして、敵を置く
    public static void EnterFloor(IBossHost<TPiece> h, int floor)
    {
        RaidState r = h.Raid;
        BossState b = h.Boss;
        List<TPiece> others = new List<TPiece>();
        TPiece king = null;
        foreach (TPiece q in AllPieces(h))
        {
            if (h.OwnerOf(q) == PlayerType.Player1 && h.TypeOf(q) == PieceType.King && king == null) king = q;
            else others.Add(q);
        }
        foreach (TPiece q in others)
        {
            if (!h.IsAlive(q)) continue;
            if (h.OwnerOf(q) == PlayerType.Player1) h.ReturnToHand(q);
            else h.Destroy(q);
        }
        MatchSquare start = FortressRules.KingStart;
        if (king != null && h.IsAlive(king) && (h.XOf(king) != start.x || h.YOf(king) != start.y)) h.Relocate(king, start.x, start.y);
        h.SetFloorCells(FortressRules.OpenCells(floor));

        r.floor = floor;
        r.floorKills = 0;
        r.floorSpawned = 0;
        r.floorAlive = 0;
        r.switches = 0;
        r.gateOpen = false;
        r.floorStarted = h.Now;

        switch (floor)
        {
            case 1:
                FillFloor1(h);
                break;
            case 2:
                while (h.HandCount(PlayerType.Player1, PieceType.Pawn) < FortressRules.Floor2StartPawns) h.AddToHand(PlayerType.Player1, PieceType.Pawn);
                break;
            case 3:
                foreach (MatchSquare c in FortressRules.Floor3Enemies) PlaceStill(h, c);
                break;
            case 4:
                foreach (MatchSquare c in FortressRules.Floor4Guards) PlaceStill(h, c);
                break;
            case FortressRules.BossFloor:
                WakeBoss(h);
                break;
        }
        r.floorAlive = CountSentries(h);
        h.Emit(new BossEvent { Type = BossEventType.FloorStart, Hits = floor, Text = FortressRules.Objective(r, b.Def) });
    }

    // 第 5 階層：大魔王が目を覚ます（開始位置・プレイヤー側を向く。最初の攻撃を選ぶのは WakeSec 秒後）
    static void WakeBoss(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossDef def = b.Def;
        b.dormant = false;
        b.x = def.StartX;
        b.y = def.StartY;
        b.facingX = -1;
        b.facingY = 0;
        b.ai = new BossAiState { until = h.Now + Ticks(FortressRules.WakeSec) };
    }

    // ------------------------------------------------------------
    //  番兵
    // ------------------------------------------------------------

    // 盤上の駒（盤の順。巨人は 1 回だけ）
    static List<TPiece> AllPieces(IBossHost<TPiece> h)
    {
        List<TPiece> res = new List<TPiece>();
        for (int x = BoardCells.Size - 1; x >= 0; x--)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                TPiece q = h.PieceAt(x, y);
                if (q != null && !res.Contains(q)) res.Add(q);
            }
        }
        return res;
    }

    public static int CountSentries(IBossHost<TPiece> h)
    {
        int n = 0;
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                TPiece q = h.PieceAt(x, y);
                if (q != null && h.OwnerOf(q) == PlayerType.Player2 && h.TypeOf(q) == FortressRules.Sentry) n++;
            }
        }
        return n;
    }

    // 前の tick から減った番兵を「倒した」として数える。第 1・3 階層は、倒した数だけ歩が持ち駒に入る
    static void CountKills(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        int alive = CountSentries(h);
        if (alive >= r.floorAlive) return;
        int killed = r.floorAlive - alive;
        r.floorKills += killed;
        r.floorAlive = alive;
        bool reward = r.floor == 1 || r.floor == 3;
        if (reward)
        {
            for (int i = 0; i < killed; i++) h.AddToHand(PlayerType.Player1, PieceType.Pawn);
        }
        h.Emit(new BossEvent
        {
            Type = BossEventType.FloorProgress, Hits = r.floorKills, Max = r.floor == 1 ? FortressRules.Floor1Kills : r.floor == 3 ? FortressRules.Floor3Enemies.Length : 0,
            Amount = reward ? killed : 0, Text = reward ? $"番兵を倒した！ 歩を {killed} 枚手に入れた" : "番兵を倒した",
        });
    }

    // 動かない番兵を置く（第 3・4 階層）
    static TPiece PlaceStill(IBossHost<TPiece> h, MatchSquare c)
    {
        TPiece q = BossEngine<TPiece>.Spawn(h, FortressRules.Sentry, c.x, c.y, MinionRules.SentryAttackId);
        if (q == null) return null;
        MinionData d = h.GetMinion(q);
        d.Active = false;
        h.SetMinion(q, d);
        return q;
    }

    // 第 1 階層：盤上が Floor1MaxAlive 体になるまで、合わせて Floor1Kills 体まで番兵を出す
    static void FillFloor1(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        int alive = CountSentries(h);
        while (r.floorSpawned < FortressRules.Floor1Kills && alive < FortressRules.Floor1MaxAlive)
        {
            MatchSquare? c = PickSpawnCell(h);
            if (!c.HasValue || BossEngine<TPiece>.Spawn(h, FortressRules.Sentry, c.Value.x, c.Value.y, MinionRules.SentryAttackId) == null) break;
            r.floorSpawned++;
            alive++;
        }
    }

    // 番兵が現れるマス：階層の空いたマス（駒・破壊・壁・炎上・落とし穴がない）のうち、王将から 3 マス以上離れたマスからランダム
    // （なければ 2 マス以上。それもなければ現れない）。候補は盤の順（対局の乱数で選ぶ）
    static MatchSquare? PickSpawnCell(IBossHost<TPiece> h)
    {
        TPiece king = BossEngine<TPiece>.FindKing(h, PlayerType.Player1);
        int kx = king != null ? h.XOf(king) : FortressRules.KingStart.x;
        int ky = king != null ? h.YOf(king) : FortressRules.KingStart.y;
        foreach (int minDist in new[] { 3, 2 })
        {
            List<MatchSquare> cand = new List<MatchSquare>();
            for (int x = BoardCells.Size - 1; x >= 0; x--)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    if (h.PieceAt(x, y) != null || h.IsBlocked(x, y) || !h.IsPlainCell(x, y)) continue;
                    if (System.Math.Max(System.Math.Abs(x - kx), System.Math.Abs(y - ky)) < minDist) continue;
                    cand.Add(new MatchSquare(x, y));
                }
            }
            if (cand.Count == 0) continue;
            int i = (int)(h.NextRandom() * cand.Count);
            return cand[i < cand.Count ? i : cand.Count - 1];
        }
        return null;
    }

    // ------------------------------------------------------------
    //  第 2 階層：スイッチ
    // ------------------------------------------------------------

    static void TickSwitches(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        for (int i = 0; i < FortressRules.Switches.Length; i++)
        {
            if ((r.switches & (1 << i)) != 0) continue;
            MatchSquare c = FortressRules.Switches[i];
            TPiece q = h.PieceAt(c.x, c.y);
            if (q == null || h.OwnerOf(q) != PlayerType.Player1) continue;
            r.switches |= 1 << i;
            h.Emit(new BossEvent { Type = BossEventType.FloorProgress, At = c, Text = "スイッチを押した！" });
        }
        if ((r.switches & FortressRules.AllSwitches) == FortressRules.AllSwitches) return;
        // 歩が尽きて進めなくならないように：持ち駒の歩がなく、押していないスイッチの道に駒もなければ、歩を 1 枚足す
        if (h.HandCount(PlayerType.Player1, PieceType.Pawn) > 0) return;
        for (int x = FortressRules.RoadMinX; x <= FortressRules.RoadMaxX; x++)
        {
            for (int i = 0; i < FortressRules.Switches.Length; i++)
            {
                if ((r.switches & (1 << i)) != 0) continue;
                TPiece q = h.PieceAt(x, FortressRules.Switches[i].y);
                if (q != null && h.OwnerOf(q) == PlayerType.Player1) return;
            }
        }
        h.AddToHand(PlayerType.Player1, PieceType.Pawn);
    }

    // ------------------------------------------------------------
    //  第 4 階層：門の番兵
    // ------------------------------------------------------------

    // 3 体とも倒れていれば門が開く。一部だけ倒れていたら、空いた持ち場にすぐ現れ直す（持ち場に駒がいれば、空くまで待つ）
    static void TickGate(IBossHost<TPiece> h)
    {
        RaidState r = h.Raid;
        if (r.gateOpen) return;
        int alive = CountSentries(h);
        if (alive == 0)
        {
            r.gateOpen = true;
            return;
        }
        if (alive >= FortressRules.Floor4Guards.Length) return;
        foreach (MatchSquare c in FortressRules.Floor4Guards)
        {
            if (h.PieceAt(c.x, c.y) != null || h.IsBlocked(c.x, c.y)) continue;
            if (PlaceStill(h, c) != null) h.Emit(new BossEvent { Type = BossEventType.FloorProgress, At = c, Text = "番兵が現れ直した！" });
        }
    }
}

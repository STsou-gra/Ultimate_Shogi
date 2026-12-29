using System.Collections.Generic;

// CPU の思考を少しずつ進めるもの（CpuPlayer がスレッド・フレームごとに呼ぶ）。CpuSearch（基本の CPU）と KishiSearch（棋士）
public interface ICpuThinker
{
    // 少し考える。まだ続きがあれば true
    bool Step();
    bool Done { get; }
    MatchAction Result { get; }
}

// 棋士（討伐任務の本将棋型のボス。BossDefs.Kishi）の思考：魔法・錬成・必殺技を使わず、ふつうの将棋だけを指す強めの CPU。
// CpuSearch（1〜2 手読み）とは別に、軽い盤面（int の配列）で指し手を進めて戻す（make / unmake）αβ探索をする：
//  ・反復深化（1 手ずつ深く）＋ 置換表 ＋ 主要変化の探索（PVS）＋ キラー手・履歴による手の並べ替え ＋ 終盤の駒取りの静止探索（王手はかわす手も読む）
//  ・王手の延長・遅い静かな手の縮小（LMR）
//  ・詰み：王手で、王手を外す手（移動・打つ）が 1 つもなければ負け（GameSystem.IsCheckmated と同じ）。打ち歩詰め・二歩・行き所のない駒は指さない
//  ・評価：駒の価値 ＋ 相手の王将への寄せ（駒の近さ・王将の周りの利き・逃げ道の少なさ・王手）＋ 自分の王将の守り（守りの金銀・相手の王将の近さ）
//  ・千日手を避ける：今までの棋士の手番の局面（History）に戻る手は引き分け（0 点）として読む（駒得している棋士には損になる）。
//    局面には盾の有無も入れる。盾の張り直しを読むときは、同じ配置でも相手のエナジーが前より減っていれば千日手と見ない
//    （「盾を割る → 張り直す」で相手のエナジーを削れるので。これを千日手と読むと、盾の王将を攻撃しなくなる）。張り直せるまでのターンが延びたときも同じ
//  ・相手の魔法は読まない（相手はふつうの将棋の手だけを指すとして読む）。ただし Options.ReadShield（棋士戦。CpuPlayer.UseKishiEngine）なら、
//    相手は「手番を使って王将に盾を張り直す」手も指せるとして読む（盾の魔法を編成していて、エナジーが足りるとき。エナジーは相手の手番の始めと、相手が駒を取ったときに増える）。
//    このときは、盾のある相手の王将に利きがあっても、王将は取られない（盾が割れるだけ）として読む
//  ・揺らぎ（Options.Jitter）：根の手ごとに 0〜Jitter 点を足して選ぶ（毎局同じ将棋にならないように）。足す点は Seed・局面・手から決まる
//    （同じ Seed・同じ局面なら同じ手。詰みの評価値には足さない）。Jitter が 0（既定）なら揺らがない
// マスの効果も入れる：壁・破壊マスには入れず、走り駒は壁・破壊・炎上・落とし穴で止まる。炎上・落とし穴のマスには（相手の王将を取る手のほかは）入らない。
// 翼状態の駒（相手の王将など）は破壊・炎上・落とし穴のマスにも入れる。盾の駒を取ろうとすると、盾が割れて駒は元のマスに残る。
// 知らない駒（火薬・巨人など）は動かない障害物として扱う。
// 選ぶ手は、今の局面の合法手（GameSystem.LegalActions を移動・打つに絞ったもの）に入っているものだけ。
// 盤面のスナップショット（BoardSnapshot）だけを使う（UnityEngine の API に依存しないので、別スレッドでも動く）。
// Step を呼ぶたびに、根の手を 1 つずつ読む（WebGL などスレッドが使えないときは CpuPlayer が 1 フレームに少しずつ呼ぶ）
public sealed class KishiSearch : ICpuThinker
{
    public sealed class Options
    {
        public double TimeLimitMs = 2500;         // 考える時間の上限（反復深化は、この半分を過ぎたら次の深さに進まない）
        public int MaxDepth = 32;
        public System.Func<double> Now;           // 経過時間（ミリ秒）。省略すると Stopwatch
        public PositionHistory History;           // 今までの棋士の手番の局面。この局面に戻る手は引き分けとして読む
        public Table Table;                       // 置換表（対局の間、使い回す。省略すると作る）
        public int Jitter;                        // 揺らぎ：根の手に足す点の上限（歩 = 100。0 なら揺らがない）
        public uint Seed;                         // 揺らぎの種（対局ごとに変える。CpuPlayer は対局の乱数の種を渡す）
        public bool ReadShield;                   // 相手の盾の張り直しを読む（棋士戦のどの難易度でも。相手の魔法の編成とエナジーはスナップショットから）
    }

    // 今までの棋士の手番の局面（対局の間、覚えておく。別スレッドで読むときは Clone した写しを渡す）
    public sealed class PositionHistory
    {
        // この回数出た局面には、相手のエナジーが減っていても戻らない（4 回で千日手になるので、その手前で別の手を探す）
        const int MaxVisits = 2;

        struct Visit
        {
            public int Count;
            public int MinEnergy;   // その局面での相手のエナジー（いちばん少なかったとき）
            public int MaxWait;     // その局面で、相手が王将に盾を張り直せるまでのターン数（いちばん長かったとき）
        }

        readonly Dictionary<ulong, Visit> visits = new Dictionary<ulong, Visit>();

        // 棋士の手番の局面 state を覚える
        public void Add(BoardSnapshot state)
        {
            KishiSearch s = new KishiSearch(state);
            int opp = s.stm ^ 1;
            int e = state.players != null && opp < state.players.Length && state.players[opp] != null ? state.players[opp].energy : 0;
            int wait = state.KingShieldWait((PlayerType)opp);
            if (visits.TryGetValue(s.key, out Visit v))
            {
                e = System.Math.Min(e, v.MinEnergy);
                wait = System.Math.Max(wait, v.MaxWait);
            }
            visits[s.key] = new Visit { Count = v.Count + 1, MinEnergy = e, MaxWait = wait };
        }

        public PositionHistory Clone()
        {
            PositionHistory h = new PositionHistory();
            foreach (KeyValuePair<ulong, Visit> v in visits) h.visits.Add(v.Key, v.Value);
            return h;
        }

        // 局面 key に戻ると千日手と見るか（readsEnergy：盾の張り直しを読んでいる。energy・wait は相手の今のエナジー・盾を張り直せるまでのターン数）
        internal bool Repeats(ulong key, bool readsEnergy, int energy, int wait)
        {
            if (!visits.TryGetValue(key, out Visit v)) return false;
            return !readsEnergy || v.Count >= MaxVisits || (energy >= v.MinEnergy && wait <= v.MaxWait);
        }
    }

    // 置換表（2^bits 個）
    public sealed class Table
    {
        internal readonly Entry[] Entries;
        internal readonly ulong Mask;

        public Table(int bits = 18)
        {
            Entries = new Entry[1 << bits];
            Mask = (ulong)((1 << bits) - 1);
        }
    }

    internal struct Entry
    {
        public ulong Key;
        public int Move;
        public int Score;
        public short Depth;
        public byte Flag;   // 0 = なし・1 = 正確・2 = 下限・3 = 上限
    }

    // ------------------------------------------------------------
    //  駒の種類（kind）とマス
    // ------------------------------------------------------------

    const int FU = 1, KY = 2, KE = 3, GI = 4, KI = 5, KA = 6, HI = 7, OU = 8, TO = 9, NY = 10, NK = 11, NG = 12, UM = 13, RY = 14, BLOCK = 15;
    const int N = 81;
    const int Mate = 1000000;
    const int Inf = 2000000;
    const int MaxPly = 96;
    const int DropBase = 128;   // 打つ手の from（DropBase + 駒の種類）
    const int MaxMoves = 1024;  // 1 局面の指し手の数の上限（盤上の手 ＋ 打つ手 81 マス × 7 種）

    static readonly int[] Value = { 0, 100, 320, 360, 520, 560, 820, 980, 0, 560, 540, 540, 560, 1150, 1350, 0 };
    static readonly int[] HandValue = { 0, 115, 340, 390, 550, 600, 900, 1080 };
    // 相手の王将への近さの重み（1 マス近いごと）
    static readonly int[] Approach = { 0, 3, 3, 4, 9, 9, 4, 4, 0, 9, 9, 9, 9, 10, 10, 0 };

    static int Kind(int c) => c & 15;
    static int SideOf(int c) => c >> 4;
    static int Code(int kind, int side) => kind | (side << 4);
    static int X(int sq) => sq % 9;
    static int Y(int sq) => sq / 9;
    static int Sq(int x, int y) => x + y * 9;
    static bool In(int x, int y) => x >= 0 && x < 9 && y >= 0 && y < 9;
    static int Fwd(int side) => side == 0 ? 1 : -1;
    static bool InZone(int side, int x) => side == 0 ? x >= 6 : x <= 2;
    static bool Promotable(int k) => k == FU || k == KY || k == KE || k == GI || k == KA || k == HI;
    static int Promote(int k) => k == FU ? TO : k == KY ? NY : k == KE ? NK : k == GI ? NG : k == KA ? UM : k == HI ? RY : k;
    static int Unpromote(int k) => k == TO ? FU : k == NY ? KY : k == NK ? KE : k == NG ? GI : k == UM ? KA : k == RY ? HI : k;
    static bool GoldLike(int k) => k == KI || k == TO || k == NY || k == NK || k == NG;
    static int Cheb(int a, int b) => System.Math.Max(System.Math.Abs(X(a) - X(b)), System.Math.Abs(Y(a) - Y(b)));

    // 8 方向（dx = 段の向き・dy = 筋の向き）
    static readonly int[] DX = { 1, 1, 1, 0, 0, -1, -1, -1 };
    static readonly int[] DY = { -1, 0, 1, -1, 1, -1, 0, 1 };

    // [side, kind, 方向] = その方向へ 1 マス動ける・走れる（先手の向きで作り、後手は dx を逆にする）
    static readonly bool[,,] StepDir = new bool[2, 16, 8];
    static readonly bool[,,] SlideDir = new bool[2, 16, 8];

    static readonly ulong[,] ZPiece = new ulong[32, N];
    static readonly ulong[,,] ZHand = new ulong[2, 8, 20];
    static readonly ulong ZSide;
    static readonly ulong[] ZShield = new ulong[N];
    static readonly ulong[] ZEnergy = new ulong[64];
    static readonly ulong[] ZWait = new ulong[16];

    static KishiSearch()
    {
        for (int side = 0; side < 2; side++)
        {
            int f = Fwd(side);
            for (int d = 0; d < 8; d++)
            {
                int dx = DX[d] * f; // 先手から見た向き（前 = +1）
                int dy = DY[d];
                bool fwd = dx == 1, side1 = dx == 0, back = dx == -1, diag = dy != 0 && dx != 0, orth = !diag;
                StepDir[side, FU, d] = fwd && dy == 0;
                StepDir[side, GI, d] = fwd || (back && dy != 0);
                bool gold = fwd || side1 || (back && dy == 0);
                foreach (int k in new[] { KI, TO, NY, NK, NG }) StepDir[side, k, d] = gold;
                StepDir[side, OU, d] = true;
                StepDir[side, UM, d] = orth;
                StepDir[side, RY, d] = diag;
                SlideDir[side, KY, d] = fwd && dy == 0;
                SlideDir[side, KA, d] = diag;
                SlideDir[side, UM, d] = diag;
                SlideDir[side, HI, d] = orth;
                SlideDir[side, RY, d] = orth;
            }
        }
        ulong seed = 0x9e3779b97f4a7c15UL;
        ulong Next()
        {
            seed ^= seed << 13;
            seed ^= seed >> 7;
            seed ^= seed << 17;
            return seed;
        }
        for (int c = 0; c < 32; c++) for (int i = 0; i < N; i++) ZPiece[c, i] = Next();
        for (int s = 0; s < 2; s++) for (int k = 0; k < 8; k++) for (int n = 0; n < 20; n++) ZHand[s, k, n] = Next();
        ZSide = Next();
        for (int i = 0; i < N; i++) ZShield[i] = Next();
        for (int i = 0; i < ZEnergy.Length; i++) ZEnergy[i] = Next();
        for (int i = 1; i < ZWait.Length; i++) ZWait[i] = Next(); // 0 ターンは 0 のまま
    }

    // ------------------------------------------------------------
    //  盤面
    // ------------------------------------------------------------

    readonly int[] bd = new int[N];
    readonly bool[] wall = new bool[N];     // 壁（翼状態でも入れない）
    readonly bool[] broken = new bool[N];   // 破壊マス（翼状態なら入れる）
    readonly bool[] hole = new bool[N];     // 開いているブラックホールの範囲（入った駒は、王将以外は消える。翼状態でも消える）
    readonly bool[] hazard = new bool[N];   // 炎上・落とし穴（入ると消える。翼状態なら平気）
    readonly bool[] shield = new bool[N];   // 盾（取りを 1 回だけ防ぐ）
    readonly bool[] wing = new bool[N];     // 翼状態
    readonly int[,] hand = new int[2, 8];
    readonly int[] king = { -1, -1 };
    readonly bool[] kingCounters = new bool[2]; // カウンター状態の王将か（次の自分の手番で切れるので、守られるのは読み始めの 1 手目だけ）
    readonly bool[] kingSafe = new bool[2]; // 無敵の王将か（取れず、攻撃すると返ってくる。2 マス先まで動く。読んでいる間は続くものとする）
    readonly bool[] toHand = { true, true }; // 取った駒が持ち駒になる席か（棋士戦のプレイヤーはならない）
    int stm;
    ulong key;   // 局面の鍵（駒・盾・持ち駒・手番。エナジーは入れない）

    // 盾の張り直し（Options.ReadShield）：張り直せる席（-1 = 読まない）・盾のコスト・その席のエナジー・手番の始めに増えるエナジー・
    // 王将の盾が割れたあと張り直せないターン数（GameModeDef.KingShieldCooldown）・その席があと何回の手番、張り直せないか
    int shieldSide = -1;
    int shieldCost;
    int energy;
    int turnEnergy;
    int energyMax; // エナジーの上限（0 = 上限なし）
    readonly int[] captureEnergy = new int[16]; // 盾を張り直す席が駒を取ったときに得るエナジー（添字は駒の種類）
    int shieldCooldown;
    int shieldWait;

    struct Undo
    {
        public int Energy, Wait;
        public int Move, Captured, Moved;
        public bool CapShield, CapWing, MovedShield, MovedWing, Bounced, Vanished;
        public ulong Key;
        public int King0, King1;
    }

    readonly Undo[] undo = new Undo[MaxPly + 16];
    int undoTop;
    readonly ulong[] path = new ulong[MaxPly + 16];
    readonly int[] pathEnergy = new int[MaxPly + 16];   // path の局面での、盾を張り直す席のエナジー
    readonly int[] pathWait = new int[MaxPly + 16];     // 〃、盾を張り直せるまでのターン数

    // ------------------------------------------------------------
    //  探索の状態
    // ------------------------------------------------------------

    readonly Options o;
    readonly System.Func<double> now;
    readonly Table table;
    readonly PositionHistory history;
    readonly List<MatchAction> rootLegal;
    readonly int rootSide;
    double deadline;
    double softDeadline;
    bool abort;
    long nodes;

    readonly int[,] killers = new int[MaxPly + 16, 2];
    readonly int[,] hist = new int[2, (DropBase + 16) * N];
    readonly int[][] moveBuf = new int[MaxPly + 16][];
    readonly int[][] scoreBuf = new int[MaxPly + 16][];

    // 根の手
    readonly List<int> rootMoves = new List<int>();
    readonly List<MatchAction> rootActions = new List<MatchAction>();
    int[] rootScores;
    int depth;
    int rootIndex;
    int iterAlpha;
    int iterBest = -1;
    int iterBestScore;
    int bestMove = -1;
    int bestScore;

    public bool Done { get; private set; }
    public MatchAction Result { get; private set; }
    public int CompletedDepth { get; private set; }   // 読み終えた深さ（ログ・テスト用）
    public int BestScore => bestScore;                // 読み終えた深さでのいちばん良い手の評価値（棋士から見て）
    public long Nodes => nodes;
    public IReadOnlyList<MatchAction> Candidates => rootActions;   // 指してよい手（棋士の手として検討する手・テスト用）

    public KishiSearch(BoardSnapshot state, Options options, List<MatchAction> rootLegal = null)
    {
        o = options ?? new Options();
        if (o.Now != null) now = o.Now;
        else
        {
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            now = () => sw.Elapsed.TotalMilliseconds;
        }
        table = o.Table ?? new Table();
        history = o.History;
        this.rootLegal = rootLegal;
        for (int i = 0; i < moveBuf.Length; i++)
        {
            moveBuf[i] = new int[MaxMoves];
            scoreBuf[i] = new int[MaxMoves];
        }
        Load(state);
        rootSide = stm;
        deadline = now() + o.TimeLimitMs;
        softDeadline = now() + o.TimeLimitMs * 0.45;
        PrepareRoot();
    }

    // 鍵だけを作る（PositionHistory.Add）
    KishiSearch(BoardSnapshot state)
    {
        o = new Options();
        Load(state);
    }

    public static MatchAction Choose(BoardSnapshot state, Options options, List<MatchAction> rootLegal = null)
    {
        KishiSearch s = new KishiSearch(state, options, rootLegal);
        s.Run();
        return s.Result;
    }

    public void Run()
    {
        while (Step()) { }
    }

    // ------------------------------------------------------------
    //  スナップショットから読む
    // ------------------------------------------------------------

    void Load(BoardSnapshot s)
    {
        for (int i = 0; i < N; i++)
        {
            SnapshotCell c = s.cells != null && i < s.cells.Length ? s.cells[i] : null;
            if (c == null) continue;
            wall[i] = c.IsWall;
            broken[i] = c.IsBroken;
            hazard[i] = c.IsHazard;
            hole[i] = s.InBlackHole(X(i), Y(i));
        }
        foreach (SnapshotPiece p in s.pieces)
        {
            if (p == null) continue;
            int side = p.owner == 0 ? 0 : 1;
            int kind = KindOf(p);
            if (kind == BLOCK || p.undead || (p.IsInvincible && kind != OU)) // 王将以外の無敵の駒は、取れない障害物として扱う
            {
                foreach (MatchSquare c in p.Footprint())
                {
                    if (In(c.x, c.y)) bd[Sq(c.x, c.y)] = Code(BLOCK, side);
                }
                continue;
            }
            if (!In(p.x, p.y)) continue;
            int sq = Sq(p.x, p.y);
            bd[sq] = Code(kind, side);
            shield[sq] = p.shield;
            wing[sq] = p.HasWing;
            if (kind == OU && king[side] < 0)
            {
                king[side] = sq;
                kingSafe[side] = p.IsInvincible;
                kingCounters[side] = p.IsCountering;
            }
        }
        for (int side = 0; side < 2; side++)
        {
            SnapshotPlayer sp = s.players != null && side < s.players.Length ? s.players[side] : null;
            if (sp == null) continue;
            for (int k = FU; k <= HI; k++)
            {
                int i = BoardSnapshot.HandIndex(TypeOf(k));
                hand[side, k] = i >= 0 && i < sp.hand.Length ? System.Math.Min(18, sp.hand[i]) : 0;
            }
            toHand[side] = s.Mode.CapturesGoToHand((PlayerType)side);
        }
        stm = s.current == 0 ? 0 : 1;
        key = ComputeKey();
        if (o.ReadShield) LoadShield(s, stm ^ 1);
    }

    // 盾の張り直しを読む席 side（棋士の相手）：盾の魔法を編成していれば、そのコストとエナジーを覚える
    void LoadShield(BoardSnapshot s, int side)
    {
        SnapshotPlayer sp = s.players != null && side < s.players.Length ? s.players[side] : null;
        if (sp == null || sp.skills == null) return;
        SnapshotSkill skill = sp.skills.Find(k => k != null && k.kind == MagicKind.Shield);
        if (skill == null) return;
        shieldSide = side;
        shieldCost = System.Math.Max(0, skill.cost);
        energy = sp.energy;
        energyMax = s.energyMax;
        turnEnergy = s.Mode.TurnEnergy((PlayerType)side);
        for (int k = FU; k <= RY; k++) captureEnergy[k] = s.CaptureEnergy((PlayerType)side, TypeOf(k));
        shieldCooldown = s.Mode.KingShieldCooldown;
        shieldWait = s.KingShieldWait((PlayerType)side);
    }

    // side が王将に盾を張り直せるか（盾のない王将がいて、エナジーが足り、割れてから張り直せないターンが過ぎた）
    bool CanReshield(int side) => side == shieldSide && king[side] >= 0 && !shield[king[side]] && energy >= shieldCost && shieldWait == 0;

    // side が手を指し終えた：盾を張り直す席なら、張り直せないターンを 1 つ減らす。
    // 相手が盾を張り直す席なら、相手の手番の始めのエナジーを足す
    void EndMove(int side)
    {
        if (shieldSide < 0) return;
        if (side == shieldSide)
        {
            if (shieldWait > 0) shieldWait--;
            return;
        }
        GainEnergy(turnEnergy);
    }

    // 盾を張り直す席のエナジーを増やす（BoardSimulator.AddEnergy と同じ上限）
    void GainEnergy(int amount)
    {
        int after = energy + amount;
        if (energyMax > 0 && after > energyMax) after = System.Math.Max(energy, energyMax);
        energy = after;
    }

    static int KindOf(SnapshotPiece p)
    {
        switch (p.type)
        {
            case PieceType.Pawn: return p.promoted ? TO : FU;
            case PieceType.Lance: return p.promoted ? NY : KY;
            case PieceType.Knight: return p.promoted ? NK : KE;
            case PieceType.SilverGeneral: return p.promoted ? NG : GI;
            case PieceType.GoldGeneral: return KI;
            case PieceType.Bishop: return p.promoted ? UM : KA;
            case PieceType.Rook: return p.promoted ? RY : HI;
            case PieceType.King: return OU;
            default: return BLOCK;
        }
    }

    static PieceType TypeOf(int kind)
    {
        switch (Unpromote(kind))
        {
            case FU: return PieceType.Pawn;
            case KY: return PieceType.Lance;
            case KE: return PieceType.Knight;
            case GI: return PieceType.SilverGeneral;
            case KI: return PieceType.GoldGeneral;
            case KA: return PieceType.Bishop;
            case HI: return PieceType.Rook;
            default: return PieceType.King;
        }
    }

    ulong ComputeKey()
    {
        ulong k = 0;
        for (int i = 0; i < N; i++)
        {
            if (bd[i] != 0) k ^= ZPiece[bd[i], i];
            if (shield[i]) k ^= ZShield[i];
        }
        for (int s = 0; s < 2; s++) for (int t = FU; t <= HI; t++) k ^= ZHand[s, t, hand[s, t]];
        if (stm == 1) k ^= ZSide;
        return k;
    }

    // 盾の張り直しを読んでいるか（読んでいれば、相手のエナジーで指せる手が変わる）
    bool ReadsEnergy => shieldSide >= 0;

    // 置換表の鍵：盾の張り直しを読むときは、相手のエナジーと張り直せるまでのターン数も入れる（同じ配置でも、張り直せる回数で評価が変わる）
    ulong TableKey => ReadsEnergy ? key ^ ZEnergy[System.Math.Max(0, System.Math.Min(energy, ZEnergy.Length - 1))] ^ ZWait[System.Math.Min(shieldWait, ZWait.Length - 1)] : key;

    // ------------------------------------------------------------
    //  マスに入れるか
    // ------------------------------------------------------------

    // 駒（翼状態 w）が sq に入れるか（壁は入れない・破壊マスは翼状態だけ）
    bool CanEnter(int sq, bool w) => !wall[sq] && (!broken[sq] || w);

    // 走り駒が sq を通り抜けられるか（空きで、壁・破壊・炎上・落とし穴でない。翼状態なら破壊・炎上・落とし穴は通れる）
    bool CanPass(int sq, bool w) => bd[sq] == 0 && !wall[sq] && (w || (!broken[sq] && !hazard[sq]));

    // ------------------------------------------------------------
    //  利き
    // ------------------------------------------------------------

    // by の駒が sq に利いているか（SnapshotRules.CanAttack と同じ：行き先は壁・破壊マス（翼状態でなければ）でないこと。
    // 走り駒の途中は駒・壁・破壊・炎上・落とし穴で止まる。炎上・落とし穴の行き先には利く）
    bool Attacked(int sq, int by)
    {
        if (sq < 0 || wall[sq]) return false;
        int x = X(sq), y = Y(sq);
        int f = Fwd(by);
        // 桂馬
        for (int s = -1; s <= 1; s += 2)
        {
            int ax = x - 2 * f, ay = y + s;
            if (!In(ax, ay)) continue;
            int c = bd[Sq(ax, ay)];
            if (c != 0 && SideOf(c) == by && Kind(c) == KE && (!broken[sq] || wing[Sq(ax, ay)])) return true;
        }
        for (int d = 0; d < 8; d++)
        {
            // 攻める駒は sq から見て (DX, DY) の向きにいて、-(DX, DY) の向きに動く
            int opp = 7 - d; // 逆向きの番号（DX・DY の並びは点対称）
            int cx = x + DX[d], cy = y + DY[d];
            int dist = 1;
            while (In(cx, cy))
            {
                int csq = Sq(cx, cy);
                int c = bd[csq];
                if (c != 0)
                {
                    if (SideOf(c) == by && Kind(c) != BLOCK && (!broken[sq] || wing[csq]))
                    {
                        int k = Kind(c);
                        if (dist == 1 && StepDir[by, k, opp]) return true;
                        if (SlideDir[by, k, opp]) return true;
                    }
                    break;
                }
                if (wall[csq] || broken[csq] || hazard[csq]) break;
                cx += DX[d];
                cy += DY[d];
                dist++;
            }
        }
        // 無敵の王将は、同じ向きに 2 マス先まで届く
        return kingSafe[by] && king[by] >= 0 && KingDashes(king[by], sq, by);
    }

    // 無敵の王将（side）が from から 2 マス先の to へ動けるか（途中の相手の駒は貫く。自分の駒・盾の駒・破壊マスは通れない）
    bool KingDashes(int from, int to, int side)
    {
        int dx = X(to) - X(from), dy = Y(to) - Y(from);
        if (System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dy)) != 2 || dx % 2 != 0 || dy % 2 != 0) return false;
        int mid = Sq(X(from) + dx / 2, Y(from) + dy / 2);
        int c = bd[mid];
        if (c != 0 && (SideOf(c) == side || Kind(c) == BLOCK || shield[mid])) return false;
        return (!broken[mid] || wing[from]) && CanEnter(to, wing[from]);
    }

    // side の王将が、今は取れないか（無敵、または読み始めの局面でカウンター状態）
    bool KingUntouchable(int side) => kingSafe[side] || (kingCounters[side] && undoTop == 0);

    bool InCheck(int side) => king[side] >= 0 && !KingUntouchable(side) && Attacked(king[side], side ^ 1);

    // side の王将が取られる状態か（王手。盾の張り直しを読む席だけは、盾のある王将は取られないとする）
    bool KingCapturable(int side) => InCheck(side) && !(side == shieldSide && shield[king[side]]);

    // ------------------------------------------------------------
    //  指し手（int：from 8 ビット・to 8 ビット・成り 1 ビット）
    // ------------------------------------------------------------

    static int MakeMove(int from, int to, bool promote) => from | (to << 8) | (promote ? 1 << 16 : 0);
    static int From(int m) => m & 0xff;
    static int To(int m) => (m >> 8) & 0xff;
    static bool IsPromote(int m) => (m & (1 << 16)) != 0;
    static bool IsDrop(int m) => From(m) >= DropBase && From(m) != ShieldFrom;
    // 相手の王将に盾を張り直す手（Options.ReadShield。to は王将のマス）
    const int ShieldFrom = DropBase + 15;
    static bool IsShieldMove(int m) => From(m) == ShieldFrom;

    // 行き所のない駒か（kind が side の向きで x の段にいると、もう動けない）
    static bool Dead(int kind, int side, int x)
    {
        int last = side == 0 ? 8 : 0;
        if (kind == FU || kind == KY) return x == last;
        if (kind == KE) return side == 0 ? x >= 7 : x <= 1;
        return false;
    }

    // side の指し手を buf に入れる（capturesOnly：駒を取る手と、相手の王将を取る手だけ）。数を返す
    int Generate(int side, int[] buf, bool capturesOnly)
    {
        int n = 0;
        int f = Fwd(side);
        for (int from = 0; from < N; from++)
        {
            int c = bd[from];
            if (c == 0 || SideOf(c) != side) continue;
            int k = Kind(c);
            if (k == BLOCK) continue;
            int fx = X(from), fy = Y(from);
            bool w = wing[from];
            if (k == KE)
            {
                for (int s = -1; s <= 1; s += 2) n = AddTarget(buf, n, side, k, from, fx + 2 * f, fy + s, w, capturesOnly);
            }
            if (k == OU && kingSafe[side])
            {
                for (int d = 0; d < 8; d++)
                {
                    int tx = fx + DX[d] * 2, ty = fy + DY[d] * 2;
                    if (In(tx, ty) && KingDashes(from, Sq(tx, ty), side)) n = AddTarget(buf, n, side, k, from, tx, ty, w, capturesOnly);
                }
            }
            for (int d = 0; d < 8; d++)
            {
                if (StepDir[side, k, d] && !SlideDir[side, k, d]) n = AddTarget(buf, n, side, k, from, fx + DX[d], fy + DY[d], w, capturesOnly);
                if (!SlideDir[side, k, d]) continue;
                int tx = fx + DX[d], ty = fy + DY[d];
                while (In(tx, ty))
                {
                    int tsq = Sq(tx, ty);
                    n = AddTarget(buf, n, side, k, from, tx, ty, w, capturesOnly);
                    if (!CanPass(tsq, w)) break;
                    tx += DX[d];
                    ty += DY[d];
                }
            }
        }
        if (capturesOnly) return n;

        // 王将に盾を張り直す（Options.ReadShield。手番を使う）
        if (CanReshield(side)) buf[n++] = MakeMove(ShieldFrom, king[side], false);

        // 打つ（空きの通常のマス。二歩・行き所のない駒・打ち歩詰めは打たない）
        bool any = false;
        for (int k = FU; k <= HI; k++) if (hand[side, k] > 0) any = true;
        if (!any) return n;
        int pawnFiles = 0;
        if (hand[side, FU] > 0)
        {
            for (int i = 0; i < N; i++)
            {
                int c = bd[i];
                if (c != 0 && SideOf(c) == side && Kind(c) == FU) pawnFiles |= 1 << Y(i);
            }
        }
        for (int to = 0; to < N; to++)
        {
            if (bd[to] != 0 || wall[to] || broken[to] || hazard[to] || hole[to]) continue;
            int tx = X(to);
            for (int k = HI; k >= FU; k--)
            {
                if (hand[side, k] == 0 || Dead(k, side, tx)) continue;
                if (k == FU && (pawnFiles & (1 << Y(to))) != 0) continue;
                buf[n++] = MakeMove(DropBase + k, to, false);
            }
        }
        return n;
    }

    // from の駒 k を (tx, ty) へ動かす手を足す（成る・成らないの両方。歩・角・飛の成らない手は、成れるなら読まない）
    int AddTarget(int[] buf, int n, int side, int k, int from, int tx, int ty, bool w, bool capturesOnly)
    {
        if (!In(tx, ty)) return n;
        int to = Sq(tx, ty);
        int t = bd[to];
        if (t != 0 && (SideOf(t) == side || Kind(t) == BLOCK)) return n;
        if (!CanEnter(to, w)) return n;
        bool kingCapture = t != 0 && Kind(t) == OU;
        if (kingCapture && KingUntouchable(SideOf(t))) return n; // 無敵・カウンター状態の王将は取れない（攻撃した駒が取られる）
        if (hazard[to] && !w && !kingCapture) return n;   // 炎上・落とし穴に入ると消える（相手の王将を取る手だけは読む）
        if (hole[to] && k != OU && t == 0) return n;      // ブラックホールの範囲に入ると消える（駒を取る手だけは読む）
        if (capturesOnly && t == 0) return n;
        if (Promotable(k) && (InZone(side, X(from)) || InZone(side, tx)))
        {
            buf[n++] = MakeMove(from, to, true);
            bool skipPlain = Dead(k, side, tx) || k == FU || k == KA || k == HI;
            if (!skipPlain) buf[n++] = MakeMove(from, to, false);
            return n;
        }
        buf[n++] = MakeMove(from, to, false);
        return n;
    }

    // ------------------------------------------------------------
    //  指す・戻す
    // ------------------------------------------------------------

    void Make(int m)
    {
        ref Undo u = ref undo[undoTop++];
        u.Move = m;
        u.Key = key;
        u.King0 = king[0];
        u.King1 = king[1];
        u.Bounced = false;
        u.Vanished = false;
        u.Captured = 0;
        u.CapShield = false;
        u.Energy = energy;
        u.Wait = shieldWait;
        int side = stm;
        int to = To(m);
        if (IsShieldMove(m))
        {
            // 盾を張り直す：エナジーを使い、手番を終える
            shield[to] = true;
            key ^= ZShield[to];
            energy -= shieldCost;
            u.Moved = 0;
            stm ^= 1;
            key ^= ZSide;
            return;
        }
        if (IsDrop(m))
        {
            int k = From(m) - DropBase;
            key ^= ZHand[side, k, hand[side, k]];
            hand[side, k]--;
            key ^= ZHand[side, k, hand[side, k]];
            bd[to] = Code(k, side);
            key ^= ZPiece[bd[to], to];
            u.Moved = bd[to];
        }
        else
        {
            int from = From(m);
            int c = bd[from];
            u.Moved = c;
            u.MovedShield = shield[from];
            u.MovedWing = wing[from];
            int t = bd[to];
            if (t != 0)
            {
                if (shield[to])
                {
                    // 盾：取りを防いで割れる。駒は元のマスに残る（手番は使う）
                    u.Bounced = true;
                    u.CapShield = true;
                    shield[to] = false;
                    key ^= ZShield[to];
                    if (Kind(t) == OU && SideOf(t) == shieldSide) shieldWait = shieldCooldown;
                    stm ^= 1;
                    key ^= ZSide;
                    EndMove(side);
                    return;
                }
                u.Captured = t;
                u.CapShield = false;
                u.CapWing = wing[to];
                key ^= ZPiece[t, to];
                int tk = Kind(t);
                if (side == shieldSide) GainEnergy(captureEnergy[tk]); // 取った駒のエナジーで、盾を張り直せるようになることがある
                if (tk == OU) king[SideOf(t)] = -1;
                else if (toHand[side])
                {
                    int hk = Unpromote(tk);
                    key ^= ZHand[side, hk, hand[side, hk]];
                    hand[side, hk]++;
                    key ^= ZHand[side, hk, hand[side, hk]];
                }
            }
            key ^= ZPiece[c, from];
            if (u.MovedShield) key ^= ZShield[from];
            bd[from] = 0;
            shield[from] = false;
            wing[from] = false;
            int nc = IsPromote(m) ? Code(Promote(Kind(c)), side) : c;
            if ((hazard[to] && !u.MovedWing) || (hole[to] && Kind(c) != OU))
            {
                // 炎上・落とし穴・ブラックホール：入った駒は消える（炎上・落とし穴は相手の王将を取る手、ブラックホールは駒を取る手のときだけ読む）
                u.Vanished = true;
                if (Kind(c) == OU) king[side] = -1;
            }
            else
            {
                bd[to] = nc;
                shield[to] = u.MovedShield;
                wing[to] = u.MovedWing;
                key ^= ZPiece[nc, to];
                if (u.MovedShield) key ^= ZShield[to];
                if (Kind(c) == OU) king[side] = to;
            }
        }
        stm ^= 1;
        key ^= ZSide;
        EndMove(side);
    }

    void Unmake()
    {
        ref Undo u = ref undo[--undoTop];
        int m = u.Move;
        stm ^= 1;
        int side = stm;
        int to = To(m);
        key = u.Key;
        king[0] = u.King0;
        king[1] = u.King1;
        energy = u.Energy;
        shieldWait = u.Wait;
        if (IsShieldMove(m))
        {
            shield[to] = false;
            return;
        }
        if (IsDrop(m))
        {
            int k = From(m) - DropBase;
            hand[side, k]++;
            bd[to] = 0;
            return;
        }
        if (u.Bounced)
        {
            shield[to] = true;
            return;
        }
        int from = From(m);
        if (!u.Vanished)
        {
            shield[to] = false;
            wing[to] = false;
        }
        bd[from] = u.Moved;
        shield[from] = u.MovedShield;
        wing[from] = u.MovedWing;
        bd[to] = u.Captured;
        if (u.Captured != 0)
        {
            wing[to] = u.CapWing;
            int tk = Kind(u.Captured);
            if (tk != OU && toHand[side]) hand[side, Unpromote(tk)]--;
        }
    }

    // 指した側の王将が取られる状態になっていないか（指した直後に呼ぶ）
    bool LastMoveLegal() => !KingCapturable(stm ^ 1);

    // side に、王将が取られない手が 1 つでもあるか（詰みの判定。打ち歩詰めの判定にも使う）
    bool HasLegalMove(int side, int ply)
    {
        int[] buf = moveBuf[System.Math.Min(ply, MaxPly + 15)];
        int n = Generate(side, buf, false);
        for (int i = 0; i < n; i++)
        {
            Make(buf[i]);
            bool ok = LastMoveLegal();
            Unmake();
            if (ok) return true;
        }
        return false;
    }

    // 打ち歩詰めか（m は今指した手。相手の王将の前に歩を打って、相手に逃げる手がない）
    bool IsUchifuzume(int m, int ply)
    {
        if (!IsDrop(m) || From(m) - DropBase != FU) return false;
        int mover = stm ^ 1;
        int to = To(m);
        int ahead = Sq(X(to) + Fwd(mover), Y(to));
        if (!In(X(to) + Fwd(mover), Y(to)) || king[stm] != ahead) return false;
        return !HasLegalMove(stm, ply + 1);
    }

    // m が相手の王将を取る手か（盾のない王将）
    bool CapturesKing(int m)
    {
        if (IsDrop(m) || IsShieldMove(m)) return false;
        int t = bd[To(m)];
        return t != 0 && Kind(t) == OU && !shield[To(m)] && !KingUntouchable(SideOf(t));
    }

    // ------------------------------------------------------------
    //  評価（手番の側から見て）
    // ------------------------------------------------------------

    int Evaluate()
    {
        int s0 = SideScore(0), s1 = SideScore(1);
        return stm == 0 ? s0 - s1 : s1 - s0;
    }

    int SideScore(int side)
    {
        int score = 0;
        int enemy = side ^ 1;
        int ek = king[enemy];
        int ok = king[side];
        int defenders = 0;
        for (int i = 0; i < N; i++)
        {
            int c = bd[i];
            if (c == 0 || SideOf(c) != side) continue;
            int k = Kind(c);
            if (k == BLOCK || k == OU) continue;
            score += Value[k];
            if (ek >= 0) score += Approach[k] * (8 - Cheb(i, ek));
            if (ok >= 0 && (GoldLike(k) || k == GI) && Cheb(i, ok) <= 1) defenders++;
        }
        for (int k = FU; k <= HI; k++) score += hand[side, k] * HandValue[k];

        if (ek >= 0)
        {
            // 寄せ：相手の王将の周りの利き・逃げ道の少なさ・王手
            int ex = X(ek), ey = Y(ek);
            int escapes = 0, control = 0;
            for (int d = 0; d < 8; d++)
            {
                int nx = ex + DX[d], ny = ey + DY[d];
                if (!In(nx, ny)) continue;
                int nsq = Sq(nx, ny);
                bool hit = Attacked(nsq, side);
                if (hit) control++;
                int c = bd[nsq];
                bool own = c != 0 && SideOf(c) == enemy;
                bool w = wing[ek];
                if (!hit && !own && CanEnter(nsq, w) && (w || !hazard[nsq]) && !(c != 0 && Kind(c) == BLOCK)) escapes++;
            }
            score += control * 14 - escapes * 28;
            if (Attacked(ek, side)) score += 45;
        }
        if (ok >= 0)
        {
            // 守り：王将のそばの金銀・相手の王将が近いほど危ない
            score += System.Math.Min(defenders, 3) * 30;
            if (ek >= 0)
            {
                int dk = Cheb(ok, ek);
                if (dk <= 2) score -= (3 - dk) * 140;
                else if (dk == 3) score -= 50;
            }
        }
        else score -= Mate / 2;
        return score;
    }

    // ------------------------------------------------------------
    //  探索
    // ------------------------------------------------------------

    bool TimeUp()
    {
        if (abort) return true;
        // 深さ 1 も打ち切る（盾の攻防が長く続く局面で、考えが終わらなくならないように）。そのときは、読み終えた手のうちいちばん良い手を指す
        if ((nodes & 1023) == 0 && now() > deadline) abort = true;
        return abort;
    }

    int Search(int d, int alpha, int beta, int ply)
    {
        nodes++;
        if (TimeUp()) return 0;
        int opp = stm ^ 1;
        // 相手の王将が取れる（相手が王手を放置した）
        if (king[opp] >= 0 && !KingUntouchable(opp) && !shield[king[opp]] && Attacked(king[opp], stm)) return Mate - ply;
        if (king[stm] < 0) return -(Mate - ply);
        // 千日手：棋士の手番の局面が、今までの局面・読んでいる途中の局面に戻った（盾の張り直しで相手のエナジーが減っていれば、戻ったと見ない）
        if (ply > 0)
        {
            if (stm == rootSide && history != null && history.Repeats(key, ReadsEnergy, energy, shieldWait)) return 0;
            for (int i = ply - 2; i >= 0; i -= 2) if (path[i] == key && (!ReadsEnergy || (energy >= pathEnergy[i] && shieldWait <= pathWait[i]))) return 0;
        }
        if (ply >= MaxPly) return Evaluate();
        path[ply] = key;
        pathEnergy[ply] = energy;
        pathWait[ply] = shieldWait;

        bool inCheck = InCheck(stm);
        if (inCheck) d++;
        if (d <= 0) return Quiesce(alpha, beta, ply, 0);

        // 置換表
        ulong tableKey = TableKey;
        ref Entry e = ref table.Entries[tableKey & table.Mask];
        int ttMove = 0;
        if (e.Key == tableKey)
        {
            ttMove = e.Move;
            if (e.Depth >= d && ply > 0)
            {
                int ts = FromTt(e.Score, ply);
                if (e.Flag == 1) return ts;
                if (e.Flag == 2 && ts >= beta) return ts;
                if (e.Flag == 3 && ts <= alpha) return ts;
            }
        }

        int[] buf = moveBuf[ply];
        int[] sc = scoreBuf[ply];
        int n = Generate(stm, buf, false);
        Score(buf, sc, n, ttMove, ply);

        int origAlpha = alpha;
        int best = -Inf, bestM = 0, legal = 0;
        for (int i = 0; i < n; i++)
        {
            PickNext(buf, sc, i, n);
            int m = buf[i];
            bool capture = !IsDrop(m) && !IsShieldMove(m) && bd[To(m)] != 0;
            bool promo = IsPromote(m);
            Make(m);
            if (!LastMoveLegal() || IsUchifuzume(m, ply))
            {
                Unmake();
                continue;
            }
            legal++;
            int score;
            bool givesCheck = InCheck(stm);
            if (legal == 1)
            {
                score = -Search(d - 1, -beta, -alpha, ply + 1);
            }
            else
            {
                // 遅い静かな手は 1 手浅く読む（LMR）
                int r = d >= 3 && legal > 4 && !capture && !promo && !inCheck && !givesCheck ? 1 : 0;
                score = -Search(d - 1 - r, -alpha - 1, -alpha, ply + 1);
                if (score > alpha && (r > 0 || score < beta)) score = -Search(d - 1, -beta, -alpha, ply + 1);
            }
            Unmake();
            if (abort) return 0;
            if (score > best)
            {
                best = score;
                bestM = m;
            }
            if (score > alpha) alpha = score;
            if (alpha >= beta)
            {
                if (!capture)
                {
                    if (killers[ply, 0] != m)
                    {
                        killers[ply, 1] = killers[ply, 0];
                        killers[ply, 0] = m;
                    }
                    int hi = HistIndex(m);
                    hist[stm, hi] += d * d;
                    if (hist[stm, hi] > 1 << 20) DecayHistory();
                }
                break;
            }
        }
        if (legal == 0) return -(Mate - ply); // 詰み（王手でなくても、王将を取られない手がない）

        e.Key = tableKey;
        e.Move = bestM;
        e.Depth = (short)d;
        e.Score = ToTt(best, ply);
        e.Flag = (byte)(best <= origAlpha ? 3 : best >= beta ? 2 : 1);
        return best;
    }

    int Quiesce(int alpha, int beta, int ply, int qd)
    {
        nodes++;
        if (TimeUp()) return 0;
        int opp = stm ^ 1;
        if (king[opp] >= 0 && !KingUntouchable(opp) && !shield[king[opp]] && Attacked(king[opp], stm)) return Mate - ply;
        if (king[stm] < 0) return -(Mate - ply);
        bool inCheck = KingCapturable(stm); // 盾の張り直しを読むときは、盾のある王将は取られないので王手と見ない
        if (ply >= MaxPly || qd > 10) return Evaluate();
        int best = -Inf;
        if (!inCheck)
        {
            int stand = Evaluate();
            if (stand >= beta) return stand;
            if (stand > alpha) alpha = stand;
            best = stand;
        }
        int[] buf = moveBuf[ply];
        int[] sc = scoreBuf[ply];
        int n = Generate(stm, buf, !inCheck);
        Score(buf, sc, n, 0, ply);
        int legal = 0;
        for (int i = 0; i < n; i++)
        {
            PickNext(buf, sc, i, n);
            int m = buf[i];
            // 盾を割る → 張り直すの繰り返しは、静止探索では追わない（手が増えすぎる。Search で読む）
            if (ReadsEnergy && !inCheck && shield[To(m)]) continue;
            Make(m);
            if (!LastMoveLegal() || (inCheck && IsUchifuzume(m, ply)))
            {
                Unmake();
                continue;
            }
            legal++;
            int score = -Quiesce(-beta, -alpha, ply + 1, qd + 1);
            Unmake();
            if (abort) return 0;
            if (score > best) best = score;
            if (score > alpha) alpha = score;
            if (alpha >= beta) break;
        }
        if (inCheck && legal == 0) return -(Mate - ply);
        return best;
    }

    static int ToTt(int s, int ply) => s > Mate - 1000 ? s + ply : s < -(Mate - 1000) ? s - ply : s;
    static int FromTt(int s, int ply) => s > Mate - 1000 ? s - ply : s < -(Mate - 1000) ? s + ply : s;

    static int HistIndex(int m) => From(m) * N + To(m);

    void DecayHistory()
    {
        for (int s = 0; s < 2; s++) for (int i = 0; i < hist.GetLength(1); i++) hist[s, i] >>= 2;
    }

    // 手の並べ替えの点（置換表の手 → 駒を取る手（安い駒で高い駒）→ 成る手 → キラー手 → 履歴）
    void Score(int[] buf, int[] sc, int n, int ttMove, int ply)
    {
        for (int i = 0; i < n; i++)
        {
            int m = buf[i];
            int s;
            if (m == ttMove) s = 1 << 29;
            else
            {
                int t = IsDrop(m) || IsShieldMove(m) ? 0 : bd[To(m)];
                if (t != 0)
                {
                    int attacker = Kind(bd[From(m)]);
                    s = (1 << 26) + Value[Kind(t)] * 16 - Value[attacker] / 8 + (Kind(t) == OU ? 1 << 27 : 0);
                }
                else if (IsPromote(m)) s = 1 << 25;
                else if (ply < killers.GetLength(0) && (m == killers[ply, 0] || m == killers[ply, 1])) s = 1 << 24;
                else s = System.Math.Min(hist[stm, HistIndex(m)], (1 << 24) - 1);
            }
            sc[i] = s;
        }
    }

    // i 番目以降でいちばん点の高い手を i 番目に持ってくる
    static void PickNext(int[] buf, int[] sc, int i, int n)
    {
        int bi = i;
        for (int j = i + 1; j < n; j++) if (sc[j] > sc[bi]) bi = j;
        if (bi == i) return;
        int tm = buf[i]; buf[i] = buf[bi]; buf[bi] = tm;
        int ts = sc[i]; sc[i] = sc[bi]; sc[bi] = ts;
    }

    // ------------------------------------------------------------
    //  根（Step で 1 手ずつ読む）
    // ------------------------------------------------------------

    void PrepareRoot()
    {
        int[] buf = moveBuf[0];
        int n = Generate(stm, buf, false);
        List<int> kingTakers = new List<int>();
        for (int i = 0; i < n; i++)
        {
            int m = buf[i];
            MatchAction a = ToAction(m);
            MatchAction legal = Match(a);
            if (legal == null) continue;
            if (CapturesKing(m)) kingTakers.Add(m);
            Make(m);
            bool ok = LastMoveLegal() && !IsUchifuzume(m, 0);
            Unmake();
            if (!ok && !CapturesKing(m)) continue;
            rootMoves.Add(m);
            rootActions.Add(legal);
        }
        if (kingTakers.Count > 0)
        {
            // 相手が王手を放置した：王将を取って勝ち
            Finish(rootActions[rootMoves.IndexOf(kingTakers[0])]);
            return;
        }
        if (rootMoves.Count == 0)
        {
            // 読める手がない（詰んでいる・知らないマスの効果など）：合法手の中から移動・打つを 1 つ
            MatchAction fallback = rootLegal != null ? rootLegal.Find(a => a.type == MatchActionType.Move || a.type == MatchActionType.Drop) : null;
            if (fallback == null && rootLegal != null && rootLegal.Count > 0) fallback = rootLegal[0];
            Finish(fallback != null ? fallback.Clone() : null);
            return;
        }
        if (rootMoves.Count == 1)
        {
            Finish(rootActions[0]);
            return;
        }
        rootScores = new int[rootMoves.Count];
        // 最初の並び：駒を取る手・成る手を先に
        int[] order = new int[rootMoves.Count];
        Score(rootMoves.ToArray(), order, rootMoves.Count, 0, 0);
        SortRoot(order);
        bestMove = 0;
        depth = 1;
        rootIndex = 0;
    }

    void SortRoot(int[] keys)
    {
        int count = rootMoves.Count;
        int[] idx = new int[count];
        for (int i = 0; i < count; i++) idx[i] = i;
        System.Array.Sort(idx, (a, b) => keys[b] != keys[a] ? keys[b].CompareTo(keys[a]) : a.CompareTo(b));
        List<int> m = new List<int>();
        List<MatchAction> act = new List<MatchAction>();
        foreach (int i in idx)
        {
            m.Add(rootMoves[i]);
            act.Add(rootActions[i]);
        }
        rootMoves.Clear();
        rootMoves.AddRange(m);
        rootActions.Clear();
        rootActions.AddRange(act);
    }

    public bool Step()
    {
        if (Done) return false;
        if (rootIndex == 0)
        {
            iterAlpha = -Inf;
            iterBest = -1;
            iterBestScore = -Inf;
            path[0] = key;
            pathEnergy[0] = energy;
            pathWait[0] = shieldWait;
        }
        int i = rootIndex;
        int m = rootMoves[i];
        int bonus = JitterOf(m); // 揺らぎ：この手の評価に足す点（窓も同じだけずらして読む）
        Make(m);
        int score;
        if (i == 0) score = -Search(depth - 1, -Inf, Inf, 1);
        else
        {
            int a = iterAlpha - bonus;
            score = -Search(depth - 1, -a - 1, -a, 1);
            if (!abort && score > a) score = -Search(depth - 1, -Inf, -a, 1);
        }
        Unmake();
        if (System.Math.Abs(score) < Mate - 1000) score += bonus; // 詰みの評価値はそのまま
        if (abort)
        {
            // 時間切れ：この深さで読み終えた手のうち、前の深さのいちばん良い手より良いものがあればそれ（根の手は前の深さの良い順に並ぶ）
            int pick = iterBest >= 0 ? iterBest : bestMove;
            Finish(rootActions[pick]);
            return false;
        }
        rootScores[i] = score;
        if (score > iterBestScore)
        {
            iterBestScore = score;
            iterBest = i;
        }
        if (score > iterAlpha) iterAlpha = score;
        rootIndex++;
        if (rootIndex < rootMoves.Count) return true;

        // この深さを読み終えた
        bestMove = iterBest;
        bestScore = iterBestScore;
        CompletedDepth = depth;
        int[] keys = (int[])rootScores.Clone();
        for (int j = 0; j < keys.Length; j++) if (j == iterBest) keys[j] = int.MaxValue;
        SortRootWithScores(keys);
        bestMove = 0;
        rootIndex = 0;
        depth++;
        if (System.Math.Abs(bestScore) >= Mate - 1000 || depth > o.MaxDepth || now() > softDeadline)
        {
            Finish(rootActions[0]);
            return false;
        }
        return true;
    }

    void SortRootWithScores(int[] keys)
    {
        int count = rootMoves.Count;
        int[] idx = new int[count];
        for (int i = 0; i < count; i++) idx[i] = i;
        System.Array.Sort(idx, (a, b) => keys[b] != keys[a] ? keys[b].CompareTo(keys[a]) : a.CompareTo(b));
        List<int> m = new List<int>();
        List<MatchAction> act = new List<MatchAction>();
        int[] sc = new int[count];
        for (int j = 0; j < count; j++)
        {
            m.Add(rootMoves[idx[j]]);
            act.Add(rootActions[idx[j]]);
            sc[j] = rootScores[idx[j]];
        }
        rootMoves.Clear();
        rootMoves.AddRange(m);
        rootActions.Clear();
        rootActions.AddRange(act);
        rootScores = sc;
    }

    // 揺らぎ：根の手 m に足す点（0〜Options.Jitter。Seed・今の局面・手から決まる）
    int JitterOf(int m)
    {
        if (o.Jitter <= 0) return 0;
        ulong h = key ^ ((ulong)o.Seed << 32) ^ (uint)m;
        // splitmix64 で混ぜる
        h += 0x9E3779B97F4A7C15UL;
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        h ^= h >> 31;
        return (int)(h % (ulong)(o.Jitter + 1));
    }

    void Finish(MatchAction a)
    {
        Result = a != null ? a.Clone() : null;
        Done = true;
    }

    // ------------------------------------------------------------
    //  MatchAction との対応
    // ------------------------------------------------------------

    static MatchAction ToAction(int m)
    {
        int to = To(m);
        if (IsDrop(m))
        {
            return new MatchAction { type = MatchActionType.Drop, piece = TypeOf(From(m) - DropBase), to = new MatchSquare(X(to), Y(to)) };
        }
        int from = From(m);
        return new MatchAction
        {
            type = MatchActionType.Move,
            from = new MatchSquare(X(from), Y(from)),
            to = new MatchSquare(X(to), Y(to)),
            promote = IsPromote(m),
        };
    }

    // 今の局面の合法手（rootLegal）の中の、a と同じ手（なければ null。rootLegal がなければ a）
    MatchAction Match(MatchAction a)
    {
        if (rootLegal == null) return a;
        foreach (MatchAction l in rootLegal)
        {
            if (l == null || l.type != a.type || l.to != a.to) continue;
            if (a.type == MatchActionType.Move && l.from == a.from && l.promote == a.promote) return l;
            if (a.type == MatchActionType.Drop && l.piece == a.piece) return l;
        }
        return null;
    }
}

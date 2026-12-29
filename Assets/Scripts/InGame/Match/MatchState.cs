using System.Collections.Generic;

// 駒が倒された方法（Prototype の effects.js の capture / vanish）
public enum DefeatKind
{
    Capture, // 取り：エナジー配分あり・取った側の持ち駒になる
    Vanish,  // 消失：エナジー・持ち駒化なし（爆発など）
}

// 倒された初期配置の駒の記録（超常魔法「アンデッド・パラダイス」で復活させる）
public struct FallenPieceRecord
{
    public PieceType Type;
    public DefeatKind Kind;
    public int TurnNumber; // 倒されたターン
}

// 落下中の隕石（合戦将棋型。必殺魔法「隕石」）：対局の時間（MatchClock.Time）が at になったら着弾し、その時点で (x, y) を中心とした
// 3×3 にいる駒・ボスに当たる。MatchState.Meteors・BoardSnapshot.meteors・MatchSnapshot.meteors に、発動した順に入る
[System.Serializable]
public class MeteorStrike
{
    public int at;      // 着弾する対局の時間（tick）
    public int x;       // 中心のマス
    public int y;
    public int owner;   // 発動したプレイヤー（(int)PlayerType）

    // 着弾したか（落下の演出 MagicFx.MeteorFall が見る。JSON には入れない）
    [System.NonSerialized] public bool landed;

    public MeteorStrike Clone() => new MeteorStrike { at = at, x = x, y = y, owner = owner };

    public override string ToString() => $"({x}, {y}) t{at} {(owner == 0 ? "先手" : "後手")}";

    public static List<MeteorStrike> CloneAll(List<MeteorStrike> list)
    {
        List<MeteorStrike> res = new List<MeteorStrike>();
        if (list == null) return res;
        foreach (MeteorStrike m in list)
        {
            if (m != null) res.Add(m.Clone());
        }
        return res;
    }
}

// 発動・発射してから、少しあとで当たる攻撃の種類（MagicStrike）
public enum StrikeKind
{
    Bomb,       // 通常魔法「ボム」：放物線で飛んで、爆発で当たる
    Sword,      // 通常魔法「剣」：振りかぶって、振り抜いた時に当たる
    Bow,        // 通常魔法「弓矢」：引き絞って放ち、矢が届いた時に当たる
    Cannon,     // 必殺魔法「破壊砲」：溜めたあと、発射した時に当たる
    Snipe,      // 狙撃手の狙撃：照準のあと、弾が届いた時に当たる
    Explosion,  // 駒が火薬のマスに着いて起きた爆発（ボスのダメージだけ。駒の消失は動いた時点）
    PieceStrike,// ボスの駒の、動いたあとの追撃（ボスのダメージだけ。駒の取りは動いた時点）
}

// これから当たる攻撃（合戦将棋型。時間は止まらず、演出を待たない）：対局の時間（MatchClock.Time）が at になったら、
// その時点で範囲にいる駒・ボス・壁に当たる（演出の爆発・着弾と同時。隕石の MeteorStrike と同じ考え方）。
// MatchState.Strikes・BoardSnapshot.strikes・MatchSnapshot.strikes に、発動した順に入る
[System.Serializable]
public class MagicStrike
{
    public int at;          // 当たる対局の時間（tick）
    public StrikeKind kind;
    public int x;           // 狙ったマス（ボム・爆発は中心、弓矢・狙撃は当たるマス、破壊砲は選んだマス、剣・追撃は起点のマス）
    public int y;
    public int fromX;       // 起点（魔法を使った駒・狙撃手）のマス
    public int fromY;
    public int orient;      // 魔法の向き（剣。MatchAction.orient）・追撃した駒の種類（PieceStrike。(int)PieceType）
    public int owner;       // 攻撃したプレイヤー（(int)PlayerType）

    // 当たったか（飛んでいる演出が見る。JSON には入れない）
    [System.NonSerialized] public bool landed;

    public PlayerType Owner => (PlayerType)owner;

    public MagicStrike Clone() => new MagicStrike { at = at, kind = kind, x = x, y = y, fromX = fromX, fromY = fromY, orient = orient, owner = owner };

    public override string ToString() => $"{kind} ({fromX}, {fromY})→({x}, {y}) 向き{orient} t{at} {(owner == 0 ? "先手" : "後手")}";

    public static List<MagicStrike> CloneAll(List<MagicStrike> list)
    {
        List<MagicStrike> res = new List<MagicStrike>();
        if (list == null) return res;
        foreach (MagicStrike m in list)
        {
            if (m != null) res.Add(m.Clone());
        }
        return res;
    }
}

// 開いているブラックホール（超常魔法「ブラックホール」）：(x, y) を中心とした 5×5（MatchConfig.BlackHoleRadius）の駒・マスの状態（炎上など）を飲み込み続ける
// （本将棋型は行動・自動行動のたび、合戦将棋型は毎 tick）。対局が終わるまで残る（until は Forever）。
// 討伐任務だけは、対局の時間（MatchClock.Time）が until になったら消える。その間、BlackHoleHitSec ごとにボスへダメージを与えて中心へ引き寄せる。
// MatchState.BlackHoles・BoardSnapshot.blackHoles・MatchSnapshot.blackHoles に、発動した順に入る
[System.Serializable]
public class BlackHoleField
{
    public const int Forever = int.MaxValue;

    public int since;    // 飲み込み始める対局の時間（本将棋型は発動したターン数、合戦将棋型は穴が開ききる tick：発動 ＋ MatchPolicy.BlackHoleOpenTicks）
    public int until;    // 消える対局の時間（tick。討伐任務以外は Forever：対局が終わるまで消えない）
    public int x;        // 中心のマス
    public int y;
    public int owner;    // 発動したプレイヤー（(int)PlayerType）
    public bool caught;  // ボスを捕らえたか（一度 5×5 に触れたら、跳んで離れても消えるまで引き寄せ続ける）

    // now は飲み込み始める時間、timed は、そこから BlackHoleSec 秒で消える穴か（討伐任務）
    public static BlackHoleField Open(int now, int x, int y, PlayerType owner, bool timed)
    {
        return new BlackHoleField { since = now, until = timed ? now + MatchPolicy.SecToTicks(MatchConfig.BlackHoleSec) : Forever, x = x, y = y, owner = (int)owner };
    }

    public bool IsForever => until == Forever;

    // (cx, cy) が飲み込む範囲（5×5）に入っているか
    public bool Covers(int cx, int cy)
    {
        return System.Math.Abs(cx - x) <= MatchConfig.BlackHoleRadius && System.Math.Abs(cy - y) <= MatchConfig.BlackHoleRadius;
    }

    public BlackHoleField Clone() => (BlackHoleField)MemberwiseClone();

    public override string ToString() => $"({x}, {y}) t{since}〜{(IsForever ? "" : until.ToString())} {(owner == 0 ? "先手" : "後手")}{(caught ? "・ボスを捕らえた" : "")}";

    public static List<BlackHoleField> CloneAll(List<BlackHoleField> list)
    {
        List<BlackHoleField> res = new List<BlackHoleField>();
        if (list == null) return res;
        foreach (BlackHoleField f in list)
        {
            if (f != null) res.Add(f.Clone());
        }
        return res;
    }
}

// 対局の状態のうち、新しいルール（ターン・エナジー・倒された初期配置の駒・乱数・超常魔法）の分。
// MonoBehaviour に依存しないので、後で棋譜・CPU・オンラインの同期に使える。
// 盤面と持ち駒は今のところ GameBoard・Player が持っている
public class MatchState
{
    public TurnState Turn { get; }
    public EnergyState Energy { get; }

    // 対局の結果に関わる乱数（天変地異・世界の終わりなど）。シードは対局の開始時に決める（GameRng.NewSeed）
    public GameRng Rng { get; }

    // 戦闘型（本将棋型・合戦将棋型）の違いの入口。ほかの処理は戦闘型の Id を見ずに、これの関数を呼ぶ
    public MatchPolicy Policy { get; }
    public BattleRuleset Ruleset => Policy.Ruleset;

    // 合戦将棋型の時間（本将棋型は null）
    public MatchClock Clock { get; }

    private readonly List<FallenPieceRecord>[] fallenInitial = { new List<FallenPieceRecord>(), new List<FallenPieceRecord>() };

    // 超常魔法（Prototype の state.transcendentUnlocked / transcendentUsed）。添字は (int)PlayerType。
    // 解放は一度 true になったら、条件が崩れても戻らない。超常魔法は 1 対局に 1 回だけ使える
    private readonly bool[] transcendentUnlocked = new bool[2];
    private readonly bool[] transcendentUsed = new bool[2];

    // 超常魔法「世界の終わり」を発動したターン（未発動なら null。Prototype の state.worldEndSince）
    private readonly int?[] worldEndSince = new int?[2];

    // 王将の盾が割れたあと、また王将に盾を張れるようになるターン（棋士戦。GameModeDef.KingShieldCooldown。制限がなければ 0）
    private readonly int[] kingShieldReadyTurn = new int[2];

    // 落下中の隕石（合戦将棋型。発動した順。GameSystem.LaunchMeteor が足し、LandMeteors が着弾させる）
    public List<MeteorStrike> Meteors { get; private set; } = new List<MeteorStrike>();

    // 局面の読み込み（MatchSnapshotIO.Restore）
    public void RestoreMeteors(List<MeteorStrike> meteors)
    {
        Meteors = MeteorStrike.CloneAll(meteors);
    }

    // これから当たる攻撃（合戦将棋型。発動した順。GameSystem.LaunchStrike が足し、LandStrikes が当てる）
    public List<MagicStrike> Strikes { get; private set; } = new List<MagicStrike>();

    // 局面の読み込み（MatchSnapshotIO.Restore）
    public void RestoreStrikes(List<MagicStrike> strikes)
    {
        Strikes = MagicStrike.CloneAll(strikes);
    }

    // 開いているブラックホール（発動した順。GameSystem.OpenBlackHole が足す。討伐任務では TickBlackHoles が時間で消す）
    public List<BlackHoleField> BlackHoles { get; private set; } = new List<BlackHoleField>();

    // 局面の読み込み（MatchSnapshotIO.Restore）
    public void RestoreBlackHoles(List<BlackHoleField> blackHoles)
    {
        BlackHoles = BlackHoleField.CloneAll(blackHoles);
    }

    // モード（基本対戦・討伐任務）
    public GameModeDef Mode => Policy.Mode;

    // 討伐任務：ボス（盤の駒には入れない。Boss.Covers で引く）・王将の被弾の数など・編成（棋譜と局面に残す）。
    // 討伐任務でなければ Boss.active・Raid.active は false のまま（null にはしない）
    public BossState Boss { get; private set; } = new BossState();
    public RaidState Raid { get; private set; } = new RaidState();
    public RaidFormation Formation { get; private set; }

    public bool HasBoss => Boss != null && Boss.active;
    // (x, y) がボスのマスか（倒れたボスはどのマスも占めない）
    public bool BossAt(int x, int y) => Boss != null && Boss.Covers(x, y);

    // energyMax：エナジーの上限（0 = 上限なし。版 4 までの棋譜の再生で使う）
    public MatchState(PlayerType firstPlayer, uint seed, BattleRuleset ruleset = null, GameModeDef mode = null, int energyMax = MatchConfig.EnergyMax)
    {
        Turn = new TurnState(firstPlayer);
        Energy = new EnergyState(energyMax);
        Rng = new GameRng(seed);
        Policy = new MatchPolicy(ruleset, this, mode);
        if (Policy.IsRealtime) Clock = new MatchClock();
        // 基本対戦：超常魔法は両方の席とも最初から解放済み（討伐任務は SetupRaid、棋士戦は UnlockTranscendentFromStart で、プレイヤーの席だけ）
        if (Policy.TranscendentUnlockedFromStart && !Policy.IsRaid && !Policy.IsShogiBoss)
        {
            transcendentUnlocked[0] = transcendentUnlocked[1] = true;
        }
    }

    // 討伐任務を始める（Prototype の setupRaid のうち、状態の分）：ボスを置き、王将の被弾を 0 にする。
    // 超常魔法は最初から解放済み（プレイヤーの席だけ。解放の演出は出さない）。駒を並べるのは GameBoard
    public void SetupRaid(BossDef def, RaidFormation formation)
    {
        Boss = BossState.Create(def);
        Raid = new RaidState { active = true };
        Formation = formation != null ? formation.Clone() : new RaidFormation();
        if (Policy.TranscendentUnlockedFromStart)
        {
            foreach (PlayerType owner in new[] { PlayerType.Player1, PlayerType.Player2 })
            {
                if (Policy.IsPlayerSeat(owner)) transcendentUnlocked[(int)owner] = true;
            }
        }
    }

    // 棋士戦（本将棋型のボス）：超常魔法を最初から解放済みにする（プレイヤーの席だけ。後手の棋士は魔法を持たない）
    public void UnlockTranscendentFromStart(PlayerType owner)
    {
        if (Policy.TranscendentUnlockedFromStart) transcendentUnlocked[(int)owner] = true;
    }

    // 局面の読み込み（MatchSnapshotIO.Restore）：ボス・討伐任務の状態を戻す
    public void RestoreRaid(BossState boss, RaidState raid, RaidFormation formation)
    {
        Boss = boss != null ? boss.Clone() : new BossState();
        Raid = raid != null ? raid.Clone() : new RaidState();
        if (formation != null) Formation = formation.Clone();
    }

    // 倒された自分の初期配置の駒（持ち主ごと。取り・消失どちらも）
    public IReadOnlyList<FallenPieceRecord> FallenInitial(PlayerType owner)
    {
        return fallenInitial[(int)owner];
    }

    public void RecordFallenInitial(PlayerType owner, PieceType type, DefeatKind kind)
    {
        fallenInitial[(int)owner].Add(new FallenPieceRecord { Type = type, Kind = kind, TurnNumber = Turn.TurnNumber });
    }

    // 記録を消す（アンデッド・パラダイスで復活させたとき。空きマスが足りず復活できなかった駒の分も消える。Prototype と同じ）
    public void ClearFallenInitial(PlayerType owner)
    {
        fallenInitial[(int)owner].Clear();
    }

    // ------------------------------------------------------------
    //  超常魔法（Prototype の src/core/turn.js の checkTranscendentUnlock・play.js の castMagic）
    // ------------------------------------------------------------

    public bool IsTranscendentUnlocked(PlayerType owner)
    {
        return transcendentUnlocked[(int)owner];
    }

    public bool IsTranscendentUsed(PlayerType owner)
    {
        return transcendentUsed[(int)owner];
    }

    // 解放する。今回はじめて解放したら true
    public bool UnlockTranscendent(PlayerType owner)
    {
        if (transcendentUnlocked[(int)owner]) return false;
        transcendentUnlocked[(int)owner] = true;
        return true;
    }

    // 超常魔法を使った（発動してエナジーを払った時点で記録する）
    public void MarkTranscendentUsed(PlayerType owner)
    {
        transcendentUsed[(int)owner] = true;
    }

    // ------------------------------------------------------------
    //  世界の終わり（Prototype の src/core/play.js の startWorldEnd・worldEndCellsPerTurn）
    // ------------------------------------------------------------

    // owner が世界の終わりを発動した時刻（Policy.Now。本将棋型：ターン数 ／ 合戦将棋型：Clock.Time。未発動なら null）
    public int? WorldEndSince(PlayerType owner)
    {
        return worldEndSince[(int)owner];
    }

    public bool IsWorldEndActive => worldEndSince[0].HasValue || worldEndSince[1].HasValue;

    // 世界の終わりを始める（今から。1 対局に 1 回なので、もう始まっていれば何もしない）
    public void StartWorldEnd(PlayerType owner)
    {
        if (!worldEndSince[(int)owner].HasValue) worldEndSince[(int)owner] = Policy.Now;
    }

    // 今のターンの終わり（合戦将棋型は崩壊の間隔ごと）に崩れるマスの数（発動したプレイヤー 1 人につき MatchConfig.WorldEndCells）。
    // 発動したとき（ターン・時刻）の分は発動したときに崩れているので、その時刻には数えない（Prototype の worldEndCellsPerTurn）
    public int WorldEndCellsThisRound
    {
        get
        {
            int now = Policy.Now;
            int n = 0;
            foreach (int? since in worldEndSince)
            {
                if (since.HasValue && since.Value < now) n += MatchConfig.WorldEndCells;
            }
            return n;
        }
    }

    // ------------------------------------------------------------
    //  王将の盾の張り直し（棋士戦。GameModeDef.KingShieldCooldown。BoardSnapshot.KingShieldWait と同じ）
    // ------------------------------------------------------------

    public int KingShieldReadyTurn(PlayerType owner) => kingShieldReadyTurn[(int)owner];

    // owner の王将の盾が割れた（制限のないモードでは何もしない）
    public void MarkKingShieldBroken(PlayerType owner)
    {
        kingShieldReadyTurn[(int)owner] = Mode.KingShieldReadyTurn(Turn.TurnNumber);
    }

    // owner が王将に盾を張れるまで、あと何ターンか（0 なら張れる）
    public int KingShieldWait(PlayerType owner)
    {
        int next = Turn.Current != owner && owner == Turn.FirstPlayer ? Turn.TurnNumber + 1 : Turn.TurnNumber;
        return Mode.KingShieldWait(kingShieldReadyTurn[(int)owner], next);
    }

    // ------------------------------------------------------------
    //  局面の読み込み（MatchSnapshotIO.Restore。GameSystem.ImportState から）。通知は出さない
    // ------------------------------------------------------------

    public void RestoreTranscendent(PlayerType owner, bool unlocked, bool used)
    {
        transcendentUnlocked[(int)owner] = unlocked;
        transcendentUsed[(int)owner] = used;
    }

    public void RestoreKingShield(PlayerType owner, int readyTurn)
    {
        kingShieldReadyTurn[(int)owner] = readyTurn;
    }

    public void RestoreWorldEnd(PlayerType owner, int? since)
    {
        worldEndSince[(int)owner] = since;
    }

    public void RestoreFallenInitial(PlayerType owner, IEnumerable<FallenPieceRecord> records)
    {
        List<FallenPieceRecord> list = fallenInitial[(int)owner];
        list.Clear();
        if (records != null) list.AddRange(records);
    }

    // 千日手の「同じ局面」の判定用に、超常魔法の状態を文字列にする
    // （Prototype の hash.js と同じく、解放・使用・世界の終わり・倒された初期配置の駒の種類）
    public void AppendKey(System.Text.StringBuilder sb)
    {
        sb.Append('$');
        for (int i = 0; i < 2; i++)
        {
            sb.Append(transcendentUnlocked[i] ? 'u' : '-');
            sb.Append(transcendentUsed[i] ? 'x' : '-');
            sb.Append(worldEndSince[i].HasValue ? worldEndSince[i].Value.ToString() : "-").Append(',');
            foreach (FallenPieceRecord f in fallenInitial[i]) sb.Append((int)f.Type).Append('.');
            int wait = KingShieldWait((PlayerType)i);
            if (wait > 0) sb.Append('k').Append(wait); // 王将に盾を張り直せない間は、使える手が違うので別の局面
            sb.Append(';');
        }
    }
}

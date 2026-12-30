using System.Collections.Generic;
using System.Text;
using UnityEngine;

// 盤面のスナップショット（Prototype の src/core/state.js の GameState に当たる、GameObject に依存しない対局の状態）。
// 駒・マスの状態・持ち駒・エナジー・必殺技のチャージ・盾などを持つ。GameSystem.CaptureSnapshot で今の対局から作り、
// BoardSimulator で行動（MatchAction）を当てはめる（演出なし）。CPU の先読み・棋譜・照合に使う。JsonUtility でそのまま JSON にできる。
//
// 座標は GamePiece と同じ（x = 段、y = 筋）。マスの添字は GameHelper.CalcPanelNum(x, y)（= x + y * 9）。
// プレイヤーは (int)PlayerType（0 = Player1・1 = Player2）。
// 時間停止中に作ったスナップショットは、合法手（予定のある駒は動かせない・予定の駒が残るマスには打てない）は分かるが、
// 行動を当てはめるシミュレーションはしない（BoardSimulator.Apply が断る）
[System.Serializable]
public class SnapshotPiece
{
    public PieceType type;
    public int owner;              // (int)PlayerType
    public int x;
    public int y;
    public bool promoted;
    public int moveCount;          // 移動回数（必殺技のチャージ）
    public bool shield;            // 盾状態
    public bool phalanx;           // ファランクス状態
    public bool undead;            // アンデッド
    public bool wing;              // 翼状態（通常魔法「翼」。鳥は駒の種類で決まるので false のまま。HasWing を使う）
    public bool counter;           // カウンター状態（通常魔法「カウンター」）
    public int invincibleUntil;    // 無敵状態（超常魔法「無敵」）の期限（炎上の burnUntil と同じ数え方。0 = 無敵でない。InvincibleRules）
    public int counterUntil;       // 今の決まりのカウンター状態の期限（MatchPolicy.StateUntil。0 = カウンター状態でない。CounterRules）
    public int stuckUntil;         // 落とし穴にはまって動けない期限（〃。0 = はまっていない。PitfallRules）
    public bool initial;           // 初期配置の駒（倒されると fallenInitial に記録する）
    public bool frozen;            // 時間停止中：消失・爆発の予定があり、もう動かせない
    public bool pendingPromote;    // 時間停止中：成りの予定がある（もう成れない）
    public int hp;                 // 巨人・防壁の残りの HP（それ以外は 0）。巨人の x・y は 3×3 の中央のマス（盤の Grid には占めるマス全部に入る）
    public int cooldownUntil;      // 合戦将棋型：連打の間隔が終わる tick（clockTick がこれより小さい間は行動できない。0 = 動いたことがない。
                                   // Prototype の p.cd と同じく、一度付いたら残る。GamePiece.cooldownUntilTick）

    // 討伐任務：駒の番号（作った順に 1 から。RaidState.nextPieceId。照準が駒を選ぶ順・追う駒を指す。Prototype の駒の id）。討伐任務でなければ 0
    public int serial;

    // 討伐任務：ボスの席の駒（手下）の状態（MinionData。BossEngine が進める）。一定の間隔で動く手下（小赤鬼・軍歩兵）は minion = true、
    // 照準で撃つ手下（軍銃兵）は gunner = true。防壁はどちらも false（minionSerial だけ持つ）。手下でない駒はどれも初期値のまま
    public bool minion;            // 一定の間隔で動く手下の状態を持つか
    public int minionSerial;       // 現れた順の番号（手下を動かす順）
    public int minionNext;         // 次に動く対局の時間（tick）
    public bool minionPlanned;     // 行き先を決めたか
    public bool minionHasTo;       // 行き先があるか
    public int minionToX = -1;     // 行き先のマス
    public int minionToY = -1;
    public bool gunner;            // 照準で撃つ手下（軍銃兵）の状態を持つか
    public int gunNext;            // 次に撃つ対局の時間（tick）
    public AimData aim;            // 軍銃兵の照準

    public PlayerType Owner => (PlayerType)owner;

    public MinionData Minion
    {
        get => new MinionData
        {
            Active = minion, Serial = minionSerial, Next = minionNext, Planned = minionPlanned, HasTo = minionHasTo, ToX = minionToX, ToY = minionToY,
            Gunner = gunner, GunNext = gunNext, Aim = aim,
        };
        set
        {
            minion = value.Active;
            minionSerial = value.Serial;
            minionNext = value.Next;
            minionPlanned = value.Planned;
            minionHasTo = value.HasTo;
            minionToX = value.ToX;
            minionToY = value.ToY;
            gunner = value.Gunner;
            gunNext = value.GunNext;
            aim = value.Aim;
        }
    }

    // 防壁か（討伐任務の障害物。PieceRules.IsWallPiece）
    public bool IsWallPiece => PieceRules.IsWallPiece(type);

    // 巨人か（3×3 マスを占める。GiantRules）
    public bool IsGiant => PieceRules.IsGiant(type);

    // 占めるマス（ふつうの駒は 1 マス、巨人は 3×3）
    public List<MatchSquare> Footprint()
    {
        return IsGiant ? GiantRules.Cells(x, y) : new List<MatchSquare> { new MatchSquare(x, y) };
    }

    // 翼状態か（鳥、または魔法「翼」。PieceRules.HasWing と同じ）
    public bool HasWing => wing || PieceRules.IsWingType(type);

    // 無敵状態か（超常魔法「無敵」。PieceRules.IsInvincible と同じ）
    public bool IsInvincible => invincibleUntil > 0;

    // 今の決まりのカウンター状態か（PieceRules.IsCountering と同じ）・攻撃を受け付けず攻撃した駒に返す駒か（PieceRules.RepelsAttack と同じ）
    public bool IsCountering => counterUntil > 0;
    public bool RepelsAttack => IsInvincible || IsCountering;

    // 駒の動きの形（PieceMoves。無敵なら 2 回分の動きも。GamePiece の CanMoveByReach と同じ）
    public bool CanMoveByReach(int dx, int dy)
    {
        return PieceMoves.CanMoveByPattern(type, Owner, promoted, dx, dy)
            || (IsInvincible && InvincibleRules.IsDoubleMove(type, Owner, promoted, dx, dy));
    }

    public SnapshotPiece Clone()
    {
        return (SnapshotPiece)MemberwiseClone();
    }

    // 比べる・ログ用の短い文字列（例：「先手の歩+ 移動2 盾」）
    public string Describe()
    {
        StringBuilder sb = new StringBuilder();
        sb.Append(Owner == PlayerType.Player1 ? "先手の" : "後手の").Append(PieceNames.Short(type));
        if (promoted) sb.Append('+');
        if (moveCount > 0) sb.Append(" 移動").Append(moveCount);
        if (shield) sb.Append(" 盾");
        if (phalanx) sb.Append(" ファランクス");
        if (undead) sb.Append(" アンデッド");
        if (wing) sb.Append(" 翼");
        if (counter) sb.Append(" カウンター");
        if (invincibleUntil > 0) sb.Append(" 無敵〜").Append(invincibleUntil);
        if (counterUntil > 0) sb.Append(" カウンター〜").Append(counterUntil);
        if (stuckUntil > 0) sb.Append(" 落とし穴〜").Append(stuckUntil);
        if (IsGiant || IsWallPiece) sb.Append(" HP").Append(hp);
        if (serial > 0) sb.Append(" #").Append(serial);
        if (cooldownUntil > 0) sb.Append(" 連打の間隔 t").Append(cooldownUntil);
        if (minion) sb.Append(" 手下#").Append(minionSerial).Append(" 次 t").Append(minionNext).Append(minionPlanned ? (minionHasTo ? $" →({minionToX}, {minionToY})" : " →なし") : "");
        if (gunner) sb.Append(" 銃兵#").Append(minionSerial).Append(" 次 t").Append(gunNext).Append(" 照準 ").Append(aim);
        if (!initial) sb.Append(" (初期配置でない)");
        return sb.ToString();
    }
}

[System.Serializable]
public class SnapshotCell
{
    public CellState state = CellState.Normal;
    public int burnUntil = -1;     // 炎上が終わるターン（合戦将棋型は対局の時間 clockTime の tick。炎上中でなければ -1）
    public int trap = -1;          // 落とし穴の持ち主（(int)PlayerType。なければ -1）
    public int wall = -1;          // 壁を建てた側（(int)PlayerType。壁でなければ -1）
    public int wallHp;             // 壁の残りの耐久（壁でなければ 0。0 の壁は傷がないものとして扱う：WallHpLeft）
    public int igniteAt;           // 着火の予定（合戦将棋型の隕石。BoardCell.IgniteAt）：炎上し始める clockTime（なければ 0）
    public int igniteUntil;        // 〃：そのときの炎上の期限

    public bool IsBroken => state == CellState.Broken;
    public bool IsWall => state == CellState.Wall;
    public bool IsBlocked => IsBroken || IsWall;   // 入れない・通れない（BoardCell.IsBlocked）
    public bool IsBurning => state == CellState.Burning;
    public bool HasTrap => trap >= 0;
    public bool IsHazard => IsBurning || HasTrap;
    public int WallHpLeft => !IsWall ? 0 : wallHp > 0 ? System.Math.Min(wallHp, MatchConfig.WallHp) : MatchConfig.WallHp;

    // 壁をなくす（ClearWall のあとの state は呼び出し側で決める）
    public void ClearWall()
    {
        wall = -1;
        wallHp = 0;
    }

    public SnapshotCell Clone()
    {
        return (SnapshotCell)MemberwiseClone();
    }

    public string Describe()
    {
        if (IsWall) return $"壁（{(wall == 0 ? "先手" : "後手")}・耐久{WallHpLeft}）";
        string s = state == CellState.Broken ? "破壊" : state == CellState.Burning ? $"炎上（第{burnUntil}ターンまで）" : "通常";
        if (igniteAt > 0) s += $"・着火の予定（{igniteAt} → {igniteUntil}）";
        return HasTrap ? $"{s}・落とし穴（{(trap == 0 ? "先手" : "後手")}）" : s;
    }
}

[System.Serializable]
public class SnapshotPlayer
{
    public int energy;
    public int[] hand = new int[PieceRules.HandOrder.Length];    // 持ち駒の数（PieceRules.HandOrder の順）
    public List<PieceType> fallenInitial = new List<PieceType>(); // 倒された初期配置の駒（倒された順）
    public bool transcendentUnlocked;                             // 超常魔法を解放した（シミュレーションでは変えない）
    public bool transcendentUsed;                                 // 超常魔法を使った（〃）
    public int worldEndSince = -1;                                // 世界の終わりを発動したターン（合戦将棋型は clockTime。未発動なら -1）
    public int kingShieldReadyTurn;                               // 王将の盾が割れたあと、また王将に張れるターン（棋士戦。制限がなければ 0）
    public List<SnapshotSkill> skills = new List<SnapshotSkill>();   // 編成した魔法（編成の枠の順。空の枠は入れない）

    public SnapshotPlayer Clone()
    {
        SnapshotPlayer p = (SnapshotPlayer)MemberwiseClone();
        p.hand = (int[])hand.Clone();
        p.fallenInitial = new List<PieceType>(fallenInitial);
        p.skills = new List<SnapshotSkill>(skills);   // 魔法の定義は書き換えないので同じものを使う
        return p;
    }
}

// 錬成のレシピ（駒の種類とコストだけ）
[System.Serializable]
public class SnapshotRecipe
{
    public PieceType piece;
    public int cost;
    public int owner = -1; // 錬成できる席（(int)PlayerType。-1 は両方）。通常対局は、席ごとに錬成駒を選ぶ

    public bool IsFor(PlayerType side) => owner < 0 || owner == (int)side;
}

[System.Serializable]
public class BoardSnapshot
{
    public const int CurrentVersion = 1;
    public const int Draw = 2; // winner：引き分け

    public static readonly int PieceTypeCount = System.Enum.GetValues(typeof(PieceType)).Length;

    public int version = CurrentVersion;

    // 戦闘型（BattleRuleset.Id）。合戦将棋型（Realtime）は手番がなく、どちらの席も行動でき、時間で進む（BoardSimulator.Realtime.cs）
    public string ruleset = "honshogi";
    // 合戦将棋型の時間（MatchClock。本将棋型は 0 のまま）：clockTick … tick を進めた回数（行動の t。停止世界の間も進む）／
    // clockTime … 対局の時間（停止世界の間は止まる。エナジー・炎上・世界の終わり・自動行動はこちら）
    public int clockTick;
    public int clockTime;
    public int timeStopElapsed;    // 合戦将棋型：時間停止してからの tick（TimeStopSec 秒で解除）
    // 合戦将棋型：隕石を発動してから着弾して駒・ボスに当たるまでの tick（MatchPolicy.MeteorImpactTicks。0 = すぐ当たる：本将棋型・Prototype・版 3 までの棋譜）
    public int meteorImpactTicks;
    // 落下中の隕石（MatchState.Meteors）
    public List<MeteorStrike> meteors = new List<MeteorStrike>();
    // 開いているブラックホール（MatchState.BlackHoles）
    public List<BlackHoleField> blackHoles = new List<BlackHoleField>();
    // 合戦将棋型：ボム・剣・弓矢・破壊砲・狙撃などが、演出の爆発・着弾の時点で当たる決まりか
    // （MatchPolicy.DelaysStrikes。false = すぐ当たる：本将棋型・Prototype・版 13 までの棋譜）
    public bool delaysStrikes;
    // これから当たる攻撃（MatchState.Strikes）
    public List<MagicStrike> strikes = new List<MagicStrike>();
    // 合戦将棋型：隕石を発動してから炎上し始めるまでの tick（MatchPolicy.MeteorIgniteTicks。0 = すぐ炎上する：本将棋型・Prototype・版 2 までの棋譜）
    public int meteorIgniteTicks;
    // エナジーの上限（EnergyState.Max。0 = 上限なし：Prototype・版 4 までの棋譜）
    public int energyMax;
    // 盤上の駒の移動・必殺技ごとに得るエナジー（MatchPolicy.MoveEnergy。今の決まりは 0。Prototype・版 6 までの討伐任務の棋譜は 2）
    public int moveEnergy;
    // 棋士戦でも取った側のエナジーが駒の価値の半分で、ボスの手下はエナジーなしの決まりか（MatchPolicy.OldCaptureEnergy。版 5 までの棋譜）
    public bool oldCaptureEnergy;
    // 壁が攻撃では壊れない決まりか（MatchPolicy.UnbreakableWalls。版 7 までの棋譜）
    public bool unbreakableWalls;
    // 飛竜の突進が、行き先の 3×3 だけに当たる決まりか（MatchPolicy.DashHitsLandingOnly。版 8 までの棋譜）
    public bool dashHitsLandingOnly;
    // 空も地上のマスと同じく炎上し、隕石が激突する決まりか（MatchPolicy.SkyActsAsGround。版 9 までの棋譜）
    public bool skyActsAsGround;
    // ボスの攻撃の予告が、短くする前の長さか（MatchPolicy.OldBossTelegraph。Prototype・版 10 までの棋譜）
    public bool oldBossTelegraph;
    // ボスの攻撃の行き先・範囲を、駒を見ずに選ぶ決まりか（MatchPolicy.OldBossAim。Prototype・版 11 までの棋譜）
    public bool oldBossAim;
    // 討伐任務の tick 0 の王将の移動にも連打の間隔が付く決まりか（MatchPolicy.NoOpeningMoves。Prototype・版 12 までの棋譜）
    public bool noOpeningMoves;
    // 討伐任務の王将も、炎上マスに入ると消失する決まりか（MatchPolicy.KingBurnsAway。Prototype・版 15 までの棋譜）
    public bool kingBurnsAway;
    // 番人の旋回突撃が、踏んだ駒に同じ 1 歩で 2 回当たる決まりか（MatchPolicy.OldMoonSpin。版 15 までの棋譜）
    public bool oldMoonSpin;
    // 討伐任務の敵の巨人型の駒が、魔法でも HP 1 しか減らない決まりか（MatchPolicy.OldGiantDamage。版 16 までの棋譜）
    public bool oldGiantDamage;
    // 天空要塞の第 3 階層が、「工」の字の床と巨天使 1 体の決まりか（MatchPolicy.OldSkyFloor3。版 19 までの棋譜）
    public bool oldSkyFloor3;
    // 討伐任務の王将が、火薬のマスに入っても HP が減らない決まりか（MatchPolicy.KingBlastproof。Prototype・版 22 までの棋譜）
    public bool kingBlastproof;
    // 無敵の駒の攻撃が強くならない決まりか（MatchPolicy.OldInvincible。版 23 までの棋譜）
    public bool oldInvincible;

    // by が type の駒を取ったときに得るエナジー（MatchPolicy.CaptureEnergy と同じ）
    public int CaptureEnergy(PlayerType by, PieceType type) => oldCaptureEnergy ? PieceValues.CapturerGain(type) : Mode.CaptureEnergy(by, type);
    // ボスの手下が消失・崩壊で倒れたときに、プレイヤーが得るエナジー（MatchPolicy.MinionEnergy と同じ）
    public int MinionEnergy(PieceType type) => oldCaptureEnergy ? 0 : Mode.MinionEnergy(type);

    // モード（GameModeDef.Id。"versus" = 基本対戦 ／ "bossRaid" = 討伐任務：後手の席はボスで行動できない。BoardSimulator.Boss.cs）
    public string mode = "versus";
    // 討伐任務：ボス（盤の駒には入れない。BossAt で引く）と、王将の被弾の数など（討伐任務でなければ active = false のまま）
    public BossState boss = new BossState();
    public RaidState raid = new RaidState();

    // 手番
    public int firstPlayer;        // 先手（(int)PlayerType）
    public int current;            // 手番のプレイヤー（合戦将棋型は先手のまま。CPU の先読みでは、考える席・次に動く席）
    public int turnNumber;         // 第Nターン
    public int moveNumber;         // 第M手
    public bool extraTurn;         // 2回行動：次に手番を使う行動のあとも手番が続く
    public int reinforce = -1;     // 棋士戦 EX-HARD の援軍：棋士がこの手番に打つ駒（(int)PieceType。-1 = なし。BoardSimulator.Kishi.cs）

    // 盤面
    public List<SnapshotPiece> pieces = new List<SnapshotPiece>();       // 盤上の駒（並びに意味はない。マスから引くときは At）
    public SnapshotCell[] cells = NewCells();                            // マスの状態（添字は GameHelper.CalcPanelNum）
    public SnapshotPlayer[] players = { new SnapshotPlayer(), new SnapshotPlayer() };

    // 対局の決まり（スナップショットを作ったときの値）
    public int[] specialMoves = new int[PieceTypeCount];                 // 駒の種類ごとの、必殺技に必要な移動回数（0 = 必殺技なし。添字は (int)PieceType）
    public List<SnapshotRecipe> recipes = new List<SnapshotRecipe>();    // 錬成のレシピ（並びは錬成ボタンの順）
    public bool online;                                                  // オンライン対戦中（錬成・狙撃・必殺技は使えない）

    // 必殺技・魔法をシミュレーションで判定・実行するための情報（SnapshotSkills.cs・BoardSimulator.Skills.cs）。
    // skillsKnown なら、必殺技・魔法の合法手は BoardSimulator が作る（行動を当てはめたあとも分かる）。
    // false なら今までどおり skillActions（スナップショットを作った局面の合法手）だけ
    public bool skillsKnown;
    public SpecialKind[] specialKinds = new SpecialKind[PieceTypeCount];  // 駒の種類ごとの必殺技（添字は (int)PieceType）

    // 対局の乱数（GameRng。天変地異・世界の終わり・アンデッド）のシードと状態。CPU の先読みは、ここを CPU 自身の乱数で置き換えて
    // 「対局の結果に関わる乱数」を先読みしない（Prototype の search.js の simulate）
    public uint rngSeed;
    public uint rngState;

    // 時間停止（停止世界）
    public bool timeStopped;
    public int timeStopOwner = -1;
    public bool timeStopReleasable;                                      // 今「解除」できる状態か（発動した行動のあと・使い切る前）
    public int timeStopRemaining;                                        // 時間停止の残り回数
    public bool timeStopJustStarted;                                     // 停止世界を発動した行動の処理中（この行動は回数に数えない）
    public List<MatchSquare> heldSquares = new List<MatchSquare>();      // 予定の駒が残っているマス（持ち駒を打てない）

    // 勝敗
    public bool gameOver;
    public int winner = -1;        // (int)PlayerType・引き分けは Draw

    // 必殺技・魔法の合法手（スナップショットを作った局面のものだけ。盤面の効果はシミュレーションしないので、行動を当てはめたら分からなくなる）
    public bool skillActionsKnown;
    public List<MatchAction> skillActions = new List<MatchAction>();

    [System.NonSerialized] private SnapshotPiece[] grid;

    // カウンターの反撃の予定（Prototype の s.counters。[カウンター状態だった駒, 攻撃した駒]）。
    // BoardSimulator が 1 つの行動の中で積んで処理し、空にする（JSON・写しには入れない）
    [System.NonSerialized] public List<SnapshotPiece[]> counters;

    // 討伐任務：今の必殺技・魔法のボスへのダメージの種類と、もう当てたか（1 回の効果につき 1 回だけ。巨天使は体ごと。番号のビット。Prototype の ctx.source・ctx.bossHit）。
    // BoardSimulator が 1 つの行動の中だけ使う（JSON・写しには入れない）
    [System.NonSerialized] public bool bossEffectActive;
    [System.NonSerialized] public BossHit bossEffectHit;
    [System.NonSerialized] public int bossEffectDone;
    // ボスの動きの通知を集める先（テスト用。null なら集めない。JSON・写しには入れない）
    [System.NonSerialized] public List<BossEvent> bossEvents;

    static SnapshotCell[] NewCells()
    {
        SnapshotCell[] c = new SnapshotCell[BoardCells.Size * BoardCells.Size];
        for (int i = 0; i < c.Length; i++) c[i] = new SnapshotCell();
        return c;
    }

    // ------------------------------------------------------------
    //  読む
    // ------------------------------------------------------------

    public PlayerType Current => (PlayerType)current;

    // 戦闘型（知らない Id なら本将棋型）
    public BattleRuleset Ruleset => BattleRulesets.ById(ruleset) ?? BattleRulesets.Honshogi;
    public bool IsRealtime => Ruleset.Realtime;

    // モード（知らない Id なら基本対戦）
    public GameModeDef Mode => GameModes.ById(mode);
    // owner の席がプレイヤーの席か（討伐任務の後手の席はボス）
    public bool IsPlayerSeat(PlayerType owner) => Mode.IsPlayerSeat(owner);
    // ボスがいるか（討伐任務）
    public bool HasBoss => boss != null && boss.active;
    public bool IsRaid => raid != null && raid.active;
    // 要塞（BossDef.IsFortress）の今の階層（要塞でなければ 0。Match/FortressEngine.cs）
    // 月面要塞は、はじめから魔法も錬成も使えるので 0（階層は raid.floor。Match/MoonFortressEngine.cs）
    public int FortressFloor => IsRaid && !raid.moon && boss != null && boss.Def != null && boss.Def.IsFortress ? raid.floor : 0;
    // (x, y) がボスのマスか（倒れたボスはどのマスも占めない）
    public bool BossAt(int x, int y) => boss != null && boss.Covers(x, y);
    public PlayerType FirstPlayer => (PlayerType)firstPlayer;
    public PlayerType SecondPlayer => BoardZones.Opponent(FirstPlayer);

    public SnapshotPlayer Player(PlayerType p) => players[(int)p];

    // 盤上の駒をマスの添字で引く配列（読むだけ。書き換えは Place / Remove / MovePiece）
    public SnapshotPiece[] Grid
    {
        get
        {
            if (grid == null) RebuildGrid();
            return grid;
        }
    }

    void RebuildGrid()
    {
        grid = new SnapshotPiece[BoardCells.Size * BoardCells.Size];
        foreach (SnapshotPiece p in pieces) PutCells(p);
    }

    // 駒を占めるマス全部に書く（巨人は 3×3）
    void PutCells(SnapshotPiece p)
    {
        if (!p.IsGiant)
        {
            int i = GameHelper.CalcPanelNum(p.x, p.y);
            if (i >= 0) grid[i] = p;
            return;
        }
        foreach (MatchSquare c in GiantRules.Cells(p.x, p.y))
        {
            int i = GameHelper.CalcPanelNum(c.x, c.y);
            if (i >= 0) grid[i] = p;
        }
    }

    // 駒がいるマスを空ける（p がいるマスだけ）
    void ClearCells(SnapshotPiece p)
    {
        if (!p.IsGiant)
        {
            int i = GameHelper.CalcPanelNum(p.x, p.y);
            if (i >= 0 && grid[i] == p) grid[i] = null;
            return;
        }
        foreach (MatchSquare c in GiantRules.Cells(p.x, p.y))
        {
            int i = GameHelper.CalcPanelNum(c.x, c.y);
            if (i >= 0 && grid[i] == p) grid[i] = null;
        }
    }

    // 盤の添字 i が、駒 p の代表のマス（巨人は中央。ふつうの駒はいるマス）か。Grid を回すときに巨人を 1 回だけ数えるのに使う
    public static bool IsAnchor(SnapshotPiece p, int i)
    {
        return p != null && GameHelper.CalcPanelNum(p.x, p.y) == i;
    }

    // (x, y) の駒（盤の外・空きなら null）
    public SnapshotPiece At(int x, int y)
    {
        int i = GameHelper.CalcPanelNum(x, y);
        return i < 0 ? null : Grid[i];
    }

    // (x, y) のマス（盤の外なら null）
    public SnapshotCell Cell(int x, int y)
    {
        int i = GameHelper.CalcPanelNum(x, y);
        return i < 0 ? null : cells[i];
    }

    // 炎上しないマスか（空。BoardCells.NeverBurns と同じ）
    public bool NeverBurns(int x, int y) => !skyActsAsGround && boss.IsSky(x, y);

    // 範囲 area に落ちた隕石が、激突せずに空へ落ちていくか（地上のマスが 1 つもない。BoardCells.FallsIntoSky と同じ）
    public bool FallsIntoSky(List<MatchSquare> area)
    {
        if (skyActsAsGround) return false;
        bool sky = false;
        foreach (MatchSquare c in area)
        {
            if (boss.IsSky(c.x, c.y)) sky = true;
            else if (BoardCells.InBounds(c.x, c.y) && !IsBroken(c.x, c.y)) return false;
        }
        return sky;
    }

    public bool IsBroken(int x, int y)
    {
        SnapshotCell c = Cell(x, y);
        return c != null && c.IsBroken;
    }

    // (x, y) に入った駒が、開いているブラックホールに飲み込まれるか（BoardCells.InBlackHole。王将は飲み込まれない）
    public bool InBlackHole(int x, int y) => blackHoles != null && blackHoles.Count > 0 && blackHoles.Exists(f => f.Covers(x, y));

    public bool IsBurning(int x, int y)
    {
        SnapshotCell c = Cell(x, y);
        return c != null && c.IsBurning;
    }

    public bool IsHazard(int x, int y)
    {
        SnapshotCell c = Cell(x, y);
        return c != null && c.IsHazard;
    }

    public bool IsWall(int x, int y)
    {
        SnapshotCell c = Cell(x, y);
        return c != null && c.IsWall;
    }

    // 攻撃できる壁か（BoardCells.CanHitWall）
    public bool CanHitWall(int x, int y)
    {
        return !unbreakableWalls && IsWall(x, y);
    }

    // 壁を 1 回攻撃する（BoardCells.HitWall。敵味方問わず耐久 -damage、0 で通常のマスに戻る）。崩れたら true
    public bool HitWall(int x, int y, int damage = 1)
    {
        if (!CanHitWall(x, y)) return false;
        SnapshotCell c = Cell(x, y);
        c.wallHp = c.WallHpLeft - damage;
        if (c.wallHp > 0) return false;
        c.state = CellState.Normal;
        c.ClearWall();
        return true;
    }

    // 防壁の後ろの守り（討伐任務。WallRules.IsShielded）：(x, y) のボスの席の駒が、同じ筋で手前にある防壁に守られているか。
    // 守られた駒は、プレイヤーのどの攻撃も受けない（移動の行き先・狙撃の対象・取り・消失・押し出しのどれにもならない）
    public bool IsShieldedByWall(int x, int y)
    {
        if (!IsRaid) return false;
        return WallRules.IsShielded((px, py) =>
        {
            SnapshotPiece q = At(px, py);
            return q != null ? q.type : (PieceType?)null;
        }, x, y);
    }

    // 駒 q がプレイヤーの攻撃の当たらない駒か（盤上にいて、防壁に守られている。Prototype の effects.js の isUntouchable）
    public bool IsUntouchable(SnapshotPiece q)
    {
        return q != null && At(q.x, q.y) == q && IsShieldedByWall(q.x, q.y);
    }

    // 翼状態（PieceRules の IsBlockedFor・IsBlockedForType・IsHazardFor・IsHazardForType・Detonates と同じ判定）。
    // 翼状態の駒は破壊マス・空（討伐任務の飛竜。BossState.IsSky）にも入れ、炎上・落とし穴で消失しない。壁は翼状態でも入れない・通れない
    public bool IsBlockedFor(SnapshotPiece p, int x, int y)
    {
        return IsWall(x, y) || boss.IsIced(x, y) || ((IsBroken(x, y) || boss.IsSky(x, y)) && !(p != null && p.HasWing));
    }

    // 駒 p が (x, y) の壁へ動いて攻撃できるか（PieceRules.CanAttackWall と同じ）
    public bool CanAttackWall(SnapshotPiece p, int x, int y)
    {
        return CanHitWall(x, y) && !IsSkyFor(p, x, y);
    }

    // 駒 p の (x, y) への移動が、壁への攻撃になるか（巨人は攻撃するマスに壁があるか。GameSystem.AttacksWall と同じ）。
    // 無敵の駒は壁を一撃で壊してそのまま入るので、跳ね返る攻撃にはならない
    public bool MoveAttacksWall(SnapshotPiece p, int x, int y)
    {
        if (p == null || unbreakableWalls || p.IsInvincible) return false;
        if (!p.IsGiant) return CanHitWall(x, y);
        return GiantRules.HitCells(p.type, p.x, p.y, new MatchSquare(x, y)).Exists(c => CanHitWall(c.x, c.y));
    }

    // 駒 p が入れない空のマスか（空は翼状態の駒だけが入れる）
    public bool IsSkyFor(SnapshotPiece p, int x, int y)
    {
        return boss.IsSky(x, y) && !(p != null && p.HasWing);
    }

    public bool IsBlockedForType(PieceType type, int x, int y)
    {
        return IsWall(x, y) || boss.IsIced(x, y) || ((IsBroken(x, y) || boss.IsSky(x, y)) && !PieceRules.IsWingType(type));
    }

    public bool IsHazardFor(SnapshotPiece p, int x, int y)
    {
        return IsHazard(x, y) && !(p != null && (p.HasWing || p.IsInvincible));
    }

    public bool IsHazardForType(PieceType type, int x, int y)
    {
        return IsHazard(x, y) && !PieceRules.IsWingType(type);
    }

    // mover が火薬 target のマスに入ると爆発するか（鳥は爆発させずに取る）
    public static bool Detonates(SnapshotPiece mover, SnapshotPiece target)
    {
        return target != null && PieceRules.IsExplosive(target.type) && !(mover != null && PieceRules.IsWingType(mover.type));
    }

    // p が盤上にいるか
    public bool Contains(SnapshotPiece p)
    {
        return p != null && At(p.x, p.y) == p;
    }

    public int HandCount(PlayerType owner, PieceType type)
    {
        int i = HandIndex(type);
        return i < 0 ? 0 : Player(owner).hand[i];
    }

    public static int HandIndex(PieceType type)
    {
        return System.Array.IndexOf(PieceRules.HandOrder, type);
    }

    // owner が王将に盾を張れるまで、あと何ターンか（0 なら張れる。MatchState.KingShieldWait と同じ）
    public int KingShieldWait(PlayerType owner)
    {
        int next = Current != owner && owner == FirstPlayer ? turnNumber + 1 : turnNumber;
        return Mode.KingShieldWait(Player(owner).kingShieldReadyTurn, next);
    }

    public int KingCount(PlayerType owner)
    {
        int n = 0;
        foreach (SnapshotPiece p in pieces)
        {
            if (p.Owner == owner && p.type == PieceType.King) n++;
        }
        return n;
    }

    // 駒の種類の必殺技に必要な移動回数（0 = 必殺技なし）
    public int SpecialMovesOf(PieceType type)
    {
        int i = (int)type;
        return specialMoves != null && i >= 0 && i < specialMoves.Length ? specialMoves[i] : 0;
    }

    // 必殺技を使えるだけ移動したか（GameSystem.RefreshSpecialReady と同じ。アンデッドは必殺技を使えない）
    public bool IsSpecialReady(SnapshotPiece p)
    {
        int need = SpecialMovesOf(p.type);
        return !p.undead && need > 0 && p.moveCount >= need;
    }

    // ------------------------------------------------------------
    //  書き換える（BoardSimulator・CaptureSnapshot から）
    // ------------------------------------------------------------

    // 駒を盤に置く（p.x・p.y のマス。巨人は中央にして 3×3。そこにいた駒は上書きされるので、空きマスに置くこと）
    public void Place(SnapshotPiece p)
    {
        int i = GameHelper.CalcPanelNum(p.x, p.y);
        if (i < 0) return;
        foreach (MatchSquare c in p.Footprint())
        {
            SnapshotPiece old = At(c.x, c.y);
            if (old != null && old != p) Remove(old);
        }
        if (p.IsGiant && p.hp <= 0) p.hp = GiantRules.MaxHpOf(p.type);
        // 討伐任務：駒の番号を作った順に振る（Prototype の createPiece の id。もう番号のある駒＝対局から写した駒・JSON から読んだ駒はそのまま）
        if (IsRaid && p.serial <= 0) p.serial = raid.nextPieceId++;
        if (!pieces.Contains(p)) pieces.Add(p);
        PutCells(p);
    }

    // 駒を盤から取り除く
    public void Remove(SnapshotPiece p)
    {
        if (!Contains(p)) return;
        ClearCells(p);
        pieces.Remove(p);
    }

    // 駒を (x, y) へ動かす（移動先は空いていること。巨人は中央のマス。火薬のマスに重なるときは、火薬の駒は盤の Grid から外れる）
    public void MovePiece(SnapshotPiece p, int x, int y)
    {
        int to = GameHelper.CalcPanelNum(x, y);
        if (!Contains(p) || to < 0) return;
        ClearCells(p);
        p.x = x;
        p.y = y;
        PutCells(p);
    }

    // ------------------------------------------------------------
    //  写し・JSON
    // ------------------------------------------------------------

    // 通常対局（今の決まり）で自動で動く駒が考えるとき、その駒の席 seat から相手の仕掛けた落とし穴を見えなくする（先読み用の写しに使う）。
    // 自動の駒が避けると、落とし穴に落ちる駒がいなくなるため。自分の席の落とし穴は今までどおり避ける。討伐任務では何もしない
    public void HideEnemyTraps(PlayerType seat)
    {
        if (IsRaid || !Mode.UsesBattleMagicRules) return;
        foreach (SnapshotCell c in cells)
        {
            if (c.HasTrap && c.trap != (int)seat) c.trap = -1;
        }
    }

    public BoardSnapshot Clone()
    {
        BoardSnapshot s = (BoardSnapshot)MemberwiseClone();
        s.pieces = new List<SnapshotPiece>(pieces.Count);
        foreach (SnapshotPiece p in pieces) s.pieces.Add(p.Clone());
        s.cells = new SnapshotCell[cells.Length];
        for (int i = 0; i < cells.Length; i++) s.cells[i] = cells[i].Clone();
        s.players = new SnapshotPlayer[players.Length];
        for (int i = 0; i < players.Length; i++) s.players[i] = players[i].Clone();
        s.specialMoves = (int[])specialMoves.Clone();
        s.specialKinds = (SpecialKind[])specialKinds.Clone();
        s.recipes = new List<SnapshotRecipe>(recipes);           // レシピは書き換えないので同じものを使う
        s.heldSquares = new List<MatchSquare>(heldSquares);
        s.skillActions = new List<MatchAction>(skillActions.Count);
        foreach (MatchAction a in skillActions) s.skillActions.Add(a.Clone());
        s.grid = null;
        s.counters = null; // 反撃の予定は 1 つの行動の中だけ（行動と行動のあいだには残らない）
        s.meteors = MeteorStrike.CloneAll(meteors);
        s.blackHoles = BlackHoleField.CloneAll(blackHoles);
        s.strikes = MagicStrike.CloneAll(strikes);
        s.boss = boss != null ? boss.Clone() : new BossState();
        s.raid = raid != null ? raid.Clone() : new RaidState();
        s.bossEffectActive = false;
        s.bossEffectDone = 0;
        s.bossEvents = null;
        return s;
    }

    public string ToJson(bool pretty = false)
    {
        return JsonUtility.ToJson(this, pretty);
    }

    // 読めなければ null
    public static BoardSnapshot FromJson(string json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            BoardSnapshot s = JsonUtility.FromJson<BoardSnapshot>(json);
            if (s == null || s.version > CurrentVersion) return null;
            s.grid = null;
            if (s.meteors == null) s.meteors = new List<MeteorStrike>();
            if (s.blackHoles == null) s.blackHoles = new List<BlackHoleField>();
            if (s.strikes == null) s.strikes = new List<MagicStrike>();
            if (s.boss == null) s.boss = new BossState();
            if (s.boss.ai == null) s.boss.ai = new BossAiState();
            if (s.boss.ai.cells == null) s.boss.ai.cells = new List<MatchSquare>();
            if (s.boss.ai.breathHits == null) s.boss.ai.breathHits = new List<BreathHit>();
            s.boss.FillMissing();
            if (s.raid == null) s.raid = new RaidState();
            if (s.raid.nextPieceId <= 0) s.raid.nextPieceId = 1;
            if (string.IsNullOrEmpty(s.mode)) s.mode = GameModes.Versus.Id;
            return s;
        }
        catch (System.ArgumentException)
        {
            return null;
        }
    }

    // ------------------------------------------------------------
    //  比べる（シミュレーションの予測と実際の盤面の照合・JSON の往復の確認）
    // ------------------------------------------------------------

    // other との違いを文で返す（同じなら空）。
    // all = false：シミュレーションで変わる項目だけ（手番・盤面・マス・持ち駒・エナジー・倒された初期配置の駒・2回行動・勝敗）を比べる
    // all = true ：記録しているすべての項目（超常魔法・時間停止・決まり・必殺技と魔法の合法手も）を比べる
    public List<string> Diff(BoardSnapshot other, bool all = false)
    {
        List<string> d = new List<string>();
        if (other == null)
        {
            d.Add("比べる相手がない");
            return d;
        }
        Same(d, "手番", current, other.current);
        Same(d, "ターン数", turnNumber, other.turnNumber);
        Same(d, "手数", moveNumber, other.moveNumber);
        Same(d, "2回行動", extraTurn, other.extraTurn);
        Same(d, "援軍", reinforce, other.reinforce);
        Same(d, "戦闘型", ruleset, other.ruleset);
        Same(d, "時間（tick / 対局の時間）", $"{clockTick}/{clockTime}", $"{other.clockTick}/{other.clockTime}");
        Same(d, "落下中の隕石", string.Join(" ", meteors), string.Join(" ", other.meteors));
        Same(d, "ブラックホール", string.Join(" ", blackHoles), string.Join(" ", other.blackHoles));
        Same(d, "これから当たる攻撃", string.Join(" ", strikes), string.Join(" ", other.strikes));
        Same(d, "終局", gameOver, other.gameOver);
        Same(d, "勝者", winner, other.winner);
        Same(d, "モード", mode, other.mode);
        Same(d, "ボス", BossKey(boss), BossKey(other.boss));
        Same(d, "討伐任務", RaidKey(raid), RaidKey(other.raid));

        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                string a = PieceKey(At(x, y), all), b = PieceKey(other.At(x, y), all);
                if (a != b) d.Add($"({x}, {y}) の駒: {Describe(At(x, y))} ／ {Describe(other.At(x, y))}");
                SnapshotCell ca = Cell(x, y), cb = other.Cell(x, y);
                if (ca.state != cb.state || ca.trap != cb.trap || (ca.IsWall && (ca.wall != cb.wall || ca.WallHpLeft != cb.WallHpLeft)) || (ca.IsBurning && ca.burnUntil != cb.burnUntil)
                    || ca.igniteAt != cb.igniteAt || ca.igniteUntil != cb.igniteUntil)
                {
                    d.Add($"({x}, {y}) のマス: {ca.Describe()} ／ {cb.Describe()}");
                }
            }
        }
        if (pieces.Count != other.pieces.Count) d.Add($"盤上の駒の数: {pieces.Count} ／ {other.pieces.Count}");

        for (int i = 0; i < players.Length; i++)
        {
            SnapshotPlayer pa = players[i], pb = other.players[i];
            string who = i == 0 ? "先手" : "後手";
            Same(d, $"{who}のエナジー", pa.energy, pb.energy);
            for (int h = 0; h < PieceRules.HandOrder.Length; h++)
            {
                Same(d, $"{who}の持ち駒 {PieceNames.Short(PieceRules.HandOrder[h])}", pa.hand[h], pb.hand[h]);
            }
            Same(d, $"{who}の倒された初期配置の駒", string.Join(",", pa.fallenInitial), string.Join(",", pb.fallenInitial));
            if (all)
            {
                Same(d, $"{who}の超常魔法の解放", pa.transcendentUnlocked, pb.transcendentUnlocked);
                Same(d, $"{who}の超常魔法の使用", pa.transcendentUsed, pb.transcendentUsed);
                Same(d, $"{who}の世界の終わり", pa.worldEndSince, pb.worldEndSince);
                Same(d, $"{who}の王将に盾を張れるターン", pa.kingShieldReadyTurn, pb.kingShieldReadyTurn);
            }
        }

        if (all)
        {
            Same(d, "先手", firstPlayer, other.firstPlayer);
            Same(d, "必殺技に必要な移動回数", string.Join(",", specialMoves), string.Join(",", other.specialMoves));
            Same(d, "錬成のレシピ", RecipesKey(), other.RecipesKey());
            Same(d, "オンライン", online, other.online);
            Same(d, "時間停止", $"{timeStopped}/{timeStopOwner}/{timeStopReleasable}/{timeStopElapsed}", $"{other.timeStopped}/{other.timeStopOwner}/{other.timeStopReleasable}/{other.timeStopElapsed}");
            Same(d, "予定の駒が残るマス", string.Join(" ", heldSquares), string.Join(" ", other.heldSquares));
            Same(d, "必殺技・魔法の合法手", SkillActionsKey(), other.SkillActionsKey());
        }
        return d;
    }

    static void Same<T>(List<string> d, string label, T a, T b)
    {
        if (!EqualityComparer<T>.Default.Equals(a, b)) d.Add($"{label}: {a} ／ {b}");
    }

    static string PieceKey(SnapshotPiece p, bool all)
    {
        if (p == null) return "";
        string key = $"{p.type}|{p.owner}|{p.promoted}|{p.moveCount}|{p.shield}|{p.phalanx}|{p.undead}|{p.wing}|{p.counter}|{p.initial}|{p.hp}|{p.cooldownUntil}";
        if (p.minion) key += $"|m{p.minionSerial}|{p.minionNext}|{p.minionPlanned}|{p.minionHasTo}|{p.minionToX}|{p.minionToY}";
        if (p.gunner) key += $"|g{p.minionSerial}|{p.gunNext}|{p.aim}";
        if (p.serial > 0) key += $"|#{p.serial}";
        if (p.invincibleUntil > 0) key += $"|無敵{p.invincibleUntil}";
        if (p.counterUntil > 0) key += $"|反撃{p.counterUntil}";
        if (p.stuckUntil > 0) key += $"|穴{p.stuckUntil}";
        return all ? $"{key}|{p.frozen}|{p.pendingPromote}" : key;
    }

    static string Describe(SnapshotPiece p)
    {
        return p == null ? "なし" : p.Describe();
    }

    // ボスの状態を比べる・ログ用の文字列（いなければ "なし"）
    public static string BossKey(BossState b)
    {
        if (b == null || !b.active) return "なし";
        BossAiState ai = b.ai ?? new BossAiState();
        StringBuilder sb = new StringBuilder();
        sb.Append(b.id).Append(" (").Append(b.x).Append(", ").Append(b.y).Append(") ").Append(b.w).Append('×').Append(b.h)
          .Append(" HP").Append(b.hp).Append('/').Append(b.maxHp).Append(" 向き(").Append(b.facingX).Append(", ").Append(b.facingY).Append(") ")
          .Append(ai.phase).Append(" 〜t").Append(ai.until).Append(" 攻撃[").Append(ai.attack).Append("] 前回[").Append(ai.last).Append(']');
        if (ai.hasCells)
        {
            sb.Append(" 範囲");
            foreach (MatchSquare c in ai.cells) sb.Append(c);
        }
        if (ai.hasData) sb.Append(" 次の1歩 t").Append(ai.nextAt).Append(ai.hasNext ? ai.next.ToString() : "(なし)");
        if (ai.aim.active) sb.Append(" 照準 ").Append(ai.aim);
        if (ai.breathHits != null)
        {
            foreach (BreathHit r in ai.breathHits) sb.Append(" 炎#").Append(r.serial).Append("〜t").Append(r.until);
        }
        if (b.dormant) sb.Append(" 眠っている");
        string moon = b.MoonKey();
        if (moon.Length > 0) sb.Append(" 月面[").Append(moon).Append(']');
        return sb.ToString();
    }

    public static string RaidKey(RaidState r)
    {
        if (r == null || !r.active) return "なし";
        string key = $"王将の被弾 {r.kingHits}・手下の番号 {r.minionSerial}・駒の番号 {r.nextPieceId}";
        if (r.floor > 0) key += $"・要塞の第 {r.floor} 階層（倒した {r.floorKills}・現れた {r.floorSpawned}・番兵 {r.floorAlive}・スイッチ {r.switches}・門 {(r.gateOpen ? "開" : "閉")}）";
        return key;
    }

    string RecipesKey()
    {
        StringBuilder sb = new StringBuilder();
        foreach (SnapshotRecipe r in recipes) sb.Append(r.piece).Append(':').Append(r.cost).Append(r.owner < 0 ? "" : "@" + r.owner).Append(' ');
        return sb.ToString();
    }

    string SkillActionsKey()
    {
        if (!skillActionsKnown) return "（なし）";
        List<string> keys = new List<string>();
        foreach (MatchAction a in skillActions) keys.Add(a.Key);
        return string.Join(" ", keys);
    }
}

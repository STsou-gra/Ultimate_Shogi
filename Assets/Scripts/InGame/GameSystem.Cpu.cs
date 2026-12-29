using System.Collections.Generic;
using UnityEngine;

// CPU と対戦（Prototype の src/controller/CpuController.js と Match の Controller）。GameSystem の続き（partial）。
//
//  ・対戦モードの画面（ModeSelectView）で「CPU と対戦」を選ぶと MatchSetup に入り、対局の開始時（Start）に CpuPlayer を足す
//  ・CPU の手番は、人の入力（盤のクリック・キー・ボタン）を受け付けない（HandleTurnUpdate・CanActNow・UseSkill・Dispatch）。
//    CPU は CpuPlayer が DispatchFromCpu で行動を実行する（判定は人と同じ CanDispatch）
//  ・カメラは人の側に固定する（手番ごとに盤を回さない）
//  ・オンライン対戦では使わない
//  ・合戦将棋型（手番がない）：CPU の席に VersusCpuController（GameSystem.Realtime.cs）を付ける（SetSeatController）。人の席と同じ分け方で動く：
//    王将以外の駒と持ち駒は、人の味方の CPU と同じ間隔・同じ枚数（AllyPiecePacer）。王将・魔法・錬成は、前の行動を決めてから一定の間隔
//    （Lv0 2.0 秒／Lv1 1.5 秒／Lv2 1.2 秒。BattleRuleset.CpuIntervalSec）たったら、CpuPlayer がその席を手番にした写しの局面で考え
//    （IRealtimeCpuBrain）、考え終わった tick に行動を入れる（そのときの局面で判定し、できなければ捨てる）。
//    人はキーボード全体で自分の席を操作する（SeatKeys.RaidSolo）。盤は回さない（先手の側から見る）
//  ・合戦将棋型（MatchPolicy.PlayersControlKingOnly。討伐任務も通常対局も）：人が動かせるのは王将だけ。人の席には、王将以外の駒の
//    移動・狙撃と持ち駒を打つのを受け持つ味方の CPU（AllyPiecePacer ＋ CpuPlayer）を付ける（AttachAllyCpus）。
//    2人で対戦なら両方の席、CPU と対戦なら人の席だけ（CPU の席は上の VersusCpuController）。討伐任務はプレイヤーの席だけ（後手の席はボス）。
//    錬成した駒は人が自分で置く（MatchPolicy.PlayerPlacesForgedPieces。持ち駒を打つ行動も人の入力から出せる。GameSystem.DirectKing.cs）。
//    味方の CPU の動かし方：駒が 1 枚ずつ自分の間隔（約 4 秒。GameModeDef.AllyPieceIntervalSec）で
//    動く（AllyPiecePacer。同時に動くのは 5 枚まで（AllyPieceActiveMax）で、時間は駒ごとにずらす。その駒の手だけを調べ、動かないほうがよければ待機する）。考える CpuPlayer はどちらも席に 1 つ
//    魔法・錬成・停止世界の解除は王将（人）だけが行う。人の入力から王将以外の駒の行動は出せない（Dispatch・IsHumanAllowedAction）。
//    停止世界は TimeStopSec 秒だけ（回数の上限なし）で、その間は王将だけが動ける（味方の CPU も止まる。IsBlockedInKingOnlyTimeStop）。
//    席が Controller（CPU・棋譜の再生）に任されている間は、味方の CPU は動かない（棋譜には味方の CPU の行動も席の行動として残るので、再生で再現される）
public partial class GameSystem
{
    private PlayerType? cpuSide;   // CPU が指す側（CPU と対戦でなければ null）
    private bool dispatchingCpu;   // DispatchFromCpu の中（CPU の手番でも Dispatch を通す）

    public CpuPlayer Cpu { get; private set; }

    // 合戦将棋型の CPU の席の Controller（CPU と対戦の合戦将棋型でなければ null）
    private VersusCpuController realtimeCpu;

    public bool HasCpu => cpuSide.HasValue;

    // side を CPU が指すか
    public bool IsCpuSide(PlayerType side) => cpuSide.HasValue && cpuSide.Value == side;

    // 今が CPU の手番か（合戦将棋型は、CPU の席の行動を処理している間）
    public bool IsCpuTurn => IsInTurn && cpuSide.HasValue && ActiveSide == cpuSide.Value;

    // CPU が考え始めてよいか（本将棋型：CPU の手番で、演出・自動行動・選択の途中・一時停止中でない。合戦将棋型は RealtimeCpuPacer が決める）
    public bool CanCpuAct => !IsRealtime && IsCpuTurn && !IsPauseHeld && !IsReplaying && !IsBusy && !isRunningTurnEnd && !isWaitingForPromoteChoice
        && !IsSelectingSkillTarget && !isSelectingSnipeTarget && match != null && gameBoard != null && !TutorialHoldsCpu;

    // 今の手番の手数（CPU が考えている間に局面が変わっていないかを確かめる）
    public int CurrentMoveNumber => match != null ? match.Turn.MoveNumber : 0;

    // CPU の行動を実行する（判定は人と同じ。実行できなければ false）
    public bool DispatchFromCpu(MatchAction action)
    {
        if (!IsCpuTurn) return false;
        dispatchingCpu = true;
        try
        {
            return Dispatch(action);
        }
        finally
        {
            dispatchingCpu = false;
        }
    }

    // turn の手番のときにカメラを向ける側（CPU と対戦なら、いつも人の側）
    // （合戦将棋型は盤を回さない：いつも先手の側から見る）
    PlayerType CameraSideFor(PlayerType turn)
    {
        if (IsRealtime) return PlayerType.Player1;
        return cpuSide.HasValue ? BoardZones.Opponent(cpuSide.Value) : turn;
    }

    // 対局の開始時：CPU と対戦なら CpuPlayer を足す
    void SetupCpu()
    {
        if (IsTutorial)
        {
            SetupTutorial(); // チュートリアル：後手の席は、課題の台本か練習相手の CPU・ボス（GameSystem.Tutorial.cs）
            return;
        }
        if (IsShogiBoss)
        {
            SetupShogiBossCpu(); // 棋士戦：後手の席は棋士の CPU（GameSystem.ShogiBoss.cs）
            return;
        }
        if (!MatchSetup.IsVsCpu) return;
        if (IsRaid) return; // 討伐任務（棋譜の再生など）：CPU は使わない（後手の席はボス）
        if (IsOnlineMatch)
        {
            Debug.LogWarning("オンライン対戦では CPU と対戦できないので、2人で対戦として始めます");
            return;
        }
        cpuSide = MatchSetup.CpuSide;
        Cpu = gameObject.AddComponent<CpuPlayer>();
        Cpu.Init(this, cpuSide.Value, MatchSetup.CpuLevel);
        CpuOpponentDef opponent = MatchSetup.CpuOpponent; // 展示の対戦相手の定義（考える時間。なければ既定のまま）
        if (opponent != null) opponent.ApplyTo(Cpu);
        Debug.Log($"CPU と対戦（{Policy.Ruleset.Name}）：あなたは{(MatchSetup.HumanSide == PlayerType.Player1 ? "先手" : "後手")}、CPU は {CpuLevels.Label(MatchSetup.CpuLevel)}");
    }

    // 合戦将棋型：CPU の席に VersusCpuController を付ける（対局の始め・棋譜の再生が終わったとき）。人の席には味方の CPU も付ける
    void AttachRealtimeCpu()
    {
        AttachAllyCpus();
        if (!IsRealtime || !cpuSide.HasValue || Cpu == null) return;
        if (realtimeCpu == null) realtimeCpu = NewVersusCpu(Cpu.Level);
        else realtimeCpu.Reset();
        SetSeatController(cpuSide.Value, realtimeCpu);
        Debug.Log($"[CPU] {Policy.Ruleset.Name}：{(cpuSide.Value == PlayerType.Player1 ? "先手" : "後手")}の席を CPU（{CpuLevels.Label(Cpu.Level)}）が動かす" +
                  $"（王将・魔法・錬成は {MatchPolicy.TicksToSec(Policy.CpuIntervalTicks(Cpu.Level)):0.0} 秒ごと・ほかの駒は {AllyIntervalText(Cpu.Level)}）");
    }

    // CPU の席の Controller を作る：王将の側は Cpu、ほかの駒は味方の CPU と同じ考え方の CpuPlayer（allyBrains の CPU の席の分）
    VersusCpuController NewVersusCpu(int level)
    {
        PlayerType side = cpuSide.Value;
        System.Predicate<MatchAction> filter = Cpu.ActionFilter; // チュートリアルの練習相手は、魔法・錬成を使わない
        Cpu.ActionFilter = a => !IsPieceAction(a) && (filter == null || filter(a));
        Cpu.IsKingSide = true;
        CpuPlayer brain = AllyBrainOf(side, level);
        return new VersusCpuController(new RealtimeCpuPacer(level, Cpu), new AllyPiecePacer(brain));
    }

    // 席 side の王将以外の駒を考える CpuPlayer（なければ作る）
    CpuPlayer AllyBrainOf(PlayerType side, int level)
    {
        int i = (int)side;
        if (allyBrains[i] == null)
        {
            CpuPlayer brain = gameObject.AddComponent<CpuPlayer>();
            brain.IsAlly = true;
            brain.ActionFilter = IsAllyAction;
            allyBrains[i] = brain;
            brain.Init(this, side, level);
        }
        return allyBrains[i];
    }

    // 盤上の王将以外の駒の行動か、持ち駒を打つ行動か（席の「ほかの駒」の分）
    public bool IsPieceAction(MatchAction a) => MatchPolicy.IsAllyActionUnderKingOnly(a, ActorPieceType(a));

    // ------------------------------------------------------------
    //  味方の CPU（王将だけ操作）
    // ------------------------------------------------------------

    private readonly IAllyCpuPacer[] allyCpus = new IAllyCpuPacer[2]; // [先手, 後手]（人の席だけ。なければ null）
    private readonly CpuPlayer[] allyBrains = new CpuPlayer[2];

    // 人が動かせるのは王将だけで、王将以外の駒は味方の CPU が動かす対局か（合戦将棋型。討伐任務も通常対局も）
    public bool UsesAllyCpu => IsRealtime && Policy.PlayersControlKingOnly;

    // 席 owner の味方の CPU（なければ null。HUD の「考え中」の表示用）
    public CpuPlayer AllyCpuOf(PlayerType owner) => allyCpus[(int)owner] != null ? allyBrains[(int)owner] : null;

    // 人の席に味方の CPU を付ける（対局の始め・棋譜の再生が終わったとき。付け直すときは考えている途中をやめて間隔を数え直す）
    void AttachAllyCpus()
    {
        if (!UsesAllyCpu) return;
        // CPU と対戦：相手の CPU と同じ強さ（同じ間隔）で王将以外の駒を動かす ／ 2人で対戦：戦闘型の既定の強さ
        int level = CpuLevels.Clamp(IsTutorial && !IsRaid ? TutorialAllyLevel : HasCpu ? MatchSetup.CpuLevel : Policy.Ruleset.AllyCpuLevel);
        foreach (PlayerType side in BothSides)
        {
            int i = (int)side;
            if (IsCpuSide(side) || !Policy.IsPlayerSeat(side))
            {
                allyCpus[i] = null; // CPU の席は VersusCpuController が駒も動かす。討伐任務の後手の席はボス
                continue;
            }
            AllyBrainOf(side, level);
            if (allyCpus[i] != null) allyCpus[i].Reset();
            else if (Policy.AllyPieceIntervalTicks > 0) allyCpus[i] = new AllyPiecePacer(allyBrains[i]);
            else allyCpus[i] = new RealtimeCpuPacer(level, allyBrains[i]);
        }
        Debug.Log($"[味方CPU] {Policy.Ruleset.Name}：人が動かすのは王将だけ。王将以外の駒は味方の CPU（{CpuLevels.Label(level)}）が {AllyIntervalText(level)}に動かす");
    }

    // 味方の CPU（Lv level）が駒を動かす間隔の表示（「同時に 5 枚まで・4.0 秒ごと」／「1.5 秒ごと」）
    public string AllyIntervalText(int level)
    {
        int perPiece = Policy.AllyPieceIntervalTicks;
        if (perPiece <= 0) return $"{MatchPolicy.TicksToSec(Policy.CpuIntervalTicks(level)):0.0} 秒ごと";
        string count = Policy.AllyPieceActiveMax > 0 ? $"同時に {Policy.AllyPieceActiveMax} 枚まで・" : "1 枚ずつ ";
        return $"{count}{MatchPolicy.TicksToSec(perPiece):0.0} 秒ごと";
    }

    // 味方の駒 key（CollectAllyPieces の駒）から倒す相手（ボス。通常対局は相手の王将）までの距離（8 方向に何マスか）。
    // 同時に動く駒を選ぶのに使う（近い駒が先）。狙撃手は離れたまま攻撃でき、持ち駒はどこにでも打てるので 0
    public int AllyDistanceToTarget(object key)
    {
        GamePiece p = key as GamePiece;
        if (p == null || PieceRules.IsSniper(p.type)) return 0;
        if (Boss != null) return Boss.DistanceTo(p.X, p.Y);
        GamePiece king = DirectKingOf(BoardZones.Opponent(p.player));
        return king != null ? Mathf.Max(Mathf.Abs(king.X - p.X), Mathf.Abs(king.Y - p.Y)) : 0;
    }

    // 味方の CPU が動かす駒（席 owner の、王将以外の盤上の駒。盤のマスの順）を res に入れる。
    // 持ち駒を打つ手があれば（錬成した駒を置けずに残ったとき。要塞では打たない）、最後に AllyPiecePacer.HandKey を足す
    public void CollectAllyPieces(PlayerType owner, List<object> res)
    {
        res.Clear();
        if (gameBoard == null) return;
        GamePiece[] board = gameBoard.GetBoardData();
        for (int i = 0; i < board.Length; i++)
        {
            GamePiece p = board[i];
            if (p == null || p.player != owner || p.type == PieceType.King) continue;
            if (GameHelper.CalcPanelNum(p.X, p.Y) != i) continue; // 巨人は中央のマスで 1 回だけ
            res.Add(p);
        }
        if (IsFortress) return;
        Player player = PlayerOf(owner);
        if (player == null) return;
        foreach (KeyValuePair<PieceType, int> h in player.Hand)
        {
            if (h.Value <= 0) continue;
            res.Add(AllyPiecePacer.HandKey);
            return;
        }
    }

    // ctrl が今動いている味方の CPU か（席が Controller に任されている間は動かない）
    bool IsActiveAllyCpu(IRealtimeSeatController ctrl)
    {
        if (ctrl == null) return false;
        for (int i = 0; i < allyCpus.Length; i++)
        {
            if (allyCpus[i] == ctrl && seatControllers[i] == null) return true;
        }
        return false;
    }

    // 行動する盤上の駒（action.from）の種類（なければ null）
    PieceType? ActorPieceType(MatchAction a)
    {
        if (a == null || gameBoard == null || !a.from.IsOnBoard) return null;
        GamePiece p = gameBoard.GetPieceAt(a.from.x, a.from.y);
        return p != null ? p.type : (PieceType?)null;
    }

    // 味方の CPU が行う行動か（王将以外の駒の移動・狙撃と、持ち駒を打つ。必殺技は使わない）
    // 要塞では味方の CPU は持ち駒を打たない（歩はスイッチに使うので、置く場所はプレイヤーが決める）
    bool IsAllyAction(MatchAction a) => MatchPolicy.IsAllyActionUnderKingOnly(a, ActorPieceType(a)) && !(IsFortress && a.type == MatchActionType.Drop);

    // 席 owner の人の入力から出してよい行動か（王将だけ操作のとき：王将の行動・魔法・錬成・停止世界の解除だけ。討伐任務は錬成した駒を置く（打つ）のも）
    bool IsHumanAllowedAction(MatchAction a, PlayerType owner)
    {
        if (!UsesAllyCpu || seatControllers[(int)owner] != null) return true;
        return MatchPolicy.IsHumanActionUnderKingOnly(a, ActorPieceType(a), Policy.PlayerPlacesForgedPieces);
    }

    // 王将だけ操作の停止世界の間に、a ができないか（王将の行動・魔法・錬成・解除だけできる。討伐任務は打つのも。BoardSimulator.IsBlockedInKingOnlyTimeStop と同じ）
    bool IsBlockedInKingOnlyTimeStop(MatchAction a)
    {
        if (timeStop == null || !UsesAllyCpu) return false;
        return !MatchPolicy.IsHumanActionUnderKingOnly(a, ActorPieceType(a), Policy.PlayerPlacesForgedPieces);
    }

    // 人の席で、盤上の駒 piece を人が選べないか（王将だけ操作のときの王将以外の駒）
    bool IsAllyControlledPiece(GamePiece piece) => UsesAllyCpu && piece != null && piece.type != PieceType.King;
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 討伐任務の棋士戦（本将棋型のボス。GameModes.ShogiRaid・BossDef.IsShogiBoss）。GameSystem の続き（partial）。
//
//  ・戦闘型は本将棋型（手番制）。ルールはふつうの将棋（本将棋型）と同じで、勝ち負けも詰み・王将を取る・千日手
//  ・後手の席は盤上の 3×3 のボスではなく、ふつうの将棋の席。棋士の CPU（CpuPlayer ＋ Cpu/KishiSearch.cs）が本将棋の初期配置の駒で、
//    移動と打つだけ（魔法・錬成・必殺技・狙撃は使わない）のふつうの将棋を指す。棋士戦は駒の必殺技そのものがない
//    （移動回数でオーラ・「必殺技 解放！」も出ない。GameSystem.Special.cs の SpecialMoveOf）
//  ・CPU（棋士）の手番の間は、人のカーソルも動かない（CanSeatOperate）。盤はいつもプレイヤーの側から見る（CameraSideFor・IsCursorFlipped）
//  ・先手（プレイヤー）は王将 1 枚だけ（5九）。錬成できず（レシピがない・ForgeBlockReason）、取った駒は持ち駒にならない（AddPieceToHand）。
//    魔法スキルは討伐任務で使えるものを編成して使える（超常魔法は最初から解放済み）。手番の始めのエナジーは多め（GameModeDef.PlayerTurnEnergy）
//  ・魔法スキルのチュートリアルを兼ねる：対局の始めに説明を出し、対局中も場面に合わせて短い助言を出す（KishiTutorialView）
//  ・結果は討伐任務の結果（GameResult.Raid）として結果画面へ渡す（勝てば討伐成功・負け／引き分けは討伐失敗）。
//    順位はターン数で決め、実際にかかった時間（CountShogiPlayTime）は参考に残す
public partial class GameSystem
{
    private BossDef shogiBoss;   // 棋士戦のボス（棋士戦でなければ null）
    private RaidFormation shogiFormation; // 棋士戦の編成（王将 1 枚と、NORMAL で錬成するときの錬成駒。棋譜に残す）

    // 棋士戦の対局か
    public bool IsShogiBoss => shogiBoss != null && match != null && match.Policy.IsShogiBoss;
    // 棋士戦のボスの定義（棋士戦でなければ null）
    public BossDef ShogiBossDefinition => IsShogiBoss ? shogiBoss : null;

    // 棋士戦の準備：本将棋の初期配置から、先手は王将だけを残して並べる。後手（棋士）は魔法を持たない。
    // 錬成できる駒は編成の錬成駒だけ（NORMAL で展示の設定が許したとき。MatchSetup.KishiFormation。なければ錬成の一覧も空）
    void SetupShogiBoss(BossDef def, RaidFormation formation)
    {
        shogiBoss = def;
        shogiFormation = formation != null ? formation.Clone() : RaidRules.SoloKingFormation();
        List<PieceSpawnData> layout = gameBoard.CreateLayout().FindAll(p => p.player == PlayerType.Player2 || p.type == PieceType.King);
        gameBoard.UseLayout(layout);
        raidRecipes = BuildRaidRecipes(shogiFormation);
        if (player2 != null) player2.SetSkillDeck(EmptyDeck("Kishi Seat Deck"));
        match.UnlockTranscendentFromStart(PlayerType.Player1);
        StartCoroutine(CountShogiPlayTime());

        // 錬成・魔法はほかのボスと同じメニュー（Y で錬成・X で魔法 → LB・RB で選んで A。GameSystem.DirectKing.cs）。王将はカーソルで動かす（本将棋型のまま）
        sharedSeat = new InputSeat(null, SeatKeys.ShogiRaid);
        sceneCursor.Bind(this, sharedSeat);
        seat = sharedSeat;

        // 棋士戦のチュートリアルでは、説明は TutorialDirector が出す（重ならないように、対局中の助言は付けない）
        if (!IsReplaying && !IsTutorial && FindAnyObjectByType<KishiTutorialView>() == null) gameObject.AddComponent<KishiTutorialView>().Bind(this, def);
        Debug.Log($"討伐任務（棋士戦）：{def.Name}。プレイヤーは王将 1 枚と魔法だけ（錬成なし・取った駒は持ち駒にならない）。" +
                  $"手番の始めのエナジー +{Policy.TurnEnergy(PlayerType.Player1)}");
    }

    // 棋士の CPU を後手の席に付ける（対局の始め。棋譜の再生中は CanCpuAct が止める）
    void SetupShogiBossCpu()
    {
        if (IsOnlineMatch) return;
        cpuSide = PlayerType.Player2;
        Cpu = gameObject.AddComponent<CpuPlayer>();
        Cpu.Init(this, PlayerType.Player2, CpuLevels.Max);
        Cpu.UseKishiEngine(shogiBoss, Policy.KishiLevel);
        Debug.Log($"[CPU] {shogiBoss.Name}（{KishiLevels.Label(Policy.KishiLevel)}）：ふつうの将棋だけを指す（1 手 {Cpu.TimeLimitMs / 1000.0:0.0} 秒まで考える）");
    }

    // ------------------------------------------------------------
    //  EX-HARD の援軍（GameModeDef.KishiReinforceEvery。決まりは BoardSimulator.Kishi.cs と同じものを使う）。
    //  画面に出す言葉は「持ち駒」（2026-12-26。コードの中では、ふつうの持ち駒と区別するため援軍のまま）
    // ------------------------------------------------------------

    private PieceType? reinforcePiece; // 棋士がこの手番に打つ援軍の駒（なければ null）

    // 棋士がこの手番に打つ援軍の駒（なければ null）
    public PieceType? PendingReinforcement => reinforcePiece;

    // 次の援軍までのターン数（援軍がないモードなら -1。棋士戦の EX-HARD だけ）
    public int TurnsUntilReinforcement => IsShogiBoss && match != null ? BoardSimulator.TurnsUntilReinforce(Policy.Mode, match.Turn.TurnNumber) : -1;

    // 手番の始め（OnTurnStarted）：援軍の手番なら、駒を 1 枚持ち駒に足し、それを打つまで手番が続く（打ったあとに、ふだんの 1 手）
    void GrantKishiReinforcement(PlayerType side)
    {
        reinforcePiece = null;
        if (IsTutorial && !TutorialCpuEnabled) return; // 自由練習で棋士を止めている間は出さない（打つまで手番が続く決まりなので、進まなくなる）
        if (!IsShogiBoss || !BoardSimulator.IsReinforceTurn(Policy.Mode, side, match.Turn.TurnNumber)) return;
        PieceType? type = BoardSimulator.PickReinforcement(CaptureSnapshot(false), match.Rng);
        if (!type.HasValue)
        {
            Debug.Log("棋士の援軍：打てるマスがないので、今回はなし");
            return;
        }
        GiveHandPiece(side, type.Value);
        reinforcePiece = type.Value;
        hasExtraTurn = true; // 援軍を打ったあとも手番が続く（2回行動と同じ）
        turnNotice = $"棋士の持ち駒！ {PieceNames.Full(type.Value)}を打ってくる";
        Debug.Log($"[棋士] 援軍：{PieceNames.Full(type.Value)}（第{match.Turn.TurnNumber}ターン）");
        if (basicMoveFx != null) basicMoveFx.Reinforcement($"棋士の持ち駒：{PieceNames.Full(type.Value)}");
    }

    // 援軍を打つ前に me ができない行動の理由（できるなら null）
    string ReinforceBlockReason(PlayerType me, MatchAction a)
    {
        if (!reinforcePiece.HasValue || me != BoardSimulator.ReinforceSide) return null;
        return BoardSimulator.ReinforceBlockReason(CaptureSnapshot(false), me, a);
    }

    // 援軍を打つ手（LegalActions。援軍を打つ前は、これだけ）
    void AddReinforceDrops(List<MatchAction> res)
    {
        BoardSnapshot s = CaptureSnapshot(false);
        PieceType type = reinforcePiece.Value;
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (BoardSimulator.CanReinforceDropTo(s, type, x, y)) res.Add(MatchAction.Drop(type, new Vector2Int(x, y)));
            }
        }
    }

    // 行動を実行した（ExecutePlan）：援軍を打ったら、援軍はおしまい
    void OnReinforceAction(ActionPlan plan)
    {
        if (!reinforcePiece.HasValue || plan.Owner != BoardSimulator.ReinforceSide || plan.Action.type != MatchActionType.Drop) return;
        reinforcePiece = null;
        turnNotice = "";
    }

    // 棋士戦の王手の見出し（画面中央。side が王手されている）。プレイヤーが王手されたら「相手の王手！」、棋士に王手をかけたら「王手をかけた！」。
    // 棋士戦でなければ null（いつもの「王手！」＋「でも駒は自由に動かせる！」。プレイヤーは王将 1 枚なので、その説明は出さない）
    string ShogiCheckHeadline(PlayerType side)
    {
        if (!IsShogiBoss) return null;
        return side == PlayerType.Player1 ? "相手の王手！" : "王手をかけた！";
    }

    // 王手されている王将の上の札（RuleHintView）
    public string CheckLabelText(PlayerType side) => ShogiCheckHeadline(side) ?? "王手中でも\n自由に動かせる！";

    private float shogiPlaySec; // 棋士戦にかかった実時間（秒）

    // 棋士戦の実時間を数える（棋士が考えている間・演出の間も含む）。対局開始の演出の間と、一時停止中・説明・ルール・棋譜メニューを開いている間は止める
    IEnumerator CountShogiPlayTime()
    {
        while (currentState != GameState.GameOver)
        {
            yield return null;
            if (IsInTurn && !isShowingOpening && !userPaused && !RulesOverlayView.IsBlockingInput && !KifuMenuView.IsBlockingInput && !KishiTutorialView.IsBlockingInput)
                shogiPlaySec += Time.unscaledDeltaTime;
        }
    }

    // 結果画面へ渡す棋士戦の結果（勝てば討伐成功。負け・引き分けは討伐失敗）
    RaidResultInfo ShogiBossResult()
    {
        bool cleared = !isDraw && winner == PlayerType.Player1;
        string reason;
        if (cleared) reason = $"{shogiBoss.Name}の王将を討ち取った";
        else if (isDraw) reason = "千日手で引き分け";
        else reason = IsKingAlive(PlayerType.Player1) ? "詰まされた" : "王将を取られた";
        return new RaidResultInfo
        {
            BossId = shogiBoss.Id,
            BossName = shogiBoss.Name,
            Outcome = cleared ? RaidOutcome.Cleared : RaidOutcome.KingLost,
            Shogi = true,
            Turns = match != null ? match.Turn.TurnNumber : 0,
            TimeTicks = Mathf.RoundToInt(shogiPlaySec * 1000f / MatchConfig.TickMs),
            Reason = reason,
            Level = Policy.KishiLevel,
        };
    }
}

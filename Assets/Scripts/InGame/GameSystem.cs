using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

// ターン管理やゲームの準備を行う
public partial class GameSystem : MonoBehaviour
{
    private GameState currentState;
    private PlayerType winner; // 勝者のプレイヤータイプを保存する変数
    private bool isDraw = false; // 千日手などによる引き分け
    private bool isResultLoading = false; // 結果画面への遷移を開始したか
    private GameBoard gameBoard;
    private GameCamera gameCamera;
    private GameCursor sceneCursor; // シーンに置かれたカーソル（本将棋型の共通の席・合戦将棋型の先手の席）

    // 操作する席（InputSeat.cs）。選択の状態（選んでいる駒・持ち駒・成りの確認・対象選択など）は席ごとに持つ。
    // 本将棋型は共通の席 1 つ、合戦将棋型は先手・後手の席 2 つ（GameSystem.Realtime.cs が切り替える）
    private InputSeat sharedSeat = new InputSeat(null, SeatKeys.ShogiRaid); // 棋士戦も通常対局も、錬成・魔法は討伐任務のメニュー（GameSystem.DirectKing.cs）
    private InputSeat seat;
    InputSeat Seat => seat ?? sharedSeat;
    private GameCursor gameCursor => Seat.Cursor != null ? Seat.Cursor : sceneCursor;
    private GamePiece selectedPiece { get => Seat.SelectedPiece; set => Seat.SelectedPiece = value; } // 現在選択されている駒
    public GameSceneManager sceneManager;
    [SerializeField] private GameController gameController;
    [SerializeField] private PieceMoveAnimator moveAnimator; // 未設定ならシーンから探す（無ければ自動で作る）

    [Header("Players")]
    [SerializeField] private Player player1;
    [SerializeField] private Player player2;

    public Player CurrentPlayer => IsPlayer1Turn() ? player1 : player2;

    // 新しいルールの状態（ターン数・エナジー・倒された初期配置の駒）。MonoBehaviour から切り離したプレーンなクラス
    private MatchState match;
    public MatchState Match => match;

    // 後手の手番が終わったとき（1ターンの終わり）。引数は終わったターン数。手番交代の前に呼ばれる
    public event System.Action<int> RoundEnded;

    // 手番の始まりに出すお知らせ（敵陣への打ち込み解禁など）
    private string turnNotice = "";

    // 持ち駒打つ系の状態変数
    private bool isSelectingHand { get => Seat.IsSelectingHand; set => Seat.IsSelectingHand = value; } // 持ち駒の種類を選択中か
    private bool isDroppingHand { get => Seat.IsDroppingHand; set => Seat.IsDroppingHand = value; }   // 持ち駒を打つ位置を選択中か
    private PieceType selectedHandType { get => Seat.SelectedHandType; set => Seat.SelectedHandType = value; } // 選択した持ち駒の種類
    private List<PieceType> availableHandTypes => Seat.AvailableHandTypes; // 現在のプレイヤーが持っている駒のリスト
    private int selectedHandIndex { get => Seat.SelectedHandIndex; set => Seat.SelectedHandIndex = value; } // 選択中のインデックス

    public bool IsSelectingHand => isSelectingHand;

    [Header("Promotion UI Reference")]
    [SerializeField] private GameObject promoteConfirmPanel; // 成り確認ダイアログパネル
    private bool isWaitingForPromoteChoice { get => Seat.IsWaitingForPromoteChoice; set => Seat.IsWaitingForPromoteChoice = value; }
    private int pendingFromX { get => Seat.PendingFromX; set => Seat.PendingFromX = value; }
    private int pendingFromY { get => Seat.PendingFromY; set => Seat.PendingFromY = value; }
    private int pendingToX { get => Seat.PendingToX; set => Seat.PendingToX = value; }
    private int pendingToY { get => Seat.PendingToY; set => Seat.PendingToY = value; }

    public bool IsWaitingForPromoteChoice => isWaitingForPromoteChoice;

    [Header("Visual & Interaction Constraints Settings")]
    [SerializeField] private GameObject darkOverlay; // 画面を暗くする半透明パネル
    [SerializeField] private RectTransform promoteYesButtonRect; // 成る(Yes)ボタン
    [SerializeField] private RectTransform promoteNoButtonRect;  // 成らない(No)ボタン
    private bool promoteChoice { get => Seat.PromoteChoice; set => Seat.PromoteChoice = value; }

    private List<Vector2Int> currentMovablePositions => Seat.MovablePositions;
    public List<Vector2Int> CurrentMovablePositions => currentMovablePositions;
    public bool IsDroppingHand => isDroppingHand;
    public GamePiece SelectedPiece => selectedPiece;

    // ルールエンジン用のルールリスト
    private List<IGameRule> gameRules = new List<IGameRule>();

    // 王手の状態（王将が1枚のときのみ発生）
    private bool isActivePlayerInCheck = false;

    // 展示向けの盤上の表示（王手の印・対象選択の札。RuleHintView）が読む：今の手番の側が王手されているか
    public bool ActivePlayerInCheck => IsInTurn && isActivePlayerInCheck;
    // 手番のプレイヤー（手番中のみ意味がある。合戦将棋型の操作中の席は FocusSide）
    public PlayerType ActiveSide => IsPlayer1Turn() ? PlayerType.Player1 : PlayerType.Player2;
    private RuleHintView ruleHints;

    // 千日手判定用の局面の記録（Match/RepetitionTracker.cs）
    private readonly RepetitionTracker repetition = new RepetitionTracker();

    // 先手・後手の順（foreach のたびに new[] { Player1, Player2 } を作らないためのもの。順序を変えないこと）
    private static readonly PlayerType[] BothSides = { PlayerType.Player1, PlayerType.Player2 };

    // ------------------------------------------------------------
    //  駒錬成・火薬・狙撃手（処理は GameSystem.Forge.cs・GameSystem.Snipe.cs）
    // ------------------------------------------------------------
    [Header("Forge")]
    [SerializeField] private ForgeRecipeBook forgeRecipeBook; // 未設定なら Resources/ForgeRecipeBook を読む

    // ------------------------------------------------------------
    //  必殺技（処理は GameSystem.Special.cs）
    // ------------------------------------------------------------
    [Header("Special Moves")]
    [SerializeField] private SpecialMoveBook specialMoveBook; // 未設定なら Resources/SpecialMoveBook を読む

    // 魔法スキルの演出（GameSystem.Magic.cs のほか、巨人の跳ね返り・自動行動などでも使う）
    private MagicFx magicFx;
    // 取り・打つ・成り・王手の演出
    private BasicMoveFx basicMoveFx;

    // 行動の演出を見せている間（手番の交代待ち）は操作できない
    private bool isResolvingAction = false;
    private float pendingActionFxTime = 0f; // この行動の演出があと何秒かかるか（爆発・狙撃で増える）
    public bool IsResolvingAction => IsBusy;

    // 演出の途中（対局開始の演出・行動の演出・超常魔法の解放の演出）で、操作を受け付けないか。
    // 合戦将棋型は行動の演出を待たない（MatchPolicy.AwaitsEffects）ので、対局開始の演出のほかは、演出中でも操作できる
    // （討伐任務の王将の移動だけは、対局開始の演出の間もできる。IsOpeningKingMove）
    bool IsBusy => isShowingOpening || ((isResolvingAction || isShowingUnlock) && (match == null || match.Policy.AwaitsEffects));

    // スキルボタン（処理は GameSystem.Magic.cs）
    [Header("Shared UI References")]
    [SerializeField] private SkillButtonUI[] skillSlotUIs; // 要素数5の共通UIスロット

    public bool IsInTurn => currentState == GameState.Player1Turn || currentState == GameState.Player2Turn;

    // ------------------------------------------------------------
    //  画面上部の表示（シーンの HandUIManager：案内文・ターン数・持ち駒のパネル）。
    //  HandUIManager がシーンに無いときは何もしない（null チェックはここでまとめて行う）
    // ------------------------------------------------------------
    static HandUIManager Hud => HandUIManager.Instance;

    // 案内文を出す
    static void ShowStatus(string text)
    {
        if (Hud != null) Hud.SetStatusText(text);
    }

    // 案内文を、操作していないときのもの（王手・お知らせ・時間停止中の説明。IdleStatusText）に戻す
    void ShowIdleStatus()
    {
        if (Hud != null) Hud.SetStatusText(IdleStatusText);
    }

    // 「第Nターン（第M手）」・経過時間の表示
    static void ShowTurnInfo(string label)
    {
        if (Hud != null) Hud.SetTurnInfo(label);
    }

    // 持ち駒を選ぶパネルを出す・隠す
    static void ShowHandPanel()
    {
        if (Hud != null) Hud.ShowPanel();
    }

    static void HideHandPanel()
    {
        if (Hud != null) Hud.HidePanel();
    }

    // DOTween の同時に動かせる Tween・Sequence の数（既定は 200・50）。演出が重なって足りなくなると、対局中に配列を広げる処理と
    // 「Max Tweens reached」の警告が走るので、最初のシーンを読む前に広げておく（REFACTORING_PLAN A-5）。
    // 目安：マスの崩落 1 マスで Sequence 1・Tween 6〜8、駒の爆散・カットインなどが重なると Tween 200 を超えうるので、その倍あまり。
    // DOTweenSettings.asset は触らずコードで設定する。Init は最初の Tween で自動で行うものと同じ（設定ファイルを読む）
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ConfigureTweenCapacity()
    {
        DG.Tweening.DOTween.Init();
        DG.Tweening.DOTween.SetTweensCapacity(500, 125);
    }

    // 対局の開始時に演出の画像を先に作っておく（初めて使ったときの処理落ちを防ぐ。MagicSprites.Prewarm。2 局目からは何もしない）
    static void PrewarmEffectSprites(BossDef raidBoss)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        var watch = System.Diagnostics.Stopwatch.StartNew();
#endif
        MagicSprites.Prewarm(raidBoss != null ? raidBoss.Id : null);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Debug.Log($"演出の画像の事前準備: {watch.ElapsedMilliseconds} ms");
#endif
    }

    // シーンを離れる：partial ごとの後片付け
    void OnDestroy()
    {
        OnDestroyRealtime(); // 合戦将棋型の案内文の読み替えを戻す（GameSystem.Realtime.cs）
        OnDestroyKifu();     // 棋譜の再生の速さを戻す（GameSystem.Kifu.cs）
        OnDestroyKingFall();  // 決着のスローモーションの途中なら、時間の速さを戻す（GameSystem.KingFall.cs）
        OnDestroyRaidClear(); // 討伐成功のスローモーションの途中なら、時間の速さを戻す（GameSystem.Boss.cs）
    }

    void Start()
    {
        currentState = GameState.Preparation;
        GameResult.Winner = null;
        GameResult.IsDraw = false;
        GameResult.Raid = null;

        gameBoard = Object.FindObjectsByType<GameBoard>(FindObjectsSortMode.None)[0];
        gameCamera = Object.FindObjectsByType<GameCamera>(FindObjectsSortMode.None)[0];
        //遷移画面の管理
        sceneManager = FindAnyObjectByType<GameSceneManager>();

        sceneCursor = Object.FindObjectsByType<GameCursor>(FindObjectsSortMode.None)[0];
        sceneCursor.Bind(this, sharedSeat);
        seat = sharedSeat;

        if (moveAnimator == null) moveAnimator = FindAnyObjectByType<PieceMoveAnimator>();
        if (moveAnimator == null) moveAnimator = new GameObject("PieceMoveAnimator").AddComponent<PieceMoveAnimator>();

        // 毎フレームの演出（シーンに置かれていなければ自動で追加する）
        if (FindAnyObjectByType<GameTickEffects>() == null)
        {
            gameObject.AddComponent<GameTickEffects>();
        }

        // マスの状態（破壊・炎上・落とし穴）の見た目と、動作確認用のデバッグキー（シーンに置かれていなければ自動で追加する）
        if (FindAnyObjectByType<BoardCellView>() == null)
        {
            gameObject.AddComponent<BoardCellView>();
        }
        if (FindAnyObjectByType<CellDebugTool>() == null)
        {
            gameObject.AddComponent<CellDebugTool>();
        }
        // 行動の合法手を確かめるデバッグキー（L。エディタと Development Build のみ）
        if (FindAnyObjectByType<ActionDebugTool>() == null)
        {
            gameObject.AddComponent<ActionDebugTool>();
        }

        // 駒錬成のレシピと、爆発・狙撃の演出（シーンに置かれていなければ自動で追加する）。錬成・狙撃のボタン（ForgePanelView）はシーンに置いてある
        if (ForgeRecipes.Count == 0) Debug.LogWarning("駒錬成のレシピ（Resources/ForgeRecipeBook）が見つかりません");
        if (FindAnyObjectByType<NewPieceFx>() == null)
        {
            gameObject.AddComponent<NewPieceFx>();
        }
        // 取り・打つ・成り・王手の演出
        basicMoveFx = FindAnyObjectByType<BasicMoveFx>();
        if (basicMoveFx == null) basicMoveFx = gameObject.AddComponent<BasicMoveFx>();

        // 必殺技の演出（シーンに置かれていなければ自動で追加する）。カットインは CutInEffect.Instance が自動で作る
        specialFx = FindAnyObjectByType<SpecialMoveFx>();
        if (specialFx == null) specialFx = gameObject.AddComponent<SpecialMoveFx>();
        if (SpecialMoves == null) Debug.LogWarning("必殺技の一覧が読めません");

        // 魔法スキルの演出（シーンに置かれていなければ自動で追加する）と範囲の表示（シーンに置いてある）
        magicFx = FindAnyObjectByType<MagicFx>();
        if (magicFx == null) magicFx = gameObject.AddComponent<MagicFx>();
        skillAreaView = FindAnyObjectByType<SkillAreaView>();
        if (skillAreaView == null) Debug.LogWarning("範囲の表示（SkillAreaView）がシーンにありません");
        // 独自ルールの盤上の表示（王手でも動かせる・対象選択の札。見せるだけ）
        ruleHints = RuleHintView.Ensure(gameBoard);
        if (ruleHints != null) ruleHints.Bind(this);

        // 次の表示はシーン（Board）に置いてある：陣地の色分け（GameBoard の子の BoardZones）・錬成と狙撃のボタン（ForgePanelView）・
        // 超常魔法の解放条件（TranscendentStatusView）・世界の終わりの「進行中」（WorldEndView）・
        // 時間停止の残り回数と「解除」ボタン（TimeStopView）・棋譜メニュー（KifuMenuView）・合戦将棋型の HUD（RealtimeHudView）・ボスのパネル（BossView）・
        // ルール説明のオーバーレイ（RulesOverlayView。プレハブ RulesOverlay）
        if (FindAnyObjectByType<RulesOverlayView>() == null) Debug.LogWarning("ルール説明（プレハブ RulesOverlay）がシーンにありません");

        // 対局の状態（ターン数・エナジー）
        // 乱数のシードは対局ごとに決める（棋譜に残す。棋譜の再生では、その値を使う。局面の読み込みは乱数の状態ごと戻す。GameSystem.Kifu.cs。
        // MatchSetup.Seed があればそれを使う）
        uint seed = BeginKifuMatch();
        // 戦闘型（本将棋型・合戦将棋型）は編成画面で選んだもの（MatchSetup。CPU と対戦も）。
        // オンライン対戦は本将棋型だけ（合戦将棋型は通信に乗せていない）。棋譜の再生は棋譜の戦闘型（GameSystem.Kifu.cs）
        BattleRuleset ruleset = IsOnlineMatch ? BattleRulesets.Honshogi : IsReplaying ? ReplayRuleset : MatchSetup.Ruleset;
        // モード（基本対戦・討伐任務）。討伐任務ならボスと編成（棋譜の再生なら棋譜のもの）。戦闘型はボスの定義のもの（合戦将棋型。GameSystem.Boss.cs）
        BossDef raidBoss;
        RaidFormation raidFormation;
        GameModeDef mode = DecideStartMode(out raidBoss, out raidFormation);
        if (raidBoss != null) ruleset = BattleRulesets.ById(raidBoss.RulesetId) ?? BattleRulesets.Kassen;
        PrewarmEffectSprites(raidBoss != null && !raidBoss.IsShogiBoss ? raidBoss : null); // 棋士戦は盤上のボスがいない
        int energyMax = IsReplaying && replay.Kifu.EnergyUncapped ? 0 : MatchConfig.EnergyMax; // 版 4 までの棋譜は、上限なしで再生する
        match = new MatchState(MatchConfig.FirstPlayer, seed, ruleset, mode, energyMax);
        match.Policy.MoveEnergy = IsReplaying ? replay.Kifu.MoveEnergy : 0; // 版 6 までの討伐任務の棋譜は、移動ごとの +2 ありで再生する
        match.Policy.OldCaptureEnergy = IsReplaying && replay.Kifu.OldCaptureEnergy; // 版 5 まで
        match.Policy.UnbreakableWalls = IsReplaying && replay.Kifu.UnbreakableWalls; // 版 7 まで：壁は攻撃では壊れない
        match.Policy.DashHitsLandingOnly = IsReplaying && replay.Kifu.DashHitsLandingOnly; // 版 8 まで：飛竜の突進は行き先だけに当たる
        match.Policy.SkyActsAsGround = IsReplaying && replay.Kifu.SkyActsAsGround; // 版 9 まで：空のマスも炎上し、隕石が激突する
        match.Policy.OldBossTelegraph = IsReplaying && replay.Kifu.OldBossTelegraph; // 版 10 まで：ボスの攻撃の予告が長い
        match.Policy.OldBossAim = IsReplaying && replay.Kifu.OldBossAim; // 版 11 まで：ボスの攻撃は駒を見ずに行き先・範囲を選ぶ
        match.Policy.NoOpeningMoves = IsReplaying && replay.Kifu.NoOpeningMoves; // 版 12 まで：対局開始の演出の間は王将も動かせない
        match.Policy.KingBurnsAway = IsReplaying && replay.Kifu.KingBurnsAway; // 版 15 まで：討伐任務の王将も炎上マスで消失する
        match.Policy.OldMoonSpin = IsReplaying && replay.Kifu.OldMoonSpin; // 版 15 まで：旋回突撃が踏んだ駒に 2 回当たる
        match.Policy.OldSkyFloor3 = IsReplaying && replay.Kifu.OldSkyFloor3; // 版 19 まで：天空要塞の第 3 階層は「工」の字の床と巨天使 1 体
        match.Policy.OldGiantDamage = IsReplaying && replay.Kifu.OldGiantDamage; // 版 16 まで：敵の巨人型の駒は魔法でも HP -1
        if (Cells != null) Cells.WallsUnbreakable = match.Policy.UnbreakableWalls;
        if (Cells != null) Cells.SkyActsAsGround = match.Policy.SkyActsAsGround;
        if (Cells != null) Cells.BlackHoles = match.BlackHoles;
        match.Policy.MeteorHitsImmediately = IsReplaying && replay.Kifu.MeteorHitsImmediately; // 版 3 まで
        match.Policy.IgnitesImmediately = IsReplaying && replay.Kifu.IgnitesImmediately; // 版 2 までの棋譜は、今までの決まりで再生する
        match.Policy.StrikesHitImmediately = IsReplaying && replay.Kifu.StrikesHitImmediately; // 版 13 まで：魔法・狙撃は発動した時点で当たる
        Debug.Log($"対局の乱数のシード: {seed}　戦闘型: {ruleset.Name}");
        match.Turn.RoundEnded += OnRoundEnd;
        if (player1 != null) player1.BindEnergy(match.Energy);
        if (player2 != null) player2.BindEnergy(match.Energy);

        // ルールの登録
        gameRules.Add(new BaseMoveRule());
        gameRules.Add(new EmptyCellDropRule());
        gameRules.Add(new CellStateDropRule()); // 破壊マス・落とし穴・壁には打てない
        gameRules.Add(new NoLegalMoveDropRule());
        gameRules.Add(new NifuDropRule());
        gameRules.Add(new EnemyZoneDropLockRule(match.Policy)); // 期間は戦闘型で違う（第10ターンまで／開始から60秒）
        gameRules.Add(new UchifuzumeRule(match.Policy)); // 他のルールを満たした手だけを調べるので最後に置く（合戦将棋型は詰みがないので禁止しない）

        // デッキの初期化（編成を決めずに Board シーンを直接開いたときは、おすすめ編成を使う）
        if (DeckTransferManager.Player1SelectedDeck != null && player1 != null)
        {
            player1.SetSkillDeck(DeckTransferManager.Player1SelectedDeck);
        }
        else if (IsVersus && !IsReplaying && player1 != null) player1.SetSkillDeck(ExhibitionSetup.DefaultDeck() ?? GetSkillDeck(PlayerType.Player1));
        if (DeckTransferManager.Player2SelectedDeck != null && player2 != null)
        {
            player2.SetSkillDeck(DeckTransferManager.Player2SelectedDeck);
        }
        else if (IsVersus && !IsReplaying && player2 != null) player2.SetSkillDeck(ExhibitionSetup.DefaultDeck() ?? GetSkillDeck(PlayerType.Player2));
        ApplyRequestedDecks();        // 棋譜の再生では、その編成を使う
        if (raidBoss != null && mode.ShogiBoss) SetupShogiBoss(raidBoss, raidFormation); // 棋士戦：本将棋の初期配置（先手は王将だけ）。GameSystem.ShogiBoss.cs
        else if (raidBoss != null) SetupRaid(raidBoss, raidFormation); // 討伐任務：ボスを置き、編成を自陣に並べる（後手の席は魔法を持たない）
        else SetupVersusRecipes(); // 基本対戦：錬成できる駒は討伐任務の決まり。GameSystem.Boss.cs
        BeginKifuRecording(seed);     // 棋譜の記録（KifuSession.Current）

        // CPU と対戦（MatchSetup。オンライン対戦では使わない）
        SetupCpu();

        // スキルボタンのクリックイベントを登録
        for (int i = 0; i < skillSlotUIs.Length; i++)
        {
            int index = i; // ラムダ式のクロージャ用
            if (skillSlotUIs[i].button != null)
            {
                skillSlotUIs[i].button.onClick.AddListener(() => OnSkillSlotClicked(index));
            }
        }

        // 合戦将棋型：先手・後手の席とカーソル・経過時間と一時停止の表示（GameSystem.Realtime.cs）と、
        // 席の Controller（棋譜の再生なら両方の席に再生、CPU と対戦なら CPU の席に CPU）
        if (match.Policy.IsRealtime)
        {
            SetupRealtime();
            SetupRealtimeControllers();
        }
        else
        {
            // 本将棋型：パッドで操作しているときは、案内文のキーの名前をパッドのボタン名に読み替える
            HandUIManager.StatusFilter = FilterSharedStatus;
            if (CanPause) PauseMenuView.Create(this, transform); // 合戦将棋型は RealtimeHudView が作る
        }
    }

    void Update()
    {
        // 盤面のシミュレーションの照合（エディタと Development Build のみ。行動が終わって操作できるようになったら）
        UpdateSimulationCheck();
        // 前の行動の処理が終わっていれば、その時点の盤面のハッシュを棋譜に残す（入力を受け付ける前・結果画面へ移る前に）
        UpdateActionHash();
        // 棋譜：盤面が変わり終わったら最後の行動のハッシュを付ける・再生中なら次の行動を出す（GameSystem.Kifu.cs）
        UpdateKifu();

        switch (currentState)
        {
            case GameState.Preparation:
                DecideTurn();
                if (Hud != null)
                {
                    PlayerType activePlayer = ActiveSide;
                    var activeHand = CurrentPlayer.Hand;
                    Hud.UpdateActiveHandDisplay(activePlayer, activeHand);
                }
                break;
            case GameState.Player1Turn:
            case GameState.Player2Turn:
                HandlePauseKey(); // 一時停止（GameSystem.Realtime.cs）
                UpdateOpeningHold(); // 止めている間は、対局開始の演出も止める（GameSystem.Opening.cs）
                if (IsRealtime) HandleRealtimeUpdate(); // 合戦将棋型：両方の席の入力 → 固定刻みで時間を進める
                else HandleTurnUpdate();
                break;
            case GameState.GameOver:
                // ゲームオーバーの処理（シーン遷移は1回だけ行う）
                if (isResultLoading) break;
                isResultLoading = true;

                gameBoard.AllDeactivePanel();
                ShowStatus("");
                if (isDraw)
                {
                    Debug.Log("引き分け！");
                }
                else if (winner == PlayerType.Player1)
                {
                    Debug.Log("プレイヤー1の勝利！");
                }
                else
                {
                    Debug.Log("プレイヤー2の勝利！");
                }
                // 結果画面に勝敗を渡す（棋士戦は討伐任務の結果として渡す。GameSystem.ShogiBoss.cs）
                if (IsShogiBoss && GameResult.Raid == null) GameResult.Raid = ShogiBossResult();
                GameResult.IsDraw = isDraw;
                GameResult.Winner = isDraw ? (PlayerType?)null : winner;
                // 討伐任務の討伐成功：最後の討伐対象を倒した瞬間から少しの間スローモーションにしてから結果画面へ（GameSystem.Boss.cs）
                if (WantsRaidClearSlowmo) StartCoroutine(RaidClearSlowmoThenResult());
                // 通常対局・棋士戦で最後の王将が取られた：スローモーションの演出を見せてから結果画面へ（GameSystem.KingFall.cs）
                else if (kingFallPlaying) StartCoroutine(ResultAfterKingFall());
                else sceneManager.GameOver();
                break;
        }
    }

    // 今の席（Seat）の入力を処理する（本将棋型は毎フレーム。合戦将棋型は席ごとに GameSystem.Realtime.cs から呼ぶ）
    void HandleTurnUpdate()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        SeatKeys keys = Seat.Keys;

        // 爆発・狙撃の演出が終わって手番が替わるまで・超常魔法の解放の演出の間は操作しない
        if (IsBusy) return;

        // ルール説明・棋譜メニュー・棋士戦の説明を開いている間（と閉じた直後）は操作しない
        if (RulesOverlayView.IsBlockingInput || KifuMenuView.IsBlockingInput || KishiTutorialView.IsBlockingInput || TutorialDirector.IsBlockingInput) return;

        // 一時停止中（と再開した直後）は操作しない
        if (IsPauseHeld) return;

        // 棋譜の再生中は操作しない（行動は再生が出す）
        if (IsReplaying) return;

        // CPU の手番は人の操作を受け付けない（CPU は CpuPlayer が DispatchFromCpu で指す）
        if (IsCpuTurn) return;

        // 王将の直接操作（討伐任務）：左スティックで王将・Y で錬成・X で魔法（GameSystem.DirectKing.cs）
        if (UsesDirectKing(Seat))
        {
            HandleDirectKingInput();
            return;
        }

        // 成り確認ダイアログの応答待ち中のキー操作
        if (isWaitingForPromoteChoice)
        {
            bool toggleChoice = keys.IsPressed(SeatAction.Left) || keys.IsPressed(SeatAction.Up) ||
                                keys.IsPressed(SeatAction.Down) || keys.IsPressed(SeatAction.Right);

            if (toggleChoice)
            {
                promoteChoice = !promoteChoice;
                UpdatePromoteChoiceVisuals();
            }

            if (OkPressed())
            {
                ResolvePromotionChoice(promoteChoice);
            }
            else if (keys.IsPressed(SeatAction.NoPromote))
            {
                // J で「成らない」を選ぶ
                ResolvePromotionChoice(false);
            }
            else if (CancelPressed())
            {
                // Space でこの駒の移動自体を取り消す
                CancelPromotionChoice();
            }
            return;
        }

        PlayerType activePlayer = ActiveSide;

        // オンライン対戦時は相手のターンの操作を制限する
        if (NetworkManager.Instance != null && NetworkManager.Instance.IsOnlineMatch)
        {
            if (activePlayer != NetworkManager.Instance.MyPlayerType)
            {
                return;
            }
        }

        // 錬成・魔法は討伐任務のメニュー（Y で錬成・X で魔法 → LB・RB で選んで A。持ち駒も錬成メニューから置く）。駒はこの下のふつうの操作で動かす
        if (UsesShogiRaidMenus(Seat) && !isSelectingHand && !isDroppingHand && HandleShogiRaidMenuInput()) return;

        if (IsSelectingSkillTarget)
        {
            HandleTargetSelection();
            return;
        }

        if (isSelectingSnipeTarget)
        {
            HandleSnipeTargetSelection();
            return;
        }

        // 錬成のキー操作（Z・X …：レシピの順。ボタンでも錬成できる）
        HandleForgeKeys(keys);
        if (Seat.Menu == DirectMenu.ForgePlace) return; // 置くマスの選択を始めた（続きは次のフレームから）

        if (isSelectingHand)
        {
            // 持ち駒選択モード
            bool selectPrev = keys.IsPressed(SeatAction.Left) || keys.IsPressed(SeatAction.Up);
            bool selectNext = keys.IsPressed(SeatAction.Right) || keys.IsPressed(SeatAction.Down);

            if (availableHandTypes.Count > 0)
            {
                if (selectPrev)
                {
                    selectedHandIndex--;
                    UpdateSelectingHandUI();
                }
                else if (selectNext)
                {
                    selectedHandIndex++;
                    UpdateSelectingHandUI();
                }
                else if (OkPressed())
                {
                    isSelectingHand = false;
                    Hud.HidePanel();
                    isDroppingHand = true;
                    string jpName = HandUIManager.GetJapaneseName(selectedHandType);
                    Hud.SetStatusText($"【打つ場所を選択】 {jpName} (決定: F / 取消: Space)");
                    ShowDroppablePanels(selectedHandType);
                }
            }

            if (CancelPressed())
            {
                isSelectingHand = false;
                if (Hud != null)
                {
                    Hud.SetStatusText(IdleStatusText);
                    Hud.HidePanel();
                }
                gameBoard.AllDeactivePanel();
                SetDarkOverlayActive(false);
            }
        }
        else if (isDroppingHand)
        {
            // 持ち駒打つ位置選択モード：決定したら「打つ」行動を Dispatch（オンラインならサーバーへ送る）
            if (OkPressed())
            {
                MatchAction drop = MatchAction.Drop(selectedHandType, new Vector2Int(gameCursor.X, gameCursor.Y));
                if (!Dispatch(drop))
                {
                    Debug.Log("そこには配置できません（将棋ルール違反、またはすでに駒があります）");
                }
            }
            else if (CancelPressed())
            {
                isDroppingHand = false;
                isSelectingHand = true;
                UpdateHandList();
                UpdateSelectingHandUI();
                ShowHandPanel();
                ClearBoardHighlight();
                currentMovablePositions.Clear();
            }
        }
        else
        {
            // 通常モード
            int skillKey = keys.SkillPressedIndex();
            if (keys.IsPressed(SeatAction.Release) && CanReleaseTimeStop)
            {
                // 時間停止の「解除」（Q キー・「解除」ボタン）
                ReleaseTimeStop();
            }
            else if (skillKey >= 0)
            {
                // 魔法のキー（合戦将棋型：先手 1〜5・後手 6〜0。本将棋型はスキルボタンをクリック。パッドはどの型も RT ＋ A・B・X・Y・RB）
                UseSkill(ActiveSide, skillKey);
                UpdateActivePlayerSkillUI();
            }
            else if (keys.IsPressed(SeatAction.Hand) && UsesAllyCpu)
            {
                // 王将だけ操作（合戦将棋型の基本対戦）：持ち駒は味方の CPU が打つ
                ShowStatus("動かせるのは王将だけ！");
            }
            else if (keys.IsPressed(SeatAction.Hand))
            {
                UpdateHandList();
                isSelectingHand = true;
                selectedHandIndex = 0;
                UpdateSelectingHandUI();
                if (Hud != null)
                {
                    var hand = CurrentPlayer.Hand;
                    Hud.UpdateActiveHandDisplay(activePlayer, hand);
                    Hud.ShowPanel();
                }
                SetDarkOverlayActive(true);
            }
            else if (keys.IsPressed(SeatAction.Snipe) && selectedPiece != null && PieceRules.IsSniper(selectedPiece.type))
            {
                BeginSnipe();
            }
            else if (keys.IsPressed(SeatAction.Special) && selectedPiece != null)
            {
                BeginSpecial();
            }
            else if (OkPressed())
            {
                HandlePieceSelection();
            }
            else if (CancelPressed())
            {
                selectedPiece = null;
                ShowIdleStatus();
                gameBoard.AllDeactivePanel();
                ClearBoardHighlight();
                SetDarkOverlayActive(false);
                currentMovablePositions.Clear();
            }
        }
    }

    // 今の席の決定・取消（本将棋型は今までどおり GameController の F・Space。合戦将棋型は席のキー）。どちらもパッドの A・B でもよい
    bool OkPressed() => (Seat.Keys.UsesGameController && gameController != null ? gameController.IsOkTrigger() : SeatKeys.Pressed(Seat.Keys.Ok))
                        || Seat.Keys.PadPressed(SeatAction.Ok);
    bool CancelPressed() => (Seat.Keys.UsesGameController && gameController != null ? gameController.IsCancelTrigger() : SeatKeys.Pressed(Seat.Keys.Cancel))
                            || Seat.Keys.PadPressed(SeatAction.Cancel);

    void HandlePieceSelection()
    {
        int x = gameCursor.X;
        int y = gameCursor.Y;

        if (selectedPiece == null)
        {
            // --- 駒を選択するフェーズ ---
            GamePiece piece = gameBoard.GetPieceAt(x, y);

            // 王将だけ操作（合戦将棋型の基本対戦）：王将以外の自分の駒は味方の CPU が動かす（選べない）
            if (piece != null && IsMyPiece(piece) && IsAllyControlledPiece(piece))
            {
                ShowStatus("動かせるのは王将だけ！");
                return;
            }

            // 自分のアンデッドは操作できない（持ち主の手番の終わりに自動で動く）
            if (piece != null && IsMyPiece(piece) && piece.isUndead)
            {
                ShowStatus("アンデッドは操作できない");
                return;
            }

            // 時間停止中、消失・爆発の予定ができた自分の駒は、もう動かせない（必殺技・狙撃も使えない）
            if (piece != null && IsMyPiece(piece) && IsFrozenInTimeStop(piece))
            {
                ShowStatus($"【{HandUIManager.GetJapaneseName(piece.type)}】 この駒はもう動かせない");
                return;
            }

            // 合戦将棋型：動いたばかりの駒は、連打の間隔（0.3 秒）が過ぎるまで選べない
            if (piece != null && IsMyPiece(piece) && Policy.IsCoolingDown(piece))
            {
                ShowStatus($"【{HandUIManager.GetJapaneseName(piece.type)}】 まだ動けない");
                return;
            }

            // 自分の駒なら選択
            if (piece != null && IsMyPiece(piece))
            {
                selectedPiece = piece;
                gameBoard.ActivePanel(GameHelper.CalcPanelNum(x, y)); // 選択した足元を光らせる
                ShowMovablePanels(selectedPiece); // 移動可能なマスを光らせる
                if (PieceRules.IsSniper(piece.type) && Hud != null)
                {
                    // 狙撃手は動けない。G・もう一度 F で狙撃の対象選択へ
                    Hud.SetStatusText("【狙撃手】 狙撃: G / もう一度 F (取消: Space)");
                }
                else if (GetSpecialMove(piece) != null && Hud != null)
                {
                    // 必殺技のある駒：移動回数と必殺技の状態（オーラが出ていれば E・「必殺技」ボタンで発動）
                    Hud.SetStatusText(SpecialStatusText(piece));
                }
                if (PieceRules.IsInvincible(piece) && Hud != null && !IsRealtime)
                {
                    Hud.SetStatusText($"【{HandUIManager.GetJapaneseName(piece.type)}】 無敵（残り {InvincibleRemaining(piece)} ターン）　移動範囲 2 倍・通ったマスも攻撃 (取消: Space)");
                }
            }
        }
        else if (PieceRules.IsSniper(selectedPiece.type) && x == selectedPiece.X && y == selectedPiece.Y)
        {
            // 選んだ狙撃手の上でもう一度決定 → 狙撃
            BeginSnipe();
        }
        else
        {
            // --- 駒を移動させるフェーズ ---
            if (CanPieceMoveTo(selectedPiece, x, y))
            {
                // 成り判定（火薬のマスに入って吹き飛ぶ駒には聞かない）
                if (CanPromote(selectedPiece, selectedPiece.X, x) && !WillBeDestroyedEntering(selectedPiece, x, y))
                {
                    if (MustPromote(selectedPiece, x))
                    {
                        // 強制成り
                        ConfirmMove(selectedPiece.X, selectedPiece.Y, x, y, true);
                    }
                    else
                    {
                        // 任意成り：選択ダイアログ表示へ
                        StartPromotionChoice(selectedPiece.X, selectedPiece.Y, x, y);
                    }
                }
                else
                {
                    // 成りなしで移動を確定
                    ConfirmMove(selectedPiece.X, selectedPiece.Y, x, y, false);
                }
            }
            else
            {
                Debug.Log("そこには移動できません");
            }
        }
    }

    // 移動先（と成るか）が決まった：「移動」行動を Dispatch（オンラインならサーバーへ送る）
    void ConfirmMove(int fromX, int fromY, int toX, int toY, bool promote)
    {
        MatchAction move = MatchAction.Move(new Vector2Int(fromX, fromY), new Vector2Int(toX, toY), promote);
        if (!Dispatch(move))
        {
            Debug.Log($"そこには移動できません：{move}");
        }
    }

    void StartPromotionChoice(int fromX, int fromY, int toX, int toY)
    {
        isWaitingForPromoteChoice = true;
        pendingFromX = fromX;
        pendingFromY = fromY;
        pendingToX = toX;
        pendingToY = toY;

        promoteChoice = true; // 初期選択は「成る(Yes)」
        UpdatePromoteChoiceVisuals();
        ShowStatus("【成りますか？】 決定: F / 成らない: J / 取消: Space / 選択: 矢印キー・WASD");

        // 盤面全体のハイライトとマスのハイライトを一旦クリア
        ClearBoardHighlight();

        // 成りになれる駒（選択されている駒）だけを光らせる
        if (selectedPiece != null)
        {
            selectedPiece.SetHighlight(true);
            highlightedPieces.Add(selectedPiece);
        }

        if (promoteConfirmPanel != null)
        {
            promoteConfirmPanel.SetActive(true);
        }
        else
        {
            // パネルがアタッチされていない場合のフォールバック（自動成り）
            ResolvePromotionChoice(true);
        }
    }

    public void OnPromoteConfirmYes()
    {
        if (!isWaitingForPromoteChoice || IsPauseHeld) return;
        ResolvePromotionChoice(true);
    }

    public void OnPromoteConfirmNo()
    {
        if (!isWaitingForPromoteChoice || IsPauseHeld) return;
        ResolvePromotionChoice(false);
    }

    // 成り確認を閉じて、駒の選択前の状態に戻す（移動しない）
    void CancelPromotionChoice()
    {
        isWaitingForPromoteChoice = false;
        if (promoteConfirmPanel != null)
        {
            promoteConfirmPanel.SetActive(false);
        }
        selectedPiece = null;
        gameBoard.AllDeactivePanel();
        ClearBoardHighlight();
        SetDarkOverlayActive(false);
        currentMovablePositions.Clear();
        ShowIdleStatus();
    }

    void ResolvePromotionChoice(bool promote)
    {
        isWaitingForPromoteChoice = false;
        if (promoteConfirmPanel != null)
        {
            promoteConfirmPanel.SetActive(false);
        }
        ConfirmMove(pendingFromX, pendingFromY, pendingToX, pendingToY, promote);
    }

    // fromX → toX の移動で成れるか（敵陣に入る・敵陣から出る。成れる駒で、まだ成っていない）。
    // 必殺技・ファランクスの前進など、自動で成るところからも使う
    public bool CanPromote(GamePiece piece, int fromX, int toX)
    {
        if (piece.isPromoted || !PieceRules.CanPromote(piece.type))
        {
            return false;
        }
        // 時間停止中は成りも予定になる（1 つの駒につき 1 回。予定ができたら、時間が動き出すまで成る前の動きのまま）
        if (timeStop != null && timeStop.HasPendingPromote(piece))
        {
            return false;
        }

        // 敵陣（先手: X >= 6, 後手: X <= 2）に入る・敵陣から出る
        bool fromInEnemy = BoardZones.IsEnemyZone(piece.player, fromX);
        bool toInEnemy = BoardZones.IsEnemyZone(piece.player, toX);

        return fromInEnemy || toInEnemy;
    }

    bool MustPromote(GamePiece piece, int toX)
    {
        if (piece.type == PieceType.Pawn || piece.type == PieceType.Lance)
        {
            return (piece.player == PlayerType.Player1 && toX == 8) || (piece.player == PlayerType.Player2 && toX == 0);
        }
        if (piece.type == PieceType.Knight)
        {
            return (piece.player == PlayerType.Player1 && toX >= 7) || (piece.player == PlayerType.Player2 && toX <= 1);
        }
        return false;
    }

    // 追加ターン（2回連続行動）のフラグ。初期値は false
    private bool hasExtraTurn = false;

    // スキル（DoubleTurnEffect）から呼ばれるメソッド
    public void GrantExtraTurn(PlayerType player)
    {
        hasExtraTurn = true;
        Debug.Log($"{player} に追加行動権が与えられました。");
    }

    void ExecuteLocalMove(GamePiece piece, int targetX, int targetY, bool promote, bool bash = false)
    {
        if (ApplyMove(piece, targetX, targetY, promote, bash)) return; // 対局が終わった

        selectedPiece = null;
        gameBoard.AllDeactivePanel();
        ClearBoardHighlight();
        SetDarkOverlayActive(false);
        currentMovablePositions.Clear();
        EndActionTurn();
    }

    // 駒の移動（相手の駒がいれば取り）。盤面のデータを変え、見た目の移動を始める。
    // カウンターに取りを無効にされたら、最後に反撃する（Prototype の play.js の move）。対局が終わったら true
    // bash はファランクス状態の王将の、3 マスの攻撃（MatchAction.bash）
    bool ApplyMove(GamePiece piece, int targetX, int targetY, bool promote, bool bash = false)
    {
        if (MovePieceCore(piece, targetX, targetY, promote, bash))
        {
            ClearCounters();
            return true;
        }
        if (!HasPendingCounters) return false;
        ResolveCountersAfterAction();
        return ResolveKingLoss();
    }

    bool MovePieceCore(GamePiece piece, int targetX, int targetY, bool promote, bool bash)
    {
        if (PieceRules.IsGiant(piece)) return MoveGiant(piece, targetX, targetY); // 巨人：前へまっすぐ（移動先は先頭の 1 列の中央）
        if (IsBash(piece, targetX, targetY, bash))
        {
            // 合戦将棋型のファランクス：進む向きの 3 マスを攻撃してから、行き先が空いていれば進む（GameSystem.BattleMagic.cs）
            float bashReach = MoveArrivalDelay(piece) * 0.55f;
            if (BashAhead(piece, targetX, targetY, bashReach))
            {
                if (IsOnBoard(piece))
                {
                    if (magicFx != null) magicFx.Bounce(piece, targetX, targetY, bashReach);
                    CountMove(piece);
                }
                return ResolveKingLoss();
            }
        }
        if (PieceRules.IsInvincible(piece)) PassThrough(piece, targetX, targetY); // 無敵の駒：通ったマスにも攻撃が当たる（GameSystem.Invincible.cs）
        if (BossAt(targetX, targetY))
        {
            // 討伐任務：ボスのマスへの移動は攻撃。駒の種類のダメージを与えて、元のマスへ跳ね返る。
            // 移動として数え（必殺技のチャージ）、攻撃したマスが敵陣なら成る（Prototype の play.js の attackBoss・movePiece）
            float bossReach = MoveArrivalDelay(piece) * 0.55f;
            if (magicFx != null) magicFx.Bounce(piece, targetX, targetY, bossReach);
            DamageBoss(BossHit.OfPiece(piece.type, piece.isPromoted), new Vector2Int(targetX, targetY), bossReach);
            if (promote) PromotePiece(piece);
            CountMove(piece);
            return ResolveKingLoss();
        }
        if (PieceRules.IsInvincible(piece))
        {
            // 無敵の駒：移動先の壁・防壁は一撃で壊して、そのまま入る（時間停止中の防壁だけは、攻撃の予定にして跳ね返る）
            captureFxDelay = MoveArrivalDelay(piece) * 0.55f;
            SmashObstacle(piece, targetX, targetY);
            captureFxDelay = 0f;
        }
        if (Cells.CanHitWall(targetX, targetY))
        {
            // 魔法「壁」のマスへの移動は攻撃。壁の耐久を 1 減らして、元のマスへ跳ね返る（討伐任務の防壁と同じく、移動として数え、攻撃したマスが敵陣なら成る）
            float cellWallReach = MoveArrivalDelay(piece) * 0.55f;
            if (magicFx != null) magicFx.Bounce(piece, targetX, targetY, cellWallReach);
            HitWallCell(targetX, targetY, HandUIManager.GetJapaneseName(piece.type), cellWallReach);
            if (promote) PromotePiece(piece);
            CountMove(piece);
            return ResolveKingLoss();
        }
        GamePiece targetPiece = gameBoard.GetPieceAt(targetX, targetY);
        if (targetPiece != null && targetPiece != piece && targetPiece.player != piece.player && PieceRules.IsWallPiece(targetPiece.type))
        {
            // 討伐任務：防壁のマスへの移動は攻撃。防壁の HP を 1 減らして、元のマスへ跳ね返る（ボスと同じ）。
            // 移動として数え、攻撃したマスが敵陣なら成る（Prototype の play.js の attackWall・movePiece）
            float wallReach = MoveArrivalDelay(piece) * 0.55f;
            if (magicFx != null) magicFx.Bounce(piece, targetX, targetY, wallReach);
            captureFxDelay = wallReach;
            HitWall(targetPiece, HandUIManager.GetJapaneseName(piece.type));
            captureFxDelay = 0f;
            if (promote) PromotePiece(piece);
            CountMove(piece);
            return ResolveKingLoss();
        }
        RecordTimeStopMove(piece, targetX, targetY); // 時間停止中は 1 マスごとの移動を記録する（盾で押し戻すときに使う）
        // 火薬のマスに入ったら爆発する（鳥は爆発させずに火薬を取る：下の取りの処理へ）
        if (targetPiece != null && targetPiece != piece && PieceRules.Detonates(piece, targetPiece))
        {
            return EnterGunpowder(piece, targetX, targetY, promote);
        }
        if (targetPiece != null && targetPiece.player != piece.player)
        {
            float reach = MoveArrivalDelay(piece) * 0.55f; // 盾の駒にはバリアの手前でぶつかる
            captureFxDelay = reach;
            // 無敵の駒に攻撃すると、攻撃した駒が倒れる：倒れる前に跳ね返りを始めておく（取られた駒の写しが続きを演じる。MagicFx.ContinueBounce）
            bool reflected = PieceRules.RepelsAttack(targetPiece); // カウンターの反撃も同じ
            if (reflected && magicFx != null) magicFx.Bounce(piece, targetX, targetY, reach);
            bool captured = CapturePiece(targetPiece, piece.player, piece);
            captureFxDelay = 0f;
            if (!captured)
            {
                // 取りが防がれた（盾・カウンターなど）：バリアにぶつかって元のマスへ跳ね返る。移動回数は数えず、手番は消費する
                if (!reflected && magicFx != null) magicFx.Bounce(piece, targetX, targetY, reach);
                // 巨人への攻撃（HP が残って跳ね返った）は移動として数え、攻撃したマスが敵陣なら成る（Prototype の play.js の movePiece）
                if (PieceRules.IsGiant(targetPiece) && IsOnBoard(piece))
                {
                    if (promote) PromotePiece(piece);
                    CountMove(piece);
                }
                return ResolveKingLoss();
            }
        }
        bool fromFire = Cells.IsBurning(piece.X, piece.Y);
        gameBoard.UpdateBoardData(piece.X, piece.Y, targetX, targetY);

        piece.X = targetX;
        piece.Y = targetY;
        AnimatePieceMove(piece, GameHelper.CalcPanelLocation(targetX, targetY));

        // 炎上・落とし穴のマスに入ったら消失する（成りも起きない。討伐任務の王将は炎上では消失しない）
        if (!EnterCell(piece, targetX, targetY, fromFire))
        {
            return ResolveKingLoss();
        }

        if (promote)
        {
            PromotePiece(piece); // 時間停止中は成りの予定にする
        }
        CountMove(piece);

        return ResolveKingLoss();
    }

    // 今、手番のプレイヤーが操作できるか（演出中・成りの確認中・オンラインの相手の手番は不可）
    bool CanActNow
    {
        get
        {
            if (!IsInTurn || IsBusy || isWaitingForPromoteChoice || IsSelectingSkillTarget || IsReplaying) return false;
            if (IsPauseHeld || IsRealtimePaused) return false; // 一時停止中（合戦将棋型はルール説明・ウィンドウが非アクティブを含む）
            if (TutorialDirector.IsBlockingInput) return false; // チュートリアルの説明を開いている・局面を作り直している間
            if (IsOnlineMatch && CurrentPlayer.PlayerType != NetworkManager.Instance.MyPlayerType) return false;
            if (IsCpuTurn) return false; // CPU の手番は人が操作できない（GameSystem.Cpu.cs）
            return true;
        }
    }

    // オンライン対戦中か（錬成・狙撃はまだ通信に乗せていないので、オンラインでは使えない）
    bool IsOnlineMatch => NetworkManager.Instance != null && NetworkManager.Instance.IsOnlineMatch;

    // 駒・持ち駒・狙撃の選択を全部やめる
    void ResetSelectionState()
    {
        selectedPiece = null;
        isSelectingHand = false;
        isDroppingHand = false;
        isSelectingSnipeTarget = false;
        snipingPiece = null;
        snipeTargets.Clear();
        currentMovablePositions.Clear();
        gameBoard.AllDeactivePanel();
        ClearBoardHighlight();
        SetDarkOverlayActive(false);
        HideHandPanel();
    }

    // ------------------------------------------------------------
    //  行動（移動・打つ・狙撃）のあとの手番の交代。爆発・狙撃の演出があれば、終わるまで待ってから交代する
    // ------------------------------------------------------------
    void EndActionTurn()
    {
        if (IsRealtime)
        {
            // 合戦将棋型：手番はない。行動のあとの処理は AfterRealtimeAction（演出は待たない）
            pendingActionFxTime = 0f;
            return;
        }
        float wait = pendingActionFxTime;
        pendingActionFxTime = 0f;
        if (wait <= 0f)
        {
            NextState();
            return;
        }
        StartCoroutine(EndTurnAfter(wait));
    }

    System.Collections.IEnumerator EndTurnAfter(float seconds)
    {
        isResolvingAction = true;
        yield return new WaitForSeconds(seconds);
        FlushScheduledFx();
        isResolvingAction = false;
        if (IsInTurn) NextState();
    }

    // 指し手の見た目の移動（盤面データは即時に更新済み。アニメーションは見た目だけ）
    void AnimatePieceMove(GamePiece piece, Vector2 location)
    {
        if (moveAnimator == null)
        {
            piece.MoveTo(location);
            return;
        }
        // 王将の直接操作（討伐任務）：1 マスを連打の間隔の秒数で等速に滑らせる（倒し続けると途切れずに進む。着地の演出は出さない）
        if (GlidesKing(piece))
        {
            moveAnimator.PlayMove(piece, location, PieceMoveStyle.Dash, 0, KingGlideSec);
            return;
        }
        // 成る前の状態で動き方を決める（成っていない桂馬は跳ぶ）
        moveAnimator.PlayMove(piece, location, PieceMoveAnimator.StyleFor(piece));
    }

    // オンライン対戦：サーバーが認めた移動（自分の手も相手の手も、この通知で実行する）
    public void OnServerMovePiece(int fromX, int fromY, int toX, int toY, PlayerType activePlayer, bool promote)
    {
        ExecuteRemote(MatchAction.Move(new Vector2Int(fromX, fromY), new Vector2Int(toX, toY), promote), activePlayer);
    }

    // オンライン対戦：サーバーが認めた持ち駒を打つ手
    public void OnServerDropPiece(PieceType type, int toX, int toY, PlayerType activePlayer)
    {
        ExecuteRemote(MatchAction.Drop(type, new Vector2Int(toX, toY)), activePlayer);
    }

    public void OnServerGameOver(PlayerType serverWinner)
    {
        winner = serverWinner;
        currentState = GameState.GameOver;
    }

    void AddPieceToHand(PlayerType player, PieceType type)
    {
        if (!PieceRules.GoesToHand(type)) return; // 王将・火薬は持ち駒にならない
        if (match != null && !match.Policy.CapturesGoToHand(player)) return; // 棋士戦のプレイヤー（王将 1 枚だけで戦う）は持ち駒にしない

        Player targetPlayer = (player == PlayerType.Player1) ? player1 : player2;
        targetPlayer.AddPieceToHand(type);
        if (Hud != null)
        {
            PlayerType activePlayer = ActiveSide;
            var activeHand = CurrentPlayer.Hand;
            Hud.UpdateActiveHandDisplay(activePlayer, activeHand);
        }
    }

    // エナジー（旧ポイント）の加算。手番の始まり・駒が取られたとき・スキル（GainCostEffect）から呼ばれる。
    // 実際に増えた量を返す（上限で捨てた分・時間停止中は入らない）
    public int AddPoint(PlayerType player, int amount)
    {
        if (match == null || amount <= 0) return 0;
        if (timeStop != null)
        {
            // 時間停止中はエナジーが増えない（取りのエナジーは、時間が動き出して取りを処理するときに入る）
            Debug.Log($"（時間停止中）{player} のエナジー +{amount} は入らない");
            return 0;
        }
        int gained = match.Energy.Gain(player, amount); // 表示は Player.BindEnergy で PointManager に反映される
        UpdateActivePlayerSkillUI();
        return gained;
    }

    // 指し手・スキル以外で盤面が変わったあと（デバッグでマスを変えたときなど）に、勝敗・王手の表示を更新する
    public void RefreshAfterBoardChange()
    {
        if (!IsInTurn) return;
        if (ResolveKingLoss()) return;
        PlayerType side = ActiveSide;
        isActivePlayerInCheck = Policy.AnnouncesCheck && CheckRules.IsInCheck(gameBoard, side);
    }

    // 操作中でないときのステータス表示に、一時的なお知らせを添えて出す（デバッグ表示など）
    public void ShowIdleStatus(string message)
    {
        if (Hud == null) return;
        string idle = IdleStatusText;
        Hud.SetStatusText(string.IsNullOrEmpty(idle) ? message : message + "\n" + idle);
    }

    // 王将が全部いなくなったプレイヤーがいれば対局を終える（両方なら引き分け）。終わったら true。
    // 指し手・スキルのあとは GameSystem が呼ぶ。それ以外で駒を消したとき（マスの破壊など）は呼び出し側で呼ぶ
    public bool ResolveKingLoss()
    {
        // 討伐任務：ボスの HP 0（討伐成功）・王将が倒れた・王将の被弾の上限（討伐失敗）。GameSystem.Boss.cs
        if (match != null && match.Policy.IsRaid && match.HasBoss) return ResolveRaid();
        bool p1Alive = IsKingAlive(PlayerType.Player1);
        bool p2Alive = TutorialFoeless || IsKingAlive(PlayerType.Player2); // 自由練習の「だれもいない」：相手の王将は初めからいない
        if (p1Alive && p2Alive) return false;
        if (IsTutorial) return EndTutorialBout(p2Alive ? PlayerType.Player1 : PlayerType.Player2, false); // 終局にしない（GameSystem.Tutorial.cs）

        if (!p1Alive && !p2Alive)
        {
            isDraw = true;
            currentState = GameState.GameOver;
        }
        else
        {
            EndGame(p1Alive ? PlayerType.Player1 : PlayerType.Player2);
        }
        return true;
    }

    // 勝敗がもう決まっているか（対局を終える処理はしない。ターン終了時の自動行動を途中でやめる判定に使う）
    public bool IsMatchDecided()
    {
        if (match != null && match.Policy.IsRaid && match.HasBoss) return RaidOutcomeNow != RaidOutcome.None;
        return !IsKingAlive(PlayerType.Player1) || !TutorialFoeless && !IsKingAlive(PlayerType.Player2);
    }

    private void UpdateHandList()
    {
        availableHandTypes.Clear();
        var hand = CurrentPlayer.Hand;
        foreach (var kvp in hand)
        {
            if (kvp.Value > 0)
            {
                availableHandTypes.Add(kvp.Key);
            }
        }
    }

    private void UpdateSelectingHandUI()
    {
        if (availableHandTypes.Count == 0)
        {
            ShowStatus("持ち駒なし\n(取消: Space)");
            return;
        }

        if (selectedHandIndex < 0) selectedHandIndex = availableHandTypes.Count - 1;
        if (selectedHandIndex >= availableHandTypes.Count) selectedHandIndex = 0;

        selectedHandType = availableHandTypes[selectedHandIndex];
        string jpName = HandUIManager.GetJapaneseName(selectedHandType);

        ShowStatus($"【持ち駒】 {jpName}を打つ\n(決定: F / 取消: Space / 選択: A・D または W・S)");
    }

    private bool CanDropPieceTo(PlayerType player, PieceType type, int targetX, int targetY)
    {
        // 時間停止中、予定の駒（取られる予定など）が残っているマスには打てない
        if (timeStop != null && timeStop.IsHeldSquare(targetX, targetY)) return false;
        foreach (var rule in gameRules)
        {
            if (!rule.IsLegalDrop(type, player, targetX, targetY, gameBoard))
            {
                return false;
            }
        }
        return true;
    }

    private void ShowDroppablePanels(PieceType type)
    {
        gameBoard.AllDeactivePanel();
        currentMovablePositions.Clear();
        PlayerType activePlayer = ActiveSide;

        for (int tx = 0; tx < 9; tx++)
        {
            for (int ty = 0; ty < 9; ty++)
            {
                if (CanDropPieceTo(activePlayer, type, tx, ty))
                {
                    gameBoard.ActivePanel(GameHelper.CalcPanelNum(tx, ty));
                    currentMovablePositions.Add(new Vector2Int(tx, ty));
                }
            }
        }

        // 画面を暗くし、打てるマスをハイライト（打つ時はselectedはnull）
        ApplyBoardHighlight(null, currentMovablePositions);

        // カーソル初期位置を最初の打てるマスへ移動
        if (currentMovablePositions.Count > 0 && gameCursor != null)
        {
            gameCursor.SetPosition(currentMovablePositions[0].x, currentMovablePositions[0].y);
        }
    }

    // owner が持ち駒 type を (x, y) に打つ（Dispatch・オンラインの通知の ExecutePlan から。判定は済んでいること）
    private void DropPiece(PlayerType owner, PieceType type, int x, int y)
    {
        Player ownerPlayer = PlayerOf(owner);
        ownerPlayer.RemovePieceFromHand(type);
        var hand = ownerPlayer.Hand;

        GamePiece dropped = gameBoard.SpawnPiece(type, owner, x, y);
        if (dropped != null && basicMoveFx != null) basicMoveFx.Dropped(dropped);
        if (dropped != null) EnterCell(dropped, x, y); // 炎上のマスに打ったら消失する

        if (Hud != null)
        {
            Hud.UpdateActiveHandDisplay(owner, hand);
            // 王将の直接操作（討伐任務）は、錬成した駒を置いたときの案内文（「○○を置いた」）を残す
            if (!UsesDirectKing(Seat)) Hud.SetStatusText("");
            Hud.HidePanel();
        }

        isDroppingHand = false;
        isSelectingHand = false;
        gameBoard.AllDeactivePanel();
        ClearBoardHighlight();
        currentMovablePositions.Clear();
        SetDarkOverlayActive(false);
    }

    bool IsMyPiece(GamePiece piece)
    {
        if (currentState == GameState.Player1Turn && piece.player == PlayerType.Player1) return true;
        if (currentState == GameState.Player2Turn && piece.player == PlayerType.Player2) return true;
        return false;
    }

    private bool CanPieceMoveTo(GamePiece piece, int targetX, int targetY)
    {
        foreach (var rule in gameRules)
        {
            if (!rule.IsLegalMove(piece, targetX, targetY, gameBoard))
            {
                return false;
            }
        }
        return true;
    }

    void ShowMovablePanels(GamePiece piece)
    {
        gameBoard.AllDeactivePanel();
        currentMovablePositions.Clear();

        // 元のマスもカーソルが戻れるよう移動可能リストに追加する
        currentMovablePositions.Add(new Vector2Int(piece.X, piece.Y));

        for (int tx = 0; tx < 9; tx++)
        {
            for (int ty = 0; ty < 9; ty++)
            {
                if (CanPieceMoveTo(piece, tx, ty))
                {
                    gameBoard.ActivePanel(GameHelper.CalcPanelNum(tx, ty));
                    currentMovablePositions.Add(new Vector2Int(tx, ty));
                }
            }
        }

        // 画面を暗くし、選択した駒と敵の駒を光らせる
        ApplyBoardHighlight(piece, currentMovablePositions);
    }


    // 行動が終わった：2回行動なら手番を続ける。そうでなければ、手番交代の前の自動行動（ファランクスなど）→ 手番交代
    void NextState()
    {
        if (TutorialDefeated.HasValue) return; // チュートリアル：王将が取られた。局面を作り直すまで手番を進めない
        // 時間停止中：1 回の行動では手番を終えない（回数を数え、使い切ったら予定をまとめて処理してから手番の流れに戻る）
        if (TimeStopAfterAction(true)) return;

        // 開いているブラックホールが、範囲に入った駒などを飲み込む：吸い込まれる演出を見せてから続ける
        if (SwallowOpenHoles())
        {
            StartCoroutine(EndTurnAfter(MagicFx.BlackHolePullTime));
            return;
        }

        if (hasExtraTurn)
        {
            hasExtraTurn = false;
            isSelectingHand = false;
            isDroppingHand = false;
            Debug.Log("追加行動権により、同じプレイヤーのターンが続きます。");
            UpdateActivePlayerSkillUI(); // 獲得したポイントをスキルボタンに反映
            CheckTranscendentUnlock();   // 手番を続ける行動のあとも解放を判定する
            return; // ターンを切り替えずに同じプレイヤーのターンを続ける
        }

        if (!isRunningTurnEnd && IsInTurn)
        {
            PlayerType side = ActiveSide;
            if (HasTurnEndWork(side))
            {
                RunTurnEndActions(side);
                return; // 自動行動の演出が終わってから PassTurn
            }
        }
        PassTurn();
    }

    // 手番を相手に渡す（ターン数・エナジー・詰み・千日手の判定は OnTurnStarted）
    void PassTurn()
    {
        // ターン切り替え時に状態をクリア
        isSelectingHand = false;
        isDroppingHand = false;
        isSelectingSnipeTarget = false;
        snipingPiece = null;
        snipeTargets.Clear();
        if (Hud != null)
        {
            Hud.SetStatusText("");
            // 交代後のプレイヤーの手持ち表示に更新
            PlayerType activePlayer = (currentState == GameState.Player1Turn) ? PlayerType.Player2 : PlayerType.Player1;
            Player nextPlayer = (activePlayer == PlayerType.Player1) ? player1 : player2;
            var hand = nextPlayer.Hand;
            Hud.UpdateActiveHandDisplay(activePlayer, hand);
        }

        // 手番を相手に渡す（後手の手番が終わったら、ここで 1ターンの終わり OnRoundEnd が呼ばれる）
        if (IsInTurn)
        {
            match.Turn.EndTurn();
        }

        switch (currentState)
        {
            case GameState.Preparation:

                break;
            case GameState.Player1Turn:
                currentState = GameState.Player2Turn;
                Debug.Log("プレイヤー2にターンが移りました！");
                gameCamera.RotateToPlayer(CameraSideFor(PlayerType.Player2));
                break;
            case GameState.Player2Turn:
                currentState = GameState.Player1Turn;
                Debug.Log("プレイヤー1にターンが移りました！");
                gameCamera.RotateToPlayer(CameraSideFor(PlayerType.Player1));
                break;
            case GameState.GameOver:
                // ゲームオーバーの処理
                break;
        }
        UpdateActivePlayerSkillUI();
        OnTurnStarted();
    }

    void DecideTurn()
    {
        if (IsRealtime)
        {
            // 合戦将棋型：手番はない。盤は先手の側から見たまま回さない
            currentState = GameState.Player1Turn;
            gameCamera.RotateToPlayer(PlayerType.Player1);
            StartRealtime();
            return;
        }
        // 先手は MatchConfig.FirstPlayer（Player1）で固定（Prototype と同じく、盤の手前側が先手）
        if (match.Turn.FirstPlayer == PlayerType.Player1)
        {
            currentState = GameState.Player1Turn;
            Debug.Log("プレイヤー1のターンです！");
            gameCamera.RotateToPlayer(CameraSideFor(PlayerType.Player1));
        }
        else
        {
            currentState = GameState.Player2Turn;
            Debug.Log("プレイヤー2のターンです！");
            gameCamera.RotateToPlayer(CameraSideFor(PlayerType.Player2));
        }
        UpdateActivePlayerSkillUI();
        OnTurnStarted();
    }

    // 手番が始まったときの処理（ターン数・エナジー）と判定（詰み・千日手・王手の表示）
    void OnTurnStarted()
    {
        PlayerType side = ActiveSide;

        // 先手の番ならターン数を進める → エナジー +PointsPerTurn
        match.Turn.BeginTurn();
        EndCountersOf(side); // 本将棋型：カウンターは、使った側の次の手番が来るまで（GameSystem.BattleMagic.cs）
        turnNotice = "";
        if (match.Turn.MoveNumber <= 1) PlayOpening();
        else if (basicMoveFx != null) basicMoveFx.TurnStarted(side);
        if (side == match.Turn.FirstPlayer && match.Turn.IsDropUnlockTurn && match.Mode.HasDropLock)
        {
            turnNotice = $"第{match.Turn.TurnNumber}ターン：敵陣への持ち駒の打ち込みが解禁された！";
            Debug.Log(turnNotice);
            if (basicMoveFx != null) basicMoveFx.DropUnlocked();
        }
        AddPoint(side, Policy.TurnEnergy(side)); // 棋士戦のプレイヤーは多め（GameModeDef.PlayerTurnEnergy）
        ShowTurnInfo(match.Turn.Label);

        isActivePlayerInCheck = Policy.AnnouncesCheck && CheckRules.IsInCheck(gameBoard, side);
        if (isActivePlayerInCheck && basicMoveFx != null) basicMoveFx.Check(ShogiCheckHeadline(side)); // 棋士戦は「相手の王手！」など

        // 詰み（王将が1枚のときのみ。スキルは回避手に含めない。棋士戦のプレイヤーは、使える魔法があれば詰みにしない）
        if (Policy.JudgesCheckmate && (!IsTutorial || TutorialJudgesMate) && isActivePlayerInCheck && IsCheckmated(side) && !CanGuardByMagic(side))
        {
            Debug.Log($"詰み！ {side} の負け");
            EndGame(CheckRules.Opponent(side));
            return;
        }

        if (Policy.JudgesRepetition && RecordPositionAndCheckRepetition(side, isActivePlayerInCheck))
        {
            return;
        }

        GrantKishiReinforcement(side); // 棋士戦 EX-HARD：棋士の援軍（GameSystem.ShogiBoss.cs）

        // 棋士戦：同じ局面が 3 回目なら、あと 1 回で千日手（討伐失敗）と知らせる
        if (RepetitionWarningActive && basicMoveFx != null) basicMoveFx.RepetitionWarning();

        ShowIdleStatus();

        // 超常魔法の解放判定（両プレイヤー分。解放したらカットイン）
        CheckTranscendentUnlock();
    }

    // 操作中でないときのステータス表示（王手中なら知らせる。手番の始まりのお知らせもここに出す）
    string IdleStatusText
    {
        get
        {
            if (timeStop != null) return TimeStopStatusText;
            string check = !isActivePlayerInCheck ? ""
                : IsShogiBoss && ActiveSide == PlayerType.Player1 ? "【相手の王手！】 王将を逃がすか、魔法で守ろう！"
                : IsShogiBoss ? "【王手をかけた！】"
                : "【王手！】 放っておくと、次の手で王将を取られる！";
            string notice = turnNotice;
            if (RepetitionWarningActive) notice = string.IsNullOrEmpty(notice) ? RepetitionWarningText : notice + "\n" + RepetitionWarningText;
            if (string.IsNullOrEmpty(notice) && ActiveSide == PlayerType.Player1)
            {
                // 棋士戦 EX-HARD：次の援軍までのターン数（GameSystem.ShogiBoss.cs）
                int until = TurnsUntilReinforcement;
                if (until == 0) notice = "次の手番、棋士の持ち駒が 1 枚増える！";
                else if (until > 0) notice = $"棋士の持ち駒まで あと {until} ターン";
            }
            if (string.IsNullOrEmpty(notice)) return check;
            if (string.IsNullOrEmpty(check)) return notice;
            return check + "\n" + notice;
        }
    }

    // 棋士戦で、プレイヤーの手番の局面が千日手の 1 回前（RepeatLimit - 1 回目）か。
    // 千日手は討伐失敗なので、棋士が負けを避けて同じ局面に戻してくるときに、プレイヤーが気づけるようにする
    bool RepetitionWarningActive =>
        IsShogiBoss && Policy.JudgesRepetition && ActiveSide == PlayerType.Player1
        && repetition.LastCount == RepetitionTracker.RepeatLimit - 1;

    const string RepetitionWarningText = "【千日手に注意】 同じ局面にもう一度なると討伐失敗！";

    // 1ターンの終わり（後手の手番が終わったとき。手番交代の前）。
    // 期限切れの炎上を鎮火する。演出を見せてから手番を渡したいもの（世界の終わりの崩壊）は、
    // この直前に roundEndActions（WorldEndCollapse）として行っている
    void OnRoundEnd(int turnNumber)
    {
        Debug.Log($"第{turnNumber}ターン終了");
        if (Cells != null)
        {
            List<Vector2Int> ended = Cells.ExtinguishExpired(turnNumber);
            if (ended.Count > 0) Debug.Log($"{ended.Count} マスの炎が鎮火した");
        }
        ExpireInvincible(turnNumber); // 期限の来た無敵を終える（GameSystem.Invincible.cs）
        RoundEnded?.Invoke(turnNumber);
    }

    // 棋士戦のプレイヤー（王将 1 枚と魔法で戦う）：使える魔法が 1 つでもあれば、王手の逃げ場がなくても詰みにしない
    // （盾・ワープ・壁・ボムなどで守れるかもしれないので、手番を渡す。守れなければ、王手放置として棋士が次の手で王将を取る）。
    // 王手の警告はエナジーに関係なく出す。盤面のシミュレーションの BoardSimulator.CanGuardByMagic と同じ
    bool CanGuardByMagic(PlayerType side)
    {
        if (!Policy.IsSoloKingSeat(side)) return false;
        SkillDeck deck = GetSkillDeck(side);
        if (deck == null) return false;
        foreach (SkillDefinition skill in deck.skills)
        {
            if (skill != null && CanUseSkill(side, skill)) return true;
        }
        return false;
    }

    // 王手を回避できる手（駒の移動・狙撃・持ち駒を打つ）が1つもないか。スキル・駒錬成は判定に含めない
    // 王手放置は禁止していないので、「指せる手」のうち王将が取られなくなる手があるかを調べる
    bool IsCheckmated(PlayerType side)
    {
        GamePiece[] cells = gameBoard.GetBoardData();
        for (int i = 0; i < cells.Length; i++)
        {
            GamePiece piece = cells[i];
            if (piece == null || piece.player != side || piece.isUndead) continue; // アンデッドは持ち主が動かせない
            if (GameHelper.CalcPanelNum(piece.X, piece.Y) != i) continue;          // 巨人は中央のマスで 1 回だけ

            for (int x = 0; x < 9; x++)
            {
                for (int y = 0; y < 9; y++)
                {
                    if (CanPieceMoveTo(piece, x, y) && CheckRules.IsMoveSafe(gameBoard, piece, x, y)) return false;
                }
            }
        }

        // 狙撃（通常の行動なので含める。王手をかけている駒を撃つ・火薬を撃って爆発させる）
        for (int i = 0; i < cells.Length; i++)
        {
            GamePiece sniper = cells[i];
            if (sniper == null || sniper.player != side || !PieceRules.IsSniper(sniper.type)) continue;
            foreach (Vector2Int t in GetSnipeTargets(sniper))
            {
                if (CheckRules.IsSnipeSafe(gameBoard, sniper, t.x, t.y)) return false;
            }
        }

        Player sidePlayer = (side == PlayerType.Player1) ? player1 : player2;
        if (sidePlayer != null)
        {
            foreach (var kvp in sidePlayer.Hand)
            {
                if (kvp.Value <= 0) continue;
                for (int x = 0; x < 9; x++)
                {
                    for (int y = 0; y < 9; y++)
                    {
                        if (CanDropPieceTo(side, kvp.Key, x, y) && CheckRules.IsDropSafe(gameBoard, side, kvp.Key, x, y)) return false;
                    }
                }
            }
        }
        return true;
    }

    // 局面を記録し、千日手（同じ局面が4回）になったら対局を終える
    bool RecordPositionAndCheckRepetition(PlayerType sideToMove, bool inCheck)
    {
        RepetitionOutcome outcome = repetition.Record(BuildPositionKey(sideToMove), sideToMove, inCheck, out PlayerType checkedSide);
        switch (outcome)
        {
            case RepetitionOutcome.PerpetualCheck:
                Debug.Log("連続王手の千日手：王手をかけ続けた側の負け");
                EndGame(checkedSide);
                return true;
            case RepetitionOutcome.Draw:
                Debug.Log("千日手：引き分け");
                isDraw = true;
                currentState = GameState.GameOver;
                return true;
            default:
                return false;
        }
    }

    // 盤面・持ち駒・手番を1つの文字列にする（ポイントは含めない）
    string BuildPositionKey(PlayerType sideToMove)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        foreach (GamePiece piece in gameBoard.GetBoardData())
        {
            if (piece == null)
            {
                sb.Append('.');
                continue;
            }
            sb.Append(piece.player == PlayerType.Player1 ? 'a' : 'b');
            sb.Append((int)piece.type);
            sb.Append(piece.isPromoted ? '+' : '-');
            // 必殺技のチャージ（必要数で頭打ち。チャージが違えば指せる手が違うので別の局面）
            SpecialMove special = GetSpecialMove(piece);
            if (special != null) sb.Append(Mathf.Min(piece.moveCount, special.requiredMoves));
            if (piece.hasShield) sb.Append('s'); // 盾状態（Prototype の hash.js と同じく局面に含める）
            if (piece.hasPhalanx) sb.Append('p'); // ファランクス状態（〃）
            if (piece.isUndead) sb.Append('u');   // アンデッド（〃）
            if (piece.hasWing) sb.Append('w');    // 翼状態（魔法「翼」。〃。鳥は駒の種類でわかる）
            if (piece.hasCounter) sb.Append('c'); // カウンター状態（〃）
            if (PieceRules.IsInvincible(piece)) sb.Append('i').Append(InvincibleRemaining(piece)); // 無敵状態（残りのターン数も。残りが違えば別の局面）
            if (PieceRules.IsCountering(piece)) sb.Append('r'); // 今の決まりのカウンター状態（次の自分の手番まで。〃）
            if (piece.stuckUntil > 0) sb.Append('g').Append(piece.stuckUntil - match.Turn.TurnNumber); // 落とし穴にはまっている（〃。残りのターン数も）
            if (PieceRules.IsGiant(piece)) sb.Append('h').Append(piece.hp); // 巨人の HP（〃。巨人は占める 9 マス全部に入る）
        }
        foreach (Player p in new[] { player1, player2 })
        {
            sb.Append('|');
            if (p == null) continue;
            foreach (PieceType type in PieceRules.HandOrder)
            {
                int num;
                p.Hand.TryGetValue(type, out num);
                sb.Append(num).Append(',');
            }
        }
        sb.Append(sideToMove == PlayerType.Player1 ? '1' : '2');
        gameBoard.Cells.AppendKey(sb); // マスの状態（破壊・炎上・落とし穴・壁と建てた側）も局面に含める
        match.AppendKey(sb);           // 超常魔法の解放・使用・世界の終わり（Prototype の hash.js と同じ）
        return sb.ToString();
    }

    void EndGame(PlayerType winnerPlayer)
    {
        if (IsTutorial)
        {
            EndTutorialBout(BoardZones.Opponent(winnerPlayer), true); // 詰み：終局にしない（GameSystem.Tutorial.cs）
            return;
        }
        winner = winnerPlayer;
        isDraw = false;
        currentState = GameState.GameOver;
    }

    public bool IsPlayer1Turn()
    {
        return currentState == GameState.Player1Turn;
    }

    internal Player PlayerOf(PlayerType type)
    {
        return type == PlayerType.Player1 ? player1 : player2;
    }

    // type が編成した魔法（ルール説明の一覧の印などに使う。なければ null）
    public SkillDeck GetSkillDeck(PlayerType type)
    {
        Player p = PlayerOf(type);
        return p != null ? p.SkillDeck : null;
    }
    private Color originalAmbientColor;
    private bool isAmbientSaved = false;
    private List<GamePiece> highlightedPieces => Seat.HighlightedPieces;

    void SetDarkOverlayActive(bool active)
    {
        // 合戦将棋型：両者が同時に操作するので、片方の選択で画面を暗くしない
        if (IsRealtime) active = false;
        if (darkOverlay != null)
        {
            darkOverlay.SetActive(active);
        }
        else if (active)
        {
            if (!isAmbientSaved)
            {
                originalAmbientColor = RenderSettings.ambientLight;
                isAmbientSaved = true;
                RenderSettings.ambientLight = Color.gray * 0.25f; // 暗転
            }
        }
        else
        {
            if (isAmbientSaved)
            {
                RenderSettings.ambientLight = originalAmbientColor;
                isAmbientSaved = false;
            }
        }
    }

    // 画面を暗くし、関係する駒を光らせる
    void ApplyBoardHighlight(GamePiece selected, List<Vector2Int> movablePos)
    {
        // 1. 暗転
        SetDarkOverlayActive(true);

        // 2. 選択された駒を光らせる
        if (selected != null)
        {
            selected.SetHighlight(true);
            highlightedPieces.Add(selected);
        }

        // 3. 移動可能マスの敵の駒を光らせる
        foreach (var pos in movablePos)
        {
            GamePiece target = gameBoard.GetPieceAt(pos.x, pos.y);
            if (target != null && selected != null && target != selected && PieceRules.CanLandOn(selected, target))
            {
                target.SetHighlight(true);
                highlightedPieces.Add(target);
            }
        }
    }

    // 指定したプレイヤーの王将が盤面にまだ残っているかをチェックする
    private bool IsKingAlive(PlayerType player)
    {
        // 時間停止中に取られる予定の王将は、まだ倒されていない
        if (timeStop != null && timeStop.HasHeldKing(player)) return true;

        // 9x9の盤面をすべてループして探す
        for (int x = 0; x < 9; x++)
        {
            for (int y = 0; y < 9; y++)
            {
                GamePiece p = gameBoard.GetPieceAt(x, y);
                // 自分の駒、かつ王将(King)が見つかったら生存！
                if (p != null && p.player == player && p.type == PieceType.King)
                {
                    return true;
                }
            }
        }
        return false; // 1枚も見つからなければ死亡
    }

    // 暗転とハイライトを解除する
    void ClearBoardHighlight()
    {
        // 駒のハイライト解除
        foreach (var piece in highlightedPieces)
        {
            if (piece != null)
            {
                piece.SetHighlight(false);
            }
        }
        highlightedPieces.Clear();
    }

    private void UpdatePromoteChoiceVisuals()
    {
        if (promoteYesButtonRect != null)
        {
            promoteYesButtonRect.localScale = promoteChoice ? Vector3.one * 1.15f : Vector3.one;
        }
        if (promoteNoButtonRect != null)
        {
            promoteNoButtonRect.localScale = !promoteChoice ? Vector3.one * 1.15f : Vector3.one;
        }
    }
}

enum GameState
{
    Preparation, // ゲームの準備中
    Player1Turn, // プレイヤー1のターン
    Player2Turn,  // プレイヤー2のターン
    GameOver    // ゲームオーバー
}

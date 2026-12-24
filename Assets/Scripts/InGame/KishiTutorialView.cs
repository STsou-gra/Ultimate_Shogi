using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 討伐任務の棋士戦の、魔法スキルのチュートリアル（GameSystem.ShogiBoss.cs の SetupShogiBoss が付ける。棋譜の再生中は付けない）。
//
//  ・対局の始めに（ボス選択から来たときだけ。「もう一度」では出さない）、説明のページを重ねて出す（棋士戦のルール → 魔法スキルとは → 使い方 → この対局の魔法）。
//    → / D / F / Enter / Space（パッド：A・十字キー右・RB）で次へ、← / A（パッド：十字キー左・LB）で前へ、Esc（パッド：B）で閉じる。
//    最後のページで次へ進むと閉じる。開いている間は対局の操作を受け付けない（IsBlockingInput）
//  ・対局中は、場面に合わせて短い助言を画面の左下に数秒出す（操作は止めない）：
//    魔法が初めて使えるようになった・王手をかけられた・初めて対象を選ぶ・初めて魔法を使った・超常魔法が使えるようになった
public class KishiTutorialView : MonoBehaviour
{
    // 開いている間（と閉じた直後の 1 フレーム）は、対局の操作を止める（RulesOverlayView.IsBlockingInput と同じ）
    private static KishiTutorialView active;
    public static bool IsBlockingInput
    {
        get
        {
            if (active == null) return false;
            return active.isOpen || Time.frameCount <= active.closedFrame + 1;
        }
    }

    // 次の棋士戦の始めに説明のページを出すか（ボス選択で棋士を選ぶと true。結果画面の「もう一度」では出さない）
    public static bool ShowIntroNext = true;

    private const float HintSeconds = 7f;
    private const string Accent = "#ffd54a";
    private const string Pink = "#ff80ab";

    private GameSystem gameSystem;
    private BossDef boss;

    private Canvas modalCanvas;
    private TextMeshProUGUI titleText;
    private TextMeshProUGUI bodyText;
    private TextMeshProUGUI pageText;
    private TextMeshProUGUI footText;
    private Button nextButton;
    private TextMeshProUGUI nextLabel;
    private Button prevButton;

    private Canvas hintCanvas;
    private CanvasGroup hintGroup;
    private TextMeshProUGUI hintText;
    private float hintUntil;
    private readonly Queue<string> hintQueue = new Queue<string>();

    private readonly List<(string title, string body)> pages = new List<(string, string)>();
    private int pageIndex;
    private bool isOpen;
    private int closedFrame = -10;
    private bool started;

    // 一度だけ出す助言
    private bool hintAffordable, hintTarget, hintCast, hintTranscendent;
    private int checkHints;
    private int lastCheckTurn = -1;

    public bool IsOpen => isOpen;

    public void Bind(GameSystem system, BossDef def)
    {
        gameSystem = system;
        boss = def;
    }

    void Awake()
    {
        active = this;
    }

    void OnDestroy()
    {
        if (active == this) active = null;
        if (gameSystem != null) gameSystem.ActionExecuting -= OnActionExecuting;
        if (modalCanvas != null) Destroy(modalCanvas.gameObject);
        if (hintCanvas != null) Destroy(hintCanvas.gameObject);
    }

    void Start()
    {
        if (gameSystem == null) gameSystem = GetComponent<GameSystem>();
        if (gameSystem == null || boss == null)
        {
            enabled = false;
            return;
        }
        RuntimeUi.EnsureEventSystem();
        BuildPages();
        BuildModal();
        BuildHint();
        gameSystem.ActionExecuting += OnActionExecuting;
        started = true;
        if (ShowIntroNext)
        {
            ShowIntroNext = false;
            Open();
        }
        else Hint($"魔法スキルの説明は、ルール説明（{RulesKey}）の「魔法スキル」「討伐任務」のページでいつでも見られます。");
    }

    // ------------------------------------------------------------
    //  説明のページ
    // ------------------------------------------------------------

    static bool Pad => PadInput.ShowPadLabelsFor(-1);

    // ルール説明を開くボタン・キーの表示名
    static string RulesKey => Pad ? $"{PadInput.Name(PadInput.Button.Menu)} → ルール説明" : "Tab";

    void BuildPages()
    {
        pages.Clear();
        GameModeDef mode = gameSystem != null ? gameSystem.Policy.Mode : GameModes.ShogiRaid;
        int energy = mode.TurnEnergy(PlayerType.Player1);
        bool forge = gameSystem != null && gameSystem.ForgeRecipes.Count > 0; // NORMAL で展示の設定が錬成を許したとき
        string level = KishiLevels.Label(mode.KishiLevel);
        string forgeRule = forge
            ? $"取った駒は持ち駒になりませんが、<color={Accent}>錬成</color>で特殊な駒を作って打てます（{ForgeNames()}）。\n"
            : "錬成はできず、取った駒は持ち駒になりません。\n";
        string levelRule = mode.KishiLevel >= KishiLevels.ExHard
            ? $"\n<color={Pink}>EX-HARD</color>：棋士は {mode.KishiReinforceEvery} ターンごとに援軍の駒を 1 枚もらい、ふだんの手とは別に打ってきます（王手になるマスには打たない）。"
            : mode.KishiLevel >= KishiLevels.Hard ? $"\n<color={Pink}>HARD</color>：棋士は NORMAL よりじっくり考えて指してきます。" : "";
        string forgeKey = Pad ? $"錬成：<color={Accent}>Y で錬成メニュー</color> → LB・RB で駒を選んで A → 光っているマスで A" : $"錬成：<color={Accent}>H で錬成メニュー</color> → A・D で駒を選んで F → 光っているマスで F";

        pages.Add(($"棋士戦のルール（{level}）",
            $"相手は<color={Accent}>{boss.Name}</color>。本将棋の初期配置の 20 枚で、<color={Accent}>本将棋のとおりに指す強敵</color>です（魔法・錬成は使わない。取った駒は持ち駒にして打ってくる）。\n\n" +
            $"あなたの駒は<color={Pink}>王将 1 枚だけ</color>。" + forgeRule +
            (forge ? $"戦う手段は「<color={Accent}>王将の移動</color>」「<color={Accent}>魔法スキル</color>」「<color={Accent}>錬成</color>」の 3 つです。\n\n" : $"戦う手段は「<color={Accent}>王将の移動</color>」と「<color={Accent}>魔法スキル</color>」の 2 つです。\n\n") +
            "勝ち：棋士の王将を詰ませる・取る\n" +
            "負け：あなたの王将が詰む・取られる（千日手は引き分け）\n\n" +
            "ルールは本将棋と同じ手番制。王手を放置することもできますが、放置した王将は取られます。" +
            (mode.KingShieldCooldown > 0 ? $"\n<color={Accent}>王将の盾</color>は、割られると <color={Accent}>{mode.KingShieldCooldown} ターン</color>張り直せません。" : "") + levelRule));

        pages.Add(("魔法スキルとは",
            $"魔法スキルは、<color={Accent}>エナジーを払って使う特別な行動</color>です。駒が王将 1 枚でも、魔法で守り・攻め・盤面を変えられます。\n\n" +
            $"・エナジーは<color={Accent}>あなたの手番の始めに +{energy}</color>。駒を取るとさらに増えます（{mode.CaptureEnergyText(PlayerType.Player1)}）。今の値は右のパネルに出ます。\n" +
            "・編成で選んだ魔法が画面の左の一覧に並びます（名前とコスト）。<color=#ff6b6b>地が赤い行＝今使える</color>。黒い行はエナジー不足か、今は対象がない魔法です。\n" +
            "・魔法には 3 つのランクがあります：通常魔法・必殺魔法・超常魔法。\n" +
            $"・<color={Pink}>超常魔法</color>は 1 対局に 1 回だけの切り札。ふだんは解放条件がありますが、<color={Accent}>この戦いでは最初から解放済み</color>です。"));

        // 魔法はほかのボスと同じメニュー（X → LB・RB で選んで A。GameSystem.DirectKing.cs）
        pages.Add(("魔法の使い方", Pad
            ? $"1. 自分の手番に <color={Accent}>X で魔法メニュー</color>を開き、<color={Accent}>LB・RB</color> で魔法を選んで <color={Accent}>A</color> で決定。\n" +
              "    もう一度 X か B で閉じる。画面の左の一覧の行をクリックしても使えます。\n\n" +
              $"2. 盾・翼は、決定するとすぐ<color={Accent}>王将にかかります</color>。剣・ボムは、発動する向きを<color={Accent}>{(Pad ? "十字キー" : "W A S D・矢印")}</color>で選びます（斜めも）。ワープ・弓矢は行き先（射る相手）、壁・隕石・破壊砲・ブラックホールは使うマスを選びます。\n" +
              $"    光っているマスにカーソルを合わせて <color={Accent}>A</color> で決定。B で魔法の選び直し（エナジーは減りません）。\n\n" +
              $"3. 「<color={Accent}>手番を使う</color>」魔法は、駒を動かす代わりになります（使うと相手の番）。\n" +
              $"    「<color={Accent}>手番を使わない</color>」魔法は、使ったあとも続けて王将を動かせます。\n\n" +
              $"カーソル：{PadInput.DirName}・左スティック　王将を動かす：王将で A → 光っているマスで A" + (forge ? "\n" + forgeKey : "")
            : $"1. 自分の手番に <color={Accent}>E で魔法メニュー</color>を開き、<color={Accent}>A・D（← →）</color>で魔法を選んで <color={Accent}>F</color> で決定。\n" +
              "    もう一度 E か Space で閉じる。画面の左の一覧の行をクリックしても使えます。\n\n" +
              $"2. 盾・翼は、決定するとすぐ<color={Accent}>王将にかかります</color>。剣・ボムは、発動する向きを<color={Accent}>{(Pad ? "十字キー" : "W A S D・矢印")}</color>で選びます（斜めも）。ワープ・弓矢は行き先（射る相手）、壁・隕石・破壊砲・ブラックホールは使うマスを選びます。\n" +
              $"    光っているマスにカーソルを合わせて <color={Accent}>F</color> で決定。Space で魔法の選び直し（エナジーは減りません）。\n\n" +
              $"3. 「<color={Accent}>手番を使う</color>」魔法は、駒を動かす代わりになります（使うと相手の番）。\n" +
              $"    「<color={Accent}>手番を使わない</color>」魔法は、使ったあとも続けて王将を動かせます。\n\n" +
              "カーソル：W A S D・矢印　王将を動かす：王将で F → 光っているマスで F" + (forge ? "\n" + forgeKey : "")));

        pages.Add(("この対局の魔法", DeckSummary()));
    }

    // 錬成できる駒の名前（「火薬・狙撃手・鳥・巨人」など）
    string ForgeNames()
    {
        List<string> names = new List<string>();
        foreach (ForgeRecipe r in gameSystem.ForgeRecipes)
        {
            if (r != null) names.Add(PieceNames.Full(r.pieceType));
        }
        return string.Join("・", names);
    }

    // 先手の魔法の一覧と、戦い方のヒント
    string DeckSummary()
    {
        StringBuilder sb = new StringBuilder();
        SkillDeck deck = gameSystem.GetSkillDeck(PlayerType.Player1);
        int n = 0;
        if (deck != null)
        {
            for (int i = 0; i < deck.skills.Count; i++)
            {
                SkillDefinition s = deck.skills[i];
                if (s == null || s.debugOnly) continue;
                string turn = s.EndsTurn ? "手番を使う" : "手番を使わない";
                sb.Append($"<color={Accent}>{s.skillName}</color>  <size=80%>{SkillRanks.Label(s.rank)}・コスト {s.cost}・{turn}</size>\n");
                sb.Append($"<size=85%>{Lead(s.description)}</size>\n");
                n++;
            }
        }
        if (n == 0) sb.Append("魔法が編成されていません。\n");
        sb.Append($"\n<color={Pink}>戦い方のヒント</color>\n");
        sb.Append("<size=85%>・王手をかけられたら、王将を逃がすか、ワープ・壁・盾などの魔法で守る。\n");
        sb.Append("・剣・ボム・隕石・破壊砲・ブラックホールで棋士の駒を減らし、守りの薄くなった王将を狙う。\n");
        sb.Append("・エナジーは毎手番たまる。急がず、ここぞという場面で大きな魔法を使おう。\n");
        sb.Append($"・ルール説明（{RulesKey}）でいつでも魔法の詳しい説明を見られる。</size>");
        return sb.ToString();
    }

    // 説明の書き出し（最初の「。」まで。長ければ切る）
    static string Lead(string description)
    {
        if (string.IsNullOrEmpty(description)) return "";
        string t = description.Replace("\n", " ").Trim();
        int dot = t.IndexOf('。');
        if (dot >= 0) t = t.Substring(0, dot + 1);
        if (t.Length > 70) t = t.Substring(0, 69) + "…";
        return t;
    }

    void BuildModal()
    {
        TMP_FontAsset font = RuntimeUi.LoadFont();
        TMP_FontAsset display = RuntimeUi.LoadDisplayFont();
        modalCanvas = RuntimeUi.CreateCanvas("KishiTutorialCanvas", null, 900);

        // 枠の外は暗くして、クリックを止める（盤・魔法ボタンを押せないように）
        Image dim = RuntimeUi.CreatePanel("Dim", modalCanvas.transform, RuntimeUi.DimColor, false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);

        Image box = RuntimeUi.CreatePanel("Box", modalCanvas.transform, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1440f, 900f));

        TextMeshProUGUI badge = RuntimeUi.CreateText("Badge", box.transform, $"討伐任務：{boss.Name}　魔法スキルのチュートリアル", 26f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.Left, font);
        RuntimeUi.Place(badge.rectTransform, new Vector2(0f, 1f), new Vector2(48f, 30f), new Vector2(900f, 40f));

        titleText = RuntimeUi.CreateText("Title", box.transform, "", 54f, Color.white, TextAlignmentOptions.Left, display);
        titleText.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(48f, 76f), new Vector2(1000f, 70f));

        pageText = RuntimeUi.CreateText("Page", box.transform, "", 28f, RuntimeUi.WithAlpha(Color.white, 0.7f), TextAlignmentOptions.Right, font);
        RuntimeUi.Place(pageText.rectTransform, new Vector2(1f, 1f), new Vector2(48f, 88f), new Vector2(200f, 40f));

        bodyText = RuntimeUi.CreateText("Body", box.transform, "", 30f, Color.white, TextAlignmentOptions.TopLeft, font);
        bodyText.fontStyle = FontStyles.Normal;
        bodyText.lineSpacing = 8f;
        bodyText.enableAutoSizing = true;
        bodyText.fontSizeMin = 20f;
        bodyText.fontSizeMax = 30f;
        bodyText.overflowMode = TextOverflowModes.Truncate;
        RuntimeUi.Stretch(bodyText.rectTransform, new Vector2(48f, 150f), new Vector2(-48f, -170f));

        prevButton = RuntimeUi.CreateButton("Prev", box.transform, RuntimeUi.GrayButton, "◀ 前へ", 32f, display, out _);
        RuntimeUi.Place((RectTransform)prevButton.transform, new Vector2(0f, 0f), new Vector2(48f, 56f), new Vector2(240f, 72f));
        prevButton.onClick.AddListener(() => { ShowPage(pageIndex - 1); RuntimeUi.ClearUiSelection(); });

        nextButton = RuntimeUi.CreateButton("Next", box.transform, RuntimeUi.ArcadeRed, "次へ ▶", 32f, display, out nextLabel);
        RuntimeUi.Place((RectTransform)nextButton.transform, new Vector2(1f, 0f), new Vector2(48f, 56f), new Vector2(300f, 72f));
        nextButton.onClick.AddListener(() => { Next(); RuntimeUi.ClearUiSelection(); });

        Button skip = RuntimeUi.CreateButton("Skip", box.transform, RuntimeUi.GrayButton, "説明を閉じる", 26f, display, out _);
        RuntimeUi.Place((RectTransform)skip.transform, new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(260f, 60f));
        skip.onClick.AddListener(() => { Close(); RuntimeUi.ClearUiSelection(); });

        footText = RuntimeUi.CreateText("Foot", box.transform, "", 22f, RuntimeUi.WithAlpha(Color.white, 0.6f), TextAlignmentOptions.Center, font);
        footText.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(footText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(1200f, 34f));

        modalCanvas.gameObject.SetActive(false);
    }

    void BuildHint()
    {
        TMP_FontAsset font = RuntimeUi.LoadFont();
        hintCanvas = RuntimeUi.CreateCanvas("KishiHintCanvas", null, 150);
        // 助言はクリックを止めない（盤・ボタンの操作を邪魔しない）
        hintCanvas.GetComponent<GraphicRaycaster>().enabled = false;
        hintGroup = hintCanvas.gameObject.AddComponent<CanvasGroup>();
        hintGroup.blocksRaycasts = false;
        hintGroup.interactable = false;

        Image box = RuntimeUi.CreatePanel("HintBox", hintCanvas.transform, RuntimeUi.WithAlpha(RuntimeUi.ArcadeInk, 0.92f), true);
        box.raycastTarget = false;
        // 画面の左下（魔法の一覧と説明欄の下・「棋譜」「ルール」のボタンの上）。盤（手前の王将）に重ならないように
        RuntimeUi.Place(box.rectTransform, new Vector2(0f, 0f), new Vector2(14f, 200f), new Vector2(360f, 250f));

        TextMeshProUGUI head = RuntimeUi.CreateText("Head", box.transform, "魔法のヒント", 22f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.TopLeft, font);
        RuntimeUi.Place(head.rectTransform, new Vector2(0f, 1f), new Vector2(16f, 10f), new Vector2(320f, 30f));

        hintText = RuntimeUi.CreateText("HintText", box.transform, "", 24f, Color.white, TextAlignmentOptions.TopLeft, font);
        hintText.fontStyle = FontStyles.Normal;
        hintText.enableAutoSizing = true;
        hintText.fontSizeMin = 16f;
        hintText.fontSizeMax = 24f;
        RuntimeUi.Stretch(hintText.rectTransform, new Vector2(16f, 12f), new Vector2(-16f, -44f));

        hintGroup.alpha = 0f;
    }

    void Open()
    {
        if (modalCanvas == null) return;
        isOpen = true;
        modalCanvas.gameObject.SetActive(true);
        ShowPage(0);
    }

    void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        closedFrame = Time.frameCount;
        modalCanvas.gameObject.SetActive(false);
        Hint(Pad ? "まずは王将を動かしてみよう（十字キー・左スティックでカーソル → A → 光っているマスで A）。魔法は X で魔法メニュー → LB・RB で選んで A。"
                 : "まずは王将を動かしてみよう（王将で F → 光っているマスで F）。魔法は E で魔法メニュー → A・D で選んで F（左の一覧をクリックしても使える）。");
    }

    void Next()
    {
        if (pageIndex >= pages.Count - 1) Close();
        else ShowPage(pageIndex + 1);
    }

    void ShowPage(int index)
    {
        pageIndex = Mathf.Clamp(index, 0, pages.Count - 1);
        titleText.text = pages[pageIndex].title;
        bodyText.text = pages[pageIndex].body;
        pageText.text = $"{pageIndex + 1} / {pages.Count}";
        prevButton.gameObject.SetActive(pageIndex > 0);
        bool last = pageIndex == pages.Count - 1;
        nextLabel.text = last ? "対局を始める ▶" : "次へ ▶";
        footText.text = Pad ? "A・十字キー右：次へ　十字キー左：前へ　B：閉じる"
                            : "→・F・Enter・Space：次へ　←：前へ　Esc：閉じる";
    }

    // ------------------------------------------------------------
    //  毎フレーム：説明のページの操作・場面の助言
    // ------------------------------------------------------------

    void Update()
    {
        if (!started) return;
        if (isOpen)
        {
            UpdateModal();
            return;
        }
        if (gameSystem.IsUserPaused)
        {
            hintUntil += Time.unscaledDeltaTime; // 一時停止中は、出ている助言の残り時間を減らさない
            return;
        }
        if (RulesOverlayView.IsBlockingInput || KifuMenuView.IsBlockingInput) return;
        WatchSituations();
        UpdateHint();
    }

    void UpdateModal()
    {
        if (RulesOverlayView.IsBlockingInput) return; // ルール説明を上に開いている間は、そちらの操作
        Keyboard k = Keyboard.current;
        bool next = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame
                                   || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame))
                    || PadInput.MenuRight || PadInput.MenuOk;
        bool prev = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft;
        bool close = (k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack;
        if (close) Close();
        else if (next) Next();
        else if (prev) ShowPage(pageIndex - 1);
    }

    bool PlayerCanAct => gameSystem.IsInTurn && gameSystem.ActiveSide == PlayerType.Player1 && !gameSystem.IsResolvingAction && !gameSystem.IsReplaying;

    void WatchSituations()
    {
        if (!PlayerCanAct) return;

        // 王手をかけられた（王将を逃がすか、魔法で守る）
        int turn = gameSystem.Match != null ? gameSystem.Match.Turn.TurnNumber : 0;
        if (gameSystem.ActivePlayerInCheck && turn != lastCheckTurn)
        {
            lastCheckTurn = turn;
            if (checkHints < 3)
            {
                checkHints++;
                string guard = GuardMagicNames();
                Hint(guard.Length > 0
                    ? $"<color={Pink}>王手！</color> 王将を逃がすか、魔法で守ろう：{guard}。逃げ場がなく守れなければ詰み。"
                    : $"<color={Pink}>王手！</color> 王将を逃がそう。駒を取れるなら取るのも手。逃げ場がなければ詰み。", true);
            }
        }

        SkillDeck deck = gameSystem.GetSkillDeck(PlayerType.Player1);
        if (deck == null) return;
        for (int i = 0; i < deck.skills.Count; i++)
        {
            SkillDefinition s = deck.skills[i];
            if (s == null || !gameSystem.CanUseSkill(PlayerType.Player1, s)) continue;
            if (!hintAffordable)
            {
                hintAffordable = true;
                Hint(Pad ? $"魔法「{s.skillName}」が使えます！ X で魔法メニューを開き、LB・RB で選んで A で発動（一覧の行の地が赤ければ使える）。"
                         : $"魔法「{s.skillName}」が使えます！ E で魔法メニューを開き、A・D で選んで F で発動（一覧の行の地が赤ければ使える）。");
            }
            if (!hintTranscendent && s.rank == SkillRank.Transcendent)
            {
                hintTranscendent = true;
                Hint($"<color={Pink}>超常魔法「{s.skillName}」</color>が使えます。1 対局に 1 回だけの切り札。ここぞという場面で！");
            }
        }

        if (!hintTarget && gameSystem.IsSelectingSkillTarget && !gameSystem.IsSelectingSpecialTarget)
        {
            hintTarget = true;
            if (gameSystem.IsAimingDirection)
            {
                Hint(Pad ? "十字キー・左スティックで発動する向きを選び（斜めも）、A で発動。B で魔法の選び直し（エナジーは減らない）。"
                         : "W A S D・矢印で発動する向きを選び（同時押しで斜め）、F で発動。Space で魔法の選び直し（エナジーは減らない）。", true);
            }
            else Hint(Pad ? "光っているマスにカーソルを合わせて A で決定。B で魔法の選び直し（エナジーは減らない）。LB・RB で向きを変える。"
                     : "光っているマスにカーソルを合わせて F で決定。Space で魔法の選び直し（エナジーは減らない）。R で向きを変える。", true);
        }
    }

    // 王手のときに守りに使える魔法（この対局の編成にあるもの）
    string GuardMagicNames()
    {
        SkillDeck deck = gameSystem.GetSkillDeck(PlayerType.Player1);
        if (deck == null) return "";
        List<string> names = new List<string>();
        foreach (SkillDefinition s in deck.skills)
        {
            if (s == null) continue;
            string id = s.Id;
            if (s.effect is ShieldEffect && gameSystem.KingShieldWait(PlayerType.Player1) > 0) continue; // 王将の盾が割れて、まだ張り直せない
            if (id == "Warp" || id == "Wall" || id == "Shield" || id == "Wing" || id == "TimeStop" || id == "Sword" || id == "Bomb" || id == "Bow" || id == "Cannon" || id == "Meteor" || id == "BlackHole" || id == "Invincible")
            {
                names.Add(gameSystem.CanUseSkill(PlayerType.Player1, s) ? $"<color={Accent}>{s.skillName}</color>" : s.skillName);
            }
        }
        return string.Join("・", names);
    }

    void OnActionExecuting(MatchAction a)
    {
        if (a == null || a.type != MatchActionType.Magic || hintCast) return;
        if (a.Owner.HasValue && a.Owner.Value != PlayerType.Player1) return;
        hintCast = true;
        SkillDefinition s = FindDeckSkill(a.skill);
        if (s == null) return;
        Hint(s.EndsTurn
            ? $"「{s.skillName}」は手番を使う魔法。使ったので棋士の番になります。"
            : $"「{s.skillName}」は手番を使わない魔法。続けて王将を動かせます（もう 1 つ魔法を使ってもよい）。", true);
    }

    SkillDefinition FindDeckSkill(string id)
    {
        SkillDeck deck = gameSystem.GetSkillDeck(PlayerType.Player1);
        if (deck == null || string.IsNullOrEmpty(id)) return null;
        foreach (SkillDefinition s in deck.skills)
        {
            if (s != null && s.Id == id) return s;
        }
        return null;
    }

    // ------------------------------------------------------------
    //  助言の枠（画面の左下。数秒で消える。重なったら順に出す）
    // ------------------------------------------------------------

    void Hint(string text, bool urgent = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (urgent)
        {
            hintQueue.Clear();
            ShowHint(text);
            return;
        }
        if (hintGroup == null || Time.unscaledTime >= hintUntil) ShowHint(text);
        else hintQueue.Enqueue(text);
    }

    void ShowHint(string text)
    {
        if (hintText == null) return;
        hintText.text = text;
        hintUntil = Time.unscaledTime + HintSeconds;
        hintGroup.alpha = 1f;
    }

    void UpdateHint()
    {
        if (hintGroup == null) return;
        if (!gameSystem.IsInTurn)
        {
            hintGroup.alpha = 0f; // 対局が終わったら消す
            hintQueue.Clear();
            return;
        }
        if (Time.unscaledTime < hintUntil)
        {
            hintGroup.alpha = Mathf.Clamp01((hintUntil - Time.unscaledTime) / 0.4f);
            return;
        }
        if (hintQueue.Count > 0) ShowHint(hintQueue.Dequeue());
        else hintGroup.alpha = 0f;
    }
}

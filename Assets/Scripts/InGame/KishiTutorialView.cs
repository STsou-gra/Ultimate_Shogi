using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 討伐任務の棋士戦の、始めの説明と対局中の助言（GameSystem.ShogiBoss.cs の SetupShogiBoss が付ける。棋譜の再生中は付けない）。
//
//  ・対局の始めに（ボス選択から来たときだけ。「もう一度」では出さない）、説明のページを重ねて出す（勝ち方と操作 → この対局の魔法）。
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
    private System.Func<string> hint; // 出ている助言（文を作る関数。使う機器が替わったら作り直す）
    private readonly Queue<System.Func<string>> hintQueue = new Queue<System.Func<string>>();

    private readonly List<(string title, string body)> pages = new List<(string, string)>();
    private int pageIndex;
    private bool isOpen;
    private bool builtPad; // ページを作ったときの、案内の出し分け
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
        else Hint(() => $"魔法の説明は {RulesKey} で見られる。");
    }

    // ------------------------------------------------------------
    //  説明のページ
    // ------------------------------------------------------------

    static bool Pad => PadInput.ShowPadLabelsFor(-1);

    // ルール説明を開くボタン・キーの表示名
    static string RulesKey => Pad ? $"{PadInput.Name(PadInput.Button.Menu)} →「ルール説明」" : "Tab";

    static string Em(string text) => $"<color={Accent}>{text}</color>";

    // 操作のひとこと：「F」「E → A・D で選んで F」など（キーの名前は、この対局の席の割り当てから）
    static string KeyOf(SeatAction a) => SeatKeys.ShogiRaid.LabelOf(a);
    static string MoveHow => $"王将で {Em(KeyOf(SeatAction.Ok))} → 光っているマスで {Em(KeyOf(SeatAction.Ok))}";
    static string MenuHow(SeatAction menu) => $"{Em(KeyOf(menu))} → {Em(SeatKeys.ShogiRaid.MenuCycleLabel)} で選んで {Em(KeyOf(SeatAction.Ok))}";

    // 始めの説明は 2 ページだけ（勝ち方と操作・この対局の魔法）。細かい決まりは、ルール説明と実際の対局で
    void BuildPages()
    {
        pages.Clear();
        builtPad = Pad;
        GameModeDef mode = gameSystem != null ? gameSystem.Policy.Mode : GameModes.ShogiRaid;
        bool forge = gameSystem != null && gameSystem.ForgeRecipes.Count > 0; // NORMAL で展示の設定が錬成を許したとき

        pages.Add(($"{boss.Name}戦　{KishiLevels.Label(mode.KishiLevel)}",
            $"<size=120%>{Em("王将 1 枚")}と{Em("魔法")}{(forge ? $"と{Em("錬成駒")}" : "")}で、本将棋の達人に挑め！</size>\n\n" +
            $"{Em("勝ち")}：棋士の王将を取る・詰ませる\n" +
            $"<color={Pink}>負け</color>：あなたの王将が取られる・詰む\n\n" +
            $"・1 手ずつ交互に指す。{Em("魔法を使うのも 1 手")}\n" +
            $"・エナジーは{Em($"自分の番ごとに +{mode.TurnEnergy(PlayerType.Player1)}")}。駒を取るとさらに増える\n" +
            (mode.KishiLevel >= KishiLevels.ExHard ? $"・棋士は<color={Pink}> {mode.KishiReinforceEvery} ターンごとに持ち駒が増える</color>\n" : "") +
            $"\n王将を動かす　{MoveHow}\n" +
            $"魔法を使う　　{MenuHow(SeatAction.MagicMenu)}" +
            (forge ? $"\n駒を錬成する　{MenuHow(SeatAction.ForgeMenu)}" : "")));

        pages.Add(("この対局の魔法", DeckSummary(mode)));
    }

    // 先手の魔法の一覧（名前・コスト・ひとこと）
    string DeckSummary(GameModeDef mode)
    {
        StringBuilder sb = new StringBuilder();
        SkillDeck deck = gameSystem.GetSkillDeck(PlayerType.Player1);
        for (int i = 0; deck != null && i < deck.skills.Count; i++)
        {
            SkillDefinition s = deck.skills[i];
            if (s == null || s.debugOnly) continue;
            string note = s.effect is ShieldEffect && mode.KingShieldCooldown > 0 ? $"（割られると {mode.KingShieldCooldown} ターン張り直せない）"
                : s.rank == SkillRank.Transcendent ? "（1 対局に 1 回だけ）" : "";
            sb.Append($"{Em(s.skillName)}<size=80%>（{s.cost}）</size>　{RulesBook.RaidMagicText(s, true) ?? s.description}<size=80%>{note}</size>\n");
        }
        sb.Append("\n<size=85%>（　）は使うエナジー。画面の左の一覧で、<color=#ff6b6b>赤い魔法</color>が今使える。</size>");
        return sb.ToString();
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

        TextMeshProUGUI badge = RuntimeUi.CreateText("Badge", box.transform, "討伐任務", 26f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.Left, font);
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
        Hint(() => $"移動：{MoveHow}\n魔法：{MenuHow(SeatAction.MagicMenu)}");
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
        footText.text = Pad ? "A：次へ　　B：閉じる" : "Enter：次へ　　Esc：閉じる";
    }

    // ------------------------------------------------------------
    //  毎フレーム：説明のページの操作・場面の助言
    // ------------------------------------------------------------

    void Update()
    {
        if (!started) return;
        if (builtPad != Pad) // 使う機器が替わった：キーの名前を書き直す
        {
            BuildPages();
            if (isOpen) ShowPage(pageIndex);
            if (hint != null && hintText != null) hintText.text = hint();
        }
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
                Hint(() => guard.Length > 0
                    ? $"<color={Pink}>王手！</color> 逃げるか、魔法で守ろう！\n{guard}"
                    : $"<color={Pink}>王手！</color> 王将を逃がそう！", true);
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
                Hint(() => $"魔法「{s.skillName}」が使える！\n{MenuHow(SeatAction.MagicMenu)}");
            }
            if (!hintTranscendent && s.rank == SkillRank.Transcendent)
            {
                hintTranscendent = true;
                Hint(() => $"<color={Pink}>超常魔法「{s.skillName}」</color>が使える！\n1 対局に 1 回だけの切り札");
            }
        }

        if (!hintTarget && gameSystem.IsSelectingSkillTarget && !gameSystem.IsSelectingSpecialTarget)
        {
            hintTarget = true;
            if (gameSystem.IsAimingDirection)
            {
                Hint(() => $"{Em(SeatKeys.ShogiRaid.MoveLabel)} で向きを選んで {Em(KeyOf(SeatAction.Ok))}\n{Em(KeyOf(SeatAction.Cancel))}：選び直す", true);
            }
            else Hint(() => $"光っているマスで {Em(KeyOf(SeatAction.Ok))}\n{Em(KeyOf(SeatAction.Cancel))}：選び直す", true);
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
        Hint(() => s.EndsTurn
            ? "魔法を使うのも 1 手。次は棋士の番"
            : "まだあなたの番。続けて動ける！", true);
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

    void Hint(System.Func<string> text, bool urgent = false)
    {
        if (text == null) return;
        if (urgent)
        {
            hintQueue.Clear();
            ShowHint(text);
            return;
        }
        if (hintGroup == null || Time.unscaledTime >= hintUntil) ShowHint(text);
        else hintQueue.Enqueue(text);
    }

    void ShowHint(System.Func<string> text)
    {
        if (hintText == null) return;
        hint = text;
        hintText.text = text();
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

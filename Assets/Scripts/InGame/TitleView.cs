using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// タイトル画面（Prototype の src/scenes/TitleScene.js）。GameTitle シーンに置く。起動したとき・結果画面の「タイトルへ」で開き、遊ぶモードを選ぶ。
//  ・通常対局：2人で対戦・CPU と対戦 → 対戦モードの画面（ModeSelect シーン）へ
//  ・討伐任務：ボスバトル → ボス選択の画面（BossSelect シーン）へ
//  ・下のボタン：「ルール」（RulesOverlayView。Tab キーでも開く）・「棋譜を読み込んで再生」（ファイルを選んで、対局のシーンで最初から再生する）・
//    「クレジット」（CreditsOverlayView。使っているフォント・アイコン・ライブラリとライセンス。パッドの Y・キーボードの C でも開く。ボタンは実行時に「棋譜」のボタンを写して作る）
//  ・操作：マウス、またはキーボード・パッド（十字キー・← → ↑ ↓ で選ぶ・Enter / Space / A で決定）。一番下のカードから ↓ で下のボタンへ移る。前回選んだモードにカーソルを合わせて開く
//  ・展示の「討伐任務だけ」（ExhibitionConfig.raidOnly）：討伐任務のカードだけを出し、すぐに遊ぶ・通常対局・棋譜の再生は隠す
// 画面の部品（ロゴ・モードのカード・ボタン）はシーンのヒエラルキーに置いてあり、このクラスは参照して動かすだけ。背景とロゴの動きは TitleMotion。
// 画面の文字はできるだけ少なくする（モードの説明の文は出さない。遊び方は「ルール」で読める）
public class TitleView : MonoBehaviour
{
    public const string SceneName = SceneNames.Title;

    const float FocusSlide = -36f; // 選んでいるカードを左へ少し出す
    const float OnlyCardY = -170f; // カードが 1 枚だけのときの高さ（ロゴの右端に重ならない高さ）

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private CanvasGroup group;        // 開く演出（フェードイン）
    [SerializeField] private TitleModeCard[] cards;    // モードのカード（上（左）から順に）
    [SerializeField] private Button rulesButton;
    [SerializeField] private Button kifuButton;
    [SerializeField] private TextMeshProUGUI message;  // 棋譜の再生の結果など
    [SerializeField] private RulesOverlayView rules;

    // 前回選んだモード（この起動の間だけ覚える。Prototype の showTitle の prev）
    public static string LastMode { get; set; } = "versus";

    readonly List<Vector2> cardHome = new List<Vector2>();
    readonly List<float> cardSlide = new List<float>();
    int focus;     // 0〜：カード（とクイックスタート）。FocusCount〜：下のボタン（footer）
    int lastUpper; // 下のボタンから ↑ で戻るところ
    int openedFrame;
    float time;
    float chosenTime = -1f; // 決定した瞬間の演出
    bool leaving;

    // 展示のクイックスタート（ExhibitionConfig.quickStart）：「▶ すぐに遊ぶ」のボタン。カーソルの位置は cards.Length（カードの次）
    Button quickButton;
    TextMeshProUGUI quickSub;
    bool HasQuick => quickButton != null;
    int QuickIndex => cards.Length;
    int FocusCount => cards.Length + (HasQuick ? 1 : 0);

    // クレジット・ライセンスの画面（Awake で作る）
    CreditsOverlayView credits;
    Button creditsButton;

    // 下のバーのボタン（左から順に。出ているものだけ）と、選んでいないときの見た目
    class FooterButton
    {
        public Button Button;
        public Color Color;
        public Outline Line;
        public Color LineColor;
        public Vector2 LineDistance;
    }
    readonly List<Button> footer = new List<Button>();
    readonly List<FooterButton> footerLooks = new List<FooterButton>();
    int FooterFocus => focus - FocusCount; // 選んでいる下のボタン（負なら、カードを選んでいる）

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        if (ExhibitionConfig.RaidOnly) KeepRaidCardOnly();
        for (int i = 0; i < cards.Length; i++)
        {
            int index = i;
            TitleModeCard card = cards[i];
            cardHome.Add(card.Rect.anchoredPosition);
            cardSlide.Add(0f);
            card.Button.onClick.AddListener(() => Choose(index));
            card.Entered = () =>
            {
                if (IsCovered || focus == index) return;
                focus = index;
                Refresh();
            };
        }
        if (rulesButton != null) rulesButton.onClick.AddListener(OpenRules);
        if (kifuButton != null) kifuButton.onClick.AddListener(ReplayKifu);
        if (message != null) message.text = KifuSession.LastReplayResult ?? "";
        if (!ExhibitionConfig.RaidOnly) BuildQuickStart();
        BuildCredits();
        CollectFooter();
        // 展示：はじめは「▶ すぐに遊ぶ」にカーソル（Enter 1 回で対局が始まる）
        focus = HasQuick ? QuickIndex : Mathf.Max(0, System.Array.FindIndex(cards, c => c.ModeId == LastMode));
        if (group != null) group.alpha = 0f;
        Refresh();
    }

    // 展示の「討伐任務だけ」：討伐任務のカードだけを残し、ほかのカードは隠す（討伐任務のカードがシーンになければ何もしない）
    void KeepRaidCardOnly()
    {
        TitleModeCard raid = System.Array.Find(cards, c => c != null && c.ModeId == "raid");
        if (raid == null) return;
        foreach (TitleModeCard c in cards)
        {
            if (c != null && c != raid) c.gameObject.SetActive(false);
        }
        cards = new[] { raid };
        raid.Rect.anchoredPosition = new Vector2(raid.Rect.anchoredPosition.x, OnlyCardY);
    }

    // ------------------------------------------------------------
    //  毎フレーム
    // ------------------------------------------------------------

    // ルール説明・クレジットが開いている間・ほかの画面へ移る間は、キーを読まない
    bool IsCovered => leaving || SceneTransition.IsLeaving || RulesOverlayView.IsBlockingInput || CreditsOverlayView.IsBlockingInput;

    void Update()
    {
        float dt = Time.unscaledDeltaTime;
        time += dt;
        Animate(dt);

        Keyboard k = Keyboard.current;
        if (Time.frameCount == openedFrame || IsCovered || FocusCount == 0) return;
        if ((k != null && k.cKey.wasPressedThisFrame) || PadInput.Pressed(PadInput.Button.Y))
        {
            OpenCredits();
            return;
        }
        // カードは縦に並ぶので ↑ ↓ でも選べる（← → は今までどおり）。下のボタンへは ↓。パッドは十字キー・左スティックで選んで A
        bool left = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft;
        bool right = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight;
        bool up = (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp;
        bool down = (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown;
        if (up) MoveVertical(-1);
        else if (down) MoveVertical(1);
        else if (left) MoveSide(-1);
        else if (right) MoveSide(1);
        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) || PadInput.MenuOk)
        {
            if (FooterFocus >= 0) footer[FooterFocus].onClick.Invoke();
            else Choose(focus);
        }
    }

    // ↑ ↓：カード（とクイックスタート）を順に。一番下から ↓・一番上から ↑ で下のボタンへ。下のボタンからは ↑ で元のカード、↓ で一番上のカードへ
    void MoveVertical(int d)
    {
        int n = FocusCount;
        if (FooterFocus >= 0) focus = d < 0 ? lastUpper : 0;
        else if (focus + d >= 0 && focus + d < n) focus += d;
        else if (footer.Count > 0) EnterFooter(RuntimeUi.NearestByX(footer, UpperTransform(focus)));
        else focus = (focus + d + n) % n;
        Refresh();
    }

    // ← →：カードを順に（端から反対の端へ）。カードが 1 枚だけなら、← で左下のボタンへ。
    // 下のボタンは並びの中で動き、右の端から → で元のカードへ
    void MoveSide(int d)
    {
        int n = FocusCount;
        int f = FooterFocus;
        if (f >= 0)
        {
            if (f + d >= footer.Count) focus = lastUpper;
            else focus = n + Mathf.Max(0, f + d);
        }
        else if (n > 1) focus = (focus + d + n) % n;
        else if (d < 0 && footer.Count > 0) EnterFooter(footer.Count - 1);
        Refresh();
    }

    void EnterFooter(int index)
    {
        lastUpper = focus;
        focus = FocusCount + Mathf.Max(0, index);
    }

    Transform UpperTransform(int index) => index < cards.Length ? cards[index].Rect : quickButton.transform;

    // 開く演出と、選んでいるカードの動き
    void Animate(float dt)
    {
        if (group != null && group.alpha < 1f) group.alpha = Mathf.MoveTowards(group.alpha, 1f, dt * 4f);
        for (int i = 0; i < cards.Length; i++)
        {
            TitleModeCard card = cards[i];
            bool on = i == focus;
            // 開く演出：カードが右から滑り込む。選んでいるカードは左へ少し出て、少し大きい。決定した瞬間は一度ふくらむ
            float appear = Mathf.Clamp01((time - 0.15f - i * 0.1f) / 0.45f);
            float ease = 1f - (1f - appear) * (1f - appear);
            cardSlide[i] = Mathf.Lerp(cardSlide[i], on ? FocusSlide : 0f, 1f - Mathf.Exp(-dt * 18f));
            card.Rect.anchoredPosition = cardHome[i] + new Vector2(cardSlide[i] + 260f * (1f - ease), 0f);
            float target = on ? 1.03f : 1f;
            if (on && chosenTime >= 0f) target += 0.07f * Mathf.Clamp01(1f - (time - chosenTime) / 0.25f);
            float scale = Mathf.MoveTowards(card.Rect.localScale.x, target, dt * 0.6f);
            card.Rect.localScale = new Vector3(scale, scale, 1f);
            card.Animate(time, on);
        }
    }

    void Refresh()
    {
        for (int i = 0; i < cards.Length; i++) cards[i].SetFocused(i == focus);
        if (HasQuick) RuntimeUi.PaintChoice(quickButton, focus == QuickIndex, focus == QuickIndex);
        for (int i = 0; i < footerLooks.Count; i++) PaintFooter(footerLooks[i], i == FooterFocus);
        RuntimeUi.ClearUiSelection();
    }

    // ------------------------------------------------------------
    //  下のバーのボタン（ルール・棋譜・クレジット）
    // ------------------------------------------------------------

    void CollectFooter()
    {
        foreach (Button b in new[] { rulesButton, kifuButton, creditsButton })
        {
            if (b == null || !b.gameObject.activeInHierarchy) continue; // 討伐任務だけのときは「棋譜」を隠している
            Outline line = b.GetComponent<Outline>();
            footer.Add(b);
            footerLooks.Add(new FooterButton
            {
                Button = b, Color = b.targetGraphic != null ? b.targetGraphic.color : Color.white, Line = line,
                LineColor = line != null ? line.effectColor : Color.white, LineDistance = line != null ? line.effectDistance : Vector2.zero,
            });
        }
    }

    // 選んでいるボタンは、カードと同じ黄色の地に赤い太枠で、少し大きく
    static void PaintFooter(FooterButton f, bool on)
    {
        if (f.Button.targetGraphic != null) f.Button.targetGraphic.color = on ? RuntimeUi.ArcadeYellow : f.Color;
        f.Button.transform.localScale = on ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;
        if (f.Line == null) return;
        f.Line.effectColor = on ? RuntimeUi.ArcadeRed : f.LineColor;
        f.Line.effectDistance = on ? new Vector2(6f, -6f) : f.LineDistance;
    }

    // ------------------------------------------------------------
    //  展示のクイックスタート（ExhibitionConfig）
    // ------------------------------------------------------------

    // 題字の下（画面の左下の空き）に「▶ すぐに遊ぶ」を置く。設定・相手・おすすめ編成がなければ出さない
    void BuildQuickStart()
    {
        ExhibitionConfig config = ExhibitionConfig.Current;
        if (!config.quickStart || config.DefaultOpponent == null || cards.Length == 0) return;
        Canvas canvas = cards[0].Rect.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        Transform root = canvas.rootCanvas.transform;
        TextMeshProUGUI label;
        quickButton = RuntimeUi.CreateButton("QuickStart", root, RuntimeUi.ArcadeYellow, "▶ すぐに遊ぶ", 54f, RuntimeUi.LoadDisplayFont(), out label);
        RuntimeUi.Place((RectTransform)quickButton.transform, Vector2.zero, new Vector2(150f, 205f), new Vector2(600f, 118f));
        label.rectTransform.offsetMin = new Vector2(8f, 34f);
        quickSub = RuntimeUi.CreateText("Sub", quickButton.transform, QuickSubLine(config), 22f, Color.white, TextAlignmentOptions.Center, RuntimeUi.LoadFont());
        RuntimeUi.Stretch(quickSub.rectTransform, new Vector2(8f, 6f), new Vector2(-8f, -80f));
        quickSub.enableAutoSizing = true;
        quickSub.fontSizeMin = 14f;
        quickSub.fontSizeMax = 22f;
        quickButton.onClick.AddListener(() => Choose(QuickIndex));
        UnityEngine.EventSystems.EventTrigger trigger = quickButton.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        UnityEngine.EventSystems.EventTrigger.Entry enter = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ =>
        {
            if (IsCovered || focus == QuickIndex) return;
            focus = QuickIndex;
            Refresh();
        });
        trigger.triggers.Add(enter);
    }

    static string QuickSubLine(ExhibitionConfig config)
    {
        LoadoutPreset preset = config.DefaultPreset;
        CpuOpponentDef opponent = config.DefaultOpponent;
        return $"おすすめ編成{(preset != null ? $"「{preset.Label}」" : "")}で {(opponent != null ? opponent.Label : "CPU")} とすぐ対局";
    }

    // ------------------------------------------------------------
    //  決定
    // ------------------------------------------------------------

    void Choose(int index)
    {
        if (IsCovered) return;
        focus = index;
        chosenTime = time;
        Refresh();
        if (HasQuick && index == QuickIndex)
        {
            if (message != null) message.text = "";
            leaving = true;
            ExhibitionSetup.StartQuickMatch();
            return;
        }
        string mode = cards[index].ModeId;
        LastMode = mode;
        if (message != null) message.text = "";
        leaving = true;
        SceneTransition.Load(mode == "raid" ? SceneNames.BossSelect : SceneNames.ModeSelect);
    }

    void OpenRules()
    {
        RuntimeUi.ClearUiSelection();
        if (rules != null && !IsCovered) rules.Open();
    }

    // ------------------------------------------------------------
    //  クレジット・ライセンス
    // ------------------------------------------------------------

    // 画面を作り、下のバーの「棋譜を読み込んで再生」のボタンを写して、その右に「クレジット」を置く。右の操作の案内にも足す
    void BuildCredits()
    {
        credits = CreditsOverlayView.Create();
        if (kifuButton == null) return;
        RectTransform source = kifuButton.transform.parent as RectTransform; // ボタンの影・面をまとめた枠（ReplayKifu）
        if (source == null) return;
        RectTransform copy = Instantiate(source.gameObject, source.parent).GetComponent<RectTransform>();
        copy.name = "Credits";
        copy.anchoredPosition = source.anchoredPosition + new Vector2(source.sizeDelta.x + 30f, 0f);
        if (ExhibitionConfig.RaidOnly)
        {
            // 討伐任務だけ：棋譜の再生は出さず、その場所にクレジットを置く
            copy.anchoredPosition = source.anchoredPosition;
            source.gameObject.SetActive(false);
        }
        copy.sizeDelta = new Vector2(250f, source.sizeDelta.y);
        // 影（Shadow）は親に合わせて伸びない（大きさを持っている）ので、幅を合わせる
        foreach (RectTransform part in copy)
        {
            if (part.anchorMin == part.anchorMax) part.sizeDelta = new Vector2(copy.sizeDelta.x, part.sizeDelta.y);
        }
        Button button = copy.GetComponentInChildren<Button>(true);
        if (button != null)
        {
            button.onClick = new Button.ButtonClickedEvent(); // 写した「棋譜」の動作を外す
            button.onClick.AddListener(OpenCredits);
            creditsButton = button;
        }
        foreach (TextMeshProUGUI label in copy.GetComponentsInChildren<TextMeshProUGUI>(true)) label.text = "クレジット";

        Transform keys = source.parent.Find("Keys");
        TextMeshProUGUI keysText = keys != null ? keys.GetComponent<TextMeshProUGUI>() : null;
        if (keysText != null)
        {
            string key(string name, string what) => $"<color=#FFD400><b>{name}</b></color> {what}";
            KeyHintText.Set(keysText,
                string.Join("　 ", key(PadInput.DirName, "選ぶ"), key("A", "決定"), key(PadInput.Name(PadInput.Button.Menu), "ルール"), key("Y", "クレジット")),
                string.Join("　 ", key("← → ↑ ↓", "選ぶ"), key("Enter", "決定"), key("Tab", "ルール"), key("C", "クレジット")));
            keysText.rectTransform.sizeDelta = new Vector2(Mathf.Max(keysText.rectTransform.sizeDelta.x, 960f), keysText.rectTransform.sizeDelta.y);
        }
    }

    void OpenCredits()
    {
        RuntimeUi.ClearUiSelection();
        if (credits != null && !IsCovered) credits.Open();
    }

    void ReplayKifu()
    {
        RuntimeUi.ClearUiSelection();
        if (IsCovered) return;
        string error = KifuGameOverPanel.ReplayFromFile(); // 始められたら対局のシーンへ移る
        if (message != null) message.text = error ?? "";
    }
}

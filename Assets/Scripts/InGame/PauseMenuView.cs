using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using TMPro;

// 一時停止中のメニュー（どの戦闘型でも。GameSystem.IsUserPaused の間だけ出す。オンライン対戦にはない）。
//  ・「対局に戻る」：再開する
//  ・「ルール説明」：ルール説明（RulesOverlayView）を上に開く。閉じるとこのメニューに戻る
//  ・「モード選択に戻る」：対局を終了して（結果は残さない）、モードを選ぶ画面へ移る。通常対局は対戦モードの画面（ModeSelect）、
//    討伐任務・棋士戦はタイトル画面（GameTitle。討伐任務のカードがある画面）。討伐任務のチュートリアルは「ボス選択に戻る」でボス選択（BossSelect）
// 開くたびに「対局に戻る」を選んだ状態から始める（間違って対局を終了しないように）。選んでいるものは黄色で大きく、ほかは小さく出す。
// 操作：キーボード（↑ ↓・W S で選ぶ・Enter / Space で決定・Esc で対局に戻る）、パッド（十字キー・スティックで選んで A、B・Menu で対局に戻る）、マウス。
//      一時停止の開始と再開の Esc は GameSystem.Realtime.cs、Menu は RulesOverlayView が読む
// 部品は実行時に作る。合戦将棋型は RealtimeHudView.Begin から作り、暗幕・「一時停止中」の文字・「一時停止」ボタンは RealtimeHudView のものを使う。
// 本将棋型は GameSystem.Start から作り、その 3 つもここで作る（ボタンは画面の左下の「棋譜」「ルール」の右）。
// 対局開始の演出（ボスの登場・「対局開始！」）の途中で止めたときは、合戦将棋型でも、止まった演出の手前にここの暗幕と文字を出す（HUD は隠れているため）
public class PauseMenuView : MonoBehaviour
{
    public const string CanvasName = "PauseMenuCanvas"; // ボスの登場演出で HUD を隠すとき、このメニューは残す（BossIntroView）
    const int CanvasOrder = 56;          // 合戦将棋型：RealtimeHudCanvas（55）の暗幕より手前、ルールのボタン（60）より奥
    const int TurnCanvasOrder = 510;     // 本将棋型・対局開始の演出の途中：途中で止まったカットイン（500）より手前、ルール説明・棋譜メニュー（1000）より奥
    const int PauseButtonOrder = 60;     // 本将棋型の「一時停止」ボタン（「棋譜」「ルール」のボタンと同じ）
    const float FocusedScale = 1.15f;    // 選んでいるものの大きさ
    const float UnfocusedScale = 0.8f;   // 選んでいないものの大きさ
    const float ScaleSpeed = 14f;        // 大きさが変わる速さ

    const int Resume = 0;
    const int Rules = 1;
    const int Quit = 2;

    GameSystem gameSystem;
    RulesOverlayView rules;
    Canvas canvas;
    Button[] buttons;
    GameObject dim, title;      // 暗幕・「一時停止中」（合戦将棋型は、対局開始の演出の途中で止めたときだけ出す）
    TextMeshProUGUI help;
    TextMeshProUGUI pauseLabel; // 本将棋型の「一時停止」ボタンの文字（合戦将棋型は null）
    int focus;
    int hovered = -1;       // マウスが乗っているボタン（なければ -1）
    bool waitPadNeutral;    // 開いたときにスティック・十字キーを倒していたら、離すまで方向を読まない（倒しっぱなしの繰り返しで選択が動かないように）
    bool helpPad;
    bool leaving;

    public static PauseMenuView Create(GameSystem system, Transform parent)
    {
        GameObject obj = new GameObject("PauseMenu");
        obj.transform.SetParent(parent, false);
        PauseMenuView view = obj.AddComponent<PauseMenuView>();
        view.gameSystem = system;
        view.rules = FindAnyObjectByType<RulesOverlayView>();
        view.Build();
        return view;
    }

    void Build()
    {
        RuntimeUi.EnsureEventSystem();
        bool turnBased = !gameSystem.IsRealtime;
        canvas = RuntimeUi.CreateCanvas(CanvasName, transform, turnBased ? TurnCanvasOrder : CanvasOrder);
        TMP_FontAsset font = RuntimeUi.LoadFont();
        BuildBackdrop(font);
        LinkSceneHints();
        if (turnBased) BuildPauseButton(font);
        buttons = new[]
        {
            NewButton("PauseResumeButton", "対局に戻る", 30f, Resume, font),
            NewButton("PauseRulesButton", "ルール説明", -110f, Rules, font),
            NewButton("PauseQuitButton", gameSystem.LeaveLabel, -250f, Quit, font),
        };
        help = RuntimeUi.CreateText("Help", canvas.transform, "", 30f, Color.white, TextAlignmentOptions.Center, font);
        help.rectTransform.sizeDelta = new Vector2(1400f, 50f);
        help.rectTransform.anchoredPosition = new Vector2(0f, -360f);
        canvas.gameObject.SetActive(false);
    }

    // 対局のシーンに置いてある操作の案内も、コントローラー用とキーボード用で出し分ける
    static void LinkSceneHints()
    {
        GameObject hud = GameObject.Find("Canvas");
        if (hud == null) return;
        KeyHintText.Set(hud.transform.Find("Panel/OperationText"),
            "基本操作方法\n十字キー・\n左スティック\n：カーソル移動\nA：移動駒選択\n移動マス選択\nX：持ち駒選択\nB：駒選択解除\n",
            "基本操作方法\nW A S D・\n矢印キー\n：カーソル移動\nF：移動駒選択\n移動マス選択\nH：持ち駒選択\nSpace：駒選択解除\n");
        KeyHintText.Set(hud.transform.Find("PromoteConfirmPanel/PromoteMessageText"),
            "成り駒にしますか？\n（十字キー：選ぶ　A：決定　B：取消）",
            "成り駒にしますか？\n（← →：選ぶ　F：決定　Space：取消）");
    }

    // 暗幕（後ろのボタンを押せないようにする）・「一時停止中」の文字
    void BuildBackdrop(TMP_FontAsset font)
    {
        Image back = RuntimeUi.CreatePanel("Dim", canvas.transform, RuntimeUi.WithAlpha(Color.black, 0.6f), false);
        RuntimeUi.Stretch(back.rectTransform, Vector2.zero, Vector2.zero);
        TextMeshProUGUI text = RuntimeUi.CreateText("Title", canvas.transform, "一時停止中", 96f, Color.white, TextAlignmentOptions.Center, font);
        text.rectTransform.sizeDelta = new Vector2(1400f, 130f);
        text.rectTransform.anchoredPosition = new Vector2(0f, RealtimeHudView.PauseTitleY);
        dim = back.gameObject;
        title = text.gameObject;
    }

    // 本将棋型の「一時停止」ボタン
    void BuildPauseButton(TMP_FontAsset font)
    {
        Canvas buttonCanvas = RuntimeUi.CreateCanvas("PauseButtonCanvas", transform, PauseButtonOrder);
        Button b = RuntimeUi.CreateButton("PauseButton", buttonCanvas.transform, RuntimeUi.GrayButton, "", 24f, font, out pauseLabel);
        RuntimeUi.Place((RectTransform)b.transform, Vector2.zero, new Vector2(268f, 20f), new Vector2(112f, 138f));
        b.onClick.AddListener(() =>
        {
            RuntimeUi.ClearUiSelection();
            gameSystem.TogglePause();
        });
        RefreshPauseLabel();
    }

    void RefreshPauseLabel()
    {
        helpPad = PadInput.ShowPadLabels;
        if (pauseLabel != null) pauseLabel.text = $"一時停止\n[{(helpPad ? PadInput.Name(PadInput.Button.Menu) : "Esc")}]";
    }

    Button NewButton(string name, string label, float y, int index, TMP_FontAsset font)
    {
        Button b = RuntimeUi.CreateButton(name, canvas.transform, RuntimeUi.GrayButton, label, 50f, font, out _);
        RectTransform rt = (RectTransform)b.transform;
        rt.sizeDelta = new Vector2(600f, 125f);
        rt.anchoredPosition = new Vector2(0f, y);
        b.onClick.AddListener(() => Choose(index));
        EventTrigger t = b.gameObject.AddComponent<EventTrigger>();
        AddTrigger(t, EventTriggerType.PointerEnter, () => hovered = index);
        AddTrigger(t, EventTriggerType.PointerExit, () => { if (hovered == index) hovered = -1; });
        return b;
    }

    static void AddTrigger(EventTrigger t, EventTriggerType type, System.Action action)
    {
        EventTrigger.Entry e = new EventTrigger.Entry { eventID = type };
        e.callback.AddListener(_ => action());
        t.triggers.Add(e);
    }

    void Update()
    {
        if (leaving) return; // 暗転の間は、選んだ見た目のまま残す
        bool show = gameSystem.IsUserPaused && gameSystem.IsInTurn;
        if (show != canvas.gameObject.activeSelf)
        {
            if (show) Open();
            else canvas.gameObject.SetActive(false);
            return; // 開いたフレームのキーは読まない
        }
        if (helpPad != PadInput.ShowPadLabels) RefreshHelp();
        if (!show) return;

        AnimateScale();
        if (RulesOverlayView.IsBlockingInput || KifuMenuView.IsBlockingInput || SceneTransition.IsLeaving) return;

        // マウスは動かしたときだけ選ぶ（開いた場所にたまたまカーソルがあっても、「対局に戻る」のままにする）
        Mouse mouse = Mouse.current;
        if (hovered >= 0 && mouse != null && mouse.delta.ReadValue() != Vector2.zero) SetFocus(hovered);

        if (waitPadNeutral && PadInput.HeldDir8() == Vector2Int.zero) waitPadNeutral = false;
        Keyboard k = Keyboard.current;
        bool up = (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || (!waitPadNeutral && PadInput.MenuUp);
        bool down = (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || (!waitPadNeutral && PadInput.MenuDown);
        if (up) SetFocus(Mathf.Max(focus - 1, 0)); // 端で止める（上を押しすぎて「モード選択に戻る」に回らないように）
        else if (down) SetFocus(Mathf.Min(focus + 1, buttons.Length - 1));

        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) || PadInput.MenuOk) Choose(focus);
        else if (PadInput.MenuBack) Choose(Resume);
    }

    void Open()
    {
        focus = Resume;
        hovered = -1;
        waitPadNeutral = PadInput.HeldDir8() != Vector2Int.zero;
        bool front = !gameSystem.IsRealtime || gameSystem.IsShowingOpening;
        canvas.sortingOrder = front ? TurnCanvasOrder : CanvasOrder;
        dim.SetActive(front);
        title.SetActive(front);
        canvas.gameObject.SetActive(true);
        Paint();
        for (int i = 0; i < buttons.Length; i++) buttons[i].transform.localScale = Vector3.one * ScaleOf(i);
        RefreshHelp();
    }

    void SetFocus(int index)
    {
        if (focus == index) return;
        focus = index;
        Paint();
    }

    void Paint()
    {
        for (int i = 0; i < buttons.Length; i++) RuntimeUi.PaintChoice(buttons[i], i == focus, i == focus);
    }

    float ScaleOf(int index) => index == focus ? FocusedScale : UnfocusedScale;

    void AnimateScale()
    {
        float t = 1f - Mathf.Exp(-ScaleSpeed * Time.unscaledDeltaTime);
        for (int i = 0; i < buttons.Length; i++)
        {
            Transform b = buttons[i].transform;
            b.localScale = Vector3.Lerp(b.localScale, Vector3.one * ScaleOf(i), t);
        }
    }

    void RefreshHelp()
    {
        RefreshPauseLabel();
        help.text = helpPad
            ? $"{PadInput.DirName}：選ぶ　　A：決定　　B：対局に戻る"
            : "↑ ↓：選ぶ　　Enter：決定　　Esc：対局に戻る";
    }

    void Choose(int index)
    {
        if (leaving || SceneTransition.IsLeaving) return;
        RuntimeUi.ClearUiSelection();
        if (index == Resume)
        {
            gameSystem.SetPaused(false);
            return;
        }
        if (index == Rules)
        {
            SetFocus(Rules);
            if (rules != null) rules.Open();
            return;
        }
        leaving = true;
        SetFocus(Quit);
        gameSystem.QuitToModeSelect();
    }
}

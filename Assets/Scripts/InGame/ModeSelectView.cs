using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 対戦モードを選ぶ画面（Prototype の src/scenes/ModeScene.js の「2人で対戦」「CPU と対戦」）。ModeSelect シーンに置く。
// タイトル画面（TitleView）の「通常対局」で、このシーンへ移る。
//  ・「2人で対戦」：1 台の画面で交代に操作 → 魔法の編成（両者。OrganizationScene）
//  ・「CPU と対戦」：CPU 対戦の設定の画面（CpuSetup シーン）へ
//  ・「チュートリアル」：本将棋型・合戦将棋型を選ぶ小さな画面 → 対局のシーン（編成はとばす。TutorialDirector）。
//    このボタンと小さな画面だけは、シーンに置かず Awake で作る（「CPU と対戦」のボタンを複製して 3 つに並べ直す）
//  ・討伐任務（ボスバトル）は、タイトル画面の「討伐任務」から入る（Prototype と同じ。この画面には置かない）
// ボタンなどの部品はシーンのヒエラルキーに置いてあり、このクラスは参照して動かすだけ。
// 操作：マウス、またはキーボード・パッド（← → で選ぶ・↓ で「タイトルに戻る」へ・Enter / A で決定・Esc / B で戻る）。「◀ タイトルに戻る」（Esc）でタイトル画面へ戻る
public class ModeSelectView : MonoBehaviour
{

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private Button twoPlayersButton;
    [SerializeField] private Button cpuButton;
    [SerializeField] private Button backButton;

    Button[] modeButtons;
    int modeFocus;             // 0 = 2人で対戦、1 = CPU と対戦、2 = チュートリアル
    bool backFocused;          // 下の「タイトルに戻る」を選んでいる（↑ で modeFocus のボタンへ戻る）
    int openedFrame;
    bool leaving;

    const int TutorialIndex = 2;
    const float ModeWidth = 500f, ModeSpacing = 550f;   // 3 つ並べたときのボタンの幅と間隔
    // チュートリアルの戦闘型を選ぶ小さな画面（開いていなければ非表示）
    GameObject rulesetPanel;
    readonly string[] rulesetIds = { BattleRulesets.Honshogi.Id, BattleRulesets.Kassen.Id };
    Button[] rulesetButtons;   // 本将棋型・合戦将棋型・戻る
    int rulesetFocus;
    int rulesetOpenedFrame = -10;

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        modeButtons = new[] { twoPlayersButton, cpuButton, CreateTutorialButton() };
        for (int i = 0; i < modeButtons.Length; i++)
        {
            RectTransform rt = (RectTransform)modeButtons[i].transform;
            rt.anchoredPosition = new Vector2((i - 1) * ModeSpacing, rt.anchoredPosition.y);
            rt.sizeDelta = new Vector2(ModeWidth, rt.sizeDelta.y);
            // 幅を詰めたぶん、2 行目の説明を小さくして 1 行に収める
            TextMeshProUGUI label = modeButtons[i].GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.text = label.text.Replace("<size=60%>", "<size=50%>");
        }
        BuildRulesetPanel();
        KeyHintText.Set(transform.root.Find("Keys"), "十字キー：選ぶ　　A：決定　　B：タイトルに戻る", "← →：選ぶ　　Enter：決定　　Esc：タイトルに戻る");
        modeFocus = MatchSetup.IsTutorial ? TutorialIndex : MatchSetup.IsVsCpu ? 1 : 0;
        twoPlayersButton.onClick.AddListener(() => ChooseMode(0));
        cpuButton.onClick.AddListener(() => ChooseMode(1));
        if (backButton != null) backButton.onClick.AddListener(Back);
        Refresh();
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (leaving || Time.frameCount == openedFrame) return; // 開いたキー（Enter・A）を決定として読まない
        if (rulesetPanel.activeSelf)
        {
            UpdateRulesetPanel(k);
            return;
        }
        int n = modeButtons.Length;
        // パッド：十字キー・左スティックの左右で選んで A。下で「タイトルに戻る」へ、上で戻る。B でも戻る
        bool prev = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft;
        bool next = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight;
        bool up = (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp;
        bool down = (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown;
        if (down && !backFocused && backButton != null) { backFocused = true; Refresh(); }
        else if (up && backFocused) { backFocused = false; Refresh(); }
        if (prev && !backFocused) { modeFocus = (modeFocus + n - 1) % n; Refresh(); }
        if (next && !backFocused) { modeFocus = (modeFocus + 1) % n; Refresh(); }
        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || PadInput.MenuOk)
        {
            if (backFocused) Back();
            else ChooseMode(modeFocus);
        }
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack) Back();
    }

    void ChooseMode(int index)
    {
        if (leaving) return;
        modeFocus = index;
        backFocused = false;
        if (index == TutorialIndex)
        {
            Refresh();
            OpenRulesetPanel();
            return;
        }
        leaving = true;
        if (index == 0)
        {
            MatchSetup.SetTwoPlayers();
            SceneTransition.Load(SceneNames.Organization);
            return;
        }
        SceneTransition.Load(SceneNames.CpuSetup);
    }

    // ------------------------------------------------------------
    //  チュートリアル：戦闘型を選ぶ
    // ------------------------------------------------------------

    Button CreateTutorialButton()
    {
        Button b = Instantiate(cpuButton, cpuButton.transform.parent);
        b.name = "Tutorial";
        b.transform.SetSiblingIndex(cpuButton.transform.GetSiblingIndex() + 1);
        TextMeshProUGUI label = b.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = "チュートリアル\n<size=60%>はじめての人はここから</size>";
        b.onClick = new Button.ButtonClickedEvent();
        b.onClick.AddListener(() => ChooseMode(TutorialIndex));
        return b;
    }

    void BuildRulesetPanel()
    {
        TMP_FontAsset font = RuntimeUi.LoadFont();
        TMP_FontAsset display = RuntimeUi.LoadDisplayFont();
        Canvas canvas = RuntimeUi.CreateCanvas("TutorialRulesetCanvas", transform, 100);
        rulesetPanel = canvas.gameObject;
        Image dim = RuntimeUi.CreatePanel("Dim", canvas.transform, RuntimeUi.DimColor, false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);
        Image box = RuntimeUi.CreatePanel("Box", canvas.transform, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240f, 640f));

        TextMeshProUGUI title = RuntimeUi.CreateText("Title", box.transform, "どちらのチュートリアルをはじめる？", 44f, Color.white, TextAlignmentOptions.Center, display);
        title.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 44f), new Vector2(1160f, 70f));

        string[] labels =
        {
            BattleRulesets.Honshogi.Name + "\n<size=52%>交代で 1 手ずつ指す。じっくり考えたい人向け</size>",
            BattleRulesets.Kassen.Name + "\n<size=52%>時間が止まらない。王将だけを動かして戦う</size>",
        };
        rulesetButtons = new Button[labels.Length + 1];
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            Button b = RuntimeUi.CreateButton("Ruleset" + i, box.transform, RuntimeUi.GrayButton, labels[i], 46f, display, out _);
            RuntimeUi.Place((RectTransform)b.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(540f, 240f));
            ((RectTransform)b.transform).anchoredPosition = new Vector2((i * 2 - 1) * 290f, 20f);
            b.onClick.AddListener(() => StartTutorial(index));
            rulesetButtons[i] = b;
        }
        Button back = RuntimeUi.CreateButton("Close", box.transform, RuntimeUi.GrayButton, "◀ 戻る", 30f, display, out _);
        RuntimeUi.Place((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(0f, 84f), new Vector2(320f, 70f));
        back.onClick.AddListener(CloseRulesetPanel);
        rulesetButtons[labels.Length] = back;

        TextMeshProUGUI foot = RuntimeUi.CreateText("Keys", box.transform, "", 24f, RuntimeUi.WithAlpha(Color.white, 0.65f), TextAlignmentOptions.Center, font);
        RuntimeUi.Place(foot.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(1160f, 36f));
        KeyHintText.Set(foot, "十字キー：選ぶ　　A：決定　　B：戻る", "← →：選ぶ　　Enter：決定　　Esc：戻る");
        rulesetPanel.SetActive(false);
    }

    void OpenRulesetPanel()
    {
        rulesetFocus = MatchSetup.IsTutorial && MatchSetup.RulesetId == rulesetIds[1] ? 1 : 0;
        rulesetOpenedFrame = Time.frameCount;
        rulesetPanel.SetActive(true);
        RefreshRulesetPanel();
    }

    void CloseRulesetPanel()
    {
        rulesetPanel.SetActive(false);
        openedFrame = Time.frameCount; // 閉じたキー（Esc・B）で、タイトルまで戻らないように
        Refresh();
    }

    void UpdateRulesetPanel(Keyboard k)
    {
        if (Time.frameCount == rulesetOpenedFrame) return;
        int back = rulesetButtons.Length - 1;
        bool side = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame))
            || PadInput.MenuLeft || PadInput.MenuRight;
        bool up = (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp;
        bool down = (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown;
        if (side && rulesetFocus != back) rulesetFocus = 1 - rulesetFocus;
        else if (down) rulesetFocus = back;
        else if (up && rulesetFocus == back) rulesetFocus = 0;
        if (side || up || down) RefreshRulesetPanel();

        bool ok = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || PadInput.MenuOk;
        bool cancel = (k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack;
        if (cancel || (ok && rulesetFocus == back)) CloseRulesetPanel();
        else if (ok) StartTutorial(rulesetFocus);
    }

    void RefreshRulesetPanel()
    {
        for (int i = 0; i < rulesetButtons.Length; i++) Paint(rulesetButtons[i], i == rulesetFocus, i == rulesetFocus);
        RuntimeUi.ClearUiSelection();
    }

    void StartTutorial(int index)
    {
        if (leaving) return;
        leaving = true;
        rulesetFocus = index;
        RefreshRulesetPanel();
        MatchSetup.SetTutorial(rulesetIds[index]);
        SceneTransition.Load(SceneNames.Match);
    }

    void Back()
    {
        if (leaving) return;
        leaving = true;
        SceneTransition.Load(SceneNames.Title);
    }

    void Refresh()
    {
        for (int i = 0; i < modeButtons.Length; i++) Paint(modeButtons[i], !backFocused && i == modeFocus, !backFocused && i == modeFocus);
        Paint(backButton, backFocused, backFocused);
        RuntimeUi.ClearUiSelection();
    }

    // 選択肢のボタンの見た目：picked（選んでいる）なら黄色、focused（キーボードのカーソル）なら赤い太枠（RuntimeUi.PaintChoice）。CPU 対戦の設定の画面でも使う
    public static void Paint(Button b, bool picked, bool focused) => RuntimeUi.PaintChoice(b, picked, focused);
}

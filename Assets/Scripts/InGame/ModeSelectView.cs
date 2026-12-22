using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// 対戦モードを選ぶ画面（Prototype の src/scenes/ModeScene.js の「2人で対戦」「CPU と対戦」）。ModeSelect シーンに置く。
// タイトル画面（TitleView）の「通常対局」で、このシーンへ移る。
//  ・「2人で対戦」：1 台の画面で交代に操作 → 魔法の編成（両者。OrganizationScene）
//  ・「CPU と対戦」：CPU 対戦の設定の画面（CpuSetup シーン）へ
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
    int modeFocus;             // 0 = 2人で対戦、1 = CPU と対戦
    bool backFocused;          // 下の「タイトルに戻る」を選んでいる（↑ で modeFocus のボタンへ戻る）
    int openedFrame;
    bool leaving;

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        modeButtons = new[] { twoPlayersButton, cpuButton };
        modeFocus = MatchSetup.IsVsCpu ? 1 : 0;
        twoPlayersButton.onClick.AddListener(() => ChooseMode(0));
        cpuButton.onClick.AddListener(() => ChooseMode(1));
        if (backButton != null) backButton.onClick.AddListener(Back);
        Refresh();
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (leaving || Time.frameCount == openedFrame) return; // 開いたキー（Enter・A）を決定として読まない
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
        leaving = true;
        if (index == 0)
        {
            MatchSetup.SetTwoPlayers();
            SceneManager.LoadScene(SceneNames.Organization);
            return;
        }
        SceneManager.LoadScene(SceneNames.CpuSetup);
    }

    void Back()
    {
        if (leaving) return;
        leaving = true;
        SceneManager.LoadScene(SceneNames.Title);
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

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
// 操作：マウス、またはキーボード（← → で選ぶ・Enter で決定・Esc で戻る）。「◀ タイトルに戻る」（Esc）でタイトル画面へ戻る
public class ModeSelectView : MonoBehaviour
{
    public static readonly Color Normal = new Color(0.2f, 0.24f, 0.32f, 1f);
    public static readonly Color Picked = new Color(0.13f, 0.5f, 0.9f, 1f);
    public static readonly Color Focus = new Color(1f, 0.84f, 0.29f, 1f);

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private Button twoPlayersButton;
    [SerializeField] private Button cpuButton;
    [SerializeField] private Button backButton;

    Button[] modeButtons;
    int modeFocus;             // 0 = 2人で対戦、1 = CPU と対戦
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
        if (k == null || leaving || Time.frameCount == openedFrame) return; // 開いたキー（Enter）を決定として読まない
        int n = modeButtons.Length;
        if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) { modeFocus = (modeFocus + n - 1) % n; Refresh(); }
        if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) { modeFocus = (modeFocus + 1) % n; Refresh(); }
        if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) ChooseMode(modeFocus);
        if (k.escapeKey.wasPressedThisFrame) Back();
    }

    void ChooseMode(int index)
    {
        if (leaving) return;
        modeFocus = index;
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
        for (int i = 0; i < modeButtons.Length; i++) Paint(modeButtons[i], i == modeFocus, i == modeFocus);
        RuntimeUi.ClearUiSelection();
    }

    // 選択肢のボタンの見た目：picked（選んでいる）なら青、focused（キーボードのカーソル）なら金色の枠。CPU 対戦の設定の画面でも使う
    public static void Paint(Button b, bool picked, bool focused)
    {
        if (b == null) return;
        Image img = b.targetGraphic as Image;
        if (img != null) img.color = picked ? Picked : Normal;
        Outline outline = b.GetComponent<Outline>();
        if (outline != null)
        {
            outline.effectColor = focused ? Focus : new Color(0f, 0f, 0f, 0.5f);
            outline.effectDistance = focused ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
        }
    }
}

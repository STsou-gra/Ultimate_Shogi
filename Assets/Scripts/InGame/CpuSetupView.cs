using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

// CPU と対戦の設定の画面（Prototype の src/scenes/ModeScene.js の CPU の設定）。CpuSetup シーンに置く。
// 対戦モードの画面（ModeSelectView）の「CPU と対戦」で、このシーンへ移る。
//  ・自分が先手か後手か・CPU の強さ（Lv0〜Lv2）を選ぶ → 魔法の編成（人の分だけ。CPU は自分で選ぶ。OrganizationScene）
// 選んだ設定は MatchSetup に入れる（前回の設定を覚えている）。
// ボタンなどの部品はシーンのヒエラルキーに置いてあり、このクラスは参照して動かすだけ（levelButtons は Lv0 から順に）。
// 操作：マウス、またはキーボード（↑ ↓ で行を移る・← → で変える・Enter で決定・Esc で戻る）
public class CpuSetupView : MonoBehaviour
{
    [Header("References（シーンに置いた部品）")]
    [SerializeField] private Button firstButton;      // 先手
    [SerializeField] private Button secondButton;     // 後手
    [SerializeField] private Button[] levelButtons;   // CpuLevels.Min から順に
    [SerializeField] private TextMeshProUGUI levelNote;
    [SerializeField] private Button startButton;
    [SerializeField] private Button backButton;

    int row = 2;               // 0 = 手番、1 = 強さ、2 = 開始
    PlayerType side;
    int level;
    int openedFrame;
    bool leaving;

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        side = MatchSetup.HumanSide;
        level = MatchSetup.CpuLevel;
        firstButton.onClick.AddListener(() => { side = PlayerType.Player1; row = 0; Refresh(); });
        secondButton.onClick.AddListener(() => { side = PlayerType.Player2; row = 0; Refresh(); });
        for (int i = 0; i < levelButtons.Length; i++)
        {
            int lv = CpuLevels.Min + i;
            levelButtons[i].onClick.AddListener(() => { level = lv; row = 1; Refresh(); });
        }
        startButton.onClick.AddListener(StartMatch);
        if (backButton != null) backButton.onClick.AddListener(Back);
        Refresh();
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (k == null || leaving || Time.frameCount == openedFrame) return; // 開いたキー（Enter）を決定として読まない
        bool left = k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame;
        bool right = k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame;
        if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) { row = (row + 2) % 3; Refresh(); }
        if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) { row = (row + 1) % 3; Refresh(); }
        if (left || right)
        {
            int d = right ? 1 : -1;
            if (row == 0) side = side == PlayerType.Player1 ? PlayerType.Player2 : PlayerType.Player1;
            else if (row == 1) level = CpuLevels.Clamp(level + d);
            Refresh();
        }
        if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) StartMatch();
        if (k.escapeKey.wasPressedThisFrame) Back();
    }

    void StartMatch()
    {
        if (leaving) return;
        leaving = true;
        MatchSetup.SetVsCpu(side, level);
        SceneManager.LoadScene(SceneNames.Organization);
    }

    // 対戦モードの画面へ戻る
    void Back()
    {
        if (leaving) return;
        leaving = true;
        SceneManager.LoadScene(SceneNames.ModeSelect);
    }

    void Refresh()
    {
        bool first = side == PlayerType.Player1;
        ModeSelectView.Paint(firstButton, first, row == 0 && first);
        ModeSelectView.Paint(secondButton, !first, row == 0 && !first);
        for (int i = 0; i < levelButtons.Length; i++)
        {
            bool on = CpuLevels.Min + i == level;
            ModeSelectView.Paint(levelButtons[i], on, row == 1 && on);
        }
        ModeSelectView.Paint(startButton, true, row == 2);
        if (levelNote != null) levelNote.text = CpuLevels.Note(level);
        RuntimeUi.ClearUiSelection();
    }
}

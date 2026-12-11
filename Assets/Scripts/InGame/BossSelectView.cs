using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

// 討伐任務のボス選択の画面（Prototype の src/scenes/BossSelectScene.js）。BossSelect シーンに置く。
// タイトル画面（TitleView）の「討伐任務」・結果画面の「ボス選択へ」・駒の編成の画面の「◀ ボス選択へ」で、このシーンへ移る。
// ボスのカード（BossCardView）はシーンのヒエラルキーに、ボスの数だけ並べてある。一番右は選べない「coming soon！」のカード。
// ボスを足したときは、カードを複製して bossId を変える（文はボスの定義から入る）。
// まだ移植していないボス（BossDef.Implemented = false）のカードは選べない（「準備中」）。
// ボスを選ぶと駒の編成の画面（Formation シーン）へ進む。
// 操作：マウス、またはキーボード（← → で選ぶ・Enter で決定・Esc で戻る）。「◀ タイトルに戻る」（Esc）でタイトル画面へ戻る
public class BossSelectView : MonoBehaviour
{
    static readonly Color Focus = RuntimeUi.ArcadeYellow;

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private BossCardView[] cards;   // 左から順に
    [SerializeField] private TextMeshProUGUI notice;
    [SerializeField] private Button backButton;

    int focus;
    int openedFrame;
    float shakeTime;
    int shakeIndex = -1;
    float shakeBaseY;
    bool leaving;

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        for (int i = 0; i < cards.Length; i++)
        {
            int index = i;
            cards[i].Bind();
            cards[i].Button.onClick.AddListener(() => Choose(index));
        }
        if (backButton != null) backButton.onClick.AddListener(Back);
        if (notice != null) notice.text = "";
        focus = System.Array.FindIndex(cards, c => c.Selectable && c.BossId == MatchSetup.LastBossId);
        if (focus < 0) focus = Mathf.Max(0, System.Array.FindIndex(cards, c => c.Selectable));
        Refresh();
    }

    void Update()
    {
        if (shakeTime > 0f && shakeIndex >= 0 && shakeIndex < cards.Length)
        {
            shakeTime = Mathf.Max(0f, shakeTime - Time.unscaledDeltaTime);
            RectTransform rt = cards[shakeIndex].Rect;
            Vector2 p = rt.anchoredPosition;
            p.y = shakeBaseY + Mathf.Sin(shakeTime * 60f) * 8f * (shakeTime / 0.3f);
            rt.anchoredPosition = p;
        }

        Keyboard k = Keyboard.current;
        if (leaving || Time.frameCount == openedFrame || cards.Length == 0) return; // 開いたキー（Enter・A）を決定として読まない
        int n = cards.Length;
        // パッド：十字キー・左スティックの左右で選んで A、B で戻る
        if ((k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft) { focus = (focus + n - 1) % n; Refresh(); }
        if ((k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight) { focus = (focus + 1) % n; Refresh(); }
        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || PadInput.MenuOk) Choose(focus);
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack) Back();
    }

    // ------------------------------------------------------------
    //  決定
    // ------------------------------------------------------------

    void Choose(int index)
    {
        if (leaving) return;
        focus = index;
        Refresh();
        BossCardView card = cards[index];
        BossDef def = card.Def;
        if (card.ComingSoon || def == null)
        {
            Shake(index, "新しいボスを準備中です……");
            return;
        }
        if (!def.Implemented)
        {
            Shake(index, $"{def.Name}は準備中です（まだ選べません）");
            return;
        }
        MatchSetup.LastBossId = def.Id;
        leaving = true;
        SceneManager.LoadScene(SceneNames.Formation);
    }

    void Shake(int index, string message)
    {
        if (shakeTime > 0f && shakeIndex >= 0) StopShake();
        shakeIndex = index;
        shakeTime = 0.3f;
        shakeBaseY = cards[index].Rect.anchoredPosition.y;
        if (notice != null) notice.text = message;
    }

    void StopShake()
    {
        RectTransform rt = cards[shakeIndex].Rect;
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, shakeBaseY);
        shakeTime = 0f;
    }

    void Back()
    {
        if (leaving) return;
        leaving = true;
        SceneManager.LoadScene(SceneNames.Title);
    }

    void Refresh()
    {
        for (int i = 0; i < cards.Length; i++)
        {
            bool on = i == focus;
            cards[i].Line.effectColor = on ? Focus : new Color(1f, 1f, 1f, 0.25f);
            cards[i].Line.effectDistance = on ? new Vector2(5f, -5f) : new Vector2(2f, -2f);
        }
        RuntimeUi.ClearUiSelection();
    }
}

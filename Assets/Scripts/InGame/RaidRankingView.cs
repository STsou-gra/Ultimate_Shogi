using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 本日のランキングの一覧。ボス選択の画面（BossSelectView）の「ランキング」で、重ねて出す。ボスごと・難易度ごとに 1 枚ずつ見る。
// 実行時に作る（シーンに部品は置かない）。
// 操作：マウス、またはキーボード（← →・A D で切り替え・Enter・Esc で戻る）、パッド（十字キー・スティック・LB RB で切り替え、A・B で戻る）
public class RaidRankingView : MonoBehaviour
{
    // 1 枚（ボスと難易度）
    struct Page
    {
        public BossDef Boss;
        public int Level;
    }

    readonly List<Page> pages = new List<Page>();
    RaidRankingPanel panel;
    TextMeshProUGUI pageText;
    Action onClose;
    int index;
    int openedFrame;
    bool closed;

    // bosses の順に並べる。はじめは firstBossId のページ。閉じたら onClose
    public static void Open(IEnumerable<BossDef> bosses, string firstBossId, Action onClose)
    {
        RuntimeUi.EnsureEventSystem();
        Canvas canvas = RuntimeUi.CreateCanvas("RaidRankingCanvas", null, 50);
        RaidRankingView v = canvas.gameObject.AddComponent<RaidRankingView>();
        v.onClose = onClose;
        foreach (BossDef b in bosses)
        {
            int levels = b.IsShogiBoss ? KishiLevels.Count : 1; // 難易度があるのは棋士戦だけ
            for (int i = 0; i < levels; i++) v.pages.Add(new Page { Boss = b, Level = i });
        }
        // 棋士なら、前に選んだ難易度のページから
        v.index = Mathf.Max(0, v.pages.FindIndex(p => p.Boss.Id == firstBossId && (!p.Boss.IsShogiBoss || p.Level == KishiLevels.Clamp(MatchSetup.KishiLevel))));
        v.Build(canvas.transform);
    }

    void Build(Transform root)
    {
        openedFrame = Time.frameCount;
        TMP_FontAsset font = RuntimeUi.LoadFont();
        Image dim = RuntimeUi.CreatePanel("Dim", root, new Color(0f, 0f, 0f, 0.96f), false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);

        panel = new RaidRankingPanel(root);
        RectTransform rt = panel.Root;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, 24f);

        SideButton(root, "Prev", "◀", -430f, -1, font);
        SideButton(root, "Next", "▶", 430f, 1, font);
        Button close = RuntimeUi.CreateButton("Close", root, RuntimeUi.ArcadeOff, "◀ 戻る", 34f, font, out _);
        RuntimeUi.Place((RectTransform)close.transform, new Vector2(0f, 0f), new Vector2(90f, 60f), new Vector2(300f, 80f));
        close.onClick.AddListener(Close);
        RuntimeUi.PaintChoice(close, true, true); // 選べるボタンはこれだけなので、いつも選んでいる（A・Enter で押す）

        pageText = RuntimeUi.CreateText("Page", root, "", 26f, RuntimeUi.WithAlpha(Color.white, 0.8f), TextAlignmentOptions.Center, font);
        RuntimeUi.Place(pageText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(1100f, 40f));
        Show();
    }

    void SideButton(Transform root, string name, string label, float x, int step, TMP_FontAsset font)
    {
        Button b = RuntimeUi.CreateButton(name, root, RuntimeUi.ArcadeOff, label, 56f, font, out _);
        RectTransform rt = (RectTransform)b.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(110f, 160f);
        rt.anchoredPosition = new Vector2(x, 0f);
        b.onClick.AddListener(() => Turn(step));
    }

    void Turn(int step)
    {
        index = (index + step + pages.Count) % pages.Count;
        RuntimeUi.ClearUiSelection();
        Show();
    }

    void Show()
    {
        Page p = pages[index];
        panel.Show(p.Boss, p.Level, RaidScoreStore.Today(p.Boss.Id, p.Level));
        string keys = PadInput.ShowPadLabelsFor(-1) ? "十字キー・LB RB で切り替え　　A・B：戻る" : "← → で切り替え　　Enter・Esc：戻る";
        pageText.text = $"{index + 1} / {pages.Count}　　{keys}";
    }

    void Update()
    {
        if (closed || Time.frameCount == openedFrame || RulesOverlayView.IsBlockingInput) return; // 開いたキーを読まない
        Keyboard k = Keyboard.current;
        if ((k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft) Turn(-1);
        else if ((k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight) Turn(1);
        else if ((k != null && (k.escapeKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || PadInput.MenuBack || PadInput.MenuOk) Close();
    }

    void Close()
    {
        if (closed) return;
        closed = true;
        RuntimeUi.ClearUiSelection();
        Destroy(gameObject);
        onClose?.Invoke();
    }
}

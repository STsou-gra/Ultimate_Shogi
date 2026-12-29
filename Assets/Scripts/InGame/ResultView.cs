using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

// 結果画面（GameOver シーン。KifuGameOverPanel が開く）の共通の部分：背景・見出しの帯・下から出るボタン。
//  ・討伐任務 … RaidResultView（ランク・タイム・本日のランキング）
//  ・通常対局 … VersusResultView（勝ち負け・手数・対局時間）
// Ready になるまでボタンは押せない（対局中の A の連打で、結果を見る前に次の対局が始まらないように）
public abstract class ResultView : MonoBehaviour
{
    protected const float Left = 64f;
    protected const float LeftWidth = 1160f;

    // 演出が終わって、ボタンを押してよいか
    public bool Ready { get; protected set; }
    // 左から並ぶボタン（KifuGameOverPanel が動きを付ける）
    public Button[] Buttons { get; private set; }

    protected TMP_FontAsset font, display;
    protected RectTransform content;      // 揺らす部分（背景は揺らさない）
    CanvasGroup buttonGroup;
    RectTransform buttonRow;

    protected static T Create<T>(string name) where T : ResultView
    {
        Canvas canvas = RuntimeUi.CreateCanvas(name, null, 50); // 棋譜の枠（KifuGameOverCanvas：100）より奥
        T v = canvas.gameObject.AddComponent<T>();
        v.font = RuntimeUi.LoadFont();
        v.display = RuntimeUi.LoadDisplayFont();
        // 背景（下の結果画面の部品を隠す）
        Image back = RuntimeUi.CreatePanel("Back", v.transform, RuntimeUi.ArcadeInk, false);
        RuntimeUi.Stretch(back.rectTransform, Vector2.zero, Vector2.zero);
        v.content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        v.content.SetParent(v.transform, false);
        v.content.sizeDelta = new Vector2(1920f, 1080f); // 画面の比率が違っても、真ん中の 1920×1080 に置く
        return v;
    }

    // 見出しの帯（左は画面の外まで。揺れても端が見えないように）
    protected void BuildBand(Color color)
    {
        SlantGraphic band = new GameObject("Band", typeof(RectTransform)).AddComponent<SlantGraphic>();
        band.transform.SetParent(content, false);
        band.color = color;
        band.raycastTarget = false;
        At(band.rectTransform, -400f, 48f, 1560f, 150f);
    }

    // labels：ボタンの文字（左から）
    protected void BuildButtons(string[] labels)
    {
        const float Gap = 24f;
        buttonGroup = Group("Buttons", Left, 944f, LeftWidth, 88f);
        buttonGroup.interactable = false;
        buttonGroup.blocksRaycasts = false;
        buttonRow = (RectTransform)buttonGroup.transform;
        float w = (LeftWidth - Gap * (labels.Length - 1)) / labels.Length;
        Buttons = new Button[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            Button b = RuntimeUi.CreateButton($"Button_{i}", buttonRow, RuntimeUi.ArcadeOff, labels[i], 38f, font, out _);
            RectTransform rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(w, 88f);
            rt.anchoredPosition = new Vector2((w + Gap) * i + w * 0.5f, 0f);
            RuntimeUi.PaintChoice(b, false, false);
            Buttons[i] = b;
        }
        buttonRow.gameObject.SetActive(false);
    }

    // ボタンが下から出てくる → Ready
    protected IEnumerator ShowButtons()
    {
        Vector2 home = buttonRow.anchoredPosition;
        buttonRow.anchoredPosition = home + new Vector2(0f, -200f);
        buttonRow.gameObject.SetActive(true);
        buttonGroup.DOFade(1f, 0.35f).SetUpdate(true).SetLink(buttonRow.gameObject);
        buttonRow.DOAnchorPos(home, 0.45f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(buttonRow.gameObject);
        yield return new WaitForSecondsRealtime(0.45f);
        buttonGroup.interactable = true;
        buttonGroup.blocksRaycasts = true;
        Ready = true;
    }

    protected static IEnumerator PopIn(CanvasGroup g, float sec)
    {
        g.transform.localScale = Vector3.one * 0.7f;
        g.DOFade(1f, sec * 0.7f).SetUpdate(true).SetLink(g.gameObject);
        g.transform.DOScale(1f, sec).SetEase(Ease.OutBack).SetUpdate(true).SetLink(g.gameObject);
        yield return new WaitForSecondsRealtime(sec);
    }

    // ------------------------------------------------------------
    //  部品
    // ------------------------------------------------------------

    // 1920×1080 の画面の左上から (x, y) に、w × h で置く（拡大・縮小の中心は真ん中）
    protected static void At(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(x + w * 0.5f, -(y + h * 0.5f));
    }

    // はじめは透明の入れ物
    protected CanvasGroup Group(string name, float x, float y, float w, float h)
    {
        CanvasGroup g = new GameObject(name, typeof(RectTransform)).AddComponent<CanvasGroup>();
        g.transform.SetParent(content, false);
        At((RectTransform)g.transform, x, y, w, h);
        g.alpha = 0f;
        return g;
    }

    protected TextMeshProUGUI Label(string name, string text, float size, Color color, TextAlignmentOptions align, TMP_FontAsset f)
    {
        TextMeshProUGUI t = RuntimeUi.CreateText(name, content, text, size, color, align, f);
        if (f == display) t.fontStyle = FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }
}

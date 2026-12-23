using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using TMPro;

// UI の部品と色（対局中に実行時に作る UI（棋譜メニューなど）と、画面のシーンの部品を組んだときの見た目）。B テーマ（常識破りアーケード：黄・赤・墨）
public static class RuntimeUi
{
    // B テーマ（常識破りアーケード）の色：黄・赤・墨。選んでいるものは黄色の地に黒い文字、ほかは墨の地に白い文字
    public static readonly Color ArcadeYellow = Hex(0xffd400);
    public static readonly Color ArcadeRed = Hex(0xe8212e);
    public static readonly Color ArcadeInk = Hex(0x111116);
    public static readonly Color ArcadeOff = Hex(0x26262e);

    public static readonly Color DimColor = new Color(0f, 0f, 0f, 0.75f);
    public static readonly Color BoxColor = WithAlpha(ArcadeInk, 0.97f);
    public static readonly Color GoldColor = ArcadeYellow;
    public static readonly Color GrayButton = ArcadeOff;

    public static TMP_FontAsset LoadFont()
    {
        return Resources.Load<TMP_FontAsset>("Fonts & Materials/NotoSansJP-Regular SDF");
    }

    // 見出し・ボタン用の太い字（Dela Gothic One。なければ本文の字）
    public static TMP_FontAsset LoadDisplayFont()
    {
        TMP_FontAsset font = Resources.Load<TMP_FontAsset>("Fonts & Materials/DelaGothicOne-Regular SDF");
        return font != null ? font : LoadFont();
    }

    // 選択肢のボタンの見た目（B テーマ）：picked（選んでいる）なら黄色の地に黒い文字、ほかは墨の地に白い文字。
    // focused（キーボードのカーソル）なら赤い太枠。ボタンの中の文字（TextMeshProUGUI）の色も合わせて変える
    public static void PaintChoice(Button b, bool picked, bool focused)
    {
        if (b == null) return;
        Image img = b.targetGraphic as Image;
        if (img != null) img.color = picked ? ArcadeYellow : ArcadeOff;
        foreach (TextMeshProUGUI t in b.GetComponentsInChildren<TextMeshProUGUI>(true)) t.color = picked ? Color.black : Color.white;
        foreach (Shadow effect in b.GetComponents<Shadow>())
        {
            if (effect is Outline line)
            {
                line.effectColor = focused ? ArcadeRed : picked ? Color.black : WithAlpha(Color.white, 0.7f);
                line.effectDistance = focused ? new Vector2(6f, -6f) : new Vector2(3f, -3f);
            }
            else
            {
                effect.effectColor = Color.black;
                effect.effectDistance = focused ? new Vector2(10f, -10f) : new Vector2(6f, -6f);
            }
        }
    }

    public static Canvas CreateCanvas(string name, Transform parent, int order)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        Canvas canvas = obj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        CanvasScaler scaler = obj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        // 1920x1080 の範囲がどの画面比率でも必ず全部収まるようにする（16:9 以外の画面で端が切れないように）
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        obj.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    public static Image CreatePanel(string name, Transform parent, Color color, bool outline)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        Image image = obj.AddComponent<Image>();
        image.color = color;
        if (outline)
        {
            Outline line = obj.AddComponent<Outline>();
            line.effectColor = WithAlpha(Color.white, 0.9f);
            line.effectDistance = new Vector2(3f, -3f);
            Shadow shadow = obj.AddComponent<Shadow>();
            shadow.effectColor = ArcadeRed;
            shadow.effectDistance = new Vector2(10f, -10f);
        }
        return image;
    }

    // ボタン（label の文字つき）
    public static Button CreateButton(string name, Transform parent, Color color, string label, float fontSize, TMP_FontAsset font, out TextMeshProUGUI text)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        Image image = obj.AddComponent<Image>();
        image.color = color;
        Button button = obj.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.8f);
        button.colors = colors;
        // キーボードの W A S D・矢印で UI の選択が動かないように（盤の操作と同じキーなので）
        Navigation nav = button.navigation;
        nav.mode = Navigation.Mode.None;
        button.navigation = nav;
        Outline outline = obj.AddComponent<Outline>();
        outline.effectColor = WithAlpha(Color.white, 0.7f);
        outline.effectDistance = new Vector2(3f, -3f);
        Shadow shadow = obj.AddComponent<Shadow>();
        shadow.effectColor = Color.black;
        shadow.effectDistance = new Vector2(6f, -6f);

        text = CreateText("Label", obj.transform, label, fontSize, Color.white, TextAlignmentOptions.Center, LoadDisplayFont());
        text.fontStyle = FontStyles.Normal;
        text.enableAutoSizing = true;
        text.fontSizeMin = fontSize * 0.6f;
        text.fontSizeMax = fontSize;
        Stretch(text.rectTransform, new Vector2(8f, 0f), new Vector2(-8f, 0f));
        return button;
    }

    public static TextMeshProUGUI CreateText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions alignment, TMP_FontAsset font)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = FontStyles.Bold;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        return tmp;
    }

    // 親の角（anchor：0,0 = 左下、0.5,1 = 上の中央 …）を基準に、size の矩形を offset（内側が正）の位置に置く
    public static void Place(RectTransform rt, Vector2 anchor, Vector2 offset, Vector2 size)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = new Vector2(
            Mathf.Lerp(offset.x, -offset.x, anchor.x),
            Mathf.Lerp(offset.y, -offset.y, anchor.y));
    }

    // 親いっぱいに広げる（offsetMin = 左下の余白、offsetMax = 右上の余白（負の値で内側））
    public static void Stretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
    }

    // buttons のうち、横の位置が from にいちばん近いものの番号（十字キーの上下で別の段のボタンへ移るとき用。1 つもなければ -1）
    public static int NearestByX(IReadOnlyList<Button> buttons, Transform from)
    {
        int best = -1;
        float bestDist = float.MaxValue;
        float x = CenterX(from);
        for (int i = 0; i < buttons.Count; i++)
        {
            if (buttons[i] == null) continue;
            float d = Mathf.Abs(CenterX(buttons[i].transform) - x);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    static float CenterX(Transform t)
    {
        RectTransform rt = t as RectTransform;
        return rt != null ? rt.TransformPoint(rt.rect.center).x : t.position.x;
    }

    // ボタンを押したあと、EventSystem の選択を外す（Space・Enter でボタンがもう一度押されないように）
    public static void ClearUiSelection()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // クリックを受けるための EventSystem（シーンになければ作る）
    public static void EnsureEventSystem()
    {
        if (Object.FindAnyObjectByType<EventSystem>() != null) return;
        GameObject obj = new GameObject("EventSystem");
        obj.AddComponent<EventSystem>();
        obj.AddComponent<InputSystemUIInputModule>();
    }

    public static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    public static Color Hex(uint rgb)
    {
        return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}

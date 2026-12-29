using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 対局画面の、盤の上と下の余白に置く横長の帯（どのモードも同じ場所）。
//  ・上の帯：相手（討伐任務はボスの HP と今の行動＝BossView のシーンの部品。通常対局は相手のエナジー）
//  ・下の帯：自分（討伐任務は左半分に王将の HP＝BossView・右半分にエナジー。通常対局・棋士戦はエナジー）
// 左右の列（358 幅 ＋ 余白 16）と、盤（上下の余白 54）に重ならない大きさ。BossHudCanvas の BossPanel・KingPanel も同じ寸法
public static class HudBar
{
    public const float SideInset = 400f; // 画面の左右の端から帯まで
    public const float Edge = 4f;        // 画面の上下の端から帯まで
    public const float Height = 46f;
    const float HalfGap = 4f;            // 下の帯を左右に分けるときの、真ん中からの間
    const float Pad = 6f;                // 帯の縁と中身の間
    const float SideWidth = 262f;        // ゲージの左右の文字（名前・状態）の幅

    // 帯の地。rightHalf なら右半分だけ
    public static RectTransform Create(string name, Transform parent, bool top, bool rightHalf = false)
    {
        Image back = RuntimeUi.CreatePanel(name, parent, RuntimeUi.ArcadeInk, false);
        back.raycastTarget = false; // 盤のクリックを通す
        Outline line = back.gameObject.AddComponent<Outline>();
        line.effectColor = RuntimeUi.WithAlpha(Color.white, 0.9f);
        line.effectDistance = new Vector2(2f, -2f);
        RectTransform rt = back.rectTransform;
        float y = top ? 1f : 0f;
        rt.anchorMin = new Vector2(rightHalf ? 0.5f : 0f, y);
        rt.anchorMax = new Vector2(1f, y);
        rt.pivot = new Vector2(0.5f, y);
        rt.offsetMin = new Vector2(rightHalf ? HalfGap : SideInset, top ? -Edge - Height : Edge);
        rt.offsetMax = new Vector2(-SideInset, top ? -Edge : Edge + Height);
        return rt;
    }

    // 帯の中のエナジーのゲージ。withSides なら左右に文字（SideText）の幅を空ける
    public static EnergyGaugeView AddGauge(RectTransform bar, PlayerType owner, TMP_FontAsset font, bool withSides)
    {
        EnergyGaugeView g = EnergyGaugeView.Create("EnergyGauge", bar, owner, "エナジー", 24f, font);
        float side = withSides ? SideWidth + Pad * 2f : Pad;
        RuntimeUi.Stretch(g.Rect, new Vector2(side, Pad), new Vector2(-side, -Pad));
        return g;
    }

    // ゲージの左（名前）・右（状態）の文字
    public static TextMeshProUGUI SideText(RectTransform bar, string name, bool left, TMP_FontAsset font)
    {
        TextMeshProUGUI t = RuntimeUi.CreateText(name, bar, "", 24f, Color.white, TextAlignmentOptions.Center, font);
        t.enableAutoSizing = true;
        t.fontSizeMin = 12f;
        t.fontSizeMax = 24f;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        RectTransform rt = t.rectTransform;
        float x = left ? 0f : 1f;
        rt.anchorMin = new Vector2(x, 0f);
        rt.anchorMax = new Vector2(x, 1f);
        rt.pivot = new Vector2(x, 0.5f);
        rt.sizeDelta = new Vector2(SideWidth, -Pad);
        rt.anchoredPosition = new Vector2(left ? Pad : -Pad, 0f);
        return t;
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

// エナジーのゲージ（討伐任務・棋士戦・通常対局（本将棋型・合戦将棋型）で共通の部品）。
//  横長のバー：墨の地にピンクの中身（エナジー ÷ 上限）、10 ごとの目盛り、上に「見出し 12 / 50」の文字。上限まで溜まると明るくなり「MAX」が付く。
//  値はここでは持たない（MatchState.Energy）。置く側（PointManager・RealtimeHudView・MatchSeatPanel）が Create で作り、値が変わったら Show を呼ぶ。
//  駒を倒して得た分は、光（EnergyOrbFx）が水面（中身の先端）に着いて消えるまで Hold で表示だけ待たせ、Release で増やす（実際の値はすぐに増えている）
public class EnergyGaugeView : MonoBehaviour
{
    static readonly Color BackColor = RuntimeUi.Hex(0x2a0f20);
    static readonly Color FillColor = RuntimeUi.Hex(0xe83e8c);
    static readonly Color FullColor = RuntimeUi.Hex(0xff5fae);
    static readonly Color GainFlash = RuntimeUi.Hex(0xffd6ea);
    static readonly Color SpendFlash = RuntimeUi.Hex(0x8e2458);
    static readonly Color TickColor = new Color(0f, 0f, 0f, 0.45f);
    static readonly Color FrameColor = new Color(1f, 1f, 1f, 0.55f);

    const int TickStep = 10;          // 目盛りの間隔
    const int UncappedScale = 50;     // 上限なし（版 4 までの棋譜の再生）のとき、バーをいっぱいにする値
    const float Inset = 2f;           // 地の縁と中身の間
    const float FillDuration = 0.25f;

    private RectTransform rect;
    private Outline frame;
    private Image fill;
    private RectTransform tickRoot;
    private TextMeshProUGUI text;
    private string label = "エナジー";
    private PlayerType owner;
    private int value = -1;           // 実際の値（-1 = まだ渡されていない）
    private int max;
    private int held;                 // 光が届くまで、まだ増やさずに待たせている分
    private int shownValue = -1;      // -1 = まだ書いていない
    private int shownMax = -1;
    private bool instant = true;      // 次の 1 回は動かさずに出す（最初・隠れていたあと）

    static readonly List<EnergyGaugeView> visible = new List<EnergyGaugeView>(); // 今、画面に出ているゲージ

    public RectTransform Rect => rect;

    // player のゲージのうち、今画面に出ているもの（なければ null）
    public static EnergyGaugeView Find(PlayerType player)
    {
        for (int i = visible.Count - 1; i >= 0; i--)
        {
            if (visible[i] != null && visible[i].owner == player) return visible[i];
        }
        return null;
    }

    void OnEnable() => visible.Add(this);

    void OnDisable()
    {
        visible.Remove(this);
        instant = true;
    }

    // 水面（中身の先端）の真ん中のワールド座標（Canvas は ScreenSpaceOverlay なので、画面のピクセルと同じ）。動いている途中の位置も追える
    public Vector3 SurfacePosition
    {
        get
        {
            Rect r = rect.rect;
            float x = Mathf.Lerp(r.xMin, r.xMax, fill.rectTransform.anchorMax.x);
            return rect.TransformPoint(new Vector3(Mathf.Clamp(x, r.xMin + Inset, r.xMax - Inset), r.center.y, 0f));
        }
    }

    // parent の子に作る（置き場所は Rect で決める）。font は文字のフォント（null なら本文の字）
    public static EnergyGaugeView Create(string name, Transform parent, PlayerType owner, string label, float fontSize, TMP_FontAsset font)
    {
        Image back = NewImage(name, parent, BackColor);
        EnergyGaugeView v = back.gameObject.AddComponent<EnergyGaugeView>();
        v.rect = back.rectTransform;
        v.owner = owner;
        v.label = label;
        v.frame = back.gameObject.AddComponent<Outline>();
        v.SetFrame(FrameColor, 2f);

        v.fill = NewImage("Fill", back.transform, FillColor);
        RectTransform f = v.fill.rectTransform;
        f.anchorMin = Vector2.zero;
        f.anchorMax = new Vector2(0f, 1f);
        f.pivot = new Vector2(0f, 0.5f);
        f.offsetMin = new Vector2(Inset, Inset);
        f.offsetMax = new Vector2(-Inset, -Inset);

        v.tickRoot = new GameObject("Ticks", typeof(RectTransform)).GetComponent<RectTransform>();
        v.tickRoot.SetParent(back.transform, false);
        RuntimeUi.Stretch(v.tickRoot, new Vector2(0f, Inset), new Vector2(0f, -Inset));

        v.text = RuntimeUi.CreateText("Text", back.transform, "", fontSize, Color.white, TextAlignmentOptions.Center, font != null ? font : RuntimeUi.LoadFont());
        v.text.enableAutoSizing = true;
        v.text.fontSizeMin = fontSize * 0.6f;
        v.text.fontSizeMax = fontSize;
        v.text.textWrappingMode = TextWrappingModes.NoWrap;
        v.text.outlineColor = new Color32(30, 0, 18, 255); // 中身のピンクの上でも読めるように縁取る
        v.text.outlineWidth = 0.2f;
        RuntimeUi.Stretch(v.text.rectTransform, new Vector2(6f, 0f), new Vector2(-6f, 0f));
        return v;
    }

    // だれのエナジーか（本将棋型の 2人で対戦は、手番ごとに自分と相手のパネルが入れ替わる）。替わったら、待たせている分は捨てて、動かさずに出し直す
    public void SetOwner(PlayerType player)
    {
        if (owner == player) return;
        owner = player;
        held = 0;
        shownValue = -1;
        instant = true;
    }

    // 枠の色と太さ（手番・操作中の席を目立たせるとき）
    public void SetFrame(Color color, float width)
    {
        frame.effectColor = color;
        frame.effectDistance = new Vector2(width, -width);
    }

    // 値を渡す。max は上限（0 = 上限なし）。描くのは LateUpdate：同じフレームのうちに Hold されれば、増える前のまま見せられる
    public void Show(int value, int max)
    {
        this.value = value;
        this.max = max;
    }

    // これから光が届く分 amount を、Release まで表示に入れない
    public void Hold(int amount) => held += amount;

    // 光が届いた：待たせていた分 amount を表示に入れる
    public void Release(int amount) => held = Mathf.Max(0, held - amount);

    void LateUpdate()
    {
        if (value >= 0) Draw(Mathf.Max(0, value - held));
    }

    // 前回と同じなら何もしない
    void Draw(int value)
    {
        if (value == shownValue && max == shownMax) return;
        int delta = value - shownValue;
        shownValue = value;

        int scale = max > 0 ? max : UncappedScale;
        if (max != shownMax)
        {
            shownMax = max;
            BuildTicks(scale);
        }

        bool full = max > 0 && value >= max;
        text.text = max > 0 ? $"{label} {value} / {max}{(full ? "  MAX" : "")}" : $"{label} {value}";

        Vector2 anchor = new Vector2(Mathf.Clamp01((float)value / scale), 1f);
        Color color = full ? FullColor : FillColor;
        RectTransform f = fill.rectTransform;
        f.DOKill();
        fill.DOKill();
        if (instant)
        {
            instant = false;
            f.anchorMax = anchor;
            fill.color = color;
            return;
        }
        f.DOAnchorMax(anchor, FillDuration).SetEase(Ease.OutCubic).SetLink(gameObject);
        if (delta == 0) return;
        // 増えたら明るく・使ったら暗く光ってから、元の色へ戻る
        fill.color = delta > 0 ? GainFlash : SpendFlash;
        fill.DOColor(color, FillDuration * 1.4f).SetLink(gameObject);
    }

    // 目盛り（TickStep ごと。両端には引かない）
    void BuildTicks(int scale)
    {
        for (int i = tickRoot.childCount - 1; i >= 0; i--) Destroy(tickRoot.GetChild(i).gameObject);
        for (int n = TickStep; n < scale; n += TickStep)
        {
            RectTransform t = NewImage("Tick", tickRoot, TickColor).rectTransform;
            t.anchorMin = new Vector2((float)n / scale, 0f);
            t.anchorMax = new Vector2((float)n / scale, 1f);
            t.pivot = new Vector2(0.5f, 0.5f);
            t.anchoredPosition = Vector2.zero;
            t.sizeDelta = new Vector2(2f, 0f);
        }
    }

    static Image NewImage(string name, Transform parent, Color color)
    {
        Image img = RuntimeUi.CreatePanel(name, parent, color, false);
        img.raycastTarget = false;
        return img;
    }
}

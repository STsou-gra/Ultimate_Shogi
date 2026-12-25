using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

// タイトル画面のモードのカード（GameTitle シーンのヒエラルキーに置く）。TitleView が cards に並べて使う。
//  ・modeId：「versus」（通常対局）／「raid」（討伐任務）
//  ・見た目：選んでいるとき（on）と選んでいないとき（off）で、地・縁・影・文字の色を切り替える（SetFocused）
//  ・動き：選んでいる間は、絵が息をするように動き、縁が明滅し、影が伸び縮みする（Animate。TitleView が毎フレーム呼ぶ）
//  ・マウスを乗せたら Entered（TitleView が選んでいるカードを切り替える）
public class TitleModeCard : MonoBehaviour, IPointerEnterHandler
{
    [SerializeField] private string modeId = "versus";
    [SerializeField] private Button button;

    [Header("見た目（選んでいる／いない）")]
    [SerializeField] private Image fill;                  // カードの地（Button の押せる部分）
    [SerializeField] private Image ring;                  // 縁
    [SerializeField] private Image shadow;                // 選んでいるときだけ出す、ずらした影
    [SerializeField] private Color fillOn = Color.yellow, fillOff = Color.black;
    [SerializeField] private Color ringOn = Color.black, ringOff = Color.white;
    [SerializeField] private Graphic[] inks;              // 地の色に合わせて色を変える文字・図形
    [SerializeField] private Color inkOn = Color.black, inkOff = Color.white;
    [SerializeField] private Graphic[] accents;           // 選んでいないときだけ差し色にする文字（「VERSUS」など）
    [SerializeField] private Color accentOff = Color.yellow;

    [Header("動き")]
    [SerializeField] private RectTransform icon;          // 丸の中の絵・文字
    [SerializeField] private Color ringPulse = Color.red; // 選んでいるときの縁が、ringOn とこの色の間で明滅する

    Vector2 shadowHome;

    public string ModeId => modeId;
    public Button Button => button;
    public RectTransform Rect => (RectTransform)transform;

    public Action Entered;

    void Awake()
    {
        if (shadow != null) shadowHome = shadow.rectTransform.anchoredPosition;
    }

    public void Animate(float time, bool on)
    {
        float beat = 0.5f + 0.5f * Mathf.Sin(time * 4f);
        if (icon != null)
        {
            float scale = on ? 1f + 0.1f * beat : 1f;
            icon.localScale = new Vector3(scale, scale, 1f);
            icon.localEulerAngles = new Vector3(0f, 0f, on ? Mathf.Sin(time * 2f) * 5f : 0f);
        }
        if (on && ring != null) ring.color = Color.Lerp(ringOn, ringPulse, beat);
        if (on && shadow != null) shadow.rectTransform.anchoredPosition = shadowHome * (1f + 0.5f * beat);
    }

    public void SetFocused(bool on)
    {
        if (fill != null) fill.color = on ? fillOn : fillOff;
        if (ring != null) ring.color = on ? ringOn : ringOff;
        if (shadow != null) shadow.enabled = on;
        if (inks != null)
        {
            foreach (Graphic g in inks) if (g != null) g.color = on ? inkOn : inkOff;
        }
        if (accents != null)
        {
            foreach (Graphic g in accents) if (g != null) g.color = on ? inkOn : accentOff;
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        Entered?.Invoke();
    }
}

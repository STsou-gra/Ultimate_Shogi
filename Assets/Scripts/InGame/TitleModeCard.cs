using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// タイトル画面のモードのカード（GameTitle シーンのヒエラルキーに置く）。TitleView が cards に並べて使う。
//  ・modeId：「versus」（通常対局）／「raid」（討伐任務）
//  ・lines：説明の行。文は TitleView.ModeLines（戦闘型・ボスの定義から作る）で、開いたときに入れ直す（置いていなければ使わない）
//  ・見た目：選んでいるとき（on）と選んでいないとき（off）で、地・縁・影・文字の色を切り替える（SetFocused）
//  ・マウスを乗せたら Entered（TitleView が選んでいるカードを切り替える）
public class TitleModeCard : MonoBehaviour, IPointerEnterHandler
{
    [SerializeField] private string modeId = "versus";
    [SerializeField] private Button button;
    [SerializeField] private TextMeshProUGUI[] lines;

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

    public string ModeId => modeId;
    public Button Button => button;
    public RectTransform Rect => (RectTransform)transform;

    public Action Entered;

    public void SetLines(string[] texts)
    {
        if (lines == null || texts == null) return;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i] != null) lines[i].text = i < texts.Length ? texts[i] : "";
        }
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

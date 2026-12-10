using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// タイトル画面のモードのカード（GameTitle シーンのヒエラルキーに置く）。TitleView が cards に並べて使う。
//  ・modeId：「versus」（通常対局）／「raid」（討伐任務）
//  ・lines：説明の行。文は TitleView.ModeLines（戦闘型・ボスの定義から作る）で、開いたときに入れ直す
//  ・マウスを乗せたら Entered（TitleView が選んでいるカードを切り替える）
public class TitleModeCard : MonoBehaviour, IPointerEnterHandler
{
    [SerializeField] private string modeId = "versus";
    [SerializeField] private Color color = Color.white;   // カードの色（枠・光）
    [SerializeField] private Image frame;                 // 押せる本体（Button・Outline つき）
    [SerializeField] private Outline line;
    [SerializeField] private Image glow;                  // 選んでいるときの光（カードの後ろ）
    [SerializeField] private Button button;
    [SerializeField] private TextMeshProUGUI[] lines;

    public string ModeId => modeId;
    public Color Color => color;
    public Image Frame => frame;
    public Outline Line => line;
    public Image Glow => glow;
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

    public void OnPointerEnter(PointerEventData eventData)
    {
        Entered?.Invoke();
    }
}

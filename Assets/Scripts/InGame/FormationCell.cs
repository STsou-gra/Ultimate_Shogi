using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 駒の編成の画面（FormationView）の盤のマス。Formation シーンのヒエラルキーに置く。
// 盤のマス（x = 段、y = 筋。GameHelper.CalcPanelNum と同じ向き）。自陣のマスだけ button がある（押して駒を置く・外す）
public class FormationCell : MonoBehaviour
{
    [SerializeField] private int x;
    [SerializeField] private int y;
    [SerializeField] private Image image;
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private Button button;

    public int X => x;
    public int Y => y;
    public Image Image => image;
    public TextMeshProUGUI Label => label;
    public Button Button => button;
    public RectTransform Rect => (RectTransform)transform;
}

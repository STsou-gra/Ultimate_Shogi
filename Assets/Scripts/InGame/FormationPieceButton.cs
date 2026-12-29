using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 駒の編成の画面（FormationView）の駒のボタン。Formation シーンのヒエラルキーに置く。
// ① 初期配置の駒の列（絵・名前・コスト・置いた枚数）と、② 錬成駒のカード（絵・名前・エナジー・状態の文）で使う（type の駒）
public class FormationPieceButton : MonoBehaviour
{
    public enum Look { Normal, Picked, Auto } // ふつう・選んでいる（赤）・選ばなくてよい（緑）

    [SerializeField] private PieceType type;
    [SerializeField] private Button button;
    [SerializeField] private Image image;
    [SerializeField] private Outline outline;
    [SerializeField] private Image icon;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private GameObject countBadge;       // ① だけ
    [SerializeField] private TextMeshProUGUI countText;
    [SerializeField] private TextMeshProUGUI statusText;  // ② の大きいカードだけ

    public PieceType Type => type;
    public Button Button => button;

    // 絵・名前・コスト（unit が空なら数字だけ）
    public void Bind(int cost, string unit)
    {
        LoadoutArt.SetPiece(icon, type);
        nameText.text = PieceNames.Full(type);
        costText.text = string.IsNullOrEmpty(unit) ? cost.ToString() : LoadoutArt.Cost(cost, unit);
    }

    public void Paint(Look look)
    {
        image.color = look == Look.Picked ? LoadoutArt.Picked : look == Look.Auto ? LoadoutArt.Auto : LoadoutArt.Tile;
        LoadoutArt.SetLine(outline, look == Look.Picked ? Color.white : look == Look.Auto ? LoadoutArt.Good : LoadoutArt.TileLine, 2f);
    }

    // 盤に置いている枚数（0 なら隠す）
    public void SetCount(int n)
    {
        if (countBadge == null) return;
        countBadge.SetActive(n > 0);
        countText.text = $"×{n}";
    }

    public void SetStatus(string text, Color color)
    {
        if (statusText == null) return;
        statusText.text = text;
        statusText.color = color;
    }
}

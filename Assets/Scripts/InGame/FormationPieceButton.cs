using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 駒の編成の画面（FormationView）の駒のボタン。Formation シーンのヒエラルキーに置く。
// ① 初期配置の駒の列（絵・名前・コスト・置いた枚数）と、② 錬成駒のカード（ForgePickPage。絵・名前・エナジー・状態の文）で使う（type の駒）
public class FormationPieceButton : MonoBehaviour
{
    public enum Look { Normal, Picked } // ふつう・選んでいる（赤）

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

    // 絵・名前・コスト（unit が空なら数字だけ。costColor がなければ部品の色のまま）
    public void Bind(int cost, string unit, Color? costColor = null)
    {
        LoadoutArt.SetPiece(icon, type);
        nameText.text = PieceNames.Full(type);
        costText.text = string.IsNullOrEmpty(unit) ? cost.ToString() : LoadoutArt.Cost(cost, unit);
        if (costColor.HasValue) costText.color = costColor.Value;
    }

    public void Paint(Look look)
    {
        image.color = look == Look.Picked ? LoadoutArt.Picked : LoadoutArt.Tile;
        LoadoutArt.SetLine(outline, look == Look.Picked ? Color.white : LoadoutArt.TileLine, 2f);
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

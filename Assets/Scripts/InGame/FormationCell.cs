using UnityEngine;
using UnityEngine.UI;

// 自陣の盤のマス。Formation シーン（FormationView。押して駒を置く・外す）と、出撃準備の小さな盤（RaidReviewView。見るだけで button はない）の
// ヒエラルキーに置く。x = 段、y = 筋（GameHelper.CalcPanelNum と同じ向き）
public class FormationCell : MonoBehaviour
{
    static readonly Color GhostColor = new Color(1f, 1f, 1f, 0.5f);

    [SerializeField] private int x;
    [SerializeField] private int y;
    [SerializeField] private Image image;
    [SerializeField] private Image piece;    // 駒の絵
    [SerializeField] private Button button;

    public int X => x;
    public int Y => y;
    public Image Image => image;
    public Button Button => button;
    public RectTransform Rect => (RectTransform)transform;

    // 置いてある駒（type。なければ空きマス）。ghost：これから置く駒の予告（半透明。type がないときだけ）
    public void Show(PieceType? type, PieceType? ghost = null)
    {
        image.color = type.HasValue ? LoadoutArt.CellFilled : LoadoutArt.CellEmpty;
        PieceType? shown = type ?? ghost;
        piece.gameObject.SetActive(shown.HasValue);
        if (!shown.HasValue) return;
        LoadoutArt.SetPiece(piece, shown.Value);
        if (!type.HasValue) piece.color = GhostColor;
    }
}

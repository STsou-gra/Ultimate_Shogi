using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 駒の編成の画面（FormationView）の駒のボタン。Formation シーンのヒエラルキーに置く。
// ① 配置の「駒（名前とコスト）」「オリジナル駒」のボタンと、② 錬成駒のカードで使う（type の駒）
public class FormationPieceButton : MonoBehaviour
{
    [SerializeField] private PieceType type;
    [SerializeField] private Button button;
    [SerializeField] private Image image;
    [SerializeField] private Outline outline;
    [SerializeField] private TextMeshProUGUI label;

    public PieceType Type => type;
    public Button Button => button;
    public Image Image => image;
    public Outline Outline => outline;
    public TextMeshProUGUI Label => label;

    // このカードを複製して、別の駒のカードを作る（ボスの駒の錬成駒のカード。FormationView.AddMissingForgeCards）
    public FormationPieceButton CloneFor(PieceType newType)
    {
        FormationPieceButton b = Instantiate(this, transform.parent);
        b.type = newType;
        b.name = "Forge_" + newType;
        return b;
    }
}

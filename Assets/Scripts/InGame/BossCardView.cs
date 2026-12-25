using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ボス選択の画面のカード（BossSelect シーンのヒエラルキーに置く）。BossSelectView が cards に並べて使う。
//  ・bossId：BossDefs のボスの Id。comingSoon のカードは選べない（「coming soon！」）
//  ・Bind で、ボスの定義（BossDefs）から絵・名前・肩書きを入れる（定義を直すと表示も変わる）。説明の文は出さない
//  ・準備中のボス（BossDef.Implemented = false）は、絵の代わりに頭文字を出し、文を灰色にする
public class BossCardView : MonoBehaviour
{
    static readonly Color ReadyColor = RuntimeUi.ArcadeInk;
    static readonly Color NotReadyColor = new Color(0.1f, 0.1f, 0.12f, 1f);

    [SerializeField] private string bossId;
    [SerializeField] private bool comingSoon;
    [SerializeField] private Button button;
    [SerializeField] private Outline line;
    [SerializeField] private Image background;
    [SerializeField] private Image band;
    [SerializeField] private Image art;               // ボスの絵（盤上と同じ絵）
    [SerializeField] private TextMeshProUGUI glyph;   // まだ遊べないボスの頭文字
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI infoText;
    [SerializeField] private TextMeshProUGUI descriptionText;

    public string BossId => bossId;
    public bool ComingSoon => comingSoon;
    public Button Button => button;
    public Outline Line => line;
    public RectTransform Rect => (RectTransform)transform;
    public BossDef Def => comingSoon ? null : BossDefs.ById(bossId);

    // 選べるか（定義があって、移植済み）
    public bool Selectable => Def != null && Def.Implemented;

    // シーンにカードのないボス（BossSelectView が既存のカードを複製して使う）：表示するボスを入れ替える
    public void SetBoss(string id)
    {
        bossId = id ?? "";
        comingSoon = false;
    }

    // 絵・名前・肩書きだけのカードにする：シーンの説明の文（Info・Description）を隠し、空いた分だけ絵と名前を大きくする
    void LayOutArtOnly()
    {
        if (infoText != null) infoText.gameObject.SetActive(false);
        if (descriptionText != null) descriptionText.gameObject.SetActive(false);
        if (band != null) Put(band.rectTransform, 82f, new Vector2(392f, 448f));
        if (art != null) Put(art.rectTransform, 82f, new Vector2(370f, 400f));
        if (glyph != null)
        {
            Put(glyph.rectTransform, 82f, new Vector2(370f, 400f));
            glyph.fontSize = 240f;
        }
        if (nameText != null)
        {
            Put(nameText.rectTransform, -196f, new Vector2(380f, 80f));
            nameText.fontSize = 60f;
        }
        if (titleText != null)
        {
            Put(titleText.rectTransform, -258f, new Vector2(380f, 44f));
            titleText.fontSize = 28f;
        }
    }

    static void Put(RectTransform rt, float y, Vector2 size)
    {
        rt.anchoredPosition = new Vector2(0f, y);
        rt.sizeDelta = size;
    }

    public void Bind()
    {
        BossDef def = Def;
        if (comingSoon || def == null) return;
        Color color = RuntimeUi.Hex(def.Color);
        bool ready = def.Implemented;
        LayOutArtOnly();
        if (background != null) background.color = ready ? ReadyColor : NotReadyColor;
        if (band != null) band.color = RuntimeUi.WithAlpha(color, ready ? 0.3f : 0.12f);
        // 盤上の絵のないボス（棋士：本将棋型で、盤上にボスの絵を出さない）は、絵の代わりに頭文字を大きく出す
        bool hasArt = ready && !def.IsShogiBoss;
        if (art != null) art.gameObject.SetActive(hasArt);
        // 盤上と同じ駒の絵（Effect/BossSprites.cs）。シーンにないボス（要塞）は赤鬼王のカードの複製なので、ここで入れ替わる
        if (art != null && hasArt)
        {
            art.sprite = MagicSprites.BossSprite(def.Id);
            art.preserveAspect = true;
        }
        if (glyph != null)
        {
            glyph.gameObject.SetActive(!hasArt);
            glyph.text = def.Name.Substring(0, 1);
            glyph.color = RuntimeUi.WithAlpha(color, ready ? 0.95f : 0.5f);
        }

        Color text = ready ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
        if (nameText != null)
        {
            nameText.text = def.Name;
            nameText.color = text;
        }
        if (titleText != null)
        {
            titleText.text = ready ? def.Title ?? "" : "準備中";
            titleText.color = ready ? new Color(1f, 0.8f, 0.74f, 1f) : text;
        }
    }
}

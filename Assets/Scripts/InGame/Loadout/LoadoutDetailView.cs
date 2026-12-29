using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 編成の画面の右の説明欄（プレハブ Assets/Prefabs/Loadout/LoadoutDetail.prefab）。カーソルのある駒・魔法を 1 つだけ説明する：
//  上：絵・名前・札・コスト ／ 中：マスの図（LoadoutDiagram）とひとこと説明 ／ 下：補足の箱
// 文は対局画面・ルール説明と同じもの（RulesBook・RaidRulesBook）を使う
public class LoadoutDetailView : MonoBehaviour
{
    [Header("References（プレハブの部品）")]
    [SerializeField] private GameObject artBox;
    [SerializeField] private Image pieceArt;
    [SerializeField] private Image magicArt;
    [SerializeField] private TextMeshProUGUI magicGlyph;
    [SerializeField] private RectTransform headTexts;          // 名前・札・コストをまとめたもの（絵がないときは左に寄せる）
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private GameObject[] tags;                // 名前の下の札
    [SerializeField] private TextMeshProUGUI[] tagTexts;
    [SerializeField] private Outline[] tagLines;
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private GameObject diagramRoot;
    [SerializeField] private TextMeshProUGUI diagramCaption;
    [SerializeField] private GridLayoutGroup diagramGrid;
    [SerializeField] private Image[] diagramCells;             // 9×9 マス分
    [SerializeField] private TextMeshProUGUI diagramMark;      // 図の中の駒の字
    [SerializeField] private RectTransform bodyRect;
    [SerializeField] private TextMeshProUGUI bodyText;
    [SerializeField] private GameObject noteBox;
    [SerializeField] private TextMeshProUGUI noteText;
    [SerializeField] private Button moreButton;                // 「くわしい説明」（魔法だけ。DeckSelectController が SkillDetailPopup を開く）

    const float DiagramSize = 186f;   // 図の横幅の目安
    const float DiagramGap = 3f;
    const float HeadLeft = 172f;      // 絵の右から始まる位置
    const float BodyGap = 22f;
    static readonly Color BodyCell = RuntimeUi.Hex(0xe3c083);
    static readonly Color EmptyCell = RuntimeUi.Hex(0x23232c);

    public Button MoreButton => moreButton;

    // 駒 type。cost・unit は「6 コスト」「3 エナジー」、tagList は名前の下の札、note は下の箱
    public void ShowPiece(PieceType type, int cost, string unit, string[] tagList, string note)
    {
        SetArt(true);
        moreButton.gameObject.SetActive(false);
        magicArt.gameObject.SetActive(false);
        pieceArt.gameObject.SetActive(true);
        LoadoutArt.SetPiece(pieceArt, type);
        nameText.text = PieceNames.Full(type);
        costText.text = LoadoutArt.Cost(cost, unit);
        SetTags(tagList, null);
        ForgeRecipeBook book = ForgeRecipeBook.LoadDefault();
        ForgeRecipe recipe = book != null ? book.recipes.Find(r => r != null && r.pieceType == type) : null;
        bodyText.text = RulesBook.PieceDescription(type, recipe);
        ShowDiagram(LoadoutDiagram.OfPiece(type), RuntimeUi.ArcadeYellow, type == RaidRules.KingType ? "王" : PieceNames.Short(type).Substring(0, 1));
        SetNote(note);
    }

    // 魔法 skill。shogi：本将棋型（手番制）・versus：通常対局（説明の文が変わる。RulesBook.RaidMagicText）
    // more：補足（RulesBook.MagicDetailLines）があるので「くわしい説明」を出す
    public void ShowMagic(SkillDefinition skill, bool shogi, bool versus, bool more)
    {
        SetArt(true);
        moreButton.gameObject.SetActive(more);
        pieceArt.gameObject.SetActive(false);
        magicArt.gameObject.SetActive(true);
        LoadoutArt.SetMagic(magicArt, magicGlyph, skill);
        nameText.text = skill.skillName;
        costText.text = LoadoutArt.Cost(skill.cost, LoadoutArt.Energy);
        bool once = skill.rank == SkillRank.Transcendent;
        SetTags(once ? new[] { SkillRanks.Label(skill.rank), "1 対局に 1 回" } : new[] { SkillRanks.Label(skill.rank) }, SkillRanks.ColorOf(skill.rank));
        string full = RulesBook.MagicDescription(skill);
        string brief = RulesBook.RaidMagicText(skill, shogi, versus);
        bodyText.text = brief != null ? brief + "。" : full;
        ShowDiagram(LoadoutDiagram.OfMagic(skill.Id), skill.color, "王");
        SetNote(brief != null ? $"<color=#FFD400>くわしく</color>\n<size=88%>{full}</size>" : null);
    }

    // 絵も図もない説明（おすすめ編成のボタンなど）
    public void ShowText(string title, string[] tagList, string body, string note)
    {
        SetArt(false);
        moreButton.gameObject.SetActive(false);
        nameText.text = title;
        costText.text = "";
        SetTags(tagList, null);
        bodyText.text = body;
        ShowDiagram(null, Color.white, "");
        SetNote(note);
    }

    void SetArt(bool shown)
    {
        artBox.SetActive(shown);
        headTexts.offsetMin = new Vector2(shown ? HeadLeft : 0f, headTexts.offsetMin.y);
    }

    void SetTags(string[] texts, Color? firstColor)
    {
        for (int i = 0; i < tags.Length; i++)
        {
            bool used = texts != null && i < texts.Length && !string.IsNullOrEmpty(texts[i]);
            tags[i].SetActive(used);
            if (!used) continue;
            Color c = i == 0 && firstColor.HasValue ? firstColor.Value : Color.white;
            tagTexts[i].text = texts[i];
            tagTexts[i].color = c;
            LoadoutArt.SetLine(tagLines[i], c, 2f);
        }
    }

    void SetNote(string text)
    {
        noteBox.SetActive(!string.IsNullOrEmpty(text));
        noteText.text = text;
    }

    void ShowDiagram(LoadoutDiagram d, Color main, string mark)
    {
        diagramRoot.SetActive(d != null);
        float left = 0f;
        if (d != null)
        {
            // 横の幅を DiagramSize にそろえる。縦に長い図（巨人）は、高さもこの 1.3 倍までに収める
            float cell = Mathf.Floor(Mathf.Min((DiagramSize - DiagramGap * (d.Cols - 1)) / d.Cols, (DiagramSize * 1.3f - DiagramGap * (d.Rows - 1)) / d.Rows));
            diagramGrid.cellSize = new Vector2(cell, cell);
            diagramGrid.spacing = new Vector2(DiagramGap, DiagramGap);
            diagramGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            diagramGrid.constraintCount = d.Cols;
            diagramCaption.text = d.Caption;
            Color sub = Color.Lerp(EmptyCell, main, 0.4f);
            int n = d.Rows * d.Cols;
            for (int i = 0; i < diagramCells.Length; i++)
            {
                diagramCells[i].gameObject.SetActive(i < n);
                if (i >= n) continue;
                DiagramCell kind = d.Cells[i / d.Cols, i % d.Cols];
                diagramCells[i].color = kind == DiagramCell.Body ? BodyCell : kind == DiagramCell.Main ? main : kind == DiagramCell.Sub ? sub : EmptyCell;
            }
            bool marked = d.MarkRow >= 0;
            diagramMark.gameObject.SetActive(marked);
            if (marked)
            {
                diagramMark.text = mark;
                diagramMark.fontSize = cell * 0.7f;
                RectTransform rt = diagramMark.rectTransform; // 左上から
                rt.sizeDelta = new Vector2(cell, cell);
                rt.anchoredPosition = new Vector2(d.MarkCol * (cell + DiagramGap), -d.MarkRow * (cell + DiagramGap));
            }
            left = Mathf.Max(DiagramSize, d.Cols * (cell + DiagramGap)) + BodyGap;
        }
        bodyRect.offsetMin = new Vector2(left, bodyRect.offsetMin.y);
    }
}

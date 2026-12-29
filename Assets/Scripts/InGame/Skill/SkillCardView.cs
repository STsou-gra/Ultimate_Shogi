using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 魔法スキルの編成画面のカード（プレハブ Assets/Prefabs/SkillOptionButton.prefab）：絵・名前・コストだけの小さなカード。
//  ・説明は、カーソルを合わせたときに右の説明欄（LoadoutDetailView）に出す
//  ・選んでいる魔法は赤い塗りと白い枠。必ず入れる魔法（要塞の剣・ワープ）は「必須」、候補が選ぶ数以下で自動で選ばれている魔法は「自動」の札
//  ・カーソル（黄色い枠）は PadButtonNavigator が付ける
//  ・大きさは並べる親（ランクの欄の GridLayoutGroup。DeckSelectController が行数から決める）
public class SkillCardView : MonoBehaviour
{
    [Header("References（プレハブの部品）")]
    [SerializeField] private Button button;
    [SerializeField] private Image background;
    [SerializeField] private Outline outline;
    [SerializeField] private Image icon;
    [SerializeField] private TextMeshProUGUI glyph;      // 絵のない魔法の 1 文字目
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private GameObject lockTag;         // 「必須」「自動」の札
    [SerializeField] private TextMeshProUGUI lockText;

    public SkillDefinition Skill { get; private set; }
    public Button Button => button;

    public void Bind(SkillDefinition skill)
    {
        Skill = skill;
        LoadoutArt.SetMagic(icon, glyph, skill);
        nameText.text = skill.skillName.Replace("・", "・\n"); // 長い名前（アンデッド・パラダイス）は「・」で 2 行に
        costText.text = LoadoutArt.Cost(skill.cost, LoadoutArt.Energy);
        SetState(false, null);
    }

    // selected：選んでいる。lockLabel：変えられない魔法の札（変えられるなら null）
    public void SetState(bool selected, string lockLabel)
    {
        background.color = selected ? LoadoutArt.Picked : LoadoutArt.Tile;
        LoadoutArt.SetLine(outline, selected ? Color.white : LoadoutArt.TileLine, 2f);
        lockTag.SetActive(lockLabel != null);
        lockText.text = lockLabel;
    }
}

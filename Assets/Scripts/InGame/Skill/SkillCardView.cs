using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// 編成画面の魔法スキルカード（Prototype の src/ui/SkillCard.js の SkillCard）。選択肢ボタンのプレハブ（SkillOptionButton）に付けてある：
//  ・上から ランク・名前・説明の書き出し（入りきらなければ「…」で切る）、下の段に コスト（左）と「詳細」ボタン（右）。部品はプレハブの子に置いてある
//  ・説明の全文と補足は「詳細」（onDetail）で SkillDetailPopup に出す。「詳細」を押してもカードの選択は切り替わらない
//  ・この枠に入っている魔法は「選択中」、同じプレイヤーのほかの枠に入っている魔法は「選択済み」（押せない）
//  ・キーボードで選んでいるカードは金色の枠（DeckSelectController が SetFocused で付ける）
// 説明の文は RulesBook.MagicDescription（ルール説明の一覧と同じ文）
public class SkillCardView : MonoBehaviour, IPointerEnterHandler
{
    public const float Width = 250f;
    public const float Height = 160f;

    static readonly Color CardColor = RuntimeUi.Hex(0x241736);
    static readonly Color SelectedColor = RuntimeUi.Hex(0x3a2a58);
    static readonly Color FocusColor = RuntimeUi.Hex(0xffd54a);

    [Header("References（プレハブの部品）")]
    [SerializeField] private Button button;
    [SerializeField] private Image background;
    [SerializeField] private Outline outline;
    [SerializeField] private TextMeshProUGUI rankText;
    [SerializeField] private TextMeshProUGUI badge;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private Button detailButton;

    public SkillDefinition Skill { get; private set; }
    public Button Button => button;
    public Button DetailButton => detailButton;

    Action<SkillCardView> onHover;
    bool selected, usedElsewhere, focused;

    // obj（選択肢ボタンのプレハブから作ったもの）に skill の中身を入れる。onDetail：「詳細」が押されたとき、onHover：マウスが乗ったとき（キーボードの選択を合わせる）
    public static SkillCardView Decorate(GameObject obj, SkillDefinition skill, Action<SkillCardView> onDetail, Action<SkillCardView> onHover)
    {
        SkillCardView card = obj.GetComponent<SkillCardView>();
        if (card == null)
        {
            Debug.LogError($"{obj.name} に SkillCardView がありません（選択肢ボタンのプレハブに付けてください）");
            return null;
        }
        card.Bind(skill, onDetail, onHover);
        return card;
    }

    void Bind(SkillDefinition skill, Action<SkillCardView> onDetail, Action<SkillCardView> onHover)
    {
        Skill = skill;
        this.onHover = onHover;
        if (rankText != null)
        {
            rankText.text = SkillRanks.Label(skill.rank);
            rankText.color = SkillRanks.ColorOf(skill.rank);
        }
        if (nameText != null) nameText.text = skill.skillName;
        if (descriptionText != null) descriptionText.text = RulesBook.MagicDescription(skill);
        if (costText != null) costText.text = $"<size=24>{skill.cost}</size> エナジー";
        if (detailButton != null)
        {
            // 子のボタンがクリックを受けるので、カードの選択（親の Button）は切り替わらない
            detailButton.onClick.RemoveAllListeners();
            detailButton.onClick.AddListener(() => { RuntimeUi.ClearUiSelection(); onDetail?.Invoke(this); });
        }
        Redraw();
    }

    public void SetState(bool selected, bool usedElsewhere)
    {
        this.selected = selected;
        this.usedElsewhere = usedElsewhere;
        if (Button != null) Button.interactable = !usedElsewhere;
        Redraw();
    }

    public void SetFocused(bool focused)
    {
        this.focused = focused;
        Redraw();
    }

    public bool CanChoose => !usedElsewhere;

    void Redraw()
    {
        if (Skill == null) return;
        if (background != null) background.color = selected ? SelectedColor : CardColor;
        if (outline != null)
        {
            outline.effectColor = focused ? FocusColor : selected ? Skill.color : RuntimeUi.WithAlpha(Skill.color, 0.55f);
            outline.effectDistance = focused || selected ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
        }
        if (badge != null)
        {
            badge.text = selected ? "● 選択中" : usedElsewhere ? "選択済み" : "";
            badge.color = selected ? RuntimeUi.GoldColor : RuntimeUi.Hex(0x9e9e9e);
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        onHover?.Invoke(this);
    }
}

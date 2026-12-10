using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// 編成画面の魔法スキルカード（Prototype の src/ui/SkillCard.js の SkillCard）。選択肢ボタンのプレハブ（SkillOptionButton）に付けてある：
//  ・上から ランク・名前・説明の書き出し（入りきらなければ「…」で切る）、下の段に コスト（左）と「詳細」ボタン（右）。部品はプレハブの子に置いてある
//  ・説明の全文と補足は「詳細」（onDetail）で SkillDetailPopup に出す。「詳細」を押してもカードの選択は切り替わらない
//  ・選んでいる魔法は「● 選択中」、候補が選ぶ数以下で自動で選ばれている魔法は「● 自動で選択」（押しても変わらず、揺れる）
//  ・キーボードで選んでいるカードは金色の枠（DeckSelectController が SetFocused で付ける）
//  ・大きさは編成画面が SetSize で変える（ランクの候補の数に合わせて 1 列に並べるため。名前・説明の幅も合わせる）
// 説明の文は RulesBook.MagicDescription（ルール説明の一覧と同じ文）
public class SkillCardView : MonoBehaviour, IPointerEnterHandler
{
    public const float Width = 250f;
    public const float Height = 160f;

    static readonly Color CardColor = RuntimeUi.ArcadeOff;
    static readonly Color SelectedColor = RuntimeUi.Hex(0x6b0f17);
    static readonly Color FocusColor = RuntimeUi.ArcadeYellow;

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
    bool selected, locked, focused;
    Tween shakeTween;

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

    // selected：選んでいる。locked：候補が選ぶ数以下なので自動で選ばれていて、変えられない
    public void SetState(bool selected, bool locked)
    {
        this.selected = selected;
        this.locked = locked;
        Redraw();
    }

    // カードの大きさを変える（部品はプレハブで左上・左下・右上・右下に付けてあるので、幅のある文だけ伸ばす）
    public void SetSize(float width, float height)
    {
        RectTransform rt = (RectTransform)transform;
        rt.sizeDelta = new Vector2(width, height);
        float inner = Mathf.Max(40f, width - 24f);
        if (nameText != null) nameText.rectTransform.sizeDelta = new Vector2(inner, nameText.rectTransform.sizeDelta.y);
        if (descriptionText != null) descriptionText.rectTransform.sizeDelta = new Vector2(inner, descriptionText.rectTransform.sizeDelta.y);
        if (rankText != null) rankText.rectTransform.sizeDelta = new Vector2(Mathf.Max(40f, width - 24f - 100f), rankText.rectTransform.sizeDelta.y);
    }

    // 選べないとき（枠がいっぱい・自動で選択）に左右に揺らす（Prototype の SkillCard.shake）
    public void Shake()
    {
        RectTransform rt = (RectTransform)transform;
        if (shakeTween != null && shakeTween.IsActive()) shakeTween.Complete();
        shakeTween = rt.DOPunchAnchorPos(new Vector2(10f, 0f), 0.35f, 10, 0.5f).SetLink(gameObject);
    }

    public void SetFocused(bool focused)
    {
        this.focused = focused;
        Redraw();
    }

    public bool IsLocked => locked;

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
            badge.text = !selected ? "" : locked ? "● 自動で選択" : "● 選択中";
            badge.color = RuntimeUi.GoldColor;
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        onHover?.Invoke(this);
    }
}

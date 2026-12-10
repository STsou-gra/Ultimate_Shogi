using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 魔法スキルの説明のポップアップ（Prototype の src/ui/SkillCard.js の createSkillDetailPopup）。
// 編成画面のカードの「詳細」で開く：ランク・手番（超常魔法は「1対局1回」）・名前・コスト・説明の全文・補足。
//  ・カード（anchor）の下に出し、入らなければ上に出す。左右・上下は画面に収める
//  ・「閉じる」・ポップアップの外のクリック・Close()（Esc は DeckSelectController が呼ぶ）で閉じる。外側は暗くなり、後ろのカードは押せない
//  ・同時に 1 つだけ（開き直すと前のものは閉じる）
// 文はルール説明と同じ（RulesBook.MagicTagText・MagicDescription・MagicDetailLines）。
// OrganizationScene のヒエラルキーに置く（このコンポーネントのオブジェクトは出したまま、root（Canvas）を出し入れする）。
// 文の長さに合わせて、説明・補足・「閉じる」の高さと枠の大きさを開くたびに合わせる
public class SkillDetailPopup : MonoBehaviour
{
    const float BoxWidth = 460f;
    const float Pad = 20f;
    const float Margin = 12f;

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private GameObject root;            // ポップアップの Canvas（閉じている間は隠す）
    [SerializeField] private Button shade;               // 外側（クリックで閉じる）
    [SerializeField] private RectTransform box;
    [SerializeField] private Outline frame;
    [SerializeField] private Image bar;
    [SerializeField] private TextMeshProUGUI tagText;
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private TextMeshProUGUI detailsText;
    [SerializeField] private Button closeButton;

    static SkillDetailPopup instance;

    Action onClosed;
    SkillDefinition skill;

    public static bool IsOpen => instance != null && instance.skill != null;
    public static SkillDefinition OpenSkill => instance != null ? instance.skill : null;

    void Awake()
    {
        instance = this;
        if (shade != null) shade.onClick.AddListener(Close);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        if (root != null) root.SetActive(false);
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // skill の説明を anchor（カード）の近くに開く。src は補足を作るのに使う（鳥の錬成の有無など。null でもよい）。
    // onClosed：閉じたとき（「閉じる」・外側のクリック・Close）
    public static SkillDetailPopup Open(SkillDefinition skill, RectTransform anchor, RulesSources src, Action onClosed = null)
    {
        CloseCurrent();
        if (skill == null) return null;
        if (instance == null)
        {
            Debug.LogWarning("魔法の説明のポップアップ（SkillDetailPopup）がシーンにありません");
            return null;
        }
        instance.Show(skill, anchor, src, onClosed);
        return instance;
    }

    public static void CloseCurrent()
    {
        if (instance != null) instance.Close();
    }

    public void Close()
    {
        if (skill == null) return;
        skill = null;
        RuntimeUi.ClearUiSelection();
        if (root != null) root.SetActive(false);
        Action closed = onClosed;
        onClosed = null;
        closed?.Invoke();
    }

    void Show(SkillDefinition skill, RectTransform anchor, RulesSources src, Action onClosed)
    {
        this.skill = skill;
        this.onClosed = onClosed;
        root.SetActive(true);

        frame.effectColor = skill.color;
        bar.color = skill.color;
        tagText.text = RulesBook.MagicTagText(skill);
        tagText.color = SkillRanks.ColorOf(skill.rank);
        costText.text = $"{skill.cost} エナジー";
        nameText.text = skill.skillName;

        float inner = BoxWidth - Pad * 2f;
        float y = 80f; // 名前の下
        y = SetBlock(descriptionText, RulesBook.MagicDescription(skill), inner, y);
        string details = FormatDetails(RulesBook.MagicDetailLines(skill, src));
        detailsText.gameObject.SetActive(details.Length > 0);
        if (details.Length > 0) y = SetBlock(detailsText, details, inner, y + 10f);

        RectTransform closeRt = (RectTransform)closeButton.transform;
        RuntimeUi.Place(closeRt, new Vector2(1f, 1f), new Vector2(Pad, y + 14f), closeRt.sizeDelta);
        float height = y + 14f + closeRt.sizeDelta.y + Pad;
        box.sizeDelta = new Vector2(BoxWidth, height);
        PlaceNear((RectTransform)root.transform, box, anchor, height);
    }

    // 折り返す文を y から置き、次の y を返す
    static float SetBlock(TextMeshProUGUI t, string text, float width, float y)
    {
        t.text = text;
        float h = Mathf.Ceil(t.GetPreferredValues(text, width, 0f).y) + 2f;
        RuntimeUi.Place(t.rectTransform, new Vector2(0f, 1f), new Vector2(Pad, y), new Vector2(width, h));
        return y + h;
    }

    // 補足の行（RulesLine）を 1 項目 1 行に。字下げ 1 は「・」、2 は 1 字下げて「－」（折り返した行もそろえる）
    public static string FormatDetails(List<RulesLine> lines)
    {
        StringBuilder sb = new StringBuilder();
        if (lines == null) return "";
        foreach (RulesLine line in lines)
        {
            if (line == null || string.IsNullOrEmpty(line.Text)) continue;
            if (sb.Length > 0) sb.Append('\n');
            if (line.Kind == RulesLineKind.Sub) sb.Append(line.Text);
            else if (line.Indent >= 2) sb.Append("<indent=1em>－<indent=2em>").Append(line.Text).Append("</indent>");
            else sb.Append("・<indent=1em>").Append(line.Text).Append("</indent>");
        }
        return sb.ToString();
    }

    // anchor（カード）の下に置く（入らなければ上）。画面からはみ出さないように寄せる
    static void PlaceNear(RectTransform root, RectTransform box, RectTransform anchor, float height)
    {
        Canvas.ForceUpdateCanvases();
        Rect area = root.rect; // 中心が原点
        box.anchorMin = box.anchorMax = new Vector2(0.5f, 0.5f);
        box.pivot = new Vector2(0f, 1f); // 左上
        float minX = area.xMin + Margin, maxX = area.xMax - Margin - BoxWidth;
        float minTop = area.yMin + Margin + height, maxTop = area.yMax - Margin;

        Vector2 left = Vector2.zero, right = Vector2.zero;
        bool hasAnchor = anchor != null && CardRect(root, anchor, out left, out right);
        float x, top;
        if (!hasAnchor)
        {
            x = -BoxWidth / 2f;
            top = height / 2f;
        }
        else
        {
            // left = カードの左下、right = 右上（root のローカル座標）
            x = (left.x + right.x) / 2f - BoxWidth / 2f;
            top = left.y - 10f;                                 // カードの下
            if (top - height < area.yMin + Margin) top = right.y + 10f + height; // 入らなければカードの上
        }
        x = Mathf.Clamp(x, minX, Mathf.Max(minX, maxX));
        top = Mathf.Clamp(top, Mathf.Min(minTop, maxTop), maxTop);
        box.anchoredPosition = new Vector2(x, top);
    }

    // カードの左下・右上を root のローカル座標で
    static bool CardRect(RectTransform root, RectTransform anchor, out Vector2 bottomLeft, out Vector2 topRight)
    {
        bottomLeft = topRight = Vector2.zero;
        Canvas cardCanvas = anchor.GetComponentInParent<Canvas>();
        if (cardCanvas == null) return false;
        Canvas rootCanvas = cardCanvas.rootCanvas;
        Camera cam = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
        Vector3[] corners = new Vector3[4];
        anchor.GetWorldCorners(corners); // 左下・左上・右上・右下
        Vector2 s0 = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
        Vector2 s2 = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
        bool ok0 = RectTransformUtility.ScreenPointToLocalPointInRectangle(root, s0, null, out bottomLeft);
        bool ok2 = RectTransformUtility.ScreenPointToLocalPointInRectangle(root, s2, null, out topRight);
        return ok0 && ok2;
    }
}

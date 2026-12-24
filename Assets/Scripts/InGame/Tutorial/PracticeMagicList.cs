using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

// 通常対戦のチュートリアルの自由練習：左の列に、全部の魔法スキルを小さいマスで並べる（ふつうのスキルボタンは 5 枠だけなので、その間は隠す）。
// クリックで使う。使える魔法は地が赤、使えないものは黒。1〜5 のキー・RT ＋ ボタンが付いている魔法には、そのキーを出す
// （討伐任務の自由練習は、いつもの一覧 RaidLoadoutView が全部を出すので、これは使わない）
public class PracticeMagicList : MonoBehaviour
{
    private const int Columns = 2;
    private const float Gap = 6f;
    private const float Top = 96f;         // 列の上からの距離（「魔法スキル」の見出しの下）
    private const float Bottom = 850f;     // 下端（棋譜・ルールのボタンの上）
    private const float MaxCell = 62f;     // マスの高さの上限
    private static readonly Vector2 Side = new Vector2(16f, 374f); // 左右の端

    private GameSystem game;
    private LoadoutCells cells;
    private readonly List<int> order = new List<int>(); // マス i の魔法の、編成の番号（コストの安い順）
    private int[] shownUsable;
    private float nextRefresh;
    private bool shown;

    public void Bind(GameSystem gameSystem) => game = gameSystem;

    public void Show(bool on)
    {
        if (on && cells == null) Build();
        shown = on && cells != null;
        if (cells != null) cells.Root.gameObject.SetActive(shown);
        nextRefresh = 0f;
        game.HidesSkillSlots = shown;
        game.RefreshTutorialButtons();
    }

    void Build()
    {
        RaidLoadoutView view = FindAnyObjectByType<RaidLoadoutView>(FindObjectsInactive.Include);
        RaidLoadoutView.Row template = view != null ? view.MagicRowTemplate : null;
        Button slot = game.SkillSlotButtons.FirstOrDefault();
        if (template == null || slot == null) return; // 部品がなければ、ふつうの 5 枠のまま
        int count = game.GetSkillDeck(PlayerType.Player1).skills.Count;
        int lines = Mathf.CeilToInt(count / (float)Columns);
        Vector2 size = new Vector2(Side.y - Side.x, Mathf.Min(Bottom - Top, lines * MaxCell + (lines - 1) * Gap));
        GameObject obj = new GameObject("PracticeMagicList", typeof(RectTransform), typeof(LayoutElement));
        obj.layer = slot.gameObject.layer;
        obj.GetComponent<LayoutElement>().ignoreLayout = true; // スキルボタンの並べ方に加えない
        RectTransform rt = (RectTransform)obj.transform;
        rt.SetParent(slot.transform.parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(Side.x, -Top);
        rt.sizeDelta = size;
        cells = new LoadoutCells(template, rt, count, Columns, Gap, size, OnClicked);
        shownUsable = new int[count];
    }

    void Update()
    {
        if (!shown || Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 0.1f;
        SkillDeck deck = game.GetSkillDeck(PlayerType.Player1);
        order.Clear();
        order.AddRange(Enumerable.Range(0, deck.skills.Count).Where(k => deck.skills[k] != null)
            .OrderBy(k => deck.skills[k].cost).ThenBy(k => deck.skills[k].Id, System.StringComparer.Ordinal)); // キーで使う魔法を替えても、並びは変えない
        SeatKeys keys = game.KeysOf(PlayerType.Player1);
        for (int i = 0; i < cells.Rows.Length; i++)
        {
            RaidLoadoutView.Row row = cells.Rows[i];
            bool used = i < order.Count;
            if (row.button.gameObject.activeSelf != used) row.button.gameObject.SetActive(used);
            if (!used) continue;
            SkillDefinition skill = deck.skills[order[i]];
            string label = LoadoutCells.Label(skill.skillName, keys != null ? keys.SkillLabel(order[i]) : "");
            string cost = skill.cost.ToString();
            int usable = game.CanUseSkill(PlayerType.Player1, skill) ? 1 : 2; // 0 = まだ書いていない
            if (row.label.text == label && row.cost.text == cost && shownUsable[i] == usable) continue;
            row.label.text = label;
            row.cost.text = cost;
            shownUsable[i] = usable;
            RaidLoadoutView.SetSkillIcon(row.icon, row.glyph, skill);
            RaidLoadoutView.PaintBase(row, usable == 1);
        }
    }

    void OnClicked(int i)
    {
        RuntimeUi.ClearUiSelection();
        if (shown && i < order.Count) game.OnSkillSlotClicked(order[i]);
    }
}

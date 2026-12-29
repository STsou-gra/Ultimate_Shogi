using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 魔法・錬成駒の一覧を、小さいマスで何列かに並べたもの（チュートリアルの自由練習：全部の魔法・錬成駒を一度に出す）。
// マスは、討伐任務の一覧（RaidLoadoutView）の行を複製して小さくしたもの（アイコン・名前・コストの数字）。色・枠・クリックの扱いは行と同じ
internal class LoadoutCells
{
    public readonly RectTransform Root;
    public readonly RaidLoadoutView.Row[] Rows;

    // 縦に並ぶ一覧（template の行の親）の中に、いつもの行の代わりに高さ height の場所をとって並べる
    public static LoadoutCells InList(RaidLoadoutView.Row template, int count, int columns, float gap, float height, System.Action<int> onClick)
    {
        RectTransform row = (RectTransform)template.button.transform;
        GameObject obj = new GameObject("PracticeCells", typeof(RectTransform), typeof(LayoutElement));
        obj.layer = row.gameObject.layer;
        RectTransform rt = (RectTransform)obj.transform;
        rt.SetParent(row.parent, false);
        LayoutElement le = obj.GetComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = height;
        rt.sizeDelta = new Vector2(row.rect.width, height);
        return new LoadoutCells(template, rt, count, columns, gap, new Vector2(row.rect.width, height), onClick);
    }

    // root（大きさ size）の中に、columns 列で上から並べる
    public LoadoutCells(RaidLoadoutView.Row template, RectTransform root, int count, int columns, float gap, Vector2 size, System.Action<int> onClick)
    {
        Root = root;
        int lines = Mathf.CeilToInt(count / (float)columns);
        Vector2 cell = new Vector2((size.x - gap * (columns - 1)) / columns, (size.y - gap * (lines - 1)) / lines);
        Rows = new RaidLoadoutView.Row[count];
        for (int i = 0; i < count; i++)
        {
            RaidLoadoutView.Row r = Clone(template, root, cell);
            r.button.name = "Cell_" + i;
            RectTransform rt = (RectTransform)r.button.transform;
            rt.anchoredPosition = new Vector2((i % columns + 0.5f) * cell.x + i % columns * gap, -(i / columns + 0.5f) * cell.y - i / columns * gap);
            int index = i;
            r.button.onClick.AddListener(() => onClick(index));
            Rows[i] = r;
        }
    }

    // 「名前 [キー]」（キーがなければ名前だけ）。長い名前は 2 行にする（アンデッド・パラダイス、ブラックホール）
    public static string Label(string name, string key)
    {
        if (name.Length > 8) name = name.Replace("・", "・\n");
        else if (name.Length > 6) name = name.Insert(name.Length / 2 + 1, "\n");
        return string.IsNullOrEmpty(key) ? name : $"{name} <size=70%><color=#C8C8D2>[{key}]</color></size>";
    }

    static RaidLoadoutView.Row Clone(RaidLoadoutView.Row template, Transform parent, Vector2 cell)
    {
        GameObject obj = Object.Instantiate(template.button.gameObject, parent, false);
        obj.SetActive(true);
        obj.transform.localScale = Vector3.one;
        RectTransform rt = (RectTransform)obj.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = cell;
        RaidLoadoutView.Row r = new RaidLoadoutView.Row
        {
            button = obj.GetComponent<Button>(),
            background = obj.GetComponent<Image>(),
            frame = obj.GetComponent<Outline>(),
            icon = Part<Image>(template.icon, template, obj),
            glyph = Part<TextMeshProUGUI>(template.glyph, template, obj),
            label = Part<TextMeshProUGUI>(template.label, template, obj),
            cost = Part<TextMeshProUGUI>(template.cost, template, obj),
        };
        r.button.onClick = new Button.ButtonClickedEvent(); // 元の行のクリックは引き継がない

        float icon = Mathf.Min(cell.y - 8f, cell.x * 0.21f);
        bool narrow = cell.x < 130f; // 3 列（錬成 15 種）：2 桁のコストが名前に重ならないように、数字を少し小さくする
        float cost = narrow ? 30f : 34f;
        r.icon.rectTransform.anchoredPosition = new Vector2(4f, 0f);
        r.icon.rectTransform.sizeDelta = new Vector2(icon, icon);
        if (r.glyph != null)
        {
            r.glyph.enableAutoSizing = false;
            r.glyph.fontSize = icon * 0.62f;
        }
        r.cost.rectTransform.anchoredPosition = new Vector2(-5f, 0f);
        r.cost.rectTransform.sizeDelta = new Vector2(cost, cell.y);
        r.cost.enableAutoSizing = false;
        r.cost.fontSize = narrow ? 16f : 18f;
        r.cost.textWrappingMode = TextWrappingModes.NoWrap;
        r.label.rectTransform.offsetMin = new Vector2(icon + 9f, 1f);
        r.label.rectTransform.offsetMax = new Vector2(-cost - 7f, -1f);
        r.label.enableAutoSizing = true;
        r.label.fontSizeMin = 9f;
        r.label.fontSizeMax = 18f;
        r.label.lineSpacing = -20f;
        return r;
    }

    // 元の行の部品 of と同じ場所にある、複製 clone の部品
    static T Part<T>(T of, RaidLoadoutView.Row template, GameObject clone) where T : Component
    {
        if (of == null) return null;
        List<int> path = new List<int>();
        for (Transform t = of.transform; t != template.button.transform; t = t.parent) path.Insert(0, t.GetSiblingIndex());
        Transform at = clone.transform;
        foreach (int i in path) at = at.GetChild(i);
        return at.GetComponent<T>();
    }
}

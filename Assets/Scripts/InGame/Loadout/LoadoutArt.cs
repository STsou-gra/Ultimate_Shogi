using System.Text;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 編成の画面（出撃準備・初期配置・錬成駒・魔法スキル）で同じ見た目にするもの：色の意味・駒と魔法の絵・コストの書き方・操作の案内。
//   黄の塗り … 進むボタン・今いる手順　　黄の枠 … カーソル　　赤の塗り … 選んでいるもの　　緑 … 自動・そろった
public static class LoadoutArt
{
    public static readonly Color Panel = RuntimeUi.Hex(0x0d0d14);
    public static readonly Color Tile = RuntimeUi.ArcadeOff;
    public static readonly Color TileLine = RuntimeUi.Hex(0x8a8a96);
    public static readonly Color Picked = RuntimeUi.Hex(0xa3131d);
    public static readonly Color Auto = RuntimeUi.Hex(0x1c3127);
    public static readonly Color Good = RuntimeUi.Hex(0x69f0ae);
    public static readonly Color Bad = RuntimeUi.Hex(0xff6b6b);
    public static readonly Color Quiet = RuntimeUi.Hex(0xb9b9c4);
    public static readonly Color OffLine = RuntimeUi.Hex(0x55555f);
    public static readonly Color OffFill = RuntimeUi.Hex(0x33333d);
    public static readonly Color CellEmpty = RuntimeUi.Hex(0x294067);
    public static readonly Color CellFilled = RuntimeUi.Hex(0x4a6188);

    const string YellowTag = "#FFD400";

    // 「3 エナジー」「6 コスト」：数字は見出しの字で大きく、単位は小さく
    public static string Cost(int n, string unit) => $"{n}<size=60%> {unit}</size>";
    public const string Energy = "エナジー";
    public const string TeamCost = "コスト";

    // 駒の絵。絵がなければ隠す
    public static void SetPiece(Image icon, PieceType type)
    {
        Sprite sprite = PieceIconSet.Of(type);
        icon.sprite = sprite;
        icon.color = Color.white;
        icon.preserveAspect = true;
        icon.enabled = sprite != null;
    }

    // 魔法の絵。絵のない魔法は、魔法の色の四角に名前の 1 文字目
    public static void SetMagic(Image icon, TextMeshProUGUI glyph, SkillDefinition skill)
    {
        icon.enabled = true;
        icon.sprite = skill.icon;
        icon.color = skill.icon != null ? Color.white : skill.color;
        icon.preserveAspect = skill.icon != null;
        glyph.gameObject.SetActive(skill.icon == null);
        glyph.text = string.IsNullOrEmpty(skill.skillName) ? "" : skill.skillName.Substring(0, 1);
    }

    // ボタンを押せるようにする・押せなくする（押せないときは文字も薄くする）
    public static void SetUsable(Button b, bool usable)
    {
        b.interactable = usable;
        foreach (TextMeshProUGUI t in b.GetComponentsInChildren<TextMeshProUGUI>(true)) t.color = RuntimeUi.WithAlpha(t.color, usable ? 1f : 0.45f);
    }

    public static void SetLine(Outline line, Color color, float width)
    {
        if (line == null) return;
        line.effectColor = color;
        line.effectDistance = new Vector2(width, -width);
    }

    // 操作の案内：（ボタン, すること）を並べて 1 行にする
    public static string Hint(params (string key, string what)[] items)
    {
        StringBuilder sb = new StringBuilder();
        foreach ((string key, string what) in items)
        {
            if (sb.Length > 0) sb.Append("　　");
            sb.Append($"<color={YellowTag}>{key}</color>　{what}");
        }
        return sb.ToString();
    }

    // 選べなかったとき：左右に揺らす
    public static void Shake(Component target)
    {
        RectTransform rt = (RectTransform)target.transform;
        rt.DOComplete();
        rt.DOPunchAnchorPos(new Vector2(10f, 0f), 0.35f, 10, 0.5f).SetLink(rt.gameObject);
    }
}

using UnityEngine;

// 要塞のしかけの絵（実行時に図形で作る。MagicSprites の続き）。文字の代わりにマスへ置く（FortressView・MoonFortressView）
//  ・出口の扉（開いている・閉じている）／床のスイッチ（押す前・押したあと）／狙撃手を置くマスの目印
public static partial class MagicSprites
{
    private static Sprite doorOpen, doorClosed, switchUp, switchDown, sniperPad;
    private const int IconSize = 128;

    public static Sprite DoorOpen => doorOpen != null ? doorOpen : (doorOpen = Make(IconSize, 0.5f, (x, y) => DoorPixel(new Vector2(x, y), true), FilterMode.Bilinear));
    public static Sprite DoorClosed => doorClosed != null ? doorClosed : (doorClosed = Make(IconSize, 0.5f, (x, y) => DoorPixel(new Vector2(x, y), false), FilterMode.Bilinear));
    public static Sprite SwitchUp => switchUp != null ? switchUp : (switchUp = Make(IconSize, 0.5f, (x, y) => SwitchPixel(new Vector2(x, y), false), FilterMode.Bilinear));
    public static Sprite SwitchDown => switchDown != null ? switchDown : (switchDown = Make(IconSize, 0.5f, (x, y) => SwitchPixel(new Vector2(x, y), true), FilterMode.Bilinear));
    public static Sprite SniperPad => sniperPad != null ? sniperPad : (sniperPad = Make(IconSize, 0.5f, (x, y) => SniperPadPixel(new Vector2(x, y)), FilterMode.Bilinear));

    static void PrewarmFortress()
    {
        _ = DoorOpen; _ = DoorClosed; _ = SwitchUp; _ = SwitchDown; _ = SniperPad;
    }

    // 距離 d（内側が負。1 = 絵の半分）の図形を、color で上に重ねる
    static Color Stack(Color under, Color color, float d)
    {
        float a = color.a * Mathf.Clamp01(0.5f - d * IconSize * 0.5f);
        float outA = a + under.a * (1f - a);
        if (outA <= 0f) return Color.clear;
        Color c = (color * a + under * (under.a * (1f - a))) / outA;
        c.a = outA;
        return c;
    }

    static float RoundBox(Vector2 p, Vector2 center, Vector2 half, float r)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x - center.x) - half.x + r, Mathf.Abs(p.y - center.y) - half.y + r);
        return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
    }

    // 上が丸いアーチ（半幅 w・下端 bottom。高さ 0.15 から上が半円）
    static float Arch(Vector2 p, float w, float bottom)
    {
        const float spring = 0.15f;
        return p.y > spring ? new Vector2(p.x, p.y - spring).magnitude - w : Mathf.Max(Mathf.Abs(p.x) - w, bottom - p.y);
    }

    static Color DoorPixel(Vector2 p, bool open)
    {
        float inner = Arch(p, 0.54f, -0.8f);
        Color c = Stack(Color.clear, new Color(0.05f, 0.04f, 0.1f, 1f), Arch(p, 0.8f, -0.95f));
        c = Stack(c, open ? new Color(1f, 0.8f, 0.28f, 1f) : new Color(0.52f, 0.56f, 0.64f, 1f), Arch(p, 0.73f, -0.88f)); // 枠：開くと金色
        c = Stack(c, new Color(0.05f, 0.04f, 0.1f, 1f), Arch(p, 0.6f, -0.88f));
        if (open)
        {
            // 奥からの光と、進む向きの矢印、左右に開いた扉
            float light = Mathf.Clamp01(1f - new Vector2(p.x * 1.3f, p.y + 0.1f).magnitude);
            c = Stack(c, Color.Lerp(new Color(0.1f, 0.72f, 0.9f, 1f), new Color(0.93f, 1f, 1f, 1f), light), inner);
            float head = Mathf.Max(0.02f - p.y, Mathf.Abs(p.x) * 0.8f + (p.y - 0.38f) * 0.72f);
            float shaft = RoundBox(p, new Vector2(0f, -0.2f), new Vector2(0.09f, 0.26f), 0.02f);
            c = Stack(c, new Color(0.02f, 0.3f, 0.45f, 1f), Mathf.Min(head, shaft));
            float leaf = Mathf.Max(inner, 0.4f - Mathf.Abs(p.x));
            c = Stack(c, new Color(0.45f, 0.26f, 0.12f, 1f), leaf);
            c = Stack(c, new Color(0.2f, 0.1f, 0.04f, 1f), Mathf.Max(leaf, Mathf.Abs(p.x) - 0.43f));
            return c;
        }
        // 閉じた扉：板・真ん中の合わせ目・横の鉄の帯・錠前
        float plank = Mathf.Abs(Mathf.Repeat(p.x + 0.135f, 0.27f) - 0.135f);
        c = Stack(c, new Color(0.42f, 0.25f, 0.13f, 1f), inner);
        c = Stack(c, new Color(0.27f, 0.15f, 0.07f, 1f), Mathf.Max(inner, plank - 0.015f));
        c = Stack(c, new Color(0.3f, 0.33f, 0.4f, 1f), Mathf.Max(inner, Mathf.Min(Mathf.Abs(p.y - 0.3f), Mathf.Abs(p.y + 0.6f)) - 0.05f));
        float shackle = Mathf.Max(Mathf.Abs(new Vector2(p.x, p.y + 0.04f).magnitude - 0.15f) - 0.04f, -0.04f - p.y);
        float body = RoundBox(p, new Vector2(0f, -0.2f), new Vector2(0.24f, 0.18f), 0.05f);
        float padlock = Mathf.Min(shackle, body);
        c = Stack(c, new Color(0.08f, 0.05f, 0.03f, 1f), padlock - 0.045f);
        c = Stack(c, new Color(0.88f, 0.9f, 0.95f, 1f), shackle);
        c = Stack(c, new Color(1f, 0.78f, 0.25f, 1f), body);
        return Stack(c, new Color(0.15f, 0.08f, 0.02f, 1f), Mathf.Min(new Vector2(p.x, p.y + 0.16f).magnitude - 0.055f, RoundBox(p, new Vector2(0f, -0.25f), new Vector2(0.025f, 0.07f), 0.01f)));
    }

    static Color SwitchPixel(Vector2 p, bool pressed)
    {
        Color dark = new Color(0.05f, 0.05f, 0.1f, 1f);
        Color c = Color.clear;
        // ボタン（台より先に描いて、台に沈んで見せる）
        Vector2 at = new Vector2(0f, pressed ? -0.36f : -0.16f), half = new Vector2(0.52f, 0.3f);
        c = Stack(c, dark, RoundBox(p, at, half + Vector2.one * 0.06f, 0.24f));
        Color face = pressed ? new Color(0.1f, 0.85f, 0.45f, 1f) : new Color(1f, 0.32f, 0.2f, 1f);
        c = Stack(c, Color.Lerp(face, Color.black, 0.3f), RoundBox(p, at, half, 0.2f));
        c = Stack(c, face, RoundBox(p, at + new Vector2(0f, 0.08f), new Vector2(0.52f, 0.22f), 0.2f));
        c = Stack(c, new Color(1f, 1f, 1f, 0.55f), RoundBox(p, at + new Vector2(-0.16f, 0.18f), new Vector2(0.22f, 0.045f), 0.045f));
        // 台
        Vector2 stand = new Vector2(0f, -0.58f);
        c = Stack(c, dark, RoundBox(p, stand, new Vector2(0.86f, 0.3f), 0.14f));
        c = Stack(c, new Color(0.45f, 0.49f, 0.58f, 1f), RoundBox(p, stand, new Vector2(0.79f, 0.23f), 0.09f));
        c = Stack(c, new Color(0.72f, 0.76f, 0.84f, 1f), RoundBox(p, stand + new Vector2(0f, 0.15f), new Vector2(0.79f, 0.08f), 0.07f));
        if (pressed)
        {
            // 押せた印（チェック）
            float check = Mathf.Min(SegmentDistance(p, new Vector2(-0.3f, 0.4f), new Vector2(-0.08f, 0.18f)), SegmentDistance(p, new Vector2(-0.08f, 0.18f), new Vector2(0.36f, 0.7f)));
            c = Stack(c, dark, check - 0.15f);
            return Stack(c, Color.white, check - 0.085f);
        }
        // 踏む向きの矢印（下向き）
        float head = Mathf.Max(p.y - 0.58f, Mathf.Abs(p.x) * 0.72f - (p.y - 0.26f) * 0.69f);
        float arrow = Mathf.Min(head, RoundBox(p, new Vector2(0f, 0.72f), new Vector2(0.1f, 0.18f), 0.02f));
        c = Stack(c, dark, arrow - 0.06f);
        return Stack(c, Color.white, arrow);
    }

    // 駒の形の枠と、中の照準（ここに狙撃手を置く）
    static Color SniperPadPixel(Vector2 p)
    {
        Vector2[] koma = { new Vector2(0f, 0.9f), new Vector2(0.56f, 0.66f), new Vector2(0.76f, -0.84f), new Vector2(-0.76f, -0.84f), new Vector2(-0.56f, 0.66f) };
        float d = PolygonDistance(p, koma);
        Color c = Stack(Color.clear, new Color(0.04f, 0.1f, 0.28f, 0.55f), d);
        c = Stack(c, new Color(0.75f, 0.9f, 1f, 1f), Mathf.Abs(d + 0.05f) - 0.045f);
        Vector2 q = p - new Vector2(0f, -0.1f);
        float r = q.magnitude;
        float cross = Mathf.Max(Mathf.Min(Mathf.Abs(q.x), Mathf.Abs(q.y)) - 0.035f, Mathf.Max(r - 0.52f, 0.2f - r));
        float aim = Mathf.Min(Mathf.Min(Mathf.Abs(r - 0.36f) - 0.045f, cross), r - 0.07f);
        return Stack(c, new Color(1f, 0.86f, 0.3f, 1f), aim);
    }
}

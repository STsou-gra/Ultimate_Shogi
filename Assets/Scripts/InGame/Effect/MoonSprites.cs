using UnityEngine;

// 月面要塞（MoonFortressView）の絵：カプセル型の動力源と残骸・ビット・回り続ける床・氷・電流。どれも実行時に図形で作る（MagicSprites の続き）。
// 守護プログラムの駒の絵は、ほかの手下と同じく Assets/Resources/RaidPiece の PNG（ホログラム調。Assets/Editor/PieceArt の hologram）
public static partial class MagicSprites
{
    private static Sprite moonCore, moonWreck, moonBit, moonPlate, moonIce, moonSpark, moonScan;

    // 月面要塞の対局の開始時に、先に作っておく（Prewarm から）
    static void PrewarmMoon()
    {
        _ = MoonCore; _ = MoonWreck; _ = MoonBit; _ = MoonPlate; _ = MoonIce; _ = MoonSpark; _ = MoonScan;
        foreach (PieceType type in System.Enum.GetValues(typeof(PieceType))) if (PieceRules.IsMoonPiece(type)) _ = MoonPieceSprite(type);
        _ = BossSprite(BossDefs.MoonGuardian.Id); _ = BossSprite(BossDefs.MoonSentinel.Id);
    }

    // 守護プログラムの駒の絵（ビットだけは図形）
    public static Sprite MoonPieceSprite(PieceType type) => type == PieceType.MoonBit ? MoonBit : RaidPiece(type.ToString());

    static readonly Color MoonDark = Hex(0x021b22), MoonMetal = Hex(0x2f5963), MoonMetalLight = Hex(0x9fd6d6), MoonGlow = Hex(0x5cfff0), MoonDeep = Hex(0x067a80);

    // 角の丸い箱までの距離（外側が正）
    static float BoxDistance(float x, float y, float hx, float hy, float r)
    {
        float dx = Mathf.Max(0f, Mathf.Abs(x) - hx + r), dy = Mathf.Max(0f, Mathf.Abs(y) - hy + r);
        return Mathf.Sqrt(dx * dx + dy * dy) - r;
    }

    static float Cover(float distance, float sharp = 90f) => Mathf.Clamp01(0.5f - distance * sharp);

    // 動力源の台座（3×3 マス。カプセルと残骸で共通）
    static Color CoreBase(float ux, float uy, bool dead)
    {
        Color c = new Color(0f, 0f, 0f, 0f);
        float plate = Mathf.Max(BoxDistance(ux, uy, 0.95f, 0.95f, 0.08f), (Mathf.Abs(ux) + Mathf.Abs(uy) - 1.55f) * 0.7f); // 角を落とした正方形
        c = Over(c, Hex(0x01090c), Cover(plate));
        c = Over(c, Color.Lerp(Hex(0x0c2a32), Hex(0x1d4650), 0.5f + 0.5f * uy), Cover(plate + 0.03f));
        float ring = Mathf.Abs(plate + 0.09f) - 0.012f;
        c = Over(c, dead ? Hex(0x1f4a50) : MoonGlow, Cover(ring) * (dead ? 0.8f : 0.9f));
        // 四隅の留め具
        float bolt = (new Vector2(Mathf.Abs(ux) - 0.72f, Mathf.Abs(uy) - 0.72f)).magnitude - 0.06f;
        c = Over(c, MoonMetalLight, Cover(bolt));
        c = Over(c, MoonDark, Cover(bolt + 0.03f));
        return c;
    }

    // カプセル型のエネルギー動力源（3×3 マス。BossView が 2 倍に広げるので幅 1.5unit）
    public static Sprite MoonCore => moonCore != null ? moonCore : (moonCore = Make(384, 0.75f, (ux, uy) =>
    {
        Color c = CoreBase(ux, uy, false);
        float cap = SegmentDistance(new Vector2(ux, uy), new Vector2(0f, -0.36f), new Vector2(0f, 0.36f)) - 0.46f; // カプセルの形
        c = Over(c, MoonGlow, Mathf.Exp(-Mathf.Max(0f, cap) * 13f) * 0.55f * (cap > 0f ? 1f : 0f)); // 台座を照らす光
        c = Over(c, MoonDark, Cover(cap - 0.02f));
        float inside = Cover(cap + 0.02f);
        if (inside <= 0f) return c;
        // 中のエネルギー：中心ほど白く、波打つ
        float wave = 0.5f + 0.5f * Mathf.Sin(uy * 22f + Mathf.Sin(ux * 9f) * 2.2f);
        float core = Mathf.Exp(-ux * ux * 14f) * Mathf.Clamp01(1.25f - Mathf.Abs(uy) * 0.9f);
        Color energy = Color.Lerp(MoonDeep, MoonGlow, Mathf.Clamp01(core * 0.95f + wave * 0.22f));
        energy = Color.Lerp(energy, Color.white, Mathf.Clamp01(core * core * (0.75f + 0.25f * wave)));
        c = Over(c, energy, inside);
        // ガラスの縁と、左上の照り返し
        c = Over(c, Hex(0xd8fffb), Cover(Mathf.Abs(cap + 0.035f) - 0.008f) * 0.9f);
        float shine = SegmentDistance(new Vector2(ux, uy), new Vector2(-0.3f, -0.18f), new Vector2(-0.3f, 0.34f)) - 0.028f;
        c = Over(c, Color.white, Cover(shine) * 0.75f);
        // 上下の金属のふた・締め輪
        float ay = Mathf.Abs(uy);
        float lid = Mathf.Max(cap, 0.52f - ay);
        Color metal = Color.Lerp(MoonMetal, MoonMetalLight, Mathf.Clamp01(0.65f - ux * 1.1f) * 0.75f);
        c = Over(c, metal, Cover(lid));
        c = Over(c, MoonDark, Cover(Mathf.Max(cap, Mathf.Abs(ay - 0.52f) - 0.014f)));
        c = Over(c, MoonGlow, Cover(Mathf.Max(cap + 0.06f, Mathf.Abs(ay - 0.62f) - 0.018f)));
        float band = Mathf.Max(Mathf.Abs(ay - 0.24f) - 0.022f, Mathf.Abs(ux) - 0.49f);
        c = Over(c, MoonMetal, Cover(band) * 0.95f);
        return c;
    }, FilterMode.Bilinear));

    // 割れて大破した動力源（同じ台座の上に、上半分の吹き飛んだカプセルと、散らばったガラス）
    public static Sprite MoonWreck => moonWreck != null ? moonWreck : (moonWreck = Make(384, 0.75f, (ux, uy) =>
    {
        Color c = CoreBase(ux, uy, true);
        // 焦げ
        float soot = Mathf.Clamp01(1f - new Vector2(ux, uy + 0.1f).magnitude / 0.85f);
        c = Over(c, Hex(0x02070a), soot * 0.75f * (c.a > 0.5f ? 1f : 0f));
        float cap = SegmentDistance(new Vector2(ux, uy), new Vector2(0f, -0.36f), new Vector2(0f, 0.36f)) - 0.46f;
        // 割れ口：ぎざぎざの線から下だけが残る
        float saw = Mathf.Abs(Mathf.Repeat(ux * 4.3f + 0.2f, 1f) - 0.5f) * 0.3f + 0.1f * Mathf.Sin(ux * 7f + 1f);
        float left = uy - (-0.04f + saw);                       // 負なら残っているところ
        float body = Mathf.Max(cap, left);
        c = Over(c, Hex(0x01090c), Cover(body - 0.02f));
        c = Over(c, Color.Lerp(Hex(0x06282f), Hex(0x0f525a), Mathf.Clamp01(0.5f + uy)), Cover(body + 0.015f));
        c = Over(c, Hex(0x8ed4d2), Cover(Mathf.Abs(body + 0.02f) - 0.008f) * 0.8f); // 割れたガラスの縁
        // ひび
        for (int i = 0; i < 5; i++)
        {
            float x0 = -0.32f + 0.16f * i;
            float crack = SegmentDistance(new Vector2(ux, uy), new Vector2(x0, 0.02f), new Vector2(x0 + (i % 2 == 0 ? 0.12f : -0.1f), -0.34f - 0.05f * (i % 3))) - 0.005f;
            c = Over(c, Hex(0xb8f2ee), Cover(crack) * 0.6f * Cover(body + 0.03f));
        }
        // 下のふた
        Color metal = Color.Lerp(Hex(0x24434b), Hex(0x6f9aa0), Mathf.Clamp01(0.6f - ux) * 0.7f);
        c = Over(c, metal, Cover(Mathf.Max(cap, uy + 0.52f)));
        c = Over(c, MoonDark, Cover(Mathf.Max(cap, Mathf.Abs(uy + 0.52f) - 0.014f)));
        // 吹き飛んだ上のふた（右上に傾いて転がっている）
        Vector2 q = new Vector2(ux - 0.52f, uy - 0.56f);
        float cs = Mathf.Cos(0.7f), sn = Mathf.Sin(0.7f);
        q = new Vector2(q.x * cs + q.y * sn, -q.x * sn + q.y * cs);
        float lid = BoxDistance(q.x, q.y, 0.3f, 0.13f, 0.1f);
        c = Over(c, MoonDark, Cover(lid - 0.02f));
        c = Over(c, Color.Lerp(Hex(0x24434b), Hex(0x7fa9ae), Mathf.Clamp01(0.5f + q.y * 3f)), Cover(lid));
        // 飛び散ったガラス
        Vector2[] shards = { new Vector2(-0.55f, 0.5f), new Vector2(-0.3f, 0.7f), new Vector2(0.05f, 0.62f), new Vector2(-0.7f, 0.12f), new Vector2(0.72f, 0.08f), new Vector2(0.62f, -0.36f), new Vector2(-0.68f, -0.4f) };
        for (int i = 0; i < shards.Length; i++)
        {
            Vector2 a = shards[i];
            float r = 0.06f + 0.02f * (i % 3), t = i * 1.3f;
            float d = PolygonDistance(new Vector2(ux, uy), new[] { a + Polar(r, t), a + Polar(r * 0.7f, t + 2f), a + Polar(r * 0.9f, t + 4f) });
            c = Over(c, Hex(0x9be8e4), Cover(d) * 0.85f);
        }
        return c;
    }, FilterMode.Bilinear));

    // ビット（1 マスぶん。+X が銃口。盤の外のビットと、月王が呼び出すビットで共通）
    public static Sprite MoonBit => moonBit != null ? moonBit : (moonBit = Make(128, 0.5f, (ux, uy) =>
    {
        Vector2 p = new Vector2(ux, uy);
        float ay = Mathf.Abs(uy);
        float body = PolygonDistance(p, new[] { new Vector2(0.62f, 0f), new Vector2(0.1f, 0.34f), new Vector2(-0.5f, 0.26f), new Vector2(-0.64f, 0f), new Vector2(-0.5f, -0.26f), new Vector2(0.1f, -0.34f) });
        float fin = PolygonDistance(new Vector2(ux, ay), new[] { new Vector2(0.18f, 0.3f), new Vector2(-0.28f, 0.86f), new Vector2(-0.72f, 0.78f), new Vector2(-0.42f, 0.24f) });
        float barrel = BoxDistance(ux - 0.68f, uy, 0.24f, 0.07f, 0.02f);
        float all = Mathf.Min(body, Mathf.Min(fin, barrel));
        Color c = new Color(0f, 0f, 0f, 0f);
        c = Over(c, MoonGlow, Mathf.Exp(-Mathf.Max(0f, all) * 9f) * 0.45f);
        c = Over(c, MoonDark, Cover(all - 0.03f, 40f));
        float scan = 0.88f + 0.12f * Mathf.Sin(uy * 60f); // ホログラムの走査線
        c = Over(c, Color.Lerp(Hex(0x0b7f7b), Hex(0x39d9cc), Mathf.Clamp01(0.5f + uy)) * new Color(scan, scan, scan, 1f), Cover(Mathf.Min(body, fin), 40f));
        c = Over(c, Hex(0xd8fff9), Cover(barrel, 40f));
        c = Over(c, Hex(0xd8fff9), Cover(Mathf.Abs(Mathf.Min(body, fin) + 0.03f) - 0.012f, 40f) * 0.85f);
        float lens = new Vector2(ux + 0.08f, uy).magnitude;
        c = Over(c, MoonDark, Cover(lens - 0.2f, 40f));
        c = Over(c, MoonGlow, Cover(lens - 0.15f, 40f));
        c = Over(c, Color.white, Cover(lens - 0.07f, 40f));
        return c;
    }, FilterMode.Bilinear));

    // 大空洞に浮かぶ床（3×3 マス。幅 3unit。縁の光はターコイズ）
    public static Sprite MoonPlate => moonPlate != null ? moonPlate : (moonPlate = Make(384, 1.6f, (ux, uy) =>
    {
        float x = ux * 1.6f, y = uy * 1.6f;                         // 単位はマス
        float edge = BoxDistance(x, y, 1.5f, 1.5f, 0.1f);
        Color c = new Color(0f, 0f, 0f, 0f);
        c = Over(c, MoonGlow, Mathf.Exp(-Mathf.Max(0f, edge) * 26f) * 0.75f);
        c = Over(c, Hex(0x04222a), Cover(edge, 60f));
        // 9 枚の床板
        float fx = Mathf.Repeat(x + 1.5f, 1f) - 0.5f, fy = Mathf.Repeat(y + 1.5f, 1f) - 0.5f;
        float tile = BoxDistance(fx, fy, 0.46f, 0.46f, 0.05f);
        Color face = Color.Lerp(Hex(0x1f9d96), Hex(0x3cc4ba), 0.5f + 0.5f * fy);
        c = Over(c, face, Cover(Mathf.Max(tile, edge + 0.04f), 60f));
        c = Over(c, Hex(0xaefff4), Cover(Mathf.Abs(tile + 0.05f) - 0.006f, 60f) * 0.45f);
        c = Over(c, Hex(0xd8fff9), Cover(Mathf.Abs(edge + 0.02f) - 0.016f, 60f));
        return c;
    }, FilterMode.Bilinear));

    // 氷漬けのマス（1 マスぶん。面ごとに明るさの違う氷。半透明）
    public static Sprite MoonIce => moonIce != null ? moonIce : (moonIce = Make(128, 0.5f, (ux, uy) =>
    {
        Vector2 p = new Vector2(ux, uy);
        Vector2[] seeds = { new Vector2(-0.6f, 0.55f), new Vector2(0.15f, 0.7f), new Vector2(0.7f, 0.25f), new Vector2(-0.15f, 0.05f), new Vector2(-0.75f, -0.3f), new Vector2(0.4f, -0.45f), new Vector2(-0.25f, -0.75f) };
        float d1 = 9f, d2 = 9f;
        int near = 0;
        for (int i = 0; i < seeds.Length; i++)
        {
            float d = (p - seeds[i]).magnitude;
            if (d < d1) { d2 = d1; d1 = d; near = i; }
            else if (d < d2) d2 = d;
        }
        Color c = Color.Lerp(Hex(0x4fa8d8), Hex(0xe3f7ff), Mathf.Repeat(near * 0.37f, 1f) * 0.75f);
        c = Color.Lerp(Color.white, c, Mathf.Clamp01((d2 - d1) * 14f)); // 面の境目は白い線
        float box = BoxDistance(ux, uy, 0.98f, 0.98f, 0.12f);
        c = Color.Lerp(c, Color.white, Cover(Mathf.Abs(box + 0.05f) - 0.03f, 30f) * 0.8f);
        c.a = 0.72f * Cover(box, 40f);
        return c;
    }, FilterMode.Bilinear));

    // 電流（1 マスぶん。枝分かれする稲妻。白。色は SpriteRenderer で付ける。使うたびに回して、ちらつかせる）
    public static Sprite MoonSpark => moonSpark != null ? moonSpark : (moonSpark = Make(96, 0.5f, (ux, uy) =>
    {
        Vector2 p = new Vector2(ux, uy);
        Vector2[] main = { new Vector2(-0.95f, 0.12f), new Vector2(-0.55f, -0.22f), new Vector2(-0.32f, 0.2f), new Vector2(0.08f, -0.12f), new Vector2(0.3f, 0.26f), new Vector2(0.62f, -0.1f), new Vector2(0.95f, 0.16f) };
        float d = float.MaxValue;
        for (int i = 0; i + 1 < main.Length; i++) d = Mathf.Min(d, SegmentDistance(p, main[i], main[i + 1]));
        d = Mathf.Min(d, SegmentDistance(p, main[2], new Vector2(-0.1f, 0.72f)) + 0.015f);
        d = Mathf.Min(d, SegmentDistance(p, main[3], new Vector2(0.24f, -0.7f)) + 0.015f);
        float a = Mathf.Max(Mathf.Clamp01((0.05f - d) * 30f), Mathf.Exp(-d * 12f) * 0.45f);
        return new Color(1f, 1f, 1f, a);
    }, FilterMode.Bilinear));

    // ホログラムの走査線（横じま。白。色は SpriteRenderer で付ける。現れる駒・バリアに重ねて流す）
    public static Sprite MoonScan => moonScan != null ? moonScan : (moonScan = Make(64, 0.5f, (ux, uy) =>
    {
        float stripe = 0.5f + 0.5f * Mathf.Sin((uy + 1f) * Mathf.PI * 8f);
        float side = Mathf.Clamp01((1f - Mathf.Abs(ux)) * 6f);
        return new Color(1f, 1f, 1f, stripe * stripe * side);
    }, FilterMode.Bilinear));
}

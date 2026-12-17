using UnityEngine;

// 要塞（BossDefs.Yousai）の絵（実行時に作る。図形だけで描いたオリジナルの絵。BossSprites.cs の続き）。
//  ・大魔王（3×3 マスぶん）：反り返った角・黒い冠・光る目・牙・紫のマント
//  ・番兵（駒 1 マスぶん）：鉄兜に赤い目の線・灰色の鎧・斧槍
public static partial class MagicSprites
{
    private static Sprite maou, banpei;

    // 大魔王（要塞の第 5 階層のボス）
    public static Sprite Maou => maou != null ? maou : (maou = Make(256, 1.5f, MaouFace, FilterMode.Bilinear));

    // 番兵（要塞の各階層の敵）
    public static Sprite Banpei => banpei != null ? banpei : (banpei = Make(96, 0.44f, SentryFace, FilterMode.Bilinear));

    // 大魔王の絵（±1 の座標）
    static Color MaouFace(float ux, float uy)
    {
        Vector2 p = new Vector2(ux, uy);
        Color c = new Color(0f, 0f, 0f, 0f);
        const float soft = 90f;
        Color skin = Hex(0x6a1b9a), dark = Hex(0x1a0033), edge = Hex(0x0d0010);

        // マント（肩から下へ広がる）と赤い裏地の襟
        Vector2[] cape = { new Vector2(-0.96f, -0.98f), new Vector2(0.96f, -0.98f), new Vector2(0.66f, -0.20f), new Vector2(-0.66f, -0.20f) };
        float dCape = PolygonDistance(p, cape);
        c = Over(c, edge, Mathf.Clamp01((0.035f - dCape) * soft));
        c = Over(c, Color.Lerp(Hex(0x311b92), Hex(0x4527a0), Mathf.Clamp01(0.5f + 0.5f * Mathf.Sin(ux * 9f))), Mathf.Clamp01(-dCape * soft));
        foreach (float sx in new[] { -1f, 1f })
        {
            Vector2[] collar = { new Vector2(sx * 0.30f, -0.34f), new Vector2(sx * 0.70f, -0.18f), new Vector2(sx * 0.86f, 0.12f) };
            float dCol = PolygonDistance(p, collar);
            c = Over(c, edge, Mathf.Clamp01((0.03f - dCol) * soft));
            c = Over(c, Hex(0xb71c1c), Mathf.Clamp01(-dCol * soft));
        }

        // 角（大きく外へ反る）
        foreach (float sx in new[] { -1f, 1f })
        {
            Vector2[] horn = { new Vector2(sx * 0.26f, 0.40f), new Vector2(sx * 0.50f, 0.26f), new Vector2(sx * 0.90f, 0.62f), new Vector2(sx * 0.84f, 0.98f), new Vector2(sx * 0.70f, 0.66f) };
            float dh = PolygonDistance(p, horn);
            c = Over(c, Hex(0x3e2723), Mathf.Clamp01((0.035f - dh) * soft));
            c = Over(c, Color.Lerp(Hex(0xbcaaa4), Hex(0xefebe9), Mathf.Clamp01((uy - 0.3f) * 1.4f)), Mathf.Clamp01(-dh * soft));
        }

        // 顔（下が細い楕円）
        Vector2 q = new Vector2(ux * (1.05f + Mathf.Clamp01(-uy) * 0.35f), (uy - 0.10f) * 0.98f);
        float r = q.magnitude;
        c = Over(c, edge, Mathf.Clamp01((0.58f - r) * soft));
        c = Over(c, skin, Mathf.Clamp01((0.54f - r) * soft));
        c = Over(c, dark, Mathf.Clamp01((r - 0.30f) * 1.8f) * Mathf.Clamp01((0.54f - r) * soft) * 0.45f);

        // 黒い冠と紫の宝石
        Vector2[] crown =
        {
            new Vector2(-0.36f, 0.44f), new Vector2(-0.42f, 0.80f), new Vector2(-0.20f, 0.62f), new Vector2(0f, 0.90f),
            new Vector2(0.20f, 0.62f), new Vector2(0.42f, 0.80f), new Vector2(0.36f, 0.44f),
        };
        float dc = PolygonDistance(p, crown);
        c = Over(c, Hex(0xffc400), Mathf.Clamp01((0.03f - dc) * soft));
        c = Over(c, Hex(0x212121), Mathf.Clamp01(-dc * soft));
        float gem = (p - new Vector2(0f, 0.58f)).magnitude;
        c = Over(c, Hex(0xe040fb), Mathf.Clamp01((0.07f - gem) * soft));

        // 眉と光る目
        foreach (float sx in new[] { -1f, 1f })
        {
            float brow = SegmentDistance(p, new Vector2(sx * 0.08f, 0.22f), new Vector2(sx * 0.42f, 0.36f));
            c = Over(c, Hex(0x0d0010), Mathf.Clamp01((0.06f - brow) * soft));
            Vector2[] eye = { new Vector2(sx * 0.10f, 0.14f), new Vector2(sx * 0.40f, 0.24f), new Vector2(sx * 0.34f, 0.08f) };
            float de = PolygonDistance(p, eye);
            c = Over(c, Hex(0xff6f00), Mathf.Clamp01((0.04f - de) * soft) * 0.6f);
            c = Over(c, Hex(0xffeb3b), Mathf.Clamp01(-de * soft));
        }

        // 口と牙
        float mouth = SegmentDistance(p, new Vector2(-0.26f, -0.22f), new Vector2(0.26f, -0.22f));
        c = Over(c, Hex(0x12000f), Mathf.Clamp01((0.08f - mouth) * soft));
        foreach (float sx in new[] { -1f, 1f })
        {
            Vector2[] fang = { new Vector2(sx * 0.22f, -0.18f), new Vector2(sx * 0.10f, -0.18f), new Vector2(sx * 0.16f, -0.40f) };
            c = Over(c, Hex(0xfafafa), Mathf.Clamp01(-PolygonDistance(p, fang) * soft));
        }
        return c;
    }

    // 番兵の絵（±1 の座標）
    static Color SentryFace(float ux, float uy)
    {
        Vector2 p = new Vector2(ux, uy);
        Color c = new Color(0f, 0f, 0f, 0f);
        const float soft = 34f;
        Color steel = Hex(0x78909c), steelDark = Hex(0x37474f), edge = Hex(0x101418);

        // 斧槍（右に立てる）
        float pole = SegmentDistance(p, new Vector2(0.68f, -0.86f), new Vector2(0.68f, 0.70f));
        c = Over(c, Hex(0x4e342e), Mathf.Clamp01((0.05f - pole) * soft));
        Vector2[] axe = { new Vector2(0.68f, 0.62f), new Vector2(0.96f, 0.70f), new Vector2(0.96f, 0.34f), new Vector2(0.68f, 0.42f) };
        float dAxe = PolygonDistance(p, axe);
        c = Over(c, edge, Mathf.Clamp01((0.04f - dAxe) * soft));
        c = Over(c, Hex(0xcfd8dc), Mathf.Clamp01(-dAxe * soft));
        Vector2[] tip = { new Vector2(0.60f, 0.66f), new Vector2(0.76f, 0.66f), new Vector2(0.68f, 0.96f) };
        c = Over(c, Hex(0xcfd8dc), Mathf.Clamp01(-PolygonDistance(p, tip) * soft));

        // 胴（鎧）
        float body = BoxDistance(p, new Vector2(0f, -0.52f), new Vector2(0.48f, 0.30f));
        c = Over(c, edge, Mathf.Clamp01((0.06f - body) * soft));
        c = Over(c, steelDark, Mathf.Clamp01(-body * soft));
        c = Over(c, steel, Mathf.Clamp01(-body * soft) * Mathf.Clamp01((0.06f - Mathf.Abs(ux)) * soft));
        c = Over(c, Hex(0x8e24aa), Mathf.Clamp01(-body * soft) * Mathf.Clamp01((0.05f - Mathf.Abs(uy + 0.34f)) * soft));

        // 兜（丸い鉄兜）と面
        float helm = new Vector2(ux, (uy - 0.12f) * 1.05f).magnitude;
        c = Over(c, edge, Mathf.Clamp01((0.50f - helm) * soft));
        c = Over(c, Color.Lerp(steelDark, steel, Mathf.Clamp01(0.5f + uy)), Mathf.Clamp01((0.45f - helm) * soft));
        float visor = BoxDistance(p, new Vector2(0f, 0.02f), new Vector2(0.30f, 0.09f));
        c = Over(c, Hex(0x0b0b0b), Mathf.Clamp01(-visor * soft));
        float eyes = SegmentDistance(p, new Vector2(-0.20f, 0.02f), new Vector2(0.20f, 0.02f));
        c = Over(c, Hex(0xff1744), Mathf.Clamp01((0.03f - eyes) * soft));
        // とさか
        Vector2[] crest = { new Vector2(-0.08f, 0.52f), new Vector2(0.08f, 0.52f), new Vector2(0.02f, 0.86f), new Vector2(-0.14f, 0.80f) };
        c = Over(c, Hex(0xc62828), Mathf.Clamp01(-PolygonDistance(p, crest) * soft));
        return c;
    }
}

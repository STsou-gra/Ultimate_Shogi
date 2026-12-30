using UnityEngine;

// ボスの登場演出（BossIntroView）の EX-HARD の空の画像（MagicSprites の続き。partial）
public static partial class MagicSprites
{
    private static Sprite stormCloud, lightShaft, shockRing, softGlow;

    public static void PrewarmBossIntro(BossDef def)
    {
        _ = ShockRing;
        if (def == null || def.Level < KishiLevels.ExHard) return;
        _ = StormCloud; _ = LightShaft; _ = SoftGlow;
    }

    // 黒雲のかたまり（白。SpriteRenderer の色で暗くする。大きさは 1 マス）。もくもくした濃淡と、ちぎれた縁を付ける
    public static Sprite StormCloud => stormCloud != null ? stormCloud : (stormCloud = Make(128, 0.5f, (ux, uy) =>
    {
        float n = 0f, amp = 0.5f, f = 1.7f;
        for (int i = 0; i < 4; i++)
        {
            n += amp * Mathf.PerlinNoise(ux * f + 31.7f + i * 7.3f, uy * f + 12.9f + i * 3.1f);
            amp *= 0.5f;
            f *= 2.1f;
        }
        float r = Mathf.Sqrt(ux * ux + uy * uy);
        float a = Mathf.Clamp01((1f - r) * 2.1f + (n - 0.5f) * 1.7f) * Mathf.Clamp01((1f - r) * 5f);
        float shade = Mathf.Clamp01(0.35f + (n - 0.3f) * 1.6f + uy * 0.18f); // 上側が少し明るい
        return new Color(shade, shade, shade, a * a * (3f - 2f * a));
    }, FilterMode.Bilinear));

    // ふちの見えない柔らかい光（白。大きさは 1 マス）。大きく広げても、Glow のように輪郭が出ない
    public static Sprite SoftGlow => softGlow != null ? softGlow : (softGlow = Make(128, 0.5f, (ux, uy) =>
    {
        float k = Mathf.Clamp01(1f - ux * ux - uy * uy);
        return new Color(1f, 1f, 1f, k * k * k);
    }, FilterMode.Bilinear));

    // 雄たけびの衝撃の輪（白。半径 1 マス。外のふちがくっきりして、内側へ薄れる）
    public static Sprite ShockRing => shockRing != null ? shockRing : (shockRing = Make(512, 1f, (ux, uy) =>
    {
        float r = Mathf.Sqrt(ux * ux + uy * uy);
        float outer = Mathf.Clamp01((0.985f - r) * 90f);
        float line = Mathf.Clamp01((r - 0.955f) * 60f);
        float inner = Mathf.Pow(Mathf.Clamp01((r - 0.72f) / 0.26f), 3f) * 0.35f;
        return new Color(1f, 1f, 1f, outer * Mathf.Max(line, inner));
    }, FilterMode.Bilinear));

    // 雲の切れ間から差す光（白。上端の中央が基準点で、下へ行くほど広がって薄れる。高さ 1 マス・幅 1 マス）
    public static Sprite LightShaft => lightShaft != null ? lightShaft : (lightShaft = Make(128, 0.5f, (ux, uy) =>
    {
        float down = (1f - uy) * 0.5f; // 0 = 上端・1 = 下端
        float width = Mathf.Lerp(0.22f, 0.95f, down);
        float edge = Mathf.Clamp01(1f - Mathf.Abs(ux) / width);
        return new Color(1f, 1f, 1f, edge * edge * Mathf.Pow(1f - down, 1.2f));
    }, FilterMode.Bilinear, new Vector2(0.5f, 1f)));
}

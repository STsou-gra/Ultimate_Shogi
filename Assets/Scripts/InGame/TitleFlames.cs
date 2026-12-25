using UnityEngine;
using UnityEngine.UI;

// タイトル画面の炎・火の粉（GameTitle シーンに置く）。自分の矩形の中から立ちのぼる粒を、まとめて 1 つのメッシュで描く。
// 粒の位置は時刻から決まる（粒ごとに寿命の周期で生まれ直し、そのたびに乱数を引き直す）
[RequireComponent(typeof(CanvasRenderer))]
public class TitleFlames : MaskableGraphic
{
    [SerializeField] private Texture texture;             // 空なら炎の形（MagicSprites.TitleFlame）
    [SerializeField] private int count = 40;
    [SerializeField] private Vector2 life = new Vector2(0.7f, 1.3f);   // 秒（最小・最大）
    [SerializeField] private Vector2 size = new Vector2(70f, 150f);
    [SerializeField] private float aspect = 0.62f;        // 幅 ÷ 高さ
    [SerializeField] private float rise = 220f;           // 立ちのぼる高さ
    [SerializeField] private float sway = 26f;
    [SerializeField] private float gather = 0.3f;         // 上へ行くほど中央へ寄る割合

    static readonly Color Core = RuntimeUi.Hex(0xffe066), Hot = RuntimeUi.Hex(0xffa81c), Mid = RuntimeUi.Hex(0xff6212), End = RuntimeUi.Hex(0xb81414);

    float time;

    public override Texture mainTexture => texture != null ? texture : MagicSprites.TitleFlame.texture;

    void Update()
    {
        time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = GetPixelAdjustedRect();
        for (int i = 0; i < count; i++)
        {
            float p = time / Mathf.Lerp(life.x, life.y, Rand(i, 1)) + Rand(i, 2);
            int seed = i + Mathf.FloorToInt(p) % 97 * count; // 生まれ直すたびに変わる
            float age = p % 1f;
            float phase = Rand(seed, 3) * Mathf.PI * 2f;
            float low = Rand(seed, 4);
            float x = Mathf.Lerp(r.xMin, r.xMax, Rand(seed, 5));
            x = Mathf.Lerp(x, r.center.x, gather * age) + Mathf.Sin(time * 4f + phase) * sway * age;
            float y = r.yMin + r.height * low * low + rise * age * Mathf.Lerp(0.6f, 1.2f, Rand(seed, 6));
            float h = Mathf.Lerp(size.x, size.y, Rand(seed, 7)) * Mathf.Min(1f, age * 6f + 0.4f) * (1f - age * age);
            float w = h * aspect;
            float tilt = Mathf.Sin(time * 5f + phase) * 0.22f;

            Color c = age < 0.2f ? Color.Lerp(Core, Hot, age / 0.2f) : age < 0.55f ? Color.Lerp(Hot, Mid, (age - 0.2f) / 0.35f) : Color.Lerp(Mid, End, (age - 0.55f) / 0.45f);
            c.a = Mathf.Clamp01(age * 16f) * Mathf.Clamp01((1f - age) * 2.2f);
            c *= color;

            Vector2 center = new Vector2(x, y);
            Vector2 right = new Vector2(Mathf.Cos(tilt), Mathf.Sin(tilt)) * (w * 0.5f), up = new Vector2(-Mathf.Sin(tilt), Mathf.Cos(tilt)) * (h * 0.5f);
            int v = vh.currentVertCount;
            vh.AddVert(center - right - up, c, new Vector2(0f, 0f));
            vh.AddVert(center - right + up, c, new Vector2(0f, 1f));
            vh.AddVert(center + right + up, c, new Vector2(1f, 1f));
            vh.AddVert(center + right - up, c, new Vector2(1f, 0f));
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v + 2, v + 3, v);
        }
    }

    static float Rand(int seed, int k) => Mathf.Abs(Mathf.Sin((seed + 1) * 12.9898f + k * 78.233f) * 43758.5453f) % 1f;
}

using System.Collections.Generic;
using UnityEngine;

// 最高難易度のボスがまとう稲妻のオーラ（BossDef.AuraColor のあるボス。飛竜の EX-HARD は黄緑）。BossView が root に付けて毎フレーム Tick を呼ぶ。
//  ・ふだん：後ろで脈打つ光、体のまわりを走り続ける稲妻、ときどき体の表面を走る細い稲妻、数秒おきの放電
//  ・予告・攻撃の間（power が大きいとき）は、稲妻が増えて明るくなる
//  ・Discharge：周りへ一気に放電する ／ Strike：上から落雷する（登場）
// 見た目だけで、当たり判定はない（放電は体のすぐ外まで。攻撃の範囲と見間違えない長さにする）。
// 乱数は UnityEngine.Random（対局の乱数は使わない）。時間は渡された dt で進む（0 なら、その形のまま止まる）
public class BossAura : MonoBehaviour
{
    private const int EdgeBolts = 4;             // 体のまわりを走る稲妻の数（ふだん）
    private const float RedrawSec = 0.05f;       // 稲妻の形を変える間隔
    private const int MaxPoints = 14;

    // 1 本の稲妻（折れ線。太く薄い光と、細く白い芯の 2 重）
    private class Bolt
    {
        public readonly List<Vector2> Path = new List<Vector2>(); // 折れ曲がる前の道筋
        public readonly SpriteRenderer[] Glow = new SpriteRenderer[MaxPoints];
        public readonly SpriteRenderer[] Core = new SpriteRenderer[MaxPoints];
        public float Age, Life, Width, Jitter, Redraw;
        public bool Front;                       // 体の手前に描くか
        public bool Active;
    }

    private readonly List<Bolt> bolts = new List<Bolt>();
    private SpriteRenderer haloSr, coreSr;
    private int layer;
    private float half = 1.5f;
    private Color color = Color.white;
    private float time, edgeIn, bodyIn, dischargeIn = 1.2f, flare;

    public void Init(int sortingLayer)
    {
        layer = sortingLayer;
        haloSr = NewSprite("Halo", MagicSprites.Glow);
        coreSr = NewSprite("HaloCore", MagicSprites.Glow);
        gameObject.SetActive(false);
    }

    // body：ボスの絵の位置（root のローカル座標）、size：ボスの辺の半分、bossOrder：ボスの絵の描画順、power：強さ（1 = ふだん）、alpha：ボスの濃さ
    public void Tick(Vector3 body, float size, float scale, int bossOrder, Color auraColor, float power, float alpha, float dt)
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        half = size;
        color = auraColor;
        transform.localPosition = new Vector3(body.x, body.y, body.z);
        transform.localScale = new Vector3(scale, scale, 1f);
        time += dt;
        flare = Mathf.MoveTowards(flare, 0f, dt * 2.5f);

        float pulse = 0.5f + 0.5f * Mathf.Sin(time * 3.2f);
        PlaceHalo(haloSr, half * (3.5f + 0.25f * pulse + 0.7f * flare), (0.34f + 0.12f * pulse) * power + 0.35f * flare, alpha, bossOrder - 2);
        PlaceHalo(coreSr, half * (2.7f + 0.15f * pulse), (0.3f + 0.15f * pulse) * power + 0.3f * flare, alpha, bossOrder - 2);

        if (dt > 0f) Spawn(power, dt);
        foreach (Bolt b in bolts)
        {
            if (!b.Active) continue;
            b.Age += dt;
            if (b.Age >= b.Life)
            {
                Hide(b);
                continue;
            }
            b.Redraw -= dt;
            if (b.Redraw <= 0f)
            {
                b.Redraw = RedrawSec;
                Draw(b);
            }
            Paint(b, alpha, bossOrder);
        }
    }

    public void Hide()
    {
        if (!gameObject.activeSelf) return;
        foreach (Bolt b in bolts) if (b.Active) Hide(b);
        gameObject.SetActive(false);
    }

    // 周りへ放電する（count 本。reach は体の外へ伸びる長さ）
    public void Discharge(int count, float reach)
    {
        flare = 1f;
        float start = Random.value * 360f;
        for (int i = 0; i < count; i++)
        {
            float a = start + (i + Random.Range(-0.3f, 0.3f)) * 360f / count;
            Vector2 from = Edge(a, 0.95f), to = from + Dir(a) * (reach * Random.Range(0.7f, 1.1f));
            Add(Line(from, to, 6), Random.Range(0.18f, 0.32f), 0.075f, 0.2f, true);
        }
    }

    // 上から体へ落雷する
    public void Strike(float height)
    {
        flare = 1f;
        Vector2 top = new Vector2(Random.Range(-1.5f, 1.5f), height);
        Add(Line(top, new Vector2(Random.Range(-0.3f, 0.3f), 0f), MaxPoints), 0.34f, 0.17f, 0.42f, true);
        Add(Line(top + Vector2.right * 0.3f, new Vector2(Random.Range(-0.9f, 0.9f), half * 0.6f), MaxPoints), 0.24f, 0.07f, 0.5f, true);
    }

    // ------------------------------------------------------------

    void Spawn(float power, float dt)
    {
        // 体のまわり：いつも EdgeBolts 本くらいが、ふちに沿って走っている
        edgeIn -= dt * power;
        if (edgeIn <= 0f)
        {
            float life = Random.Range(0.22f, 0.4f);
            edgeIn = 0.31f / EdgeBolts;
            float a = Random.value * 360f, sweep = Random.Range(45f, 95f) * (Random.value < 0.5f ? -1f : 1f), r = Random.Range(1.0f, 1.18f);
            List<Vector2> path = new List<Vector2>();
            for (int i = 0; i < 9; i++) path.Add(Edge(a + sweep * i / 8f, r));
            Add(path, life, 0.055f, 0.13f, Random.value < 0.6f);
        }
        // 体の表面を走る細い稲妻
        bodyIn -= dt * power;
        if (bodyIn <= 0f)
        {
            bodyIn = Random.Range(0.35f, 0.8f);
            float a = Random.value * 360f;
            Add(Line(Edge(a, 0.85f), Edge(a + Random.Range(120f, 240f), 0.7f), 9), Random.Range(0.12f, 0.2f), 0.035f, 0.2f, true);
        }
        dischargeIn -= dt * power;
        if (dischargeIn <= 0f)
        {
            dischargeIn = Random.Range(1.4f, 2.4f);
            Discharge(Random.Range(3, 6), 0.8f);
        }
    }

    static Vector2 Dir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));

    // 体のふち（角の丸い正方形）の、角度 deg の点。r = 1 が 3×3 マスのふち
    Vector2 Edge(float deg, float r)
    {
        Vector2 d = Dir(deg);
        float square = 1f / Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y));
        return d * (half * r * Mathf.Lerp(1f, square, 0.55f));
    }

    static List<Vector2> Line(Vector2 from, Vector2 to, int points)
    {
        List<Vector2> path = new List<Vector2>();
        for (int i = 0; i < points; i++) path.Add(Vector2.Lerp(from, to, i / (points - 1f)));
        return path;
    }

    void Add(List<Vector2> path, float life, float width, float jitter, bool front)
    {
        Bolt b = bolts.Find(x => !x.Active);
        if (b == null)
        {
            b = new Bolt();
            for (int i = 0; i < MaxPoints; i++)
            {
                b.Glow[i] = NewSprite("BoltGlow", MagicSprites.Square);
                b.Core[i] = NewSprite("BoltCore", MagicSprites.Square);
                b.Glow[i].gameObject.SetActive(false);
                b.Core[i].gameObject.SetActive(false);
            }
            bolts.Add(b);
        }
        b.Path.Clear();
        b.Path.AddRange(path);
        b.Age = 0f;
        b.Life = life;
        b.Width = width;
        b.Jitter = jitter;
        b.Redraw = 0f;
        b.Front = front;
        b.Active = true;
    }

    // 道筋の途中の点を横へずらして、折れ線を置き直す
    void Draw(Bolt b)
    {
        int n = Mathf.Min(MaxPoints, b.Path.Count);
        Vector2 prev = b.Path[0];
        for (int i = 0; i < MaxPoints; i++)
        {
            bool on = i < n - 1;
            b.Glow[i].gameObject.SetActive(on);
            b.Core[i].gameObject.SetActive(on);
            if (!on) continue;
            Vector2 next = b.Path[i + 1];
            if (i + 1 < n - 1)
            {
                Vector2 along = (b.Path[i + 2] - b.Path[i]).normalized;
                next += new Vector2(-along.y, along.x) * Random.Range(-b.Jitter, b.Jitter);
            }
            float taper = Mathf.Lerp(1f, 0.45f, i / (float)n); // 先へ行くほど細い
            Segment(b.Glow[i], prev, next, b.Width * 3.2f * taper);
            Segment(b.Core[i], prev, next, b.Width * taper);
            prev = next;
        }
    }

    static void Segment(SpriteRenderer sr, Vector2 from, Vector2 to, float width)
    {
        Vector2 d = to - from;
        Vector2 mid = (from + to) * 0.5f;
        sr.transform.localPosition = new Vector3(mid.x, mid.y, 0f);
        sr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        sr.transform.localScale = new Vector3(d.magnitude + width * 0.5f, width, 1f);
    }

    void Paint(Bolt b, float alpha, int bossOrder)
    {
        float a = alpha * Mathf.Clamp01((1f - b.Age / b.Life) * 2.2f);
        Color glow = color, core = Color.Lerp(color, Color.white, 0.75f);
        glow.a = 0.42f * a;
        core.a = a;
        int order = b.Front ? bossOrder + 1 : bossOrder - 1;
        for (int i = 0; i < b.Path.Count - 1 && i < MaxPoints; i++)
        {
            b.Glow[i].color = glow;
            b.Core[i].color = core;
            b.Glow[i].sortingOrder = order;
            b.Core[i].sortingOrder = order;
        }
    }

    static void Hide(Bolt b)
    {
        b.Active = false;
        for (int i = 0; i < MaxPoints; i++)
        {
            b.Glow[i].gameObject.SetActive(false);
            b.Core[i].gameObject.SetActive(false);
        }
    }

    void PlaceHalo(SpriteRenderer sr, float size, float strength, float alpha, int order)
    {
        // Glow の画像は幅 64 / 66 unit
        sr.transform.localScale = new Vector3(size, size, 1f);
        sr.color = new Color(color.r, color.g, color.b, Mathf.Clamp01(strength) * alpha);
        sr.sortingOrder = order;
    }

    SpriteRenderer NewSprite(string name, Sprite sprite)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(transform, false);
        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = layer;
        return sr;
    }
}

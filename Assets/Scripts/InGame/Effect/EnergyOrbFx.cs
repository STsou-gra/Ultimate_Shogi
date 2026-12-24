using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 駒を倒して得たエナジーの光：倒したマスで散ってから、エナジーのゲージ（EnergyGaugeView）の水面（中身の先端）へ集まる。
// 光は水面で止まり、縮んで消える。消えたところで、その光の分だけゲージが増える（それまでゲージは Hold で待たせておく）。
// ゲージの上を飛ぶように、専用の Canvas に描く。時間は Time.timeScale に従う（棋譜の 4 倍速・スローモーションに合わせる）。BasicMoveFx が作る
public class EnergyOrbFx : MonoBehaviour
{
    const int CanvasOrder = 58;       // 対局の HUD（55〜57）より手前、棋譜・ルールのボタン（60）や各種の画面より奥
    const int MinOrbs = 3;            // 1 回に飛ぶ光の数（得た量に合わせる）
    const int MaxOrbs = 8;
    const int CrowdedOrbs = 40;       // これ以上飛んでいるとき（まとめて倒したとき）は 1 駒につき 1 つにする
    const float FlySec = 0.6f;
    const float StaggerSec = 0.05f;   // 光どうしの間隔
    const float RestSec = 0.1f;       // 水面で止まっている時間
    const float FadeSec = 0.14f;      // 縮んで消える時間
    const float TrailStep = 0.02f;    // 尾を置く間隔
    const float TrailSec = 0.22f;
    const float GlowSize = 46f;       // 大きさ・距離は 1920×1080 の画面でのピクセル
    const float CoreSize = 20f;
    const float ScatterMin = 60f;
    const float ScatterMax = 150f;

    static readonly Color GlowColor = RuntimeUi.Hex(0xff5fae); // ゲージの中身と同じピンク
    static readonly Color CoreColor = RuntimeUi.Hex(0xfff0f8);

    private class Orb
    {
        public EnergyGaugeView gauge;
        public int amount;            // 消えたときにゲージへ足す量（0 なら見た目だけ）
        public Vector3 from;          // 倒したマス（ワールド座標）
        public float time;            // 飛び始めてからの秒数（負なら待っている）
        public float nextTrail;
        public Vector2 start;
        public Vector2 scatter;       // 散る向きと距離
        public Image glow;            // 飛び始めるまで null
        public Image core;
    }

    private class Puff
    {
        public Image image;
        public float life;
    }

    private Canvas canvas;
    private Sprite sprite;
    private readonly List<Orb> orbs = new List<Orb>();
    private readonly List<Puff> puffs = new List<Puff>();
    private readonly Stack<Image> pool = new Stack<Image>();

    public void Init(Sprite glowSprite)
    {
        sprite = glowSprite;
        canvas = RuntimeUi.CreateCanvas("EnergyOrbCanvas", transform, CanvasOrder);
        canvas.GetComponent<GraphicRaycaster>().enabled = false; // 見た目だけ。クリックは受けない
    }

    // world のマスから gauge へ、amount の分の光を delay 秒後に飛ばす。gauge がなければ何もしない（値はすぐ表示される）
    public void Launch(Vector3 world, EnergyGaugeView gauge, int amount, float delay)
    {
        if (gauge == null || canvas == null || amount <= 0) return;
        gauge.Hold(amount);
        int count = orbs.Count >= CrowdedOrbs ? 1 : Mathf.Clamp(amount, MinOrbs, MaxOrbs);
        float angle = Random.value * 360f;
        for (int i = 0; i < count; i++)
        {
            Vector2 dir = Quaternion.Euler(0f, 0f, angle + 360f * i / count + Random.Range(-20f, 20f)) * Vector2.right;
            orbs.Add(new Orb
            {
                gauge = gauge,
                amount = amount * (i + 1) / count - amount * i / count, // 全部足すと amount になるように分ける
                from = world,
                time = -(delay + StaggerSec * i),
                scatter = dir * Random.Range(ScatterMin, ScatterMax),
            });
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        for (int i = orbs.Count - 1; i >= 0; i--)
        {
            Orb o = orbs[i];
            o.time += dt;
            if (o.time < 0f) continue;
            // 飛んでいる間にゲージが隠れた・消えたら、そこで終わりにする
            if (o.gauge == null || !o.gauge.isActiveAndEnabled || !Move(o))
            {
                Finish(o);
                orbs.RemoveAt(i);
            }
        }
        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            Puff p = puffs[i];
            p.life -= dt;
            if (p.life <= 0f)
            {
                Recycle(p.image);
                puffs.RemoveAt(i);
                continue;
            }
            float k = p.life / TrailSec;
            Paint(p.image, GlowColor, 0.45f * k, GlowSize * 0.6f * k);
        }
    }

    // 光を 1 つ進める。消えたら false
    bool Move(Orb o)
    {
        if (o.glow == null && !Appear(o)) return false;
        Vector2 end = o.gauge.SurfacePosition; // 先に着いた光で水面が動くので、毎フレーム追う
        float unit = canvas.scaleFactor;
        if (o.time < FlySec)
        {
            // 散ってから集まる曲線（3 次ベジエ）。最後はゆっくりになって水面で止まる
            float t = Mathf.SmoothStep(0f, 1f, o.time / FlySec);
            Vector2 p1 = o.start + o.scatter * (unit * 1.6f);
            Vector2 p2 = Vector2.Lerp(end, o.start, 0.25f) + o.scatter * (unit * 0.4f);
            float u = 1f - t;
            Vector2 pos = u * u * u * o.start + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * end;
            float grow = Mathf.Clamp01(o.time / 0.12f);
            Place(o, pos, grow, grow);
            if (o.time >= o.nextTrail)
            {
                o.nextTrail = o.time + TrailStep;
                Image image = NewImage();
                image.transform.position = pos;
                image.transform.SetAsFirstSibling(); // 光より奥
                Paint(image, GlowColor, 0.45f, GlowSize * 0.6f);
                puffs.Add(new Puff { image = image, life = TrailSec });
            }
            return true;
        }
        float rest = o.time - FlySec;
        if (rest >= RestSec + FadeSec) return false;
        float fade = 1f - Mathf.Clamp01((rest - RestSec) / FadeSec);
        float swell = 1f + 0.35f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(rest / RestSec)); // 止まった瞬間に少しふくらむ
        Place(o, end, swell * fade, fade);
        return true;
    }

    bool Appear(Orb o)
    {
        Camera cam = Camera.main;
        if (cam == null) return false;
        o.start = cam.WorldToScreenPoint(o.from);
        o.glow = NewImage();
        o.core = NewImage();
        return true;
    }

    static void Place(Orb o, Vector2 pos, float scale, float alpha)
    {
        o.glow.transform.position = pos;
        o.core.transform.position = pos;
        Paint(o.glow, GlowColor, 0.85f * alpha, GlowSize * scale);
        Paint(o.core, CoreColor, alpha, CoreSize * scale);
    }

    static void Paint(Image image, Color color, float alpha, float size)
    {
        image.color = RuntimeUi.WithAlpha(color, alpha);
        image.rectTransform.sizeDelta = new Vector2(size, size);
    }

    // 光を片づけて、その分だけゲージを増やす
    void Finish(Orb o)
    {
        if (o.gauge != null) o.gauge.Release(o.amount);
        if (o.glow != null) Recycle(o.glow);
        if (o.core != null) Recycle(o.core);
    }

    // 途中で止められても、ゲージを待たせたままにしない
    void OnDisable()
    {
        foreach (Orb o in orbs) Finish(o);
        orbs.Clear();
    }

    Image NewImage()
    {
        Image image = pool.Count > 0 ? pool.Pop() : null;
        if (image == null)
        {
            image = RuntimeUi.CreatePanel("Light", canvas.transform, Color.white, false);
            image.sprite = sprite;
            image.raycastTarget = false;
        }
        image.transform.SetAsLastSibling();
        image.gameObject.SetActive(true);
        return image;
    }

    void Recycle(Image image)
    {
        if (image == null) return;
        image.gameObject.SetActive(false);
        pool.Push(image);
    }
}

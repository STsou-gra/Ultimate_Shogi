using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

// 討伐任務のボスの攻撃の演出の部品（小爆発・砂ぼこり・地割れ・衝撃波・矢）。いつ・どこに出すかは BossView（BossView.Motion.cs）が決める。
//  ・位置はすべて盤のローカル座標（BossView の root の中）で受け取る。BossView が root に付ける
//  ・粒・衝撃波・画面の揺れは PieceFx、閃光・叩いた光は NewPieceFx を借りる。時間は Time.timeScale に従う
public class BossAttackFx : MonoBehaviour
{
    private const float PX = 1f / 66f; // プロトタイプの1マス(66px) = Unity の1マス

    private static readonly Color[] DustColors = { RuntimeUi.Hex(0xd7ccc8), RuntimeUi.Hex(0xbcaaa4), RuntimeUi.Hex(0xa1887f), RuntimeUi.Hex(0x8d6e63) };
    private static readonly Color[] DirtColors = { RuntimeUi.Hex(0x5d4037), RuntimeUi.Hex(0x3e2723), RuntimeUi.Hex(0x8d6e63) };
    private static readonly Color[] SmokeColors = { RuntimeUi.Hex(0x3e2723), RuntimeUi.Hex(0x4e342e), RuntimeUi.Hex(0x424242) };
    private static readonly Color[] FlameColors = { RuntimeUi.Hex(0xff3d00), RuntimeUi.Hex(0xff9100), RuntimeUi.Hex(0xffd600) };
    private static readonly Color FireColor = RuntimeUi.Hex(0xff9100);
    private static readonly Color CoreColor = RuntimeUi.Hex(0xfff3c4);
    private static readonly Color CrackColor = RuntimeUi.Hex(0x1b0f0a);

    private PieceFx fx;
    private NewPieceFx newPieceFx;
    private int layer;
    private int groundOrder;

    // order は地割れの描画順（盤のすぐ上・予告の範囲と駒の下）
    public void Init(int sortingLayer, int order)
    {
        layer = sortingLayer;
        groundOrder = order;
    }

    bool Ready()
    {
        if (fx == null) fx = FindAnyObjectByType<PieceFx>();
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        return fx != null;
    }

    Vector3 World(Vector2 local) => transform.TransformPoint(new Vector3(local.x, local.y, 0f));
    Vector2 WorldDir(Vector2 local) => transform.TransformVector(local);

    // sec 秒後に行う（0 以下ならすぐ）
    public void After(float sec, System.Action action)
    {
        if (sec <= 0f) action();
        else DOVirtual.DelayedCall(sec, () => action(), false).SetLink(gameObject);
    }

    public void Shake(float power, float duration)
    {
        if (Ready()) fx.Shake(power, duration);
    }

    public void Flash(Color color, float alpha, float duration)
    {
        if (Ready() && newPieceFx != null) newPieceFx.Flash(color, alpha, duration);
    }

    // 武器を叩きつけた光（四方へ伸びる光の筋）
    public void StrikeLight(Vector2 at, Color color, float power)
    {
        if (Ready() && newPieceFx != null) newPieceFx.StrikeLight(World(at), color, power);
    }

    // 衝撃波の輪（大きく広げると線も太くなるので、薄めに出す）
    public void Shockwave(Vector2 at, Color color, float scale, float duration)
    {
        if (Ready()) fx.Shockwave(World(at), Fade(color, 0.5f), scale, duration);
    }

    // ------------------------------------------------------------
    //  部品
    // ------------------------------------------------------------

    // 小さな爆発（火球・衝撃波・火花・土くれ・煙）。power は大きさ（1 = 1 マス）。light は粒を減らす（一度にたくさんのマスで出すとき）
    public void Blast(Vector2 at, Color color, float power, bool light = false)
    {
        if (!Ready()) return;
        Vector3 pos = World(at);
        Ball(pos, color, 1.7f * power, 0.4f);
        Ball(pos, FireColor, 1.35f * power, 0.38f);
        Ball(pos, CoreColor, 0.75f * power, 0.28f);
        fx.Shockwave(pos, Fade(color, 0.7f), 2.4f * power, 0.3f);

        PieceFx.BurstOptions sparks = PieceFx.BurstOptions.Default;
        sparks.count = light ? 6 : 14; sparks.colors = new[] { color, FireColor, Color.white }; sparks.speed = 330f * PX * power;
        sparks.life = 0.45f; sparks.size = 0.18f; sparks.gravity = 200f * PX;
        fx.Burst(pos, sparks);
        Dirt(pos, light ? 3 : 7, power);

        PieceFx.BurstOptions smoke = PieceFx.BurstOptions.Default;
        smoke.count = light ? 2 : 4; smoke.colors = SmokeColors; smoke.speed = 70f * PX; smoke.life = 0.8f; smoke.size = 0.5f * power;
        smoke.gravity = -40f * PX; smoke.grow = 1.2f; smoke.shrink = false; smoke.alpha = 0.5f; smoke.drag = 0.96f;
        fx.Burst(pos, smoke);
    }

    // 光の弾け（ホログラム・電気・氷など。火と土は出さない）。power は大きさ（1 = 1 マス）・count は粒の数
    public void Spark(Vector2 at, Color color, float power, int count)
    {
        if (!Ready()) return;
        Vector3 pos = World(at);
        Ball(pos, color, 1.3f * power, 0.32f);
        Ball(pos, Color.white, 0.55f * power, 0.2f);
        fx.Shockwave(pos, Fade(color, 0.6f), 2.2f * power, 0.3f);
        PieceFx.BurstOptions sparks = PieceFx.BurstOptions.Default;
        sparks.count = count; sparks.colors = new[] { color, Color.white, color }; sparks.speed = 260f * PX * Mathf.Sqrt(power);
        sparks.life = 0.5f; sparks.size = 0.17f; sparks.drag = 0.9f;
        fx.Burst(pos, sparks);
    }

    // 炎のかたまり（炎の息。膨らむ火の玉と、立ちのぼる火の粉）。size は大きさ（1 = 1 マス）
    public void Flame(Vector2 at, float size)
    {
        if (!Ready()) return;
        Vector3 pos = World(at);
        Ball(pos, FireColor, 1.2f * size, 0.36f);
        Ball(pos, CoreColor, 0.6f * size, 0.24f);
        PieceFx.BurstOptions sparks = PieceFx.BurstOptions.Default;
        sparks.count = 3; sparks.colors = FlameColors; sparks.speed = 150f * PX * size;
        sparks.life = 0.5f; sparks.size = 0.24f; sparks.gravity = -160f * PX;
        fx.Burst(pos, sparks);
    }

    static Color Fade(Color c, float a) => new Color(c.r, c.g, c.b, a);

    // 膨らみながら消える光の玉
    void Ball(Vector3 pos, Color color, float size, float life)
    {
        PieceFx.ParticleOptions o = PieceFx.ParticleOptions.Default;
        o.color = color; o.life = life; o.size = size; o.grow = 1.1f; o.shrink = false; o.alpha = 0.95f;
        fx.Particle(pos, o);
    }

    // 飛び散って落ちる土くれ
    void Dirt(Vector3 pos, int count, float power)
    {
        PieceFx.BurstOptions dirt = PieceFx.BurstOptions.Default;
        dirt.count = count; dirt.colors = DirtColors; dirt.speed = 420f * PX * power; dirt.life = 0.7f; dirt.size = 0.22f; dirt.gravity = 700f * PX;
        fx.Burst(pos, dirt);
    }

    // その場に舞う砂ぼこり
    public void Dust(Vector2 at, int count, float size)
    {
        if (!Ready()) return;
        PieceFx.BurstOptions dust = PieceFx.BurstOptions.Default;
        dust.count = count; dust.colors = DustColors; dust.speed = 130f * PX; dust.life = 0.8f; dust.size = size;
        dust.gravity = -20f * PX; dust.grow = 1f; dust.shrink = false; dust.alpha = 0.55f; dust.drag = 0.92f;
        fx.Burst(World(at), dust);
    }

    // 一辺 half × 2 の正方形（ボスの足もと）の縁から、外へ広がる砂ぼこり
    public void DustRing(Vector2 center, float half, int count, float speed)
    {
        if (!Ready()) return;
        for (int i = 0; i < count; i++)
        {
            float a = (i + Random.value) / count * Mathf.PI * 2f;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 edge = d / Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) * (half * 0.92f);
            PieceFx.ParticleOptions o = PieceFx.ParticleOptions.Default;
            o.color = DustColors[Random.Range(0, DustColors.Length)];
            o.velocity = WorldDir(d) * (speed * Random.Range(0.5f, 1.1f));
            o.life = Random.Range(0.6f, 1.1f);
            o.size = Random.Range(0.55f, 1f);
            o.gravity = -20f * PX;
            o.drag = 0.91f;
            o.alpha = 0.6f;
            o.shrink = false;
            o.grow = 1.1f;
            fx.Particle(World(center + edge), o);
        }
    }

    // 地割れ（radius は中心から割れ目の先まで。life 秒で薄れて消える）
    public void Crack(Vector2 at, float radius, float life)
    {
        SpriteRenderer sr = NewSprite("BossCrack", MagicSprites.GroundCrack, groundOrder);
        Transform t = sr.transform;
        t.localPosition = new Vector3(at.x, at.y, -0.019f);
        t.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        t.localScale = Vector3.one * (radius * 0.6f);
        sr.color = CrackColor;
        Sequence seq = DOTween.Sequence().SetLink(sr.gameObject);
        seq.Insert(0f, t.DOScale(radius, 0.12f).SetEase(Ease.OutCubic));
        seq.Insert(life * 0.5f, sr.DOFade(0f, life * 0.5f));
        seq.OnComplete(() => Destroy(sr.gameObject));
    }

    SpriteRenderer NewSprite(string name, Sprite sprite, int order)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(transform, false);
        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = layer;
        sr.sortingOrder = order;
        return sr;
    }

    // ------------------------------------------------------------
    //  ボスの動き
    // ------------------------------------------------------------

    // 1 歩踏みしめた（進撃・暴れ回り）：四隅の小爆発・砂ぼこり・地割れ・揺れ
    public void Footfall(Vector2 center, float half, Color color)
    {
        if (!Ready()) return;
        DustRing(center, half, 18, 4.2f);
        Crack(center, half * 1.55f, 1.2f);
        fx.Shockwave(World(center), Fade(DustColors[0], 0.4f), half * 5f, 0.4f);
        float e = half * 0.9f;
        Blast(center + new Vector2(-e, -e), color, 1f, true);
        Blast(center + new Vector2(e, e), color, 1f, true);
        After(0.06f, () =>
        {
            Blast(center + new Vector2(e, -e), color, 1f, true);
            Blast(center + new Vector2(-e, e), color, 1f, true);
        });
        fx.Shake(15f, 0.4f);
    }

    // 力をためている（跳躍の前）：足もとから砂がこぼれる。毎フレーム呼ぶ
    public void Charge(Vector2 center, float half)
    {
        if (Random.value < Time.deltaTime * 24f) DustRing(center, half, 1, 1.8f);
    }

    // 跳び上がった
    public void Takeoff(Vector2 center, float half)
    {
        if (!Ready()) return;
        DustRing(center, half, 24, 5f);
        Crack(center, half * 1.4f, 1.4f);
        fx.Shockwave(World(center), Fade(Color.white, 0.5f), half * 5f, 0.4f);
        Dirt(World(center), 14, 1.2f);
        fx.Shake(14f, 0.35f);
    }

    // 跳んできて着地した：閃光・大きな爆発・周りの小爆発・二重の衝撃波・砂ぼこり・地割れ・大きな揺れ
    public void Landing(Vector2 center, float half, Color color)
    {
        if (!Ready()) return;
        Vector3 pos = World(center);
        Flash(RuntimeUi.Hex(0xffe0b2), 0.45f, 0.3f);
        Ball(pos, FireColor, half * 2.2f, 0.4f);
        Ball(pos, Color.white, half * 1.3f, 0.25f);
        fx.Shockwave(pos, Fade(Color.white, 0.6f), half * 9f, 0.55f);
        fx.Shockwave(pos, Fade(color, 0.6f), half * 6.5f, 0.45f);
        Dirt(pos, 30, 1.9f);
        DustRing(center, half, 32, 7.5f);
        After(0.12f, () => DustRing(center, half * 1.2f, 18, 4f));
        Crack(center, half * 2.3f, 2.2f);

        const int n = 8;
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2f;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 at = center + d / Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) * half;
            After(0.03f + 0.05f * (i % 4), () => Blast(at, color, 1f, true));
        }
        fx.Shake(34f, 0.9f);
    }

    // 矢が from から to へ飛び、刺さったら onHit
    public void Arrow(Vector2 from, Vector2 to, Color color, System.Action onHit)
    {
        const float fly = 0.11f;
        Vector2 d = to - from;
        Transform t = new GameObject("BossArrowShot").transform;
        t.SetParent(transform, false);
        t.localPosition = new Vector3(from.x, from.y, -0.2f);
        t.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        Part(t, MagicSprites.Tail, new Color(color.r, color.g, color.b, 0.55f), 121, new Vector3(3.2f, 0.4f, 1f), 0f);   // 光の尾
        Part(t, MagicSprites.Square, RuntimeUi.Hex(0x4e342e), 122, new Vector3(1.3f, 0.09f, 1f), -0.65f);                // 矢柄
        Part(t, MagicSprites.Arrow, Color.white, 123, new Vector3(1.5f, 1.5f, 1f), 0f);                                  // 矢じり
        t.DOLocalMove(new Vector3(to.x, to.y, -0.2f), fly).SetEase(Ease.Linear).SetLink(t.gameObject).OnComplete(() =>
        {
            onHit?.Invoke();
            Destroy(t.gameObject);
        });
    }

    void Part(Transform parent, Sprite sprite, Color color, int order, Vector3 scale, float x)
    {
        SpriteRenderer sr = NewSprite("Part", sprite, order);
        sr.transform.SetParent(parent, false);
        sr.transform.localPosition = new Vector3(x, 0f, 0f);
        sr.transform.localScale = scale;
        sr.color = color;
    }
}

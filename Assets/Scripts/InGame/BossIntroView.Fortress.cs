using System.Collections.Generic;
using System.Threading;
using UnityEngine;

// 要塞の最上階のボスの登場演出（BossIntroView の続き。partial）。雄たけびはなく、現れたら名前の帯へ進む。黒雲・落雷・盤の上の電流も出さない。
//  ・大魔王（NORMAL）：定位置に紫の闇の炎が噴き上がり、その中から黒い影が現れる → 落ちて着地し、炎と砂ぼこりと衝撃が広がる
//  ・天空王（HARD）：定位置に強い天の光が差し、白く輝く姿がゆっくり降りてくる。羽が舞い、静かに着地する（砂ぼこり・揺れはない）
//  ・月王（EX-HARD）：BossIntroView.Moon.cs
public partial class BossIntroView
{
    private bool IsMaou => def.IsFortress && level == KishiLevels.Normal;
    private bool IsSkyKing => def.IsFortress && level == KishiLevels.Hard;
    private bool IsMoonKing => def.IsFortress && level == KishiLevels.ExHard;

    private static readonly Color FlameMid = RuntimeUi.Hex(0x9c27ff), FlameCore = RuntimeUi.Hex(0xe7b3ff);
    private static readonly Color HeavenGold = RuntimeUi.Hex(0xffe9a8);

    // 盤を暗くする色（要塞は舞台に合わせて色を付ける）
    Color DimColor => IsMaou ? new Color(0.04f, 0f, 0.08f, 0.66f)
        : IsSkyKing ? new Color(0.02f, 0.08f, 0.22f, 0.66f)
        : IsMoonKing ? new Color(0f, 0.03f, 0.05f, 0.66f)
        : new Color(0f, 0f, 0f, Ex ? 0.6f : IsDragon ? 0.58f : 0.42f); // 飛竜：炎が青空に埋もれないように、少し暗くする

    static Vector2 CenterOf(BossState b)
    {
        return (GameHelper.CalcPanelLocation(b.x, b.y) + GameHelper.CalcPanelLocation(b.x + b.h - 1, b.y + b.w - 1)) * 0.5f;
    }

    async Awaitable FortressEntrance(CancellationToken token)
    {
        if (bossView == null || gameSystem.Boss == null) return;
        Vector2 center = CenterOf(gameSystem.Boss);
        if (IsMaou) await RiseFromFlames(center, token);
        else if (IsSkyKing) await DescendInLight(center, token);
        else await CompileMoonKing(center, token);
    }

    void UpdateFortress(float dt)
    {
        if (!def.IsFortress) return;
        if (IsMaou) UpdateFlames(dt);
        else if (IsSkyKing) UpdateHeaven(dt);
        else UpdateHolograms(dt);
    }

    // ------------------------------------------------------------
    //  舞うもの（炎・羽・光の粒・ビット）。使い終わった絵は使い回す
    // ------------------------------------------------------------

    private class Mote
    {
        public SpriteRenderer Sr;
        public Vector2 Pos, Vel, Size;
        public float Age, Life, Angle, Spin, Sway, Phase;
        public float Shrink;                    // 消えるまでに、どれだけ小さくなるか（0〜1。負なら大きくなる）
        public Color Color, To;                 // 現れたときの色・消えるときの色（濃さは Color のもの）
    }
    private readonly List<Mote> motes = new List<Mote>();

    Mote AddMote(Sprite sprite, int order, Vector2 pos, Vector2 vel, Vector2 size, float life, Color color)
    {
        Mote m = motes.Find(x => x.Age >= x.Life);
        if (m == null)
        {
            m = new Mote { Sr = NewSprite("Mote", sprite, order) };
            motes.Add(m);
        }
        m.Sr.sprite = sprite;
        m.Sr.sortingOrder = order;
        m.Sr.enabled = true;
        m.Sr.color = Color.clear;
        m.Pos = pos; m.Vel = vel; m.Size = size; m.Life = life; m.Color = m.To = color;
        m.Age = m.Angle = m.Spin = m.Sway = m.Shrink = 0f;
        m.Phase = Random.value * 6.28f;
        return m;
    }

    void UpdateMotes(float dt)
    {
        foreach (Mote m in motes)
        {
            if (m.Age >= m.Life) continue;
            m.Age += dt;
            if (m.Age >= m.Life)
            {
                m.Sr.enabled = false;
                continue;
            }
            float k = m.Age / m.Life;
            m.Pos += m.Vel * dt;
            m.Angle += m.Spin * dt;
            float wave = Mathf.Sin(m.Age * 3.1f + m.Phase);
            Transform t = m.Sr.transform;
            t.localPosition = new Vector3(m.Pos.x + m.Sway * wave, m.Pos.y, -0.07f);
            t.localRotation = Quaternion.Euler(0f, 0f, m.Angle + m.Sway * wave * 60f);
            float s = 1f - m.Shrink * k;
            t.localScale = new Vector3(m.Size.x * s, m.Size.y * s, 1f);
            Color c = Color.Lerp(m.Color, m.To, k * 1.6f);
            c.a = m.Color.a * Mathf.Clamp01(k * 7f) * Mathf.Clamp01((1f - k) * 2.2f) * fade;
            m.Sr.color = c;
        }
    }

    // ------------------------------------------------------------
    //  大魔王：紫の闇の炎
    // ------------------------------------------------------------

    private const float FlameHover = 0.055f;    // 炎の中で浮いている高さ（SetIntroDrop の値。0.055 で約 0.5 マス。高いと画面の上に切れる）
    private Vector2 flameCenter;
    private float flamePower, flamePowerTo;     // 炎の勢い（0〜1）
    private float flameDue;
    private float flameFront = 1f;              // 手前の炎の濃さ（着地したら、姿が見えるように薄くする）
    private SpriteRenderer flameGlow, flameBack, flameNear;
    private Material flameMaterial;
    private static readonly int PowerId = Shader.PropertyToID("_Power"), ClockId = Shader.PropertyToID("_Clock");

    void BuildFlames(Vector2 center)
    {
        flameCenter = center;
        flameGlow = NewSprite("FlameGlow", MagicSprites.SoftGlow, StormOrder);
        flameGlow.transform.localPosition = new Vector3(center.x, center.y - 0.4f, -0.02f);
        Shader shader = Resources.Load<Shader>("Shaders/DarkFlame");
        if (shader != null && shader.isSupported)
        {
            // 奥の大きな炎（ボスの後ろ）と、手前の低い炎（ボスの前）
            flameMaterial = new Material(shader);
            flameBack = NewFlame("FlameBack", BoltOrder, center + new Vector2(0f, -1.75f), new Vector2(6.6f, 5.6f));
            flameNear = NewFlame("FlameNear", FrontOrder - 22, center + new Vector2(0f, -2.3f), new Vector2(-5.2f, 3.5f)); // 左右を返して、奥と違う形にする
        }
        else Debug.LogWarning("闇の炎のシェーダー（Resources/Shaders/DarkFlame）が使えないので、火の粉だけを出します");
        UpdateFlames(0f);
    }

    SpriteRenderer NewFlame(string name, int order, Vector2 foot, Vector2 size)
    {
        SpriteRenderer sr = NewSprite(name, MagicSprites.Square, order);
        sr.sharedMaterial = flameMaterial;
        sr.transform.localPosition = new Vector3(foot.x, foot.y + size.y * 0.5f, -0.03f);
        sr.transform.localScale = new Vector3(size.x, size.y, 1f);
        return sr;
    }

    async Awaitable RiseFromFlames(Vector2 center, CancellationToken token)
    {
        BuildFlames(center);
        flamePowerTo = 1f;
        fx.Shake(7f, 1.7f);
        await Awaitable.WaitForSecondsAsync(0.75f, token);

        // 炎の中に黒い影が浮かび、だんだん姿が見えてくる
        const float appear = 1.05f;
        for (float t = 0f; t < appear; t += Time.deltaTime)
        {
            float k = t / appear;
            bossView.SetIntroDrop(FlameHover * (0.75f + 0.25f * Mathf.SmoothStep(0f, 1f, k)));
            bossView.SetIntroLook(Color.Lerp(new Color(0.10f, 0.02f, 0.17f), new Color(0.62f, 0.45f, 0.8f), Mathf.Clamp01(k * 1.5f - 0.5f)), Mathf.Clamp01(k * 2.2f));
            await Awaitable.NextFrameAsync(token);
        }
        const float fall = 0.17f;
        for (float t = 0f; t < fall; t += Time.deltaTime)
        {
            float k = t / fall;
            bossView.SetIntroDrop(FlameHover * (1f - k * k));
            await Awaitable.NextFrameAsync(token);
        }
        bossView.SetIntroLook(Color.white, 1f);
        bossView.LandIntro();
        FlameLanding(center);
        await Awaitable.WaitForSecondsAsync(0.75f, token);
    }

    // 着地：炎が輪になって外へはじけ、砂ぼこりと衝撃が広がる
    void FlameLanding(Vector2 center)
    {
        const float half = 1.5f;
        flamePowerTo = 0.22f;
        fx.Flash(FlameCore, 0.42f, 0.3f);
        fx.Shake(34f, 0.9f);
        fx.Crack(center, half * 2.3f, 2.4f);
        fx.DustRing(center, half, 34, 8f);
        fx.After(0.1f, () => fx.DustRing(center, half * 1.15f, 24, 5f));
        Ring(center, Color.white, 10f, 0.6f);
        Ring(center, FlameMid, 7.5f, 0.5f);
        fx.After(0.14f, () => Ring(center, FlameMid, 11f, 0.65f));
        Streaks(center, half, 26, 6.5f, FlameCore);
        const int n = 40;
        for (int i = 0; i < n; i++)
        {
            float a = (i + Random.value) / n * Mathf.PI * 2f;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float size = Random.Range(0.5f, 1.1f);
            Mote m = AddMote(MagicSprites.Tail, FrontOrder - 20, center + d * half, d * Random.Range(5f, 10f), new Vector2(size * 2f, size * 0.26f), Random.Range(0.35f, 0.65f), Random.value < 0.25f ? FlameCore : FlameMid);
            m.Angle = a * Mathf.Rad2Deg; // 尾を引いて外へはじける
            m.Shrink = 0.6f;
        }
    }

    void UpdateFlames(float dt)
    {
        if (flameGlow == null) return;
        flamePower = Mathf.MoveTowards(flamePower, flamePowerTo, dt * 1.5f);
        flameFront = Mathf.MoveTowards(flameFront, flamePowerTo < 0.5f ? 0f : 1f, dt * 3f);
        if (flameMaterial != null)
        {
            flameMaterial.SetFloat(PowerId, Mathf.SmoothStep(0f, 1f, flamePower));
            flameMaterial.SetFloat(ClockId, Time.time);
            flameBack.color = new Color(1f, 1f, 1f, fade);
            flameNear.color = new Color(1f, 1f, 1f, 0.82f * flameFront * fade);
        }
        float flicker = 0.85f + 0.15f * Mathf.Sin(Time.time * 17f) * Mathf.Sin(Time.time * 7.3f);
        flameGlow.transform.localScale = new Vector3(6f + 5f * flamePower, 5f + 4f * flamePower, 1f);
        flameGlow.color = new Color(FlameMid.r, FlameMid.g, FlameMid.b, (0.1f + 0.3f * flamePower) * flicker * fade * Mathf.Clamp01(flamePower * 6f));

        if (fadeTo <= 0f) return; // 帯が閉じたあとは足さない
        // 舞い上がる火の粉
        flameDue += dt * 45f * flamePower;
        while (flameDue >= 1f)
        {
            flameDue -= 1f;
            float size = Random.Range(0.1f, 0.26f);
            Mote m = AddMote(MagicSprites.Glow, FrontOrder - 20, flameCenter + new Vector2(Random.Range(-2.6f, 2.6f), Random.Range(-2f, 0.5f)),
                new Vector2(Random.Range(-0.4f, 0.4f), Random.Range(1.6f, 4f)), new Vector2(size, size), Random.Range(0.6f, 1.2f), Random.value < 0.4f ? FlameCore : FlameMid);
            m.Sway = Random.Range(0.05f, 0.2f);
            m.Shrink = 0.7f;
        }
    }

    // ------------------------------------------------------------
    //  天空王：天の光に包まれて降りてくる
    // ------------------------------------------------------------

    private const float HeavenTop = 0.13f;      // 降り始めの高さ（SetIntroDrop の値。0.13 で約 1.2 マス）
    private const float DescendSec = 2.3f;
    private Vector2 heavenCenter;
    private float heaven, heavenTo, heavenSpeed = 1.4f; // 天の光の強さ（0〜1）
    private float heavenWhite;                  // 白く輝いている度合い（1 = 真っ白な影）
    private float featherDue, sparkleDue;
    private SpriteRenderer beamBack, beamCore, beamFront, heavenPool, whiteBody;
    private readonly List<SpriteRenderer> heavenRays = new List<SpriteRenderer>();

    void BuildHeaven(Vector2 center)
    {
        heavenCenter = center;
        beamBack = NewSprite("BeamBack", MagicSprites.HeavenBeam, StormOrder);
        beamCore = NewSprite("BeamCore", MagicSprites.HeavenBeam, BoltOrder);
        beamFront = NewSprite("BeamFront", MagicSprites.HeavenBeam, FrontOrder - 20);
        heavenPool = NewSprite("HeavenPool", MagicSprites.SoftGlow, StormOrder);
        for (int i = 0; i < 9; i++) heavenRays.Add(NewSprite("HeavenRay", MagicSprites.LightShaft, StormOrder));
        if (whiteMaterial == null)
        {
            Shader shader = Resources.Load<Shader>("Shaders/WhiteSilhouette");
            if (shader != null && shader.isSupported) whiteMaterial = new Material(shader);
        }
        if (whiteMaterial != null)
        {
            whiteBody = NewSprite("WhiteBody", null, FrontOrder - 25);
            whiteBody.sharedMaterial = whiteMaterial;
        }
        UpdateHeaven(0f);
    }

    async Awaitable DescendInLight(Vector2 center, CancellationToken token)
    {
        BuildHeaven(center);
        heavenTo = 1f;
        await Awaitable.WaitForSecondsAsync(0.8f, token);

        for (float t = 0f; t < DescendSec; t += Time.deltaTime)
        {
            float k = t / DescendSec;
            bossView.SetIntroDrop(HeavenTop * (1f - Mathf.SmoothStep(0f, 1f, k)));
            bossView.SetIntroLook(Color.white, Mathf.Clamp01((k - 0.3f) * 5f)); // 真っ白な姿の下で現れて、白さが引くと見える
            heavenWhite = Mathf.Clamp01(k * 4f) * Mathf.Clamp01((0.95f - k) * 2.2f);
            await Awaitable.NextFrameAsync(token);
        }
        heavenWhite = 0f;
        bossView.SetIntroLook(Color.white, 1f);
        bossView.SetIntroDrop(0f);
        // 静かに着地する：光の輪が 2 つ広がり、光の粒と羽が舞い上がる
        fx.Flash(Color.white, 0.3f, 0.5f);
        Ring(center, HeavenGold, 6.5f, 0.9f);
        fx.After(0.18f, () => Ring(center, Color.white, 8.5f, 1.1f));
        for (int i = 0; i < 26; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            if (i % 3 == 0) Feather(center + d * 1.6f, d * Random.Range(1f, 2f) + new Vector2(0f, 0.5f));
            else Sparkle(center + d * 1.5f, d * Random.Range(1.2f, 3f));
        }
        heavenTo = 0.5f;
        heavenSpeed = 0.7f;
        await Awaitable.WaitForSecondsAsync(0.55f, token);
    }

    void Feather(Vector2 at, Vector2 vel)
    {
        float size = Random.Range(0.34f, 0.58f);
        Mote m = AddMote(MagicSprites.Feather, FrontOrder - 10, at, vel, new Vector2(size, size), Random.Range(1.5f, 2.4f), new Color(1f, 1f, 1f, 0.95f));
        m.Angle = Random.value * 360f;
        m.Spin = Random.Range(-70f, 70f);
        m.Sway = Random.Range(0.15f, 0.35f);
    }

    void Sparkle(Vector2 at, Vector2 vel)
    {
        float size = Random.Range(0.12f, 0.3f);
        AddMote(MagicSprites.Glow, FrontOrder - 10, at, vel, new Vector2(size, size), Random.Range(0.6f, 1.2f), Random.value < 0.5f ? Color.white : HeavenGold).Shrink = 0.7f;
    }

    void UpdateHeaven(float dt)
    {
        if (beamBack == null) return;
        heaven = Mathf.MoveTowards(heaven, heavenTo, dt * heavenSpeed);
        float open = Mathf.SmoothStep(0f, 1f, heaven), a = open * fade;
        float shimmer = 0.94f + 0.06f * Mathf.Sin(Time.time * 5.1f);
        PlaceBeam(beamBack, 7.2f * (0.25f + 0.75f * open), HeavenGold, 0.55f * a * shimmer);
        PlaceBeam(beamCore, 4.6f * (0.12f + 0.88f * open), Color.white, 0.9f * a);
        PlaceBeam(beamFront, 4.2f * (0.12f + 0.88f * open), Color.white, (0.12f + 0.38f * heavenWhite) * a);
        heavenPool.transform.localPosition = new Vector3(heavenCenter.x, heavenCenter.y - 1.2f, -0.025f);
        heavenPool.transform.localScale = new Vector3(9f * open, 4.6f * open, 1f);
        heavenPool.color = new Color(1f, 0.97f, 0.86f, 0.75f * a);
        for (int i = 0; i < heavenRays.Count; i++)
        {
            float deg = (i - (heavenRays.Count - 1) * 0.5f) * 13f + 3f * Mathf.Sin(Time.time * 0.6f + i * 1.7f);
            Transform t = heavenRays[i].transform;
            t.localPosition = new Vector3(heavenCenter.x + deg * 0.02f, ScreenHalfH + 1f, -0.022f);
            t.localRotation = Quaternion.Euler(0f, 0f, deg);
            t.localScale = new Vector3(i % 2 == 0 ? 1.7f : 2.6f, 13f, 1f);
            heavenRays[i].color = new Color(HeavenGold.r, HeavenGold.g, HeavenGold.b, (0.30f + 0.12f * Mathf.Sin(Time.time * 1.9f + i * 2.3f)) * a);
        }

        if (fadeTo <= 0f) return;
        featherDue += dt * 13f * heaven;
        while (featherDue >= 1f)
        {
            featherDue -= 1f;
            Feather(new Vector2(heavenCenter.x + Random.Range(-4.6f, 4.6f), Random.Range(2f, ScreenHalfH + 0.3f)), new Vector2(Random.Range(-0.2f, 0.2f), Random.Range(-1.5f, -0.8f)));
        }
        sparkleDue += dt * 34f * heaven;
        while (sparkleDue >= 1f)
        {
            sparkleDue -= 1f;
            Sparkle(heavenCenter + new Vector2(Random.Range(-2.3f, 2.3f), Random.Range(-2f, 2.4f)), new Vector2(0f, Random.Range(-1.3f, -0.4f)));
        }
    }

    void PlaceBeam(SpriteRenderer sr, float width, Color color, float alpha)
    {
        float bottom = heavenCenter.y - 2.6f, top = ScreenHalfH + 0.6f;
        sr.transform.localPosition = new Vector3(heavenCenter.x, (top + bottom) * 0.5f, -0.024f);
        sr.transform.localScale = new Vector3(width, top - bottom, 1f);
        color.a = alpha;
        sr.color = color;
    }

    // ボスの絵に重ねる絵 sr を、今のボスの位置・大きさに合わせる（ボスの絵を置いたあと。LateUpdate から）
    void FollowBody(SpriteRenderer sr)
    {
        SpriteRenderer body = bossView != null ? bossView.IntroBody : null;
        sr.enabled = body != null;
        if (body == null) return;
        sr.sprite = body.sprite;
        sr.transform.SetPositionAndRotation(body.transform.position, body.transform.rotation);
        Vector3 s = body.transform.lossyScale, p = transform.lossyScale;
        sr.transform.localScale = new Vector3(s.x / p.x, s.y / p.y, 1f);
    }

    void LateUpdateFortress()
    {
        if (whiteBody != null)
        {
            FollowBody(whiteBody);
            whiteBody.color = new Color(1f, 1f, 0.97f, heavenWhite * fade);
        }
        if (bitBody != null) FollowBody(bitBody);
    }
}

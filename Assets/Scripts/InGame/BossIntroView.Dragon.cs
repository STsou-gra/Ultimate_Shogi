using System.Collections.Generic;
using System.Threading;
using UnityEngine;

// 飛竜だけの登場演出（BossIntroView の続き。partial）。
//  1. 空のマスの奥の小さな点から、炎をまとって、ほぼまっすぐ（ほんの少しだけ曲がって）すごい勢いで突っ込んできて、画面の手前を飛び抜ける
//  2. 上からゆっくり降りてきて、定位置に着く
//  3. 身を引いて炎を吸い込み、咆哮：衝撃の輪と炎の輪を何度もまき散らす（このあと名前の帯）
//  ・炎の色は難易度で変わる（NORMAL：赤・HARD：青・EX-HARD：黄緑）。難易度が上がるほど、炎の量・衝撃の数と強さ・揺れが増える（FlameRate・DragonRoar）
//  ・EX-HARD：空のマスにも黒雲をかけ（マスの夜の空は SkyView）、飛んでいる体から電流が散る（盤の外の黒雲・落雷・差し込む光・盤の上の電流は BossIntroView.cs）
// 飛んでくる間は、絵だけを別に描く（本物のボスの絵は、降りてくるところから。BossView.SetIntroDrop）
public partial class BossIntroView
{
    private bool IsDragon => def.GroupId == BossDefs.Hiryu.Id;

    private const int FlyOrder = 130;           // 飛んでいる飛竜（駒の上・手前を走る黒雲の下）
    private const float DragonBodyScale = 2f;   // 絵の倍率（BossView.BossPieceScale と同じ。飛ぶ大きさ 1 で、盤の上のボスと同じ大きさ）
    private const float DescendFrom = 0.52f;    // 降り始めの高さ（SetIntroDrop の値。画面の上の外）
    private const float DragonDescendSec = 1.35f;
    private const float InhaleSec = 0.45f;

    // 飛ぶ道筋（秒・x・y・大きさ）。間はなめらかにつなぐ。奥では小さく、近づくほど一気に大きくなる。
    // x を少しだけ振って、ほんの少し曲がる軌道にする（最後は体が画面の下へ抜けきる所まで）
    private static readonly Vector4[] Flight =
    {
        new Vector4(0.00f,  0.9f,   2.7f, 0.035f),
        new Vector4(0.35f,  0.6f,   2.6f, 0.06f),
        new Vector4(0.65f,  0.1f,   2.4f, 0.12f),
        new Vector4(0.90f, -0.4f,   2.0f, 0.27f),
        new Vector4(1.08f, -0.6f,   1.3f, 0.58f),
        new Vector4(1.22f, -0.4f,   0.0f, 1.20f),
        new Vector4(1.34f,  0.1f,  -2.8f, 2.30f),
        new Vector4(1.45f,  0.7f,  -8.5f, 3.90f),
        new Vector4(1.54f,  1.2f, -16.0f, 5.50f),
    };
    private const float RushAt = 0.8f;          // 一気に加速し始める（周りの空気が後ろへ流れ、揺れが強くなる）
    private const float PassAt = 1.33f;         // 画面の手前を飛び抜ける
    private static float FlightSec => Flight[Flight.Length - 1].x;

    private struct DragonPose
    {
        public Vector2 Pos;
        public float Scale, Deg, Bank;          // Deg：頭の向き（度。0 = 右）・Bank：曲がるときの体の傾き（0〜1）
    }

    private enum DragonState { None, Fly, Body } // Body：本物のボスの絵に炎を合わせる
    private DragonState dragonState;
    private DragonPose dragon;                  // 今の体の位置（炎を出す所）
    private Vector2 dragonLast;                 // 前に炎を出した位置
    private float dragonClock;                  // 飛び始めてからの秒
    private float dragonPower, dragonPowerTo;   // まとっている炎の勢い（0〜1）
    private float dragonDue, rushDue, dragonSparkIn;
    private Transform dragonRoot;
    private SpriteRenderer dragonBody, dragonFlame, dragonInner, dragonGlow, skyShade; // Flame：外の炎・Inner：明るい芯の炎
    private Material flameInnerMaterial;
    private readonly List<SpriteRenderer> dragonGhosts = new List<SpriteRenderer>();

    private Color FireDeep => RuntimeUi.Hex(Ex ? 0x1f4a00u : level == KishiLevels.Hard ? 0x0a1f9cu : 0x8a0c04u);
    private Color FireMid => RuntimeUi.Hex(Ex ? 0x8df000u : level == KishiLevels.Hard ? 0x1f86ffu : 0xff3a12u);
    private Color FireCore => RuntimeUi.Hex(Ex ? 0xf3ffb4u : level == KishiLevels.Hard ? 0xd2f6ffu : 0xffdc72u);
    private float FlameRate => Ex ? 1.8f : level == KishiLevels.Hard ? 1.35f : 1f;
    // 名前の帯の色（EX-HARD は、ほかのボスと同じ BoltColor）
    private Color DragonAccent => level == KishiLevels.Hard ? RuntimeUi.Hex(0x6cc6ff) : RuntimeUi.Hex(0xff8656);

    // ------------------------------------------------------------
    //  作る
    // ------------------------------------------------------------

    void BuildDragon()
    {
        dragonRoot = new GameObject("Dragon").transform;
        dragonRoot.SetParent(transform, false);
        Sprite sprite = MagicSprites.BossSprite(def.Id);
        for (int i = 0; i < 4; i++) dragonGhosts.Add(NewSprite("DragonGhost", sprite, FlyOrder - 3));
        dragonBody = NewSprite("DragonBody", sprite, FlyOrder);
        dragonGlow = NewSprite("DragonGlow", MagicSprites.SoftGlow, FlyOrder - 5);
        dragonGlow.transform.SetParent(dragonRoot, false);
        Shader shader = Resources.Load<Shader>("Shaders/DarkFlame");
        if (shader != null && shader.isSupported)
        {
            flameMaterial = NewFire(shader, FireDeep, FireMid, FireCore);
            flameInnerMaterial = NewFire(shader, FireMid, Color.Lerp(FireMid, FireCore, 0.6f), FireCore);
            dragonFlame = NewFireSheet("DragonFlame", flameMaterial);
            dragonInner = NewFireSheet("DragonFlameInner", flameInnerMaterial);
        }
        else Debug.LogWarning("炎のシェーダー（Resources/Shaders/DarkFlame）が使えないので、飛竜の炎は粒だけで描きます");
        SetDragon(DragonState.None);
    }

    static Material NewFire(Shader shader, Color deep, Color mid, Color core)
    {
        Material m = new Material(shader);
        m.SetColor("_Deep", deep);
        m.SetColor("_Mid", mid);
        m.SetColor("_Core", core);
        return m;
    }

    SpriteRenderer NewFireSheet(string name, Material material)
    {
        SpriteRenderer sr = NewSprite(name, MagicSprites.Square, FlyOrder - 2);
        sr.transform.SetParent(dragonRoot, false);
        sr.sharedMaterial = material;
        return sr;
    }

    // EX-HARD：空のマス（夜の悪天候。SkyView）をさらに暗くして、黒雲を重ねる（演出が終わると、雲が引く）
    void BuildDarkSky()
    {
        float bottom = GameHelper.CalcPanelLocation(def.SkyFromX, 0).y - 0.5f, height = BoardHalf - bottom;
        skyShade = NewSprite("DarkSky", MagicSprites.Square, StormOrder - 1);
        skyShade.transform.localPosition = new Vector3(0f, bottom + height * 0.5f, -0.02f);
        skyShade.transform.localScale = new Vector3(BoardHalf * 2f, height, 1f);
        skyShade.color = Color.clear;
        for (int i = 0; i < 26; i++)
        {
            Cloud c = NewCloud(StormOrder, Random.Range(2.4f, 3.8f));
            c.Pos = new Vector2(Random.Range(-BoardHalf, BoardHalf), Random.Range(bottom + 0.9f, BoardHalf));
            c.Speed = Random.Range(0.15f, 0.5f) * (i % 2 == 0 ? 1f : -1f);
            c.Alpha = Random.Range(0.35f, 0.7f);
            c.Shade = Random.Range(0.06f, 0.26f);
        }
    }

    void SetDragon(DragonState state)
    {
        dragonState = state;
        bool fly = state == DragonState.Fly;
        dragonBody.enabled = fly;
        foreach (SpriteRenderer g in dragonGhosts) g.enabled = fly;
        dragonRoot.gameObject.SetActive(state != DragonState.None);
        if (dragonFlame != null) dragonFlame.sortingOrder = dragonInner.sortingOrder = fly ? FlyOrder - 2 : BoltOrder; // 芯は少し手前（z）に置く
        dragonGlow.sortingOrder = fly ? FlyOrder - 5 : StormOrder;
    }

    // ------------------------------------------------------------
    //  流れ
    // ------------------------------------------------------------

    async Awaitable<Vector2> DragonEntrance(CancellationToken token)
    {
        Vector2 center = CenterOf(gameSystem.Boss);
        if (bossView == null) return center;

        // 空の奥から飛び出し、まっすぐ突っ込んできて、飛び抜ける
        BurstFromSky(Flight[0]);
        dragonPower = dragonPowerTo = 1f;
        dragonClock = 0f;
        dragon = PoseAt(0f);
        dragonLast = dragon.Pos;
        SetDragon(DragonState.Fly);
        fx.Shake(3f * FlameRate, RushAt);
        fx.After(RushAt, () => fx.Shake(9f * FlameRate, PassAt - RushAt + 0.1f));
        fx.After(PassAt, PassBy);
        while (dragonClock < FlightSec) await Awaitable.NextFrameAsync(token);
        SetDragon(DragonState.None);
        await Awaitable.WaitForSecondsAsync(0.45f, token);

        // 上からゆっくり降りてくる
        bossView.SetIntroDrop(DescendFrom);
        dragonPower = dragonPowerTo = 0.85f;
        SetDragon(DragonState.Body);
        for (float t = 0f; t < DragonDescendSec; t += Time.deltaTime)
        {
            float k = t / DragonDescendSec;
            float flap = 0.012f * Mathf.Sin(t * 9f) * (1f - k); // 羽ばたくたびに、少し浮く
            bossView.SetIntroDrop(DescendFrom * Mathf.Pow(1f - k, 2.2f) + Mathf.Max(0f, flap));
            await Awaitable.NextFrameAsync(token);
        }
        bossView.SetIntroDrop(0f);
        Ring(center, Color.white, 4.5f, 0.7f); // 静かに着く：風だけが広がる
        Streaks(center, 1.5f, 12, 2.6f, FireCore);
        await Awaitable.WaitForSecondsAsync(0.15f, token);

        // 身を引いて、炎を吸い込む
        dragonPowerTo = 1f;
        for (float t = 0f; t < InhaleSec; t += Time.deltaTime)
        {
            bossView.SetIntroWalk(0.32f * Mathf.SmoothStep(0f, 1f, t / InhaleSec));
            Inhale(center + new Vector2(0f, -0.4f));
            await Awaitable.NextFrameAsync(token);
        }
        bossView.SetIntroWalk(0f);
        return center;
    }

    // 空の奥から飛び出した：雲がちぎれて広がり、奥が炎の色に光る
    void BurstFromSky(Vector4 at)
    {
        Vector2 p = new Vector2(at.y, at.z);
        for (int i = 0; i < 14; i++)
        {
            float a = (i + Random.value) / 14f * Mathf.PI * 2f;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.7f);
            float size = Random.Range(0.8f, 1.5f);
            Color c = Ex ? new Color(0.16f, 0.15f, 0.17f, 0.8f) : new Color(1f, 1f, 1f, 0.7f);
            AddMote(MagicSprites.StormCloud, StormOrder, p + d * 0.3f, d * Random.Range(0.7f, 1.7f), new Vector2(size, size * 0.7f), Random.Range(0.8f, 1.3f), c).Shrink = -0.6f;
        }
        AddMote(MagicSprites.SoftGlow, BoltOrder, p, Vector2.zero, new Vector2(3.4f, 2.8f), 0.9f, FireMid).To = FireDeep;
        AddMote(MagicSprites.SoftGlow, BoltOrder, p, Vector2.zero, new Vector2(1.4f, 1.2f), 0.6f, FireCore);
        Ring(p, FireCore, 2.2f, 0.6f);
    }

    // 画面の手前を飛び抜けた：熱風と炎が、飛んできた奥から手前へ吹き抜ける
    void PassBy()
    {
        Vector2 far = new Vector2(Flight[0].y, Flight[0].z);
        fx.Shake(Ex ? 34f : level == KishiLevels.Hard ? 26f : 20f, 0.65f);
        fx.Flash(FireMid, Ex ? 0.34f : 0.26f, 0.4f);
        Ring(dragon.Pos, FireCore, 9f, 0.45f);
        Ring(dragon.Pos, Color.white, 13f, 0.55f);
        FlameBurst(FlyOrder - 4, dragon.Pos, 1.8f, Mathf.RoundToInt(18 * FlameRate), 12f, 0f, 360f);
        for (int i = 0; i < Mathf.RoundToInt(26 * FlameRate); i++) RushWind(far, 1.6f);
        if (!Ex) return;
        lightning = 1f;
        BackgroundStrike();
        BackgroundStrike();
        for (int i = 0; i < 6; i++) DragonSpark(1.6f);
    }

    // 飛んでくる奥の点 far から、画面の外へ放射状に流れる風の筋を 1 本
    void RushWind(Vector2 far, float speed)
    {
        float a = Random.value * Mathf.PI * 2f;
        Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        Mote m = AddMote(MagicSprites.Glow, FrontOrder - 8, far + d * Random.Range(2.2f, 5f), d * (Random.Range(14f, 24f) * speed), new Vector2(Random.Range(1.4f, 3.2f), 0.06f),
            Random.Range(0.2f, 0.36f), Random.value < 0.55f ? new Color(1f, 1f, 1f, 0.8f) : FireCore);
        m.Angle = a * Mathf.Rad2Deg;
        m.Shrink = -0.8f; // 近づくほど長く、太く
    }

    // ------------------------------------------------------------
    //  咆哮（難易度が上がるほど、衝撃の数・大きさ・揺れが増える）
    // ------------------------------------------------------------

    async Awaitable DragonRoar(Vector2 center, CancellationToken token)
    {
        bool hard = level >= KishiLevels.Hard;
        int waves = Ex ? 10 : hard ? 7 : 5;
        const float gap = 0.12f;
        float radius = Ex ? 13f : hard ? 10.5f : 8.5f;
        bossView.RoarIntro(waves * gap + 0.25f);
        fx.Flash(FireCore, Ex ? 0.5f : hard ? 0.42f : 0.34f, 0.35f);
        fx.Shake(Ex ? 36f : hard ? 26f : 18f, waves * gap + 0.4f);
        if (Ex) LandingStrikes(center, 1.5f);
        for (int i = 0; i < waves; i++)
        {
            int n = i;
            fx.After(i * gap, () =>
            {
                Color c = n % 2 == 0 ? Color.white : n % 4 == 1 ? FireMid : FireCore;
                Ring(center, c, radius, 0.6f);
                if (Ex) Ring(center, n % 2 == 0 ? BoltColor : DoomLight, radius * 0.7f, 0.5f);
                Streaks(center, 1.4f, Ex ? 24 : hard ? 18 : 13, 7.5f, n % 2 == 0 ? Color.white : FireCore);
                if (n % 2 == 0) FlameBurst(BoltOrder, center, 1.4f, Mathf.RoundToInt(20 * FlameRate), Ex ? 11f : hard ? 9.5f : 8f, 0f, 360f);
                if (!Ex) return;
                for (int k = 0; k < 3; k++) FieldSpark();
                if (n % 2 != 0) return;
                lightning = Mathf.Max(lightning, 0.85f);
                BackgroundStrike();
            });
        }
        await Awaitable.WaitForSecondsAsync(waves * gap + 0.1f, token);
        dragonPowerTo = 0.4f;
    }

    // at から、向き from 度から sweep 度の範囲へ、炎のかたまりをはじけさせる。order は炎の描画順（咆哮では、飛竜が隠れないように体の後ろ）
    void FlameBurst(int order, Vector2 at, float half, int count, float speed, float from, float sweep)
    {
        for (int i = 0; i < count; i++)
        {
            float deg = from + (i + Random.value) / count * sweep;
            Vector2 d = new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
            Puff(order, at + d * half, d * (speed * Random.Range(0.3f, 0.75f)), Random.Range(1.1f, 2.1f), Random.Range(0.4f, 0.7f), i % 3 == 0);
            float size = Random.Range(0.9f, 2f);
            Mote m = AddMote(MagicSprites.Tail, FrontOrder - 20, at + d * (half + size * 0.5f), d * (speed * Random.Range(0.8f, 1.4f)), new Vector2(size, size * 0.13f), Random.Range(0.3f, 0.55f), FireCore);
            m.To = FireMid;
            m.Angle = deg; // 尾を引いて飛ぶ火花
            m.Shrink = 0.6f;
        }
    }

    // もやっとした炎のかたまり（明るい色で現れ、膨らみながら暗い色になって消える）
    void Puff(int order, Vector2 at, Vector2 vel, float size, float life, bool dark)
    {
        Color c = dark ? FireMid : Color.Lerp(FireMid, FireCore, 0.65f);
        c.a = 0.85f;
        Mote m = AddMote(MagicSprites.StormCloud, order, at, vel, new Vector2(size, size), life, c);
        m.To = dark ? FireDeep : FireMid;
        m.Angle = Random.value * 360f;
        m.Spin = Random.Range(-120f, 120f);
        m.Shrink = -0.45f;
    }

    // 周りの炎の粒が、口もとへ吸い込まれる（毎フレーム）
    void Inhale(Vector2 mouth)
    {
        dragonDue += Time.deltaTime * 70f * FlameRate;
        while (dragonDue >= 1f)
        {
            dragonDue -= 1f;
            float a = Random.value * Mathf.PI * 2f, far = Random.Range(2.4f, 4.2f), life = Random.Range(0.22f, 0.36f);
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Mote m = AddMote(MagicSprites.Tail, FrontOrder - 20, mouth + d * far, -d * (far / life), new Vector2(Random.Range(0.8f, 1.4f), 0.14f), life, FireMid);
            m.To = FireCore;
            m.Angle = a * Mathf.Rad2Deg + 180f;
            m.Shrink = 0.7f;
        }
    }

    // ------------------------------------------------------------
    //  毎フレーム
    // ------------------------------------------------------------

    static Vector3 FlightPoint(int i) => new Vector3(Flight[i].y, Flight[i].z, Mathf.Log(Flight[i].w));

    static Vector3 FlightSlope(int i)
    {
        int a = Mathf.Max(0, i - 1), b = Mathf.Min(Flight.Length - 1, i + 1);
        return (FlightPoint(b) - FlightPoint(a)) / (Flight[b].x - Flight[a].x);
    }

    // 飛び始めて t 秒の位置（x, y）と大きさの対数（z）
    static Vector3 FlightAt(float t)
    {
        t = Mathf.Clamp(t, 0f, FlightSec);
        int i = 0;
        while (i < Flight.Length - 2 && t > Flight[i + 1].x) i++;
        float span = Flight[i + 1].x - Flight[i].x, k = (t - Flight[i].x) / span, k2 = k * k, k3 = k2 * k;
        return FlightPoint(i) * (2f * k3 - 3f * k2 + 1f) + FlightSlope(i) * (span * (k3 - 2f * k2 + k))
             + FlightPoint(i + 1) * (3f * k2 - 2f * k3) + FlightSlope(i + 1) * (span * (k3 - k2));
    }

    // 頭の向き：進む向きと、画面の手前（プレイヤー側 = 下）の間
    static float FlightHeading(float t)
    {
        Vector3 v = (FlightAt(t + 0.02f) - FlightAt(t - 0.02f)) / 0.04f;
        return Mathf.Atan2(v.y - 6f, v.x) * Mathf.Rad2Deg;
    }

    static DragonPose PoseAt(float t)
    {
        Vector3 p = FlightAt(t);
        float turn = Mathf.Abs(Mathf.DeltaAngle(FlightHeading(t - 0.05f), FlightHeading(t + 0.05f))) / 0.1f;
        return new DragonPose { Pos = p, Scale = Mathf.Exp(p.z), Deg = FlightHeading(t), Bank = Mathf.Clamp01(turn / 700f) };
    }

    void UpdateDragon(float dt)
    {
        if (!IsDragon || dragonRoot == null) return;
        if (skyShade != null)
        {
            Color c = Color.Lerp(StormBack, BoltColor, 0.12f * lightning);
            c.a = 0.35f * fade;
            skyShade.color = c;
        }
        dragonPower = Mathf.MoveTowards(dragonPower, dragonPowerTo, dt * 2.2f);
        if (dragonState != DragonState.Fly) return;
        dragonClock += dt;
        dragon = PoseAt(dragonClock);
        PlaceFlying(dragonBody, dragon, Mathf.Clamp01(dragonClock * 6f));
        for (int i = 0; i < dragonGhosts.Count; i++)
        {
            // 残像：近づいて速くなるほど、はっきり見える
            float at = dragonClock - 0.022f * (i + 1);
            float a = at > 0f ? 0.3f * (1f - i / (float)dragonGhosts.Count) * Mathf.Clamp01((dragon.Scale - 0.3f) * 2f) : 0f;
            PlaceFlying(dragonGhosts[i], PoseAt(at), a);
            Color g = FireMid;
            g.a = a * fade;
            dragonGhosts[i].color = g;
        }
        if (dragonClock > RushAt)
        {
            // 加速：奥から手前へ、空気の筋が流れる（速くなるほど増える）
            rushDue += dt * 60f * FlameRate * Mathf.Clamp01((dragonClock - RushAt) / (PassAt - RushAt));
            for (; rushDue >= 1f; rushDue -= 1f) RushWind(new Vector2(Flight[0].y, Flight[0].z), 1f);
        }
        if (!Ex) return;
        dragonSparkIn -= dt;
        if (dragonSparkIn > 0f) return;
        dragonSparkIn = Random.Range(0.05f, 0.12f);
        DragonSpark(1.6f);
    }

    void PlaceFlying(SpriteRenderer sr, DragonPose p, float alpha)
    {
        float flap = 1f + 0.05f * Mathf.Sin(dragonClock * 26f);
        Transform t = sr.transform;
        t.localPosition = new Vector3(p.Pos.x, p.Pos.y, -0.08f);
        t.localRotation = Quaternion.Euler(0f, 0f, p.Deg - 90f);
        t.localScale = new Vector3(DragonBodyScale * p.Scale * flap * (1f - 0.38f * p.Bank), DragonBodyScale * p.Scale, 1f);
        // 遠くでは、炎に照らされた影。近づくと、姿がはっきり見える
        Color c = Color.Lerp(Color.Lerp(FireDeep, Color.black, 0.4f), Color.white, Mathf.Clamp01((p.Scale - 0.08f) * 3.2f));
        c.a = alpha * fade;
        sr.color = c;
    }

    // EX-HARD：飛んでいる体から散る電流
    void DragonSpark(float reach)
    {
        float a = Random.value * Mathf.PI * 2f, s = Mathf.Max(0.25f, dragon.Scale);
        Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        AddBolt(dragon.Pos + d * (1.1f * s), dragon.Pos + d * ((1.1f + reach * Random.Range(0.6f, 1.2f)) * s), Random.Range(0.14f, 0.28f), 0.055f * s, 0.2f * s, FlyOrder + 1);
    }

    // 体の絵が置かれたあと：まとっている炎を合わせて、火の粉を後ろへ残す
    void LateUpdateDragon()
    {
        if (!IsDragon || dragonRoot == null || dragonState == DragonState.None) return;
        float dt = Time.deltaTime;
        if (dragonState == DragonState.Body)
        {
            SpriteRenderer body = bossView != null ? bossView.IntroBody : null;
            if (body != null)
            {
                Vector3 p = transform.InverseTransformPoint(body.transform.position);
                dragon = new DragonPose { Pos = p, Scale = body.transform.lossyScale.x / transform.lossyScale.x / DragonBodyScale, Deg = -90f };
            }
        }
        bool fly = dragonState == DragonState.Fly;
        Vector2 head = new Vector2(Mathf.Cos(dragon.Deg * Mathf.Deg2Rad), Mathf.Sin(dragon.Deg * Mathf.Deg2Rad));
        float s = dragon.Scale, power = Mathf.SmoothStep(0f, 1f, dragonPower);
        dragonRoot.localPosition = new Vector3(dragon.Pos.x, dragon.Pos.y, -0.03f);
        dragonRoot.localRotation = Quaternion.Euler(0f, 0f, dragon.Deg + 90f); // 頭の反対側が上（炎は後ろへ流れる）
        dragonRoot.localScale = Vector3.one * s;
        if (dragonFlame != null)
        {
            float length = fly ? 7.4f : 5.6f;
            flameMaterial.SetFloat(PowerId, power);
            flameMaterial.SetFloat(ClockId, Time.time * (fly ? 1.6f : 1f));
            dragonFlame.transform.localPosition = new Vector3(0f, length * 0.5f - 1.95f, 0f);
            dragonFlame.transform.localScale = new Vector3(5.4f, length, 1f);
            dragonFlame.color = new Color(1f, 1f, 1f, fade);
            float inner = length * 0.66f;
            flameInnerMaterial.SetFloat(PowerId, power);
            flameInnerMaterial.SetFloat(ClockId, Time.time * (fly ? 1.9f : 1.2f) + 7f);
            dragonInner.transform.localPosition = new Vector3(0f, inner * 0.5f - 1.72f, -0.005f);
            dragonInner.transform.localScale = new Vector3(-4.1f, inner, 1f); // 左右を返して、外の炎と違う形にする
            dragonInner.color = new Color(1f, 1f, 1f, 0.9f * fade);
        }
        float flicker = 0.85f + 0.15f * Mathf.Sin(Time.time * 19f) * Mathf.Sin(Time.time * 7.7f);
        dragonGlow.transform.localScale = new Vector3(7.5f, 7.5f, 1f);
        dragonGlow.color = new Color(FireMid.r, FireMid.g, FireMid.b, 0.5f * power * flicker * fade);

        if (fadeTo > 0f)
        {
            dragonDue += dt * (fly ? 85f : 42f) * FlameRate * power;
            Vector2 move = dragon.Pos - dragonLast;
            Vector2 side = new Vector2(-head.y, head.x);
            while (dragonDue >= 1f)
            {
                dragonDue -= 1f;
                Vector2 at = dragonLast + move * Random.value + (side * Random.Range(-1.5f, 1.5f) - head * Random.Range(-0.6f, 1.6f)) * s;
                Vector2 vel = (-head * Random.Range(1.2f, 3.2f) + side * Random.Range(-0.7f, 0.7f)) * Mathf.Max(0.35f, s);
                if (Random.value < 0.45f)
                {
                    Puff(fly ? FlyOrder - 4 : StormOrder, at, vel * 0.7f, Random.Range(0.8f, 1.5f) * s, Random.Range(0.35f, 0.65f), Random.value < 0.4f);
                    continue;
                }
                // 火の粉
                bool front = Random.value < 0.3f;
                float size = Random.Range(0.1f, 0.26f) * Mathf.Max(0.4f, s);
                Mote m = AddMote(MagicSprites.Glow, fly ? (front ? FlyOrder + 1 : FlyOrder - 1) : (front ? FrontOrder - 20 : BoltOrder), at, vel * 1.3f,
                    new Vector2(size, size), Random.Range(0.5f, 1f), FireCore);
                m.To = FireMid;
                m.Sway = Random.Range(0.03f, 0.12f);
                m.Shrink = 0.6f;
            }
        }
        dragonLast = dragon.Pos;
    }
}

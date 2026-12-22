using System.Collections.Generic;
using UnityEngine;

// 討伐任務のボスの体の動きと、攻撃ごとの演出（BossView の続き。partial）。小爆発・砂ぼこりなどの部品は Effect/BossAttackFx.cs。
//  ・跳躍（大魔王）：予告の終わりに身を沈め、着地の JumpAirSec 秒前に跳び上がり、着地点の上へ飛んで、着地と同時に踏みつける
//  ・1 歩（大魔王の進撃・赤鬼王の暴れ回り）：動く少し前に足を上げて乗り出し、踏み下ろした瞬間に小爆発・砂ぼこり・地割れ
//  ・武器の攻撃（薙ぎ払い・ぶっ叩き・回転薙ぎ払い・大剣斬り・斬り払い）：当たる前に武器を大きく振りかぶり、当たった瞬間に範囲を振り抜く（光の軌跡）。
//    武器が通ったマスから順に小爆発
//  ・弓：矢が飛んで刺さる ／ 小赤鬼号令・出陣命令：地面を突き破る ／ 守備：大剣を突き立てた衝撃
// 当たる前の動きは、毎フレーム BossState（予告の残り時間）から決める（一時停止・時間停止では空中で止まり、棋譜の早送りでは速くなる）。
// 当たったあとの動きだけ BossEventRaised で始める。見た目だけで、当たり判定・ボスのいるマスは変えない（跳んでいる間も、着地までは元のマスにいる）
public partial class BossView
{
    private const float JumpAirSec = 0.9f;      // 跳躍：着地の何秒前に跳び上がるか
    private const float JumpCrouchSec = 0.5f;   // 跳び上がる前に身を沈める秒
    private const float StepLiftSec = 0.35f;    // 1 歩：動く何秒前から足を上げるか
    private const float StepLift = 0.3f;        // 1 歩で浮く高さ（跳躍の頂点 = 1）
    private const float StompSec = 0.09f;       // 1 歩：踏み下ろす秒
    private const float SquashSec = 0.3f;       // 着地したあと、つぶれた体が戻る秒
    private const float WindUpSec = 0.55f;      // 武器：当たる何秒前から振りかぶるか
    private const float WeaponHoldSec = 0.1f;   // 武器：振り抜いたまま止まる秒
    private const float WeaponRecoverSec = 0.3f;// 武器：元の構えに戻る秒
    private const float WeaponGrip = 0.5f;      // 武器：ボスの中心から持ち手までの距離
    private const float WeaponRestScale = 1.25f;
    private const int AirOrder = 120;           // 跳んでいる間・武器を振る間の描画順（盤上の駒・移動中の駒より手前。光の粒（200）より奥）

    private BossAttackFx attackFx;
    private SpriteRenderer shadowSr;            // 浮いている間の影
    private SpriteRenderer trailSr, trailCoreSr;// 武器の軌跡（外側の色・白い芯）

    private float bossLift;                     // 浮いている高さ（0 = 地面・1 = 跳躍の頂点）
    private float squash;                       // 身を沈める・つぶれる度合い（0〜1）
    private float squashTime;
    private bool airborne;                      // 跳躍で跳んでいる途中か
    private float stompTime = -1f;              // 踏み下ろし始めてからの秒（< 0 なら踏み下ろしていない）
    private Vector3 stompFrom;
    private float stompFromLift;
    private Color stompColor;

    // 武器の振り。角度は盤のローカル座標（度）
    private struct WeaponStrike
    {
        public float From, To;    // 振り始め・振り終わり
        public float Length;      // 武器の長さ
        public float Dur;         // 振る秒
        public bool Slam;         // 上から叩きつける（範囲がまっすぐ）
    }
    private WeaponStrike strike;
    private float strikeTime = -1f;             // 振り始めてからの秒（< 0 なら振っていない）
    private Color strikeColor = Color.white;

    void BuildMotion()
    {
        attackFx = root.gameObject.AddComponent<BossAttackFx>();
        attackFx.Init(layer, baseOrder + 2);
        shadowSr = NewSprite("Shadow", MagicSprites.Glow, baseOrder + 4);
        shadowSr.gameObject.SetActive(false);
        trailSr = NewSprite("WeaponTrail", MagicSprites.SlashArc, AirOrder - 2);
        trailSr.gameObject.SetActive(false);
        trailCoreSr = NewSprite("WeaponTrailCore", MagicSprites.SlashArc, AirOrder - 1);
        trailCoreSr.gameObject.SetActive(false);
    }

    static float EaseOut(float t) => 1f - (1f - t) * (1f - t);
    static float Smooth(float t) => t * t * (3f - 2f * t);
    static Vector2 AngleDir(float deg) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
    static Vector2 LocalOf(MatchSquare c) => GameHelper.CalcPanelLocation(c.x, c.y);
    static float HalfOf(BossState b) => Mathf.Max(b.w, b.h) * 0.5f;

    static Color AttackColor(string attack)
    {
        BossAttackDef atk = BossAttacks.ById(attack);
        return atk != null ? RuntimeUi.Hex(atk.Color) : RuntimeUi.Hex(0xff5252);
    }

    // ------------------------------------------------------------
    //  体の動き（毎フレーム）
    // ------------------------------------------------------------

    // ボスの地面の位置（bossPos）・高さ（bossLift）・つぶれ（squash）を決める
    void UpdateMotion(BossState b, BossAiState ai, float dt)
    {
        Vector3 target = CenterOf(b, b.x, b.y);
        if (!bossPlaced)
        {
            bossPos = target;
            bossPlaced = true;
        }
        bool alive = b.hp > 0 && !b.dormant;
        squashTime = Mathf.Max(0f, squashTime - Time.deltaTime);
        squash = squashTime > 0f ? squashTime / SquashSec : 0f;

        // 踏み下ろしている途中
        if (stompTime >= 0f)
        {
            stompTime += Time.deltaTime;
            float t = Mathf.Clamp01(stompTime / StompSec);
            bossPos = Vector3.Lerp(stompFrom, target, t);
            bossLift = Mathf.Lerp(stompFromLift, 0f, t * t);
            if (t < 1f) return;
            stompTime = -1f;
            squashTime = SquashSec * 0.6f;
            if (alive) attackFx.Footfall(target, HalfOf(b), stompColor);
            return;
        }

        if (alive && ai.hasNext)
        {
            Vector3 next = CenterOf(b, ai.next.x, ai.next.y);
            bool jump = ai.phase == BossAiState.Telegraph && ai.attack == BossAttacks.MaouJump.Id;
            bool step = ai.phase == BossAiState.Acting || (ai.phase == BossAiState.Telegraph && ai.attack == BossAttacks.MaouStep.Id);
            float left = gameSystem.RealtimeSecUntil(ai.phase == BossAiState.Acting ? ai.nextAt : ai.until);
            if (jump && left <= JumpAirSec)
            {
                if (!airborne)
                {
                    airborne = true;
                    attackFx.Takeoff(target, HalfOf(b));
                }
                // 跳び上がる → 着地点の上へ飛ぶ → 真下へ落ちる
                float p = 1f - Mathf.Clamp01(left / JumpAirSec);
                bossPos = Vector3.Lerp(target, next, Smooth(Mathf.Clamp01(p / 0.75f)));
                float fall = Mathf.Clamp01((p - 0.78f) / 0.22f);
                bossLift = p < 0.4f ? EaseOut(p / 0.4f) : 1f - fall * fall;
                return;
            }
            if (jump && left <= JumpAirSec + JumpCrouchSec)
            {
                squash = Mathf.Max(squash, 1f - (left - JumpAirSec) / JumpCrouchSec);
                attackFx.Charge(target, HalfOf(b));
            }
            if (step && left <= StepLiftSec)
            {
                float k = 1f - Mathf.Clamp01(left / StepLiftSec);
                bossPos = Vector3.Lerp(target, next, 0.5f * Smooth(k));
                bossLift = StepLift * EaseOut(k);
                return;
            }
        }

        // ふだん：いるマスへ滑らかに寄せる（立てなくなって動かなかったときも、ここで元のマスへ戻る）
        airborne = false;
        bossLift = Mathf.MoveTowards(bossLift, 0f, dt * 5f);
        bossPos = Vector3.MoveTowards(bossPos, target, dt * 9f);
        if ((bossPos - target).sqrMagnitude > 16f) bossPos = target; // 局面の読み込みなどで大きく飛んだ
    }

    // 浮いているぶんの見た目のずれ（画面の上方向。盤のローカル座標）
    Vector3 LiftOffset()
    {
        if (bossLift <= 0f) return Vector3.zero;
        Camera cam = Camera.main;
        Vector3 up = root.InverseTransformDirection(cam != null ? cam.transform.up : Vector3.up);
        up.z = 0f;
        return up.normalized * (bossLift * 1.5f);
    }

    // 高さ・つぶれの大きさと描画順をボスの絵に付け、地面に影を出す
    void ApplyMotion(BossState b, float alpha)
    {
        bool up = bossLift > 0.02f;
        float s = 1f + 0.7f * bossLift;
        Vector3 scale = bossSr.transform.localScale;
        bossSr.transform.localScale = new Vector3(scale.x * s * (1f + 0.12f * squash), scale.y * s * (1f - 0.14f * squash), 1f);
        bossSr.sortingOrder = up ? AirOrder : 10;

        shadowSr.gameObject.SetActive(up && bossSr.enabled);
        if (!up) return;
        shadowSr.transform.localPosition = new Vector3(bossPos.x, bossPos.y, -0.03f);
        shadowSr.transform.localScale = new Vector3(b.w * 1.45f, b.h * 1.45f, 1f) * (1f - 0.35f * bossLift);
        shadowSr.color = new Color(0f, 0f, 0f, (0.75f - 0.25f * bossLift) * alpha);
    }

    // ------------------------------------------------------------
    //  武器（毎フレーム）
    // ------------------------------------------------------------

    // 範囲 cells を振り抜く武器の動きを決める（武器を振らない攻撃は false）
    static bool PlanStrike(BossState b, string attack, List<MatchSquare> cells, out WeaponStrike s)
    {
        s = default;
        if (cells == null || cells.Count == 0) return false;
        bool spin = attack == BossAttacks.Spin.Id;
        if (!spin && attack != BossAttacks.Sweep.Id && attack != BossAttacks.Smash.Id
            && attack != BossAttacks.Greatsword.Id && attack != BossAttacks.MaouSlash.Id) return false;

        Vector2 center = CenterOf(b, b.x, b.y);
        Vector2 sum = Vector2.zero;
        float far = 0f;
        foreach (MatchSquare c in cells)
        {
            Vector2 d = LocalOf(c) - center;
            sum += d;
            far = Mathf.Max(far, d.magnitude);
        }
        Vector2 dir = spin || sum.sqrMagnitude < 0.01f ? LocalDir(b.facingX, b.facingY) : sum;
        float mid = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        s.Length = far + 0.4f - WeaponGrip;
        if (spin)
        {
            s.From = mid - 30f;
            s.To = mid + 360f;
            s.Dur = 0.42f;
            return true;
        }
        float min = 0f, max = 0f;
        foreach (MatchSquare c in cells)
        {
            Vector2 d = LocalOf(c) - center;
            float a = Mathf.DeltaAngle(mid, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            min = Mathf.Min(min, a);
            max = Mathf.Max(max, a);
        }
        s.Slam = max - min < 5f;
        s.From = s.Slam ? mid - 55f : mid + Mathf.Min(min - 25f, -60f);
        s.To = s.Slam ? mid : mid + Mathf.Max(max + 25f, 60f);
        s.Dur = s.Slam ? 0.1f : 0.2f;
        return true;
    }

    // 武器を置く。restPos・restAngle はふだんの構え
    void UpdateWeapon(BossState b, BossAiState ai, bool alive, Vector3 body, Vector3 restPos, float restAngle, float alpha)
    {
        float big = 0f;      // 0 = ふだんの構え・1 = 大きく構えた・振っている
        float angle = restAngle;
        float raise = 0f;    // 叩きつける武器を持ち上げている度合い
        WeaponStrike s = strike;
        float trail = 0f;
        if (!alive) strikeTime = -1f;
        if (strikeTime >= 0f)
        {
            strikeTime += Time.deltaTime;
            float t = Mathf.Clamp01(strikeTime / s.Dur);
            float after = strikeTime - s.Dur;
            angle = Mathf.Lerp(s.From, s.To, s.Slam ? t * t : Smooth(t));
            raise = s.Slam ? 1f - t * t : 0f;
            big = 1f - Smooth(Mathf.Clamp01((after - WeaponHoldSec) / WeaponRecoverSec));
            if (!s.Slam) trail = Mathf.Min(1f, t * 3f) * (1f - Mathf.Clamp01(after / 0.25f));
            if (after >= WeaponHoldSec + WeaponRecoverSec) strikeTime = -1f;
        }
        else if (alive && ai.phase == BossAiState.Telegraph)
        {
            float left = gameSystem.RealtimeSecUntil(ai.until);
            if (left <= WindUpSec && PlanStrike(b, ai.attack, ai.cells, out s))
            {
                float k = 1f - Mathf.Clamp01(left / WindUpSec);
                big = EaseOut(k);
                angle = s.From;
                raise = s.Slam ? big : 0f;
            }
        }

        Vector3 grip = body + (Vector3)(AngleDir(angle) * WeaponGrip) + new Vector3(0f, 0f, -0.01f);
        float size = Mathf.Lerp(WeaponRestScale, s.Length * (1f + 0.25f * raise), big);
        clubSr.transform.localPosition = Vector3.Lerp(restPos, grip, big);
        clubSr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(restAngle, angle, big));
        clubSr.transform.localScale = new Vector3(size, size * Mathf.Lerp(1f, 0.85f, big), 1f);
        clubSr.sortingOrder = big > 0.02f || bossLift > 0.02f ? AirOrder + 1 : 11;
        clubSr.color = new Color(1f, 1f, 1f, alpha);

        bool showTrail = trail > 0.01f;
        trailSr.gameObject.SetActive(showTrail);
        trailCoreSr.gameObject.SetActive(showTrail);
        if (!showTrail) return;
        float reach = s.Length + WeaponGrip + 0.15f;
        PlaceTrail(trailSr, body, angle, reach, new Color(strikeColor.r, strikeColor.g, strikeColor.b, 0.85f * trail));
        PlaceTrail(trailCoreSr, body, angle, reach * 0.93f, new Color(1f, 1f, 1f, 0.6f * trail));
    }

    static void PlaceTrail(SpriteRenderer sr, Vector3 center, float angle, float reach, Color color)
    {
        sr.transform.localPosition = center + new Vector3(0f, 0f, -0.02f);
        sr.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
        sr.transform.localScale = new Vector3(reach, reach, 1f);
        sr.color = color;
    }

    // ------------------------------------------------------------
    //  攻撃が当たった瞬間（BossEventRaised）
    // ------------------------------------------------------------

    // ボスが動いた：跳躍は着地、それ以外は踏み下ろし始める（着いたら Footfall）
    void OnBossStep(BossState b, BossEvent e)
    {
        if (b == null) return;
        Color color = AttackColor(e.Attack);
        if (e.Attack == BossAttacks.MaouJump.Id)
        {
            bossPos = CenterOf(b, b.x, b.y);
            bossPlaced = true;
            bossLift = 0f;
            airborne = false;
            stompTime = -1f;
            squashTime = SquashSec;
            attackFx.Landing(bossPos, HalfOf(b), color);
            return;
        }
        // 前の 1 歩の途中（棋譜の早送りなど）なら、その場から続ける
        stompFrom = bossPlaced ? bossPos : CenterOf(b, b.x, b.y);
        stompFromLift = Mathf.Max(bossLift, 0.12f);
        stompColor = color;
        stompTime = 0f;
    }

    void OnBossAttack(BossState b, BossEvent e)
    {
        if (b == null) return;
        Color color = AttackColor(e.Attack);
        Vector2 center = CenterOf(b, b.x, b.y);
        if (PlanStrike(b, e.Attack, e.Cells, out WeaponStrike s))
        {
            strike = s;
            strikeTime = 0f;
            strikeColor = color;
            if (s.Slam) SlamFx(center, e.Cells, s, color);
            else SwingFx(b, center, e.Cells, s, color, e.Attack == BossAttacks.Spin.Id);
            return;
        }
        swingTime = 0.3f;
        if (e.Cells == null || e.Cells.Count == 0) return;
        if (e.Attack == BossAttacks.Bow.Id)
        {
            // 弓：矢が飛んで刺さる
            Vector2 to = LocalOf(e.Cells[0]);
            attackFx.Shockwave(center, color, 3f, 0.3f);
            attackFx.Arrow(center, to, color, () =>
            {
                attackFx.Blast(to, color, 1.3f);
                attackFx.Dust(to, 8, 0.6f);
                attackFx.Crack(to, 1.1f, 1.2f);
                attackFx.Shake(16f, 0.4f);
            });
            return;
        }
        // 小赤鬼号令：地面を踏み鳴らし、呼び出すマスが次々に噴き上がる
        StompGround(b, center);
        for (int i = 0; i < e.Cells.Count; i++)
        {
            Vector2 at = LocalOf(e.Cells[i]);
            attackFx.After(0.05f * i, () =>
            {
                attackFx.Blast(at, color, 1.1f, true);
                attackFx.Dust(at, 5, 0.6f);
            });
        }
    }

    // 振り抜く攻撃：武器が通ったマスから順に小爆発・砂ぼこり
    void SwingFx(BossState b, Vector2 center, List<MatchSquare> cells, WeaponStrike s, Color color, bool spin)
    {
        foreach (MatchSquare c in cells)
        {
            Vector2 at = LocalOf(c);
            Vector2 d = at - center;
            float turn = Mathf.Repeat(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - s.From, 360f); // 振り始めからの角度
            float delay = s.Dur * Mathf.Clamp01(turn / (s.To - s.From));
            attackFx.After(delay, () =>
            {
                attackFx.Blast(at, color, 0.9f, cells.Count > 5);
                attackFx.Dust(at, 3, 0.55f);
            });
        }
        attackFx.Shake(spin ? 24f : 20f, spin ? 0.7f : 0.45f);
        if (!spin) return;
        attackFx.DustRing(center, HalfOf(b), 16, 6f);
        attackFx.Shockwave(center, color, 9f, 0.5f);
        attackFx.After(s.Dur, () =>
        {
            attackFx.DustRing(center, HalfOf(b) + 0.8f, 20, 5f);
            attackFx.Shockwave(center, Color.white, 13f, 0.5f);
        });
    }

    // 叩きつける攻撃：当たった瞬間に閃光・地割れ、手前のマスから奥へ爆発が走る
    void SlamFx(Vector2 center, List<MatchSquare> cells, WeaponStrike s, Color color)
    {
        List<Vector2> line = new List<Vector2>();
        foreach (MatchSquare c in cells) line.Add(LocalOf(c));
        line.Sort((p, q) => (p - center).sqrMagnitude.CompareTo((q - center).sqrMagnitude));
        Vector2 mid = line[line.Count / 2];
        attackFx.After(s.Dur, () =>
        {
            attackFx.Flash(Color.white, 0.25f, 0.2f);
            attackFx.StrikeLight(mid, color, 0.55f);
            attackFx.Crack(mid, 2.4f, 1.8f);
            attackFx.Shake(28f, 0.7f);
        });
        for (int i = 0; i < line.Count; i++)
        {
            Vector2 at = line[i];
            float power = 1.2f + 0.15f * i;
            attackFx.After(s.Dur + 0.06f * i, () =>
            {
                attackFx.Blast(at, color, power);
                attackFx.Dust(at, 6, 0.7f);
            });
        }
    }

    // その場で地面を踏み鳴らす（号令・出陣命令・守備の構え）
    void StompGround(BossState b, Vector2 center)
    {
        squashTime = SquashSec;
        attackFx.DustRing(center, HalfOf(b), 18, 4.5f);
        attackFx.Shockwave(center, Color.white, 7f, 0.45f);
        attackFx.Shake(16f, 0.45f);
    }

    // 出陣命令：兵が出たマスに砂ぼこり
    void OnBossDeployed(BossState b, BossEvent e)
    {
        if (b == null) return;
        swingTime = 0.3f;
        StompGround(b, CenterOf(b, b.x, b.y));
        if (e.Cells == null) return;
        foreach (MatchSquare c in e.Cells) attackFx.Dust(LocalOf(c), 7, 0.65f);
    }

    // 守備：大剣を地に突き立てた衝撃（青い衝撃波）
    void OnBossGuard(BossState b)
    {
        if (b == null) return;
        Vector2 center = CenterOf(b, b.x, b.y);
        StompGround(b, center);
        attackFx.Crack(center, HalfOf(b) * 1.5f, 1.4f);
        attackFx.Shockwave(center, GuardColor, 11f, 0.6f);
        attackFx.StrikeLight(center, GuardColor, 0.6f);
    }
}

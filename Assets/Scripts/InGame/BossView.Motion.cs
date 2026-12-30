using System.Collections.Generic;
using UnityEngine;

// 討伐任務のボスの体の動きと、攻撃ごとの演出（BossView の続き。partial）。小爆発・砂ぼこりなどの部品は Effect/BossAttackFx.cs。
//  ・跳躍（大魔王）：予告の終わりに身を沈め、着地の JumpAirSec 秒前に跳び上がり、着地点の上へ飛んで、着地と同時に踏みつける
//  ・1 歩（大魔王の進撃・赤鬼王の暴れ回り）：動く少し前に足を上げて乗り出し、踏み下ろした瞬間に小爆発・砂ぼこり・地割れ
//  ・武器の攻撃（薙ぎ払い・ぶっ叩き・回転薙ぎ払い・大剣斬り・斬り払い）：当たる前に武器を大きく振りかぶり、当たった瞬間に範囲を振り抜く（光の軌跡）。
//    武器が通ったマスから順に小爆発
//  ・飛竜：突進は少し後ろへ身を引いてから、低く飛んで行き先へ一気に突っ込む（残像つき。UpdateDash）。着いた瞬間に通り道のマスを爆発が走る、しっぽは武器と同じ振り抜き、炎の息は吐いている間ずっと炎が範囲を走る（UpdateBreath）
//  ・弓：矢が飛んで刺さる ／ 小赤鬼号令・出陣命令：地面を突き破る ／ 守備：大剣を突き立てた衝撃
// 当たる前の動きは、毎フレーム BossState（予告の残り時間）から決める（一時停止・時間停止では空中で止まり、棋譜の早送りでは速くなる）。
// 当たったあとの動きだけ BossEventRaised で始める。見た目だけで、当たり判定・ボスのいるマスは変えない（跳んでいる間も、着地までは元のマスにいる）
public partial class BossView
{
    private const float JumpAirSec = 0.9f;      // 跳躍：着地の何秒前に跳び上がるか
    private const float JumpCrouchSec = 0.5f;   // 跳び上がる前に身を沈める秒
    private const float DashSec = 0.22f;        // 突進：着く何秒前に飛び出すか
    private const float DashWindSec = 0.45f;    // 突進：飛び出す前に後ろへ身を引く秒
    private const float DashBack = 0.45f;       // 突進：身を引く距離（マス）
    private const float DashLift = 0.16f;       // 突進：飛ぶ高さ（跳躍の頂点 = 1）
    private const int DashGhosts = 4;           // 突進：残像の数
    private const float DashGhostGap = 0.13f;   // 突進：残像どうしの間（突進全体 = 1）
    private const float DashGhostFade = 0.2f;   // 突進：着いたあと残像が消える秒
    private const float DashTrailSec = 0.12f;   // 飛竜の突進：通り道の小爆発が行き先まで走る秒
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
    private BossAura aura;                      // 稲妻のオーラ（BossDef.AuraColor のあるボスだけ出す）
    private bool auraEntered;                   // 登場の落雷を済ませたか
    private SpriteRenderer shadowSr;            // 浮いている間の影
    private SpriteRenderer trailSr, trailCoreSr;// 武器の軌跡（外側の色・白い芯）

    private float bossLift;                     // 浮いている高さ（0 = 地面・1 = 跳躍の頂点）
    private float squash;                       // 身を沈める・つぶれる度合い（0〜1）
    private float squashTime;
    private bool airborne;                      // 跳躍で跳んでいる途中か
    private readonly List<SpriteRenderer> ghostSr = new List<SpriteRenderer>(); // 突進の残像
    private float dashAt = -1f;                 // 突進の進み具合（0〜1。< 0 なら突進していない）
    private Vector3 dashFrom, dashTo;
    private Vector3 dashDustAt;                 // 最後に砂ぼこりを出した位置
    private float ghostFade;                    // 着いたあと、残像が消えるまでの秒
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
        aura = new GameObject("BossAura").AddComponent<BossAura>();
        aura.transform.SetParent(root, false);
        aura.Init(layer);
        auraEntered = false;
        shadowSr = NewSprite("Shadow", MagicSprites.Glow, baseOrder + 4);
        shadowSr.gameObject.SetActive(false);
        trailSr = NewSprite("WeaponTrail", MagicSprites.SlashArc, AirOrder - 2);
        trailSr.gameObject.SetActive(false);
        trailCoreSr = NewSprite("WeaponTrailCore", MagicSprites.SlashArc, AirOrder - 1);
        trailCoreSr.gameObject.SetActive(false);
        ghostSr.Clear();
        stunStarSr.Clear();
        stunPose = 0f;
        dashAt = -1f;
        ghostFade = 0f;
        for (int i = 0; i < DashGhosts; i++)
        {
            SpriteRenderer sr = NewSprite($"DashGhost_{i}", null, AirOrder - 3 - i);
            sr.gameObject.SetActive(false);
            ghostSr.Add(sr);
        }
    }

    static bool IsJump(string attack) => attack == BossAttacks.MaouJump.Id; // 跳び上がって行き先へ移る攻撃か（大魔王の跳躍）
    // 低く突っ込んで行き先へ移る攻撃か（飛竜の突進。月面要塞の守護プログラムの突進・シールドバッシュ）
    static bool IsDash(string attack) => attack == BossAttacks.HiryuDash.Id || attack == BossAttacks.MoonCharge.Id || attack == BossAttacks.MoonBash.Id || attack == BossAttacks.SkyBash.Id;
    static float DashEase(float t) => t * (0.45f + 0.55f * t); // 突進：飛び出したあとも加速し続け、いちばん速いところでぶつかる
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

    // 途中の動きをやめて、次のフレームに今のマスへすぐ移る（月面要塞：盤上のボスが替わった・ワープした）
    void ResetMotion()
    {
        bossPlaced = false;
        bossLift = 0f;
        airborne = false;
        stompTime = -1f;
        strikeTime = -1f;
        ghostFade = 0f;
    }

    private const float HoverLift = 0.12f;      // 月面要塞の守護プログラム：宙に浮いている高さ
    private float hover;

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
        hover = b.id == BossDefs.MoonGuardian.Id || b.id == BossDefs.SkyGiant.Id ? HoverLift + 0.035f * Mathf.Sin(Time.time * 2.1f) : 0f;
        squashTime = Mathf.Max(0f, squashTime - Time.deltaTime);
        squash = squashTime > 0f ? squashTime / SquashSec : 0f;
        dashAt = -1f;
        ghostFade = Mathf.Max(0f, ghostFade - Time.deltaTime);
        if (introDrop > 0f)
        {
            // 登場演出：真上から落ちてくる（BossView.Intro.cs）
            bossPos = target;
            bossLift = IntroLift * introDrop;
            return;
        }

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
            bool jump = ai.phase == BossAiState.Telegraph && IsJump(ai.attack);
            bool step = (ai.phase == BossAiState.Acting && !IsMoonBody(b)) || (ai.phase == BossAiState.Telegraph && ai.attack == BossAttacks.MaouStep.Id);
            float left = gameSystem.RealtimeSecUntil(ai.phase == BossAiState.Acting ? ai.nextAt : ai.until);
            if (ai.phase == BossAiState.Telegraph && IsDash(ai.attack) && left <= DashSec + DashWindSec)
            {
                UpdateDash(b, target, next, left);
                return;
            }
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

    // 飛竜の突進（着くまで left 秒）：行き先と反対へ身を引いて力をため、残り DashSec 秒で飛び出して、行き先まで加速しながら突っ込む。
    // 着いた瞬間（left = 0）に攻撃が当たる（OnBossStep）
    void UpdateDash(BossState b, Vector3 target, Vector3 next, float left)
    {
        Vector3 back = target - (next - target).normalized * DashBack;
        if (left > DashSec)
        {
            float k = 1f - (left - DashSec) / DashWindSec;
            bossPos = Vector3.Lerp(target, back, EaseOut(k));
            bossLift = DashLift * EaseOut(k);
            squash = Mathf.Max(squash, k);
            attackFx.Charge(target, HalfOf(b));
            return;
        }
        if (!airborne)
        {
            // 飛び出した：砂ぼこりは、残像と通り道の駒が隠れない量にする
            airborne = true;
            dashDustAt = target;
            attackFx.DustRing(target, HalfOf(b), 8, 4f);
            attackFx.Shockwave(target, Color.white, HalfOf(b) * 4f, 0.3f);
            attackFx.Shake(12f, 0.25f);
        }
        dashAt = 1f - Mathf.Clamp01(left / DashSec);
        dashFrom = back;
        dashTo = next;
        bossPos = Vector3.Lerp(back, next, DashEase(dashAt));
        bossLift = DashLift;
        if ((bossPos - dashDustAt).sqrMagnitude < 1f) return;
        dashDustAt = bossPos;
        attackFx.DustRing(bossPos, HalfOf(b), 3, 3f); // 1 マス進むごとに砂ぼこり
    }

    // 突進の残像：突進の間は体の後ろに並べ、着いたらその場で消えていく（体の大きさ・色が決まったあとに呼ぶ）
    void UpdateDashGhosts(Color color, float alpha)
    {
        for (int i = 0; i < ghostSr.Count; i++)
        {
            SpriteRenderer sr = ghostSr[i];
            float at = dashAt - DashGhostGap * (i + 1);
            if (dashAt >= 0f)
            {
                sr.gameObject.SetActive(at > 0f && bossSr.enabled);
                if (!sr.gameObject.activeSelf) continue;
                sr.sprite = bossSr.sprite;
                sr.transform.localPosition = Vector3.Lerp(dashFrom, dashTo, DashEase(at)) + LiftOffset();
                sr.transform.localRotation = bossSr.transform.localRotation;
                sr.transform.localScale = bossSr.transform.localScale;
            }
            else if (ghostFade <= 0f) sr.gameObject.SetActive(false);
            if (!sr.gameObject.activeSelf) continue;
            color.a = 0.5f * (1f - (float)i / DashGhosts) * alpha * (dashAt >= 0f ? 1f : ghostFade / DashGhostFade);
            sr.color = color;
        }
    }

    // 浮いているぶんの見た目のずれ（画面の上方向。盤のローカル座標）
    Vector3 LiftOffset()
    {
        float rise = (bossLift + hover) * 1.5f + IntroRise * introDrop + introWalk;
        if (rise <= 0f) return Vector3.zero;
        Camera cam = Camera.main;
        Vector3 up = root.InverseTransformDirection(cam != null ? cam.transform.up : Vector3.up);
        up.z = 0f;
        return up.normalized * rise;
    }

    // 高さ・つぶれの大きさと描画順をボスの絵に付け、地面に影を出す
    void ApplyMotion(BossState b, float alpha)
    {
        float lift = bossLift + hover;
        bool up = lift > 0.02f;
        float s = 1f + 0.7f * lift;
        Vector3 scale = bossSr.transform.localScale;
        bossSr.transform.localScale = new Vector3(scale.x * s * (1f + 0.12f * squash), scale.y * s * (1f - 0.14f * squash), 1f);
        bossSr.sortingOrder = up ? AirOrder : 10;
        UpdateDashGhosts(Color.Lerp(Color.white, RuntimeUi.Hex(BossAttacks.HiryuDash.Color), 0.5f), alpha);

        shadowSr.gameObject.SetActive(up && bossSr.enabled);
        if (!up) return;
        shadowSr.transform.localPosition = new Vector3(bossPos.x, bossPos.y, -0.03f);
        shadowSr.transform.localScale = new Vector3(b.w * 1.45f, b.h * 1.45f, 1f) * (1f - 0.35f * lift);
        shadowSr.color = new Color(0f, 0f, 0f, (0.75f - 0.25f * lift) * (1f - introDrop) * alpha);
    }

    // ------------------------------------------------------------
    //  稲妻のオーラ（毎フレーム。BossDef.AuraColor のあるボス）
    // ------------------------------------------------------------

    // ふだんは体のまわりをときどき稲妻が走り、予告・攻撃の間は強くなる。時間停止中・一時停止中は形のまま止まる。倒れるときは激しく放電し、消えたら出さない
    void UpdateAura(BossState b, BossAiState ai, Vector3 body, bool alive, bool dying, float alpha)
    {
        uint hex = b.Def != null ? b.Def.AuraColor : 0;
        if (hex == 0 || !(alive || dying))
        {
            aura.Hide();
            return;
        }
        Color color = RuntimeUi.Hex(hex);
        float power = dying ? 3f : ai.phase == BossAiState.Acting ? 1.7f : ai.phase == BossAiState.Telegraph ? 1.4f : 1f;
        float rate = dying ? 12f : power; // 稲妻の頻度。ふだんは控えめなので、倒れるときだけ大きく上げる
        aura.Tick(body, HalfOf(b), 1f + 0.7f * bossLift, bossSr.sortingOrder, color, power, rate, alpha, gameSystem.IsTimeStopped ? 0f : Time.deltaTime);
        if (auraEntered || !alive || gameSystem.IsShowingOpening) return; // 登場の落雷は、対局開始の演出が終わってから
        auraEntered = true;
        // 対局の始め（途中の局面の読み込みではない）：落雷とともに現れる
        if (gameSystem.Match.Clock != null && gameSystem.Match.Clock.Time > MatchPolicy.SecToTicks(2f)) return;
        foreach (float at in new[] { 0.35f, 0.75f, 1.3f })
        {
            bool last = at > 1f;
            attackFx.After(at, () =>
            {
                if (BossGone()) return;
                aura.Strike(8f);
                aura.Discharge(last ? 9 : 5, last ? 1.8f : 1f);
                attackFx.Shockwave(bossPos, color, last ? 13f : 7f, 0.55f);
                attackFx.StrikeLight(bossPos, color, last ? 0.8f : 0.4f);
                attackFx.Shake(last ? 30f : 14f, last ? 0.9f : 0.4f);
                if (!last) return;
                attackFx.Flash(color, 0.35f, 0.45f);
                attackFx.Crack(bossPos, 2.6f, 2f);
            });
        }
    }

    bool BossGone() => gameSystem == null || gameSystem.Boss == null || Shown.hp <= 0;

    // ------------------------------------------------------------
    //  気絶（BossAiState.Stunned。毎フレーム）
    // ------------------------------------------------------------

    private const float StunTilt = 16f;         // 傾いたままになる角度（度）
    private const int StunStars = 4;
    private static readonly Color StunStarColor = RuntimeUi.Hex(0xffe54a);
    private readonly List<SpriteRenderer> stunStarSr = new List<SpriteRenderer>();
    private float stunPose;                     // 体勢の崩れ具合（0 = ふだん・1 = 崩れている）
    private float stunClock;                    // ふらつき・星の回転の時間（時間停止中・一時停止中は止まる）

    static bool IsStunned(BossState b, BossAiState ai) => b.hp > 0 && !b.dormant && ai.phase == BossAiState.Stunned;

    // 体勢を崩した：体が傾いて少し沈み、ふらふら揺れて、頭の上を星が回る（大きさを決めたあとに呼ぶ）
    void UpdateStun(BossState b, BossAiState ai)
    {
        float dt = gameSystem.IsTimeStopped ? 0f : Time.deltaTime;
        bool stunned = IsStunned(b, ai);
        stunClock += dt;
        stunPose = Mathf.MoveTowards(stunPose, stunned ? 1f : 0f, dt * (stunned ? 6f : 3f));
        float sway = Mathf.Sin(stunClock * 3.2f);
        float upright = b.id == BossDefs.MoonCore.Id ? 0f : 180f; // 動力源のカプセルは駒ではないので、上を上にして置く
        bossSr.transform.localRotation = Quaternion.Euler(0f, 0f, upright + stunPose * (StunTilt + 5f * sway));
        bossSr.transform.localScale *= 1f - 0.08f * stunPose;
        bossSr.transform.localPosition += new Vector3(0.07f * sway * stunPose, 0f, 0f);

        while (stunStarSr.Count < StunStars && stunned) stunStarSr.Add(NewSprite($"StunStar_{stunStarSr.Count}", MagicSprites.StunStar, 39));
        Camera cam = Camera.main;
        Vector3 up = root.InverseTransformDirection(cam != null ? cam.transform.up : Vector3.up);
        up.z = 0f;
        up.Normalize();
        Vector3 right = new Vector3(up.y, -up.x, 0f);
        for (int i = 0; i < stunStarSr.Count; i++)
        {
            SpriteRenderer sr = stunStarSr[i];
            sr.gameObject.SetActive(stunned);
            if (!stunned) continue;
            float a = stunClock * 3.6f + i * Mathf.PI * 2f / StunStars;
            float near = 0.5f - 0.5f * Mathf.Sin(a); // 1 = 手前を回っている
            sr.transform.localPosition = bossPos + up * (HalfOf(b) * 0.75f + 0.22f * Mathf.Sin(a)) + right * (HalfOf(b) * 0.65f * Mathf.Cos(a)) + new Vector3(0f, 0f, -0.15f);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, stunClock * 140f);
            sr.transform.localScale = Vector3.one * Mathf.Lerp(0.34f, 0.52f, near);
            Color c = StunStarColor;
            c.a = Mathf.Lerp(0.65f, 1f, near) * stunPose;
            sr.color = c;
        }
    }

    // 空を落ちてきた隕石が体に当たった（隕石はそのまま落ちていくので、地面の演出（地割れ・土ぼこり）は出さない）
    void OnSkyfallHit(BossState b)
    {
        if (b == null) return;
        Vector2 at = CenterOf(b, b.x, b.y);
        squashTime = SquashSec;
        attackFx.StrikeLight(at, MagicFx.MeteorColor, 0.8f);
        attackFx.Shockwave(at, MagicFx.MeteorColor, 7f, 0.45f);
        for (int i = 0; i < 4; i++) attackFx.Flame(at + AngleDir(45f + 90f * i) * 0.7f, 1.2f);
        attackFx.Shake(20f, 0.5f);
    }

    // ------------------------------------------------------------
    //  武器（毎フレーム）
    // ------------------------------------------------------------

    // 範囲 cells を振り抜く武器の動きを決める（武器を振らない攻撃は false）
    static bool PlanStrike(BossState b, string attack, List<MatchSquare> cells, out WeaponStrike s)
    {
        s = default;
        if (cells == null || cells.Count == 0) return false;
        bool spin = attack == BossAttacks.Spin.Id || attack == BossAttacks.MoonSpin.Id || attack == BossAttacks.MoonSpinMove.Id
            || attack == BossAttacks.SkySpin.Id || attack == BossAttacks.SkySpinMove.Id;
        if (!spin && attack != BossAttacks.Sweep.Id && attack != BossAttacks.Smash.Id
            && attack != BossAttacks.Greatsword.Id && attack != BossAttacks.MaouSlash.Id && attack != BossAttacks.HiryuTail.Id
            && attack != BossAttacks.MoonSword.Id && attack != BossAttacks.MoonLongSword.Id
            && attack != BossAttacks.SkySword.Id && attack != BossAttacks.SkyLongSword.Id && attack != BossAttacks.SkyFlurry.Id) return false;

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
        s.Slam = max - min < 5f || attack == BossAttacks.SkyLongSword.Id; // 縦斬り：3×3 の体では幅も広いが、まっすぐ振り下ろす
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

        else if (alive && ai.phase == BossAiState.Acting && ai.attack == BossAttacks.SkyFlurry.Id && PlanStrike(b, ai.attack, ai.cells, out s))
        {
            // めった斬り：左右へ素早く斬り返し続ける（時間停止中は stunClock が止まる）
            big = 1f;
            angle = Mathf.Lerp(s.From, s.To, 0.5f + 0.5f * Mathf.Sin(stunClock * 21f));
            trail = 0.7f;
            strike = s;
            strikeColor = AttackColor(ai.attack);
        }

        bool small = b.w == 1; // 月面要塞の番人（1 マス）：武器も小さく、体のすぐ近くから振る
        Vector3 grip = body + (Vector3)(AngleDir(angle) * (small ? 0.2f : WeaponGrip)) + new Vector3(0f, 0f, -0.01f);
        float size = Mathf.Lerp(small ? 0.85f : WeaponRestScale, s.Length * (1f + 0.25f * raise), big);
        clubSr.transform.localPosition = Vector3.Lerp(restPos, grip, big);
        clubSr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpAngle(restAngle, angle, big));
        clubSr.transform.localScale = new Vector3(size, size * Mathf.Lerp(1f, 0.85f, big), 1f);
        clubSr.sortingOrder = big > 0.02f || bossLift > 0.02f ? AirOrder + 1 : 11;
        // 飛竜のしっぽ：ふだんは見せず、薙ぎ払うときだけ出す
        bool hidden = b.Def != null && b.Def.GroupId == BossDefs.Hiryu.Id;
        clubSr.color = new Color(1f, 1f, 1f, hidden ? alpha * Mathf.Clamp01(big * 3f) : alpha);
        if (small) clubSr.color = b.moon.skyFort > 0 ? new Color(1f, 0.93f, 0.68f, alpha) : new Color(0.45f, 1f, 0.94f, 0.92f * alpha); // 金色の剣・ホログラムの剣

        if (inIntro) clubSr.color *= introTint;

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

    // ボスが動いた：跳躍は着地・突進は行き先に着いた、それ以外は踏み下ろし始める（着いたら Footfall）
    void OnBossStep(BossState b, BossEvent e)
    {
        if (b == null) return;
        Color color = AttackColor(e.Attack);
        bool dash = IsDash(e.Attack);
        if (IsMoonBody(b) && !dash) return; // 番人の歩み・旋回突撃：地面を踏み鳴らさずに滑る
        if (e.Attack == BossAttacks.MoonBash.Id || (e.Attack == BossAttacks.SkyBash.Id && b.w == 1))
        {
            // シールドバッシュ：1 マスの体なので、着地の大爆発は出さない（光は MoonFortressView）
            ResetMotion();
            ghostFade = DashGhostFade;
            return;
        }
        if (dash || IsJump(e.Attack))
        {
            if (dash) ghostFade = DashGhostFade;
            bossPos = CenterOf(b, b.x, b.y);
            bossPlaced = true;
            bossLift = 0f;
            airborne = false;
            stompTime = -1f;
            squashTime = SquashSec;
            attackFx.Landing(bossPos, HalfOf(b), color);
            DashTrailFx(b, e, color);
            if (b.Def != null && b.Def.AuraColor != 0) aura.Discharge(8, 1.3f); // オーラのあるボス：着地と同時に放電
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
            if (IsMoonBody(b)) HoloSwingFx(center, e.Cells, s);
            else if (s.Slam) SlamFx(center, e.Cells, s, color);
            else SwingFx(b, center, e.Cells, s, color, e.Attack == BossAttacks.Spin.Id || e.Attack == BossAttacks.SkySpin.Id);
            return;
        }
        if (MoonFortressView.Owns(e.Attack)) return; // 月面要塞だけの攻撃は、MoonFortressView が見せる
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

    // 飛竜の突進：当たった範囲（e.Cells）を光らせ、通り道のマスを飛び立った所から行き先へ順に小爆発が走る（行き先は Landing が見せる）
    void DashTrailFx(BossState b, BossEvent e, Color color)
    {
        if (e.Cells == null || e.Cells.Count == 0) return;
        attackFlashTime = 0.3f;
        attackFlashCells = e.Cells;
        Vector2 from = CenterOf(b, e.From.x, e.From.y);
        float length = Mathf.Max(1f, ((Vector2)CenterOf(b, e.To.x, e.To.y) - from).magnitude);
        foreach (MatchSquare c in e.Cells)
        {
            if (b.Covers(c.x, c.y)) continue;
            Vector2 at = LocalOf(c);
            attackFx.After(DashTrailSec * Mathf.Clamp01((at - from).magnitude / length), () =>
            {
                attackFx.Blast(at, color, 0.9f, true);
                attackFx.Dust(at, 3, 0.55f);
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

    // 番人の剣：攻撃の間隔が短いので、火や土を出さず、通ったマスから順に光が弾けるだけにする
    void HoloSwingFx(Vector2 center, List<MatchSquare> cells, WeaponStrike s)
    {
        strikeColor = MoonFortressView.ThemeOf(gameSystem.Boss);
        foreach (MatchSquare c in cells)
        {
            Vector2 at = LocalOf(c), d = at - center;
            float turn = Mathf.Repeat(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - s.From, 360f);
            attackFx.After(s.Slam ? 0.05f * d.magnitude : s.Dur * Mathf.Clamp01(turn / (s.To - s.From)), () => attackFx.Spark(at, MoonFortressView.ThemeOf(gameSystem.Boss), 0.8f, 6));
        }
        attackFx.Shake(9f, 0.25f);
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

    // ---- 炎の息（飛竜）

    private const float BreathPuffSec = 0.07f;   // 炎のかたまりを出す間隔（Time.timeScale に従う。一時停止で止まる）
    private const float BreathReachSec = 0.35f;  // 手前から奥まで炎が走る秒
    private float breathPuffIn;
    private int breathPuffs;

    void OnBreathStart(BossState b, BossEvent e)
    {
        if (b == null) return;
        Vector2 center = CenterOf(b, b.x, b.y);
        bool beam = IsBeam(e.Attack);
        breathPuffIn = 0f;
        breathPuffs = 0;
        squashTime = SquashSec;
        attackFx.Shockwave(center, beam ? AttackColor(e.Attack) : BreathColor, 8f, 0.45f);
        attackFx.Shake(18f, 0.5f);
        if (e.Cells == null || beam) return;
        // はじめに、飛竜の口もとから奥へ炎が一気に走る
        foreach (MatchSquare c in e.Cells)
        {
            Vector2 at = LocalOf(c);
            float far = (at - center).magnitude;
            attackFx.After(BreathReachSec * far / BossAttacks.BreathDepth, () => attackFx.Flame(at, 1.15f));
        }
    }

    // 吐いている間：範囲のあちこちに炎のかたまりを出し続ける（局面の読み込み・棋譜の再生の途中からでも合う）
    void UpdateBreath(BossState b, BossAiState ai)
    {
        if (b.hp <= 0 || b.dormant || !IsBreathing(ai) || IsBeam(ai.attack) || ai.cells == null || ai.cells.Count == 0 || gameSystem.IsTimeStopped) return;
        breathPuffIn -= Time.deltaTime;
        if (breathPuffIn > 0f) return;
        breathPuffIn = BreathPuffSec;
        // 端から 5 マスおきに拾う（マスの数と 5 が割り切れても、周ごとに 1 つずれる）
        for (int i = 0; i < 3; i++)
        {
            int n = breathPuffs++;
            attackFx.Flame(LocalOf(ai.cells[(n * 5 + n / ai.cells.Count) % ai.cells.Count]), 1f);
        }
        if (breathPuffs % 24 == 0) attackFx.Shake(6f, 0.2f);
    }

    // 吐き終わった：燃え上がったマスに火の粉（炎そのものは BoardCellView の炎上マスの表示）
    void OnBreathEnd(BossEvent e)
    {
        if (e.Cells == null || IsBeam(e.Attack)) return;
        foreach (MatchSquare c in e.Cells) attackFx.Flame(LocalOf(c), 0.8f);
    }

    // 守備：大剣を地に突き立てた衝撃（青い衝撃波）
    void OnBossGuard(BossState b)
    {
        if (b == null) return;
        Vector2 center = CenterOf(b, b.x, b.y);
        if (IsMoonBody(b))
        {
            attackFx.Shockwave(center, GuardColor, 5f, 0.4f); // 番人の盾
            return;
        }
        StompGround(b, center);
        attackFx.Crack(center, HalfOf(b) * 1.5f, 1.4f);
        attackFx.Shockwave(center, GuardColor, 11f, 0.6f);
        attackFx.StrikeLight(center, GuardColor, 0.6f);
    }
}

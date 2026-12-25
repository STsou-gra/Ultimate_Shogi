using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

// 討伐任務のボスの見た目（Prototype の src/view/bossView.js・BossPanel.js）。
//  ・盤上：ボスの駒（3×3 マスの大きな将棋の駒。動くときは滑らかに追う。赤鬼王・大将軍）・向きの印（金棒／大剣）・攻撃の予告の範囲（赤く光るマス。
//    駒に当てない出陣命令は青）と「技の名前 ＋ 残り秒数」・暴れ回りの次の 1 歩の行き先（橙のマスと矢印）・
//    手下（小赤鬼・軍歩兵）の次の行き先の矢印（動く 1 秒前から）・弓と軍銃兵の照準（駒を追う間は黄・固まったら赤）・
//    守備のバリア（青い輪）・気絶（傾いてふらつき、頭の上を星が回る）・ダメージの数字・攻撃が当たった瞬間の光・倒れたときの爆発（小さな爆発が続いてから大爆発して消える）
//  ・画面の左上（左の列の上。下に魔法の一覧 RaidLoadoutView が続く）：ボスのパネル（名前・HP のバー・今の行動と残り秒数・王将の HP のバー・
//    攻撃の名前の一覧（予告・行動中の攻撃はその範囲も））
// 盤上の表示は、毎フレーム GameSystem.Boss（BossState）と駒の MinionData を読んで描く（局面の読み込み・棋譜の再生でもそのまま合う）。
// 一瞬の演出（ダメージ・攻撃の瞬間）だけ GameSystem.BossEventRaised で受ける。
// ボスの体の動き（跳躍・1 歩）と武器の振り・攻撃ごとの爆発や砂ぼこりは BossView.Motion.cs（部品は Effect/BossAttackFx.cs）。
// Board シーンに置いてある。ボスのパネル（BossHudCanvas）はシーンの部品で、討伐任務の対局のときだけ出す。
// 盤上の表示はボスや盤に合わせて実行時に作る（駒の絵は Resources/RaidPiece、印は MagicSprites が実行時に作る。Effect/BossSprites.cs）
// GameSystem.Start（対局の準備）のあとに Start を呼ぶ（錬成できる駒・対局の状態を読むので）
[DefaultExecutionOrder(100)]
public partial class BossView : MonoBehaviour
{
    [SerializeField] private GameSystem gameSystem;
    [SerializeField] private GameBoard gameBoard;
    [SerializeField] private SpriteRenderer boardImage; // 描画順の基準（未指定なら "BoardImage" を探す）
    [SerializeField] private TMP_FontAsset font;         // 盤上の文字。未指定なら NotoSansJP を Resources から読む

    [Header("ボスのパネル（シーンの部品。BossHudCanvas の並び順 56：合戦将棋型の HUD（55）の上）")]
    [SerializeField] private Canvas canvas;
    [SerializeField] private TextMeshProUGUI headerText;
    [SerializeField] private TextMeshProUGUI hpText;
    [SerializeField] private Image hpFill;
    [SerializeField] private TextMeshProUGUI stateText;
    [SerializeField] private TextMeshProUGUI kingText;   // 王将の HP のバーの左の「王将」
    [SerializeField] private Image kingHpBar;            // 王将の HP のバー（地）。HP は KingMaxHits − 被弾の回数（0 で負け）
    [SerializeField] private Image kingHpFill;
    [SerializeField] private TextMeshProUGUI kingHpText;
    [SerializeField] private TextMeshProUGUI listText;

    private static readonly Color WarnColor = RuntimeUi.Hex(0xff1744);      // 予告の範囲
    private static readonly Color StepColor = RuntimeUi.Hex(0xff9100);      // 暴れ回りの次の 1 歩
    private static readonly Color FlashColor = new Color(1f, 0.9f, 0.6f, 1f); // 攻撃した瞬間の光
    private static readonly Color BreathColor = RuntimeUi.Hex(0xff5a00);    // 炎の息を吐いている範囲
    private static readonly Color MinionArrowColor = RuntimeUi.Hex(0xffab40);
    private static readonly Color HarmlessColor = RuntimeUi.Hex(0x536dfe);  // 駒に当てない予告（出陣命令）
    private static readonly Color AimTrackColor = RuntimeUi.Hex(0xffd600);  // 照準：駒を追っている
    private static readonly Color AimLockColor = RuntimeUi.Hex(0xff1744);   // 照準：固まった
    private static readonly Color GuardColor = RuntimeUi.Hex(0x4fc3f7);     // 守備のバリア

    private Transform root;
    private int layer;
    private int baseOrder;

    private const float BossPieceScale = 2f; // 駒の絵（王将の大きさ。幅 1.19・高さ 1.42）を 3×3 マスに広げる倍率
    private SpriteRenderer bossSr;
    private SpriteRenderer clubSr;
    private readonly SpriteRenderer[] cellSr = new SpriteRenderer[BoardCells.Size * BoardCells.Size];
    private TextMeshPro label;        // 予告の「技の名前 ＋ 残り秒数」
    private bool labelLight;          // label がいま白い床用の色か（OnLightFloor）
    private BossAttackDef labelAtk;   // label に今書いてある文字列の元（技・行動中か・残り秒）。同じなら作り直さない
    private bool labelActing;
    private bool labelStunned;
    private int labelSec = -1;
    private SpriteRenderer stepArrow; // 暴れ回りの次の 1 歩
    private readonly List<SpriteRenderer> minionArrows = new List<SpriteRenderer>();
    private readonly List<SpriteRenderer> reticles = new List<SpriteRenderer>();   // 弓・軍銃兵の照準
    private readonly List<SpriteRenderer> aimLines = new List<SpriteRenderer>();   // 軍銃兵から照準への線
    private readonly List<GamePiece> boardPieces = new List<GamePiece>();          // 盤上の駒（毎フレーム使い回す。GameBoard.Pieces(List)）
    private SpriteRenderer guardSr;   // 守備のバリア
    private string shownBossId;       // 今の絵のボス
    private float shotFlashTime;
    private Vector3 shotFrom, shotTo;
    private SpriteRenderer shotLine;  // 軍銃兵が撃った瞬間の線

    private Vector3 bossPos;
    private bool bossPlaced;
    private float shakeTime;
    private float flashTime;
    // ブラックホールのダメージの数字：まだ出していない合計と回数（HolePopupHits 回 = 0.5 秒分ずつ出す）
    private const int HolePopupHits = 5;
    private int holeDamage, holeHits;
    private float swingTime;
    private float attackFlashTime;
    private float kingHitTime;        // 王将の HP のバーが揺れて光る残り時間
    private Color kingFillColor;      // 王将の HP のバーのふだんの色（光るのが終わったら戻す）
    private Vector2 kingBarPos;       // 王将の HP のバーの元の位置（揺らしたあと戻す）
    private bool kingBarPosSaved;
    private readonly List<Image> kingHpTicks = new List<Image>(); // 王将の HP のバーの 1 ずつの区切り
    private List<MatchSquare> attackFlashCells;

    // 倒れたときの爆発（閃光・火球・衝撃波・画面の揺れは NewPieceFx を借りる）。時間はすべて Time.timeScale に従う
    // （最後の討伐対象なら、討伐成功のスローモーションでゆっくり見える。GameSystem.Boss.cs の RaidClearSlowmo）
    // 倒れてから大爆発して消えるまでの秒（その間、ボスのマスのあちこちで小さな爆発が続く）。
    // 討伐成功のスローモーション（0.25 倍・3 秒）では実時間で約 1.8 秒：大爆発のあと 1 秒ほど見せてから結果画面へ
    private const float DeathBlastAt = 0.45f;
    private static readonly Vector2[] DeathSparkSpots = { new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(1f, 0f), new Vector2(0.5f, 0.5f) };
    private static readonly float[] DeathSparkTimes = { 0f, 0.09f, 0.18f, 0.27f, 0.35f };
    private NewPieceFx newPieceFx;
    private float deathTime = -1f;            // 倒れてからの秒（爆発していなければ < 0）

    private class Popup
    {
        public TextMeshPro Text;
        public Vector3 From;
        public float Age;
        public float Life;
    }
    private readonly List<Popup> popups = new List<Popup>();

    // HUD
    private float nextHudRefresh;

    // RefreshHud の前回の値（同じなら文字列を作り直さない）。表示に使う値：
    //  見出し：def（ボスの定義。名前・肩書き）
    //  HP の文字・バー：hp・maxHp
    //  状態：def（名前）・hp が 0 以下か・残りの兵・時間停止中か・チュートリアルで止まっているか・phase・attack（技）・残り秒
    //  王将：def（KingMaxHits）・raid.kingHits
    //  攻撃の一覧：def・今の攻撃（hp > 0 で予告・行動中のときの attack。それ以外は null）・残りの兵（MinionsOutliveBoss のときだけ出す）
    private bool hudShown;            // 一度でも書いたか（Build で false に戻す）
    private BossDef hudDef;
    private int hudHp, hudMaxHp;
    private bool hudDead, hudTimeStopped, hudResting;
    private int hudSoldiers, hudSecLeft;
    private string hudPhase, hudAttack;
    private int hudKingMax, hudKingHits;
    private string hudListCurrent;
    private int hudListSoldiers;
    private readonly StringBuilder hudBuilder = new StringBuilder();

    void Start()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        if (gameBoard == null) gameBoard = FindAnyObjectByType<GameBoard>();
        if (font == null) font = RuntimeUi.LoadFont();
        if (boardImage == null)
        {
            GameObject obj = GameObject.Find("BoardImage");
            if (obj != null) boardImage = obj.GetComponent<SpriteRenderer>();
        }
        canvas.gameObject.SetActive(false);
        if (gameSystem != null) gameSystem.BossEventRaised += OnBossEvent;
    }

    void OnDestroy()
    {
        if (gameSystem != null) gameSystem.BossEventRaised -= OnBossEvent;
        if (root != null) Destroy(root.gameObject);
    }

    // ------------------------------------------------------------
    //  作る
    // ------------------------------------------------------------

    void Build()
    {
        if (gameBoard == null || root != null) return;
        root = new GameObject("BossView").transform;
        root.SetParent(gameBoard.transform, false);
        root.localPosition = Vector3.zero;
        layer = boardImage != null ? boardImage.sortingLayerID : 0;
        baseOrder = boardImage != null ? boardImage.sortingOrder : 0;

        // 予告の範囲（盤のすぐ上・駒の下）
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                Vector2 at = GameHelper.CalcPanelLocation(x, y);
                SpriteRenderer sr = NewSprite($"Warn_{x}_{y}", MagicSprites.Square, baseOrder + 3);
                sr.transform.localPosition = new Vector3(at.x, at.y, -0.02f);
                sr.transform.localScale = new Vector3(0.96f, 0.96f, 1f);
                sr.gameObject.SetActive(false);
                cellSr[GameHelper.CalcPanelNum(x, y)] = sr;
            }
        }

        // ボス（駒と同じ高さ。駒の下に隠れないように少し手前）
        bossSr = NewSprite("Boss", MagicSprites.BossSprite("akaoni"), 10); // 実際のボスの絵は UpdateBoss で
        bossSr.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);   // 後手の駒と同じく、プレイヤー側へ向ける
        clubSr = NewSprite("Club", MagicSprites.Club, 11);
        stepArrow = NewSprite("StepArrow", MagicSprites.BossArrow, 12);
        stepArrow.gameObject.SetActive(false);
        guardSr = NewSprite("Guard", MagicSprites.GuardRing, 12);
        guardSr.gameObject.SetActive(false);
        BuildMotion();
        shotLine = NewSprite("ShotLine", MagicSprites.Square, 14);
        shotLine.gameObject.SetActive(false);

        GameObject labelObj = new GameObject("TelegraphLabel", typeof(RectTransform));
        labelObj.transform.SetParent(root, false);
        label = labelObj.AddComponent<TextMeshPro>();
        if (font != null) label.font = font;
        label.fontSize = 5.2f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.color = Color.white;
        label.outlineColor = new Color32(60, 0, 0, 255);
        label.outlineWidth = 0.28f;
        label.sortingLayerID = layer;
        label.sortingOrder = 40;
        label.rectTransform.sizeDelta = new Vector2(6f, 1.2f);
        label.gameObject.SetActive(false);

        hudShown = false;
    }

    SpriteRenderer NewSprite(string name, Sprite sprite, int order)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(root, false);
        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = layer;
        sr.sortingOrder = order;
        return sr;
    }

    // ------------------------------------------------------------
    //  毎フレーム
    // ------------------------------------------------------------

    void Update()
    {
        BossState b = gameSystem != null ? gameSystem.Boss : null;
        if (b == null || !b.active)
        {
            if (root != null) root.gameObject.SetActive(false);
            if (canvas != null) canvas.gameObject.SetActive(false);
            return;
        }
        if (root == null) Build();
        if (root == null) return;
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        if (!canvas.gameObject.activeSelf) canvas.gameObject.SetActive(true);

        float dt = Time.unscaledDeltaTime;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f);
        int now = gameSystem.Match != null && gameSystem.Match.Clock != null ? gameSystem.Match.Clock.Time : 0;
        BossAiState ai = b.ai ?? new BossAiState();
        int secLeft = Mathf.Max(0, Mathf.CeilToInt(MatchPolicy.TicksToSec(ai.until - now) - 1e-4f));

        UpdateBoss(b, ai, dt, pulse);
        UpdateCells(b, ai, pulse, dt);
        UpdateLabel(b, ai, secLeft, pulse);
        UpdateStepArrow(b, ai);
        UpdateMinionArrows();
        UpdateBreath(b, ai);
        UpdateAims(b, ai, pulse, dt);
        UpdatePopups(dt);

        if (Time.unscaledTime >= nextHudRefresh)
        {
            nextHudRefresh = Time.unscaledTime + 0.1f;
            RefreshHud(b, ai, secLeft);
        }
        UpdateKingHit(dt);
    }

    // ボスの占めるマスの中心（盤のローカル座標）
    static Vector3 CenterOf(BossState b, int x, int y)
    {
        Vector2 a = GameHelper.CalcPanelLocation(x, y);
        Vector2 c = GameHelper.CalcPanelLocation(x + b.h - 1, y + b.w - 1);
        return new Vector3((a.x + c.x) * 0.5f, (a.y + c.y) * 0.5f, -0.05f);
    }

    // 盤の (dx 段, dy 筋) の向きを、盤のローカル座標の向きにする（CalcPanelLocation は (段, 筋) → (筋, 段) に置く）
    static Vector2 LocalDir(int dx, int dy) => new Vector2(dy, dx);

    void UpdateBoss(BossState b, BossAiState ai, float dt, float pulse)
    {
        UpdateMotion(b, ai, dt); // 地面の位置（bossPos）と高さ（BossView.Motion.cs）

        shakeTime = Mathf.Max(0f, shakeTime - dt);
        flashTime = Mathf.Max(0f, flashTime - dt);
        swingTime = Mathf.Max(0f, swingTime - dt);
        Vector3 shake = shakeTime > 0f
            ? new Vector3(Mathf.Sin(Time.unscaledTime * 90f), Mathf.Cos(Time.unscaledTime * 70f), 0f) * 0.06f * (shakeTime / 0.3f)
            : Vector3.zero;

        bool alive = b.hp > 0 && !b.dormant;
        bool flying = IsFlying(b); // 番人が飛び立っている：盤にいないので、絵も武器も出さない
        // 倒れたときの爆発の途中（大爆発まで）：赤白に光りながら激しく揺れ、少し膨らむ。時間は Time.timeScale に従う
        if (alive) deathTime = -1f;
        else if (deathTime >= 0f) deathTime += Time.deltaTime;
        bool dying = !alive && deathTime >= 0f && deathTime < DeathBlastAt;
        if (dying)
        {
            float k = deathTime / DeathBlastAt;
            shake = new Vector3(Mathf.Sin(Time.time * 95f), Mathf.Cos(Time.time * 77f), 0f) * (0.05f + 0.1f * k);
        }
        // 要塞の第 1〜4 階層：大魔王は眠っていて盤にいない（絵を出さない）
        bossSr.enabled = !b.dormant && !flying;
        clubSr.enabled = !b.dormant && !flying && HasWeapon(b);
        if (shownBossId != b.id)
        {
            // ボスごとの絵（赤鬼王・大将軍）と向きの印（金棒・大剣）
            if (shownBossId != null) ResetMotion(); // 月面要塞：階層の途中で盤上のボスが替わった
            shownBossId = b.id;
            bossSr.sprite = MagicSprites.BossSprite(b.id);
            clubSr.sprite = MagicSprites.BossWeapon(b.id);
        }
        Vector3 body = bossPos + LiftOffset() + shake;
        bossSr.transform.localPosition = body;
        float breathe = 1f + 0.015f * Mathf.Sin(Time.unscaledTime * 2.2f);
        if (dying) breathe = 1f + 0.1f * (deathTime / DeathBlastAt);
        bossSr.transform.localScale = new Vector3(b.w / 3f * BossPieceScale * breathe, b.h / 3f * BossPieceScale * breathe, 1f);

        // 色：ダメージで白く光る・範囲を出さない予告（暴れ回り）と行動中は赤く光る・倒れたら消えていく
        Color c = Color.white;
        bool guarding = alive && BossEngine<GamePiece>.IsInvulnerable(b); // 守備：赤くせず、青いバリアを出す
        bool raging = alive && !guarding && (ai.phase == BossAiState.Acting || (ai.phase == BossAiState.Telegraph && !ai.hasCells));
        bool breathing = raging && IsBreathing(ai);
        guardSr.gameObject.SetActive(guarding);
        if (guarding)
        {
            guardSr.transform.localPosition = bossPos + new Vector3(0f, 0f, -0.03f);
            float gs = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 6f);
            guardSr.transform.localScale = new Vector3(b.w / 3f * gs, b.h / 3f * gs, 1f);
            guardSr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 1.5f) * 4f);
            Color gc = GuardColor;
            gc.a = 0.7f + 0.25f * pulse;
            guardSr.color = gc;
            c = Color.Lerp(Color.white, new Color(0.7f, 0.9f, 1f, 1f), 0.5f);
        }
        if (raging && breathing) c = Color.Lerp(Color.white, IsBeam(ai.attack) ? new Color(0.7f, 1f, 1f, 1f) : new Color(1f, 0.82f, 0.68f, 1f), 0.4f + 0.6f * pulse); // 炎の息：炎に照らされる（月光砲は青白い光）
        else if (raging) c = Color.Lerp(Color.white, new Color(1f, 0.25f, 0.2f, 1f), 0.35f + 0.45f * pulse);
        if ((ai.phase == BossAiState.Resting || ai.phase == BossAiState.Stunned) && alive) c = new Color(0.72f, 0.72f, 0.8f, 1f); // 休憩中・気絶中
        if (flashTime > 0f) c = Color.Lerp(c, new Color(1f, 1f, 0.6f, 1f), flashTime / 0.25f);
        if (dying) c = Color.Lerp(new Color(1f, 0.3f, 0.2f, 1f), Color.white, 0.5f + 0.5f * Mathf.Sin(Time.time * 40f));
        // 倒れたら消える：爆発の途中は残し、大爆発で一気に消す（爆発していない＝局面の読み込みなどは、ゆっくり消えていく）
        float alpha = alive || dying ? 1f
            : deathTime >= 0f ? Mathf.MoveTowards(bossSr.color.a, 0f, Time.deltaTime * 8f)
            : Mathf.MoveTowards(bossSr.color.a, 0f, dt * 1.2f);
        c.a = alpha;
        bossSr.color = c;
        ApplyMotion(b, alpha);
        UpdateStun(b, ai);

        // 向きの印（金棒）：ふだんは向いている側の端に置く。攻撃では大きく振る（UpdateWeapon）
        Vector2 dir = LocalDir(b.facingX, b.facingY);
        if (dir.sqrMagnitude < 0.01f) dir = Vector2.down;
        dir.Normalize();
        float baseAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        float swing = swingTime > 0f ? Mathf.Lerp(-80f, 80f, 1f - swingTime / 0.3f) : -35f + 6f * Mathf.Sin(Time.unscaledTime * 2.2f);
        Vector2 side = new Vector2(-dir.y, dir.x);
        Vector3 hand = body + (Vector3)(dir * (b.h * 0.5f - 0.35f)) + (Vector3)(side * (b.w * 0.5f - 0.3f)) + new Vector3(0f, 0f, -0.01f);
        UpdateWeapon(b, ai, alive, body, hand, baseAngle + swing, alpha);
        UpdateAura(b, ai, body, alive, dying, alpha);
    }

    // 予告の範囲（赤）・暴れ回りの次の 1 歩（橙）・攻撃が当たった瞬間（白っぽく光る）
    void UpdateCells(BossState b, BossAiState ai, float pulse, float dt)
    {
        foreach (SpriteRenderer sr in cellSr) sr.gameObject.SetActive(false);
        bool alive = b.hp > 0 && !b.dormant;
        bool beam = IsBeam(ai.attack); // 月光砲：放っている間の光は MoonFortressView

        if (alive && ai.phase == BossAiState.Telegraph && ai.hasCells)
        {
            // 予告の色：照準が駒を追う攻撃（弓）は追っている間は黄・固まったら赤。駒に当てない行動（出陣命令）は青。それ以外は赤
            BossAttackDef atk = BossAttacks.ById(ai.attack);
            Color warn = atk != null && atk.Retarget ? (ai.aim.locked ? AimLockColor : AimTrackColor) : atk != null && atk.Harmless ? HarmlessColor : WarnColor;
            float a = atk != null && atk.Retarget && !ai.aim.locked ? 0.2f + 0.15f * pulse : 0.28f + 0.3f * pulse;
            foreach (MatchSquare c in ai.cells) Paint(c, warn, a);
        }
        if (alive && !beam && IsBreathing(ai) && ai.cells != null)
        {
            // 炎の息：吐いている間は範囲じゅうに当たり判定があるので、濃い炎の色で光らせ続ける
            foreach (MatchSquare c in ai.cells) Paint(c, BreathColor, 0.6f + 0.15f * Mathf.Sin(Time.unscaledTime * 13f + c.x * 1.7f + c.y * 2.3f));
        }
        if (alive && ai.phase == BossAiState.Acting && ai.hasNext)
        {
            for (int dx = 0; dx < b.h; dx++)
            {
                for (int dy = 0; dy < b.w; dy++)
                {
                    MatchSquare c = new MatchSquare(ai.next.x + dx, ai.next.y + dy);
                    if (!b.Covers(c.x, c.y)) Paint(c, StepColor, 0.3f + 0.3f * pulse);
                }
            }
        }
        attackFlashTime = Mathf.Max(0f, attackFlashTime - dt);
        if (attackFlashTime > 0f && attackFlashCells != null)
        {
            foreach (MatchSquare c in attackFlashCells) Paint(c, FlashColor, 0.85f * (attackFlashTime / 0.3f));
        }
    }

    // 炎の息を吐いている途中か
    static bool IsBreathing(BossAiState ai)
    {
        if (ai.phase != BossAiState.Acting) return false;
        BossAttackDef atk = BossAttacks.ById(ai.attack);
        return atk != null && atk.IsBreath;
    }

    // 炎でなく光線を放ち続ける攻撃か（月王の月光砲）
    static bool IsBeam(string attack)
    {
        BossAttackDef atk = BossAttacks.ById(attack);
        return atk != null && atk.IsBreath && atk.NoEmbers;
    }

    // 月面要塞・天空要塞の番人が飛び立っていて、盤の上にいないか
    static bool IsFlying(BossState b) => b.moon != null && b.moon.airborne;

    // 武器（向きの印）を持つボスか：月面要塞の動力源・浮いている守護プログラムは持たない
    static bool HasWeapon(BossState b) => b.id != BossDefs.MoonCore.Id && b.id != BossDefs.MoonGuardian.Id;

    // 月面要塞の途中の階層の体（動力源・守護プログラム・番人）か
    static bool IsMoonBody(BossState b) => b != null && b.Def != null && b.Def.IsMoonBody;

    // ボスの絵を描いている位置（盤のローカル座標。浮いているぶんも含む。MoonFortressView のバリア・槍衾用）
    public Vector3 BodyPosition => bossPos + LiftOffset();

    // 攻撃・手下の名前を、ボスの難易度の呼び名に直す（黄鬼王なら「小赤鬼号令」→「小黄鬼号令」）
    static string TextOf(BossState b, string text) => b != null && b.Def != null ? b.Def.TextOf(text) : text;

    // このフレームに (x, y) を予告・攻撃の色で光らせているか（要塞の舞台の床は、光らせるマスを空ける。FortressView）
    public bool IsCellLit(int x, int y)
    {
        SpriteRenderer sr = cellSr[GameHelper.CalcPanelNum(x, y)];
        return sr != null && sr.gameObject.activeSelf;
    }

    // (x, y) の光が、攻撃のあとの消えかけか（月面要塞は、ここで床を戻す。光が消えきるまで床を外していると、下の盤が一瞬見えるので）
    public bool IsCellFading(int x, int y)
    {
        Color c = cellSr[GameHelper.CalcPanelNum(x, y)].color;
        return c.a < 0.6f && c.r == FlashColor.r && c.g == FlashColor.g && c.b == FlashColor.b;
    }

    void Paint(MatchSquare c, Color color, float alpha)
    {
        if (!BoardCells.InBounds(c.x, c.y)) return;
        SpriteRenderer sr = cellSr[GameHelper.CalcPanelNum(c.x, c.y)];
        sr.gameObject.SetActive(true);
        color.a = alpha;
        sr.color = color;
    }

    // 予告の「技の名前 ＋ 残り秒数」（範囲の中心。範囲を出さない予告・暴れ回りの間はボスの上）
    void UpdateLabel(BossState b, BossAiState ai, int secLeft, float pulse)
    {
        bool alive = b.hp > 0 && !b.dormant;
        BossAttackDef atk = BossAttacks.ById(ai.attack);
        bool stunned = IsStunned(b, ai);
        bool show = stunned, acting = false;
        Vector3 at = bossPos;
        if (alive && ai.phase == BossAiState.Telegraph && atk != null)
        {
            show = true;
            if (ai.hasCells && ai.cells.Count > 0)
            {
                Vector2 sum = Vector2.zero;
                foreach (MatchSquare c in ai.cells) sum += GameHelper.CalcPanelLocation(c.x, c.y);
                at = sum / ai.cells.Count;
                if (ai.hasNext && IsDash(ai.attack)) at = CenterOf(b, ai.next.x, ai.next.y); // 突進は通り道も範囲なので、行き先に出す
            }
        }
        else if (alive && ai.phase == BossAiState.Acting && atk != null)
        {
            show = true;
            acting = true;
        }
        if (!show)
        {
            label.gameObject.SetActive(false);
            return;
        }
        label.gameObject.SetActive(true);
        // 文字列は技・行動中か・残り秒が変わったときだけ作る（色と位置は毎フレーム）
        if (atk != labelAtk || acting != labelActing || stunned != labelStunned || secLeft != labelSec)
        {
            labelStunned = stunned;
            labelAtk = atk;
            labelActing = acting;
            labelSec = secLeft;
            string atkName = stunned ? "気絶" : TextOf(b, atk.Name);
            label.text = acting ? $"{atkName}中  <size=140%>{secLeft}</size>" : $"{atkName}  <size=140%>{secLeft}</size>";
            label.fontSize = IsMoonBody(b) && b.w == 1 ? 3.4f : 5.2f; // 番人は 1 マスで攻撃が速いので、盤を隠さないように小さく
        }
        bool light = OnLightFloor;
        if (light != labelLight)
        {
            labelLight = light;
            PaintOutline(label, light, new Color32(60, 0, 0, 255), 0.28f);
        }
        label.color = light ? Color.Lerp(LightFloorText, new Color(0.78f, 0.06f, 0.16f, 1f), pulse) : Color.Lerp(Color.white, new Color(1f, 0.85f, 0.3f, 1f), pulse);
        label.sortingOrder = TextOrder;
        label.transform.localPosition = new Vector3(Mathf.Clamp(at.x, -2.6f, 2.6f), at.y, -0.2f);
    }

    // 暴れ回りの次の 1 歩の矢印（ボスの中心から行き先の中心へ）。大魔王の進撃・跳躍と飛竜の突進は予告の間、行き先へ
    void UpdateStepArrow(BossState b, BossAiState ai)
    {
        bool moving = ai.phase == BossAiState.Acting || ai.phase == BossAiState.Telegraph;
        bool show = b.hp > 0 && !b.dormant && moving && !airborne && ai.hasNext && (ai.next.x != b.x || ai.next.y != b.y)
            && ai.attack != BossAttacks.MoonFire.Id && ai.attack != BossAttacks.MoonIce.Id && ai.attack != BossAttacks.MoonBolt.Id && ai.attack != BossAttacks.MoonForge.Id; // 番人の弾・幻影錬成：next は狙ったマスで、体は動かない
        stepArrow.gameObject.SetActive(show);
        if (!show) return;
        Vector3 from = CenterOf(b, b.x, b.y);
        Vector3 to = CenterOf(b, ai.next.x, ai.next.y);
        PlaceArrow(stepArrow, from, to, b.w == 1 ? 0.8f : 1.6f, StepColor);
    }

    // 照準（弓：予告の間、照準のマスに十字。軍銃兵：兵から照準のマスへの線と十字。追っている間は黄・固まったら赤で、マスも光る）と、
    // 軍銃兵が撃った瞬間の線
    void UpdateAims(BossState b, BossAiState ai, float pulse, float dt)
    {
        int n = 0, lines = 0;
        if (gameSystem.IsInTurn)
        {
            if (b.hp > 0 && ai.phase == BossAiState.Telegraph && ai.aim.active && ai.aim.hasCell)
            {
                PlaceReticle(n++, ai.aim.Cell, ai.aim.locked, 0.92f, pulse);
            }
            gameBoard.Pieces(boardPieces);
            foreach (GamePiece p in boardPieces)
            {
                if (p == null || !p.minion.Gunner || !p.minion.Aim.active || !p.minion.Aim.hasCell) continue;
                AimData aim = p.minion.Aim;
                PlaceReticle(n++, aim.Cell, aim.locked, 0.7f, pulse);
                if (aim.locked) Paint(aim.Cell, AimLockColor, 0.2f + 0.12f * pulse);
                Vector2 from = GameHelper.CalcPanelLocation(p.X, p.Y), to = GameHelper.CalcPanelLocation(aim.x, aim.y);
                if (lines >= aimLines.Count) aimLines.Add(NewSprite($"AimLine_{lines}", MagicSprites.Square, 13));
                Color lc = aim.locked ? AimLockColor : AimTrackColor;
                lc.a = aim.locked ? 0.7f : 0.3f;
                PlaceLine(aimLines[lines++], from, to, aim.locked ? 0.05f : 0.03f, lc);
            }
        }
        for (int i = n; i < reticles.Count; i++) reticles[i].gameObject.SetActive(false);
        for (int i = lines; i < aimLines.Count; i++) aimLines[i].gameObject.SetActive(false);

        shotFlashTime = Mathf.Max(0f, shotFlashTime - dt);
        shotLine.gameObject.SetActive(shotFlashTime > 0f);
        if (shotFlashTime > 0f) PlaceLine(shotLine, shotFrom, shotTo, 0.1f, new Color(1f, 0.95f, 0.7f, shotFlashTime / 0.25f));
    }

    void PlaceReticle(int index, MatchSquare cell, bool locked, float size, float pulse)
    {
        if (index >= reticles.Count) reticles.Add(NewSprite($"Reticle_{index}", MagicSprites.Reticle, 14));
        SpriteRenderer sr = reticles[index];
        sr.gameObject.SetActive(true);
        Vector2 at = GameHelper.CalcPanelLocation(cell.x, cell.y);
        sr.transform.localPosition = new Vector3(at.x, at.y, -0.15f);
        float s = locked ? size : size * (1f + 0.08f * Mathf.Sin(Time.unscaledTime * 8f + index));
        sr.transform.localScale = new Vector3(s, s, 1f);
        sr.transform.localRotation = Quaternion.Euler(0f, 0f, locked ? 0f : Time.unscaledTime * 40f % 360f);
        Color c = locked ? AimLockColor : AimTrackColor;
        c.a = locked ? 1f : 0.7f + 0.3f * pulse;
        sr.color = c;
    }

    // 正方形の絵を伸ばして、from から to への線にする
    static void PlaceLine(SpriteRenderer sr, Vector2 from, Vector2 to, float width, Color color)
    {
        sr.gameObject.SetActive(true);
        Vector2 d = to - from;
        Vector2 mid = (from + to) * 0.5f;
        sr.transform.localPosition = new Vector3(mid.x, mid.y, -0.13f);
        sr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        sr.transform.localScale = new Vector3(Mathf.Max(0.01f, d.magnitude), width, 1f);
        sr.color = color;
    }

    // 手下（小赤鬼・軍歩兵）の次の行き先の矢印（動く 1 秒前から）
    void UpdateMinionArrows()
    {
        int n = 0;
        if (gameSystem.IsInTurn)
        {
            gameBoard.Pieces(boardPieces);
            foreach (GamePiece p in boardPieces)
            {
                if (p == null || !p.minion.Active || !p.minion.Planned || !p.minion.HasTo) continue;
                if (n >= minionArrows.Count)
                {
                    SpriteRenderer sr = NewSprite($"MinionArrow_{n}", MagicSprites.BossArrow, 13);
                    minionArrows.Add(sr);
                }
                SpriteRenderer arrow = minionArrows[n++];
                arrow.gameObject.SetActive(true);
                Vector2 a = GameHelper.CalcPanelLocation(p.X, p.Y);
                Vector2 c = GameHelper.CalcPanelLocation(p.minion.ToX, p.minion.ToY);
                PlaceArrow(arrow, new Vector3(a.x, a.y, -0.1f), new Vector3(c.x, c.y, -0.1f), 0.8f, MinionArrowColor);
            }
        }
        for (int i = n; i < minionArrows.Count; i++) minionArrows[i].gameObject.SetActive(false);
    }

    static void PlaceArrow(SpriteRenderer sr, Vector3 from, Vector3 to, float size, Color color)
    {
        Vector3 d = to - from;
        float bob = 0.06f * Mathf.Sin(Time.unscaledTime * 8f);
        Vector3 dir = d.sqrMagnitude > 0.0001f ? d.normalized : Vector3.right;
        sr.transform.localPosition = (from + to) * 0.5f + dir * bob + new Vector3(0f, 0f, -0.12f);
        sr.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        sr.transform.localScale = new Vector3(size, size, 1f);
        color.a = 0.95f;
        sr.color = color;
    }

    // ------------------------------------------------------------
    //  一瞬の演出（GameSystem.BossEventRaised）
    // ------------------------------------------------------------

    void OnBossEvent(BossEvent e)
    {
        if (root == null) Build();
        if (root == null) return;
        switch (e.Type)
        {
            case BossEventType.Damaged when e.Source.kind == BossHitKind.Magic && e.Source.magic == RaidRules.BlackHoleId:
                // ブラックホールは 0.1 秒ごとに当たる：揺れ・光は弱く、数字は HolePopupHits 回分をまとめて出す
                shakeTime = Mathf.Max(shakeTime, 0.1f);
                flashTime = Mathf.Max(flashTime, 0.08f);
                holeDamage += e.Amount;
                if (++holeHits >= HolePopupHits || e.Hp <= 0)
                {
                    AddPopup($"-{holeDamage}", e.At, new Color(0.85f, 0.65f, 1f, 1f), 6.5f);
                    holeDamage = holeHits = 0;
                }
                nextHudRefresh = 0f;
                break;
            case BossEventType.Damaged:
                shakeTime = 0.3f;
                flashTime = 0.25f;
                AddPopup($"-{e.Amount}", e.At, new Color(1f, 0.95f, 0.4f, 1f), e.Source.skyfall ? 10f : 7f);
                if (e.Source.skyfall) OnSkyfallHit(gameSystem.Boss);
                nextHudRefresh = 0f;
                break;
            case BossEventType.Attack:
                attackFlashTime = 0.3f;
                attackFlashCells = e.Cells;
                OnBossAttack(gameSystem.Boss, e);
                break;
            case BossEventType.Step:
                OnBossStep(gameSystem.Boss, e);
                break;
            case BossEventType.Deployed:
                OnBossDeployed(gameSystem.Boss, e);
                break;
            case BossEventType.KingHit:
                AddPopup("-1", e.At, new Color(1f, 0.4f, 0.4f, 1f), 6f);
                kingHitTime = KingHitDuration;
                nextHudRefresh = 0f;
                break;
            case BossEventType.HitPiece:
                if (e.Result == BossEvent.Guarded) AddPopup("盾", e.At, new Color(0.6f, 0.9f, 1f, 1f), 4.5f);
                else if (e.Result == BossEvent.Invincible) AddPopup("無敵", e.At, MagicFx.InvincibleColor, 4.5f);
                break;
            case BossEventType.MinionSpawned when e.Piece is GamePiece moonPiece && PieceRules.IsMoonPiece(moonPiece.type):
                break; // 守護プログラム：現れる前から予告が出ている（MoonFortressView）
            case BossEventType.MinionSpawned:
                AddPopup(e.Piece is GamePiece mp ? TextOf(gameSystem.Boss, PieceNames.Full(mp.type)) : "手下", e.At, new Color(1f, 0.6f, 0.4f, 1f), 3.6f);
                break;
            case BossEventType.Guarded:
                AddPopup("防いだ！", e.At, new Color(0.6f, 0.9f, 1f, 1f), 5.5f);
                break;
            case BossEventType.GuardStart:
                OnBossGuard(gameSystem.Boss);
                AddPopup(gameSystem.Boss.Def != null && gameSystem.Boss.Def.IsMoon ? BossAttacks.NameOf(e.Attack) : "守備", new MatchSquare(gameSystem.Boss.x + gameSystem.Boss.h / 2, gameSystem.Boss.y + gameSystem.Boss.w / 2), new Color(0.6f, 0.9f, 1f, 1f), IsMoonBody(gameSystem.Boss) ? 5f : 7f);
                nextHudRefresh = 0f;
                break;
            case BossEventType.WingLost:
                AddPopup("翼を失った！", e.At, new Color(1f, 0.5f, 0.5f, 1f), 4.5f);
                break;
            case BossEventType.BreathStart:
                OnBreathStart(gameSystem.Boss, e);
                nextHudRefresh = 0f;
                break;
            case BossEventType.BreathEnd:
                OnBreathEnd(e);
                nextHudRefresh = 0f;
                break;
            case BossEventType.WallHit:
                AddPopup(e.Hp > 0 ? "-1" : "崩壊！", e.At, new Color(1f, 0.85f, 0.6f, 1f), e.Hp > 0 ? 4.5f : 5.5f);
                break;
            case BossEventType.GunnerShot:
            {
                // 軍銃兵が撃った瞬間：兵から照準のマスへ光の線
                Vector2 a = GameHelper.CalcPanelLocation(e.From.x, e.From.y), c = GameHelper.CalcPanelLocation(e.At.x, e.At.y);
                shotFrom = a;
                shotTo = c;
                shotFlashTime = 0.25f;
                attackFlashTime = 0.3f;
                attackFlashCells = new List<MatchSquare> { e.At };
                break;
            }
            case BossEventType.Defeated:
                StartDeathBlast(gameSystem.Boss);
                break;
            case BossEventType.FloorStart:
                // 要塞：新しい階層（盤の中央に階層の名前）
                AddPopup(FortressRules.FloorTitle(e.Hits, gameSystem.BossDefinition), new MatchSquare(4, 4), new Color(1f, 0.85f, 0.35f, 1f), 6.5f);
                nextHudRefresh = 0f;
                break;
            case BossEventType.FloorOpen:
                if (e.Cells != null && e.Cells.Count > 0) AddPopup(e.Hits == 4 && !gameSystem.Raid.moon ? "門が開いた！" : "出口が開いた！", e.Cells[e.Cells.Count / 2], new Color(0.5f, 1f, 1f, 1f), 5.5f);
                nextHudRefresh = 0f;
                break;
            case BossEventType.FloorProgress:
                if (BoardCells.InBounds(e.At.x, e.At.y)) AddPopup(gameSystem.Raid.moon ? e.Text : e.Text.Contains("スイッチ") ? "ON!" : "復活", e.At, new Color(1f, 0.95f, 0.5f, 1f), 4.5f);
                nextHudRefresh = 0f;
                break;
            // ---- 月面要塞（光や爆発は MoonFortressView）
            case BossEventType.MoonStun:
                AddPopup(e.Hits == MoonZoneKind.Ice ? "氷漬け" : "麻痺", e.At, e.Hits == MoonZoneKind.Ice ? new Color(0.7f, 0.95f, 1f, 1f) : new Color(1f, 0.95f, 0.4f, 1f), 4.5f);
                break;
            case BossEventType.MoonHeal:
                AddPopup("HP 全回復！", e.At, new Color(0.45f, 1f, 0.7f, 1f), 6f);
                nextHudRefresh = 0f;
                break;
            case BossEventType.MoonBarrier:
                AddPopup("バリア展開", e.At, new Color(0.5f, 1f, 0.95f, 1f), 6.5f);
                break;
            case BossEventType.MoonBarrierHit:
                AddPopup($"-{e.Amount}", e.At, new Color(0.5f, 1f, 0.95f, 1f), 6f);
                break;
            case BossEventType.MoonBarrierEnd:
                AddPopup(e.Locked ? "バリア破壊！" : "バリア消滅", e.At, new Color(0.5f, 1f, 0.95f, 1f), e.Locked ? 7f : 5f);
                break;
            case BossEventType.MoonWarp:
                ResetMotion(); // 現れたマスへ、滑らずにすぐ移る
                break;
        }
    }

    // ボスが倒れた：ボスのマスのあちこちで小さな爆発が続き（ボスは赤白に光って激しく揺れる）、DeathBlastAt 秒後に大爆発して消える（「討伐！」）
    void StartDeathBlast(BossState b)
    {
        if (b == null) return;
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        deathTime = 0f;
        int bx = b.x, by = b.y, w = b.w, h = b.h;
        // 月面要塞の途中の階層：盤上のボスはすぐに眠った月王に替わるので、倒れた体の絵を残して爆発させる
        bool body = b.Def != null && b.Def.IsMoonBody;
        string done = !body ? "討伐！" : b.id == BossDefs.MoonCore.Id ? "大破！" : "撃破！";
        if (body) LeaveDyingBody(b);
        for (int i = 0; i < DeathSparkSpots.Length; i++)
        {
            // ボスの占めるマス（x は段 h 枚・y は筋 w 枚。CenterOf と同じ）の隅と中央
            int x = bx + Mathf.RoundToInt(DeathSparkSpots[i].x * (h - 1));
            int y = by + Mathf.RoundToInt(DeathSparkSpots[i].y * (w - 1));
            Color color = i % 2 == 0 ? RuntimeUi.Hex(0xff3d00) : RuntimeUi.Hex(0xffd600);
            DOVirtual.DelayedCall(DeathSparkTimes[i], () =>
            {
                if (newPieceFx != null && root != null) newPieceFx.Impact(BoardWorld(GameHelper.CalcPanelLocation(x, y)), color);
            }, false).SetLink(gameObject);
        }
        DOVirtual.DelayedCall(DeathBlastAt, () =>
        {
            if (root == null) return;
            Vector3 center = BoardWorld(CenterOf(b, bx, by));
            if (newPieceFx != null)
            {
                newPieceFx.Explosion(center, 66f * Mathf.Max(w, h) * 1.5f);
                newPieceFx.Impact(center, Color.white);
            }
            AddPopup(done, new MatchSquare(bx + h / 2, by + w / 2), new Color(1f, 0.9f, 0.3f, 1f), 9f);
        }, false).SetLink(gameObject);
    }

    // 倒れた体の絵の写しを、大爆発まで震わせて、爆発と一緒に消す
    void LeaveDyingBody(BossState b)
    {
        SpriteRenderer sr = NewSprite("DyingBody", bossSr.sprite, bossSr.sortingOrder);
        Transform t = sr.transform;
        t.localPosition = bossSr.transform.localPosition;
        t.localRotation = bossSr.transform.localRotation;
        t.localScale = bossSr.transform.localScale;
        t.DOShakePosition(DeathBlastAt, 0.12f, 40, 90f, false, false).SetLink(sr.gameObject);
        sr.DOColor(new Color(1f, 0.45f, 0.35f, 1f), 0.06f).SetLoops(Mathf.CeilToInt(DeathBlastAt / 0.06f), LoopType.Yoyo).SetLink(sr.gameObject);
        sr.DOFade(0f, 0.15f).SetDelay(DeathBlastAt).SetLink(sr.gameObject).OnComplete(() => Destroy(sr.gameObject));
    }

    // 盤のローカル座標（root の中の位置）→ ワールド座標
    Vector3 BoardWorld(Vector3 local) => root != null ? root.TransformPoint(new Vector3(local.x, local.y, 0f)) : local;

    // 文字（技の名前・ダメージ）の描画順。宙に浮いているボスは駒より手前に描くので、浮いている間は文字もその手前に出す
    int TextOrder => hover > 0f ? AirOrder + 5 : 40;

    // 天空要塞は床が白いので、文字は濃い色に白い縁を付ける（明るい文字は床に溶ける）
    private static readonly Color LightFloorText = new Color(0.36f, 0.03f, 0.10f, 1f);
    bool OnLightFloor => gameSystem != null && gameSystem.Boss != null && gameSystem.Boss.moon != null && gameSystem.Boss.moon.skyFort > 0;

    // 文字の縁。白い床の上では、白い縁が字を細くするぶん、字を太らせる
    static void PaintOutline(TextMeshPro t, bool light, Color32 dark, float width)
    {
        t.outlineColor = light ? new Color32(255, 255, 255, 255) : dark;
        t.outlineWidth = light ? 0.2f : width;
        t.fontMaterial.SetFloat(ShaderUtilities.ID_FaceDilate, light ? 0.3f : 0f);
        t.UpdateMeshPadding();
    }

    void AddPopup(string text, MatchSquare at, Color color, float size)
    {
        if (!BoardCells.InBounds(at.x, at.y)) return;
        GameObject obj = new GameObject("BossPopup", typeof(RectTransform));
        obj.transform.SetParent(root, false);
        TextMeshPro t = obj.AddComponent<TextMeshPro>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        bool light = OnLightFloor;
        t.color = light ? Color.Lerp(color, LightFloorText, 0.6f) : color;
        PaintOutline(t, light, new Color32(30, 0, 0, 255), 0.3f);
        t.sortingLayerID = layer;
        t.sortingOrder = TextOrder + 5;
        t.rectTransform.sizeDelta = new Vector2(4f, 1f);
        Vector2 p = GameHelper.CalcPanelLocation(at.x, at.y);
        Popup popup = new Popup { Text = t, From = new Vector3(p.x, p.y + 0.2f, -0.3f), Life = 0.9f };
        t.transform.localPosition = popup.From;
        popups.Add(popup);
    }

    void UpdatePopups(float dt)
    {
        for (int i = popups.Count - 1; i >= 0; i--)
        {
            Popup p = popups[i];
            p.Age += dt;
            float t = Mathf.Clamp01(p.Age / p.Life);
            if (p.Text != null)
            {
                p.Text.transform.localPosition = p.From + new Vector3(0f, 0.7f * (1f - (1f - t) * (1f - t)), 0f);
                Color c = p.Text.color;
                c.a = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
                p.Text.color = c;
            }
            if (t < 1f) continue;
            if (p.Text != null) Destroy(p.Text.gameObject);
            popups.RemoveAt(i);
        }
    }

    // ------------------------------------------------------------
    //  ボスのパネル
    // ------------------------------------------------------------

    private bool hudEndless;         // 自由練習で、HP を無限と書いてあるか
    private string fortressHudKey;   // 要塞の階層のパネルに今書いてある内容（同じなら作り直さない。null = 書いていない）

    // 要塞の第 1〜4 階層（大魔王が眠っている間）：ボスのパネルに、階層の名前・目標・使える力を出す。出したら true。
    // 第 5 階層になったら、ふつうのボスのパネルを最初から書き直す
    bool RefreshFortressHud(BossState b)
    {
        RaidState r = gameSystem.Raid;
        if (gameSystem.TutorialFoeless)
        {
            RefreshEmptyHud(b, r);
            return true;
        }
        if (!gameSystem.IsFortress || !b.dormant || r == null)
        {
            if (fortressHudKey != null)
            {
                fortressHudKey = null;
                hudShown = false;
            }
            return false;
        }
        BossDef def = b.Def;
        string objective = FortressRules.Objective(r, def);
        int max = def.KingMaxHits;
        string key = $"{r.floor}|{objective}|{r.kingHits}|{max}|{b.maxHp}";
        if (key == fortressHudKey) return true;
        fortressHudKey = key;
        hudShown = false;

        headerText.text = $"【{def.Name}】 {FortressRules.FloorTitle(r.floor, def)}";
        hpText.text = $"{def.PieceName} HP {b.maxHp}（第 {FortressRules.BossFloor} 階層で待つ）";
        hpFill.rectTransform.anchorMax = new Vector2(1f, 1f);
        hpFill.rectTransform.offsetMax = new Vector2(-2f, -2f);
        hpFill.color = RuntimeUi.Hex(def.Color);
        stateText.text = FortressRules.ExitOpen(r) ? $"<color=#80FFFF>{objective}</color>" : $"<color=#FFD54A>{objective}</color>";

        SetKingHp(max - r.kingHits, max);

        StringBuilder sb = hudBuilder;
        sb.Clear();
        if (r.moon)
        {
            AppendMoonHelp(sb, r);
            listText.text = sb.ToString();
            return true;
        }
        string Mark(bool ok) => ok ? "<color=#69F0AE>○</color>" : "<color=#FF8A80>×</color>";
        bool forge = FortressRules.ForgeBlockReason(r.floor) == null;
        bool someMagic = r.floor >= FortressRules.MagicFloor;
        sb.Append("<color=#B0B0BC>使える力：</color>持ち駒 ").Append(Mark(true))
          .Append("　錬成 ").Append(Mark(forge))
          .Append("　魔法 ").Append(Mark(someMagic)).Append(someMagic && r.floor < FortressRules.BossFloor ? "（剣・ワープ）" : "").Append('\n');
        sb.Append("<color=#B0B0BC>番兵：3 秒ごとに十字に 1 マス動いて襲ってくる。一撃で倒せる</color>\n");
        sb.Append("<color=#B0B0BC>持ち駒（倒した番兵の歩など）は錬成メニューから置ける（無料）</color>");
        listText.text = sb.ToString();
        return true;
    }

    // 月面要塞・天空要塞の第 1〜4 階層の説明（攻撃の一覧の場所に出す）
    void AppendMoonHelp(StringBuilder sb, RaidState r)
    {
        const string Gray = "<color=#B0B0BC>", End = "</color>";
        if (gameSystem.Boss.Def != null && gameSystem.Boss.Def.IsSkyFort)
        {
            sb.Append(Gray).Append("使える力：").Append(End).Append("魔法・錬成・持ち駒 <color=#69F0AE>すべて ○</color>\n");
            sb.Append(Gray).Append(SkyRules.FloorHelp(r)).Append(End);
            return;
        }
        if (FortressRules.ExitOpen(r))
        {
            sb.Append(Gray).Append("出口の右の <color=#69F0AE>回復アイテム</color>：王将の HP が全回復し、超常魔法をもう一度使える").Append(End);
            return;
        }
        sb.Append(Gray).Append("使える力：").Append(End).Append("魔法・錬成・持ち駒 <color=#69F0AE>すべて ○</color>\n");
        int bits = MoonRules.BitsOn(r.floor);
        sb.Append(Gray).Append($"盤の外のビット {bits} 体：錬成した駒（いなければ王将）を狙う。照準は当たる {MoonRules.BitLockSec:0} 秒前に止まる").Append(End).Append('\n');
        string foe = r.floor == 1 ? "巨人型（HP 3）：縦に動いて踏みつけ、3×3 のボムを投げる"
            : r.floor == 2 ? "守護プログラム：剣・狙撃手・盾・槍。動力源を壊すと止まる"
            : r.floor == 3 ? "床に当てない隕石は、ダメージ 2 倍"
            : r.switches == 0 ? "竜王型・竜馬型：光る線の上を走ってくる（一撃で倒せる）"
            : "番人：剣・槍・突進・炎・氷・雷。盾を構えている間はダメージが入らない";
        sb.Append(Gray).Append(foe).Append(End);
    }

    // 自由練習の「だれもいない」：ボスのパネルには、相手がいないことと王将の HP だけを出す
    void RefreshEmptyHud(BossState b, RaidState r)
    {
        string key = $"empty|{r?.kingHits}";
        if (key == fortressHudKey) return;
        fortressHudKey = key;
        hudShown = false;
        headerText.text = "【自由練習】 相手なし";
        hpText.text = "";
        hpFill.rectTransform.anchorMax = new Vector2(0f, 1f);
        hpFill.rectTransform.offsetMax = new Vector2(0f, -2f);
        stateText.text = "<color=#69F0AE>ボスはいません</color>";
        int max = b.Def.KingMaxHits;
        SetKingHp(max - (r != null ? r.kingHits : 0), max);
        listText.text = "<color=#B0B0BC>好きなだけ、魔法と錬成を試せます。「練習の設定」で相手やフィールドを選べます。</color>";
    }

    // 王将の HP のバー：HP（KingMaxHits − 被弾の回数）の割合で縮め、1 ずつ区切る。残り 1 で赤
    void SetKingHp(int hp, int max)
    {
        if (kingHpBar == null || kingHpFill == null) return;
        max = Mathf.Max(1, max);
        hp = Mathf.Clamp(hp, 0, max);
        if (kingText != null) kingText.text = "王将";
        float rate = (float)hp / max;
        kingHpFill.enabled = hp > 0;
        kingHpFill.rectTransform.anchorMax = new Vector2(rate, 1f);
        kingHpFill.rectTransform.offsetMax = new Vector2(-2f, -2f);
        kingFillColor = hp <= 1 ? RuntimeUi.Hex(0xff1744) : Color.Lerp(RuntimeUi.Hex(0xffc400), RuntimeUi.Hex(0x66bb6a), rate);
        if (kingHitTime <= 0f) kingHpFill.color = kingFillColor;
        if (kingHpText != null) kingHpText.text = $"HP {hp} / {max}";

        // 区切り（max − 1 本）。数が変わったときだけ作り直す
        if (kingHpTicks.Count != max - 1)
        {
            foreach (Image t in kingHpTicks) if (t != null) Destroy(t.gameObject);
            kingHpTicks.Clear();
            for (int i = 1; i < max; i++)
            {
                GameObject obj = new GameObject("Tick", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                obj.transform.SetParent(kingHpBar.transform, false);
                Image img = obj.GetComponent<Image>();
                img.color = RuntimeUi.WithAlpha(RuntimeUi.ArcadeInk, 0.9f);
                img.raycastTarget = false;
                RectTransform rt = img.rectTransform;
                rt.anchorMin = new Vector2((float)i / max, 0f);
                rt.anchorMax = new Vector2((float)i / max, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(2f, 0f);
                kingHpTicks.Add(img);
            }
            if (kingHpText != null) kingHpText.transform.SetAsLastSibling(); // 数字は区切りの上
        }
    }

    const float KingHitDuration = 0.45f;

    // 王将が攻撃を受けた：HP のバーを揺らして白く光らせる
    void UpdateKingHit(float dt)
    {
        if (kingHpBar == null) return;
        RectTransform rt = kingHpBar.rectTransform;
        if (!kingBarPosSaved)
        {
            kingBarPos = rt.anchoredPosition;
            kingBarPosSaved = true;
        }
        if (kingHitTime <= 0f) return;
        kingHitTime = Mathf.Max(0f, kingHitTime - dt);
        float k = kingHitTime / KingHitDuration;
        rt.anchoredPosition = kingBarPos + new Vector2(Mathf.Sin(Time.unscaledTime * 80f), Mathf.Cos(Time.unscaledTime * 65f) * 0.5f) * 6f * k;
        if (kingHpFill != null) kingHpFill.color = Color.Lerp(kingFillColor, Color.white, k);
        if (kingHitTime <= 0f) rt.anchoredPosition = kingBarPos;
    }

    void RefreshHud(BossState b, BossAiState ai, int secLeft)
    {
        if (RefreshFortressHud(b)) return;
        BossDef def = b.Def;
        string name = def != null ? def.PieceName : "ボス";
        bool first = !hudShown;
        hudShown = true;
        bool defChanged = first || def != hudDef;
        hudDef = def;
        if (defChanged)
        {
            // 要塞は第 5 階層の名前を肩書きにする
            string title = def != null && def.IsFortress ? FortressRules.FloorTitle(def.IsMoonBody && gameSystem.Raid != null ? gameSystem.Raid.floor : FortressRules.BossFloor, def) : def != null ? def.Title : null;
            if (def != null && !def.IsShogiBoss && def.HasLevels) title = $"{(def.AuraColor != 0 ? $"<color=#{def.AuraColor:X6}>{KishiLevels.Label(def.Level)}</color>" : KishiLevels.Label(def.Level))}　{title}"; // 難易度
            headerText.text = !string.IsNullOrEmpty(title) ? $"【ボス】 {name}　<size=70%>{title}</size>" : $"【ボス】 {name}";
            if (def != null && def.IsMoonBody && gameSystem.Raid != null) headerText.text = $"【{def.Name}】 {FortressRules.FloorTitle(gameSystem.Raid.floor, def)}\n"; // 第 1・4 階層の始め（RefreshFortressHud）とそろえる
        }

        bool endless = gameSystem.TutorialBossEndless;
        if (first || b.hp != hudHp || b.maxHp != hudMaxHp || endless != hudEndless)
        {
            hudEndless = endless;
            hudHp = b.hp;
            hudMaxHp = b.maxHp;
            hpText.text = endless ? "HP 無限（トレーニング）" : $"HP {Mathf.Max(0, b.hp)} / {b.maxHp}";
            float rate = b.maxHp > 0 ? Mathf.Clamp01((float)b.hp / b.maxHp) : 0f;
            hpFill.rectTransform.anchorMax = new Vector2(rate, 1f);
            hpFill.rectTransform.offsetMax = new Vector2(-2f, -2f);
            hpFill.color = Color.Lerp(RuntimeUi.Hex(0xffc400), RuntimeUi.Hex(0xff1744), rate);
        }

        BossAttackDef atk = BossAttacks.ById(ai.attack);
        int soldiers = gameSystem.RequiredMinionsLeft; // 大将軍：倒さないと勝てない兵（軍歩兵・軍銃兵）の残り
        bool dead = b.hp <= 0;
        bool timeStopped = gameSystem.IsTimeStopped;
        bool resting = gameSystem.IsTutorialBossResting;
        if (defChanged || resting != hudResting || dead != hudDead || soldiers != hudSoldiers || timeStopped != hudTimeStopped
            || ai.phase != hudPhase || ai.attack != hudAttack || secLeft != hudSecLeft)
        {
            hudDead = dead;
            hudSoldiers = soldiers;
            hudTimeStopped = timeStopped;
            hudResting = resting;
            hudPhase = ai.phase;
            hudAttack = ai.attack;
            hudSecLeft = secLeft;
            if (dead) stateText.text = soldiers > 0 ? $"<color=#FFD54A>{name}は倒れた！ 残りの兵 {soldiers} 体を全滅させよう</color>" : "討伐成功！";
            else if (timeStopped) stateText.text = "時間停止中";
            else if (resting) stateText.text = "<color=#69F0AE>練習中：ボスは動きません</color>"; // チュートリアル
            else if (def != null && def.IsMoonBody && def.Attacks.Length == 0) stateText.text = $"<color=#FFD54A>{FortressRules.Objective(gameSystem.Raid, def)}</color>"; // 動力源は攻撃しない
            else if (ai.phase == BossAiState.Telegraph && atk != null) stateText.text = $"<color=#FF8A80>「{TextOf(b, atk.Name)}」まで {secLeft} 秒</color>";
            else if (ai.phase == BossAiState.Acting && atk != null) stateText.text = $"<color=#FF8A80>「{TextOf(b, atk.Name)}」中　残り {secLeft} 秒</color>";
            else if (ai.phase == BossAiState.Stunned) stateText.text = $"<color=#69F0AE>気絶中！ 攻撃のチャンス</color>　あと {secLeft} 秒";
            else if (ai.phase == BossAiState.Resting) stateText.text = $"<color=#69F0AE>攻撃のチャンス！</color>　あと {secLeft} 秒";
            else stateText.text = $"次の攻撃の予告まで {secLeft} 秒";
        }

        RaidState raid = gameSystem.Raid;
        int max = def != null ? def.KingMaxHits : 3;
        int hits = raid != null ? raid.kingHits : 0;
        if (first || max != hudKingMax || hits != hudKingHits)
        {
            hudKingMax = max;
            hudKingHits = hits;
            SetKingHp(max - hits, max);
        }

        // 一覧の「▶」は今の攻撃だけに付くので、予告・行動中の攻撃（なければ null）と残りの兵（出すときだけ）を比べる
        string current = !dead && (ai.phase == BossAiState.Telegraph || ai.phase == BossAiState.Acting) ? ai.attack : null;
        int listSoldiers = def != null && def.MinionsOutliveBoss ? soldiers : 0;
        if (defChanged || current != hudListCurrent || listSoldiers != hudListSoldiers)
        {
            hudListCurrent = current;
            hudListSoldiers = listSoldiers;
            StringBuilder sb = hudBuilder;
            sb.Clear();
            if (def != null && def.IsMoonBody)
            {
                AppendMoonHelp(sb, gameSystem.Raid);
                listText.text = sb.ToString(); // 体当たりの操作は右の「操作方法」にも出ているので、行があふれないように省く
                return;
            }
            else if (def != null)
            {
                // 左の列の幅に収まるように、攻撃の名前を続けて並べる。予告・行動中の攻撃は「▶」を付けて赤くし、次の行にその範囲と予告の秒数
                // （ほかの攻撃の範囲はルール説明の「討伐任務」のページにある）
                BossAttackDef currentAtk = null;
                bool firstName = true;
                sb.Append("<color=#B0B0BC>攻撃：</color>");
                foreach (BossAttackEntry entry in def.Attacks)
                {
                    BossAttackDef a = BossAttacks.ById(entry.Id);
                    if (a == null) continue;
                    bool isCurrent = current != null && current == a.Id;
                    if (isCurrent) currentAtk = a;
                    if (!firstName) sb.Append("<color=#6A6A78>・</color>");
                    firstName = false;
                    sb.Append(isCurrent ? $"<color=#FF8A80><b>▶{def.TextOf(a.Name)}</b></color>" : $"<color=#E0E0E8>{def.TextOf(a.Name)}</color>");
                }
                sb.Append('\n');
                if (currentAtk != null)
                {
                    float teleSec = gameSystem.BossTelegraphSec(def, currentAtk);
                    string tele = teleSec > 0f ? $"予告 {teleSec:0.#} 秒" : "予告なし";
                    sb.Append($"<color=#FF8A80>{def.TextOf(currentAtk.Summary)}（{tele}）</color>\n");
                }
                if (def.MinionsOutliveBoss) sb.Append($"<color=#FFD54A>勝ち：HP 0 ＋ 兵の全滅（残り {soldiers} 体。防壁は残ってよい）</color>\n");
            }
            SeatKeys keys = gameSystem.KeysOf(PlayerType.Player1);
            string attack = keys != null && keys.DirectKing ? $"{keys.AttackLabel} を押しながら敵の方へ：王将の体当たり" : "駒をボスのマスへ動かすと攻撃（駒は元のマスへ戻る）";
            sb.Append($"<color=#B0B0BC>{attack}</color>");
            listText.text = sb.ToString();
        }
    }
}

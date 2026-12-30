using System.Collections.Generic;
using UnityEngine;
using TMPro;
using DG.Tweening;

// 月面要塞（BossDefs.YousaiExHard。Match/MoonFortressEngine.cs）の盤上の表示。
//  ・盤の外の 4 つの角のビットと、その照準（追っている間は黄・止まったら赤。当たる瞬間に向けて輪が縮む）
//  ・予告つきの攻撃（MoonState.shots）：範囲・投げられたボム・竜の走る線・現れる守護プログラム・番人の弾・細光線
//  ・氷漬け・電流のマスと、動けなくなった駒の印 ／ 出口と回復アイテム ／ 動力源の光と、壊れたあとの残骸
//  ・第 3 階層の大空洞（真っ暗な空）と、回り続ける床・中央に現れた床
//  ・月王の月光砲・バリア、番人の槍衾・一閃・ワープ・飛び立ち
// 毎フレーム MoonState を読んで描く（局面の読み込み・棋譜の再生でもそのまま合う）。撃った瞬間・着弾などの一瞬の演出だけ BossEventRaised で受ける。
//  ・天空要塞（Match/SkyFortressEngine.cs）も同じ表示を使う：青空と雲・浮いた床の縁・天使の降臨・矢・めった斬り・王将の上を飛び回る番人（光は金）
// 体の動きと武器は BossView が受け持つ。GameSystem.SetupRaid が月面要塞の対局のときに作る（シーンには置かない）
[DefaultExecutionOrder(102)]
public class MoonFortressView : MonoBehaviour
{
    public const float IslandMoveSec = 0.45f;   // 回る床が 1 マス動くのにかける秒数（乗っている駒も同じ動き。GameSystem.RidePiece）
    public const Ease IslandEase = Ease.InOutSine;

    public static readonly Color HoloColor = RuntimeUi.Hex(0x3ffbe6);
    private static readonly Color SkyGold = RuntimeUi.Hex(0xffca28);
    private static readonly Color WarnColor = RuntimeUi.Hex(0xff1744);
    private static readonly Color BombColor = RuntimeUi.Hex(0xff6d00);
    private static readonly Color SlideColor = RuntimeUi.Hex(0xff9100);
    private static readonly Color TrackColor = RuntimeUi.Hex(0xffd600);
    private static readonly Color FireColor = RuntimeUi.Hex(0xff6d00);
    private static readonly Color IceColor = RuntimeUi.Hex(0x8fe3ff);
    private static readonly Color ShockColor = RuntimeUi.Hex(0xffee58);
    private static readonly Color HealColor = RuntimeUi.Hex(0x69f0ae);
    private static readonly Color LaserColor = RuntimeUi.Hex(0x18ffff);

    private const int FxOrder = 121;       // 弾・ビット（駒・移動中の駒より手前。BossView.Motion.cs の AirOrder のすぐ上）
    private const float BombFlyRate = 0.55f; // ボム：投げてから爆発までのうち、飛んでいる割合

    private GameSystem gameSystem;
    private GameBoard gameBoard;
    private BossView bossView;
    private TMP_FontAsset font;
    private Transform root;
    private BossAttackFx fx;
    private int layer, baseOrder;
    private float clock;                   // 時間停止中・一時停止中は止まる時計（ゆらめき用）

    // 毎フレーム、使った数だけ出す絵の束
    private sealed class Pool
    {
        private readonly List<SpriteRenderer> list = new List<SpriteRenderer>();
        private readonly MoonFortressView view;
        private readonly string name;
        private readonly System.Func<Sprite> sprite;
        private readonly int order;
        private readonly float z;
        private int used;

        public Pool(MoonFortressView view, string name, System.Func<Sprite> sprite, int order, float z)
        {
            this.view = view;
            this.name = name;
            this.sprite = sprite;
            this.order = order;
            this.z = z;
            view.pools.Add(this);
        }

        public void Begin() => used = 0;

        public SpriteRenderer Put(Vector2 at, float sx, float sy, float angle, Color color)
        {
            if (used >= list.Count) list.Add(view.NewSprite($"{name}_{used}", sprite != null ? sprite() : null, order, z));
            SpriteRenderer sr = list[used++];
            if (!sr.gameObject.activeSelf) sr.gameObject.SetActive(true);
            sr.transform.localPosition = new Vector3(at.x, at.y, z);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            sr.transform.localScale = new Vector3(sx, sy, 1f);
            sr.color = color;
            return sr;
        }

        public void End()
        {
            for (int i = used; i < list.Count; i++) if (list[i].gameObject.activeSelf) list[i].gameObject.SetActive(false);
        }
    }

    private readonly List<Pool> pools = new List<Pool>();
    private Pool warnCells, tiles, ice, sparks, lines, glows, underGlows, reticles, rings, bombs, ghosts, scans, arrows, stunIce, stunSparks, bands, bandCores, spears;

    private readonly bool[] lit = new bool[BoardCells.Size * BoardCells.Size];          // 前のフレームに予告の色で光らせたマス
    private readonly float[] cellAlpha = new float[BoardCells.Size * BoardCells.Size];  // このフレームの予告の濃さ（重なったら濃いほう）
    private readonly Color[] cellColor = new Color[BoardCells.Size * BoardCells.Size];
    private readonly List<GamePiece> pieces = new List<GamePiece>();
    private readonly Dictionary<int, GamePiece> bySerial = new Dictionary<int, GamePiece>();

    private readonly SpriteRenderer[] bitSr = new SpriteRenderer[4];
    private readonly float[] bitAlpha = new float[4];
    private readonly float[] bitAngle = new float[4];

    private SpriteRenderer cavern, plate, centerPlate, wreck, barrier, barrierScan, portal, portalCore, portalHole, itemHole, itemGlow, itemHeart, coreGlow, coreCrack;
    private readonly List<SpriteRenderer> cavernGrid = new List<SpriteRenderer>();
    private readonly List<SpriteRenderer> cavernDust = new List<SpriteRenderer>();
    private TextMeshPro barrierText;
    private SpriteRenderer exitDoor;
    private int barrierShown = -1;
    private Tween plateTween;

    // 天空要塞：青空のマス・浮いた床の下の縁・雲と、飛び回る番人の絵・影
    private const int CloudCount = 11;
    private static readonly Color AirNear = new Color(0.42f, 0.76f, 0.97f, 1f), AirFar = new Color(0.12f, 0.42f, 0.82f, 1f), StoneColor = RuntimeUi.Hex(0x9db4c7);
    private readonly SpriteRenderer[] airSr = new SpriteRenderer[BoardCells.Size * BoardCells.Size];
    private readonly SpriteRenderer[] cliffSr = new SpriteRenderer[BoardCells.Size * BoardCells.Size];
    private readonly List<SpriteRenderer> cloudSr = new List<SpriteRenderer>();
    private SpriteRenderer flyer, flyerShadow;
    private Vector2 flyerPos;
    private bool skyFort;

    // 攻撃・出口・床などの光の色（月面要塞はターコイズ・天空要塞は金）
    private Color Theme => skyFort ? SkyGold : HoloColor;
    public static Color ThemeOf(BossState b) => b != null && b.moon != null && b.moon.skyFort > 0 ? SkyGold : HoloColor;

    // 攻撃 id の演出をこの表示が受け持つか（BossView は武器の振りだけを受け持つ）
    public static bool Owns(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        BossAttackDef atk = BossAttacks.ById(id);
        return atk != null ? atk.IsMoon : MoonRules.AttackName(id) != null;
    }

    // (x, y) を予告の色で光らせているか（FortressView が、光らせるマスの床を外す）
    public bool IsCellLit(int x, int y) => root != null && root.gameObject.activeSelf && lit[GameHelper.CalcPanelNum(x, y)];

    void Start()
    {
        gameSystem = FindAnyObjectByType<GameSystem>();
        gameBoard = FindAnyObjectByType<GameBoard>();
        bossView = FindAnyObjectByType<BossView>();
        font = RuntimeUi.LoadFont();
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
        if (root != null || gameBoard == null) return;
        GameObject boardImage = GameObject.Find("BoardImage");
        SpriteRenderer bi = boardImage != null ? boardImage.GetComponent<SpriteRenderer>() : null;
        layer = bi != null ? bi.sortingLayerID : 0;
        baseOrder = bi != null ? bi.sortingOrder : 0;
        root = new GameObject("MoonFortressView").transform;
        root.SetParent(gameBoard.transform, false);
        root.localPosition = Vector3.zero;
        fx = root.gameObject.AddComponent<BossAttackFx>();
        fx.Init(layer, baseOrder + 2);

        // 大空洞：盤の色分けの上・マスの表示（BoardCellView。z = -0.02）の下（SkyView・FortressView の床と同じ高さ）
        cavern = NewSprite("Cavern", MagicSprites.Square, baseOrder, -0.0121f);
        cavern.transform.localScale = new Vector3(BoardCells.Size, BoardCells.Size, 1f);
        cavern.color = new Color(0.006f, 0.03f, 0.045f, 1f);
        for (int i = 0; i < 26; i++) cavernDust.Add(NewSprite($"Dust_{i}", MagicSprites.Glow, baseOrder, -0.0123f));
        for (int i = 1; i < BoardCells.Size; i++)
        {
            float at = i - BoardCells.Size * 0.5f;
            foreach (bool vertical in new[] { true, false })
            {
                SpriteRenderer g = NewSprite("Grid", MagicSprites.Square, baseOrder, -0.0125f);
                g.transform.localPosition = new Vector3(vertical ? at : 0f, vertical ? 0f : at, -0.0125f);
                g.transform.localScale = vertical ? new Vector3(0.02f, BoardCells.Size, 1f) : new Vector3(BoardCells.Size, 0.02f, 1f);
                g.color = WithAlpha(Theme, 0.1f);
                cavernGrid.Add(g);
            }
        }
        BuildAir();
        plate = NewSprite("Island", MagicSprites.MoonPlate, baseOrder, -0.014f);
        centerPlate = NewSprite("CenterFloor", MagicSprites.MoonPlate, baseOrder, -0.0135f);
        wreck = NewSprite("Wreck", MagicSprites.MoonWreck, 8, -0.04f);
        wreck.transform.localScale = new Vector3(2f, 2f, 1f);
        coreGlow = NewSprite("CoreGlow", MagicSprites.Glow, 11, -0.06f);
        coreCrack = NewSprite("CoreCrack", MagicSprites.GroundCrack, 12, -0.061f);

        portalHole = NewSprite("ExitCell", MagicSprites.Square, baseOrder + 3, -0.0203f);
        itemHole = NewSprite("ItemCell", MagicSprites.Square, baseOrder + 3, -0.0203f);
        portal = NewSprite("Exit", MagicSprites.CircleWhite, baseOrder + 4, -0.021f);
        portalCore = NewSprite("ExitGlow", MagicSprites.Glow, baseOrder + 4, -0.0205f);
        exitDoor = NewSprite("ExitDoor", MagicSprites.DoorOpen, baseOrder + 4, -0.022f);
        itemGlow = NewSprite("ItemGlow", MagicSprites.Glow, baseOrder + 4, -0.0205f);
        itemHeart = NewSprite("Item", MagicSprites.Heart, 9, -0.05f);

        barrier = NewSprite("Barrier", MagicSprites.GuardRing, 122, -0.08f);
        barrierScan = NewSprite("BarrierScan", MagicSprites.MoonScan, 122, -0.081f);
        barrierText = NewText("BarrierText", 4f, 123);

        for (int i = 0; i < bitSr.Length; i++)
        {
            bitSr[i] = NewSprite($"OuterBit_{MoonRules.CornerNames[i]}", MagicSprites.MoonBit, FxOrder, -0.2f);
            bitAngle[i] = AngleOf(-BitPos(i));
        }

        tiles = new Pool(this, "Tile", () => MagicSprites.Square, baseOrder + 2, -0.0186f);
        ice = new Pool(this, "Ice", () => MagicSprites.MoonIce, baseOrder + 2, -0.0187f);
        sparks = new Pool(this, "Shock", () => MagicSprites.MoonSpark, baseOrder + 2, -0.0188f);
        warnCells = new Pool(this, "Warn", () => MagicSprites.Square, baseOrder + 3, -0.021f);
        bands = new Pool(this, "Laser", () => MagicSprites.Square, 9, -0.05f);
        bandCores = new Pool(this, "LaserLight", () => MagicSprites.Square, 13, -0.07f);
        underGlows = new Pool(this, "HoloGlow", () => MagicSprites.Glow, 9, -0.045f);
        ghosts = new Pool(this, "Ghost", null, 10, -0.05f);
        scans = new Pool(this, "Scan", () => MagicSprites.MoonScan, 11, -0.055f);
        stunIce = new Pool(this, "Frozen", () => MagicSprites.MoonIce, 13, -0.1f);
        stunSparks = new Pool(this, "Shocked", () => MagicSprites.MoonSpark, 13, -0.1f);
        spears = new Pool(this, "Spears", () => MagicSprites.SpearFace, 13, -0.1f);
        arrows = new Pool(this, "Arrow", () => MagicSprites.BossArrow, 13, -0.12f);
        lines = new Pool(this, "AimLine", () => MagicSprites.Square, 118, -0.13f);
        rings = new Pool(this, "Ring", () => MagicSprites.CircleWhite, 118, -0.14f);
        reticles = new Pool(this, "Reticle", () => MagicSprites.Reticle, 119, -0.15f);
        glows = new Pool(this, "Glow", () => MagicSprites.Glow, FxOrder, -0.19f);
        bombs = new Pool(this, "Bomb", () => MagicSprites.Bomb, FxOrder + 1, -0.21f);
    }

    // 天空要塞の空：陣地の色分け（z = -0.01）の上、床（FortressView。z = -0.012）の下。上から 空 → 雲 → 床の下の縁 の順に重ねる
    void BuildAir()
    {
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                int i = GameHelper.CalcPanelNum(x, y);
                Vector2 at = GameHelper.CalcPanelLocation(x, y);
                airSr[i] = NewSprite($"Air_{x}_{y}", MagicSprites.Square, baseOrder, -0.0104f);
                Place(airSr[i], at, 1f, 0f, Color.white);
                airSr[i].gameObject.SetActive(false);
                cliffSr[i] = NewSprite($"Cliff_{x}_{y}", MagicSprites.Square, baseOrder, -0.0114f);
                cliffSr[i].transform.localPosition = new Vector3(at.x, at.y + 0.41f, -0.0114f);
                cliffSr[i].transform.localScale = new Vector3(0.97f, 0.2f, 1f);
                cliffSr[i].color = RuntimeUi.Hex(0x8aa6be);
                cliffSr[i].gameObject.SetActive(false);
            }
        }
        for (int i = 0; i < CloudCount; i++)
        {
            SpriteRenderer c = NewSprite($"Cloud_{i}", MagicSprites.Glow, baseOrder, -0.0109f);
            c.gameObject.SetActive(false);
            cloudSr.Add(c);
        }
        flyerShadow = NewSprite("FlyerShadow", MagicSprites.Glow, FxOrder, -0.16f);
        flyer = NewSprite("Flyer", null, FxOrder + 2, -0.22f);
        flyer.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);
        flyerShadow.gameObject.SetActive(false);
        flyer.gameObject.SetActive(false);
    }

    SpriteRenderer NewSprite(string name, Sprite sprite, int order, float z)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(root, false);
        obj.transform.localPosition = new Vector3(0f, 0f, z);
        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.sortingLayerID = layer;
        sr.sortingOrder = order;
        return sr;
    }

    TextMeshPro NewText(string name, float size, int order)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(root, false);
        TextMeshPro t = obj.AddComponent<TextMeshPro>();
        if (font != null) t.font = font;
        t.fontSize = size;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.color = Color.white;
        t.outlineColor = new Color32(0, 30, 36, 255);
        t.outlineWidth = 0.28f;
        t.sortingLayerID = layer;
        t.sortingOrder = order;
        t.rectTransform.sizeDelta = new Vector2(3f, 1f);
        obj.SetActive(false);
        return t;
    }

    // ------------------------------------------------------------
    //  位置・色の部品
    // ------------------------------------------------------------

    static Vector2 LocalOf(MatchSquare c) => GameHelper.CalcPanelLocation(c.x, c.y);
    static float AngleOf(Vector2 d) => Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
    static float Width(Sprite sprite) => sprite != null ? sprite.bounds.size.x : 1f;

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    // 盤の外のビットの位置（画面の縦は盤の高さとほとんど同じなので、左右の盤の外に置く）
    static Vector2 BitPos(int corner)
    {
        MatchSquare c = MoonRules.Corners[corner];
        return new Vector2(c.y > 4 ? 5.02f : -5.02f, c.x > 4 ? 4.3f : -4.3f);
    }

    static Vector2 PosOf(MatchSquare c)
    {
        for (int i = 0; i < MoonRules.Corners.Length; i++) if (MoonRules.Corners[i] == c) return BitPos(i);
        return LocalOf(c);
    }

    // 予告を始めた since から at までの進み具合（0〜1）
    float Progress(int since, int at)
    {
        float total = MatchPolicy.TicksToSec(at - since);
        return total <= 0f ? 1f : Mathf.Clamp01(1f - gameSystem.RealtimeSecUntil(at) / total);
    }

    void Paint(MatchSquare c, Color color, float alpha)
    {
        int i = GameHelper.CalcPanelNum(c.x, c.y);
        if (i < 0 || alpha <= cellAlpha[i]) return;
        cellAlpha[i] = alpha;
        cellColor[i] = color;
    }

    void PaintWarn(List<MatchSquare> cells, Color color, float progress, float pulse)
    {
        if (cells == null) return;
        float a = Mathf.Lerp(0.26f, 0.5f, progress) + 0.2f * pulse;
        foreach (MatchSquare c in cells) Paint(c, color, a);
    }

    void PutLine(Pool pool, Vector2 from, Vector2 to, float width, Color color)
    {
        Vector2 d = to - from;
        pool.Put((from + to) * 0.5f, Mathf.Max(0.01f, d.magnitude), width, AngleOf(d), color);
    }

    // ------------------------------------------------------------
    //  毎フレーム
    // ------------------------------------------------------------

    void Update()
    {
        BossState b = gameSystem != null ? gameSystem.Boss : null;
        RaidState r = gameSystem != null ? gameSystem.Raid : null;
        bool show = b != null && b.active && r != null && r.moon && r.floor > 0 && b.moon != null;
        if (!show)
        {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            return;
        }
        skyFort = b.moon.skyFort > 0;
        if (root == null) Build();
        if (root == null) return;
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

        clock += gameSystem.IsTimeStopped ? 0f : Time.deltaTime;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f);
        foreach (Pool p in pools) p.Begin();
        System.Array.Clear(cellAlpha, 0, cellAlpha.Length);
        gameBoard.Pieces(pieces);
        bySerial.Clear();
        foreach (GamePiece p in pieces) if (p != null) bySerial[p.serial] = p;

        MoonState m = b.moon;
        DrawCavern(m);
        DrawAir(b, m);
        DrawZones(m);
        DrawGoal(r, m);
        DrawCore(b, r, m);
        DrawUnits(m);
        DrawShots(b, r, m, pulse);
        DrawBits(m, pulse);
        DrawStuns(m);
        DrawBody(b, m, pulse);
        DrawFlyer(b, m);

        for (int i = 0; i < cellAlpha.Length; i++)
        {
            lit[i] = cellAlpha[i] > 0f;
            if (!lit[i]) continue;
            GameHelper.CalcPanelPosition(out int x, out int y, i);
            warnCells.Put(GameHelper.CalcPanelLocation(x, y), 0.96f, 0.96f, 0f, WithAlpha(cellColor[i], Mathf.Min(0.85f, cellAlpha[i])));
        }
        foreach (Pool p in pools) p.End();
    }

    // 第 3 階層：真っ暗な大空洞に、床だけが浮いている
    void DrawCavern(MoonState m)
    {
        bool sky = m.sky && !skyFort;
        SetActive(cavern, sky);
        foreach (SpriteRenderer g in cavernGrid) SetActive(g, sky);
        foreach (SpriteRenderer d in cavernDust) SetActive(d, sky);
        SetActive(plate, sky && m.islandStep >= 0);
        SetActive(centerPlate, sky && m.centerFloor);
        if (!sky) return;
        for (int i = 0; i < cavernDust.Count; i++)
        {
            // 底のほうで光る機械の明かり：大きくぼんやりしたものと、小さな点
            bool big = i < 6;
            float px = Mathf.Repeat(i * 0.6180f, 1f) * 8.4f - 4.2f, py = Mathf.Repeat(i * 0.7548f + 0.13f, 1f) * 8.4f - 4.2f;
            float twinkle = 0.5f + 0.5f * Mathf.Sin(clock * (0.5f + 0.13f * (i % 5)) + i * 2.1f);
            Transform t = cavernDust[i].transform;
            t.localPosition = new Vector3(px, py, t.localPosition.z);
            t.localScale = Vector3.one * (big ? 2.4f + 0.5f * (i % 3) : 0.1f + 0.05f * (i % 3));
            cavernDust[i].color = WithAlpha(Theme, big ? 0.012f + 0.014f * twinkle : 0.15f + 0.4f * twinkle);
        }
        if (m.islandStep >= 0 && (plateTween == null || !plateTween.IsActive()))
        {
            Vector2 at = LocalOf(m.Island);
            plate.transform.localPosition = new Vector3(at.x, at.y, plate.transform.localPosition.z);
        }
        if (!plate.gameObject.activeSelf) return;
        for (int i = 0; i < 4; i++)
        {
            // 床の四隅の推進の明かり
            Vector2 c = (Vector2)plate.transform.localPosition + new Vector2(i % 2 == 0 ? -1.5f : 1.5f, i < 2 ? -1.5f : 1.5f);
            glows.Put(c, 0.5f, 0.5f, 0f, WithAlpha(Theme, 0.35f + 0.2f * Mathf.Sin(clock * 9f + i)));
        }
    }

    // 天空要塞の第 1〜4 階層：床のないマスは青空。雲が流れ、床の下には厚みが見える。第 3 階層は、巨天使の沸いてくる空が渦を巻く
    void DrawAir(BossState b, MoonState m)
    {
        bool sky = m.sky && skyFort;
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                int i = GameHelper.CalcPanelNum(x, y);
                bool air = sky && b.IsSky(x, y);
                // 床のマスの下は石の色（床の継ぎ目と、予告で床を外したマスに見える。空のマスと見分けがつくように）。破壊されたマスは、下の穴を見せる
                bool under = skyFort && (air || !gameSystem.Cells.IsBroken(x, y));
                SetActive(airSr[i], under);
                if (under) airSr[i].color = air ? Color.Lerp(AirNear, AirFar, x / (BoardCells.Size - 1f)) : StoneColor;
                SetActive(cliffSr[i], air && x + 1 < BoardCells.Size && !b.IsSky(x + 1, y)); // 画面の上（1 段奥）が床
            }
        }
        const float Half = BoardCells.Size * 0.5f;
        for (int i = 0; i < cloudSr.Count; i++)
        {
            SetActive(cloudSr[i], sky);
            if (!sky) continue;
            float size = 1.2f + 0.4f * (i % 3), range = Half - size * 0.75f;
            float t = Mathf.Repeat(i * 0.37f + clock * (0.012f + 0.005f * (i % 3)), 1f);
            cloudSr[i].transform.localPosition = new Vector3(Mathf.Lerp(-range, range, t), Mathf.Lerp(-Half + 0.6f, Half - 0.6f, Mathf.Repeat(i * 0.618f + 0.1f, 1f)), cloudSr[i].transform.localPosition.z);
            cloudSr[i].transform.localScale = new Vector3(size * 1.7f, size * 0.75f, 1f);
            cloudSr[i].color = new Color(1f, 1f, 1f, 0.55f * Mathf.Clamp01(Mathf.Min(t, 1f - t) * 6f)); // 端では薄くして、盤の外にはみ出して見えないように
        }
        if (!sky || skyFort && m.skyFort != 3 || m.phase != 1) return;
        if (m.oldFloor3) DrawPit(m, m.hover);
        else foreach (MatchSquare c in SkyRules.Pits) DrawPit(m, c);
    }

    // 天空要塞の第 3 階層：巨天使の沸いてくる空（中央は c）が渦を巻いて光る
    void DrawPit(MoonState m, MatchSquare c)
    {
        if (!In(c)) return;
        Vector2 at = LocalOf(c);
        float left = m.spawnNext >= 0 ? Mathf.Clamp01(gameSystem.RealtimeSecUntil(m.spawnNext) / SkyRules.GiantWaitSec) : 0f;
        for (int x = c.x - 1; x <= c.x + 1; x++) for (int y = c.y - 1; y <= c.y + 1; y++) Paint(new MatchSquare(x, y), SkyGold, 0.12f + 0.3f * (1f - left));
        for (int i = 0; i < 3; i++)
        {
            float t = Mathf.Repeat(clock * 0.8f + i / 3f, 1f);
            float size = Mathf.Lerp(3.2f, 0.5f, t) / Width(MagicSprites.CircleWhite);
            rings.Put(at, size, size, 0f, WithAlpha(Color.white, 0.8f * t));
        }
        glows.Put(at, 1.5f + 2.6f * (1f - left), 1.5f + 2.6f * (1f - left), 0f, WithAlpha(Color.white, 0.35f + 0.5f * (1f - left)));
    }

    // 飛び回っている番人（盤にはいない）：王将の頭の上を舞う絵と、下のマスの影
    void DrawFlyer(BossState b, MoonState m)
    {
        bool on = skyFort && m.airborne && b.hp > 0 && b.ai != null && b.ai.attack == BossAttacks.SkyFly.Id && In(m.hover);
        if (on)
        {
            Vector2 to = LocalOf(m.hover);
            if (!flyer.gameObject.activeSelf)
            {
                flyerPos = LocalOf(new MatchSquare(b.x, b.y));
                flyer.sprite = MagicSprites.BossSprite(b.id);
            }
            float dt = gameSystem.IsTimeStopped ? 0f : Time.deltaTime;
            flyerPos = Vector2.Lerp(flyerPos, to, 1f - Mathf.Exp(-dt * 5f));
            Vector2 up = new Vector2(0.18f * Mathf.Sin(clock * 3.1f), 0.85f + 0.12f * Mathf.Sin(clock * 5.3f));
            Place(flyerShadow, flyerPos, 1.1f, 0f, new Color(0f, 0.1f, 0.25f, 0.5f));
            flyer.transform.localPosition = new Vector3(flyerPos.x + up.x, flyerPos.y + up.y, -0.22f);
            flyer.transform.localRotation = Quaternion.Euler(0f, 0f, 180f + 8f * Mathf.Sin(clock * 3.1f + 0.8f));
            flyer.transform.localScale = Vector3.one * (0.95f + 0.03f * Mathf.Sin(clock * 9f));
            flyer.color = new Color(1f, 1f, 1f, 0.95f);
        }
        SetActive(flyer, on);
        SetActive(flyerShadow, on);
    }

    static void SetActive(Component c, bool on)
    {
        if (c.gameObject.activeSelf != on) c.gameObject.SetActive(on);
    }

    // 氷漬け・電流のマス（炎上のマスは BoardCellView）
    void DrawZones(MoonState m)
    {
        foreach (MoonZone z in m.zones)
        {
            float left = gameSystem.RealtimeSecUntil(z.until);
            float fade = Mathf.Clamp01(left / 0.6f);
            foreach (MatchSquare c in z.cells)
            {
                Vector2 at = LocalOf(c);
                if (z.kind == MoonZoneKind.Ice)
                {
                    float melt = Mathf.Lerp(0.55f, 1f, fade);
                    ice.Put(at, melt, melt, 90f * ((c.x * 3 + c.y) % 4), new Color(1f, 1f, 1f, 0.95f * Mathf.Lerp(0.4f, 1f, fade)));
                }
                else
                {
                    int beat = Mathf.FloorToInt(clock * 15f) + c.x * 7 + c.y * 13;
                    tiles.Put(at, 0.96f, 0.96f, 0f, WithAlpha(ShockColor, (0.2f + 0.08f * Mathf.Sin(clock * 20f + c.x + c.y * 2f)) * fade));
                    for (int k = 0; k < 2; k++)
                    {
                        float angle = Mathf.Repeat((beat + k * 31) * 137.5f, 360f);
                        sparks.Put(at, 0.95f, 0.95f * ((beat + k) % 2 == 0 ? 1f : -1f), angle, WithAlpha(k == 0 ? ShockColor : Color.white, (k == 0 ? 0.9f : 0.55f) * fade));
                    }
                }
            }
        }
    }

    // 出口と、その右の回復アイテム
    void DrawGoal(RaidState r, MoonState m)
    {
        bool open = r.gateOpen && r.floor < FortressRules.BossFloor;
        SetActive(portal, open);
        SetActive(portalCore, open);
        SetActive(portalHole, open);
        SetActive(exitDoor, open);
        bool item = open && m.item;
        SetActive(itemHole, item);
        SetActive(itemGlow, item);
        SetActive(itemHeart, item);
        if (!open) return;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
        Vector2 at = LocalOf(skyFort ? SkyRules.Exit : MoonRules.ExitOf(r.floor));
        Place(portalHole, at, 0.96f, 0f, skyFort ? new Color(0.03f, 0.16f, 0.38f, 0.95f) : new Color(0.01f, 0.09f, 0.13f, 0.92f)); // 床は明るいターコイズなので、マスを暗くして目立たせる
        Place(portal, at, 1.02f / Width(portal.sprite), clock * 70f, Color.Lerp(Theme, Color.white, 0.4f * pulse));
        Place(portalCore, at, 1.2f + 0.3f * pulse, 0f, WithAlpha(Theme, 0.55f + 0.4f * pulse));
        Place(exitDoor, at, 0.84f, 0f, Color.white);
        if (!item) return;
        Vector2 to = LocalOf(MoonRules.ItemOf(r.floor));
        float bob = 0.05f * Mathf.Sin(clock * 3f);
        Place(itemHole, to, 0.96f, 0f, new Color(0.01f, 0.12f, 0.08f, 0.92f));
        Place(itemGlow, to, 1.1f + 0.2f * pulse, 0f, WithAlpha(HealColor, 0.55f + 0.3f * pulse));
        Place(itemHeart, to + new Vector2(0f, 0.06f + bob), 0.5f / Width(itemHeart.sprite), 0f, Color.Lerp(HealColor, Color.white, 0.45f + 0.3f * pulse));
    }

    static void Place(SpriteRenderer sr, Vector2 at, float scale, float angle, Color color)
    {
        Transform t = sr.transform;
        t.localPosition = new Vector3(at.x, at.y, t.localPosition.z);
        t.localRotation = Quaternion.Euler(0f, 0f, angle);
        t.localScale = new Vector3(scale, scale, 1f);
        sr.color = color;
    }

    // 第 2 階層：動力源の脈打つ光・減った HP のひび・壊れたあとの残骸
    void DrawCore(BossState b, RaidState r, MoonState m)
    {
        bool core = !b.dormant && b.hp > 0 && b.id == BossDefs.MoonCore.Id;
        SetActive(coreGlow, core);
        SetActive(coreCrack, core && b.hp < b.maxHp);
        SetActive(wreck, m.wreck);
        Vector2 center = LocalOf(new MatchSquare(4, 4));
        if (core)
        {
            float beat = 0.5f + 0.5f * Mathf.Sin(clock * 3.2f);
            float hurt = 1f - (float)b.hp / Mathf.Max(1, b.maxHp);
            Place(coreGlow, center, 3.1f + 0.35f * beat, 0f, WithAlpha(Color.Lerp(Theme, WarnColor, hurt * 0.55f), 0.16f + 0.2f * beat));
            Place(coreCrack, center, 1.15f, 20f, new Color(0.9f, 1f, 1f, 0.85f * hurt));
            // 沸いてくる守護プログラムへ、動力源からエネルギーが流れる
            foreach (MoonShot s in m.shots)
            {
                if (s.kind != MoonShotKind.Spawn) continue;
                float p = Progress(s.since, s.at);
                PutLine(lines, center, LocalOf(s.to), 0.05f + 0.05f * p, WithAlpha(Theme, 0.25f + 0.45f * p));
            }
        }
        if (!m.wreck) return;
        wreck.transform.localPosition = new Vector3(center.x, center.y, wreck.transform.localPosition.z);
        // 残骸からときどき火花
        if (fx != null && !gameSystem.IsTimeStopped && Random.value < Time.deltaTime * 0.9f)
        {
            fx.Spark(center + new Vector2(Random.Range(-0.8f, 0.8f), Random.Range(-0.5f, 0.5f)), Theme, 0.35f, 5);
        }
    }

    // 守護プログラムの駒の足もとの光。動力源が壊れて止まった駒は光を失う。月王のビットは狙う向きへ銃口を向ける
    void DrawUnits(MoonState m)
    {
        foreach (GamePiece p in pieces)
        {
            if (p == null || !PieceRules.IsMoonPiece(p.type)) continue;
            SpriteRenderer sr = p.GetComponentInChildren<SpriteRenderer>();
            if (m.halted)
            {
                if (sr != null) sr.color = new Color(0.34f, 0.42f, 0.46f, 0.9f);
                continue;
            }
            bool giant = PieceRules.IsMoonGiant(p.type);
            float glow = 0.3f + 0.1f * Mathf.Sin(clock * 4f + p.serial * 1.7f);
            float size = giant ? 4.2f : 1.45f;
            underGlows.Put(p.transform.localPosition, size, size, 0f, WithAlpha(Theme, giant ? glow * 0.8f : glow));
            if (p.type != PieceType.MoonBit || sr == null) continue;
            Vector2 aim = p.minion.Aim.active && p.minion.Aim.hasCell ? LocalOf(p.minion.Aim.Cell) - (Vector2)p.transform.localPosition : Vector2.down;
            if (aim.sqrMagnitude > 0.01f) sr.transform.localRotation = Quaternion.Euler(0f, 0f, AngleOf(aim) - p.transform.localEulerAngles.z);
        }
    }

    // 予告つきの攻撃
    void DrawShots(BossState b, RaidState r, MoonState m, float pulse)
    {
        foreach (MoonShot s in m.shots)
        {
            if (gameSystem.RealtimeSecUntil(s.since) > 0f) continue; // まだ予告を始めていない（天空要塞の、順番を待っている天使駒）
            float p = Progress(s.since, s.at);
            switch (s.kind)
            {
                case MoonShotKind.Bomb:
                    PaintWarn(s.cells, BombColor, p, pulse);
                    DrawBomb(s, p, pulse);
                    break;
                case MoonShotKind.Slide:
                    PaintWarn(s.cells, SlideColor, p, pulse);
                    PutArrow(LocalOf(s.from), LocalOf(s.to), SlideColor, 0.9f);
                    break;
                case MoonShotKind.Spawn:
                    foreach (MatchSquare c in s.cells) Paint(c, Theme, 0.12f + 0.2f * p + 0.1f * pulse);
                    DrawSpawn(s, p);
                    break;
                case MoonShotKind.Orb:
                    DrawOrb(s);
                    break;
                case MoonShotKind.Giant:
                    PaintWarn(s.cells, WarnColor, p, pulse);
                    PutArrow(LocalOf(s.from), LocalOf(s.to), SlideColor, 1.4f);
                    break;
                case MoonShotKind.Beam:
                {
                    PaintWarn(s.cells, WarnColor, p, pulse);
                    // 狙いの細い線（放つ直前ほど濃い）
                    PutLine(lines, LocalOf(s.from), LocalOf(s.cells[s.cells.Count - 1]), 0.05f + 0.07f * p, WithAlpha(Color.Lerp(LaserColor, Color.white, p), 0.4f + 0.5f * p));
                    glows.Put(LocalOf(s.from), 1f + 1.6f * p, 1f + 1.6f * p, 0f, WithAlpha(LaserColor, 0.3f + 0.5f * p));
                    break;
                }
                default:
                    PaintWarn(s.cells, WarnColor, p, pulse);
                    break;
            }
        }
    }

    void PutArrow(Vector2 from, Vector2 to, Color color, float size)
    {
        Vector2 d = to - from;
        if (d.sqrMagnitude < 0.01f) return;
        Vector2 at = to - d.normalized * 0.35f + d.normalized * (0.08f * Mathf.Sin(Time.unscaledTime * 8f));
        arrows.Put(at, size, size, AngleOf(d), WithAlpha(color, 0.95f));
    }

    // 投げられたボム：弧を描いて飛び、着いたマスで明滅して爆発する
    void DrawBomb(MoonShot s, float p, float pulse)
    {
        Vector2 from = LocalOf(s.from), to = LocalOf(s.to);
        float fly = Mathf.Clamp01(p / BombFlyRate);
        Vector2 at = Vector2.Lerp(from, to, fly);
        float height = Mathf.Sin(fly * Mathf.PI);
        bool landed = fly >= 1f;
        float hot = landed ? (p - BombFlyRate) / (1f - BombFlyRate) : 0f;
        float size = (1f + 0.75f * height + (landed ? 0.18f * hot * pulse : 0f)) * 0.8f / Width(MagicSprites.Bomb);
        if (!landed) glows.Put(at, 0.9f, 0.55f, 0f, new Color(0f, 0f, 0f, 0.35f)); // 影
        Vector2 lifted = at + new Vector2(0f, 1.3f * height);
        glows.Put(lifted, 1.3f + 0.7f * hot, 1.3f + 0.7f * hot, 0f, WithAlpha(Color.Lerp(Theme, BombColor, hot), 0.6f));
        bombs.Put(lifted, size, size, landed ? 0f : -540f * fly, Color.Lerp(Color.white, Color.Lerp(BombColor, Color.white, pulse), hot));
        float ring = Mathf.Lerp(3.4f, 1f, p) / Width(MagicSprites.CircleWhite);
        rings.Put(to, ring, ring, 0f, WithAlpha(BombColor, 0.35f + 0.45f * p));
    }

    // 現れる守護プログラム：ホログラムが下から組み上がるように濃くなり、走査線が流れる
    void DrawSpawn(MoonShot s, float p)
    {
        bool giant = PieceRules.IsMoonGiant(s.piece);
        Vector2 at = LocalOf(s.to);
        if (skyFort)
        {
            // 天使駒：光の柱の中を、空から舞い降りてくる
            float drop = 1.1f * (1f - Smooth(p));
            glows.Put(at + new Vector2(0f, 0.45f), 0.8f, 2.6f, 0f, WithAlpha(Color.white, 0.25f + 0.45f * p));
            SpriteRenderer angel = ghosts.Put(at + new Vector2(0f, drop), PieceKooni.BoardScale, PieceKooni.BoardScale, 180f, new Color(1f, 1f, 1f, 0.2f + 0.75f * p));
            angel.sprite = MagicSprites.MoonPieceSprite(s.piece);
            return;
        }
        float scale = giant ? 2f : PieceKooni.BoardScale;
        float jitter = Mathf.Sin(clock * 47f) * 0.03f * (1f - p);
        SpriteRenderer g = ghosts.Put(at + new Vector2(jitter, 0f), scale * (1f + 0.25f * (1f - p)), scale, 180f, new Color(1f, 1f, 1f, (0.15f + 0.6f * p) * (0.8f + 0.2f * Mathf.Sin(clock * 31f))));
        g.sprite = MagicSprites.MoonPieceSprite(s.piece);
        float size = giant ? 2.9f : 0.95f;
        float flow = Mathf.Repeat(clock * 0.9f, 0.25f) * size; // 走査線の間隔（絵の 1/8 × 2）ごとに戻す
        scans.Put(at + new Vector2(0f, flow - 0.125f * size), size, size, 0f, WithAlpha(Theme, 0.45f * (1f - 0.5f * p)));
    }

    static float Smooth(float t) => t * t * (3f - 2f * t);

    static Color OrbColor(string attack) => attack == "moonFire" ? FireColor : attack == "moonIce" ? IceColor : ShockColor;

    // 番人の炎・氷・雷の弾
    void DrawOrb(MoonShot s)
    {
        float part = 1f - Mathf.Clamp01(gameSystem.RealtimeSecUntil(s.at) / MoonRules.OrbCellSec);
        Vector2 a = s.step >= 0 ? LocalOf(s.cells[Mathf.Min(s.step, s.cells.Count - 1)]) : LocalOf(s.from);
        Vector2 c = LocalOf(s.cells[Mathf.Clamp(s.step + 1, 0, s.cells.Count - 1)]);
        Vector2 at = Vector2.Lerp(a, c, part), d = c - a;
        Color color = OrbColor(s.attack);
        for (int i = 3; i >= 1; i--)
        {
            Vector2 back = d.sqrMagnitude > 0.001f ? d.normalized * (0.32f * i) : Vector2.zero;
            glows.Put(at - back, 0.95f - 0.2f * i, 0.95f - 0.2f * i, 0f, WithAlpha(color, 0.55f - 0.13f * i)); // 尾
        }
        glows.Put(at, 1.35f, 1.35f, 0f, WithAlpha(color, 0.95f));
        glows.Put(at, 0.6f, 0.6f, 0f, Color.white);
        if (s.attack == "moonBolt") stunSparks.Put(at, 1.1f, 1.1f, Mathf.Repeat(Mathf.Floor(clock * 20f) * 137.5f, 360f), Color.white);
        for (int i = Mathf.Max(0, s.step); i < s.cells.Count; i++) Paint(s.cells[i], color, 0.28f); // 残りの軌跡
        MatchSquare end = s.cells[s.cells.Count - 1];
        for (int x = end.x - 1; x <= end.x + 1; x++) for (int y = end.y - 1; y <= end.y + 1; y++) Paint(new MatchSquare(x, y), color, 0.36f);
    }

    // 盤の外のビットと照準
    void DrawBits(MoonState m, float pulse)
    {
        for (int i = 0; i < bitSr.Length; i++)
        {
            int at = m.bits.FindIndex(k => k.corner == i);
            bool on = at >= 0;
            bitAlpha[i] = Mathf.MoveTowards(bitAlpha[i], on ? 1f : 0f, Time.deltaTime * (on ? 1.6f : 1.1f));
            SetActive(bitSr[i], bitAlpha[i] > 0.01f);
            if (bitAlpha[i] <= 0.01f) continue;
            Vector2 pos = BitPos(i);
            Vector2 out1 = new Vector2(Mathf.Sign(pos.x), Mathf.Sign(pos.y));
            Vector2 shown = pos + out1 * (0.9f * (1f - bitAlpha[i])) + new Vector2(0f, 0.06f * Mathf.Sin(clock * 2.6f + i * 1.9f));
            float want = AngleOf(-pos);
            float charge = 0f;
            if (on && m.bits[at].aim.active && m.bits[at].aim.hasCell)
            {
                MoonOuterBit bit = m.bits[at];
                bool locked = bit.aim.locked;
                float left = gameSystem.RealtimeSecUntil(bit.fireAt);
                charge = Mathf.Clamp01(1f - left / MoonRules.BitIntervalSec);
                Vector2 to = LocalOf(bit.aim.Cell);
                if (m.sky && plate.gameObject.activeSelf && plateTween != null && plateTween.IsActive() && m.IsFloor(bit.aim.x, bit.aim.y)) to += (Vector2)plate.transform.localPosition - LocalOf(m.Island); // 動いている床の上の照準は、床と一緒に滑る
                want = AngleOf(to - shown);
                Color c = locked ? WarnColor : TrackColor;
                PutLine(lines, shown, to, locked ? 0.03f + 0.05f * charge : 0.025f, WithAlpha(c, locked ? 0.45f + 0.4f * charge : 0.28f));
                float size = locked ? 0.8f : 0.8f * (1f + 0.08f * Mathf.Sin(Time.unscaledTime * 8f + i));
                reticles.Put(to, size, size, locked ? 0f : Mathf.Repeat(Time.unscaledTime * 40f, 360f), WithAlpha(c, locked ? 1f : 0.7f + 0.3f * pulse));
                if (locked)
                {
                    // 当たる瞬間に向けて縮む輪
                    float close = Mathf.Clamp01(left / MoonRules.BitLockSec);
                    float ring = Mathf.Lerp(0.85f, 2.4f, close) / Width(MagicSprites.CircleWhite);
                    rings.Put(to, ring, ring, 0f, WithAlpha(WarnColor, 0.85f - 0.55f * close));
                    Paint(bit.aim.Cell, WarnColor, 0.16f + 0.2f * (1f - close) + 0.1f * pulse);
                }
            }
            bitAngle[i] = Mathf.LerpAngle(bitAngle[i], want, 1f - Mathf.Exp(-Time.deltaTime * 10f));
            Transform t = bitSr[i].transform;
            t.localPosition = new Vector3(shown.x, shown.y, t.localPosition.z);
            t.localRotation = Quaternion.Euler(0f, 0f, bitAngle[i]);
            t.localScale = Vector3.one * 0.95f;
            bitSr[i].color = new Color(1f, 1f, 1f, bitAlpha[i]);
            if (charge > 0f)
            {
                Vector2 muzzle = shown + new Vector2(Mathf.Cos(bitAngle[i] * Mathf.Deg2Rad), Mathf.Sin(bitAngle[i] * Mathf.Deg2Rad)) * 0.45f;
                glows.Put(muzzle, 0.2f + 0.7f * charge, 0.2f + 0.7f * charge, 0f, WithAlpha(Theme, 0.9f * charge));
            }
        }
    }

    // 動けなくなっている駒：氷に閉じこめられる・電気が走る
    void DrawStuns(MoonState m)
    {
        foreach (MoonStun s in m.stuns)
        {
            if (!bySerial.TryGetValue(s.serial, out GamePiece p) || p == null) continue;
            float left = gameSystem.RealtimeSecUntil(s.until);
            float size = PieceRules.IsGiant(p.type) ? 2.9f : 0.95f;
            Vector2 at = p.transform.localPosition;
            if (s.kind == MoonZoneKind.Ice)
            {
                float shiver = left < 0.6f ? 0.025f * Mathf.Sin(clock * 60f) : 0f; // 溶ける前に震える
                stunIce.Put(at + new Vector2(shiver, 0f), size, size, 0f, new Color(0.85f, 0.97f, 1f, 0.85f));
            }
            else
            {
                int beat = Mathf.FloorToInt(clock * 16f) + s.serial * 5;
                for (int k = 0; k < 2; k++)
                {
                    stunSparks.Put(at, size, size * ((beat + k) % 2 == 0 ? 1f : -1f), Mathf.Repeat((beat + k * 17) * 137.5f, 360f), k == 0 ? ShockColor : WithAlpha(Color.white, 0.8f));
                }
            }
        }
    }

    // ボスの体のまわり：月王のバリアと月光砲・番人の続く攻撃の範囲と槍衾
    void DrawBody(BossState b, MoonState m, float pulse)
    {
        bool alive = !b.dormant && b.hp > 0;
        Vector2 body = BodyPosition(b, m.bodyNo);
        bool shield = alive && m.barrierHp > 0;
        SetActive(barrier, shield);
        SetActive(barrierScan, shield);
        SetActive(barrierText, shield);
        if (shield)
        {
            float rate = (float)m.barrierHp / MoonRules.BarrierHp;
            float size = b.w / 3f * (1.12f + 0.02f * Mathf.Sin(clock * 6f));
            float left = gameSystem.RealtimeSecUntil(m.barrierUntil);
            float blink = left < 2f ? 0.55f + 0.45f * Mathf.Sin(clock * 18f) : 1f; // 消える前に点滅する
            Color c = Color.Lerp(WarnColor, Theme, 0.25f + 0.75f * rate);
            Place(barrier, body, size, clock * 25f, WithAlpha(c, (0.75f + 0.25f * pulse) * blink));
            Place(barrierScan, body + new Vector2(0f, Mathf.Repeat(clock * 0.8f, 0.25f) * 2.2f - 0.27f), 2.2f, 0f, WithAlpha(c, 0.2f * blink));
            barrierText.transform.localPosition = new Vector3(body.x, body.y - 1.45f, -0.3f);
            if (barrierShown != m.barrierHp)
            {
                barrierShown = m.barrierHp;
                barrierText.text = $"バリア {m.barrierHp}";
            }
        }
        if (m.bodyNo == 0) DrawAction(b, 0, pulse);
        else for (int no = 1; no <= m.bodyMax; no++) DrawAction(b.ViewOf(no), no, pulse); // 巨天使は 1 体ずつ
    }

    // no 番の体（1 体だけのボスは 0）の絵の位置
    Vector2 BodyPosition(BossState b, int no) => bossView != null ? (Vector2)bossView.BodyPositionOf(no) : LocalOf(new MatchSquare(b.x + b.h / 2, b.y + b.w / 2));

    // no 番の体の、続く攻撃の範囲と槍衾
    void DrawAction(BossState b, int no, float pulse)
    {
        if (b.dormant || b.hp <= 0 || b.ai == null) return;
        Vector2 body = BodyPosition(b, no);
        BossAiState ai = b.ai;
        BossAttackDef atk = BossAttacks.ById(ai.attack);
        if (atk == null || !atk.IsMoon || ai.phase != BossAiState.Acting) return;
        if (atk.Id == "moonLaser") DrawLaser(ai);
        else if (atk.Id == "skyFlurry") DrawFlurry(ai);
        else if (ai.hasCells && ai.cells != null)
        {
            float p = ai.nextAt >= 0 ? 1f - Mathf.Clamp01(gameSystem.RealtimeSecUntil(ai.nextAt) / 0.9f) : 0f;
            PaintWarn(ai.cells, WarnColor, p, pulse);
            if ((atk.Id == "moonFlash" || atk.Id == "skyFlash") && ai.cells.Count > 1) PutLine(lines, LocalOf(ai.cells[0]), LocalOf(ai.cells[ai.cells.Count - 1]), 0.04f + 0.08f * p, WithAlpha(Color.white, 0.35f + 0.5f * p));
        }
        if (atk.Id == "moonPhalanx" || atk.Id == "skyPhalanx")
        {
            Vector2 dir = new Vector2(b.facingY, b.facingX);
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.down;
            if (no >= thrusts.Length) return;
            float thrust = thrusts[no] = Mathf.MoveTowards(thrusts[no], 0f, Time.deltaTime * 3.5f);
            float size = b.w == 1 ? 1.15f : 2.6f, rest = b.w == 1 ? 0.1f : 0.8f; // 3×3 の体は、体の前に大きく並べる
            spears.Put(body + dir.normalized * (rest + 0.9f * thrust), size, size, AngleOf(dir) - 90f, skyFort ? Color.white : new Color(0.75f, 1f, 0.96f, 1f));
        }
    }

    private readonly float[] thrusts = new float[SkyRules.Pits.Length + 1]; // 槍衾を突き出している度合い（1 = 突いた瞬間）。体の番号ごと

    // めった斬り：範囲を赤く光らせ続け、マスごとに斬撃の線が次々に走る
    void DrawFlurry(BossAiState ai)
    {
        if (ai.cells == null) return;
        foreach (MatchSquare c in ai.cells)
        {
            Paint(c, WarnColor, 0.5f + 0.14f * Mathf.Sin(clock * 24f + c.y * 2f));
            Vector2 at = LocalOf(c);
            for (int k = 0; k < 3; k++)
            {
                float t = Mathf.Repeat(clock * 5f + k / 3f + c.y * 0.21f, 1f);
                int beat = Mathf.FloorToInt(clock * 5f + k / 3f + c.y * 0.21f) + k * 7 + c.y * 13;
                float angle = Mathf.Repeat(beat * 137.5f, 180f);
                Vector2 off = new Vector2(Mathf.Sin(beat * 2.4f), Mathf.Cos(beat * 1.7f)) * 0.2f;
                lines.Put(at + off, 1.35f * Mathf.Sin(Mathf.PI * Mathf.Sqrt(t)), 0.11f * (1f - t), angle, WithAlpha(k == 0 ? SkyGold : Color.white, 0.95f * (1f - t * 0.5f)));
            }
        }
        if (!gameSystem.IsTimeStopped && ai.cells.Count > 0 && Random.value < Time.deltaTime * 12f) fx.Spark(LocalOf(ai.cells[Random.Range(0, ai.cells.Count)]), Color.white, 0.6f, 4);
    }

    // 月光砲：3 列（または 3 段）をまるごと覆う光の帯。芯は白く、細かく揺らぐ
    void DrawLaser(BossAiState ai)
    {
        if (ai.cells == null || ai.cells.Count == 0) return;
        int minX = 9, maxX = -1, minY = 9, maxY = -1;
        foreach (MatchSquare c in ai.cells)
        {
            minX = Mathf.Min(minX, c.x);
            maxX = Mathf.Max(maxX, c.x);
            minY = Mathf.Min(minY, c.y);
            maxY = Mathf.Max(maxY, c.y);
        }
        bool vertical = maxY - minY < maxX - minX;
        Vector2 a = LocalOf(new MatchSquare(minX, minY)), z = LocalOf(new MatchSquare(maxX, maxY)), mid = (a + z) * 0.5f;
        float length = (vertical ? maxX - minX : maxY - minY) + 1f, angle = vertical ? 90f : 0f;
        float shake = 0.06f * Mathf.Sin(clock * 53f);
        bands.Put(mid, length, 2.96f, angle, WithAlpha(LaserColor, 0.4f + 0.05f * Mathf.Sin(clock * 37f)));
        bands.Put(mid, length, 2.3f + shake, angle, WithAlpha(LaserColor, 0.5f));
        bands.Put(mid, length, 1.35f + shake * 2f, angle, new Color(0.85f, 1f, 1f, 0.75f));
        bandCores.Put(mid, length, 0.55f + shake * 2f, angle, new Color(1f, 1f, 1f, 0.35f)); // 駒の上にもうっすら重ねる
        // 帯の中を流れる光
        for (int i = 0; i < 7; i++)
        {
            float t = Mathf.Repeat(clock * 2.6f + i * 0.37f, 1f) - 0.5f, side = (Mathf.Repeat(i * 0.618f, 1f) - 0.5f) * 2.2f;
            Vector2 along = vertical ? new Vector2(side, -t * length) : new Vector2(t * length, side);
            bandCores.Put(mid + along, 1.1f, 0.07f, angle, new Color(1f, 1f, 1f, 0.8f * (1f - Mathf.Abs(t) * 1.6f)));
        }
        if (!gameSystem.IsTimeStopped && Random.value < Time.deltaTime * 14f) fx.Spark(LocalOf(ai.cells[Random.Range(0, ai.cells.Count)]), LaserColor, 0.5f, 4);
    }

    // ------------------------------------------------------------
    //  一瞬の演出（BossEventRaised）
    // ------------------------------------------------------------

    void OnBossEvent(BossEvent e)
    {
        BossState b = gameSystem.Boss;
        if (b == null || gameSystem.Raid == null || !gameSystem.Raid.moon) return;
        if (root == null) Build();
        if (root == null) return;
        switch (e.Type)
        {
            case BossEventType.FloorStart:
                plateTween?.Kill();
                plateTween = null;
                break;
            case BossEventType.MoonIsland:
            {
                Vector2 to = LocalOf(e.To), from = LocalOf(e.From);
                plateTween?.Kill();
                plate.transform.localPosition = new Vector3(from.x, from.y, plate.transform.localPosition.z);
                plateTween = plate.transform.DOLocalMove(new Vector3(to.x, to.y, plate.transform.localPosition.z), IslandMoveSec).SetEase(IslandEase).SetLink(plate.gameObject);
                break;
            }
            case BossEventType.MoonFloor when skyFort:
                // 第 1 階層：一段に、中央から左右へ順に床が現れる
                foreach (MatchSquare c in e.Cells)
                {
                    Vector2 cell = LocalOf(c);
                    fx.After(0.07f * Mathf.Abs(c.y - 4), () =>
                    {
                        fx.Shockwave(cell, Color.white, 3f, 0.4f);
                        fx.Spark(cell, SkyGold, 0.9f, 8);
                    });
                }
                break;
            case BossEventType.WingLost:
                fx.Spark(LocalOf(e.At), Color.white, 1.5f, 26); // 羽が散る
                fx.Shockwave(LocalOf(e.At), Color.white, 5f, 0.4f);
                break;
            case BossEventType.MoonFloor:
            {
                Vector2 at = LocalOf(e.At);
                centerPlate.transform.localPosition = new Vector3(at.x, at.y, centerPlate.transform.localPosition.z);
                centerPlate.transform.localScale = Vector3.zero;
                centerPlate.transform.DOScale(1f, 0.6f).SetEase(Ease.OutBack).SetDelay(0.5f).SetLink(centerPlate.gameObject);
                fx.After(0.6f, () => fx.Shockwave(at, Theme, 9f, 0.6f));
                break;
            }
            case BossEventType.MoonFire:
                OnFire(e);
                break;
            case BossEventType.Attack:
                OnAttack(b, e);
                break;
            case BossEventType.MoonZone:
            {
                Vector2 at = LocalOf(e.At);
                Color color = OrbColor(e.Attack);
                if (e.Attack == "moonFire") fx.Blast(at, color, 1.6f);
                else fx.Spark(at, color, 1.8f, 22);
                foreach (MatchSquare c in e.Cells) fx.Spark(LocalOf(c), color, 0.7f, 4);
                fx.StrikeLight(at, color, 0.45f);
                fx.Shake(14f, 0.35f);
                break;
            }
            case BossEventType.MoonStun:
                fx.Spark(LocalOf(e.At), e.Hits == MoonZoneKind.Ice ? IceColor : ShockColor, 0.8f, 8);
                break;
            case BossEventType.MoonHeal:
            {
                Vector2 at = LocalOf(e.At);
                fx.Spark(at, HealColor, 1.4f, 24);
                fx.Shockwave(at, HealColor, 7f, 0.6f);
                fx.Flash(HealColor, 0.22f, 0.4f);
                break;
            }
            case BossEventType.MoonBarrier:
                fx.Shockwave(LocalOf(e.At), Theme, 10f, 0.5f);
                fx.StrikeLight(LocalOf(e.At), Theme, 0.5f);
                break;
            case BossEventType.MoonBarrierHit:
                if (In(e.At)) fx.Spark(LocalOf(e.At), Theme, 0.8f, 9);
                break;
            case BossEventType.MoonBarrierEnd:
                if (!e.Locked) break;
                fx.Spark(LocalOf(e.At), Theme, 2.6f, 44); // 割れた
                fx.Shockwave(LocalOf(e.At), Color.white, 11f, 0.5f);
                fx.Shake(18f, 0.45f);
                break;
            case BossEventType.MoonBody:
                if (gameSystem.WantsBossIntro && b.Def != null && !b.Def.IsMoonBody) break; // 月王・天空王は、登場演出（BossIntroView）で現れる
                fx.Shockwave(LocalOf(e.At), Theme, 8f, 0.6f);
                fx.Spark(LocalOf(e.At), Theme, 1.6f, 20);
                break;
            case BossEventType.MoonWarp:
                OnWarp(b, e);
                break;
            case BossEventType.MinionSpawned:
                if (e.Piece is GamePiece mp && PieceRules.IsMoonPiece(mp.type)) fx.Spark(LocalOf(e.At), Theme, PieceRules.IsMoonGiant(mp.type) ? 2f : 0.9f, 12);
                break;
            case BossEventType.FloorOpen:
            {
                if (e.Cells == null || e.Cells.Count == 0) break;
                Vector2 at = LocalOf(e.Cells[0]);
                fx.Shockwave(at, Theme, 8f, 0.7f);
                fx.Spark(at, Theme, 1.6f, 24);
                break;
            }
        }
    }

    static bool In(MatchSquare c) => BoardCells.InBounds(c.x, c.y);

    // 撃った瞬間
    void OnFire(BossEvent e)
    {
        Vector2 from = PosOf(e.From), to = LocalOf(e.At);
        switch (e.Attack)
        {
            case MoonRules.OuterBit:
            case MoonRules.KingBit:
            case MoonRules.UnitSnipe:
                Beam(from, to, 0.16f, Theme, 0.28f);
                fx.Spark(to, Theme, e.Hits > 0 ? 1.1f : 0.8f, 10);
                break;
            case SkyRules.AngelBow:
            case "skyBow":
            {
                bool big = e.Attack == "skyBow";
                fx.Arrow(from, to, SkyGold, () =>
                {
                    fx.Spark(to, SkyGold, big ? 1.5f : 1f, big ? 20 : 10);
                    fx.Shockwave(to, Color.white, big ? 5f : 3f, 0.35f);
                    if (big) fx.Shake(12f, 0.3f);
                });
                break;
            }
            case SkyRules.UnitSnipe:
            case SkyRules.CherubShot:
                Beam(from, to, 0.16f, SkyGold, 0.28f);
                fx.Spark(to, SkyGold, e.Hits > 0 ? 1.1f : 0.8f, 10);
                break;
            case "skyFlash":
                Beam(from, to, 0.34f, Color.white, 0.4f);
                Beam(from, to, 0.9f, SkyGold, 0.3f);
                Dash(from, to);
                fx.Shake(14f, 0.35f);
                break;
            case "moonRay":
                Beam(from, to, 0.55f, LaserColor, 0.45f);
                foreach (MatchSquare c in e.Cells) fx.Spark(LocalOf(c), LaserColor, 0.6f, 4);
                fx.Shake(10f, 0.3f);
                break;
            case "moonCharge":
                fx.Spark(to, Theme, 2.4f, 30);
                fx.Shockwave(to, Theme, 10f, 0.5f);
                fx.Shake(24f, 0.6f);
                foreach (MatchSquare c in e.Cells) fx.Spark(LocalOf(c), Theme, 0.7f, 3);
                break;
            case "moonFlash":
                Beam(from, to, 0.34f, Color.white, 0.4f);
                Beam(from, to, 0.9f, Theme, 0.3f);
                Dash(from, to);
                fx.Shake(9f, 0.25f);
                break;
            case "moonFire":
            case "moonIce":
            case "moonBolt":
                fx.Shockwave(from, OrbColor(e.Attack), 3.5f, 0.3f);
                break;
        }
    }

    // 範囲の攻撃が当たった瞬間（番人の剣の振りは BossView。ここではそれ以外）
    void OnAttack(BossState b, BossEvent e)
    {
        if (e.Cells == null || e.Cells.Count == 0 || !Owns(e.Attack)) return;
        switch (e.Attack)
        {
            case MoonRules.Bomb:
            {
                Vector2 sum = Vector2.zero;
                foreach (MatchSquare c in e.Cells) sum += LocalOf(c);
                Vector2 at = sum / e.Cells.Count;
                fx.Blast(at, Theme, 2f);
                fx.Shockwave(at, Theme, 6f, 0.4f);
                fx.StrikeLight(at, Theme, 0.5f);
                fx.Shake(18f, 0.4f);
                foreach (MatchSquare c in e.Cells) fx.Spark(LocalOf(c), Theme, 0.7f, 4);
                break;
            }
            case "moonPhalanx":
            case "skyPhalanx":
                if (e.Body < thrusts.Length) thrusts[e.Body] = 1f;
                foreach (MatchSquare c in e.Cells) fx.Spark(LocalOf(c), Theme, 0.7f, 5);
                break;
            case "moonBash":
            case "skyBash":
            case MoonRules.Phantom:
                foreach (MatchSquare c in e.Cells) fx.Spark(LocalOf(c), Theme, 0.9f, 6);
                fx.Shake(14f, 0.35f);
                break;
            case SkyRules.UnitSword:
            case MoonRules.UnitSword:
            case MoonRules.UnitSpear:
            case MoonRules.UnitShield:
            case MoonRules.Spawn:
                foreach (MatchSquare c in e.Cells) fx.Spark(LocalOf(c), Theme, 0.8f, 6);
                break;
        }
    }

    // 光線：撃った瞬間に太く、sec 秒で細く消える
    void Beam(Vector2 from, Vector2 to, float width, Color color, float sec)
    {
        Vector2 d = to - from;
        foreach (bool core in new[] { false, true })
        {
            SpriteRenderer sr = NewSprite("Beam", MagicSprites.Square, core ? FxOrder + 1 : FxOrder, -0.18f);
            Transform t = sr.transform;
            t.localPosition = new Vector3((from.x + to.x) * 0.5f, (from.y + to.y) * 0.5f, -0.18f);
            t.localRotation = Quaternion.Euler(0f, 0f, AngleOf(d));
            t.localScale = new Vector3(d.magnitude, width * (core ? 0.45f : 1.5f), 1f);
            sr.color = core ? Color.white : WithAlpha(color, 0.75f);
            t.DOScaleY(0f, sec).SetEase(Ease.InQuad).SetLink(sr.gameObject).OnComplete(() => Destroy(sr.gameObject));
        }
    }

    // 一閃：番人が端から端へ一瞬で駆け抜ける（残像つき）
    void Dash(Vector2 from, Vector2 to)
    {
        for (int i = 0; i < 4; i++)
        {
            SpriteRenderer sr = NewSprite("FlashGhost", MagicSprites.BossSprite(gameSystem.Boss.id), FxOrder + 2, -0.22f);
            Transform t = sr.transform;
            t.localPosition = new Vector3(from.x, from.y, -0.22f);
            t.localRotation = Quaternion.Euler(0f, 0f, 180f);
            t.localScale = Vector3.one * 0.7f;
            sr.color = new Color(1f, 1f, 1f, 0.95f - 0.22f * i);
            t.DOLocalMove(new Vector3(to.x, to.y, -0.22f), 0.16f).SetDelay(0.025f * i).SetEase(Ease.OutQuad).SetLink(sr.gameObject);
            sr.DOFade(0f, 0.12f).SetDelay(0.16f + 0.025f * i).SetLink(sr.gameObject).OnComplete(() => Destroy(sr.gameObject));
        }
    }

    // ワープ・飛び立ち・降り立ち：体の残像が、縦に伸びて消える／現れる
    void OnWarp(BossState b, BossEvent e)
    {
        if (In(e.From))
        {
            Vector2 at = LocalOf(e.From);
            Stretch(b, at, false, e.Text == "飛び立つ" ? 2.4f : 0f);
            fx.Spark(at, Theme, 1f, 14);
            fx.Shockwave(at, Theme, 4f, 0.35f);
        }
        if (In(e.To))
        {
            Vector2 at = LocalOf(e.To);
            Stretch(b, at, true, e.Text == "降り立つ" ? 2.4f : 0f);
            fx.Spark(at, Theme, 1.2f, 16);
            fx.Shockwave(at, Theme, 5f, 0.4f);
        }
    }

    void Stretch(BossState b, Vector2 at, bool appear, float height)
    {
        SpriteRenderer sr = NewSprite("WarpGhost", MagicSprites.BossSprite(b.id), FxOrder + 2, -0.22f);
        Transform t = sr.transform;
        float s = b.w / 3f * 2f;
        Vector3 ground = new Vector3(at.x, at.y, -0.22f), sky = ground + new Vector3(0f, height, 0f);
        Vector3 thin = new Vector3(s * 0.08f, s * 2.4f, 1f), full = new Vector3(s, s, 1f);
        t.localRotation = Quaternion.Euler(0f, 0f, 180f);
        t.localPosition = appear ? sky : ground;
        t.localScale = appear ? thin : full;
        sr.color = appear ? WithAlpha(Theme, 0.9f) : Color.white;
        t.DOLocalMove(appear ? ground : sky, 0.24f).SetEase(Ease.InQuad).SetLink(sr.gameObject);
        t.DOScale(appear ? full : thin, 0.24f).SetEase(Ease.InQuad).SetLink(sr.gameObject);
        sr.DOFade(0f, 0.12f).SetDelay(0.2f).SetLink(sr.gameObject).OnComplete(() => Destroy(sr.gameObject));
    }
}

using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using DG.Tweening;

// ボスの登場演出（討伐任務。流れはどのボスも同じで、ボスごとの演出を途中に足す。いつ流すかは GameSystem.Opening.cs）。
//  1. HUD を隠し、盤を暗くする
//  2. 盤の上のボス：画面の上から落ちてきて着地する（砂ぼこりと地割れ）
//     鬼王シリーズ：先に小鬼 6 体が逆ハの字で走ってきて、その真ん中に鬼王が降ってくる（BossIntroView.Oni.cs）
//     大将軍：防壁の間から軍歩兵の大群が駆け込んで並び、その奥から大将軍がゆっくり歩いてくる。雄たけびは大号令（BossIntroView.Shogun.cs）
//     飛竜：炎をまとって空の奥からほぼまっすぐ突っ込んできて、手前を飛び抜けてから、上からゆっくり降りてくる。雄たけびは咆哮（BossIntroView.Dragon.cs）
//     要塞：大魔王は紫の闇の炎の中から・天空王は天の光に包まれて・月王は 1 ビットずつ現れる。3. はない（BossIntroView.Fortress.cs・BossIntroView.Moon.cs）
//     棋士：棋士の駒が、白い光に包まれてランダムな順に置かれていき、最後に王将が置かれる
//  3. 雄たけび：衝撃の輪と光の筋を何度もまき散らす
//  4. 画面の下の帯にボスの名前（CutInEffect.PlayBossNameAsync）。帯が閉じたら HUD を戻して対局へ
//  ・EX-HARD（要塞のほか）：盤の外を黒雲で埋め、赤みがかった白い光を差し込ませる。背景に落雷（色は BoltColor）、盤の上に電流、周りを走る黒雲を足し、衝撃も増やす
// 見た目だけ（対局の時間は止まっている。乱数は UnityEngine.Random で、対局の乱数は使わない）。時間は Time.timeScale に従う。
// 流すたびに作り、終わったら自分で消える。ボスの体の動きは BossView.Intro.cs、部品（砂ぼこり・地割れ・揺れ）は Effect/BossAttackFx.cs
public partial class BossIntroView : MonoBehaviour
{
    // 描画順（駒・ボスは 10、跳んでいるボスは 120、光の粒は 200）
    private const int DimOrder = 7;
    private const int StormOrder = 8;       // 盤の外の黒雲・盤の上の電流・差し込む光。地割れもここ
    private const int BoltOrder = 9;
    private const int FrontOrder = 150;     // 手前を走る黒雲

    private const float DropSec = 0.45f;    // 画面の上から着地するまで
    private const float FadeInSec = 0.35f;
    private const float BoardHalf = 4.5f;   // 盤の中心から端まで（マス）
    private const float ScreenHalfW = 10f;  // 覆う範囲（画面の端より少し広く）
    private const float ScreenHalfH = 5.6f;

    private static readonly Color DoomLight = new Color(1f, 0.80f, 0.74f); // 世界の終わりのような、赤みがかった白い光
    private static readonly Color StormBack = new Color(0.030f, 0.026f, 0.036f);

    private GameSystem gameSystem;
    private GameBoard gameBoard;
    private BossView bossView;               // 盤の上のボス（棋士戦は null）
    private BossAttackFx fx;
    private BossDef def;
    private int level;
    private int layer;
    private bool Ex => level == KishiLevels.ExHard;
    private bool Stormy => Ex && !def.IsFortress; // 黒雲・落雷・差し込む光・盤の上の電流を出すか（要塞のボスは、それぞれの演出だけ）
    // EX-HARD の電流・落雷の色：ボスのオーラの色（大将軍は紫・飛竜は黄緑）。オーラのないボスと、オーラの白い黒鬼王は黄緑
    private Color BoltColor => RuntimeUi.Hex(def.AuraColor != 0 && !HasPack ? def.AuraColor : 0xaeff00);

    private float fade, fadeTo, fadeSpeed = 1f / FadeInSec;
    private bool stormy;                     // 落雷・電流を出している間
    private SpriteRenderer dim;
    private readonly List<Canvas> hiddenHud = new List<Canvas>();
    private readonly List<GameCursor> hiddenCursors = new List<GameCursor>();

    private class Cloud
    {
        public SpriteRenderer Sr;
        public Vector2 Pos;
        public float Speed, Alpha, Shade, Phase;
        public bool Front;
    }
    private readonly List<Cloud> clouds = new List<Cloud>();
    private readonly List<SpriteRenderer> storm = new List<SpriteRenderer>(); // 盤の外の地の色
    private readonly List<SpriteRenderer> shafts = new List<SpriteRenderer>();
    private SpriteRenderer skyGlow;
    private float lightning;                 // 落雷で雲が照らされている強さ（0〜1）
    private float boltIn = 0.35f, sparkIn = 0.2f;

    private class Bolt
    {
        public LineRenderer Glow, Core;
        public float Age, Life, Width, Strength;
    }
    private readonly List<Bolt> bolts = new List<Bolt>();

    // 棋士の駒（置かれるまで隠しておく）
    private class HiddenPiece
    {
        public GamePiece Piece;
        public readonly List<Renderer> Renderers = new List<Renderer>();
        public int BodyCount; // Renderers の先頭から何個が駒の絵か（残りは、あとから付いた光）
        public bool Shown;
    }
    private readonly List<HiddenPiece> pieces = new List<HiddenPiece>();
    private Material whiteMaterial;

    // ------------------------------------------------------------
    //  作る
    // ------------------------------------------------------------

    // 演出を用意する（ボス・棋士の駒と HUD をすぐ隠す。流し始めるのは PlayAsync）
    public static BossIntroView Prepare(GameSystem system, GameBoard board, BossDef def, int level)
    {
        BossIntroView v = new GameObject("BossIntro").AddComponent<BossIntroView>();
        v.transform.SetParent(board.transform, false);
        v.gameSystem = system;
        v.gameBoard = board;
        v.def = def;
        v.level = level;
        v.Build();
        return v;
    }

    void Build()
    {
        GameObject image = GameObject.Find("BoardImage");
        SpriteRenderer board = image != null ? image.GetComponent<SpriteRenderer>() : null;
        layer = board != null ? board.sortingLayerID : 0;
        fx = gameObject.AddComponent<BossAttackFx>();
        fx.Init(layer, StormOrder);
        _ = MagicSprites.ShockRing; // 画像を先に作っておく（雄たけびの瞬間に引っかからないように）
        dim = NewSprite("Dim", MagicSprites.Square, DimOrder);
        dim.transform.localScale = new Vector3(40f, 40f, 1f);
        dim.color = Color.clear;

        if (def.IsShogiBoss) HidePieces();
        else
        {
            foreach (BossView v in FindObjectsByType<BossView>(FindObjectsSortMode.None)) if (v.IsMain) bossView = v;
            if (bossView != null) bossView.BeginIntro();
        }
        if (HasTroops) BuildTroops();
        if (Stormy) BuildStorm();
        if (IsDragon) BuildDragon();
        HideHud();
    }

    void OnDestroy()
    {
        Restore();
        if (whiteMaterial != null) Destroy(whiteMaterial);
        if (bitMaterial != null) Destroy(bitMaterial);
        if (flameMaterial != null) Destroy(flameMaterial);
        if (flameInnerMaterial != null) Destroy(flameInnerMaterial);
    }

    // 隠したものを全部戻す（途中でやめたときも、ここで必ず戻る）
    void Restore()
    {
        foreach (Canvas c in hiddenHud) if (c != null) c.enabled = true;
        hiddenHud.Clear();
        foreach (GameCursor c in hiddenCursors) if (c != null) c.SetVisible(true);
        hiddenCursors.Clear();
        foreach (HiddenPiece p in pieces) Show(p);
        pieces.Clear();
        if (bossView != null) bossView.EndIntro();
        bossView = null;
    }

    // 対局の HUD と、盤の上のカーソルの枠を隠す（一時停止のメニュー・説明・カットイン・ロード中の画面は残す）
    void HideHud()
    {
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!c.isRootCanvas || !c.enabled || c.renderMode != RenderMode.ScreenSpaceOverlay || c.sortingOrder > 200) continue;
            if (c.name == PauseMenuView.CanvasName || hiddenHud.Contains(c)) continue;
            c.enabled = false;
            hiddenHud.Add(c);
        }
        foreach (GameCursor c in FindObjectsByType<GameCursor>(FindObjectsSortMode.None))
        {
            if (!c.IsVisible) continue;
            c.SetVisible(false);
            hiddenCursors.Add(c);
        }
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
    //  流れ
    // ------------------------------------------------------------

    // 演出を流し、帯が閉じるまで待つ（NORMAL・HARD は約 4 秒、EX-HARD は約 5 秒。鬼王シリーズは 1 秒ほど・大将軍は 2 秒半ほど長い。飛竜は約 7 秒半（EX-HARD は約 8 秒半）。要塞は約 5〜6 秒）
    public async Awaitable PlayAsync(CancellationToken token)
    {
        HideHud(); // 用意したあとに作られた HUD も隠す
        try
        {
            fadeTo = 1f;
            stormy = Stormy;
            if (Stormy)
            {
                fx.Shake(5f, 1f);
                await Awaitable.WaitForSecondsAsync(HasPack || HasTroops || IsDragon ? 0.7f : 0.95f, token);
            }
            else await Awaitable.WaitForSecondsAsync(FadeInSec, token);

            if (def.IsFortress) await FortressEntrance(token);
            else if (IsDragon) await DragonRoar(await DragonEntrance(token), token);
            else
            {
                Vector2 center;
                if (def.IsShogiBoss) center = await PlacePieces(token);
                else if (HasTroops) center = await MarchIn(token);
                else center = await DropBoss(token);

                await Awaitable.WaitForSecondsAsync(0.4f, token);
                if (HasTroops) Command(center);
                Roar(center);
                await Awaitable.WaitForSecondsAsync(Ex ? 0.75f : 0.5f, token);
            }
            if (HasPack) fx.After(LeaveAt, LeavePack);
            if (HasTroops) fx.After(0.5f, HideTroops); // 跳ね終わったら、本物の駒に入れ替える
            string title = def.IsFortress ? $"{def.Name}の主" : def.Title;
            await CutInEffect.Instance.PlayBossNameAsync(title, def.PieceName, level > KishiLevels.Normal ? KishiLevels.Label(level) : "",
                IsMoonKing ? HoloCyan : Ex ? Color.Lerp(BoltColor, Color.white, HasTroops ? 0.35f : 0f) : IsDragon ? DragonAccent : RuntimeUi.Hex(0xffd54a), Stormy, token);
        }
        finally
        {
            Finish();
        }
    }

    // HUD とボスを戻し、暗さと黒雲は少しかけて消す
    void Finish()
    {
        if (this == null) return;
        HideTroops();
        Restore();
        HidePack();
        stormy = false;
        fadeTo = 0f;
        fadeSpeed = Stormy ? 1.4f : 2.5f;
        Destroy(gameObject, 1.2f);
    }

    // ------------------------------------------------------------
    //  盤の上のボス：上から落ちてくる
    // ------------------------------------------------------------

    async Awaitable<Vector2> DropBoss(CancellationToken token)
    {
        BossState b = gameSystem.Boss;
        Vector2 center = CenterOf(b);
        float half = Mathf.Max(b.w, b.h) * 0.5f;
        if (bossView == null) return center;
        if (HasPack) await RunPack(center, token);

        for (float t = 0f; t < DropSec; t += Time.deltaTime)
        {
            float k = t / DropSec;
            bossView.SetIntroDrop(1f - k * k); // 落ちるほど速く
            await Awaitable.NextFrameAsync(token);
        }
        bossView.LandIntro();
        KnockPack(center);

        Color color = RuntimeUi.Hex(def.Color);
        fx.Landing(center, half, color);
        fx.After(0.1f, () => fx.DustRing(center, half * 1.1f, 26, 9f));
        Streaks(center, half, 20, 5.5f, Color.white);
        if (Ex) LandingStrikes(center, half);
        return center;
    }

    // EX-HARD：着地（王将が置かれた瞬間・大号令）に合わせて、周りへ雷が落ちる
    void LandingStrikes(Vector2 center, float half)
    {
        lightning = 1f;
        fx.Flash(DoomLight, 0.22f, 0.3f);
        for (int i = 0; i < 3; i++)
        {
            float x = center.x + (i - 1) * (half + 0.9f) + Random.Range(-0.3f, 0.3f);
            AddBolt(new Vector2(x + Random.Range(-1.2f, 1.2f), ScreenHalfH), new Vector2(x, center.y - Random.Range(0f, half)), 0.45f, 0.13f, 0.4f, FrontOrder - 10);
        }
        for (int i = 0; i < 10; i++)
        {
            float r = (i + Random.value) / 10f * Mathf.PI * 2f;
            Vector2 d = new Vector2(Mathf.Cos(r), Mathf.Sin(r));
            AddBolt(center + d * half * 0.8f, center + d * (half + Random.Range(1.6f, 3.4f)), Random.Range(0.3f, 0.5f), 0.06f, 0.26f, BoltOrder);
        }
    }

    // ------------------------------------------------------------
    //  雄たけび
    // ------------------------------------------------------------

    // 衝撃の輪と光の筋を、間をあけて何度もまき散らす
    void Roar(Vector2 center)
    {
        int waves = Ex ? 8 : 5;
        const float gap = 0.12f;
        float half = def.IsShogiBoss ? 0.6f : 1.4f;
        if (bossView != null) bossView.RoarIntro(waves * gap + 0.25f);
        fx.Shake(Ex ? 26f : 17f, waves * gap + 0.4f);
        for (int i = 0; i < waves; i++)
        {
            int n = i;
            fx.After(i * gap, () =>
            {
                Color c = Ex && n % 2 == 1 ? BoltColor : n % 2 == 1 ? DoomLight : Color.white;
                Ring(center, c, Ex ? 11f : 8.5f, 0.6f);
                Streaks(center, half, Ex ? 22 : 14, 7.5f, c);
                fx.DustRing(center, half, Ex ? 9 : 6, 8f);
                CheerPack(n);
                CheerTroops(n);
                if (!Ex || n % 3 != 0) return;
                lightning = Mathf.Max(lightning, 0.8f);
                BackgroundStrike();
            });
        }
    }

    // 半径 radius まで広がる衝撃の輪（細い。fx.Shockwave は大きく広げると線が太くなり、盤が隠れる）
    void Ring(Vector2 center, Color color, float radius, float sec)
    {
        SpriteRenderer sr = NewSprite("RoarRing", MagicSprites.ShockRing, FrontOrder - 6);
        Transform t = sr.transform;
        t.localPosition = center;
        t.localScale = Vector3.one * 0.8f;
        sr.color = new Color(color.r, color.g, color.b, 0.8f);
        Sequence seq = DOTween.Sequence().SetLink(sr.gameObject);
        seq.Join(t.DOScale(radius, sec).SetEase(Ease.OutCubic));
        seq.Join(sr.DOFade(0f, sec).SetEase(Ease.InQuad));
        seq.OnComplete(() => Destroy(sr.gameObject));
    }

    // center の周り（half の外）から外へ飛び散る光の筋
    void Streaks(Vector2 center, float half, int count, float reach, Color color)
    {
        float start = Random.value * 360f;
        for (int i = 0; i < count; i++)
        {
            float deg = start + (i + Random.Range(-0.4f, 0.4f)) * 360f / count;
            Vector2 d = new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad));
            SpriteRenderer sr = NewSprite("Streak", MagicSprites.Glow, FrontOrder - 5);
            Transform t = sr.transform;
            float life = Random.Range(0.28f, 0.48f), far = half + reach * Random.Range(0.55f, 1f);
            t.localPosition = center + d * half;
            t.localRotation = Quaternion.Euler(0f, 0f, deg);
            t.localScale = new Vector3(0.6f, 0.07f, 1f);
            sr.color = new Color(color.r, color.g, color.b, 0.75f);
            Sequence seq = DOTween.Sequence().SetLink(sr.gameObject);
            seq.Join(t.DOLocalMove(center + d * far, life).SetEase(Ease.OutCubic));
            seq.Join(t.DOScaleX(Random.Range(2.2f, 3.8f), life).SetEase(Ease.OutCubic));
            seq.Join(sr.DOFade(0f, life).SetEase(Ease.InQuad));
            seq.OnComplete(() => Destroy(sr.gameObject));
        }
    }

    // ------------------------------------------------------------
    //  棋士：駒が白い光に包まれて置かれていく
    // ------------------------------------------------------------

    void HidePieces()
    {
        foreach (GamePiece p in gameBoard.Pieces())
        {
            if (p == null || p.player != PlayerType.Player2) continue;
            HiddenPiece h = new HiddenPiece { Piece = p };
            Hide(h);
            h.BodyCount = h.Renderers.Count;
            pieces.Add(h);
        }
        Shader shader = Resources.Load<Shader>("Shaders/WhiteSilhouette");
        if (shader != null && shader.isSupported) whiteMaterial = new Material(shader);
        else Debug.LogWarning("白い影のシェーダー（Resources/Shaders/WhiteSilhouette）が使えないので、棋士の駒は光だけで包みます");
    }

    static void Hide(HiddenPiece h)
    {
        foreach (Renderer r in h.Piece.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.enabled) continue;
            r.enabled = false;
            if (!h.Renderers.Contains(r)) h.Renderers.Add(r);
        }
    }

    // 隠したあとに付いた光（陣営オーラなど。GameTickEffects が Update で付ける）も、置かれるまで隠す
    void LateUpdate()
    {
        foreach (HiddenPiece h in pieces) if (!h.Shown && h.Piece != null) Hide(h);
        LateUpdateFortress();
        LateUpdateDragon();
    }

    static void Show(HiddenPiece h)
    {
        h.Shown = true;
        foreach (Renderer r in h.Renderers) if (r != null) r.enabled = true;
        h.Renderers.Clear();
    }

    // 王将のほかの駒をランダムな順に（だんだん速く）置き、最後に王将を置く。王将の位置を返す
    async Awaitable<Vector2> PlacePieces(CancellationToken token)
    {
        List<HiddenPiece> order = new List<HiddenPiece>(pieces);
        HiddenPiece king = order.Find(h => h.Piece.type == PieceType.King);
        if (king != null) order.Remove(king);
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        for (int i = 0; i < order.Count; i++)
        {
            Place(order[i], 0.2f, 1.9f, false);
            await Awaitable.WaitForSecondsAsync(Mathf.Lerp(0.14f, 0.05f, i / (float)Mathf.Max(1, order.Count - 1)), token);
        }
        if (king == null) return Vector2.zero;

        await Awaitable.WaitForSecondsAsync(0.4f, token);
        const float sec = 0.4f;
        Vector2 at = king.Piece.transform.localPosition;
        Place(king, sec, 2.6f, true);
        await Awaitable.WaitForSecondsAsync(sec, token);
        fx.Flash(Color.white, 0.45f, 0.35f);
        fx.StrikeLight(at, Color.white, 0.9f);
        Ring(at, Color.white, 6f, 0.6f);
        Ring(at, RuntimeUi.Hex(def.Color), 4f, 0.45f);
        fx.DustRing(at, 0.6f, 26, 7f);
        fx.Crack(at, 2.4f, 2.2f);
        fx.Shake(28f, 0.8f);
        Streaks(at, 0.5f, 24, 5f, Color.white);
        if (Ex) LandingStrikes(at, 0.7f);
        return at;
    }

    // 駒 h を置く：真っ白な駒の形が from 倍から縮みながら降りてきて、sec 秒で盤に着くと、白さが消えて駒が現れる
    void Place(HiddenPiece h, float sec, float from, bool king)
    {
        if (h.Piece == null) return;
        Vector2 at = h.Piece.transform.localPosition;
        Transform shell = new GameObject("PieceLight").transform;
        shell.SetParent(transform, false);
        shell.localPosition = at;
        shell.localRotation = h.Piece.transform.localRotation;
        Vector3 size = h.Piece.transform.localScale;
        shell.localScale = size * from;

        SpriteRenderer halo = NewSprite("Halo", MagicSprites.Glow, FrontOrder - 21);
        halo.transform.SetParent(shell, false);
        halo.transform.localScale = Vector3.one * (king ? 2.6f : 1.9f);
        halo.color = new Color(1f, 1f, 1f, 0f);
        List<SpriteRenderer> whites = new List<SpriteRenderer>();
        if (whiteMaterial != null)
        {
            for (int i = 0; i < h.BodyCount; i++)
            {
                if (!(h.Renderers[i] is SpriteRenderer src) || src.sprite == null || !src.gameObject.activeInHierarchy) continue;
                SpriteRenderer w = NewSprite("White", src.sprite, FrontOrder - 20);
                w.transform.SetParent(shell, false);
                w.transform.localPosition = h.Piece.transform.InverseTransformPoint(src.transform.position);
                w.transform.localRotation = Quaternion.Inverse(h.Piece.transform.rotation) * src.transform.rotation;
                Vector3 s = src.transform.lossyScale, p = h.Piece.transform.lossyScale;
                w.transform.localScale = new Vector3(s.x / p.x, s.y / p.y, 1f);
                w.flipX = src.flipX;
                w.flipY = src.flipY;
                w.sharedMaterial = whiteMaterial;
                w.color = new Color(1f, 1f, 1f, 0f);
                whites.Add(w);
            }
        }

        float rest = king ? 0.7f : 0.4f; // 白さが消えるまで
        Sequence seq = DOTween.Sequence().SetLink(shell.gameObject);
        seq.Insert(0f, shell.DOScale(size, sec).SetEase(Ease.InCubic));
        seq.Insert(0f, halo.DOFade(0.9f, sec * 0.7f));
        foreach (SpriteRenderer w in whites) seq.Insert(0f, w.DOFade(1f, sec * 0.6f));
        seq.InsertCallback(sec, () =>
        {
            Show(h);
            if (king) return;
            fx.Shockwave(at, Color.white, 3.2f, 0.3f);
            fx.Dust(at, 3, 0.35f);
            fx.Shake(4f, 0.12f);
        });
        seq.Insert(sec, halo.DOFade(0f, rest).SetEase(Ease.InQuad));
        foreach (SpriteRenderer w in whites) seq.Insert(sec, w.DOFade(0f, rest).SetEase(Ease.InQuad));
        seq.OnComplete(() => Destroy(shell.gameObject));
    }

    // ------------------------------------------------------------
    //  EX-HARD の空（黒雲・差し込む光・落雷・盤の上の電流）
    // ------------------------------------------------------------

    void BuildStorm()
    {
        // 盤の外を黒く塗る（盤の枠が少し残るくらいまで。境目は雲で隠れる）
        foreach (int side in new[] { -1, 1 })
        {
            SpriteRenderer sr = NewSprite("StormBack", MagicSprites.Square, StormOrder - 1);
            float width = ScreenHalfW - BoardHalf;
            sr.transform.localPosition = new Vector3(side * (BoardHalf + 0.35f + width * 0.5f), 0f, -0.02f);
            sr.transform.localScale = new Vector3(width, ScreenHalfH * 2f, 1f);
            storm.Add(sr);
        }
        // 盤の外に渦巻く黒雲（重ねて厚みを出す。明るさを少しずつ変えて、雲の形が見えるようにする）
        for (int i = 0; i < 44; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            Cloud c = NewCloud(StormOrder, Random.Range(3.4f, 5.6f));
            c.Pos = new Vector2(side * Random.Range(BoardHalf + 1.1f, ScreenHalfW), Random.Range(-ScreenHalfH, ScreenHalfH));
            c.Speed = Random.Range(0.12f, 0.4f) * (i % 4 < 2 ? 1f : -1f);
            c.Alpha = Random.Range(0.55f, 0.95f);
            c.Shade = Random.Range(0.05f, 0.22f);
        }
        // 盤の上端にかかる雲
        for (int i = 0; i < 9; i++)
        {
            Cloud c = NewCloud(StormOrder, Random.Range(3.2f, 4.6f));
            c.Pos = new Vector2(Mathf.Lerp(-BoardHalf, BoardHalf, i / 8f), BoardHalf + Random.Range(0.2f, 0.9f));
            c.Speed = 0.1f;
            c.Alpha = 0.8f;
            c.Shade = Random.Range(0.04f, 0.14f);
        }
        // 手前を走る黒雲（盤のふちを横切る。駒が見えなくならないように薄く、上と下の端だけ）
        for (int i = 0; i < 12; i++)
        {
            Cloud c = NewCloud(FrontOrder, Random.Range(2.6f, 4.4f));
            c.Front = true;
            c.Pos = new Vector2(Random.Range(-ScreenHalfW, ScreenHalfW), (i % 2 == 0 ? 1f : -1f) * Random.Range(4.1f, 5.4f));
            c.Speed = Random.Range(3.5f, 7f) * (i % 2 == 0 ? 1f : -1f);
            c.Alpha = Random.Range(0.35f, 0.6f);
            c.Shade = 0.03f;
        }
        // 雲の切れ間から差す光（黒雲（z = -0.03）の後ろから漏れるように、少し奥に置く）
        skyGlow = NewSprite("DoomGlow", MagicSprites.SoftGlow, StormOrder);
        skyGlow.transform.localPosition = new Vector3(0f, ScreenHalfH - 0.4f, -0.025f);
        skyGlow.transform.localScale = new Vector3(20f, 7.5f, 1f);
        float[] at = { -7.2f, -3.1f, 0.6f, 3.9f, 7.6f };
        for (int i = 0; i < at.Length; i++)
        {
            SpriteRenderer sr = NewSprite("DoomShaft", MagicSprites.LightShaft, StormOrder);
            sr.transform.localPosition = new Vector3(at[i], ScreenHalfH + 0.6f, -0.04f);
            sr.transform.localScale = new Vector3(i % 2 == 0 ? 3.2f : 4.6f, 11.5f, 1f);
            sr.transform.localRotation = Quaternion.Euler(0f, 0f, at[i] * 1.6f);
            shafts.Add(sr);
        }
        if (def.HasSky) BuildDarkSky();
    }

    Cloud NewCloud(int order, float size)
    {
        Cloud c = new Cloud { Sr = NewSprite("StormCloud", MagicSprites.StormCloud, order), Phase = Random.value * 10f };
        c.Sr.transform.localScale = new Vector3(size, size * Random.Range(0.6f, 0.85f), 1f);
        c.Sr.flipX = Random.value < 0.5f;
        c.Sr.flipY = Random.value < 0.5f;
        clouds.Add(c);
        return c;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        fade = Mathf.MoveTowards(fade, fadeTo, dt * fadeSpeed);
        Color shade = DimColor;
        shade.a *= fade;
        dim.color = shade;
        UpdateBolts(dt);
        UpdatePack(dt);
        UpdateTroops(dt);
        UpdateFortress(dt);
        UpdateDragon(dt);
        UpdateMotes(dt);
        if (!Stormy) return;

        lightning = Mathf.MoveTowards(lightning, 0f, dt * 3.5f);
        foreach (SpriteRenderer sr in storm)
        {
            Color c = Color.Lerp(StormBack, BoltColor, 0.10f * lightning);
            c.a = fade;
            sr.color = c;
        }
        foreach (Cloud c in clouds)
        {
            c.Pos.x += c.Speed * dt;
            float x = c.Pos.x;
            if (c.Front) x = c.Pos.x = Mathf.Repeat(c.Pos.x + ScreenHalfW + 3f, (ScreenHalfW + 3f) * 2f) - ScreenHalfW - 3f;
            c.Sr.transform.localPosition = new Vector3(x, c.Pos.y + 0.12f * Mathf.Sin(Time.time * 0.8f + c.Phase), -0.03f);
            // 雲の明るさ：ふだんは黒に近い灰（少し赤み）。落雷の瞬間は雷の色に照らされる
            Color color = new Color(c.Shade * 1.12f, c.Shade * 0.98f, c.Shade * 1.05f);
            color = Color.Lerp(color, BoltColor * 0.55f, lightning * (c.Front ? 0.08f : 0.22f));
            color.a = c.Alpha * fade;
            c.Sr.color = color;
        }
        float flicker = 0.85f + 0.15f * Mathf.Sin(Time.time * 2.3f);
        skyGlow.color = new Color(DoomLight.r, DoomLight.g, DoomLight.b, 0.5f * fade * flicker);
        for (int i = 0; i < shafts.Count; i++)
            shafts[i].color = new Color(DoomLight.r, DoomLight.g, DoomLight.b, (0.13f + 0.05f * Mathf.Sin(Time.time * 1.7f + i * 1.9f)) * fade);

        if (!stormy) return;
        boltIn -= dt;
        if (boltIn <= 0f)
        {
            boltIn = Random.Range(0.28f, 0.65f);
            BackgroundStrike();
        }
        sparkIn -= dt;
        if (sparkIn <= 0f)
        {
            sparkIn = Random.Range(0.07f, 0.16f);
            FieldSpark();
        }
    }

    // 盤の外（背景）に落ちる雷。枝分かれを 1 本付ける
    void BackgroundStrike()
    {
        float side = Random.value < 0.5f ? -1f : 1f;
        Vector2 top = new Vector2(side * Random.Range(5.4f, 8.6f), ScreenHalfH);
        Vector2 foot = new Vector2(side * Random.Range(5.4f, 8.6f), Random.Range(-5f, -1.5f));
        AddBolt(top, foot, Random.Range(0.28f, 0.45f), 0.1f, 0.42f, BoltOrder);
        Vector2 mid = Vector2.Lerp(top, foot, Random.Range(0.3f, 0.6f));
        AddBolt(mid, mid + new Vector2(Random.Range(-1.8f, 1.8f), Random.Range(-2.4f, -1.2f)), 0.24f, 0.05f, 0.3f, BoltOrder);
        lightning = Mathf.Max(lightning, 0.75f);
    }

    // 盤の上を走る細い電流（駒の下）
    void FieldSpark()
    {
        Vector2 from = new Vector2(Random.Range(-BoardHalf, BoardHalf), Random.Range(-BoardHalf, BoardHalf));
        float deg = Random.value * Mathf.PI * 2f;
        Vector2 to = from + new Vector2(Mathf.Cos(deg), Mathf.Sin(deg)) * Random.Range(1.2f, 2.8f);
        to = new Vector2(Mathf.Clamp(to.x, -BoardHalf, BoardHalf), Mathf.Clamp(to.y, -BoardHalf, BoardHalf));
        AddBolt(from, to, Random.Range(0.16f, 0.3f), 0.035f, 0.2f, BoltOrder);
    }

    // ------------------------------------------------------------
    //  稲妻（太く薄い光と、細く白い芯の 2 本の線）
    // ------------------------------------------------------------

    void AddBolt(Vector2 from, Vector2 to, float life, float width, float jitter, int order)
    {
        Bolt b = bolts.Find(x => x.Age >= x.Life);
        if (b == null)
        {
            b = new Bolt { Glow = NewLine("BoltGlow"), Core = NewLine("BoltCore") };
            bolts.Add(b);
        }
        int n = Mathf.Clamp(Mathf.RoundToInt((to - from).magnitude * 2.4f), 5, 22);
        Vector2 along = (to - from).normalized, across = new Vector2(-along.y, along.x);
        b.Glow.positionCount = b.Core.positionCount = n;
        for (int i = 0; i < n; i++)
        {
            float t = i / (n - 1f);
            Vector2 p = Vector2.Lerp(from, to, t);
            if (i > 0 && i < n - 1) p += across * Random.Range(-jitter, jitter);
            b.Glow.SetPosition(i, new Vector3(p.x, p.y, -0.05f));
            b.Core.SetPosition(i, new Vector3(p.x, p.y, -0.06f));
        }
        b.Glow.sortingOrder = b.Core.sortingOrder = order;
        b.Age = 0f;
        b.Life = life;
        b.Width = width;
        b.Strength = Random.Range(0.8f, 1f);
        b.Glow.enabled = b.Core.enabled = true;
        PaintBolt(b); // 線の最初の太さ（1 マス・白）のまま描かれないように、すぐ塗る
    }

    LineRenderer NewLine(string name)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(transform, false);
        LineRenderer line = obj.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.sharedMaterial = dim.sharedMaterial;
        line.sortingLayerID = layer;
        line.numCornerVertices = 2;
        return line;
    }

    void UpdateBolts(float dt)
    {
        foreach (Bolt b in bolts)
        {
            if (b.Age >= b.Life) continue;
            b.Age += dt;
            if (b.Age >= b.Life)
            {
                b.Glow.enabled = b.Core.enabled = false;
                continue;
            }
            PaintBolt(b);
        }
    }

    void PaintBolt(Bolt b)
    {
        float k = b.Age / b.Life;
        float a = Mathf.Clamp01((1f - k) * 1.8f) * (0.65f + 0.35f * Mathf.Sin(k * 38f)) * b.Strength; // またたきながら消える
        Paint(b.Glow, BoltColor, 0.4f * a, b.Width * 4f);
        Paint(b.Core, Color.Lerp(BoltColor, Color.white, 0.7f), a, b.Width);
    }

    static void Paint(LineRenderer line, Color color, float alpha, float width)
    {
        color.a = alpha;
        line.startColor = line.endColor = color;
        line.startWidth = width;
        line.endWidth = width * 0.45f;
    }
}

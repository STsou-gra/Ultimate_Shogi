using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using TMPro;

// 超常魔法「停止世界」（時間停止）の見た目（Prototype の Game.js の setTimeStopLook・setHeld・renderTimeStopMarks・refreshTimeStopHud）。
//
//  ・色の反転 … 時間停止中は画面（盤・駒・背景）の色を反転する（画面を覆うスプライトに Resources/Shaders/InvertScreen を使う）。
//               始まるときは少しずつ反転し、解除のときはガラスが砕けた瞬間（MagicFx.TimeStopBreakTime）に戻る
//  ・残り回数 … 画面の上に「時間停止中」・残り回数の円グラフと「残り N 回」・「解除 [Q]」ボタン（発動したプレイヤーが操作できるときだけ押せる）
//  ・予定の駒 … 取られる予定・消える予定の駒は灰色にして、ほかの駒の下に残す（上に駒が重なっていれば少しずらす）。爆発する予定の火薬は色のまま
//  ・予定の印 … 爆発の範囲と、変わるマス（穴・壁・破壊・炎上で色を変える）を枠で囲む。文字は出さない。取り・消失は灰色の駒で分かる
//  ・当てた攻撃 … ボス・巨人・防壁・壁に当てた回数だけ、凍りついた火花をそのマスに重ねる（TimeStopView.Hits.cs）
// 時間停止の決まりと処理は GameSystem.TimeStop.cs。残り回数の表示（TimeStopHud）は Board シーンのスキルボタンのある Canvas に置いてある。
// 色の反転の板と予定の印は、盤や駒に合わせて実行時に作る
// GameSystem.Start（対局の準備）のあとに Start を呼ぶ（錬成できる駒・対局の状態を読むので）
[DefaultExecutionOrder(100)]
public partial class TimeStopView : MonoBehaviour
{
    private const float PX = 1f / 66f; // プロトタイプの1マス(66px) = Unity の1マス

    [Header("References (未指定ならシーンから探す)")]
    [SerializeField] private GameSystem gameSystem;
    [SerializeField] private GameBoard gameBoard;

    [Header("残り回数と「解除」ボタン（シーンの部品。画面の上）")]
    [SerializeField] private RectTransform hud;
    [SerializeField] private Image pieFill;
    [SerializeField] private TextMeshProUGUI countText;
    [SerializeField] private Button releaseButton;
    [SerializeField] private TextMeshProUGUI releaseLabel;

    [Header("Sorting")]
    [SerializeField] private int invertOrder = 430; // 文字(400)より手前（それより奥に描かれたものの色を反転する）。閃光・カットイン（Canvas）は反転しない
    [SerializeField] private int markOrder = 440;   // 予定の印（反転の手前に描くので、元の色のまま見える）
    [SerializeField] private int heldOrderOffset = -8; // 予定の駒をほかの駒(10)の下・盤(0)の上に置く

    private static readonly Color FallbackTint = new Color(0.1f, 0.15f, 0.45f, 0.35f); // 反転のシェーダーが使えないときの代わり

    private Camera cam;
    private SpriteRenderer invert;
    private Material invertMaterial;
    private bool canInvert;
    private float invertAmount;
    private Tween invertTween;

    private int shownSecLeft = -2;
    private int shownRemaining = -1;

    private Transform marksRoot;

    private class HeldLook
    {
        public SpriteRenderer[] renderers;
        public Color[] colors;
        public int[] orders;
    }
    private readonly Dictionary<GamePiece, HeldLook> held = new Dictionary<GamePiece, HeldLook>();

    void Start()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        if (gameBoard == null) gameBoard = FindAnyObjectByType<GameBoard>();
        cam = Camera.main;
        hud.gameObject.SetActive(false);
        if (gameSystem == null || gameBoard == null) return;

        BuildInvert();
        releaseButton.onClick.AddListener(() => gameSystem.ReleaseTimeStop());
        marksRoot = new GameObject("TimeStopMarks").transform;
        marksRoot.SetParent(gameBoard.transform, false);
        marksRoot.localPosition = new Vector3(0f, 0f, -0.07f);
        hitsRoot = new GameObject("TimeStopHits").transform;
        hitsRoot.SetParent(gameBoard.transform, false);
        hitsRoot.localPosition = marksRoot.localPosition;

        gameSystem.TimeStopStarted += OnStarted;
        gameSystem.TimeStopUpdated += OnUpdated;
        gameSystem.TimeStopResolving += OnResolving;
        gameSystem.TimeStopMarks += OnMarks;
        gameSystem.PieceHeldChanged += OnPieceHeld;
        gameSystem.StateImported += OnStateImported;
    }

    void OnDestroy()
    {
        if (gameSystem != null)
        {
            gameSystem.TimeStopStarted -= OnStarted;
            gameSystem.TimeStopUpdated -= OnUpdated;
            gameSystem.TimeStopResolving -= OnResolving;
            gameSystem.TimeStopMarks -= OnMarks;
            gameSystem.PieceHeldChanged -= OnPieceHeld;
            gameSystem.StateImported -= OnStateImported;
        }
        if (invert != null) Destroy(invert.gameObject);
        if (invertMaterial != null) Destroy(invertMaterial);
    }

    // ------------------------------------------------------------
    //  GameSystem からの通知
    // ------------------------------------------------------------
    void OnStarted(TimeStopState ts)
    {
        SetInverted(true);
        RenderMarks(ts, -1);
        RefreshHud(true);
    }

    void OnUpdated(TimeStopState ts, bool counted)
    {
        RenderMarks(ts, -1);
        RefreshHeldOffsets();
        RefreshHud(counted);
    }

    // 時間が動き出す：ガラスが砕けた瞬間に反転をやめる。残り回数の表示は消す
    void OnResolving(TimeStopState ts)
    {
        RefreshHud(false);
        DOVirtual.DelayedCall(MagicFx.TimeStopBreakTime, () => SetInverted(false), false).SetLink(gameObject);
    }

    void OnMarks(TimeStopState ts, int upto)
    {
        RenderMarks(ts, upto);
    }

    void OnPieceHeld(GamePiece piece, bool on, bool gray)
    {
        SetHeld(piece, on, gray);
        RefreshHeldOffsets();
    }

    // 局面を読み込んだ：前の局面の予定の駒（もう破棄された）を忘れ、時間停止中かどうかに表示を合わせる。
    // 読み込んだ局面の予定の駒は、このあと PieceHeldChanged で届く
    void OnStateImported()
    {
        held.Clear();
        TimeStopState ts = gameSystem.TimeStop;
        SetInverted(ts != null);
        SyncHits(null, -1, false); // 前の局面の火花を消し、読み込んだ局面の分は演出なしで並べる
        SyncHits(ts, -1, false);
        RenderMarks(ts, -1);
        RefreshHud(false);
    }

    // ------------------------------------------------------------
    //  毎フレーム
    // ------------------------------------------------------------
    void Update()
    {
        if (hud == null || gameSystem == null) return;
        TimeStopState ts = gameSystem.TimeStop;
        bool show = ts != null && gameSystem.IsInTurn;
        if (hud.gameObject.activeSelf != show) hud.gameObject.SetActive(show);
        if (!show) return;
        releaseButton.interactable = gameSystem.CanReleaseTimeStop;
        // 合戦将棋型は残り秒も出す（回数か秒数の早いほうで解除）
        int sec = gameSystem.Policy.TimeStopSecLeft(ts);
        if (ts.Remaining != shownRemaining || sec != shownSecLeft) RefreshHud(false);
    }

    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;

        // 反転の板はカメラについていく（揺れ・回転しても画面を覆う）
        if (invert != null && invert.gameObject.activeSelf && cam != null)
        {
            Vector3 c = cam.transform.position;
            float z = gameBoard != null ? gameBoard.transform.position.z - 1f : 0f;
            invert.transform.position = new Vector3(c.x, c.y, z);
        }
    }

    // ------------------------------------------------------------
    //  色の反転
    // ------------------------------------------------------------
    void BuildInvert()
    {
        Shader shader = Resources.Load<Shader>("Shaders/InvertScreen");
        if (shader == null) shader = Shader.Find("UltimateShogi/InvertScreen");
        canInvert = shader != null && shader.isSupported;
        if (!canInvert) Debug.LogWarning("色の反転のシェーダー（Resources/Shaders/InvertScreen）が使えないので、時間停止中は画面を青く暗くするだけにします");

        invert = new GameObject("TimeStopInvert").AddComponent<SpriteRenderer>();
        invert.sprite = MagicSprites.Square;
        invert.sortingOrder = invertOrder;
        if (canInvert)
        {
            invertMaterial = new Material(shader);
            invert.sharedMaterial = invertMaterial;
        }
        float halfH = cam != null && cam.orthographic ? cam.orthographicSize : 5f;
        float halfW = halfH * (cam != null ? cam.aspect : 16f / 9f);
        // カメラが回っても揺れても覆えるよう、画面の対角線より大きい正方形にする
        float size = Mathf.Sqrt(halfW * halfW + halfH * halfH) * 2f + 4f;
        invert.transform.localScale = new Vector3(size, size, 1f);
        ApplyInvert(0f);
        invert.gameObject.SetActive(false);
    }

    // on なら少しずつ反転する（0.45 秒）。off ならすぐ戻す（ガラスが砕けた瞬間）
    void SetInverted(bool on)
    {
        if (invert == null) return;
        invertTween?.Kill();
        if (on)
        {
            invert.gameObject.SetActive(true);
            invertTween = DOVirtual.Float(invertAmount, 1f, 0.45f, ApplyInvert).SetEase(Ease.OutQuad).SetLink(gameObject);
        }
        else
        {
            ApplyInvert(0f);
            invert.gameObject.SetActive(false);
        }
    }

    void ApplyInvert(float amount)
    {
        invertAmount = amount;
        if (invert == null) return;
        invert.color = canInvert ? new Color(1f, 1f, 1f, amount) : WithAlpha(FallbackTint, FallbackTint.a * amount);
    }

    // ------------------------------------------------------------
    //  予定の駒（灰色にして、ほかの駒の下に残す）
    // ------------------------------------------------------------
    void SetHeld(GamePiece piece, bool on, bool gray)
    {
        if (piece == null) return;
        Transform t = piece.transform;
        if (on)
        {
            if (held.ContainsKey(piece)) return;
            DOTween.Kill(t, true); // 移動の演出が残っていれば終わらせる
            HeldLook look = new HeldLook { renderers = piece.GetComponentsInChildren<SpriteRenderer>(true) };
            look.colors = new Color[look.renderers.Length];
            look.orders = new int[look.renderers.Length];
            for (int i = 0; i < look.renderers.Length; i++)
            {
                SpriteRenderer sr = look.renderers[i];
                look.colors[i] = sr.color;
                look.orders[i] = sr.sortingOrder;
                sr.sortingOrder += heldOrderOffset;
                if (gray)
                {
                    float l = sr.color.grayscale * 0.7f;
                    sr.color = new Color(l, l, l, sr.color.a * 0.9f);
                }
            }
            held[piece] = look;
            return;
        }

        if (!held.TryGetValue(piece, out HeldLook prev)) return;
        held.Remove(piece);
        DOTween.Kill(t, false);
        for (int i = 0; i < prev.renderers.Length; i++)
        {
            SpriteRenderer sr = prev.renderers[i];
            if (sr == null) continue;
            sr.color = prev.colors[i];
            sr.sortingOrder = prev.orders[i];
        }
        Vector2 cell = GameHelper.CalcPanelLocation(piece.X, piece.Y);
        t.localPosition = new Vector3(cell.x, cell.y, t.localPosition.z);
    }

    // 予定の駒の上に別の駒が重なっていれば、予定の駒を画面で左上へ少しずらす
    void RefreshHeldOffsets()
    {
        if (gameBoard == null) return;
        List<GamePiece> gone = new List<GamePiece>();
        foreach (KeyValuePair<GamePiece, HeldLook> kv in held)
        {
            GamePiece p = kv.Key;
            if (p == null)
            {
                gone.Add(p);
                continue;
            }
            Vector2 cell = GameHelper.CalcPanelLocation(p.X, p.Y);
            Vector3 target = new Vector3(cell.x, cell.y, p.transform.localPosition.z);
            GamePiece on = gameBoard.GetPieceAt(p.X, p.Y);
            if (on != null && on != p) target += (ScreenUpLocal() - ScreenRightLocal()) * (9f * PX);
            p.transform.DOKill(false);
            p.transform.DOLocalMove(target, 0.2f).SetLink(p.gameObject);
        }
        foreach (GamePiece p in gone) held.Remove(p);
    }

    // ------------------------------------------------------------
    //  予定の印
    // ------------------------------------------------------------

    // i 番目の予定 e の印を出すか（upto 番目までは処理済みとする）
    static bool IsMarkShown(TimeStopPending e, int i, int upto)
    {
        return i > upto && !TimeStopState.IsUndone(e) && (upto >= 0 || !e.Done);
    }

    // upto 番目までを処理済みとして描く（state が null なら全部消す）
    void RenderMarks(TimeStopState ts, int upto)
    {
        if (marksRoot == null) return;
        for (int i = marksRoot.childCount - 1; i >= 0; i--) Destroy(marksRoot.GetChild(i).gameObject);
        SyncHits(ts, upto, true);
        if (ts == null) return;

        for (int i = 0; i < ts.Pending.Count; i++)
        {
            TimeStopPending e = ts.Pending[i];
            if (!IsMarkShown(e, i, upto) || IsHit(e)) continue; // 当てた攻撃は火花で見せる（SyncHits）
            switch (e.Kind)
            {
                case TimeStopKind.Explode:
                {
                    int r = MatchConfig.ExplosionRadius;
                    Frame(Mathf.Max(0, e.At.x - r), Mathf.Min(8, e.At.x + r), Mathf.Max(0, e.At.y - r), Mathf.Min(8, e.At.y + r), Hex(0xff6d00), 0.12f, 3f);
                    break;
                }
                case TimeStopKind.Cell:
                {
                    Color color;
                    switch (e.CellEffect)
                    {
                        case TimeStopCellEffect.Trap: color = Hex(0x7e57c2); break;
                        case TimeStopCellEffect.Wall: color = Hex(0xa1887f); break;
                        case TimeStopCellEffect.Break: color = Hex(0x212121); break; // 壁（茶）と見分けられるように黒
                        default: color = Hex(0xff6d00); break;
                    }
                    Frame(e.At.x, e.At.x, e.At.y, e.At.y, color, 0.15f, 2f);
                    break;
                }
            }
        }
    }

    // x0〜x1 段・y0〜y1 筋のマスを囲む枠（塗りはうっすら）
    void Frame(int x0, int x1, int y0, int y1, Color color, float fillAlpha, float linePx)
    {
        Vector2 a = GameHelper.CalcPanelLocation(x0, y0), b = GameHelper.CalcPanelLocation(x1, y1);
        Vector2 min = Vector2.Min(a, b) - Vector2.one * 0.5f, max = Vector2.Max(a, b) + Vector2.one * 0.5f;
        float inset = 3f * PX;
        min += Vector2.one * inset;
        max -= Vector2.one * inset;
        Vector2 size = max - min, center = (min + max) * 0.5f;

        SpriteRenderer fill = CreateSprite("FrameFill", MagicSprites.Square, WithAlpha(color, fillAlpha), markOrder);
        fill.transform.localPosition = new Vector3(center.x, center.y, 0f);
        fill.transform.localScale = new Vector3(size.x, size.y, 1f);
        float line = linePx * PX;
        Vector3[] pos =
        {
            new Vector3(center.x, max.y - line * 0.5f, -0.001f), new Vector3(center.x, min.y + line * 0.5f, -0.001f),
            new Vector3(max.x - line * 0.5f, center.y, -0.001f), new Vector3(min.x + line * 0.5f, center.y, -0.001f),
        };
        Vector3[] scale =
        {
            new Vector3(size.x, line, 1f), new Vector3(size.x, line, 1f),
            new Vector3(line, size.y, 1f), new Vector3(line, size.y, 1f),
        };
        for (int i = 0; i < 4; i++)
        {
            SpriteRenderer e = CreateSprite("FrameEdge", MagicSprites.Square, WithAlpha(color, 0.9f), markOrder);
            e.transform.localPosition = pos[i];
            e.transform.localScale = scale[i];
        }
    }

    SpriteRenderer CreateSprite(string name, Sprite sprite, Color color, int order)
    {
        SpriteRenderer sr = new GameObject(name).AddComponent<SpriteRenderer>();
        sr.transform.SetParent(marksRoot, false);
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingOrder = order;
        return sr;
    }

    // 画面の右・上を盤のローカルの向きにしたもの（カメラが 180° 回っていても見た目の右・上）
    Vector3 ScreenRightLocal()
    {
        Vector3 v = cam != null ? cam.transform.right : Vector3.right;
        v = gameBoard != null ? gameBoard.transform.InverseTransformDirection(v) : v;
        v.z = 0f;
        return v.normalized;
    }

    Vector3 ScreenUpLocal()
    {
        Vector3 v = cam != null ? cam.transform.up : Vector3.up;
        v = gameBoard != null ? gameBoard.transform.InverseTransformDirection(v) : v;
        v.z = 0f;
        return v.normalized;
    }

    // ------------------------------------------------------------
    //  残り回数と「解除」ボタン（画面の上）
    // ------------------------------------------------------------
    // 残り回数の表示を更新する（bump なら数字を弾ませる）
    void RefreshHud(bool bump)
    {
        if (hud == null || gameSystem == null) return;
        TimeStopState ts = gameSystem.TimeStop;
        if (ts == null)
        {
            hud.gameObject.SetActive(false);
            shownRemaining = -1;
            return;
        }
        shownRemaining = ts.Remaining;
        shownSecLeft = gameSystem.Policy.TimeStopSecLeft(ts);
        countText.text = ts.IsUnlimited ? $"あと {Mathf.Max(0, shownSecLeft)} 秒" // 討伐任務：回数の上限なし
            : shownSecLeft >= 0 ? $"残り {ts.Remaining} 回\n<size=70%>あと {shownSecLeft} 秒</size>" : $"残り {ts.Remaining} 回";
        // 解除のキーは発動した席のキー（合戦将棋型：先手 Q・後手 U）
        if (releaseLabel != null) releaseLabel.text = $"解除  [{gameSystem.KeysOf(ts.Owner).LabelOf(SeatAction.Release)}]";
        pieFill.fillAmount = ts.IsUnlimited ? 1f : ts.Total > 0 ? (float)ts.Remaining / ts.Total : 0f;
        if (bump)
        {
            RectTransform rt = countText.rectTransform;
            rt.DOKill(true);
            rt.localScale = Vector3.one * 1.5f;
            rt.DOScale(1f, 0.35f).SetEase(Ease.OutBack, 3f).SetLink(rt.gameObject);
        }
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    static Color Hex(uint rgb)
    {
        return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}

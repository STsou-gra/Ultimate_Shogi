using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

/// <summary>
/// 必殺技カットイン（斜めの帯＋集中線＋技名）。
/// プロトタイプ(index.html)の FX.cutIn を DOTween Sequence で再現したもの。
/// 使い方: await CutInEffect.Instance.PlayAsync("技名", "サブタイトル", color);
/// シーンに置かなくても Instance 参照時に自動生成される。UI は実行時に組み立てるので Prefab 不要。
/// </summary>
public class CutInEffect : MonoBehaviour
{
    // プロトタイプの論理解像度（ピクセル値をそのまま使うための基準）
    private const float W = 1280f;
    private const float H = 800f;

    [Header("References")]
    [SerializeField] private TMP_FontAsset font; // 未設定なら NotoSansJP を Resources から読む
    [SerializeField] private Camera shakeCamera;  // 未設定なら Camera.main をシェイクする
    [SerializeField] private int sortingOrder = 500;

    private static CutInEffect instance;
    public static CutInEffect Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindAnyObjectByType<CutInEffect>();
                if (instance == null) instance = new GameObject("CutInEffect", typeof(RectTransform)).AddComponent<CutInEffect>();
            }
            return instance;
        }
    }

    private Canvas canvas;
    private RectTransform canvasRect;
    private RectTransform particleLayer;
    private Sprite glowSprite;

    // パーティクル（プロトタイプの FX.particle と同じ挙動）
    private class Particle
    {
        public RectTransform rect;
        public Image image;
        public Vector2 velocity;
        public float life, maxLife, drag, scale;
    }
    private readonly List<Particle> particles = new List<Particle>();

    // 画面シェイク
    private Tween shakeTween;
    private RectTransform shakeRect;
    private Vector2 shakeRectOffset;
    private Transform shakeCamTransform;
    private Vector3 shakeCamOffset;

    void Awake()
    {
        if (instance == null) instance = this;
        else if (instance != this) { Destroy(gameObject); return; }

        if (font == null) font = Resources.Load<TMP_FontAsset>("Fonts & Materials/NotoSansJP-Regular SDF");
        BuildCanvas();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        StopShake();
        if (glowSprite != null)
        {
            Destroy(glowSprite.texture);
            Destroy(glowSprite);
        }
    }

    void Update()
    {
        float dt = Mathf.Min(0.05f, Time.deltaTime);
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            Particle p = particles[i];
            p.life -= dt;
            if (p.life <= 0f)
            {
                Destroy(p.rect.gameObject);
                particles.RemoveAt(i);
                continue;
            }
            p.velocity *= Mathf.Pow(p.drag, dt * 60f);
            p.rect.anchoredPosition += p.velocity * dt;
            float k = p.life / p.maxLife;
            Color c = p.image.color;
            c.a = Mathf.Min(1f, k * 1.5f);
            p.image.color = c;
            p.rect.localScale = Vector3.one * (p.scale * (0.3f + 0.7f * k));
        }
    }

    /// <summary>カットインを再生し、演出が終わるまで待つ（約1.4秒）</summary>
    public async Awaitable PlayAsync(string skillName, string sub, Color color, CancellationToken cancellationToken = default)
    {
        var root = CreateRect("CutIn", canvasRect);
        Stretch(root, 300f);
        var materials = new List<Material>();

        // 暗転
        var dim = CreateImage("Dim", root, new Color(0f, 0f, 0f, 0f));
        Stretch(dim.rectTransform, 300f);

        // 斜めの帯（左の画面外からスタート。UI は y 上向きなので回転の符号はプロトタイプと逆）
        var band = CreateRect("Band", root);
        band.anchoredPosition = new Vector2(-W - W / 2f, 0f);
        band.localRotation = Quaternion.Euler(0f, 0f, 0.12f * Mathf.Rad2Deg);
        CreateImage("Back", band, new Color(0f, 0f, 0f, 0.85f)).rectTransform.sizeDelta = new Vector2(W * 3f, 200f);
        CreateImage("Tint", band, new Color(color.r, color.g, color.b, 0.55f)).rectTransform.sizeDelta = new Vector2(W * 3f, 200f);
        var edgeTop = CreateImage("EdgeTop", band, new Color(1f, 1f, 1f, 0.95f)).rectTransform;
        edgeTop.sizeDelta = new Vector2(W * 3f, 6f);
        edgeTop.anchoredPosition = new Vector2(0f, 105f);
        var edgeBottom = CreateImage("EdgeBottom", band, new Color(1f, 1f, 1f, 0.95f)).rectTransform;
        edgeBottom.sizeDelta = new Vector2(W * 3f, 6f);
        edgeBottom.anchoredPosition = new Vector2(0f, -105f);

        // 流れる集中線
        var lines = CreateRect("SpeedLines", band);
        for (int i = 0; i < 60; i++)
        {
            var line = CreateImage("Line", lines, new Color(1f, 1f, 1f, Random.Range(0.15f, 0.6f))).rectTransform;
            line.pivot = new Vector2(0f, 0.5f);
            line.sizeDelta = new Vector2(Random.Range(80f, 320f), Random.Range(1f, 3f));
            line.anchoredPosition = new Vector2(Random.Range(-W * 1.5f, W * 1.5f), Random.Range(-95f, 95f));
        }

        // サブタイトル・技名
        var subText = CreateText("Sub", band, sub, 26f, 4f);
        subText.color = Color.white;
        subText.rectTransform.anchoredPosition = new Vector2(0f, 62f);
        materials.Add(SetupTextMaterial(subText, new Color(0f, 0f, 0f, 1f), 0.3f, null));

        var nameText = CreateText("Name", band, skillName, 104f, 18f);
        nameText.color = Color.white;
        nameText.enableVertexGradient = true;
        Color top = Color.white, bottom = new Color32(0xff, 0xab, 0x00, 0xff);
        nameText.colorGradient = new VertexGradient(top, top, bottom, bottom);
        nameText.rectTransform.anchoredPosition = new Vector2(0f, -18f);
        nameText.rectTransform.localScale = Vector3.one * 2.6f;
        materials.Add(SetupTextMaterial(nameText, new Color32(0x1a, 0x00, 0x00, 0xff), 0.25f, color));

        var seq = DOTween.Sequence();
        seq.Insert(0f, dim.DOFade(0.6f, 0.15f));
        seq.Insert(0f, band.DOAnchorPosX(0f, 0.25f).SetEase(Ease.OutCubic));
        seq.Insert(0.12f, nameText.rectTransform.DOScale(1f, 0.3f).SetEase(Ease.OutBack, 2f));
        seq.Insert(0f, lines.DOAnchorPosX(-600f, 1.3f).SetEase(Ease.Linear));
        seq.InsertCallback(0.3f, () =>
        {
            Shake(root, 12f, 0.35f);
            Flash(root, color, 0.35f, 0.25f);
            Burst(new Color[] { color, Color.white, new Color32(0xff, 0xd5, 0x4a, 0xff) }, 40, 600f, 0.7f);
        });
        seq.Insert(1.15f, band.DOAnchorPosX(W * 2.2f - W / 2f, 0.25f).SetEase(Ease.InCubic));
        seq.Insert(1.2f, dim.DOFade(0f, 0.2f));

        var completion = new AwaitableCompletionSource();
        seq.OnKill(() => completion.TrySetResult());

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, destroyCancellationToken);
        using var registration = linked.Token.Register(() => seq.Kill());
        try
        {
            await completion.Awaitable;
        }
        finally
        {
            StopShake();
            if (root != null) Destroy(root.gameObject);
            foreach (var m in materials) Destroy(m);
        }
        linked.Token.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// 小さなカットイン（画面を暗くしない細い帯＋名前。自動行動の合図など、短く軽い演出。Prototype の fx.miniCutIn）。
    /// 演出が終わるまで待つ（約1.05秒）。y は帯の中心（画面の中央からの論理ピクセル。上が +）
    /// </summary>
    public async Awaitable PlayMiniAsync(string name, string sub, Color color, CancellationToken cancellationToken = default, float y = 0f, MiniCutInStyle style = null)
    {
        const float BW = W * 1.5f;
        var root = CreateRect("MiniCutIn", canvasRect);
        Stretch(root, 300f);
        var materials = new List<Material>();

        // 細い帯（左の画面外からスタート。UI は y 上向きなので回転の符号はプロトタイプと逆）
        var band = CreateRect("Band", root);
        band.anchoredPosition = new Vector2(-W * 0.8f - W / 2f, y);
        band.localRotation = Quaternion.Euler(0f, 0f, 0.06f * Mathf.Rad2Deg);
        CreateImage("Back", band, new Color(0f, 0f, 0f, 0.8f)).rectTransform.sizeDelta = new Vector2(BW, 80f);
        CreateImage("Tint", band, new Color(color.r, color.g, color.b, 0.45f)).rectTransform.sizeDelta = new Vector2(BW, 80f);
        var edgeTop = CreateImage("EdgeTop", band, new Color(1f, 1f, 1f, 0.9f)).rectTransform;
        edgeTop.sizeDelta = new Vector2(BW, 3f);
        edgeTop.anchoredPosition = new Vector2(0f, 42.5f);
        var edgeBottom = CreateImage("EdgeBottom", band, new Color(1f, 1f, 1f, 0.9f)).rectTransform;
        edgeBottom.sizeDelta = new Vector2(BW, 3f);
        edgeBottom.anchoredPosition = new Vector2(0f, -42.5f);

        var subText = CreateText("Sub", band, sub, 15f, 3f);
        subText.color = Color.white;
        subText.rectTransform.anchoredPosition = new Vector2(0f, 24f);
        materials.Add(SetupTextMaterial(subText, new Color(0f, 0f, 0f, 1f), 0.3f, null));

        var nameText = CreateText("Name", band, name, 48f, 8f);
        nameText.color = Color.white;
        nameText.enableVertexGradient = true;
        Color top = Color.white, bottom = style != null ? style.NameBottom : (Color)new Color32(0xff, 0xf5, 0x9d, 0xff);
        nameText.colorGradient = new VertexGradient(top, top, bottom, bottom);
        nameText.rectTransform.anchoredPosition = new Vector2(0f, -8f);
        nameText.rectTransform.localScale = Vector3.one * 1.8f;
        Color outline = style != null ? style.Outline : (Color)new Color32(0x1a, 0x00, 0x00, 0xff);
        materials.Add(SetupTextMaterial(nameText, outline, 0.25f, color));
        Color[] burstColors = style != null && style.Burst != null && style.Burst.Length > 0 ? style.Burst : new Color[] { color, Color.white };

        var seq = DOTween.Sequence();
        seq.Insert(0f, band.DOAnchorPosX(0f, 0.2f).SetEase(Ease.OutCubic));
        seq.Insert(0.08f, nameText.rectTransform.DOScale(1f, 0.25f).SetEase(Ease.OutBack, 2f));
        seq.InsertCallback(0.2f, () =>
        {
            Shake(root, 5f, 0.2f);
            Burst(burstColors, 24, 380f, 0.6f, new Vector2(0f, y));
        });
        seq.Insert(0.85f, band.DOAnchorPosX(W * 1.8f - W / 2f, 0.2f).SetEase(Ease.InCubic));

        var completion = new AwaitableCompletionSource();
        seq.OnKill(() => completion.TrySetResult());

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, destroyCancellationToken);
        using var registration = linked.Token.Register(() => seq.Kill());
        try
        {
            await completion.Awaitable;
        }
        finally
        {
            StopShake();
            if (root != null) Destroy(root.gameObject);
            foreach (var m in materials) Destroy(m);
        }
        linked.Token.ThrowIfCancellationRequested();
    }

    // 対局開始の演出の時間（秒）
    private const float OpeningTextIn = 0.25f;    // 文字が右の画面外から入り始める
    private const float OpeningSlow = 0.75f;      // 中央で減速しきる
    private const float OpeningTextOut = 1.7f;    // 左へ加速し始める
    private const float OpeningTextEnd = 2.1f;    // 左の画面外へ抜ける
    private const float OpeningDrift = 110f;      // 減速している間に左へ流れる速さ（論理ピクセル/秒）

    /// <summary>
    /// 対局開始の演出：画面全体を少し暗くする → 中央に薄黒い帯が上下に開く → 文字が右から入り、中央で大きく減速して、左へ抜ける
    /// → 帯が上下に閉じて、画面が元の明るさに戻る。演出が終わるまで待つ（約2.5秒）
    /// </summary>
    public async Awaitable PlayOpeningAsync(string text, CancellationToken cancellationToken = default)
    {
        const float BandHeight = 210f;
        var root = CreateRect("Opening", canvasRect);
        Stretch(root, 0f);
        var materials = new List<Material>();

        // 画面全体の暗転（盤面が見える程度）
        var dim = CreateImage("Dim", root, new Color(0f, 0f, 0f, 0f));
        Stretch(dim.rectTransform, 300f);

        // 中央の帯（横は画面いっぱい。高さを 0 から広げて上下に開く）と、上下のふちの細い線
        var band = CreateImage("Band", root, new Color(0f, 0f, 0f, 0.6f)).rectTransform;
        band.anchorMin = new Vector2(0f, 0.5f);
        band.anchorMax = new Vector2(1f, 0.5f);
        band.sizeDelta = Vector2.zero;
        band.gameObject.SetActive(false); // 開く前と閉じたあとは、ふちの線も出さない
        Color gold = new Color32(0xff, 0xd5, 0x4a, 0xff);
        foreach (float y in new[] { 0f, 1f })
        {
            var edge = CreateImage("Edge", band, new Color(gold.r, gold.g, gold.b, 0.8f)).rectTransform;
            edge.anchorMin = new Vector2(0f, y);
            edge.anchorMax = new Vector2(1f, y);
            edge.sizeDelta = new Vector2(0f, 3f);
        }

        var label = CreateText("Text", root, text, 128f, 16f);
        label.color = Color.white;
        label.enableVertexGradient = true;
        label.colorGradient = new VertexGradient(Color.white, Color.white, gold, gold);
        materials.Add(SetupTextMaterial(label, new Color32(0x2a, 0x0a, 0x00, 0xff), 0.2f, new Color32(0xff, 0x6f, 0x00, 0xff)));

        // 文字の横の位置：ゆっくり左へ流れる動きに、入り（減速）と抜け（加速）を足す（つなぎ目で速さが変わらない）。
        // Canvas を作った直後は画面の幅がまだ決まっていないので、画面外までの距離は動かすたびに求め、入り始めるまで文字は出さない
        label.enabled = false;
        float halfText = label.preferredWidth / 2f + 80f;
        float middle = (OpeningSlow + OpeningTextOut) / 2f;
        void Place(float t)
        {
            float offscreen = canvasRect.rect.width / 2f + halfText;
            float x = -OpeningDrift * (t - middle);
            if (t < OpeningSlow) x += offscreen * Mathf.Pow((OpeningSlow - t) / (OpeningSlow - OpeningTextIn), 3f);
            else if (t > OpeningTextOut) x -= offscreen * Mathf.Pow((t - OpeningTextOut) / (OpeningTextEnd - OpeningTextOut), 3f);
            label.rectTransform.anchoredPosition = new Vector2(x, 0f);
            label.enabled = true;
        }

        var seq = DOTween.Sequence();
        seq.Insert(0f, dim.DOFade(0.42f, 0.25f));
        seq.InsertCallback(0.1f, () => band.gameObject.SetActive(true));
        seq.Insert(0.1f, band.DOSizeDelta(new Vector2(0f, BandHeight), 0.25f).SetEase(Ease.OutCubic));
        seq.Insert(OpeningTextIn, DOVirtual.Float(OpeningTextIn, OpeningTextEnd, OpeningTextEnd - OpeningTextIn, Place).SetEase(Ease.Linear));
        seq.Insert(OpeningTextEnd - 0.1f, band.DOSizeDelta(Vector2.zero, 0.22f).SetEase(Ease.InCubic));
        seq.InsertCallback(OpeningTextEnd + 0.12f, () => band.gameObject.SetActive(false));
        seq.Insert(OpeningTextEnd, dim.DOFade(0f, 0.4f));

        var completion = new AwaitableCompletionSource();
        seq.OnKill(() => completion.TrySetResult());

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, destroyCancellationToken);
        using var registration = linked.Token.Register(() => seq.Kill());
        try
        {
            await completion.Awaitable;
        }
        finally
        {
            if (root != null) Destroy(root.gameObject);
            foreach (var m in materials) Destroy(m);
        }
        linked.Token.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// ボスの登場演出の名前：画面の下寄りに濃い薄黒の帯が上下に開き、名前が真ん中のあたりでゆっくり左へ流れ、帯が閉じる。
    /// 閉じ終わるまで待つ（約2.3秒）。level は難易度（空なら出さない）、wild は EX-HARD の派手な文字
    /// </summary>
    public async Awaitable PlayBossNameAsync(string title, string bossName, string level, Color accent, bool wild, CancellationToken cancellationToken = default)
    {
        const float BandHeight = 196f, BandY = -205f, Drift = 90f;
        const float Open = 0.28f, CloseAt = 2.05f, Close = 0.24f;
        var root = CreateRect("BossName", canvasRect);
        Stretch(root, 0f);
        var materials = new List<Material>();

        // 帯（横は画面いっぱい）。文字は帯の中だけに見えるので、帯と一緒に開いて閉じる
        var band = CreateImage("Band", root, new Color(0.02f, 0.02f, 0.03f, 0.88f)).rectTransform;
        band.anchorMin = new Vector2(0f, 0.5f);
        band.anchorMax = new Vector2(1f, 0.5f);
        band.anchoredPosition = new Vector2(0f, BandY);
        band.sizeDelta = Vector2.zero;
        band.gameObject.AddComponent<RectMask2D>();
        foreach (float y in new[] { 0f, 1f })
        {
            var edge = CreateImage("Edge", band, new Color(accent.r, accent.g, accent.b, 0.85f)).rectTransform;
            edge.anchorMin = new Vector2(0f, y);
            edge.anchorMax = new Vector2(1f, y);
            edge.pivot = new Vector2(0.5f, y); // 帯の内側に描く（マスクで切れないように）
            edge.sizeDelta = new Vector2(0f, 4f);
        }

        var texts = CreateRect("Texts", band);
        var titleText = CreateText("Title", texts, string.IsNullOrEmpty(level) ? title : $"{title}　<color=#{ColorUtility.ToHtmlStringRGB(accent)}>{level}</color>", 30f, 8f);
        titleText.color = new Color(1f, 1f, 1f, 0.92f);
        titleText.rectTransform.anchoredPosition = new Vector2(0f, 62f);
        materials.Add(SetupTextMaterial(titleText, new Color32(0x10, 0x08, 0x08, 0xff), 0.15f, null));
        var nameText = CreateText("Name", texts, bossName, 104f, 26f);
        nameText.color = Color.white;
        nameText.enableVertexGradient = true;
        nameText.colorGradient = new VertexGradient(Color.white, Color.white, accent, accent);
        nameText.rectTransform.anchoredPosition = new Vector2(0f, -22f);
        materials.Add(SetupTextMaterial(nameText, new Color32(0x1a, 0x06, 0x06, 0xff), 0.18f, wild ? new Color(0.45f, 0.02f, 0.02f, 1f) : Color.black));

        var seq = DOTween.Sequence();
        seq.Insert(0f, band.DOSizeDelta(new Vector2(0f, BandHeight), Open).SetEase(Ease.OutCubic));
        seq.Insert(0f, DOVirtual.Float(Drift / 2f, -Drift / 2f, CloseAt + Close, x => texts.anchoredPosition = new Vector2(x, 0f)).SetEase(Ease.Linear));
        seq.Insert(CloseAt, band.DOSizeDelta(Vector2.zero, Close).SetEase(Ease.InCubic));

        var completion = new AwaitableCompletionSource();
        seq.OnKill(() => completion.TrySetResult());

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, destroyCancellationToken);
        using var registration = linked.Token.Register(() => seq.Kill());
        try
        {
            await completion.Awaitable;
        }
        finally
        {
            if (root != null) Destroy(root.gameObject);
            foreach (var m in materials) Destroy(m);
        }
        linked.Token.ThrowIfCancellationRequested();
    }

    // ---- 演出パーツ ---------------------------------------------------------

    /// <summary>減衰付きのランダム揺れ。カットイン自体とカメラ（盤面）を同時に揺らす</summary>
    private void Shake(RectTransform target, float power, float duration)
    {
        StopShake();
        shakeRect = target;
        Camera cam = shakeCamera != null ? shakeCamera : Camera.main;
        shakeCamTransform = cam != null ? cam.transform : null;
        // 論理ピクセル → ワールド座標の換算（正射影カメラ前提）
        float worldPerPixel = cam != null && cam.orthographic ? cam.orthographicSize * 2f / H : 0.01f;

        shakeTween = DOVirtual.Float(1f, 0f, duration, k =>
        {
            float pw = power * k;
            var offset = new Vector2(Random.Range(-pw, pw), Random.Range(-pw, pw));
            if (shakeRect != null)
            {
                shakeRect.anchoredPosition += offset - shakeRectOffset;
                shakeRectOffset = offset;
            }
            if (shakeCamTransform != null)
            {
                Vector3 camOffset = (Vector3)(offset * worldPerPixel);
                shakeCamTransform.localPosition += camOffset - shakeCamOffset;
                shakeCamOffset = camOffset;
            }
        }).SetEase(Ease.Linear).OnKill(ResetShakeOffsets);
    }

    private void StopShake()
    {
        if (shakeTween != null && shakeTween.IsActive()) shakeTween.Kill();
        shakeTween = null;
        ResetShakeOffsets();
    }

    private void ResetShakeOffsets()
    {
        if (shakeRect != null) shakeRect.anchoredPosition -= shakeRectOffset;
        if (shakeCamTransform != null) shakeCamTransform.localPosition -= shakeCamOffset;
        shakeRectOffset = Vector2.zero;
        shakeCamOffset = Vector3.zero;
    }

    /// <summary>画面フラッシュ</summary>
    private void Flash(RectTransform parent, Color color, float alpha, float duration)
    {
        var flash = CreateImage("Flash", parent, new Color(color.r, color.g, color.b, alpha));
        Stretch(flash.rectTransform, 300f);
        flash.DOFade(0f, duration).OnKill(() => { if (flash != null) Destroy(flash.gameObject); });
    }

    /// <summary>画面中央から放射状に飛び散るパーティクル</summary>
    private void Burst(Color[] colors, int count, float speed, float life)
    {
        Burst(colors, count, speed, life, Vector2.zero);
    }

    /// <summary>center（画面中央からの論理ピクセル）から放射状に飛び散るパーティクル</summary>
    private void Burst(Color[] colors, int count, float speed, float life, Vector2 center)
    {
        for (int i = 0; i < count; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            float sp = speed * Random.Range(0.25f, 1f);
            var image = CreateImage("Particle", particleLayer, colors[Random.Range(0, colors.Length)]);
            image.sprite = glowSprite;
            image.rectTransform.sizeDelta = new Vector2(64f, 64f);
            float scale = 0.25f * Random.Range(0.6f, 1.3f);
            image.rectTransform.localScale = Vector3.one * scale;
            float l = life * Random.Range(0.6f, 1.2f);
            image.rectTransform.anchoredPosition = center;
            particles.Add(new Particle
            {
                rect = image.rectTransform,
                image = image,
                velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp,
                life = l,
                maxLife = l,
                drag = 0.93f,
                scale = scale,
            });
        }
    }

    // ---- UI 組み立て ---------------------------------------------------------

    private void BuildCanvas()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(W, H);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // プロトタイプと同じく小さい方の比率に合わせる
        canvasRect = (RectTransform)transform;

        // パーティクルは暗転・帯より下（プロトタイプの fx レイヤー相当）
        particleLayer = CreateRect("Particles", canvasRect);
        glowSprite = CreateGlowSprite(64);
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = Vector2.zero;
        return rect;
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        var image = CreateRect(name, parent).gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void Stretch(RectTransform rect, float margin)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(-margin, -margin);
        rect.offsetMax = new Vector2(margin, margin);
    }

    private TextMeshProUGUI CreateText(string name, Transform parent, string text, float size, float letterSpacingPx)
    {
        var tmp = CreateRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = FontStyles.Bold;
        tmp.characterSpacing = letterSpacingPx / size * 100f; // px → em/100
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        tmp.rectTransform.sizeDelta = new Vector2(W * 2f, size * 1.5f);
        return tmp;
    }

    /// <summary>縁取り（と技色のグロー）を設定したマテリアルインスタンスを返す。破棄は呼び出し側で行う</summary>
    private static Material SetupTextMaterial(TextMeshProUGUI tmp, Color outlineColor, float outlineWidth, Color? glowColor)
    {
        Material mat = tmp.fontMaterial;
        mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
        mat.SetColor(ShaderUtilities.ID_OutlineColor, outlineColor);
        mat.SetFloat(ShaderUtilities.ID_OutlineWidth, outlineWidth);
        if (glowColor.HasValue)
        {
            mat.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            mat.SetColor(ShaderUtilities.ID_UnderlayColor, glowColor.Value);
            mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
            mat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
            mat.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.6f);
            mat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 1f);
        }
        tmp.UpdateMeshPadding();
        return mat;
    }

    /// <summary>中心が白く外側が透明な円形グラデーション（プロトタイプの makeGlowTexture）</summary>
    private static Sprite CreateGlowSprite(int size)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color32[size * size];
        float half = size / 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - half) * (x + 0.5f - half) + (y + 0.5f - half) * (y + 0.5f - half)) / half;
                float a = d < 0.25f ? Mathf.Lerp(1f, 0.85f, d / 0.25f) : Mathf.Lerp(0.85f, 0f, (d - 0.25f) / 0.75f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }
}

// 小さなカットイン（CutInEffect.PlayMiniAsync）の見た目の差し替え（Prototype の fx.miniCutIn の fill・stroke・colors）
public class MiniCutInStyle
{
    public Color NameBottom = new Color32(0xff, 0xf5, 0x9d, 0xff); // 名前のグラデーションの下側（上側は白）
    public Color Outline = new Color32(0x1a, 0x00, 0x00, 0xff);    // 名前の縁取り
    public Color[] Burst;                                          // 帯が止まったときに飛び散る粒の色（null なら帯の色と白）
}

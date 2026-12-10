using UnityEngine;
using DG.Tweening;
using TMPro;

// 超常魔法「世界の終わり」の進行中の表示（Prototype の Game.js の worldEndBanner・refreshWorldEnd・doomTint）。
//
//  ・盤の下の枠に「世界の終わり 進行中」と、発動したプレイヤー・1 ターンに崩れるマスの数を出す（赤い光が明滅する）
//  ・背景をうっすら赤黒く染める（盤の外周の発光が赤く速く脈打つのは GameTickEffects）
// 世界の終わりが始まったとき（GameSystem.WorldEndStarted）に出す。カメラが 180° 回っても、常に画面で盤の下に来る。
// 帯（WorldEndBanner）と赤み（WorldEndTint）は Board シーンに置いてある。帯の角丸の背景と赤い光は 9 スライスの絵
// （Assets/Image/UI/PillBg.png・PillGlow.png）で、文字の長さに合わせて横に伸ばす
// GameSystem.Start（対局の準備）のあとに Start を呼ぶ（錬成できる駒・対局の状態を読むので）
[DefaultExecutionOrder(100)]
public class WorldEndView : MonoBehaviour
{
    private const float PX = 1f / 66f; // プロトタイプの1マス(66px) = Unity の1マス

    [Header("References (未指定ならシーンから探す)")]
    [SerializeField] private GameSystem gameSystem;
    [SerializeField] private GameBoard gameBoard;

    [Header("シーンの部品")]
    [SerializeField] private SpriteRenderer tint;       // 背景の赤み（盤(0)・盤の外周の発光(-10)・背景の火の粉(-20)より奥）
    [SerializeField] private Transform banner;          // 盤の下の帯（駒・魔法の演出より手前）
    [SerializeField] private SpriteRenderer bannerGlow; // 赤い光（9 スライス）
    [SerializeField] private SpriteRenderer bannerBg;   // 角丸の背景（9 スライス）
    [SerializeField] private TextMeshPro bannerText;

    private static readonly Color TintColor = Hex(0x3a0000);
    private static readonly Color GlowColor = Hex(0xff1744);
    private const float TintAlpha = 0.55f;
    private const float PillHeight = 30f;   // 帯の高さ（px）
    private const float BgMargin = 2f;      // PillBg.png の帯の外の余白（px）
    private const float GlowMargin = 22f;   // PillGlow.png の光の外の余白（px。ぼかし 10px の 2 倍 ＋ 2）
    private const float GlowGrow = 4f;      // 光は帯より少し大きい（px）

    private Camera cam;
    private string shownKey;
    private float time;

    void Start()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        if (gameBoard == null) gameBoard = FindAnyObjectByType<GameBoard>();
        cam = Camera.main;
        banner.gameObject.SetActive(false);
        // 文字の縁取りはマテリアルの値なので、実行時に付ける（エディタで付けるとマテリアルの複製がシーンに入る）
        bannerText.outlineColor = new Color32(0x1a, 0x00, 0x00, 0xff);
        bannerText.outlineWidth = 0.25f;
        tint.color = WithAlpha(TintColor, 0f);
        FitTint();
        if (gameSystem == null) return;

        gameSystem.WorldEndStarted += OnWorldEndStarted;
        gameSystem.StateImported += OnStateImported;
        Refresh(false);
    }

    void OnDestroy()
    {
        if (gameSystem != null)
        {
            gameSystem.WorldEndStarted -= OnWorldEndStarted;
            gameSystem.StateImported -= OnStateImported;
        }
    }

    void OnWorldEndStarted(PlayerType owner)
    {
        Refresh(true);
    }

    // 局面を読み込んだ（世界の終わりが始まっている局面・いない局面のどちらにもなる）
    void OnStateImported()
    {
        Refresh(false);
    }

    // 発動状況を表示に反映する（Prototype の refreshWorldEnd）
    void Refresh(bool animate)
    {
        bool on = gameSystem.IsWorldEndActive;
        if (on)
        {
            MatchState match = gameSystem.Match;
            string owners = "";
            int count = 0;
            foreach (PlayerType p in new[] { PlayerType.Player1, PlayerType.Player2 })
            {
                if (!match.WorldEndSince(p).HasValue) continue;
                owners += (owners.Length > 0 ? "・" : "") + TurnEndAction.SideName(p);
                count++;
            }
            string key = $"{owners}/{count}";
            if (key != shownKey)
            {
                shownKey = key;
                bannerText.text = $"世界の終わり 進行中<size=70%><color=#ffcdd2>　｜　{owners}　1ターンに {count * MatchConfig.WorldEndCells} マス崩壊</color></size>";
                ResizeBanner();
            }
            if (!banner.gameObject.activeSelf)
            {
                banner.gameObject.SetActive(true);
                if (animate)
                {
                    banner.localScale = Vector3.one * 2f;
                    banner.DOScale(1f, 0.5f).SetEase(Ease.OutBack, 2f).SetLink(banner.gameObject);
                }
            }
        }
        else if (banner.gameObject.activeSelf)
        {
            banner.gameObject.SetActive(false);
        }

        // 背景の赤み
        tint.DOKill();
        tint.DOFade(on ? TintAlpha : 0f, on ? 1.2f : 0.3f).SetLink(tint.gameObject);
    }

    void LateUpdate()
    {
        if (banner == null || !banner.gameObject.activeSelf) return;
        time += Mathf.Min(0.05f, Time.deltaTime);

        // 画面で盤の下の枠に重ねる（カメラが回っても画面の下）
        Vector3 up = cam != null ? cam.transform.up : Vector3.up;
        Vector3 center = gameBoard != null ? gameBoard.transform.TransformPoint(GameHelper.CalcPanelLocation(4, 4)) : Vector3.zero;
        Vector3 pos = center - up * (4.5f + 11f * PX);
        banner.position = new Vector3(pos.x, pos.y, center.z - 0.3f);
        banner.rotation = Quaternion.Euler(0f, 0f, cam != null ? cam.transform.eulerAngles.z : 0f);

        // 赤い光が明滅する
        bannerGlow.color = WithAlpha(GlowColor, 0.45f + 0.4f * Mathf.Sin(time * 4f));

        // 背景の赤みはカメラについていく（揺れ・回転しても画面を覆う）
        if (cam != null && tint != null)
        {
            tint.transform.position = new Vector3(cam.transform.position.x, cam.transform.position.y, center.z + 0.5f);
        }
    }

    // ------------------------------------------------------------
    //  大きさ
    // ------------------------------------------------------------
    // 背景の赤み：カメラが回っても覆えるよう、画面の対角線より大きい正方形にする
    void FitTint()
    {
        float halfH = cam != null && cam.orthographic ? cam.orthographicSize : 5f;
        float halfW = halfH * (cam != null ? cam.aspect : 16f / 9f);
        float size = Mathf.Sqrt(halfW * halfW + halfH * halfH) * 2f + 4f;
        tint.transform.localScale = new Vector3(size, size, 1f);
    }

    // 文字の長さに合わせて、角丸の背景と赤い光を横に伸ばす
    void ResizeBanner()
    {
        Vector2 pref = bannerText.GetPreferredValues(bannerText.text);
        float wPx = pref.x / PX + 36f;
        bannerBg.size = new Vector2(wPx + BgMargin * 2f, PillHeight + BgMargin * 2f) * PX;
        bannerGlow.size = new Vector2(wPx + GlowGrow + GlowMargin * 2f, PillHeight + GlowGrow + GlowMargin * 2f) * PX;
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    static Color Hex(int rgb)
    {
        return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}

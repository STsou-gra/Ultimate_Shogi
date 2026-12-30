using UnityEngine;

// 飛竜（BossDefs.Hiryu）の盤上の「空」の表示。
//  ・空のマス（BossDef.SkyFromX から先。中立陣地と敵陣）を青空の色で覆い、雲をゆっくり流す
//  ・EX-HARD は夜の悪天候：暗い夜空に黒雲が流れ、雨が降り、ときどき遠くの稲光で空が青白く明るむ（マスの予告の色と見間違えないように、弱く光らせる）
//  ・味方の陣地との境に、崖の縁のような白い線を引く（ここから先は、翼のない駒は入れない）
// 毎フレーム GameSystem の BossState.skyFrom を読んで描く（局面の読み込み・棋譜の再生でもそのまま合う）。見た目だけで、判定は変えない。
// GameSystem.SetupRaid が空のあるボスの対局のときに作る（シーンには置かない）
[DefaultExecutionOrder(101)]
public class SkyView : MonoBehaviour
{
    private static readonly Color SkyNear = new Color(0.36f, 0.72f, 0.96f, 0.8f);  // 味方の陣地に近い段
    private static readonly Color SkyFar = new Color(0.08f, 0.32f, 0.72f, 0.86f);   // いちばん奥の段
    private static readonly Color CloudColor = new Color(1f, 1f, 1f, 0.34f);
    private static readonly Color EdgeColor = new Color(1f, 1f, 1f, 0.85f);

    // EX-HARD（夜の悪天候）
    private static readonly Color NightNear = new Color(0.13f, 0.18f, 0.34f, 0.94f);
    private static readonly Color NightFar = new Color(0.05f, 0.06f, 0.17f, 0.97f);
    private static readonly Color NightCloud = new Color(0.52f, 0.55f, 0.68f, 0.8f);
    private static readonly Color NightEdge = new Color(0.62f, 0.68f, 0.85f, 0.7f);
    private static readonly Color StormGlow = new Color(0.52f, 0.60f, 0.82f, 1f);   // 稲光に照らされた空
    private static readonly Color RainColor = new Color(0.72f, 0.80f, 1f, 0.30f);
    private const int RainCount = 46;
    private const float RainSlant = 0.22f;      // 雨の傾き（1 マス落ちる間に、横へ流れるマス）

    private const int CloudCount = 7;
    private const int NightCloudCount = 13;
    private const float HalfWidth = BoardCells.Size * 0.5f;

    private GameSystem gameSystem;
    private GameBoard gameBoard;
    private Transform root;
    private SpriteRenderer[] cloudSr;
    private SpriteRenderer[] cellSr;
    private Color[] cellColor;
    private SpriteRenderer[] rainSr;            // 夜だけ
    private float glow, glowIn = 2.5f;          // 稲光の強さ（0〜1）・次に光るまでの秒
    private bool night;
    private int shownFrom = -1;
    private int layer;
    private int baseOrder;

    void Start()
    {
        gameSystem = FindAnyObjectByType<GameSystem>();
        gameBoard = FindAnyObjectByType<GameBoard>();
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }

    void Update()
    {
        BossState b = gameSystem != null ? gameSystem.Boss : null;
        int from = b != null && b.active ? b.skyFrom : BoardCells.Size;
        bool dark = b != null && b.Def != null && b.Def.HasSky && b.Def.Level == KishiLevels.ExHard;
        if (from != shownFrom || dark != night)
        {
            night = dark;
            Build(from);
        }
        if (root == null) return;
        // 雲：筋の方向へゆっくり流し、端で反対側へ戻す（端では薄くして、盤の外にはみ出して見えないように）
        for (int i = 0; i < cloudSr.Length; i++)
        {
            float size = CloudSize(i);
            float range = HalfWidth - size * 0.6f;
            float t = Mathf.Repeat(i * 0.37f + Time.time * (0.012f + 0.005f * (i % 3)) * (night ? 3f : 1f), 1f);
            float row = Mathf.Lerp(from + 0.3f, BoardCells.Size - 1.3f, i * (night ? 5 : 1) % cloudSr.Length / (float)(cloudSr.Length - 1));
            Vector3 p = cloudSr[i].transform.localPosition;
            p.x = Mathf.Lerp(-range, range, t);
            p.y = Mathf.Lerp(RowY(0), RowY(BoardCells.Size - 1), row / (BoardCells.Size - 1));
            cloudSr[i].transform.localPosition = p;
            Color c = night ? Color.Lerp(NightCloud, StormGlow, 0.45f * glow) : CloudColor;
            c.a *= Mathf.Clamp01(Mathf.Min(t, 1f - t) * 6f);
            cloudSr[i].color = c;
        }
        if (night) UpdateNight(from);
    }

    float CloudSize(int i) => night ? 1.7f + 0.45f * (i % 3) : 1.1f + 0.35f * (i % 3);

    // 夜の悪天候：稲光と雨
    void UpdateNight(int from)
    {
        glow = Mathf.MoveTowards(glow, 0f, Time.deltaTime * 2.2f);
        glowIn -= Time.deltaTime;
        if (glowIn <= 0f)
        {
            // 2 回続けて光ることもある
            glow = Random.Range(0.55f, 1f);
            glowIn = Random.value < 0.4f ? 0.16f : Random.Range(3.5f, 8f);
        }
        for (int i = 0; i < cellSr.Length; i++) cellSr[i].color = Color.Lerp(cellColor[i], StormGlow, 0.24f * glow);

        float bottom = RowY(from) - 0.5f, height = RowY(BoardCells.Size - 1) + 0.5f - bottom;
        for (int i = 0; i < rainSr.Length; i++)
        {
            float speed = 1.5f + 0.5f * (i % 4) / 3f;                                   // 1 秒に何回、上から下まで落ちるか
            float fall = Time.time * speed + i * 0.618f, t = fall % 1f;
            float x = Mathf.Repeat(i * 0.377f + Mathf.Floor(fall) * 0.29f, 1f);         // 落ちるたびに場所を変える
            float length = 0.45f + 0.2f * (i % 3);
            float y = Mathf.Lerp(height - length * 0.5f, length * 0.5f, t);
            float px = Mathf.Lerp(-HalfWidth + 0.1f, HalfWidth - 0.1f - RainSlant * height, x) + RainSlant * y;
            rainSr[i].transform.localPosition = new Vector3(px, bottom + y, -0.0145f);
            rainSr[i].transform.localScale = new Vector3(0.028f, length, 1f);
            Color c = RainColor;
            c.a *= Mathf.Clamp01(Mathf.Min(t, 1f - t) * 8f) * (0.6f + 0.4f * (i % 2));
            rainSr[i].color = c;
        }
    }

    // 段 x の、盤のローカル座標の縦の位置
    static float RowY(int x) => GameHelper.CalcPanelLocation(x, 0).y;

    void Build(int from)
    {
        shownFrom = from;
        if (root != null) Destroy(root.gameObject);
        root = null;
        if (gameBoard == null || from >= BoardCells.Size) return;
        GameObject boardImage = GameObject.Find("BoardImage");
        SpriteRenderer bi = boardImage != null ? boardImage.GetComponent<SpriteRenderer>() : null;
        layer = bi != null ? bi.sortingLayerID : 0;
        baseOrder = bi != null ? bi.sortingOrder : 0;
        root = new GameObject("SkyView").transform;
        root.SetParent(gameBoard.transform, false);
        root.localPosition = Vector3.zero;

        cellSr = new SpriteRenderer[(BoardCells.Size - from) * BoardCells.Size];
        cellColor = new Color[cellSr.Length];
        int cell = 0;
        for (int x = from; x < BoardCells.Size; x++)
        {
            Color c = Color.Lerp(night ? NightNear : SkyNear, night ? NightFar : SkyFar, (x - from) / (float)Mathf.Max(1, BoardCells.Size - 1 - from));
            for (int y = 0; y < BoardCells.Size; y++)
            {
                // 陣地の色分け（シーンの BoardZones。z = -0.01）の上、炎上・壁の表示（BoardCellView。同じ並び順で z = -0.02）と予告の範囲（baseOrder + 3）の下
                Vector2 at = GameHelper.CalcPanelLocation(x, y);
                SpriteRenderer sr = NewSprite($"Sky_{x}_{y}", MagicSprites.Square, baseOrder);
                sr.transform.localPosition = new Vector3(at.x, at.y, -0.012f);
                sr.transform.localScale = new Vector3(0.98f, 0.98f, 1f);
                sr.color = c;
                cellSr[cell] = sr;
                cellColor[cell++] = c;
            }
        }
        cloudSr = new SpriteRenderer[night ? NightCloudCount : CloudCount];
        for (int i = 0; i < cloudSr.Length; i++)
        {
            cloudSr[i] = NewSprite($"Cloud_{i}", night ? MagicSprites.StormCloud : MagicSprites.Glow, baseOrder);
            float size = CloudSize(i);
            cloudSr[i].transform.localPosition = new Vector3(0f, 0f, -0.014f);
            cloudSr[i].transform.localScale = new Vector3(size * 1.6f, size * 0.7f, 1f);
        }
        rainSr = new SpriteRenderer[night ? RainCount : 0];
        for (int i = 0; i < rainSr.Length; i++)
        {
            rainSr[i] = NewSprite($"Rain_{i}", MagicSprites.Square, baseOrder);
            rainSr[i].transform.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Atan(RainSlant) * Mathf.Rad2Deg);
            rainSr[i].color = Color.clear;
        }
        SpriteRenderer edge = NewSprite("Edge", MagicSprites.Square, baseOrder + 1);
        float edgeY = (RowY(from - 1) + RowY(from)) * 0.5f;
        edge.transform.localPosition = new Vector3(0f, edgeY, -0.016f);
        edge.transform.localScale = new Vector3(BoardCells.Size, 0.07f, 1f);
        edge.color = night ? NightEdge : EdgeColor;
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
}

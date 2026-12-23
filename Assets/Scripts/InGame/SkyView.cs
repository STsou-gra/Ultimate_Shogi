using UnityEngine;

// 飛竜（BossDefs.Hiryu）の盤上の「空」の表示。
//  ・空のマス（BossDef.SkyFromX から先。中立陣地と敵陣）を青空の色で覆い、雲をゆっくり流す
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

    private const int CloudCount = 7;
    private const float HalfWidth = BoardCells.Size * 0.5f;

    private GameSystem gameSystem;
    private GameBoard gameBoard;
    private Transform root;
    private SpriteRenderer[] cloudSr;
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
        if (from != shownFrom) Build(from);
        if (root == null) return;
        // 雲：筋の方向へゆっくり流し、端で反対側へ戻す（端では薄くして、盤の外にはみ出して見えないように）
        for (int i = 0; i < cloudSr.Length; i++)
        {
            float size = 1.1f + 0.35f * (i % 3);
            float range = HalfWidth - size * 0.6f;
            float t = Mathf.Repeat(i * 0.37f + Time.time * (0.012f + 0.005f * (i % 3)), 1f);
            float row = Mathf.Lerp(from + 0.3f, BoardCells.Size - 1.3f, i / (float)(CloudCount - 1));
            Vector3 p = cloudSr[i].transform.localPosition;
            p.x = Mathf.Lerp(-range, range, t);
            p.y = Mathf.Lerp(RowY(0), RowY(BoardCells.Size - 1), row / (BoardCells.Size - 1));
            cloudSr[i].transform.localPosition = p;
            Color c = CloudColor;
            c.a *= Mathf.Clamp01(Mathf.Min(t, 1f - t) * 6f);
            cloudSr[i].color = c;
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

        for (int x = from; x < BoardCells.Size; x++)
        {
            Color c = Color.Lerp(SkyNear, SkyFar, (x - from) / (float)Mathf.Max(1, BoardCells.Size - 1 - from));
            for (int y = 0; y < BoardCells.Size; y++)
            {
                // 陣地の色分け（シーンの BoardZones。z = -0.01）の上、炎上・壁の表示（BoardCellView。同じ並び順で z = -0.02）と予告の範囲（baseOrder + 3）の下
                Vector2 at = GameHelper.CalcPanelLocation(x, y);
                SpriteRenderer sr = NewSprite($"Sky_{x}_{y}", MagicSprites.Square, baseOrder);
                sr.transform.localPosition = new Vector3(at.x, at.y, -0.012f);
                sr.transform.localScale = new Vector3(0.98f, 0.98f, 1f);
                sr.color = c;
            }
        }
        cloudSr = new SpriteRenderer[CloudCount];
        for (int i = 0; i < CloudCount; i++)
        {
            cloudSr[i] = NewSprite($"Cloud_{i}", MagicSprites.Glow, baseOrder);
            float size = 1.1f + 0.35f * (i % 3);
            cloudSr[i].transform.localPosition = new Vector3(0f, 0f, -0.014f);
            cloudSr[i].transform.localScale = new Vector3(size * 1.6f, size * 0.7f, 1f);
        }
        SpriteRenderer edge = NewSprite("Edge", MagicSprites.Square, baseOrder + 1);
        float edgeY = (RowY(from - 1) + RowY(from)) * 0.5f;
        edge.transform.localPosition = new Vector3(0f, edgeY, -0.016f);
        edge.transform.localScale = new Vector3(BoardCells.Size, 0.07f, 1f);
        edge.color = EdgeColor;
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

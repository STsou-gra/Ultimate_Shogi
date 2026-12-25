using UnityEngine;
using TMPro;

// 要塞（BossDefs.Yousai。Match/FortressEngine.cs）の盤上の表示。
//  ・階層にないマス（破壊のマス）を奈落で覆う（第 1〜4 階層。第 5 階層で魔法などで壊れたマスは、ふつうの破壊のマスのまま）
//  ・出口：閉じている間は灰、開いたら水色に光る（第 4 階層は 5一 だけ）
//  ・第 2 階層のスイッチ：押す前は黄に光り、押したら緑
//  ・第 3 階層：狙撃手を置くマス（2八・8八）の目印 ／ 第 4 階層：門の番兵の持ち場
//  ・天空要塞・月面要塞（難易度違い。BossDef.StageColor）：床に舞台の色を重ね、奈落も舞台の色（天空要塞は明るい空・月面要塞は暗い青緑）でゆらめかせる
// 月面要塞（RaidState.moon）は階層の中身が違うので、床と奈落だけをここで描き、出口などは MoonFortressView が描く
// 毎フレーム GameSystem のマスと RaidState を読んで描く（局面の読み込み・棋譜の再生でもそのまま合う）。
// GameSystem.SetupRaid が要塞の対局のときに作る（シーンには置かない）
[DefaultExecutionOrder(101)]
public class FortressView : MonoBehaviour
{
    private static readonly Color VoidColor = new Color(0.03f, 0.02f, 0.07f, 0.97f);
    private const float StageFloorAlpha = 0.86f;
    private static readonly Color ExitOpenColor = RuntimeUi.Hex(0x18ffff);
    private static readonly Color ExitClosedColor = RuntimeUi.Hex(0x90a4ae);
    private static readonly Color SwitchColor = RuntimeUi.Hex(0xffd600);
    private static readonly Color SwitchOnColor = RuntimeUi.Hex(0x00e676);
    private static readonly Color PadColor = RuntimeUi.Hex(0x448aff);
    private static readonly Color GuardPostColor = RuntimeUi.Hex(0xff5252);

    private GameSystem gameSystem;
    private BossView bossView;
    private MoonFortressView moonView;
    private GameBoard gameBoard;
    private TMP_FontAsset font;
    private Transform root;
    private int layer;
    private int baseOrder;

    private const int Cells = BoardCells.Size * BoardCells.Size;
    private readonly SpriteRenderer[] voidSr = new SpriteRenderer[Cells];
    private readonly SpriteRenderer[] floorSr = new SpriteRenderer[Cells];   // 舞台の色を重ねる床（舞台の色のない要塞では出さない）
    private readonly SpriteRenderer[] markSr = new SpriteRenderer[Cells];
    private readonly TextMeshPro[] markText = new TextMeshPro[Cells];
    private readonly string[] shownText = new string[Cells];

    void Start()
    {
        gameSystem = FindAnyObjectByType<GameSystem>();
        bossView = FindAnyObjectByType<BossView>();
        moonView = FindAnyObjectByType<MoonFortressView>();
        gameBoard = FindAnyObjectByType<GameBoard>();
        font = RuntimeUi.LoadFont();
    }

    void OnDestroy()
    {
        if (root != null) Destroy(root.gameObject);
    }

    void Build()
    {
        if (root != null || gameBoard == null) return;
        GameObject boardImage = GameObject.Find("BoardImage");
        SpriteRenderer bi = boardImage != null ? boardImage.GetComponent<SpriteRenderer>() : null;
        layer = bi != null ? bi.sortingLayerID : 0;
        baseOrder = bi != null ? bi.sortingOrder : 0;
        root = new GameObject("FortressView").transform;
        root.SetParent(gameBoard.transform, false);
        root.localPosition = Vector3.zero;
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                int i = GameHelper.CalcPanelNum(x, y);
                Vector2 at = GameHelper.CalcPanelLocation(x, y);
                // 奈落：破壊のマスの穴（BoardCellView。並び順 baseOrder）の上、予告の範囲（BossView。baseOrder + 3）の下
                SpriteRenderer v = NewSprite($"Void_{x}_{y}", MagicSprites.Square, baseOrder + 1);
                v.transform.localPosition = new Vector3(at.x, at.y, -0.015f);
                v.transform.localScale = new Vector3(1.01f, 1.01f, 1f);
                v.color = VoidColor;
                v.gameObject.SetActive(false);
                voidSr[i] = v;

                // 床：陣地の色分け（z = -0.01）の上、炎上・壁の表示（BoardCellView。同じ並び順で z = -0.02）の下（SkyView の空と同じ）
                SpriteRenderer f = NewSprite($"Floor_{x}_{y}", MagicSprites.Square, baseOrder);
                f.transform.localPosition = new Vector3(at.x, at.y, -0.012f);
                f.transform.localScale = new Vector3(0.97f, 0.97f, 1f);
                f.gameObject.SetActive(false);
                floorSr[i] = f;

                SpriteRenderer m = NewSprite($"Mark_{x}_{y}", MagicSprites.Square, baseOrder + 2);
                m.transform.localPosition = new Vector3(at.x, at.y, -0.018f);
                m.transform.localScale = new Vector3(0.9f, 0.9f, 1f);
                m.gameObject.SetActive(false);
                markSr[i] = m;
            }
        }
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

    TextMeshPro TextAt(int i, int x, int y)
    {
        if (markText[i] != null) return markText[i];
        GameObject obj = new GameObject($"MarkText_{x}_{y}", typeof(RectTransform));
        obj.transform.SetParent(root, false);
        TextMeshPro t = obj.AddComponent<TextMeshPro>();
        if (font != null) t.font = font;
        t.fontSize = 2.4f;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.color = Color.white;
        t.outlineColor = new Color32(10, 10, 30, 255);
        t.outlineWidth = 0.25f;
        t.sortingLayerID = layer;
        t.sortingOrder = baseOrder + 4;
        t.rectTransform.sizeDelta = new Vector2(1f, 1f);
        Vector2 at = GameHelper.CalcPanelLocation(x, y);
        t.transform.localPosition = new Vector3(at.x, at.y - 0.28f, -0.02f);
        markText[i] = t;
        return t;
    }

    void Update()
    {
        // 自由練習は、要塞でない対局でも階層の形・床の色だけを借りる（GameSystem.Tutorial.cs。しかけはない）
        bool borrowed = gameSystem != null && (gameSystem.TutorialFieldFloor > 0 || gameSystem.TutorialStage != null);
        bool show = gameSystem != null && (gameSystem.IsFortress || borrowed) && gameSystem.Cells != null;
        if (!show)
        {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
            return;
        }
        if (root == null) Build();
        if (root == null) return;
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

        RaidState r = gameSystem.Raid;
        int floor = r != null && gameSystem.IsFortress ? r.floor : 0;
        bool sealedFloor = floor > 0 && floor < FortressRules.BossFloor;
        bool exitOpen = FortressRules.ExitOpen(r);
        bool moon = r != null && r.moon;
        BossState boss = gameSystem.Boss;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
        BoardCells cells = gameSystem.Cells;
        BossDef def = gameSystem.TutorialStage ?? (gameSystem.IsFortress ? gameSystem.BossDefinition : null);
        int borrowedFloor = gameSystem.TutorialFieldFloor;
        bool stage = def != null && def.StageColor != 0;
        Color stageColor = stage ? RuntimeUi.Hex(def.StageColor) : Color.clear;
        Color stageVoid = stage ? RuntimeUi.Hex(def.StageVoidColor) : VoidColor;

        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                int i = GameHelper.CalcPanelNum(x, y);
                bool broken = cells.IsBroken(x, y);
                bool sky = moon && boss != null && boss.IsSky(x, y); // 月面要塞の大空洞・天空要塞の空（MoonFortressView が描く）
                bool cellLit = (bossView != null && bossView.IsCellLit(x, y) && !(moon && bossView.IsCellFading(x, y))) || (moonView != null && moonView.IsCellLit(x, y));
                bool floating = sky || (moon && boss != null && boss.moon.sky && boss.moon.skyFort == 0); // 大空洞の床も、浮いている板として MoonFortressView が描く
                voidSr[i].gameObject.SetActive(broken && !sky && (sealedFloor || !FortressRules.IsOpen(borrowedFloor, x, y)));
                floorSr[i].gameObject.SetActive(stage && !broken && !floating && !cellLit); // 攻撃の予告のマスは床を外す（明るい床に赤が埋もれないように）
                if (stage)
                {
                    floorSr[i].color = WithAlpha(stageColor, StageFloorAlpha);
                    // 奈落：マスごとにずらして、雲・星明かりのようにゆっくりゆらめかせる
                    float drift = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 0.7f + x * 1.9f + y * 2.7f);
                    voidSr[i].color = WithAlpha(Color.Lerp(stageVoid, stageColor, 0.22f * drift), VoidColor.a);
                }
                else voidSr[i].color = VoidColor; // 自由練習で、舞台の色のある盤から替えたとき

                Color mark = Color.clear;
                string text = null;
                if (sealedFloor && !moon)
                {
                    int sw = FortressRules.SwitchAt(floor, x, y);
                    if (FortressRules.IsExit(floor, x, y))
                    {
                        mark = exitOpen ? WithAlpha(ExitOpenColor, 0.3f + 0.35f * pulse) : WithAlpha(ExitClosedColor, 0.22f);
                        text = exitOpen ? (floor == 4 ? "出口\n<size=70%>ワープ</size>" : "出口") : "閉";
                    }
                    else if (sw >= 0)
                    {
                        bool on = r != null && (r.switches & (1 << sw)) != 0;
                        mark = on ? WithAlpha(SwitchOnColor, 0.45f) : WithAlpha(SwitchColor, 0.25f + 0.35f * pulse);
                        text = on ? "ON" : "スイッチ";
                    }
                    else if (floor == 3 && IsIn(FortressRules.Floor3Pads, x, y))
                    {
                        mark = WithAlpha(PadColor, 0.18f + 0.12f * pulse);
                        text = "狙撃手";
                    }
                    else if (floor == 4 && !(r != null && r.gateOpen) && IsIn(FortressRules.Floor4Guards, x, y))
                    {
                        mark = WithAlpha(GuardPostColor, 0.18f);
                    }
                }
                SpriteRenderer m = markSr[i];
                bool hasMark = mark.a > 0f;
                if (m.gameObject.activeSelf != hasMark) m.gameObject.SetActive(hasMark);
                if (hasMark) m.color = stage ? WithAlpha(mark, Mathf.Min(0.9f, mark.a * 2f)) : mark; // 明るい床でも印が見えるように濃くする

                if (text != null || markText[i] != null)
                {
                    TextMeshPro t = TextAt(i, x, y);
                    bool hasText = text != null;
                    if (t.gameObject.activeSelf != hasText) t.gameObject.SetActive(hasText);
                    if (hasText && shownText[i] != text)
                    {
                        shownText[i] = text;
                        t.text = text;
                    }
                }
            }
        }
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    static bool IsIn(MatchSquare[] list, int x, int y)
    {
        foreach (MatchSquare c in list)
        {
            if (c.x == x && c.y == y) return true;
        }
        return false;
    }
}

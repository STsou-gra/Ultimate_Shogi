using System.Collections.Generic;
using UnityEngine;
using TMPro;

// 独自ルールを「読まなくても分かる」ようにする盤上の表示（展示向け）。見せるだけで、盤面・判定には触らない。
//  ・王手：王手されている王将のマスに赤い枠を明滅させ、王手をかけている相手の駒のマスに赤い印を付ける。
//    王将の上に「王手中でも自由に動かせる」の札を出す（王手放置は禁止していない。放置すると次の手で王将を取られる）。
//    棋士戦は「相手の王手！」「王手をかけた！」（GameSystem.CheckLabelText）
//  ・魔法・必殺技の対象選択：選べるマスに外枠を明滅させ、カーソルのマスの横に「ここに発動」「× 選べない」の札を出す
//    （範囲の塗り（SkillAreaView）・マスのパネルの点灯は今までどおり。対象選択は席ごと：合戦将棋型の 2 人で対戦は両方の席が同時に選べる）
// GameBoard の子に置く（マスと同じ座標系。1 マス = 1）。GameSystem が Ensure で作り、ShowCheck・ShowTargeting などを呼ぶ
public class RuleHintView : MonoBehaviour
{
    const int FrameOrder = 12;  // 駒（10・11）より上。枠は中が空いているので駒は隠れない
    const int LabelOrder = 40;

    static readonly Color CheckColor = new Color(1f, 0.09f, 0.27f, 1f);   // #ff1744
    static readonly Color CheckerColor = new Color(1f, 0.67f, 0f, 1f);    // #ffab00（王手をかけている駒。後手の駒の赤いオーラと見分ける）
    static readonly Color OkColor = new Color(0.41f, 0.94f, 0.68f, 1f);   // #69f0ae
    static readonly Color NgColor = new Color(1f, 0.32f, 0.32f, 1f);

    GameBoard board;
    GameSystem game;
    Camera cam;
    TMP_FontAsset font;
    static Sprite frameSprite;
    static Sprite thinFrameSprite;
    static Sprite solidSprite;
    float time;

    // 王手
    readonly List<SpriteRenderer> checkFrames = new List<SpriteRenderer>();
    readonly List<SpriteRenderer> attackerMarks = new List<SpriteRenderer>();
    readonly List<SpriteRenderer> checkDots = new List<SpriteRenderer>();   // 王手をかけている駒 → 王将 の点線
    TextMeshPro checkLabel;
    bool checkVisible;
    // 王手の表示を描いたときの局面（手数・手番・王手か）。変わったら描き直す（GameSystem の王手の判定を見るだけ）
    int shownMove = -1;
    PlayerType shownSide;
    bool shownCheck;
    string shownSquares = "";   // 描いた王将・王手をかけている駒のマス（同じ手番の中で駒が動いたときに描き直す）
    float nextRecheck;

    // 対象選択（席ごと）
    class Targeting
    {
        public readonly List<SpriteRenderer> frames = new List<SpriteRenderer>();
        public TextMeshPro label;
        public Color color;
        public bool visible;
    }
    readonly Dictionary<object, Targeting> targeting = new Dictionary<object, Targeting>();

    // 短い案内の札（王将の直接操作で、攻撃のボタンを押さずに敵へ進もうとしたとき）
    const float NoticeSec = 1.2f;
    TextMeshPro notice;
    float noticeUntil;

    public static RuleHintView Ensure(GameBoard board)
    {
        if (board == null) return null;
        RuleHintView view = board.GetComponentInChildren<RuleHintView>(true);
        if (view != null) return view;
        GameObject obj = new GameObject("RuleHints");
        obj.transform.SetParent(board.transform, false);
        view = obj.AddComponent<RuleHintView>();
        view.board = board;
        return view;
    }

    // 王手の状態を読む対局（GameSystem.ActivePlayerInCheck）
    public void Bind(GameSystem system)
    {
        game = system;
    }

    void Awake()
    {
        cam = Camera.main;
        font = Resources.Load<TMP_FontAsset>("Fonts & Materials/NotoSansJP-Regular SDF");
        if (frameSprite == null) frameSprite = CreateFrameSprite(64, 10);
        if (thinFrameSprite == null) thinFrameSprite = CreateFrameSprite(64, 5);
        if (solidSprite == null) solidSprite = CreateFrameSprite(8, 8);
    }

    // ------------------------------------------------------------
    //  王手
    // ------------------------------------------------------------

    // side（手番の側）が王手されていれば印を出す（王手でなければ消す）
    public void RefreshCheck(PlayerType side, bool inCheck)
    {
        ClearCheck();
        if (!inCheck || board == null) return;
        List<MatchSquare> attackers = new List<MatchSquare>();
        MatchSquare king;
        if (!CheckRules.CheckingSquares(board, side, out king, attackers)) return;
        shownSquares = KeyOf(king, attackers);

        // 王将：太い赤枠（外）＋白い枠（内）
        checkFrames.Add(AddFrame("CheckKing", king.x, king.y, CheckColor, 1.14f, frameSprite));
        SpriteRenderer inner = AddFrame("CheckKingInner", king.x, king.y, Color.white, 0.9f, thinFrameSprite);
        inner.sortingOrder = FrameOrder + 1;
        checkFrames.Add(inner);
        foreach (MatchSquare a in attackers)
        {
            attackerMarks.Add(AddFrame("Checker", a.x, a.y, CheckerColor, 1.0f, frameSprite));
            AddDots(a, king);
        }
        checkLabel = AddLabel("CheckLabel", 2.6f, Color.white, new Color(0.55f, 0f, 0.08f, 0.92f));
        SetLabel(checkLabel, game != null ? game.CheckLabelText(side) : "王手中でも\n自由に動かせる！");
        PlaceLabel(checkLabel, king.x, king.y, 1.0f);
        checkVisible = true;
    }

    // 手数・手番・王手かが変わったら、王手の印を描き直す（手番の始め・魔法のあと・局面の読み込み・時間停止の終わりなど、
    // GameSystem が王手の判定を更新するところはいくつもあるので、ここで見張る）
    void PollCheck()
    {
        if (game == null) return;
        bool inCheck = game.ActivePlayerInCheck;
        int move = game.CurrentMoveNumber;
        PlayerType side = game.ActiveSide;
        if (move == shownMove && side == shownSide && inCheck == shownCheck)
        {
            // 手番を使わない魔法などで、同じ手番の中で王手の形が変わったとき
            if (!inCheck || time < nextRecheck) return;
            nextRecheck = time + 0.4f;
            if (SquaresKey(side) == shownSquares) return;
        }
        shownMove = move;
        shownSide = side;
        shownCheck = inCheck;
        RefreshCheck(side, inCheck);
    }

    string SquaresKey(PlayerType side)
    {
        List<MatchSquare> attackers = new List<MatchSquare>();
        MatchSquare king;
        return CheckRules.CheckingSquares(board, side, out king, attackers) ? KeyOf(king, attackers) : "";
    }

    static string KeyOf(MatchSquare king, List<MatchSquare> attackers)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.Append(king.x).Append(',').Append(king.y);
        foreach (MatchSquare a in attackers) sb.Append(';').Append(a.x).Append(',').Append(a.y);
        return sb.ToString();
    }

    public void ClearCheck()
    {
        shownSquares = "";
        foreach (SpriteRenderer sr in checkFrames) if (sr != null) Destroy(sr.gameObject);
        foreach (SpriteRenderer sr in attackerMarks) if (sr != null) Destroy(sr.gameObject);
        foreach (SpriteRenderer sr in checkDots) if (sr != null) Destroy(sr.gameObject);
        checkFrames.Clear();
        attackerMarks.Clear();
        checkDots.Clear();
        if (checkLabel != null) Destroy(checkLabel.gameObject);
        checkLabel = null;
        checkVisible = false;
    }

    // ------------------------------------------------------------
    //  魔法・必殺技の対象選択
    // ------------------------------------------------------------

    // seat の対象選択の表示：選べるマス（cells）に外枠、カーソル（cursor）の横に札。ok なら「ここに発動」、そうでなければ「× 選べない」（錬成した駒を置くマスは「ここに置く」「× 置けない」）
    public void ShowTargeting(object seat, IList<Vector2Int> cells, Vector2Int cursor, bool ok, Color color, string okText, string ngText = "× 選べない")
    {
        if (board == null) return;
        Targeting t;
        if (!targeting.TryGetValue(seat ?? this, out t))
        {
            t = new Targeting();
            targeting[seat ?? this] = t;
        }
        ClearTargetFrames(t);
        t.color = color;
        if (cells != null)
        {
            foreach (Vector2Int c in cells)
            {
                if (!BoardCells.InBounds(c.x, c.y)) continue;
                t.frames.Add(AddFrame("Target", c.x, c.y, Color.Lerp(color, Color.white, 0.35f), 0.96f, frameSprite));
            }
        }
        if (t.label == null) t.label = AddLabel("TargetLabel", 2.2f, Color.white, new Color(0.04f, 0.04f, 0.1f, 0.88f));
        bool onBoard = BoardCells.InBounds(cursor.x, cursor.y);
        t.label.gameObject.SetActive(onBoard);
        if (onBoard)
        {
            SetLabel(t.label, ok ? (string.IsNullOrEmpty(okText) ? "ここに発動" : okText) : ngText);
            t.label.color = ok ? OkColor : NgColor;
            PlaceLabel(t.label, cursor.x, cursor.y, 0.78f);
        }
        t.visible = true;
    }

    public void HideTargeting(object seat)
    {
        Targeting t;
        if (!targeting.TryGetValue(seat ?? this, out t)) return;
        ClearTargetFrames(t);
        if (t.label != null) Destroy(t.label.gameObject);
        t.label = null;
        t.visible = false;
        targeting.Remove(seat ?? this);
    }

    void ClearTargetFrames(Targeting t)
    {
        foreach (SpriteRenderer sr in t.frames) if (sr != null) Destroy(sr.gameObject);
        t.frames.Clear();
    }

    // ------------------------------------------------------------
    //  短い案内の札
    // ------------------------------------------------------------

    // マス (x, y) の下に札を出す（上に出すと、目の前の敵と行動の予告に重なる。NoticeSec 秒で消える。出ている間に呼ぶと延ばす）
    public void ShowNotice(int x, int y, string text)
    {
        if (board == null) return;
        if (notice == null) notice = AddLabel("Notice", 2.6f, OkColor, new Color(0.04f, 0.04f, 0.1f, 0.88f));
        notice.gameObject.SetActive(true);
        if (notice.text != text) SetLabel(notice, text);
        PlaceLabel(notice, x, y, -0.72f); // いちばん手前の段では、下の HP の帯に隠れるので上に出る
        noticeUntil = time + NoticeSec;
    }

    public void HideNotice()
    {
        if (notice != null) notice.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------
    //  毎フレーム：明滅・札の向き（手番ごとに盤が回るので、文字は画面に合わせる）
    // ------------------------------------------------------------

    void Update()
    {
        time += Time.unscaledDeltaTime;
        if (cam == null) cam = Camera.main;
        PollCheck();
        if (notice != null && notice.gameObject.activeSelf && time >= noticeUntil) HideNotice();
        if (checkVisible)
        {
            float a = 0.55f + 0.45f * Mathf.Sin(time * 6f);
            if (checkFrames.Count > 0 && checkFrames[0] != null) checkFrames[0].color = WithAlpha(CheckColor, a);
            foreach (SpriteRenderer sr in attackerMarks) if (sr != null) sr.color = WithAlpha(CheckerColor, 0.55f + 0.45f * (1f - a));
            // 点線は駒から王将へ流れるように光らせる
            for (int i = 0; i < checkDots.Count; i++)
            {
                if (checkDots[i] == null) continue;
                float w = Mathf.Repeat(time * 2.5f - i * 0.25f, 1f);
                checkDots[i].color = WithAlpha(CheckerColor, 0.35f + 0.65f * (1f - w));
            }
            if (checkLabel != null)
            {
                FaceCamera(checkLabel.transform);
                float s = 1f + 0.04f * Mathf.Sin(time * 4f);
                checkLabel.transform.localScale = new Vector3(s, s, 1f);
            }
        }
        foreach (Targeting t in targeting.Values)
        {
            if (!t.visible) continue;
            float a = 0.7f + 0.3f * Mathf.Sin(time * 5f);
            Color c = Color.Lerp(t.color, Color.white, 0.35f);
            foreach (SpriteRenderer sr in t.frames) if (sr != null) sr.color = WithAlpha(c, a);
            if (t.label != null) FaceCamera(t.label.transform);
        }
    }

    // ------------------------------------------------------------
    //  部品
    // ------------------------------------------------------------

    // 王手をかけている駒 from から王将 to へ点を並べる（桂馬・巨人のように離れていても向きが分かる）
    void AddDots(MatchSquare from, MatchSquare to)
    {
        Vector2 a = GameHelper.CalcPanelLocation(from.x, from.y);
        Vector2 b = GameHelper.CalcPanelLocation(to.x, to.y);
        float len = Vector2.Distance(a, b);
        int n = Mathf.Max(1, Mathf.FloorToInt(len / 0.3f));
        for (int i = 1; i < n; i++)
        {
            Vector2 p = Vector2.Lerp(a, b, (float)i / n);
            if (Vector2.Distance(p, a) < 0.45f || Vector2.Distance(p, b) < 0.55f) continue; // 駒の上には置かない
            GameObject obj = new GameObject("CheckDot");
            obj.transform.SetParent(transform, false);
            obj.transform.localPosition = new Vector3(p.x, p.y, -0.07f);
            obj.transform.localScale = new Vector3(0.14f, 0.14f, 1f);
            obj.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
            sr.sprite = solidSprite;
            sr.color = CheckerColor;
            sr.sortingOrder = FrameOrder;
            checkDots.Add(sr);
        }
    }

    SpriteRenderer AddFrame(string name, int x, int y, Color color, float size, Sprite sprite)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(transform, false);
        Vector2 l = GameHelper.CalcPanelLocation(x, y);
        obj.transform.localPosition = new Vector3(l.x, l.y, -0.06f);
        obj.transform.localScale = new Vector3(size, size, 1f);
        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingOrder = FrameOrder;
        return sr;
    }

    // 札（文字と、その後ろの下地 back）。文字は SetLabel で入れる（下地の大きさを文字に合わせる）
    TextMeshPro AddLabel(string name, float size, Color color, Color back)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(transform, false);
        TextMeshPro tmp = obj.AddComponent<TextMeshPro>();
        if (font != null) tmp.font = font;
        tmp.fontSize = size;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.color = color;
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = Color.black;
        tmp.sortingOrder = LabelOrder;
        ((RectTransform)obj.transform).sizeDelta = new Vector2(4f, 1f);

        GameObject bg = new GameObject("Back");
        bg.transform.SetParent(obj.transform, false);
        bg.transform.localPosition = new Vector3(0f, 0f, 0.01f);
        SpriteRenderer sr = bg.AddComponent<SpriteRenderer>();
        sr.sprite = solidSprite;
        sr.color = back;
        sr.sortingOrder = LabelOrder - 1;
        return tmp;
    }

    static void SetLabel(TextMeshPro label, string text)
    {
        if (label == null) return;
        label.text = text;
        Vector2 size = label.GetPreferredValues(text);
        Transform bg = label.transform.Find("Back");
        if (bg != null) bg.localScale = new Vector3(size.x + 0.3f, size.y + 0.12f, 1f);
    }

    // 札をマス (x, y) の画面の上側に置く（盤の端なら下側）
    void PlaceLabel(TextMeshPro label, int x, int y, float offset)
    {
        Vector2 l = GameHelper.CalcPanelLocation(x, y);
        Vector3 center = new Vector3(l.x, l.y, -0.3f);
        Vector3 up = ScreenUpLocal();
        Vector3 pos = center + up * offset;
        // 盤の外（画面の上端・下の HP の帯）へはみ出すマスでは、反対側に出す
        Vector2 probe = new Vector2(pos.x, pos.y);
        float half = BoardCells.Size * 0.5f;
        if (Mathf.Abs(probe.x) > half + 0.2f || Mathf.Abs(probe.y) > half + 0.2f) pos = center - up * offset;
        label.transform.localPosition = pos;
        FaceCamera(label.transform);
    }

    Vector3 ScreenUpLocal()
    {
        Vector3 up = cam != null ? cam.transform.up : Vector3.up;
        Vector3 local = transform.InverseTransformDirection(up);
        local.z = 0f;
        return local.sqrMagnitude > 0f ? local.normalized : Vector3.up;
    }

    void FaceCamera(Transform t)
    {
        t.rotation = cam != null ? Quaternion.Euler(0f, 0f, cam.transform.eulerAngles.z) : Quaternion.identity;
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    // 中が空いた四角の枠（1 マス = 1 の大きさ）
    static Sprite CreateFrameSprite(int size, int border)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool edge = x < border || y < border || x >= size - border || y >= size - border;
                px[y * size + x] = edge ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }
}

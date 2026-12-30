using System.Collections.Generic;
using UnityEngine;

// 盤のカーソル。席（InputSeat）ごとに 1 つ。
//  ・本将棋型：共通の席のカーソル 1 つ。手番が替わると盤が回るので、後手の手番は上下左右を逆にする
//  ・合戦将棋型：先手・後手の席ごとに 1 つ（後手のカーソルは GameSystem が複製する）。盤は回らないので逆にしない
// 見た目：黒いふちの付いた太いカギ型の枠。色は黄色（2 人が同時に操作する対局だけ、席ごとに水色・赤。SetColor）。
// 選べるマス（緑の枠）と見分けられるように、駒より手前に出して、大きさをゆっくり脈打たせる（薄くはしない）
// キーは席の割り当て（SeatKeys）を読む（パッドの十字キー・左スティックも）
public class GameCursor : MonoBehaviour
{
    // 現在のカーソル位置（0〜8）
    public int X { get; private set; } = 4;
    public int Y { get; private set; } = 4;

    [SerializeField] private GameSystem gameSystem;

    // このカーソルの席（GameSystem が対局の準備で設定する。未設定なら動かない）
    public InputSeat Seat { get; set; }

    public void Bind(GameSystem system, InputSeat seat)
    {
        gameSystem = system;
        Seat = seat;
        seat.Cursor = this;
        UpdatePosition();
    }

    // ------------------------------------------------------------
    //  見た目
    // ------------------------------------------------------------

    public static readonly Color DefaultColor = RuntimeUi.ArcadeYellow;
    public static readonly Color SenteColor = RuntimeUi.Hex(0x4dd0ff); // 2 人が同時に操作する対局の先手（水色）
    public static readonly Color GoteColor = RuntimeUi.Hex(0xff5a6e);  // 同じく後手（赤）

    const int CursorOrder = 14;       // 駒（10・11）・盤上の枠（RuleHintView 12・チュートリアルの印 13）より手前、札（39・40）より奥
    const float BaseSize = 1.03f;     // 1 マス = 1
    const float PulseSize = 0.04f;
    const float PulseSpeed = 6f;

    static Sprite cursorSprite;
    SpriteRenderer face;

    void Awake()
    {
        face = GetComponent<SpriteRenderer>();
        if (face == null) return;
        if (cursorSprite == null) cursorSprite = CreateCursorSprite();
        face.sprite = cursorSprite;
        face.sortingOrder = CursorOrder;
        SetColor(DefaultColor);
        transform.localScale = Vector3.one * BaseSize;
    }

    public void SetColor(Color color)
    {
        if (face != null) face.color = color;
    }

    void LateUpdate()
    {
        if (face == null || hidden) return;
        transform.localScale = Vector3.one * (BaseSize + PulseSize * Mathf.Sin(Time.unscaledTime * PulseSpeed));
    }

    // 四隅のカギ型（1 マス = 1 の大きさ）。中は白（SpriteRenderer の色が付く）、ふちは黒（色を掛けても黒のまま）
    static Sprite CreateCursorSprite()
    {
        const int size = 128, arm = 46, thick = 17, line = 5; // 腕の長さ・太さ（ふちを含む）・ふちの太さ
        Color32 clear = new Color32(0, 0, 0, 0), ink = new Color32(0, 0, 0, 255), fill = new Color32(255, 255, 255, 255);
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // いちばん近い角からの距離（四隅とも同じ形）
                int cx = Mathf.Min(x, size - 1 - x), cy = Mathf.Min(y, size - 1 - y);
                bool shape = InBracket(cx, cy, arm, thick, 0);
                px[y * size + x] = !shape ? clear : InBracket(cx, cy, arm, thick, line) ? fill : ink;
            }
        }
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    // 角から x・y の点が、カギ型を inset だけ内側へ縮めた形の中か
    static bool InBracket(int x, int y, int arm, int thick, int inset)
    {
        if (x < inset || y < inset || x >= arm - inset || y >= arm - inset) return false;
        return x < thick - inset || y < thick - inset;
    }

    void Start()
    {
        UpdatePosition();
    }

    void Update()
    {
        if (gameSystem == null || Seat == null) return;

        // ルール説明・棋譜メニューを開いている間・一時停止中・相手の時間停止中は動かさない
        if (RulesOverlayView.IsBlockingInput || KifuMenuView.IsBlockingInput || KishiTutorialView.IsBlockingInput || TutorialDirector.IsBlockingInput) return;
        if (!gameSystem.CanSeatOperate(Seat)) return;

        // 王将の直接操作（討伐任務）：カーソルは GameSystem が動かす（斜めも。GameSystem.DirectKing.cs）
        if (gameSystem.DrivesCursor(Seat)) return;

        // 棋士戦：錬成・魔法のメニューで選んでいる間（← → で選ぶ）は動かさない（GameSystem.DirectKing.cs）
        if (gameSystem.IsPickingInRaidMenu(Seat)) return;

        // 魔法の発動する向きを選んでいる間（剣・ボム）は、十字キーを向きに使うので動かさない（GameSystem.HandleAim）
        if (gameSystem.IsAimingSkill(Seat)) return;

        // 持ち駒の選択中、または成り選択中は盤面のカーソル移動を行わない
        if (Seat.IsSelectingHand || Seat.IsWaitingForPromoteChoice) return;

        SeatKeys keys = Seat.Keys;
        bool moveUp = keys.IsPressed(SeatAction.Up);
        bool moveDown = keys.IsPressed(SeatAction.Down);
        bool moveLeft = keys.IsPressed(SeatAction.Left);
        bool moveRight = keys.IsPressed(SeatAction.Right);
        if (!moveUp && !moveDown && !moveLeft && !moveRight) return;

        if (!gameSystem.IsCursorFlipped(Seat))
        {
            // 上下左右の移動
            if (moveUp) Move(1, 0);
            if (moveDown) Move(-1, 0);
            if (moveLeft) Move(0, -1);
            if (moveRight) Move(0, 1);
        }
        else
        {
            // 盤が後手の側に回っている（本将棋型の後手の手番）
            if (moveUp) Move(-1, 0);
            if (moveDown) Move(1, 0);
            if (moveLeft) Move(0, 1);
            if (moveRight) Move(0, -1);
        }

        // 見た目の位置を更新
        UpdatePosition();
        gameSystem.NotifyCursorMoved(Seat);
    }

    public void SetPosition(int x, int y)
    {
        X = Mathf.Clamp(x, 0, 8);
        Y = Mathf.Clamp(y, 0, 8);
        UpdatePosition();
    }

    // カーソルの絵を出す・隠す（王将の直接操作では、マスを選ぶときだけ出す）。GameObject は動かしたままにする
    private SpriteRenderer[] renderers;
    private bool hidden;

    public bool IsVisible => !hidden;

    public void SetVisible(bool visible)
    {
        if (hidden == !visible) return;
        hidden = !visible;
        if (renderers == null) renderers = GetComponentsInChildren<SpriteRenderer>(true);
        foreach (SpriteRenderer sr in renderers)
        {
            if (sr != null) sr.enabled = visible;
        }
    }

    void Move(int dx, int dy)
    {
        // 駒移動の選択中（狙撃の対象選択中も）、または持ち駒配置マス選択中：選べるマスだけを移る
        bool hasConstraint = Seat.SelectedPiece != null || Seat.IsDroppingHand;
        if (hasConstraint && Seat.MovablePositions.Count > 0)
        {
            Vector2Int next = NextSelectable(new Vector2Int(X, Y), dx, dy, Seat.MovablePositions);
            X = next.x;
            Y = next.y;
        }
        else
        {
            // 通常時：0〜8の範囲内に収める（Clamp）
            X = Mathf.Clamp(X + dx, 0, 8);
            Y = Mathf.Clamp(Y + dy, 0, 8);
        }
    }

    // 選べるマス（squares）の中での移動先（その向きに 1 つもなければ from のまま）
    //  ・上下（dx）：選べるマスのある、いちばん近い段へ。その段の中では、いちばん近い筋のマス
    //  ・左右（dy）：同じ段の、いちばん近いマスへ。同じ段になければ、いちばん近い筋へ（その筋の中では、いちばん近い段のマス）
    // 上下で段を 1 つずつ、左右で同じ段のマスを 1 つずつたどれるので、選べるマスには必ず全部行ける
    // （単に距離が近いマスへ移ると、王将の前と横が自分の駒でふさがっているときなどに、斜めのマスへ行けないことがあった）
    public static Vector2Int NextSelectable(Vector2Int from, int dx, int dy, IReadOnlyList<Vector2Int> squares)
    {
        Vector2Int best = from;
        int bestCost = int.MaxValue;
        foreach (Vector2Int pos in squares)
        {
            int rows = pos.x - from.x, files = pos.y - from.y;
            int ahead = dx != 0 ? rows * dx : files * dy; // 押した向きに進む量
            if (ahead <= 0) continue;

            int aside = Mathf.Abs(dx != 0 ? files : rows); // 横にずれる量
            int cost = ahead * 10 + aside;                 // 進む量が小さい順。同じなら、ずれが小さい順
            if (dx == 0 && aside > 0) cost += 100;         // 左右：同じ段のマスを先に
            if (cost < bestCost)
            {
                bestCost = cost;
                best = pos;
            }
        }
        return best;
    }

    void UpdatePosition()
    {
        // GameHelper を使ってワールド座標に変換して移動
        transform.localPosition = GameHelper.CalcPanelLocation(X, Y);
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// チュートリアルの「次にすること」の吹き出し。目は動かしている駒を追っているので、案内のほうを駒のそばへ持っていく
// （右の課題パネルは、くわしい手順とボタンのための場所）。
//  ・課題の始め（PlayIntro）：画面を少し暗くして、中央に大きく出す → 縮みながら駒のそばへ移る
//  ・そのあと：動かしている駒に付いていく。ふだんは駒のすぐ上。目標のマス・敵・動けるマス・選ぶ帯を隠すときは、下・左・右などへよける
//  ・一時停止の間（メニューの章）と、持ち駒・成りを選ぶ間は、その画面に重ならないように画面の上に出す
// 見せるだけで、クリックは受けない。TutorialView が作る
public class TutorialGuideView : MonoBehaviour
{
    private const float MaxTextWidth = 580f;
    private const float OneLineWidth = 680f;       // ここまでの長さなら、折り返さずに出す
    private const float FontSize = 36f;
    private const float Gap = 24f;                 // 駒のマスとの間（三角の分）
    private const float LeftColumn = 400f;         // 画面の左の列・右の課題パネルには、かからないようにする
    private const float RightColumn = 474f;
    private const float TopBar = 74f;              // 画面の上の、時計と一時停止のボタン
    private static readonly Vector2 Padding = new Vector2(28f, 18f);

    // 課題の始めの大きな表示（秒）
    private const float IntroIn = 0.15f;
    private const float IntroMove = 0.35f;         // 中央から、駒のそばへ移る
    private const float IntroHoldMin = 1.3f, IntroHoldMax = 3.2f; // 中央に出しておく（文の長さで変わる）
    private const float IntroSkipFrom = 0.4f;      // これより後なら、決定のボタンで先へ進める
    private const float IntroScale = 1.6f;
    private static readonly Vector2 IntroAt = new Vector2((LeftColumn - RightColumn) / 2f, 0f); // 左右の列の間のまん中
    private const float IntroDim = 0.55f;

    private enum Side { Above, Below, Left, Right, FarAbove, HighAbove, Top }
    private static readonly Side[] Sides = { Side.Above, Side.Below, Side.Left, Side.Right, Side.FarAbove, Side.HighAbove }; // 選びたい順

    private GameSystem game;
    private RectTransform canvasRect;
    private Image dim;
    private RectTransform root, box, tail;
    private Image border;
    private TextMeshProUGUI label;
    private Rect? band; // 魔法・錬成を選ぶ帯の範囲（出ていなければ null）
    private DirectMenuPickerView picker;

    private string shownText = "";
    private IReadOnlyList<Vector2Int> cells = System.Array.Empty<Vector2Int>();
    private Side side = Side.Above;
    private float nextSideAt;
    private bool placed;                           // 1 度でも置いたか（最初は滑らせずに、その場所に出す）
    private Vector2 at;
    private float pop = 1f;                        // 文が変わったときに、少し大きくなってから戻る
    private float introTime = -1f;                 // -1：大きな表示をしていない
    private float introHold = IntroHoldMin;

    public bool IsIntroPlaying => introTime >= 0f;

    public void Bind(GameSystem system, Canvas canvas)
    {
        game = system;
        canvasRect = (RectTransform)canvas.transform;

        dim = RuntimeUi.CreatePanel("GuideDim", canvas.transform, Color.clear, false);
        dim.raycastTarget = false;
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);

        GameObject obj = new GameObject("Guide", typeof(RectTransform));
        obj.transform.SetParent(canvas.transform, false);
        root = (RectTransform)obj.transform;
        tail = CreateBox("Tail", root, RuntimeUi.ArcadeYellow, out _);
        tail.sizeDelta = new Vector2(30f, 30f);
        tail.localRotation = Quaternion.Euler(0f, 0f, 45f);
        box = CreateBox("Box", root, RuntimeUi.ArcadeYellow, out border);
        RectTransform inner = CreateBox("Inner", box, RuntimeUi.WithAlpha(RuntimeUi.ArcadeInk, 1f), out _);
        RuntimeUi.Stretch(inner, new Vector2(5f, 5f), new Vector2(-5f, -5f));
        label = RuntimeUi.CreateText("Label", box, "", FontSize, Color.white, TextAlignmentOptions.Center, RuntimeUi.LoadFont());
        label.lineSpacing = -8f;
        RuntimeUi.Stretch(label.rectTransform, Padding, -Padding);
        root.gameObject.SetActive(false);
        dim.gameObject.SetActive(false);
    }

    static RectTransform CreateBox(string name, Transform parent, Color color, out Image image)
    {
        image = RuntimeUi.CreatePanel(name, parent, color, false);
        image.raycastTarget = false;
        return image.rectTransform;
    }

    // 吹き出しの文（空なら出さない）と、枠の色
    public void Show(string text, Color color)
    {
        text ??= "";
        border.color = color;
        tail.GetComponent<Image>().color = color;
        if (text == shownText) return;
        bool wasEmpty = shownText == "";
        shownText = text;
        if (text == "") return;
        label.text = text;
        box.sizeDelta = TextSize(text) + Padding * 2f;
        introHold = Mathf.Clamp(0.8f + 0.05f * label.GetTextInfo(text).characterCount, IntroHoldMin, IntroHoldMax);
        pop = 1.15f;
        nextSideAt = 0f;
        if (wasEmpty) placed = false;
    }

    // 文の大きさ。折り返すときは、最後の行に 1〜2 文字だけ残らないように、行数が増えない範囲で幅を狭める
    Vector2 TextSize(string text)
    {
        Vector2 size = label.GetPreferredValues(text, float.PositiveInfinity, 0f);
        if (size.x <= OneLineWidth) return size + Vector2.right * 2f;
        float width = MaxTextWidth, height = label.GetPreferredValues(text, width, 0f).y;
        while (width > 300f && label.GetPreferredValues(text, width - 20f, 0f).y <= height + 1f) width -= 20f;
        return new Vector2(width, height);
    }

    // 隠さないようにする、課題のマス
    public void SetCells(IReadOnlyList<Vector2Int> list) => cells = list ?? System.Array.Empty<Vector2Int>();

    // 課題の始め：次に出す文を、中央に大きく出す
    public void PlayIntro() => introTime = 0f;

    // 毎フレーム（TutorialView から）。okPressed：決定のボタンを押した
    public void Tick(bool visible, bool okPressed)
    {
        if (shownText == "") introTime = -1f;
        bool show = visible && shownText != "";
        if (root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
        if (!show)
        {
            if (dim.gameObject.activeSelf) dim.gameObject.SetActive(false);
            placed = false;
            return;
        }

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        pop = Mathf.MoveTowards(pop, 1f, dt * 1.2f);
        Vector2 goal = Follow(dt);
        float big = 0f; // 1：中央に大きく・0：駒のそば
        if (IsIntroPlaying)
        {
            if (okPressed && introTime > IntroSkipFrom && introTime < introHold) introTime = introHold;
            introTime += dt;
            big = 1f - Mathf.SmoothStep(0f, 1f, (introTime - introHold) / IntroMove);
            if (introTime >= introHold + IntroMove) introTime = -1f;
        }
        float grow = IsIntroPlaying && introTime < IntroIn ? Mathf.Lerp(0.7f, 1f, introTime / IntroIn) : pop;
        root.anchoredPosition = Vector2.Lerp(goal, IntroAt, big);
        root.localScale = Vector3.one * (Mathf.Lerp(1f, IntroScale, big) * grow);
        tail.gameObject.SetActive(big <= 0f && side != Side.Top);
        dim.gameObject.SetActive(big > 0f);
        dim.color = RuntimeUi.WithAlpha(Color.black, IntroDim * big * Mathf.Clamp01(introTime < 0f ? 1f : introTime / IntroIn));
    }

    // ------------------------------------------------------------
    //  置く場所
    // ------------------------------------------------------------

    // 付いていく駒：合戦将棋型は王将。ほかは、選んでいる駒 → 課題のマスにいる自分の駒 → 王将
    GamePiece Target()
    {
        const PlayerType me = PlayerType.Player1;
        if (!game.IsRealtime)
        {
            GamePiece picked = game.SelectedPiece;
            if (picked != null && picked.player == me) return picked;
            foreach (Vector2Int c in cells)
            {
                GamePiece p = game.Board.GetPieceAt(c.x, c.y);
                if (p != null && p.player == me) return p;
            }
        }
        return game.TutorialPieces(me).Find(p => p.type == PieceType.King);
    }

    Vector2 Follow(float dt)
    {
        Camera cam = Camera.main;
        GamePiece target = game.IsUserPaused || game.IsSelectingHand || game.IsWaitingForPromoteChoice || cam == null ? null : Target(); // メニュー・持ち駒・成りを選ぶ画面の間は、上に出す
        Rect area = canvasRect.rect;
        if (target == null)
        {
            side = Side.Top;
            placed = false;
            return at = new Vector2(IntroAt.x, area.yMax - 12f - box.sizeDelta.y / 2f);
        }

        Rect piece = CellRect(cam, target.transform.position);
        if (picker == null) picker = FindAnyObjectByType<DirectMenuPickerView>();
        RectTransform open = picker != null ? picker.OpenBand : null;
        band = open != null ? UiRect(open) : (Rect?)null;
        if (Time.unscaledTime >= nextSideAt || side == Side.Top)
        {
            nextSideAt = Time.unscaledTime + 0.15f;
            side = BestSide(cam, target, piece, area);
        }
        Vector2 goal = PlaceAt(side, piece, area).center;
        at = placed ? Vector2.Lerp(at, goal, 1f - Mathf.Exp(-16f * dt)) : goal;
        placed = true;

        // 三角は、駒のほうの辺に付ける
        Vector2 half = box.sizeDelta / 2f;
        Vector2 to = piece.center - at;
        bool horizontal = side == Side.Left || side == Side.Right;
        tail.anchoredPosition = horizontal
            ? new Vector2(side == Side.Left ? half.x : -half.x, Mathf.Clamp(to.y, -half.y + 24f, half.y - 24f))
            : new Vector2(Mathf.Clamp(to.x, -half.x + 24f, half.x - 24f), side == Side.Below ? half.y : -half.y);
        return at;
    }

    Rect PlaceAt(Side s, Rect piece, Rect area)
    {
        Vector2 size = box.sizeDelta;
        Vector2 c = piece.center;
        switch (s)
        {
            case Side.Below: c.y = piece.yMin - Gap - size.y / 2f; break;
            case Side.Left: c.x = piece.xMin - Gap - size.x / 2f; break;
            case Side.Right: c.x = piece.xMax + Gap + size.x / 2f; break;
            case Side.FarAbove: c.y = piece.yMax + piece.height + Gap + size.y / 2f; break;
            case Side.HighAbove: c.y = piece.yMax + piece.height * 2f + Gap + size.y / 2f; break;
            default: c.y = piece.yMax + Gap + size.y / 2f; break;
        }
        // 魔法・錬成を選ぶ帯が出ているときは、帯のさらに外側へ
        if (band is Rect b)
        {
            if (s == Side.Below && b.center.y < piece.center.y) c.y = Mathf.Min(c.y, b.yMin - Gap - size.y / 2f);
            if ((s == Side.Above || s == Side.FarAbove || s == Side.HighAbove) && b.center.y > piece.center.y) c.y = Mathf.Max(c.y, b.yMax + Gap + size.y / 2f);
        }
        float minX = area.xMin + LeftColumn + size.x / 2f, maxX = area.xMax - RightColumn - size.x / 2f;
        float minY = area.yMin + 10f + size.y / 2f, maxY = area.yMax - TopBar - size.y / 2f;
        c.x = minX <= maxX ? Mathf.Clamp(c.x, minX, maxX) : area.center.x;
        c.y = Mathf.Clamp(c.y, minY, maxY);
        return new Rect(c - size / 2f, size);
    }

    // 大事なものを、いちばん隠さない場所
    Side BestSide(Camera cam, GamePiece target, Rect piece, Rect area)
    {
        List<(Rect rect, float weight)> avoid = new List<(Rect, float)> { (piece, 60f) };
        foreach (Vector2Int c in cells) avoid.Add((CellRect(cam, c), 6f));
        if (game.FocusCursorCell is Vector2Int cursor && cursor != new Vector2Int(target.X, target.Y)) avoid.Add((CellRect(cam, cursor), 9f));
        if (game.SelectedPiece != null)
        {
            foreach (Vector2Int c in game.CurrentMovablePositions) avoid.Add((CellRect(cam, c), 3f));
        }
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                GamePiece p = game.Board.GetPieceAt(x, y);
                if (game.Board.BossAt(x, y)) avoid.Add((CellRect(cam, new Vector2Int(x, y)), 1f));
                else if (p != null) avoid.Add((CellRect(cam, new Vector2Int(x, y)), p.player == PlayerType.Player1 ? 3f : 4f));
            }
        }
        if (band is Rect b) avoid.Add((b, 60f));

        Side best = side;
        float bestCost = float.MaxValue;
        for (int i = 0; i < Sides.Length; i++)
        {
            Rect r = PlaceAt(Sides[i], piece, area);
            float cost = i * 0.2f - (Sides[i] == side ? 0.7f : 0f); // 近い順に選び、少しの差では動かさない
            // 1〜2 マス空けて上に出すのは、間に何もいないときだけ（間の駒を指しているように見えるため）
            int between = Sides[i] == Side.HighAbove ? 2 : Sides[i] == Side.FarAbove ? 1 : 0;
            for (int d = 1; d <= between; d++)
            {
                if (game.Board.GetPieceAt(target.X + d, target.Y) != null || game.Board.BossAt(target.X + d, target.Y)) cost += 8f;
            }
            foreach ((Rect rect, float weight) in avoid) cost += weight * Covered(rect, r);
            if (cost >= bestCost) continue;
            bestCost = cost;
            best = Sides[i];
        }
        return best;
    }

    // a のうち、b に隠れる割合（0〜1）
    static float Covered(Rect a, Rect b)
    {
        float w = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
        float h = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
        return w > 0f && h > 0f ? w * h / (a.width * a.height) : 0f;
    }

    Rect CellRect(Camera cam, Vector2Int c) => CellRect(cam, game.Board.transform.TransformPoint(GameHelper.CalcPanelLocation(c.x, c.y)));

    // 世界の位置 center を真ん中にした 1 マスの、Canvas の上の範囲
    Rect CellRect(Camera cam, Vector3 center)
    {
        float half = 0.5f * Mathf.Abs(game.Board.transform.lossyScale.y); // 1 マス = 盤の 1
        Vector2 a = ToCanvas(cam.WorldToScreenPoint(center - new Vector3(half, half)));
        Vector2 b = ToCanvas(cam.WorldToScreenPoint(center + new Vector3(half, half)));
        return new Rect(Vector2.Min(a, b), Vector2.Max(a, b) - Vector2.Min(a, b));
    }

    Rect UiRect(RectTransform rt)
    {
        Canvas of = rt.GetComponentInParent<Canvas>().rootCanvas;
        Camera cam = of.renderMode != RenderMode.ScreenSpaceOverlay ? of.worldCamera : null;
        Vector3[] corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        Vector2 min = ToCanvas(RectTransformUtility.WorldToScreenPoint(cam, corners[0]));
        Vector2 max = ToCanvas(RectTransformUtility.WorldToScreenPoint(cam, corners[2]));
        return new Rect(min, max - min);
    }

    Vector2 ToCanvas(Vector2 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out Vector2 local);
        return local;
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

// 自由練習の「駒の配置を変える」画面。左に盤、右に駒の一覧。
//  ・自分の駒／相手の駒を切り替え、駒を選んでから盤のマスを押すと置く。同じ駒のあるマスを押すと外す
//  ・王将は 1 枚だけ。置くと、前の場所から動く（なくすことはできない）
//  ・置けないマス（床のないマス・ボスのマス・空）は暗くする。決まりは PracticeConfig.PlaceBlock
//  ・マウス／↑↓←→（W A S D）＋ F・Enter／十字キー ＋ A。Backspace・B で、変えずに戻る
// シーンに部品を置かず、開くたびに作る（TutorialView と同じ）
public class PracticePlacementView : MonoBehaviour
{
    private const int CanvasOrder = 530;   // チュートリアルの画面（520）より手前、ルール説明（1000）より奥
    private const float CellSize = 88f;

    private static readonly Color CellColor = new Color(0.62f, 0.47f, 0.28f, 1f);
    private static readonly Color CellSky = new Color(0.25f, 0.5f, 0.78f, 1f);
    private static readonly Color CellVoid = new Color(0.06f, 0.05f, 0.1f, 1f);
    private static readonly Color CellBoss = new Color(0.45f, 0.1f, 0.12f, 1f);
    private static readonly Color MineColor = new Color(0.16f, 0.32f, 0.62f, 1f);
    private static readonly Color FoeColor = new Color(0.66f, 0.2f, 0.2f, 1f);
    private static readonly Color PromotedText = new Color(1f, 0.85f, 0.3f, 1f);

    public static bool IsOpen { get; private set; }

    private GameSystem game;
    private PracticeConfig config;
    private System.Action<List<PieceSnapshot>> onDone;
    private System.Action onCancel;

    private List<PieceSnapshot> pieces;
    private bool isDefault;                 // 最初の配置のままか（決定すると null を返す）
    private PlayerType owner = PlayerType.Player1;
    private PieceType? tool = PieceType.Pawn; // null は「外す」
    private bool promoted;

    private Canvas canvas;
    private readonly Image[,] cellImages = new Image[BoardCells.Size, BoardCells.Size];
    private readonly TextMeshProUGUI[,] cellLabels = new TextMeshProUGUI[BoardCells.Size, BoardCells.Size];
    private Button mineButton, foeButton, removeButton, promoteButton, doneButton;
    private RectTransform paletteRoot;
    private readonly List<(PieceType type, Button button)> palette = new List<(PieceType, Button)>();
    private TextMeshProUGUI noteText, footText;
    private readonly List<Button> buttons = new List<Button>();
    private Button focused;
    private RectTransform frame;
    private int openedFrame;

    public void Open(GameSystem system, PracticeConfig setup, System.Action<List<PieceSnapshot>> done, System.Action cancel)
    {
        Close();
        game = system;
        config = setup;
        onDone = done;
        onCancel = cancel;
        pieces = setup.Pieces(system.Board);
        isDefault = setup.Placement == null;
        owner = PlayerType.Player1;
        tool = PieceType.Pawn;
        promoted = false;
        openedFrame = Time.frameCount;
        IsOpen = true;
        Build();
        Refresh("駒を選んで、盤のマスを押すと置けます。");
    }

    void OnDestroy() => Close();

    void Close()
    {
        if (canvas == null) return;
        Destroy(canvas.gameObject);
        canvas = null;
        IsOpen = false;
        buttons.Clear();
        palette.Clear();
        focused = null;
    }

    // ------------------------------------------------------------
    //  部品
    // ------------------------------------------------------------

    void Build()
    {
        TMP_FontAsset font = RuntimeUi.LoadFont();
        TMP_FontAsset display = RuntimeUi.LoadDisplayFont();
        canvas = RuntimeUi.CreateCanvas("PracticePlacementCanvas", null, CanvasOrder);
        Image dim = RuntimeUi.CreatePanel("Dim", canvas.transform, RuntimeUi.DimColor, false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);
        Image box = RuntimeUi.CreatePanel("Box", canvas.transform, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1780f, 1000f));

        TextMeshProUGUI title = RuntimeUi.CreateText("Title", box.transform, "駒の配置", 44f, Color.white, TextAlignmentOptions.Left, display);
        title.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(48f, 26f), new Vector2(500f, 60f));
        TextMeshProUGUI info = RuntimeUi.CreateText("Info", box.transform, $"相手：{config.FoeName}{(config.HasLevel ? "　" + config.LevelName : "")}\nフィールド：{config.FieldName}", 26f,
            Color.white, TextAlignmentOptions.TopLeft, font);
        info.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(info.rectTransform, new Vector2(0f, 1f), new Vector2(900f, 34f), new Vector2(830f, 80f));

        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                int cx = x, cy = y;
                Button b = RuntimeUi.CreateButton($"Cell_{x}_{y}", box.transform, CellColor, "", 40f, font, out TextMeshProUGUI label);
                foreach (Shadow s in b.GetComponents<Shadow>()) Destroy(s); // マスは隙間なく並べるので、縁取りと影は付けない
                RuntimeUi.Place((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(48f + y * CellSize, 104f + (BoardCells.Size - 1 - x) * CellSize), new Vector2(CellSize - 4f, CellSize - 4f));
                RuntimeUi.Stretch(label.rectTransform, new Vector2(4f, 0f), new Vector2(-4f, 0f));
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.fontSizeMin = 14f;
                b.onClick.AddListener(() => Press(b, () => ClickCell(cx, cy)));
                cellImages[x, y] = (Image)b.targetGraphic;
                cellLabels[x, y] = label;
                buttons.Add(b);
            }
        }

        const float left = 900f;
        Button Add(string name, string text, float x, float y, float w, System.Action press, Color color, float h = 64f)
        {
            Button b = RuntimeUi.CreateButton(name, box.transform, color, text, 28f, display, out _);
            RuntimeUi.Place((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(x, y), new Vector2(w, h));
            b.onClick.AddListener(() => Press(b, press));
            buttons.Add(b);
            return b;
        }
        mineButton = Add("Mine", "自分の駒", left, 136f, 400f, () => SetOwner(PlayerType.Player1), RuntimeUi.GrayButton);
        foeButton = Add("Foe", "相手の駒", left + 424f, 136f, 400f, () => SetOwner(PlayerType.Player2), RuntimeUi.GrayButton);

        GameObject list = new GameObject("Palette", typeof(RectTransform));
        list.transform.SetParent(box.transform, false);
        paletteRoot = (RectTransform)list.transform;
        RuntimeUi.Place(paletteRoot, new Vector2(0f, 1f), new Vector2(left, 226f), new Vector2(824f, 240f));
        BuildPalette();

        promoteButton = Add("Promote", "", left, 480f, 400f, () =>
        {
            promoted = !promoted;
            Refresh("");
        }, RuntimeUi.GrayButton);
        removeButton = Add("Remove", "外す", left + 424f, 480f, 400f, () =>
        {
            tool = null;
            Refresh("盤の駒を押すと外れます。");
        }, RuntimeUi.GrayButton);

        noteText = RuntimeUi.CreateText("Note", box.transform, "", 28f, Color.white, TextAlignmentOptions.TopLeft, font);
        noteText.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(noteText.rectTransform, new Vector2(0f, 1f), new Vector2(left, 568f), new Vector2(824f, 120f));

        Add("Default", "最初の配置に戻す", left, 706f, 400f, () =>
        {
            pieces = config.DefaultPieces(game.Board);
            isDefault = true;
            Refresh("最初の配置に戻しました。");
        }, RuntimeUi.GrayButton);
        Add("KingOnly", "王将だけにする", left + 424f, 706f, 400f, () =>
        {
            pieces.RemoveAll(p => p.type != PieceType.King);
            isDefault = false;
            Refresh("王将のほかの駒を、すべて外しました。");
        }, RuntimeUi.GrayButton);
        Add("Cancel", "変えずに戻る", left, 806f, 400f, Cancel, RuntimeUi.GrayButton, 76f);
        doneButton = Add("Done", "この配置にする", left + 424f, 806f, 400f, Done, RuntimeUi.ArcadeRed, 76f);

        footText = RuntimeUi.CreateText("Foot", box.transform, "", 22f, RuntimeUi.WithAlpha(Color.white, 0.6f), TextAlignmentOptions.Center, font);
        footText.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(footText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(1600f, 34f));
        BuildFrame(box.transform);
    }

    void BuildPalette()
    {
        foreach ((PieceType _, Button b) in palette)
        {
            buttons.Remove(b);
            Destroy(b.gameObject);
        }
        palette.Clear();
        List<PieceType> types = config.Palette(owner);
        if (tool.HasValue && !types.Contains(tool.Value)) tool = types[0];
        int columns = types.Count > 15 ? 6 : 5; // 3 段に収める（欄の幅は 824）
        float pitch = 830f / columns;
        for (int i = 0; i < types.Count; i++)
        {
            PieceType type = types[i];
            Button b = RuntimeUi.CreateButton("Piece_" + type, paletteRoot, RuntimeUi.GrayButton, PieceNames.Full(type), 28f, RuntimeUi.LoadDisplayFont(), out _);
            RuntimeUi.Place((RectTransform)b.transform, new Vector2(0f, 1f), new Vector2(i % columns * pitch, i / columns * 80f), new Vector2(pitch - 16f, 62f));
            b.onClick.AddListener(() => Press(b, () =>
            {
                tool = type;
                Refresh("");
            }));
            palette.Add((type, b));
            buttons.Add(b);
        }
    }

    // 選んでいるボタン・マスを囲む白い枠
    void BuildFrame(Transform parent)
    {
        GameObject obj = new GameObject("Focus", typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        frame = (RectTransform)obj.transform;
        for (int i = 0; i < 4; i++)
        {
            Image side = RuntimeUi.CreatePanel("Side" + i, frame, Color.white, false);
            side.raycastTarget = false;
            bool horizontal = i < 2;
            float at = i % 2;
            RectTransform rt = side.rectTransform;
            rt.anchorMin = horizontal ? new Vector2(0f, at) : new Vector2(at, 0f);
            rt.anchorMax = horizontal ? new Vector2(1f, at) : new Vector2(at, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(6f, 6f);
            rt.anchoredPosition = Vector2.zero;
        }
        obj.SetActive(false);
    }

    // ------------------------------------------------------------
    //  操作
    // ------------------------------------------------------------

    void Press(Button b, System.Action action)
    {
        RuntimeUi.ClearUiSelection();
        if (IsCovered) return;
        SetFocus(b);
        action();
    }

    void SetOwner(PlayerType who)
    {
        owner = who;
        BuildPalette();
        Refresh(who == PlayerType.Player2 && config.IsRaid ? "将棋の駒は、動かない的になります。兵や鬼は、相手が「動く」設定なら動きます。" : "");
    }

    PieceSnapshot At(int x, int y) => pieces.Find(p => PracticeConfig.CellsOf(p.type, p.x, p.y).Any(c => c.x == x && c.y == y));

    bool IsNeededKing(PieceSnapshot p) => p.type == PieceType.King;

    void ClickCell(int x, int y)
    {
        PieceSnapshot here = At(x, y);
        if (!tool.HasValue)
        {
            if (here == null) return;
            if (IsNeededKing(here))
            {
                Refresh("王将は外せません。「王将」を選んで別のマスを押すと、動かせます。");
                return;
            }
            pieces.Remove(here);
            isDefault = false;
            Refresh("");
            return;
        }

        PieceType type = tool.Value;
        bool up = promoted && PieceRules.CanPromote(type);
        if (here != null && here.type == type && here.owner == (int)owner && here.promoted == up)
        {
            if (IsNeededKing(here)) return;
            pieces.Remove(here); // 同じ駒をもう一度押すと外れる
            isDefault = false;
            Refresh("");
            return;
        }
        string block = config.PlaceBlock(type, x, y) ?? DeadEnd(type, up, x);
        if (block != null)
        {
            Refresh($"{block}。");
            return;
        }
        List<PieceSnapshot> covered = PracticeConfig.CellsOf(type, x, y).Select(c => At(c.x, c.y)).Where(p => p != null).Distinct().ToList();
        if (covered.Exists(p => IsNeededKing(p) && !(type == PieceType.King && p.owner == (int)owner)))
        {
            Refresh("王将のいるマスには置けません。");
            return;
        }
        foreach (PieceSnapshot p in covered) pieces.Remove(p);
        if (type == PieceType.King) pieces.RemoveAll(p => p.type == PieceType.King && p.owner == (int)owner);
        pieces.Add(new PieceSnapshot
        {
            type = type, owner = (int)owner, x = x, y = y, promoted = up, initial = true, hp = PieceRules.IsGiant(type) ? GiantRules.MaxHpOf(type) : 0,
        });
        isDefault = false;
        Refresh("");
    }

    // 行き所のない駒（奥の段の、成っていない歩・香車・桂馬）
    string DeadEnd(PieceType type, bool up, int x)
    {
        int left = owner == PlayerType.Player1 ? BoardCells.Size - 1 - x : x; // 前に残っている段
        if (up) return null;
        if ((type == PieceType.Pawn || type == PieceType.Lance) && left < 1 || type == PieceType.Knight && left < 2) return "そこに置くと、その駒はもう動けません";
        return null;
    }

    void Done()
    {
        List<PieceSnapshot> result = isDefault ? null : PracticeConfig.Copy(pieces);
        Close();
        onDone?.Invoke(result);
    }

    void Cancel()
    {
        Close();
        onCancel?.Invoke();
    }

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    void Refresh(string note)
    {
        RuntimeUi.PaintChoice(mineButton, owner == PlayerType.Player1, false);
        RuntimeUi.PaintChoice(foeButton, owner == PlayerType.Player2, false);
        RuntimeUi.PaintChoice(removeButton, !tool.HasValue, false);
        promoteButton.GetComponentInChildren<TextMeshProUGUI>().text = promoted ? "成った駒を置く：する" : "成った駒を置く：しない";
        RuntimeUi.PaintChoice(promoteButton, promoted, false);
        foreach ((PieceType type, Button b) in palette) RuntimeUi.PaintChoice(b, tool == type, false);

        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                PieceSnapshot p = At(x, y);
                TextMeshProUGUI label = cellLabels[x, y];
                bool center = p != null && p.x == x && p.y == y;
                cellImages[x, y].color = p != null ? (p.owner == (int)PlayerType.Player1 ? MineColor : FoeColor)
                    : config.IsBossCell(x, y) ? CellBoss : !config.IsOpen(x, y) ? CellVoid : config.IsSky(x) ? CellSky : CellColor;
                label.text = center ? PieceNames.Short(p.type) : p == null && config.IsBossCell(x, y) && IsBossCenter(x, y) ? config.Boss.PieceName : "";
                label.color = center && p.promoted ? PromotedText : Color.white;
                label.rectTransform.localRotation = Quaternion.Euler(0f, 0f, center && p.owner == (int)PlayerType.Player2 ? 180f : 0f);
            }
        }
        noteText.text = note;
    }

    bool IsBossCenter(int x, int y) => x == config.Boss.StartX + config.Boss.H / 2 && y == config.Boss.StartY + config.Boss.W / 2;

    void SetFocus(Button b)
    {
        focused = b;
        frame.gameObject.SetActive(b != null);
        if (b == null) return;
        RectTransform rt = (RectTransform)b.transform;
        frame.SetAsLastSibling();
        frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(0.5f, 0.5f);
        frame.sizeDelta = rt.rect.size + Vector2.one * 8f;
        frame.position = rt.TransformPoint(rt.rect.center);
    }

    // from から dir の向きにあるボタンのうち、いちばん近いもの（PadButtonNavigator と同じ選び方）
    Button Nearest(Button from, Vector2 dir)
    {
        Vector2 Center(Button b)
        {
            RectTransform rt = (RectTransform)b.transform;
            return rt.TransformPoint(rt.rect.center);
        }
        Vector2 origin = Center(from);
        Button best = null;
        float bestScore = float.MaxValue;
        foreach (Button b in buttons)
        {
            if (b == from) continue;
            Vector2 d = Center(b) - origin;
            float along = Vector2.Dot(d, dir);
            if (along <= 1f) continue;
            float score = along + Mathf.Abs(dir.x != 0f ? d.y : d.x) * 2f;
            if (score >= bestScore) continue;
            bestScore = score;
            best = b;
        }
        return best;
    }

    // 一時停止・ルール説明を開いている間は引っ込める
    bool IsCovered => game.IsPausedForTutorial || RulesOverlayView.IsBlockingInput || KifuMenuView.IsBlockingInput || SceneTransition.IsLeaving;

    void Update()
    {
        if (canvas == null) return;
        bool show = !IsCovered;
        if (canvas.enabled != show) canvas.enabled = show;
        if (!show || Time.frameCount <= openedFrame + 1) return;
        footText.text = PadInput.ShowPadLabels ? "十字キー：選ぶ　A：押す　B：変えずに戻る" : "マウスで選ぶ　／　↑ ↓ ← →：選ぶ　F・Enter：押す　Backspace：変えずに戻る";

        Keyboard k = Keyboard.current;
        bool Key(params Key[] keys) => k != null && keys.Any(x => k[x].wasPressedThisFrame);
        Vector2 dir = Key(UnityEngine.InputSystem.Key.UpArrow, UnityEngine.InputSystem.Key.W) || PadInput.Pressed(PadInput.Dir.Up) ? Vector2.up
            : Key(UnityEngine.InputSystem.Key.DownArrow, UnityEngine.InputSystem.Key.S) || PadInput.Pressed(PadInput.Dir.Down) ? Vector2.down
            : Key(UnityEngine.InputSystem.Key.LeftArrow, UnityEngine.InputSystem.Key.A) || PadInput.Pressed(PadInput.Dir.Left) ? Vector2.left
            : Key(UnityEngine.InputSystem.Key.RightArrow, UnityEngine.InputSystem.Key.D) || PadInput.Pressed(PadInput.Dir.Right) ? Vector2.right : Vector2.zero;
        bool ok = Key(UnityEngine.InputSystem.Key.F, UnityEngine.InputSystem.Key.Enter, UnityEngine.InputSystem.Key.NumpadEnter) || PadInput.MenuOk;
        if (dir != Vector2.zero)
        {
            // 最初の 1 回は、手前の真ん中のマスを選ぶ
            Button next = focused == null ? buttons[4] : Nearest(focused, dir);
            if (next != null) SetFocus(next);
        }
        else if (ok && focused != null) focused.onClick.Invoke();
        else if (ok) SetFocus(doneButton);
        else if (Key(UnityEngine.InputSystem.Key.Backspace) || PadInput.MenuBack) Cancel();
    }
}

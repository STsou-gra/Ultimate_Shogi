using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 討伐任務の駒の編成の画面（Formation シーン）。出撃準備（RaidReviewView）の「変更」から、直すものを 1 つ開く（MatchSetup.RaidEdit）：
//  ① 初期配置 … チームコスト制。自陣（手前 3 段）に駒を並べる。コストは RaidRules.TeamCost、上限はボスの CostLimit。王将は必ず 1 枚。
//                 コストが上限を超えても置ける（決定が灰色になり、理由が出る）
//  ② 錬成駒   … 対局中に錬成できる駒を、ボスの ForgeSlots 種まで増やす。初期配置に置いた駒の種類は、選ばなくても錬成できる（緑のカード）
// 「決定」で編成を MatchSetup.SetBossRaid に入れて出撃準備へ戻る。「やめて戻る」は変えずに戻る。
// 上の手順のタブ（パッドは LB・RB）で、出撃準備に戻らずに ①・②・魔法スキル（OrganizationScene）を行き来できる（今の内容を決めてから移る）。
// 検査は RaidRules.Validate（対局・棋譜・テストと同じ）。
//
// 画面の型は 4 画面共通：上 LoadoutHeader（手順）・右 LoadoutDetailView（カーソルのある駒の説明）・下 LoadoutTray（今の編成・決定）。
// 盤のマス・駒のボタン・錬成駒のカードはシーンのヒエラルキーに置いてあり、このクラスは参照して動かすだけ。
//
// ① の操作の決まりは FormationEditor：駒を選んでからマスを押す（1枚ずつ／続けて置く／続けて外す／範囲で選ぶ）。
//    マスを先に選んでから駒を押しても置ける（置き換えも）。
// カーソルは 1 つ（PadButtonNavigator の黄色い枠）で、十字キー・矢印キー・マウスのどれでも動く。A（Enter・クリック）で押す。
//    パッドで駒を選ぶとカーソルが盤へ移り、置く駒が半透明で見える。X（Delete）でカーソルのマスの駒を外す。Y でおまかせ配置。
//    範囲で選ぶときは、マスで A → 広げる → A（マウスはドラッグ）。B（Esc）で選択の解除、何も選んでいなければ戻る
public class FormationView : MonoBehaviour
{
    static readonly Color CellPicked = new Color(0.62f, 0.55f, 0.12f, 1f);   // 選んでいるマス（黄）
    static readonly Color CellRange = new Color(0.12f, 0.5f, 0.58f, 1f);     // 範囲（水色）

    [Header("共通の部品（Assets/Prefabs/Loadout のプレハブ）")]
    [SerializeField] private LoadoutHeader header;
    [SerializeField] private LoadoutDetailView detail;
    [SerializeField] private LoadoutTray tray;
    [SerializeField] private TextMeshProUGUI keyHint;

    [Header("① 初期配置")]
    [SerializeField] private GameObject placePage;
    [SerializeField] private TextMeshProUGUI placeGuide;        // 盤の上の 1 行（次にすること・注意）
    [SerializeField] private FormationCell[] cells;              // 自陣 3 段 × 9 筋
    [SerializeField] private RectTransform bossMark;            // 盤の上の帯の、ボスのいる筋（ボスの大きさ・位置に合わせて動かす）
    [SerializeField] private Image bossArt;
    [SerializeField] private TextMeshProUGUI bossLabel;
    [SerializeField] private FormationPieceButton[] paletteButtons;
    [SerializeField] private Button oneButton;                  // 「1枚ずつ」
    [SerializeField] private Button placeManyButton;            // 「続けて置く」
    [SerializeField] private Button removeManyButton;           // 「続けて外す」
    [SerializeField] private Button rangeButton;                // 「範囲で選ぶ」
    [SerializeField] private Button removeButton;               // 「選んだ駒を外す」
    [SerializeField] private Button autoButton;                 // 「おまかせ配置」
    [SerializeField] private Button clearButton;                // 「全部外す」

    [Header("② 錬成駒")]
    [SerializeField] private GameObject forgePage;
    [SerializeField] private TextMeshProUGUI forgeGuide;        // 見出しの右の 1 行（あと何種・注意）
    [SerializeField] private TextMeshProUGUI autoNote;          // 「通常の駒」の横の説明
    [SerializeField] private FormationPieceButton[] forgeCards; // RaidRules.ForgePickTypes の駒

    BossDef def;
    FormationEditor editor;
    List<PieceType> picks;
    RaidEditTarget page;
    Canvas canvas;
    FormationSquare? dragFrom, dragTo;                           // 範囲を選んでいる間（押したマス・今のマス）
    bool padRange;                                               // カーソルで範囲を広げている間（dragFrom から、カーソルのマスまで）
    PadButtonNavigator pad;
    bool? hintForPad;                                            // 操作の案内をパッド用にしているか（null = まだ出していない）
    string notice = "";                                          // ② の注意
    int openedFrame;
    bool leaving;
    PieceType shownPiece = RaidRules.KingType;                   // 説明欄に出している駒
    FormationCell lastCell;                                      // 最後にカーソルを置いたマス

    bool OnPlacement => page == RaidEditTarget.Placement;

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        page = MatchSetup.RaidEdit;
        MatchSetup.RaidEdit = RaidEditTarget.None;
        def = RaidPrep.Ensure();
        if (def == null)
        {
            Debug.LogError("遊べるボスがないので、ボス選択の画面へ戻ります");
            SceneTransition.Load(SceneNames.BossSelect);
            enabled = false;
            return;
        }
        // このボスで直せない画面なら、直せる最初の画面（要塞・飛竜は錬成駒）
        List<RaidEditTarget> targets = RaidPrep.EditTargets(def);
        if (page == RaidEditTarget.None || page == RaidEditTarget.Magic || !targets.Contains(page)) page = targets[0];
        canvas = GetComponentInParent<Canvas>();

        pad = gameObject.AddComponent<PadButtonNavigator>();
        pad.UseFrame = true;
        pad.UseKeyboard = true;
        pad.FrameGapWidth = -3f;
        pad.FrameColorOf = b => b == tray.NextButton ? Color.white : RuntimeUi.ArcadeYellow;
        pad.FirstFocus = FirstFocus;
        pad.OnPress = PadPress;
        pad.Blocked = () => leaving || Time.frameCount == openedFrame;
        pad.OnFocusChanged = _ => Refresh();

        foreach (FormationCell cell in cells)
        {
            int cx = cell.X, cy = cell.Y;
            Listen(cell.Button, () => ClickCell(cx, cy));
        }
        foreach (FormationPieceButton b in paletteButtons)
        {
            PieceType type = b.Type;
            b.Bind(RaidRules.TeamCost(type), LoadoutArt.TeamCost);
            Listen(b.Button, () => SelectPiece(type));
        }
        foreach (FormationPieceButton b in forgeCards)
        {
            PieceType type = b.Type;
            b.Bind(ForgeCostOf(type), IsBasic(type) ? "" : LoadoutArt.Energy);
            Listen(b.Button, () => ToggleForge(type));
        }
        foreach (PieceType t in RaidRules.ForgePickTypes)
        {
            if (!System.Array.Exists(forgeCards, c => c.Type == t)) Debug.LogWarning($"錬成駒「{PieceNames.Full(t)}」のカードが Formation シーンにありません");
        }
        Listen(oneButton, () => SetMode(FormationMode.Normal));
        Listen(placeManyButton, () => SetMode(FormationMode.PlaceMany));
        Listen(removeManyButton, () => SetMode(FormationMode.RemoveMany));
        Listen(rangeButton, () => SetMode(FormationMode.Range));
        Listen(removeButton, () => { editor.Remove(); AfterEdit(); });
        Listen(autoButton, AutoPlace);
        Listen(clearButton, () => { editor.Replace(new List<RaidPlacement>(), "全部外しました"); AfterEdit(); });
        Listen(tray.BackButton, Cancel);
        Listen(tray.NextButton, () => Go(RaidEditTarget.None));

        header.ShowBoss(def);
        PlaceBossMark();
    }

    // 部品がすべて使えるようになってから開く（Awake の間は、まだカーソルを置けないボタンがある）
    void Start()
    {
        if (def != null) Open(page);
    }

    void Listen(Button b, UnityEngine.Events.UnityAction action)
    {
        b.onClick.AddListener(() => { RuntimeUi.ClearUiSelection(); if (!leaving) action(); });
        pad.FollowPointer(b);
    }

    static bool IsBasic(PieceType type) => System.Array.IndexOf(RaidRules.BasicPalette, type) >= 0;

    static int ForgeCostOf(PieceType type)
    {
        RaidForgeOption? r = RaidRules.ForgeRecipeOf(type);
        return r.HasValue ? r.Value.Cost : 0;
    }

    // 画面（① か ②）を、決めてある編成（MatchSetup.Formation）で開く
    void Open(RaidEditTarget target)
    {
        page = target;
        RaidFormation setup = MatchSetup.Formation;
        editor = new FormationEditor(setup.pieces.ConvertAll(p => p.Clone()));
        picks = new List<PieceType>(setup.forgePicks);
        notice = "";
        dragFrom = dragTo = null;
        padRange = false;
        placePage.SetActive(OnPlacement);
        forgePage.SetActive(!OnPlacement);
        header.ShowRaidEditSteps(def, page, Go);
        tray.SetCurrent(page);
        hintForPad = null;
        pad.Focus(FirstFocus());
        Refresh();
    }

    // 盤の上の帯の、ボスのいる筋に、ボスの絵と HP を置く
    void PlaceBossMark()
    {
        bossArt.sprite = MagicSprites.BossSprite(def.Id);
        bossLabel.text = $"{def.Name}\nHP {def.Hp}";
        FormationCell left = System.Array.Find(cells, c => c.X == 0 && c.Y == def.StartY);
        FormationCell right = System.Array.Find(cells, c => c.X == 0 && c.Y == def.StartY + def.W - 1);
        if (left == null || right == null) return;
        float from = left.Rect.anchoredPosition.x, to = right.Rect.anchoredPosition.x + right.Rect.sizeDelta.x;
        bossMark.anchoredPosition = new Vector2(from, bossMark.anchoredPosition.y);
        bossMark.sizeDelta = new Vector2(to - from, bossMark.sizeDelta.y);
    }

    void Update()
    {
        if (def == null || leaving) return;
        UpdateRangeDrag();
        PulseSelection();
        RefreshKeyHint();
        if (Time.frameCount == openedFrame || RulesOverlayView.IsBlockingInput) return;
        Keyboard k = Keyboard.current;
        if (PadInput.Pressed(PadInput.Button.LB)) header.PressNeighbor(-1);
        else if (PadInput.Pressed(PadInput.Button.RB)) header.PressNeighbor(1);
        else if (OnPlacement && (PadInput.Pressed(PadInput.Button.X) || (k != null && k.deleteKey.wasPressedThisFrame))) RemoveAtCursor();
        else if (OnPlacement && PadInput.Pressed(PadInput.Button.Y)) AutoPlace();
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack)
        {
            if (OnPlacement && (padRange || editor.Selected.HasValue || editor.SelectedCell.HasValue || editor.Range.HasValue))
            {
                padRange = false;
                dragFrom = dragTo = null;
                editor.Deselect();
                Refresh();
            }
            else Cancel();
        }
    }

    // 操作の案内：最後に触ったのがパッドならパッドのボタンで出す
    void RefreshKeyHint()
    {
        bool forPad = PadInput.ShowPadLabels;
        if (hintForPad == forPad) return;
        hintForPad = forPad;
        if (OnPlacement)
        {
            keyHint.text = forPad
                ? LoadoutArt.Hint(("十字キー", "選ぶ"), ("A", "置く"), ("X", "外す"), ("Y", "おまかせ配置"), ("LB・RB", "ほかの編成"), ("B", "戻る"))
                : LoadoutArt.Hint(("矢印キー", "選ぶ"), ("Enter", "置く"), ("Delete", "外す"), ("Esc", "戻る"));
        }
        else
        {
            keyHint.text = forPad
                ? LoadoutArt.Hint(("十字キー", "選ぶ"), ("A", "選ぶ／外す"), ("LB・RB", "ほかの編成"), ("B", "戻る"))
                : LoadoutArt.Hint(("矢印キー", "選ぶ"), ("Enter", "選ぶ／外す"), ("Esc", "戻る"));
        }
    }

    // はじめに選ぶボタン：① は駒の列、② は錬成駒のカードの先頭
    Button FirstFocus() => (OnPlacement ? paletteButtons : forgeCards)[0].Button;

    // ------------------------------------------------------------
    //  カーソル・範囲
    // ------------------------------------------------------------

    FormationCell CursorCell => pad.Focused != null ? System.Array.Find(cells, c => c.Button == pad.Focused) : null;

    // パッド・キーボードで押したとき。
    //  ・駒を選んだら、カーソルを盤へ移す（すぐ置けるように）
    //  ・範囲で選ぶときのマスは、ドラッグの代わり（1 回目で始まり、2 回目で決める）
    bool PadPress(Button b)
    {
        if (!OnPlacement) return false;
        FormationPieceButton piece = System.Array.Find(paletteButtons, p => p.Button == b);
        if (piece != null)
        {
            SelectPiece(piece.Type);
            if (editor.Selected.HasValue) pad.Focus(CellToPlace().Button);
            return true;
        }
        FormationCell cell = CursorCell;
        if (cell == null || editor.Mode != FormationMode.Range) return false;
        if (!padRange)
        {
            padRange = true;
            dragFrom = dragTo = new FormationSquare(cell.X, cell.Y);
        }
        else
        {
            FormationSquare a = dragFrom.Value;
            padRange = false;
            dragFrom = dragTo = null;
            editor.SelectRange(a.x, a.y, cell.X, cell.Y);
        }
        Refresh();
        return true;
    }

    // 駒を選んだあとにカーソルを置くマス：最後にいたマス。そこに駒があれば、いちばん近い空きマス
    FormationCell CellToPlace()
    {
        FormationCell from = lastCell != null ? lastCell : cells[0];
        FormationCell best = from;
        int bestDistance = int.MaxValue;
        foreach (FormationCell c in cells)
        {
            if (editor.At(c.X, c.Y) != null) continue;
            int d = Mathf.Abs(c.X - from.X) + Mathf.Abs(c.Y - from.Y);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = c;
        }
        return best;
    }

    // 範囲で選ぶ：マスの上で押すと始まり、押している間は指しているマスまでの長方形が光り、離すと範囲を選ぶ（押して離すだけなら 1×1）
    void UpdateRangeDrag()
    {
        if (!OnPlacement || editor.Mode != FormationMode.Range)
        {
            dragFrom = dragTo = null;
            padRange = false;
            return;
        }
        if (padRange)
        {
            ExtendRange(CursorCell);
            return;
        }
        Pointer p = Pointer.current;
        if (p == null) return;
        FormationCell under = p.press.isPressed || p.press.wasPressedThisFrame ? CellAtScreen(p.position.ReadValue()) : null;
        if (p.press.wasPressedThisFrame && !RulesOverlayView.IsBlockingInput)
        {
            if (under == null) return;
            dragFrom = dragTo = new FormationSquare(under.X, under.Y);
            Refresh();
        }
        else if (dragFrom.HasValue && p.press.isPressed) ExtendRange(under);
        else if (dragFrom.HasValue)
        {
            FormationSquare a = dragFrom.Value, b = dragTo.Value;
            dragFrom = dragTo = null;
            editor.SelectRange(a.x, a.y, b.x, b.y);
            Refresh();
        }
    }

    void ExtendRange(FormationCell c)
    {
        if (c == null || (c.X == dragTo.Value.x && c.Y == dragTo.Value.y)) return;
        dragTo = new FormationSquare(c.X, c.Y);
        Refresh();
    }

    // 画面の位置にあるマス（なければ null）
    FormationCell CellAtScreen(Vector2 screen)
    {
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return System.Array.Find(cells, c => RectTransformUtility.RectangleContainsScreenPoint(c.Rect, screen, cam));
    }

    // 選んでいるマス・範囲をゆっくり明滅させる
    void PulseSelection()
    {
        if (!OnPlacement) return;
        float t = 0.55f + 0.45f * Mathf.PingPong(Time.unscaledTime / 0.55f, 1f);
        foreach (FormationCell cell in cells)
        {
            Color? lit = HighlightOf(cell.X, cell.Y);
            if (lit.HasValue) cell.Image.color = Color.Lerp(LoadoutArt.CellEmpty, lit.Value, t);
        }
    }

    // そのマスの光る色（選んでいるマス・範囲・ドラッグ中の範囲。なければ null）
    Color? HighlightOf(int x, int y)
    {
        FormationRange? r = dragFrom.HasValue ? new FormationRange(dragFrom.Value.x, dragFrom.Value.y, dragTo.Value.x, dragTo.Value.y) : editor.Range;
        if (r.HasValue) return r.Value.Contains(x, y) ? CellRange : (Color?)null;
        if (editor.SelectedCell.HasValue && editor.SelectedCell.Value.x == x && editor.SelectedCell.Value.y == y) return CellPicked;
        return null;
    }

    // ------------------------------------------------------------
    //  ① の操作
    // ------------------------------------------------------------

    void SelectPiece(PieceType type)
    {
        editor.Select(type);
        AfterEdit();
    }

    void ClickCell(int x, int y)
    {
        if (editor.Mode == FormationMode.Range) return; // 範囲は押して離したとき（UpdateRangeDrag）
        editor.TapCell(x, y);
        AfterEdit();
    }

    void SetMode(FormationMode mode)
    {
        editor.SetMode(mode);
        dragFrom = dragTo = null;
        padRange = false;
        AfterEdit();
    }

    void RemoveAtCursor()
    {
        FormationCell cell = CursorCell;
        if (cell != null && editor.RemoveAt(cell.X, cell.Y)) AfterEdit();
    }

    void AutoPlace()
    {
        editor.Replace(RaidRules.AutoFormation(def), "おまかせ配置にしました");
        AfterEdit();
    }

    // 初期配置に入った種類は錬成駒から外す（枠を空ける）
    void AfterEdit()
    {
        picks = RaidRules.PrunedForgePicks(editor.Formation, picks, def);
        Refresh();
    }

    // ------------------------------------------------------------
    //  ② の操作
    // ------------------------------------------------------------

    bool IsAutoForge(PieceType type) => RaidRules.AutoForgeTypes(editor.Formation, def).Contains(type);

    void ToggleForge(PieceType type)
    {
        notice = "";
        if (IsAutoForge(type)) notice = $"{PieceNames.Full(type)}は、選ばなくても錬成できます";
        else if (picks.Contains(type)) picks.Remove(type);
        else if (picks.Count >= def.ForgeSlots) notice = "枠がいっぱい：選んでいる駒を外してから選ぶ";
        else picks.Add(type);
        if (notice != "") LoadoutArt.Shake(System.Array.Find(forgeCards, c => c.Type == type));
        Refresh();
    }

    // ------------------------------------------------------------
    //  決定・戻る
    // ------------------------------------------------------------

    RaidFormation CurrentSetup => new RaidFormation { pieces = editor.Formation, forgePicks = picks };

    // 出撃できない理由（できるなら null）
    string Problem()
    {
        List<string> errors = RaidRules.Validate(CurrentSetup, def, out int cost);
        if (errors.Count == 0) return null;
        if (editor.CountOf(RaidRules.KingType) == 0) return "王将を置いてください";
        return cost > def.CostLimit ? $"コストが {cost - def.CostLimit} 多い" : errors[0];
    }

    // 今の内容を決めて、別の画面へ移る（None は出撃準備）
    void Go(RaidEditTarget target)
    {
        if (leaving) return;
        if (Problem() != null)
        {
            LoadoutArt.Shake(tray.NextButton);
            return;
        }
        MatchSetup.SetBossRaid(def.Id, CurrentSetup);
        if (target == RaidEditTarget.Placement || target == RaidEditTarget.Forge) Open(target);
        else Leave(target);
    }

    // 変えずに出撃準備へ（前に決めた編成は MatchSetup に入ったまま）
    void Cancel() => Leave(RaidEditTarget.None);

    void Leave(RaidEditTarget target)
    {
        MatchSetup.RaidEdit = target;
        leaving = true;
        SceneTransition.Load(SceneNames.Organization);
    }

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    void Refresh()
    {
        if (editor == null) return;
        FormationCell cursor = OnPlacement ? CursorCell : null;
        if (cursor != null) lastCell = cursor;

        // これから置く駒：選んでいる駒。マスを先に選んでいるときは、カーソルのある駒
        FormationPieceButton hover = System.Array.Find(OnPlacement ? paletteButtons : forgeCards, b => b.Button == pad.Focused);
        PieceType? adding = !OnPlacement || editor.Mode == FormationMode.Range || editor.Mode == FormationMode.RemoveMany ? null
            : editor.Selected ?? (editor.SelectedCell.HasValue && hover != null ? hover.Type : (PieceType?)null);

        // 説明欄：カーソルのある駒 → 選んでいる駒 → 前のまま
        if (hover != null) shownPiece = hover.Type;
        else if (cursor != null && editor.At(cursor.X, cursor.Y) != null) shownPiece = editor.At(cursor.X, cursor.Y).type;
        else if (OnPlacement && editor.Selected.HasValue) shownPiece = editor.Selected.Value;
        ShowDetail(shownPiece);

        if (OnPlacement) RefreshPlacePage(cursor, adding);
        else RefreshForgePage();

        tray.SetPlacement(def, editor.Formation, adding);
        tray.SetForge(def, picks);
        tray.SetMagic(RaidPrep.CurrentMagic);
        tray.SetBack("◀ やめて戻る");
        tray.SetNext("決定 ▶", Problem());
    }

    void RefreshPlacePage(FormationCell cursor, PieceType? adding)
    {
        // 盤（選んでいるマス・範囲は PulseSelection が光らせる）。カーソルの空きマスには、置く駒を半透明で出す
        foreach (FormationCell cell in cells)
        {
            RaidPlacement f = editor.At(cell.X, cell.Y);
            cell.Show(f != null ? f.type : (PieceType?)null, cell == cursor ? editor.Selected : null);
        }
        foreach (FormationPieceButton b in paletteButtons)
        {
            b.Paint(editor.Selected == b.Type ? FormationPieceButton.Look.Picked : FormationPieceButton.Look.Normal);
            LoadoutArt.SetUsable(b.Button, editor.CanSelect(b.Type)); // 範囲で選ぶ間は王将を置けない
            b.SetCount(editor.CountOf(b.Type));
        }
        PaintTool(oneButton, editor.Mode == FormationMode.Normal);
        PaintTool(placeManyButton, editor.Mode == FormationMode.PlaceMany);
        PaintTool(removeManyButton, editor.Mode == FormationMode.RemoveMany);
        PaintTool(rangeButton, editor.Mode == FormationMode.Range);
        LoadoutArt.SetUsable(removeButton, editor.CanRemove);
        bool warned = !string.IsNullOrEmpty(editor.Notice);
        placeGuide.text = editor.GuideText();
        placeGuide.color = warned ? RuntimeUi.ArcadeYellow : Color.white;
    }

    static void PaintTool(Button b, bool on)
    {
        ((Image)b.targetGraphic).color = on ? LoadoutArt.Picked : LoadoutArt.Tile;
    }

    void RefreshForgePage()
    {
        HashSet<PieceType> auto = RaidRules.AutoForgeTypes(editor.Formation, def);
        foreach (FormationPieceButton card in forgeCards)
        {
            bool isAuto = auto.Contains(card.Type), on = picks.Contains(card.Type);
            card.Paint(isAuto ? FormationPieceButton.Look.Auto : on ? FormationPieceButton.Look.Picked : FormationPieceButton.Look.Normal);
            card.SetStatus(isAuto ? "自動で錬成できる" : on ? "✓ 選択中" : "", isAuto ? LoadoutArt.Good : Color.white);
        }
        autoNote.text = def.IsFortress ? "緑の駒は、最初から錬成できる" : def.NoPlacement ? "" : "初期配置にある駒は、選ばなくても錬成できる";
        int left = def.ForgeSlots - picks.Count;
        forgeGuide.text = notice != "" ? $"<color=#FFD400>{notice}</color>"
            : $"{def.ForgeSlots} 種まで選べる　" + (left > 0 ? $"<color=#FFD400>あと {left} 種</color>" : "<color=#69F0AE>✓ そろった</color>");
    }

    void ShowDetail(PieceType type)
    {
        bool king = type == RaidRules.KingType, giant = PieceRules.IsGiant(type);
        List<string> tags = new List<string>();
        if (PieceRules.IsBossPiece(type)) tags.Add("ボスの駒");
        else if (!king && !IsBasic(type)) tags.Add("オリジナル駒");
        if (giant) tags.Add($"{GiantRules.MaxHpOf(type)} 回で倒れる");
        int damage = PieceRules.IsSniper(type) ? RaidRules.SnipeBossDamage : PieceRules.IsExplosive(type) ? RaidRules.ExplosionBossDamage : RaidRules.PieceBossDamage(type, false);
        if (damage > 0) tags.Add($"ボスに {damage} ダメージ");

        string note;
        if (king) note = $"必ず 1 枚置く\n<color=#B9B9C4>攻撃を {def.KingMaxHits} 回受けると負け</color>";
        else if (OnPlacement) note = $"<color=#69F0AE>置くと、対局中に {ForgeCostOf(type)} エナジーで錬成もできる</color>\n（錬成枠は使わない）";
        else if (IsAutoForge(type)) note = $"<color=#69F0AE>選ばなくても錬成できる</color>\n（{(def.IsFortress ? "最初から使える駒" : "初期配置にある駒")}。錬成枠は使わない）";
        else note = (picks.Contains(type) ? "<color=#FFD400>選択中</color>：錬成枠を 1 つ使っている" : "選ぶと、錬成枠を 1 つ使う") + (giant ? "\n置くときは、中央のマスを選ぶ" : "");

        if (OnPlacement || king) detail.ShowPiece(type, Mathf.Max(0, RaidRules.TeamCost(type)), LoadoutArt.TeamCost, tags.ToArray(), note);
        else detail.ShowPiece(type, ForgeCostOf(type), LoadoutArt.Energy, tags.ToArray(), note);
    }
}

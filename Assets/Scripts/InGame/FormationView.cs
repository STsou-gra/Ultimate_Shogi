using System.Collections.Generic;
using System.Text;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 討伐任務の編成の画面（Prototype の src/scenes/FormationScene.js）：
//  ① 駒の編成と配置 … チームコスト制。自陣（手前 3 段）に駒を並べる。コストは RaidRules.TeamCost（歩 1・香 3・桂 3・銀 4・金 4・角 6・飛 6・王 0。
//                        オリジナル駒は 火薬 3・狙撃手 8・鳥 2）、上限はボスの CostLimit（赤鬼王は 50）。王将は必ず 1 枚。
//                        「おまかせ配置」（本将棋の初期配置から、上限に入るものだけ）・「クリア」。コストが上限を超えても置ける（赤字と理由を出し、先へ進めなくする）
//  ② 錬成駒           … 対局中に錬成できる駒を、初期配置に置いていない駒の種類からボスの ForgeSlots 種まで選ぶ
//                        （火薬・狙撃手・鳥・巨人と、通常の駒。初期配置に置いた駒の種類は選ばなくても錬成できる）
// 決めると MatchSetup.SetBossRaid でボスと編成を入れ（前回の編成としてボスごとに覚える）、魔法スキルの編成の画面（OrganizationScene）へ進む。
// 最終確認（RaidReviewView）から直しに来たとき（MatchSetup.RaidEdit）は、直すページ（① 初期配置／② 錬成駒）だけを開き、
// 「決定」で編成を入れて最終確認へ戻る（間の画面はとばす）。「戻る」は変えずに最終確認へ戻る。
// 検査は RaidRules.Validate（対局・棋譜・テストと同じ）。Formation シーンに置く。ボス選択の画面（BossSelectView）でボスを選ぶと、このシーンへ移る
// （ボスは MatchSetup.LastBossId）。盤のマス・駒のボタン・錬成駒のカードなどの部品はシーンのヒエラルキーに置いてあり、このクラスは参照して動かすだけ。
//
// ① の操作は Prototype と同じ（FormationEditor）：「選ぶ」と「置く」を分ける。モードは 通常／まとめて置く／まとめて外す／範囲選択。
//   通常：駒のボタン → 空きマスで 1 枚置く／マス → 駒のボタンで置く（置き換えも）・駒のあるマスを選んで「外す」
//   まとめて置く：駒の選択が残り、空きマスを押すたびに置く／まとめて外す：駒のあるマスを押すたびに外す／
//   範囲選択：盤の上をドラッグして長方形を選ぶ → 駒のボタンで範囲に置く・「外す」で範囲の駒を全部外す
//   選んでいるマスは黄色、範囲は水色に光る。駒のボタンには置いている枚数（×n）を出す
// ② 錬成駒は盤を隠し、全部の駒をカードで並べる（初期配置にある種類は「自動で錬成可」。選べる駒を押すと選ぶ／外す。枠がいっぱいなら揺れる）。
//   下にオリジナル駒の説明（錬成のレシピの説明）
//   キーボード：Enter で次へ・Esc で選択の解除（何も選んでいなければ戻る）
//   パッド：十字キー・左スティックで画面のボタン（盤のマス・駒のボタン・錬成駒のカード・下のボタン）を選び、A で押す（PadButtonNavigator。白い枠）。
//           B で選択の解除（何も選んでいなければ戻る）。範囲選択は、マスで A → 十字キーで広げる → A で決める（ドラッグの代わり）
public class FormationView : MonoBehaviour
{
    static readonly Color CellOwn = new Color(0.16f, 0.26f, 0.42f, 1f);
    static readonly Color CellOther = new Color(0.12f, 0.12f, 0.15f, 1f);
    static readonly Color CellBoss = new Color(0.45f, 0.1f, 0.12f, 1f);
    static readonly Color PieceColor = new Color(0.96f, 0.87f, 0.62f, 1f);
    static readonly Color ButtonOff = RuntimeUi.GrayButton;
    static readonly Color ButtonOn = RuntimeUi.ArcadeRed;
    static readonly Color CellPicked = new Color(0.62f, 0.55f, 0.12f, 1f);   // 選んでいるマス（黄）
    static readonly Color CellRange = new Color(0.12f, 0.5f, 0.58f, 1f);     // 範囲（水色）

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI stepText;
    [SerializeField] private TextMeshProUGUI guideText;
    [SerializeField] private TextMeshProUGUI opText;
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private TextMeshProUGUI errorText;
    [SerializeField] private FormationCell[] cells;              // 盤の 81 マス
    [SerializeField] private TextMeshProUGUI bossLabel;          // ボスの位置（ボスの大きさ・位置に合わせて動かす）

    [Header("① 駒の編成と配置")]
    [SerializeField] private GameObject placePage;
    [SerializeField] private FormationPieceButton[] paletteButtons;
    [SerializeField] private Button autoButton;
    [SerializeField] private Button clearButton;
    [SerializeField] private Button removeButton;               // 「外す」
    [SerializeField] private Button placeManyButton;            // 「まとめて置く」
    [SerializeField] private Button removeManyButton;           // 「まとめて外す」
    [SerializeField] private Button rangeButton;                // 「範囲選択」

    [Header("② 錬成駒")]
    [SerializeField] private GameObject forgePage;
    [SerializeField] private FormationPieceButton[] forgeCards;
    [SerializeField] private TextMeshProUGUI forgeSummary;
    [SerializeField] private TextMeshProUGUI forgeOpText;       // ② の操作の案内
    [SerializeField] private TextMeshProUGUI forgeDescription;  // オリジナル駒の説明

    [Header("下のボタン")]
    [SerializeField] private Button backButton;
    [SerializeField] private TextMeshProUGUI backLabel;
    [SerializeField] private Button nextButton;
    [SerializeField] private TextMeshProUGUI nextLabel;

    [Header("操作の案内（キーボード／パッドで出し分ける）")]
    [SerializeField] private TextMeshProUGUI keyHint;

    BossDef def;
    FormationEditor editor = new FormationEditor(null);
    List<PieceType> picks = new List<PieceType>();
    int page = 1;
    Canvas canvas;
    FormationSquare? dragFrom, dragTo;                           // 範囲選択のドラッグ中（押したマス・今のマス）
    bool padRange;                                               // パッドで範囲選択中（dragFrom から、パッドで選んでいるマスまで）
    PadButtonNavigator pad;
    bool? hintForPad;                                            // 操作の案内をパッド用にしているか（null = まだ出していない）
    string notice = "";
    int openedFrame;
    bool leaving;
    RaidEditTarget editing;                                      // 最終確認から直しに来たもの（None：ふつうにボス選択から来た）
    readonly Dictionary<int, FormationCell> cellAt = new Dictionary<int, FormationCell>();

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        // 最終確認から直しに来たか（受け取ったら戻す）
        editing = MatchSetup.RaidEdit;
        MatchSetup.RaidEdit = RaidEditTarget.None;
        if (editing == RaidEditTarget.Forge) page = 2;
        // ボス選択で選んだボス（なければ最初の遊べるボス）
        def = BossDefs.ById(MatchSetup.LastBossId);
        if (def == null || !def.Implemented)
        {
            def = null;
            foreach (BossDef b in BossDefs.All) if (b != null && b.Implemented) { def = b; break; }
        }
        if (def == null)
        {
            Debug.LogError("遊べるボスがないので、ボス選択の画面へ戻ります");
            SceneTransition.Load(SceneNames.BossSelect);
            enabled = false;
            return;
        }

        // 前回のそのボスの編成があれば、それを並べた状態で開く。なければおまかせ配置
        RaidFormation prev = MatchSetup.LastFormation(def.Id);
        if (def.NoPlacement)
        {
            // 要塞・飛竜：初期配置は選ばない（王将 1 枚で始まる）。錬成駒のページから
            RaidFormation f = RaidRules.KingStartFormation(prev, def);
            editor = new FormationEditor(f.pieces);
            picks = new List<PieceType>(f.forgePicks);
            page = 2;
        }
        else if (prev != null)
        {
            editor = new FormationEditor(prev.pieces.ConvertAll(f => f.Clone()));
            picks = RaidRules.PrunedForgePicks(editor.Formation, prev.forgePicks, def);
        }
        else editor = new FormationEditor(RaidRules.AutoFormation(def));
        canvas = GetComponentInParent<Canvas>();

        foreach (FormationCell cell in cells)
        {
            cellAt[GameHelper.CalcPanelNum(cell.X, cell.Y)] = cell;
            if (cell.Button == null) continue;
            int cx = cell.X, cy = cell.Y;
            cell.Button.onClick.AddListener(() => ClickCell(cx, cy));
        }
        foreach (FormationPieceButton b in paletteButtons)
        {
            PieceType type = b.Type;
            b.Button.onClick.AddListener(() => SelectPiece(type));
        }
        ArrangeForgeCards();
        foreach (FormationPieceButton b in forgeCards)
        {
            PieceType type = b.Type;
            b.Button.onClick.AddListener(() => ToggleForge(type));
        }
        autoButton.onClick.AddListener(AutoPlace);
        clearButton.onClick.AddListener(Clear);
        if (removeButton != null) removeButton.onClick.AddListener(RemovePieces);
        if (placeManyButton != null) placeManyButton.onClick.AddListener(() => ToggleMode(FormationMode.PlaceMany));
        if (removeManyButton != null) removeManyButton.onClick.AddListener(() => ToggleMode(FormationMode.RemoveMany));
        if (rangeButton != null) rangeButton.onClick.AddListener(() => ToggleMode(FormationMode.Range));
        if (forgeDescription != null) forgeDescription.text = OriginalPieceNotes(null);
        backButton.onClick.AddListener(Back);
        nextButton.onClick.AddListener(Next);
        pad = gameObject.AddComponent<PadButtonNavigator>();
        pad.UseFrame = true;
        pad.FirstFocus = PadFirstFocus;
        pad.OnPress = PadPress;
        PlaceBossLabel();
        Refresh();
    }

    const int ForgeColumns = 5; // 錬成駒のカードの 1 段の枚数（シーンの並び）

    // シーンにカードのない錬成駒（ボスの駒）のカードを、最後のカードを複製して足し、
    // 全部のカードを RaidRules.ForgePickTypes の順（オリジナル駒 → ボスの駒 → 通常の駒）に、左上から並べる
    void ArrangeForgeCards()
    {
        if (forgeCards == null || forgeCards.Length <= ForgeColumns) return;
        List<FormationPieceButton> cards = new List<FormationPieceButton>(forgeCards);
        FormationPieceButton last = cards[cards.Count - 1];
        foreach (PieceType t in RaidRules.ForgePickTypes)
        {
            if (!cards.Exists(c => c.Type == t)) cards.Add(last.CloneFor(t));
        }
        // カードの間隔は、シーンの 1 枚目・右隣・すぐ下のカードから
        Vector2 origin = Position(forgeCards[0]);
        float pitchX = Position(forgeCards[1]).x - origin.x, pitchY = Position(forgeCards[ForgeColumns]).y - origin.y;
        cards.Sort((a, b) => System.Array.IndexOf(RaidRules.ForgePickTypes, a.Type).CompareTo(System.Array.IndexOf(RaidRules.ForgePickTypes, b.Type)));
        for (int i = 0; i < cards.Count; i++)
        {
            ((RectTransform)cards[i].transform).anchoredPosition = origin + new Vector2(pitchX * (i % ForgeColumns), pitchY * (i / ForgeColumns));
        }
        forgeCards = cards.ToArray();
    }

    static Vector2 Position(FormationPieceButton b) => ((RectTransform)b.transform).anchoredPosition;

    // ボスの位置の文を、ボスのいるマスの上に重ねる
    void PlaceBossLabel()
    {
        if (bossLabel == null) return;
        bossLabel.text = $"{def.NameWithLevel(def.Level)}\n<size=60%>HP {def.Hp}</size>";
        if (!cellAt.TryGetValue(GameHelper.CalcPanelNum(def.StartX, def.StartY), out FormationCell a)) return;
        if (!cellAt.TryGetValue(GameHelper.CalcPanelNum(def.StartX + def.H - 1, def.StartY + def.W - 1), out FormationCell c)) return;
        // マスの間隔（隣のマスとの距離）
        float pitch = a.Rect.sizeDelta.x;
        if (cellAt.TryGetValue(GameHelper.CalcPanelNum(def.StartX, def.StartY + 1), out FormationCell next))
        {
            pitch = Mathf.Abs(next.Rect.anchoredPosition.x - a.Rect.anchoredPosition.x);
        }
        RectTransform rt = bossLabel.rectTransform;
        rt.anchoredPosition = (a.Rect.anchoredPosition + c.Rect.anchoredPosition) * 0.5f;
        rt.sizeDelta = new Vector2(def.W * pitch, def.H * pitch);
    }

    void Update()
    {
        if (def == null || leaving) return;
        UpdateRangeDrag();
        PulseSelection();
        RefreshKeyHint();
        Keyboard k = Keyboard.current;
        if (Time.frameCount == openedFrame || RulesOverlayView.IsBlockingInput) return;
        // パッドの A は PadButtonNavigator が選んでいるボタンを押す（「決定」も十字キーで選んで A）。B で選択をやめる・戻る
        if (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) Next();
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack)
        {
            if (page == 1 && padRange)
            {
                // パッドの範囲選択をやめる
                padRange = false;
                dragFrom = dragTo = null;
                Refresh();
            }
            else if (page == 1 && (editor.Selected.HasValue || editor.SelectedCell.HasValue || editor.Range.HasValue))
            {
                editor.Deselect();
                Refresh();
            }
            else Back();
        }
    }

    // 操作の案内：最後に触ったのがパッドならパッドのボタンで出す
    void RefreshKeyHint()
    {
        if (keyHint == null) return;
        bool forPad = PadInput.ShowPadLabels;
        if (hintForPad == forPad) return;
        hintForPad = forPad;
        keyHint.text = forPad
            ? "十字キー：選ぶ　　A：押す　　B：選択解除／戻る"
            : "Enter：決定　　Esc：選択解除／戻る";
    }

    // パッドで最初に選ぶボタン：① は駒のボタン、② は錬成駒のカード（押せるものの先頭）。なければ「決定」
    Button PadFirstFocus()
    {
        FormationPieceButton[] list = page == 1 ? paletteButtons : forgeCards;
        foreach (FormationPieceButton b in list)
        {
            if (b != null && b.Button != null && b.Button.interactable && b.gameObject.activeInHierarchy) return b.Button;
        }
        return nextButton;
    }

    // パッドの A。範囲選択のモードでマスを押したときだけ、ドラッグの代わりをする（1 回目で始まり、2 回目で決める）
    bool PadPress(Button b)
    {
        if (page != 1 || editor.Mode != FormationMode.Range) return false;
        FormationCell cell = System.Array.Find(cells, c => c.Button == b);
        if (cell == null) return false;
        FormationSquare sq = new FormationSquare(cell.X, cell.Y);
        if (!padRange)
        {
            padRange = true;
            dragFrom = dragTo = sq;
        }
        else
        {
            FormationSquare a = dragFrom.Value;
            padRange = false;
            dragFrom = dragTo = null;
            editor.SelectRange(a.x, a.y, sq.x, sq.y);
        }
        RuntimeUi.ClearUiSelection();
        Refresh();
        return true;
    }

    // 範囲選択：自陣のマスの上で押すと始まり、押している間は指しているマスまでの長方形が光り、離すと範囲を選ぶ（押して離すだけなら 1×1）
    void UpdateRangeDrag()
    {
        if (page != 1 || editor.Mode != FormationMode.Range)
        {
            dragFrom = dragTo = null;
            padRange = false;
            return;
        }
        if (padRange && dragFrom.HasValue)
        {
            // パッドの範囲選択中：パッドで選んでいるマスまでを光らせる（マス以外を選んでいる間はそのまま）
            FormationCell c = pad != null && pad.Focused != null ? System.Array.Find(cells, x => x.Button == pad.Focused) : null;
            if (c != null && (c.X != dragTo.Value.x || c.Y != dragTo.Value.y))
            {
                dragTo = new FormationSquare(c.X, c.Y);
                Refresh();
            }
            return;
        }
        Pointer p = Pointer.current;
        if (p == null) return;
        Vector2 pos = p.position.ReadValue();
        if (p.press.wasPressedThisFrame && !RulesOverlayView.IsBlockingInput)
        {
            FormationCell c = CellAtScreen(pos);
            if (c != null)
            {
                dragFrom = dragTo = new FormationSquare(c.X, c.Y);
                Refresh();
            }
        }
        else if (dragFrom.HasValue && p.press.isPressed)
        {
            FormationCell c = CellAtScreen(pos);
            if (c != null && (c.X != dragTo.Value.x || c.Y != dragTo.Value.y))
            {
                dragTo = new FormationSquare(c.X, c.Y);
                Refresh();
            }
        }
        else if (dragFrom.HasValue)
        {
            FormationSquare a = dragFrom.Value, b = dragTo.Value;
            dragFrom = dragTo = null;
            editor.SelectRange(a.x, a.y, b.x, b.y);
            Refresh();
        }
    }

    // 画面の位置にある自陣のマス（なければ null）
    FormationCell CellAtScreen(Vector2 screen)
    {
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        foreach (FormationCell c in cells)
        {
            if (!BoardZones.IsOwnZone(PlayerType.Player1, c.X)) continue;
            if (RectTransformUtility.RectangleContainsScreenPoint(c.Rect, screen, cam)) return c;
        }
        return null;
    }

    // 選んでいるマス・範囲をゆっくり明滅させる（Prototype の cellSel）
    void PulseSelection()
    {
        if (page != 1) return;
        float t = 0.55f + 0.45f * Mathf.PingPong(Time.unscaledTime / 0.55f, 1f);
        foreach (FormationCell cell in cells)
        {
            Color? lit = HighlightOf(cell.X, cell.Y);
            if (lit.HasValue) cell.Image.color = Color.Lerp(CellOwn, lit.Value, t);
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

    List<RaidPlacement> formation => editor.Formation;

    RaidFormation CurrentSetup => new RaidFormation { pieces = formation, forgePicks = picks };

    // ① の検査（錬成駒の分を除く）
    List<string> PlacementErrors(out int cost)
    {
        return RaidRules.Validate(new RaidFormation { pieces = formation }, def, out cost);
    }

    // オリジナル駒の説明（錬成のレシピの説明。Prototype の origDesc）。ボスの駒は、カードを押したとき（boss）にその駒の説明だけを出す
    static string OriginalPieceNotes(PieceType? boss)
    {
        ForgeRecipeBook book = ForgeRecipeBook.LoadDefault();
        if (book == null) return "";
        StringBuilder sb = new StringBuilder();
        foreach (ForgeRecipe r in book.recipes)
        {
            if (r == null || string.IsNullOrEmpty(r.description)) continue;
            if (boss.HasValue ? r.pieceType != boss.Value : PieceRules.IsBossPiece(r.pieceType)) continue;
            sb.Append(string.IsNullOrEmpty(r.label) ? PieceNames.Full(r.pieceType) : r.label).Append('：').Append(r.description).Append('\n');
        }
        return sb.ToString().TrimEnd();
    }

    // ------------------------------------------------------------
    //  操作
    // ------------------------------------------------------------

    void SelectPiece(PieceType type)
    {
        if (page != 1) return;
        editor.Select(type);
        AfterEdit();
    }

    void ClickCell(int x, int y)
    {
        if (page != 1 || editor.Mode == FormationMode.Range) return; // 範囲選択は押して離したとき（UpdateRangeDrag）
        editor.TapCell(x, y);
        AfterEdit();
    }

    void ToggleMode(FormationMode mode)
    {
        if (page != 1) return;
        editor.ToggleMode(mode);
        dragFrom = dragTo = null;
        padRange = false;
        AfterEdit();
    }

    void RemovePieces()
    {
        if (page != 1) return;
        editor.Remove();
        AfterEdit();
    }

    void AutoPlace()
    {
        editor.Replace(RaidRules.AutoFormation(def), "おまかせ配置にしました（本将棋の初期配置から、コストの上限に入る駒）。");
        AfterEdit();
    }

    void Clear()
    {
        editor.Replace(new List<RaidPlacement>(), "すべての駒を外しました。");
        AfterEdit();
    }

    // 初期配置に入った種類は錬成駒から外す（枠を空ける）
    void AfterEdit()
    {
        notice = "";
        picks = RaidRules.PrunedForgePicks(formation, picks, def);
        RuntimeUi.ClearUiSelection();
        Refresh();
    }

    void ToggleForge(PieceType type)
    {
        if (page != 2) return;
        notice = "";
        bool refused = false;
        if (forgeDescription != null) forgeDescription.text = OriginalPieceNotes(PieceRules.IsBossPiece(type) ? type : (PieceType?)null);
        if (RaidRules.AutoForgeTypes(formation, def).Contains(type))
        {
            notice = def.IsFortress ? $"{PieceNames.Full(type)}は{def.Name}では最初から錬成できます（選ばなくてよい）。"
                                    : $"{PieceNames.Full(type)}は初期配置にあるので、選ばなくても自動で錬成できます。";
            refused = true;
        }
        else if (picks.Contains(type)) picks.Remove(type);
        else if (picks.Count >= def.ForgeSlots)
        {
            notice = $"錬成枠がいっぱいです（{def.ForgeSlots} 種まで）。選んでいる駒を押して外してから選んでください。";
            refused = true;
        }
        else picks.Add(type);
        if (refused)
        {
            FormationPieceButton card = System.Array.Find(forgeCards, c => c.Type == type);
            if (card != null) ((RectTransform)card.transform).DOPunchAnchorPos(new Vector2(10f, 0f), 0.35f, 10, 0.5f).SetLink(card.gameObject);
        }
        RuntimeUi.ClearUiSelection();
        Refresh();
    }

    void Next()
    {
        if (leaving) return;
        RuntimeUi.ClearUiSelection();
        if (page == 1)
        {
            if (PlacementErrors(out _).Count > 0)
            {
                notice = "編成に問題があります（下の × を直してください）。";
                Refresh();
                return;
            }
            if (editing == RaidEditTarget.Placement)
            {
                // 最終確認から初期配置を直しに来た：錬成駒のページはとばして、最終確認へ戻る
                Commit();
                return;
            }
            page = 2;
            editor.Deselect();
            dragFrom = dragTo = null;
            padRange = false;
            notice = "";
            Refresh();
            RefocusPad();
            return;
        }
        Commit();
    }

    // 編成を決めて、魔法スキルの編成の画面へ（最終確認から直しに来たときは最終確認へ）
    void Commit()
    {
        RaidFormation setup = CurrentSetup;
        List<string> errors = RaidRules.Validate(setup, def, out _);
        if (errors.Count > 0)
        {
            notice = errors[0];
            Refresh();
            return;
        }
        MatchSetup.SetBossRaid(def.Id, setup);
        MatchSetup.RaidReturnToReview = editing != RaidEditTarget.None;
        leaving = true;
        SceneTransition.Load(SceneNames.Organization);
    }

    void Back()
    {
        if (leaving) return;
        RuntimeUi.ClearUiSelection();
        if (editing != RaidEditTarget.None)
        {
            // 最終確認から直しに来た：変えずに最終確認へ戻る（前に決めた編成は MatchSetup に入ったまま）
            MatchSetup.RaidReturnToReview = true;
            leaving = true;
            SceneTransition.Load(SceneNames.Organization);
            return;
        }
        if (page == 2 && !def.NoPlacement)
        {
            page = 1;
            notice = "";
            Refresh();
            RefocusPad();
            return;
        }
        // 途中の編成も覚えておく（正しい編成のときだけ。ボス選択から戻ってきたときに続きから）
        if (RaidRules.IsValid(CurrentSetup, def)) MatchSetup.RememberFormation(def.Id, CurrentSetup);
        leaving = true;
        SceneTransition.Load(SceneNames.BossSelect);
    }

    // ページを切り替えたとき、パッドで操作していれば、新しいページの最初のボタンを選び直す
    // （「決定」を A で押したあとに選んだままだと、続けて A を押しただけで先へ進んでしまうので）
    void RefocusPad()
    {
        if (pad != null && pad.Focused != null) pad.Focus(PadFirstFocus());
    }

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    void Refresh()
    {
        titleText.text = $"討伐任務：{def.NameWithLevel(def.Level)}　{(page == 1 ? "駒の編成と配置" : "錬成駒")}";
        stepText.text = editing != RaidEditTarget.None ? "最終確認から変更" : page == 1 ? "STEP 2 / 3" : "STEP 2 / 3（錬成駒）";
        guideText.text = def.IsSkyFort
            ? $"{def.Name}には王将 1 枚で乗り込みます（初期配置はありません）。魔法と錬成は最初から使えます。歩と狙撃手はいつでも錬成できます。ほかに錬成できる駒を {def.ForgeSlots} 種まで選んでください（選ばなくてもよい）。床の外は空：翼のない駒は入れません（鳥は飛べます）。"
            : def.IsMoon
            ? $"{def.Name}には王将 1 枚で乗り込みます（初期配置はありません）。魔法と錬成は最初から使えます。歩と狙撃手はいつでも錬成できます。ほかに錬成できる駒を {def.ForgeSlots} 種まで選んでください（選ばなくてもよい）。"
            : def.IsFortress
            ? $"{def.Name}には王将 1 枚で乗り込みます（初期配置はありません）。歩と狙撃手は最初から錬成できます（錬成は第 {FortressRules.ForgeFloor} 階層から）。ほかに錬成できる駒を {def.ForgeSlots} 種まで選んでください（選ばなくてもよい）。"
            : def.KingOnlyStart
            ? $"{def.Name}には王将 1 枚で挑みます（初期配置はありません）。対局中にエナジーで錬成できる駒を {def.ForgeSlots} 種まで選んでください（選ばなくてもよい）。{(def.HasSky ? "中立陣地と敵陣は空：鳥は空を飛べます。ほかの駒は味方の陣地にだけ置けます。" : "")}"
            : page == 1
            ? $"駒ごとのコストの合計が {def.CostLimit} 以下になるように、自陣（手前 3 段）に駒を並べてください。王将は必ず 1 枚（コスト 0・HP {def.KingMaxHits}）。火薬・狙撃手・鳥も置けます。{(def.HasSky ? "中立陣地と敵陣は空：鳥と、魔法「翼」の王将だけが飛んで行けます。" : "")}"
            : $"初期配置に置いた駒の種類（王将を除く）は、対局中にエナジーで自動で錬成できます。それ以外の駒の種類から、錬成できる駒を {def.ForgeSlots} 種まで選んでください（選ばなくてもよい。1 種につき枠 1 つ）。";
        placePage.SetActive(page == 1);
        forgePage.SetActive(page == 2);

        int cost;
        List<string> errors = PlacementErrors(out cost);
        if (page == 1) RefreshPlacePage(cost, errors);
        else RefreshForgePage();

        if (editing != RaidEditTarget.None)
        {
            backLabel.text = "◀ 変更せずに最終確認へ";
            nextLabel.text = "決定 ▶ 最終確認へ";
        }
        else
        {
            backLabel.text = page == 1 || def.NoPlacement ? "◀ ボス選択に戻る" : "◀ 配置に戻る";
            nextLabel.text = page == 1 ? "決定 ▶ 錬成駒へ" : "決定 ▶ 魔法スキルへ";
        }
        nextButton.interactable = errors.Count == 0;
    }

    void RefreshPlacePage(int cost, List<string> errors)
    {
        // 盤（選んでいるマス・範囲は PulseSelection が光らせる）
        foreach (FormationCell cell in cells)
        {
            int x = cell.X, y = cell.Y;
            bool own = BoardZones.IsOwnZone(PlayerType.Player1, x);
            bool boss = x >= def.StartX && x < def.StartX + def.H && y >= def.StartY && y < def.StartY + def.W;
            RaidPlacement f = own ? editor.At(x, y) : null;
            Color? lit = own ? HighlightOf(x, y) : null;
            cell.Image.color = boss ? CellBoss : !own ? CellOther : lit.HasValue ? lit.Value : f != null ? Color.Lerp(CellOwn, Color.white, 0.12f) : CellOwn;
            cell.Label.text = f != null ? PieceNames.Short(f.type) : "";
            cell.Label.color = f != null && f.type == RaidRules.KingType ? RuntimeUi.Hex(0xffd54a) : PieceColor;
        }

        // 駒のボタン：選んでいる駒は赤。置いている枚数（×n）。範囲選択の間は王将を押せない
        foreach (FormationPieceButton b in paletteButtons)
        {
            bool on = editor.Selected.HasValue && editor.Selected.Value == b.Type;
            int n = editor.CountOf(b.Type);
            b.Image.color = on ? ButtonOn : ButtonOff;
            b.Button.interactable = editor.CanSelect(b.Type);
            b.Label.text = $"<size=170%>{PieceNames.Short(b.Type)}</size>{(n > 0 ? $"<size=90%> ×{n}</size>" : "")}\n<size=80%>コスト {RaidRules.TeamCost(b.Type)}</size>";
        }
        // モードのボタン（オンのものは黄色）・「外す」
        RuntimeUi.PaintChoice(placeManyButton, editor.Mode == FormationMode.PlaceMany, false);
        RuntimeUi.PaintChoice(removeManyButton, editor.Mode == FormationMode.RemoveMany, false);
        RuntimeUi.PaintChoice(rangeButton, editor.Mode == FormationMode.Range, false);
        if (removeButton != null) removeButton.interactable = editor.CanRemove;

        bool over = cost > def.CostLimit;
        costText.text = $"チームコスト <color={(over ? "#FF5252" : "#FFFFFF")}>{cost}</color> / {def.CostLimit}　　駒 {formation.Count} 枚";
        StringBuilder sb = new StringBuilder();
        foreach (string e in errors) sb.Append("× ").Append(e).Append('\n');
        errorText.text = sb.ToString().TrimEnd();
        opText.text = !string.IsNullOrEmpty(notice) ? notice : editor.GuideText();
    }

    void RefreshForgePage()
    {
        HashSet<PieceType> auto = RaidRules.AutoForgeTypes(formation, def);
        foreach (FormationPieceButton card in forgeCards)
        {
            RaidForgeOption? recipe = RaidRules.ForgeRecipeOf(card.Type);
            if (!recipe.HasValue) continue;
            RaidForgeOption o = recipe.Value;
            bool isAuto = auto.Contains(card.Type);
            bool on = picks.Contains(card.Type);
            card.Image.color = isAuto ? new Color(0.14f, 0.2f, 0.16f, 1f) : on ? ButtonOn : ButtonOff;
            card.Outline.effectColor = on ? RuntimeUi.ArcadeYellow : isAuto ? new Color(0.41f, 0.94f, 0.68f, 0.6f) : new Color(1f, 1f, 1f, 0.5f);
            card.Outline.effectDistance = on ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
            string autoText = def.IsFortress ? "最初から錬成できる" : "初期配置にある：自動で錬成可";
            string status = isAuto ? $"<color=#69F0AE>{autoText}</color>" : on ? "<color=#FFD54A>★ 選択中（枠 1 つ）</color>" : "<color=#9E9E9E>押して選ぶ</color>";
            card.Label.text = $"<size=130%>{PieceNames.Full(card.Type)}</size>\n<color=#FFD54A>錬成 {o.Cost} エナジー</color>\n<size=80%>{status}</size>";
        }
        List<string> names = new List<string>();
        List<PieceType> usable = RaidRules.ForgeRecipes(CurrentSetup, def).ConvertAll(o => o.Type);
        foreach (PieceType t in RaidRules.InForgePickOrder(usable)) names.Add($"{PieceNames.Full(t)}（{RaidRules.ForgeRecipeOf(t).Value.Cost}）");
        forgeSummary.text = $"錬成枠 {picks.Count} / {def.ForgeSlots}\n錬成できる駒：{(names.Count > 0 ? string.Join("・", names) : "なし")}";
        string op = !string.IsNullOrEmpty(notice) ? notice
            : picks.Count < def.ForgeSlots ? $"▶錬成したい駒を押して選んでください（あと {def.ForgeSlots - picks.Count} 種）。選んだ駒をもう一度押すと外せます。"
            : "▶錬成枠はいっぱいです。選び直すときは、選んでいる駒を押して外してください。";
        if (forgeOpText != null) forgeOpText.text = op;
        else opText.text = op;
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// 王将の直接操作（討伐任務。SeatKeys.DirectKing）。GameSystem の続き（partial）。
//
//  ・プレイヤーが動かすのは王将だけ（王将以外の自分の駒は味方の CPU が動かす。GameSystem.Cpu.cs）。
//    カーソルで王将を選んで行き先を選ぶのではなく、左スティック・十字キー（キーボードは W・A・S・D／矢印。同時押しで斜め）を
//    倒した向き（斜めを含む 8 方向）へ王将が 1 マスずつ動く。倒し続けると、連打の間隔（PieceCooldownSec）が過ぎるたびに続けて動く。
//    斜めの先へ行けなければ、縦・横の向きを試す。王将の見た目は、1 マスを間隔の秒数で等速に滑らせる（続けて動くと途切れずに進む）
//  ・Y（キーボード H）：錬成メニュー。LB・RB（← →）で錬成する駒を選び、A（F）で決定 → カーソルで盤全体からマスを選び、A で置く
//    （「錬成」と「打つ」の 2 つの行動を続けて入れる。置けるマスは光る。B で駒の選び直し）。もう一度 Y で閉じる
//  ・X（キーボード E）：魔法メニュー。LB・RB で魔法を選び、A で決定 → 対象を選ぶ魔法は、カーソルで盤全体からマスを選んで A
//    （使える範囲のマスだけ選べる。範囲の向きは LB・RB）。対象を選ばない魔法は、決定するとすぐ発動。B で魔法の選び直し。もう一度 X で閉じる
//  ・メニューの駒・魔法はコストの安い順に並べる（LB で左＝安いほう、RB で右＝高いほう。端では止まる）。開くたびにいちばん安いものから選ぶ。
//    選んでいるものは王将の上の選ぶ帯（DirectMenuPickerView）の真ん中に出し、説明は画面の左下（魔法）・右下（錬成）の欄に出す（RaidLoadoutView）
//  ・メニューを開いている間（マスを選んでいる間も）は、王将は動かない。カーソルはマスを選ぶときだけ出す
//  ・キーボードの錬成のキー（Z・X …）はその駒の置き場所の選択へ、魔法のキー（1〜5）はその魔法へ直接進む。View（Q）で時間停止の解除
//  ・行動はほかの操作と同じく Dispatch で入れる（棋譜・再生・盤面のシミュレーションの照合はそのまま）
public partial class GameSystem
{
    const float DirectCursorRepeatDelay = 0.3f;     // カーソル：倒し続けたとき、繰り返し始めるまでの秒数
    const float DirectCursorRepeatInterval = 0.09f; // カーソル：繰り返しの間隔（秒）

    // 席 s が王将を直接動かす席か（討伐任務の王将だけ操作。棋譜の再生などで席が Controller に任されている間は違う）
    bool UsesDirectKing(InputSeat s)
    {
        if (s == null || !s.Owner.HasValue || s.Keys == null || !s.Keys.DirectKing) return false;
        if (!IsRealtime || !UsesAllyCpu) return false;
        return seatControllers[(int)s.Owner.Value] == null;
    }

    // カーソルを GameSystem が動かすか（王将の直接操作。GameCursor は自分では動かない）
    public bool DrivesCursor(InputSeat s) => UsesDirectKing(s);

    // 王将の直接操作の王将の移動を、等速で滑らせるか（続けて動かしたとき途切れずに進むように。着地の演出も出さない）
    bool GlidesKing(GamePiece piece)
    {
        return piece != null && piece.type == PieceType.King && IsRealtime && realtimeSeats != null && UsesAllyCpu
            && SeatOf(piece.player).Keys.DirectKing;
    }

    // 王将が 1 マス滑る秒数（連打の間隔と同じ。倒し続けたときに、次の移動がちょうど続く）
    float KingGlideSec => Mathf.Max(0.12f, MatchPolicy.TicksToSec(Policy.PieceCooldownTicks));

    // 操作中の席の錬成メニューで選んでいるレシピの番号（ForgeRecipes の番号。メニューを開いていなければ -1。一覧・選ぶ帯の印）
    public int FocusForgeMenuIndex
    {
        get
        {
            InputSeat s = Seat;
            if (!UsesDirectKing(s)) return -1;
            if (s.Menu == DirectMenu.Forge) return ValidRecipeIndex(s.MenuForgeIndex);
            if (s.Menu == DirectMenu.ForgePlace) return RecipeIndexOf(s.PlacingRecipe);
            return -1;
        }
    }

    // 操作中の席の魔法メニューで選んでいる枠の番号（編成の枠の番号。メニューを開いていなければ -1。一覧・選ぶ帯の印）
    public int FocusSkillMenuIndex
    {
        get
        {
            InputSeat s = Seat;
            if (!UsesDirectKing(s) || s.Menu != DirectMenu.Magic) return -1;
            return ValidSkillSlot(GetSkillDeck(s.Owner.Value), s.MenuSkillIndex);
        }
    }

    // 王将の直接操作のメニューを開いているか（マスを選んでいる間も。王将は動かない）
    public bool IsDirectMenuOpen => UsesDirectKing(Seat) && (Seat.Menu != DirectMenu.None || targetSelection != null);

    // 操作中の席が開いているメニュー（王将の直接操作でなければ None。マスを選んでいる間は ForgePlace・Magic のまま）
    public DirectMenu FocusDirectMenu
    {
        get
        {
            InputSeat s = Seat;
            return UsesDirectKing(s) ? s.Menu : DirectMenu.None;
        }
    }

    // 王将の上の選ぶ帯を出すか：錬成・魔法のメニューで駒・魔法を選んでいる間（置くマス・対象のマスを選んでいる間は出さない）
    public bool IsDirectPickerOpen
    {
        get
        {
            DirectMenu m = FocusDirectMenu;
            return (m == DirectMenu.Forge || m == DirectMenu.Magic) && targetSelection == null;
        }
    }

    // 操作中の席の王将（王将の直接操作でなければ null。選ぶ帯を王将の上に出すのに使う）
    public GamePiece FocusDirectKing
    {
        get
        {
            InputSeat s = Seat;
            return UsesDirectKing(s) ? DirectKingOf(s.Owner.Value) : null;
        }
    }

    // 操作中の席が今 recipe を錬成できるか（ルールの分：エナジーなど。一覧・選ぶ帯の地の色。操作中かどうかは見ない）
    // （要塞：その駒が持ち駒にあれば、錬成せずに置けるので使える）
    public bool IsForgeUsable(ForgeRecipe recipe) => recipe != null && FindRecipe(recipe.pieceType) == recipe && (FortressHandOf(FocusSide, recipe) > 0 || !IsForgeBlocked(FocusSide, recipe));

    // 操作中の席が今 skill を使えるか（ルールの分：エナジー・効果の対象・超常魔法の解放など。一覧・選ぶ帯の地の色）
    public bool IsSkillUsable(SkillDefinition skill) => skill != null && CanUseSkill(FocusSide, skill);

    // 錬成できない・魔法を使えない理由（できるなら null。説明欄に出す）
    public string ForgeBlockReasonOf(ForgeRecipe recipe) => recipe == null ? "錬成できない駒です" : PlaceBlockReason(FocusSide, recipe);

    // 要塞：操作中の席の持ち駒にある recipe の駒の数（要塞でなければ 0。一覧に「持ち駒 ×N」と出す）
    public int FocusHandCountOf(ForgeRecipe recipe) => FortressHandOf(FocusSide, recipe);

    // 要塞：owner の持ち駒にある recipe の駒の数。あれば錬成せずに持ち駒から置く（エナジーも錬成の封印も関係ない。要塞でなければ 0）
    int FortressHandOf(PlayerType owner, ForgeRecipe recipe)
    {
        if (recipe == null || !IsFortress) return 0;
        Player p = PlayerOf(owner);
        return p != null && p.Hand.TryGetValue(recipe.pieceType, out int n) ? n : 0;
    }

    // recipe の駒を置けない理由（置けるなら null）：持ち駒にあれば置ける（要塞）。なければ錬成できない理由
    string PlaceBlockReason(PlayerType owner, ForgeRecipe recipe)
    {
        return FortressHandOf(owner, recipe) > 0 ? null : ForgeBlockReason(owner, recipe);
    }
    public string SkillBlockReasonOf(SkillDefinition skill) => SkillBlockReason(FocusSide, skill);

    // 錬成の i 番目のレシピのキーボードのキー（パッドの案内のときは ""。一覧の行に小さく出す）
    public string ForgeHotkeyLabel(int index)
    {
        SeatKeys k = Seat.Keys;
        return k == null || k.ShowsPad ? "" : SeatKeys.Label(k.Forge ?? ForgeKeys, index);
    }

    // 錬成できる駒の番号（ForgeRecipes の番号）を、コストの安い順に into へ入れる（同じコストは元の順。メニュー・一覧・選ぶ帯の並び）
    public void GetForgeMenuOrder(List<int> into)
    {
        IReadOnlyList<ForgeRecipe> recipes = ForgeRecipes;
        into.Clear();
        for (int i = 0; i < recipes.Count; i++)
        {
            if (recipes[i] != null) into.Add(i);
        }
        // 挿入ソート（安定。数は多くて 11）
        for (int i = 1; i < into.Count; i++)
        {
            int v = into[i];
            int j = i - 1;
            while (j >= 0 && recipes[into[j]].cost > recipes[v].cost)
            {
                into[j + 1] = into[j];
                j--;
            }
            into[j + 1] = v;
        }
    }

    // owner の編成の魔法の枠の番号（空の枠を除く）を、コストの安い順に into へ入れる（同じコストは枠の順）
    public void GetSkillMenuOrder(PlayerType owner, List<int> into)
    {
        into.Clear();
        SkillDeck deck = GetSkillDeck(owner);
        if (deck == null || deck.skills == null) return;
        List<SkillDefinition> skills = deck.skills;
        for (int i = 0; i < skills.Count; i++)
        {
            if (skills[i] != null) into.Add(i);
        }
        for (int i = 1; i < into.Count; i++)
        {
            int v = into[i];
            int j = i - 1;
            while (j >= 0 && skills[into[j]].cost > skills[v].cost)
            {
                into[j + 1] = into[j];
                j--;
            }
            into[j + 1] = v;
        }
    }

    // メニューの並び（コストの安い順）の作業用（メインスレッドだけで使う）
    static readonly List<int> menuOrderBuffer = new List<int>();

    // order の中で current から step（-1・+1）だけ進めたもの。端では止まる（反対の端へは回らない）。current が order になければ先頭（いちばん安いもの）
    static int StepInOrder(List<int> order, int current, int step)
    {
        if (order.Count == 0) return -1;
        int pos = order.IndexOf(current);
        if (pos < 0) return order[0];
        return order[Mathf.Clamp(pos + step, 0, order.Count - 1)];
    }

    int ValidRecipeIndex(int index)
    {
        IReadOnlyList<ForgeRecipe> recipes = ForgeRecipes;
        return index >= 0 && index < recipes.Count && recipes[index] != null ? index : -1;
    }

    static int ValidSkillSlot(SkillDeck deck, int slot)
    {
        return deck != null && deck.skills != null && slot >= 0 && slot < deck.skills.Count && deck.skills[slot] != null ? slot : -1;
    }

    int RecipeIndexOf(ForgeRecipe recipe)
    {
        if (recipe == null) return -1;
        IReadOnlyList<ForgeRecipe> recipes = ForgeRecipes;
        for (int i = 0; i < recipes.Count; i++)
        {
            if (recipes[i] == recipe) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------
    //  入力（HandleTurnUpdate から。席の入力を処理している間だけ）
    // ------------------------------------------------------------

    void HandleDirectKingInput()
    {
        InputSeat s = Seat;
        SeatKeys k = s.Keys;

        // 魔法の対象を選んでいる（魔法メニューから・魔法のキー・スキルボタンから）
        if (targetSelection != null)
        {
            SetDirectCursorVisible(s, true);
            DriveDirectCursor(s);
            HandleDirectTargetSelection(s);
            return;
        }

        switch (s.Menu)
        {
            case DirectMenu.ForgePlace:
                HandleForgePlacement(s);
                return;
            case DirectMenu.Forge:
                HandleForgeMenu(s);
                return;
            case DirectMenu.Magic:
                HandleMagicMenu(s);
                return;
        }

        // メニューなし：王将を動かす
        SetDirectCursorVisible(s, false);
        if (k.IsPressed(SeatAction.ForgeMenu))
        {
            OpenForgeMenu(s);
            return;
        }
        if (k.IsPressed(SeatAction.MagicMenu))
        {
            OpenMagicMenu(s);
            return;
        }
        if (k.IsPressed(SeatAction.Release) && CanReleaseTimeStop)
        {
            ReleaseTimeStop(); // 時間停止の「解除」（View・Q）
            return;
        }
        int skillKey = k.SkillPressedIndex();
        if (skillKey >= 0)
        {
            // 魔法のキー（1〜5・RT ＋ A・B・X・Y・RB）：メニューを通さずにその魔法へ
            UseSkill(s.Owner.Value, skillKey);
            if (targetSelection != null) BeginDirectTargeting(s);
            UpdateActivePlayerSkillUI();
            return;
        }
        int forgeKey = ForgeKeyPressedIndex(k);
        if (forgeKey >= 0)
        {
            // 錬成のキー（Z・X …）：メニューを通さずにその駒の置き場所の選択へ
            BeginForgePlacement(s, ForgeRecipes[forgeKey]);
            return;
        }
        MoveKingByInput(s);
    }

    // キーボードの錬成のキーのうち、このフレームに押されたもの（レシピの番号。なければ -1）
    static int ForgeKeyPressedIndex(SeatKeys k, IReadOnlyList<ForgeRecipe> recipes)
    {
        Key[] keys = k.Forge ?? ForgeKeys;
        for (int i = 0; i < recipes.Count && i < keys.Length; i++)
        {
            if (recipes[i] != null && SeatKeys.Pressed(keys[i])) return i;
        }
        return -1;
    }

    int ForgeKeyPressedIndex(SeatKeys k) => ForgeKeyPressedIndex(k, ForgeRecipes);

    // メニューの中で選ぶ向き（LB・← ・↑ は前、RB・→・↓ は次。-1・0・+1）
    static int MenuStep(SeatKeys k)
    {
        if (k.IsPressed(SeatAction.MenuPrev) || k.IsPressed(SeatAction.Left) || k.IsPressed(SeatAction.Up)) return -1;
        if (k.IsPressed(SeatAction.MenuNext) || k.IsPressed(SeatAction.Right) || k.IsPressed(SeatAction.Down)) return 1;
        return 0;
    }

    // ------------------------------------------------------------
    //  王将の移動
    // ------------------------------------------------------------

    // 倒している向きへ王将を 1 マス動かす（動けるときだけ。行動は次の tick の頭で実行される）
    void MoveKingByInput(InputSeat s)
    {
        Vector2Int dir = s.Keys.HeldDir8();
        if (dir == Vector2Int.zero) return;
        PlayerType me = s.Owner.Value;
        GamePiece king = DirectKingOf(me);
        if (king == null) return;
        if (Policy.IsCoolingDown(king) || IsFrozenInTimeStop(king) || HasQueuedMoveOf(me, king)) return;

        // 画面の向き（右 +x・上 +y）→ 盤の向き（段 x は上が +、筋 y は右が +。合戦将棋型は盤を回さない）
        int dx = dir.y, dy = dir.x;
        if (TryStepKing(king, dx, dy)) return;
        if (dx != 0 && dy != 0)
        {
            // 斜めの先へ行けない（盤の端・自分の駒・壁など）：縦、横の順に試して、壁に沿って滑るように動く
            if (TryStepKing(king, dx, 0)) return;
            TryStepKing(king, 0, dy);
        }
    }

    bool TryStepKing(GamePiece king, int dx, int dy)
    {
        int tx = king.X + dx, ty = king.Y + dy;
        if (!BoardCells.InBounds(tx, ty) || !CanPieceMoveTo(king, tx, ty)) return false;
        return Dispatch(MatchAction.Move(new Vector2Int(king.X, king.Y), new Vector2Int(tx, ty), false));
    }

    // owner の王将（盤上。なければ null）
    GamePiece DirectKingOf(PlayerType owner)
    {
        if (gameBoard == null) return null;
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                GamePiece p = gameBoard.GetPieceAt(x, y);
                if (p != null && p.player == owner && p.type == PieceType.King) return p;
            }
        }
        return null;
    }

    // owner が piece を動かす行動を、もうキューに入れたか（次の tick を待っている間に、同じ王将の移動を重ねて入れない）
    bool HasQueuedMoveOf(PlayerType owner, GamePiece piece)
    {
        foreach (QueuedAction q in realtimeQueue)
        {
            if (q.Owner != owner || q.From != null || q.Action == null) continue;
            if (q.Action.type == MatchActionType.Move && q.Action.from.x == piece.X && q.Action.from.y == piece.Y) return true;
        }
        return false;
    }

    // ------------------------------------------------------------
    //  カーソル（マスを選ぶときだけ出す。斜めにも動く）
    // ------------------------------------------------------------

    static void SetDirectCursorVisible(InputSeat s, bool visible)
    {
        if (s.Cursor != null) s.Cursor.SetVisible(visible);
    }

    // カーソルを王将のマスに置く（マスを選び始めるとき）。倒したままの向きは、繰り返しの待ちから始める
    void PlaceDirectCursorAtKing(InputSeat s)
    {
        if (s.Cursor == null) return;
        GamePiece king = DirectKingOf(s.Owner.Value);
        if (king != null) s.Cursor.SetPosition(king.X, king.Y);
        s.CursorHeldDir = s.Keys.HeldDir8();
        s.CursorRepeatAt = Time.unscaledTime + DirectCursorRepeatDelay;
        SetDirectCursorVisible(s, true);
        MarkSelectionsDirty();
    }

    // 倒している向きへカーソルを動かす（倒した瞬間に 1 回、倒し続けると少し待ってから繰り返す）。動いたら true
    bool DriveDirectCursor(InputSeat s)
    {
        if (s.Cursor == null) return false;
        Vector2Int dir = s.Keys.HeldDir8();
        float now = Time.unscaledTime;
        bool fire = false;
        if (dir != s.CursorHeldDir)
        {
            s.CursorHeldDir = dir;
            if (dir != Vector2Int.zero)
            {
                fire = true;
                s.CursorRepeatAt = now + DirectCursorRepeatDelay;
            }
        }
        else if (dir != Vector2Int.zero && now >= s.CursorRepeatAt)
        {
            fire = true;
            s.CursorRepeatAt = now + DirectCursorRepeatInterval;
        }
        if (!fire) return false;
        int x = s.Cursor.X, y = s.Cursor.Y;
        s.Cursor.SetPosition(x + dir.y, y + dir.x); // 盤の端では、はみ出す向きだけ止まる
        if (s.Cursor.X == x && s.Cursor.Y == y) return false;
        MarkSelectionsDirty();
        return true;
    }

    // ------------------------------------------------------------
    //  錬成メニュー（Y）→ 置くマスを選ぶ
    // ------------------------------------------------------------

    // 錬成メニューを開く：いちばん安い駒を選んだところから始める
    void OpenForgeMenu(InputSeat s)
    {
        GetForgeMenuOrder(menuOrderBuffer);
        if (menuOrderBuffer.Count == 0)
        {
            SetDirectStatus("【錬成】 錬成できる駒がありません");
            return;
        }
        s.MenuForgeIndex = menuOrderBuffer[0];
        s.Menu = DirectMenu.Forge;
        s.PlacingRecipe = null;
        ClearDirectPlacement(s);
        SetDirectCursorVisible(s, false);
        ShowForgeMenuPrompt(s);
    }

    void HandleForgeMenu(InputSeat s)
    {
        SeatKeys k = s.Keys;
        SetDirectCursorVisible(s, false);
        if (k.IsPressed(SeatAction.ForgeMenu) || CancelPressed())
        {
            CloseDirectMenu(s);
            return;
        }
        if (k.IsPressed(SeatAction.MagicMenu))
        {
            OpenMagicMenu(s); // 魔法メニューへ切り替え
            return;
        }
        int step = MenuStep(k);
        if (step != 0)
        {
            // コストの安い順に 1 つ左（LB）・右（RB）へ。端では止まる
            GetForgeMenuOrder(menuOrderBuffer);
            int i = StepInOrder(menuOrderBuffer, s.MenuForgeIndex, step);
            if (i >= 0 && i != s.MenuForgeIndex)
            {
                s.MenuForgeIndex = i;
                ShowForgeMenuPrompt(s);
            }
        }
        if (OkPressed())
        {
            int i = ValidRecipeIndex(s.MenuForgeIndex);
            if (i >= 0) BeginForgePlacement(s, ForgeRecipes[i]);
        }
    }

    // 選んでいる駒の名前と、決められないときの理由（駒の説明・操作は選ぶ帯と右下の説明欄に出る）
    void ShowForgeMenuPrompt(InputSeat s)
    {
        int i = ValidRecipeIndex(s.MenuForgeIndex);
        if (i < 0) return;
        ForgeRecipe r = ForgeRecipes[i];
        SeatKeys k = s.Keys;
        string reason = PlaceBlockReason(s.Owner.Value, r);
        int hand = FortressHandOf(s.Owner.Value, r);
        string price = hand > 0 ? $"持ち駒 ×{hand}" : $"{r.cost} Pt";
        SetDirectStatus($"【錬成：駒を選ぶ】 {r.label}（{price}）{(reason != null ? $"　× {reason}" : "")}\n" +
                        $"{k.MenuCycleLabel}：選ぶ ／ {k.LabelOf(SeatAction.Ok)}：置く場所へ ／ {k.LabelOf(SeatAction.ForgeMenu)}・{k.LabelOf(SeatAction.Cancel)}：閉じる");
    }

    // recipe の駒を置くマスを選び始める（錬成メニューの決定・錬成のキー・錬成パネルのボタン）。エナジーが足りなければ理由を出して始めない
    void BeginForgePlacement(InputSeat s, ForgeRecipe recipe)
    {
        if (recipe == null) return;
        string reason = PlaceBlockReason(s.Owner.Value, recipe);
        if (reason != null)
        {
            SetDirectStatus($"【錬成：{recipe.label}】 {reason}");
            return;
        }
        if (targetSelection != null) CancelTargetSelection();
        int index = RecipeIndexOf(recipe);
        if (index >= 0) s.MenuForgeIndex = index;
        s.Menu = DirectMenu.ForgePlace;
        s.PlacingRecipe = recipe;
        PlaceDirectCursorAtKing(s);
        RefreshDirectPlacement(s);
        ShowPlacementPrompt(s);
        UpdateActivePlayerSkillUI();
    }

    void HandleForgePlacement(InputSeat s)
    {
        SeatKeys k = s.Keys;
        SetDirectCursorVisible(s, true);
        if (s.PlacingRecipe == null)
        {
            CloseDirectMenu(s);
            return;
        }
        if (k.IsPressed(SeatAction.ForgeMenu))
        {
            CloseDirectMenu(s);
            return;
        }
        if (k.IsPressed(SeatAction.MagicMenu))
        {
            OpenMagicMenu(s);
            return;
        }
        if (CancelPressed())
        {
            // 駒の選び直し（錬成メニューへ戻る）
            s.Menu = DirectMenu.Forge;
            s.PlacingRecipe = null;
            ClearDirectPlacement(s);
            SetDirectCursorVisible(s, false);
            ShowForgeMenuPrompt(s);
            return;
        }
        bool moved = DriveDirectCursor(s);
        bool changed = RefreshDirectPlacement(s);
        if (OkPressed())
        {
            TryPlaceForged(s);
            return;
        }
        if (moved || changed) ShowPlacementPrompt(s);
    }

    void ShowPlacementPrompt(InputSeat s)
    {
        ForgeRecipe r = s.PlacingRecipe;
        if (r == null || s.Cursor == null) return;
        SeatKeys k = s.Keys;
        bool placeable = s.MovablePositions.Contains(new Vector2Int(s.Cursor.X, s.Cursor.Y));
        string reason = PlaceBlockReason(s.Owner.Value, r);
        string warn = reason != null ? $"　× {reason}" : placeable ? "" : "　× そのマスには置けません";
        int hand = FortressHandOf(s.Owner.Value, r);
        string price = hand > 0 ? $"持ち駒から。残り {hand} 枚" : $"{r.cost} Pt";
        SetDirectStatus($"【錬成：{r.label}を置く】 光っているマスに置ける（{price}）{warn}\n" +
                        $"{k.KingMoveLabel}：マスを選ぶ ／ {k.LabelOf(SeatAction.Ok)}：置く ／ {k.LabelOf(SeatAction.Cancel)}：駒の選び直し ／ {k.LabelOf(SeatAction.ForgeMenu)}：閉じる");
    }

    // 置けるマス（光らせるマス）を今の盤面で作り直す。変わったら true
    static readonly List<Vector2Int> placementBuffer = new List<Vector2Int>();

    bool RefreshDirectPlacement(InputSeat s)
    {
        if (s.PlacingRecipe == null || !s.Owner.HasValue) return false;
        placementBuffer.Clear();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (CanDropPieceTo(s.Owner.Value, s.PlacingRecipe.pieceType, x, y)) placementBuffer.Add(new Vector2Int(x, y));
            }
        }
        bool same = placementBuffer.Count == s.MovablePositions.Count;
        for (int i = 0; same && i < placementBuffer.Count; i++) same = placementBuffer[i] == s.MovablePositions[i];
        if (same) return false;
        s.MovablePositions.Clear();
        s.MovablePositions.AddRange(placementBuffer);
        MarkSelectionsDirty();
        return true;
    }

    void ClearDirectPlacement(InputSeat s)
    {
        if (s.MovablePositions.Count == 0) return;
        s.MovablePositions.Clear();
        MarkSelectionsDirty();
    }

    // カーソルのマスに錬成した駒を置く：「錬成」と「打つ」を続けてキューに入れる（次の tick の頭で、錬成 → 打つの順に実行される。
    // 打つの判定は実行するときに、錬成した駒が持ち駒に入ってから行う。そのときに置けなくなっていたら、駒は持ち駒に残り、味方の CPU が打つ）
    void TryPlaceForged(InputSeat s)
    {
        ForgeRecipe r = s.PlacingRecipe;
        PlayerType me = s.Owner.Value;
        Vector2Int cell = new Vector2Int(s.Cursor.X, s.Cursor.Y);
        string reason = PlaceBlockReason(me, r);
        if (reason != null)
        {
            SetDirectStatus($"【錬成：{r.label}を置く】 {reason}");
            return;
        }
        if (!CanDropPieceTo(me, r.pieceType, cell.x, cell.y))
        {
            ShowPlacementPrompt(s);
            return;
        }
        if (FortressHandOf(me, r) > 0)
        {
            // 要塞：持ち駒にあるので、錬成せずにそのまま打つ
            EnqueueRealtime(MatchAction.Drop(r.pieceType, cell), me);
            CloseDirectMenu(s, $"【持ち駒】 {r.label}を置いた（残り {FortressHandOf(me, r) - 1} 枚）");
            return;
        }
        if (!Dispatch(MatchAction.Forge(r.pieceType)))
        {
            SetDirectStatus($"【錬成：{r.label}】 今は錬成できません");
            return;
        }
        EnqueueRealtime(MatchAction.Drop(r.pieceType, cell), me);
        CloseDirectMenu(s, $"【錬成】 {r.label}を置いた（エナジー -{r.cost}）");
    }

    // ------------------------------------------------------------
    //  魔法メニュー（X）→ 対象を選ぶ／すぐ発動
    // ------------------------------------------------------------

    // 魔法メニューを開く：いちばん安い魔法を選んだところから始める
    void OpenMagicMenu(InputSeat s)
    {
        GetSkillMenuOrder(s.Owner.Value, menuOrderBuffer);
        if (menuOrderBuffer.Count == 0)
        {
            SetDirectStatus("【魔法】 編成した魔法がありません");
            return;
        }
        s.MenuSkillIndex = menuOrderBuffer[0];
        s.Menu = DirectMenu.Magic;
        s.PlacingRecipe = null;
        ClearDirectPlacement(s);
        SetDirectCursorVisible(s, false);
        ShowMagicMenuPrompt(s);
        UpdateActivePlayerSkillUI();
    }

    void HandleMagicMenu(InputSeat s)
    {
        SeatKeys k = s.Keys;
        SetDirectCursorVisible(s, false);
        if (k.IsPressed(SeatAction.MagicMenu) || CancelPressed())
        {
            CloseDirectMenu(s);
            return;
        }
        if (k.IsPressed(SeatAction.ForgeMenu))
        {
            OpenForgeMenu(s); // 錬成メニューへ切り替え
            UpdateActivePlayerSkillUI();
            return;
        }
        int step = MenuStep(k);
        if (step != 0)
        {
            // コストの安い順に 1 つ左（LB）・右（RB）へ。端では止まる
            GetSkillMenuOrder(s.Owner.Value, menuOrderBuffer);
            int i = StepInOrder(menuOrderBuffer, s.MenuSkillIndex, step);
            if (i >= 0 && i != s.MenuSkillIndex)
            {
                s.MenuSkillIndex = i;
                ShowMagicMenuPrompt(s);
                UpdateActivePlayerSkillUI();
            }
        }
        if (OkPressed()) ConfirmDirectMagic(s);
    }

    // 選んでいる魔法を使う：対象を選ぶ魔法は対象選択へ（メニューは開いたまま。B で魔法の選び直し）、選ばない魔法はすぐ発動
    void ConfirmDirectMagic(InputSeat s)
    {
        PlayerType me = s.Owner.Value;
        SkillDeck deck = GetSkillDeck(me);
        int i = ValidSkillSlot(deck, s.MenuSkillIndex);
        if (i < 0) return;
        SkillDefinition skill = deck.skills[i];
        string reason = SkillBlockReason(me, skill);
        if (reason != null)
        {
            ShowMagicMenuPrompt(s); // 使えない理由を出したまま、メニューに残る
            return;
        }
        UseSkill(me, i);
        if (targetSelection != null)
        {
            BeginDirectTargeting(s);
            return;
        }
        CloseDirectMenu(s, $"【{SkillRanks.Label(skill.rank)}】 {skill.skillName} 発動！");
    }

    // 選んでいる魔法の名前と、使えないときの理由（魔法の説明・操作は選ぶ帯と左下の説明欄に出る）
    void ShowMagicMenuPrompt(InputSeat s)
    {
        PlayerType me = s.Owner.Value;
        SkillDeck deck = GetSkillDeck(me);
        int i = ValidSkillSlot(deck, s.MenuSkillIndex);
        if (i < 0) return;
        SkillDefinition skill = deck.skills[i];
        SeatKeys k = s.Keys;
        string reason = SkillBlockReason(me, skill);
        string how = skill.effect != null && skill.effect.TargetCount > 0 ? "決定のあと、使うマスを選ぶ" : "決定するとすぐ発動";
        SetDirectStatus($"【魔法を選ぶ】 {skill.skillName}（{skill.cost} Pt・{how}）{(reason != null ? $"　× {reason}" : "")}\n" +
                        $"{k.MenuCycleLabel}：選ぶ ／ {k.LabelOf(SeatAction.Ok)}：決定 ／ {k.LabelOf(SeatAction.MagicMenu)}・{k.LabelOf(SeatAction.Cancel)}：閉じる");
    }

    // 魔法の対象選択を始めた（カーソルを王将のマスから出す）
    void BeginDirectTargeting(InputSeat s)
    {
        s.PlacingRecipe = null;
        ClearDirectPlacement(s);
        PlaceDirectCursorAtKing(s);
    }

    // 魔法の対象選択中：A で選ぶ（使える範囲のマスだけ）・LB・RB で範囲の向き・B で魔法の選び直し（メニューから来たとき）・X で閉じる
    void HandleDirectTargetSelection(InputSeat s)
    {
        SeatKeys k = s.Keys;
        if (k.IsPressed(SeatAction.MagicMenu))
        {
            CancelTargetSelection();
            CloseDirectMenu(s);
            return;
        }
        if (CancelPressed())
        {
            CancelTargetSelection();
            if (s.Menu == DirectMenu.Magic)
            {
                SetDirectCursorVisible(s, false);
                ShowMagicMenuPrompt(s);
                UpdateActivePlayerSkillUI();
            }
            else CloseDirectMenu(s);
            return;
        }
        if (k.IsPressed(SeatAction.MenuNext)) RotateTargetOrient(); // RB（LB は範囲の向きのボタン：HandleTargetSelection が読む）
        HandleTargetSelection();
        if (targetSelection == null)
        {
            // 選び終わった（魔法の行動を入れた）
            s.Menu = DirectMenu.None;
            SetDirectCursorVisible(s, false);
            UpdateActivePlayerSkillUI();
        }
    }

    // ------------------------------------------------------------
    //  閉じる・案内文
    // ------------------------------------------------------------

    // メニューを閉じて、王将を動かせる状態に戻す（notice を出す。なければ操作の案内）
    void CloseDirectMenu(InputSeat s, string notice = null)
    {
        s.Menu = DirectMenu.None;
        s.PlacingRecipe = null;
        ClearDirectPlacement(s);
        SetDirectCursorVisible(s, false);
        UpdateActivePlayerSkillUI();
        SetDirectStatus(notice ?? DirectIdleHint(s.Keys));
    }

    // 局面を読み込んだときなど：両方の席のメニューを閉じる（案内文は変えない）
    void ResetDirectMenus()
    {
        if (realtimeSeats == null) return;
        foreach (InputSeat s in realtimeSeats)
        {
            s.Menu = DirectMenu.None;
            s.PlacingRecipe = null;
            s.MovablePositions.Clear();
            if (s.Keys != null && s.Keys.DirectKing) SetDirectCursorVisible(s, false);
        }
        MarkSelectionsDirty();
    }

    // 王将の直接操作の短い案内（メニューを閉じたとき）
    public static string DirectIdleHint(SeatKeys k)
    {
        return $"{k.KingMoveLabel}：王将を動かす（斜めも） ／ {k.LabelOf(SeatAction.ForgeMenu)}：錬成 ／ {k.LabelOf(SeatAction.MagicMenu)}：魔法";
    }

    // 王将の直接操作の操作の一覧（開始時の案内文・HUD・ルール説明）
    public static string DirectKeyHint(SeatKeys k)
    {
        return $"王将の移動 {k.KingMoveLabel}（斜めも。倒し続けると続けて動く）・錬成 {k.LabelOf(SeatAction.ForgeMenu)}・魔法 {k.LabelOf(SeatAction.MagicMenu)}・" +
               $"メニューの中：{k.MenuCycleLabel} で選ぶ／{k.LabelOf(SeatAction.Ok)} で決定／{k.LabelOf(SeatAction.Cancel)} で戻る・時間停止の解除 {k.LabelOf(SeatAction.Release)}";
    }

    void SetDirectStatus(string text)
    {
        if (HandUIManager.Instance != null) HandUIManager.Instance.SetStatusText(text);
    }
}

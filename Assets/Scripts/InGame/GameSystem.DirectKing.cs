using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// 王将の直接操作（討伐任務と、合戦将棋型の通常対局。SeatKeys.DirectKing）。GameSystem の続き（partial）。
//
//  ・プレイヤーが動かすのは王将だけ（王将以外の自分の駒は味方の CPU が動かす。GameSystem.Cpu.cs）。
//    カーソルで王将を選んで行き先を選ぶのではなく、左スティック・十字キー（キーボードは W・A・S・D／矢印。同時押しで斜め）を
//    倒した向き（斜めを含む 8 方向）へ王将が 1 マスずつ動く。倒し続けると、連打の間隔（PieceCooldownSec）が過ぎるたびに続けて動く。
//    ボス・相手の駒のマスへは、A（キーボードは F・Space）を押しながら動かしたときだけ入る（体当たり）。押していなければ壁と同じで進めず、
//    「A＋方向で攻撃！」の札を出す。攻撃のあとは間隔が長い（GameModeDef.KingAttackCooldownSec）。
//    メニューの決定などで押した A は、一度離すまで攻撃にならない（InputSeat.AttackWaitsRelease）
//    斜めの先へ行けなければ、縦・横の向きを試す。王将の見た目は、1 マスを間隔の秒数で等速に滑らせる（続けて動くと途切れずに進む）
//  ・Y（キーボード H）：錬成メニュー。LB・RB（← →）で錬成する駒を選び、A（F）で決定 → カーソルで盤全体からマスを選び、A で置く
//    （「錬成」と「打つ」の 2 つの行動を続けて入れる。置けるマスは光る。B で駒の選び直し）。もう一度 Y で閉じる
//  ・X（キーボード E）：魔法メニュー。LB・RB で魔法を選び、A で決定 → 対象を選ぶ魔法は、カーソルで盤全体からマスを選んで A
//    （使える範囲のマスだけ選べる。範囲の向きは LB・RB）。剣・ボムは、十字キー・左スティックで発動する向き（斜めも）を選んで A。対象を選ばない魔法は、決定するとすぐ発動。B で魔法の選び直し。もう一度 X で閉じる
//  ・メニューの駒・魔法はコストの安い順に並べる（LB で左＝安いほう、RB で右＝高いほう。端では止まる）。開くたびにいちばん安いものから選ぶ。
//    選んでいるものは王将の上の選ぶ帯（DirectMenuPickerView）の真ん中に出し、説明は画面の左下（魔法）・右下（錬成）の欄に出す（RaidLoadoutView）
//  ・メニューを開いている間（マスを選んでいる間も）は、王将は動かない。カーソルはマスを選ぶときだけ出す
//  ・キーボードの錬成のキー（Z・X …）はその駒の置き場所の選択へ、魔法のキー（1〜5）はその魔法へ直接進む。View（Q）で時間停止の解除
//  ・行動はほかの操作と同じく Dispatch で入れる（棋譜・再生・盤面のシミュレーションの照合はそのまま）
//
// 通常対局も同じ操作（討伐任務がメインで、通常対局はその派生）：
//  ・合戦将棋型：王将の直接操作。2人で対戦は、1 台のキーボードを左右に分けた 2 つの席がそれぞれ自分の王将・メニューを持つ
//  ・本将棋型：棋士戦と同じ（駒はカーソルで選んで動かし、錬成・魔法はメニュー）。違うのは、自分の駒を全部動かせることと、2 人で対戦ならメニューが手番の人のものになること
//  ・持ち駒は錬成メニューから置く：持ち駒にある駒は、エナジーを使わずに置ける（PlaceableHandOf。要塞の持ち駒と同じ）
//
// 棋士戦（本将棋型の討伐任務。SeatKeys.ShogiRaid）も、錬成・魔法はこのメニュー（Y・X → LB・RB → A）で使う（ほかのボスと同じ操作）。
// 王将はカーソルで選んで動かす（本将棋型のまま）。メニューで選んでいる間はカーソルは動かない（GameCursor）。棋士戦は錬成駒がなければ（HARD 以上・設定で切ったとき）、
// 錬成メニューは開かずに理由だけ出す。左右の列の一覧と説明欄（RaidLoadoutView）・王将の上の選ぶ帯（DirectMenuPickerView）もほかのボスと同じ
public partial class GameSystem
{
    const float DirectCursorRepeatDelay = 0.3f;     // カーソル：倒し続けたとき、繰り返し始めるまでの秒数
    const float DirectCursorRepeatInterval = 0.09f; // カーソル：繰り返しの間隔（秒）

    // 通常対局か（盤上のボスも棋士もいない対局。通常対局のチュートリアルも）
    public bool IsVersus => match != null && !IsRaid && !IsShogiBoss;

    // 画面の一覧・パネル（RaidLoadoutView）を、だれの側から出すか。討伐任務・チュートリアルはプレイヤー（先手）。
    // 通常対局は、CPU と対戦なら人の側、オンラインなら自分、2人で対戦（と棋譜の再生）なら手番の人。
    // 合戦将棋型の 2人で対戦は、左右に両方の分を出す（SplitsHud）
    public PlayerType HudSide
    {
        get
        {
            if (!IsVersus || IsTutorial) return PlayerType.Player1;
            if (HasCpu) return BoardZones.Opponent(cpuSide.Value);
            if (IsOnlineMatch) return NetworkManager.Instance.MyPlayerType;
            return IsRealtime ? FocusSide : ActiveSide;
        }
    }

    // 合戦将棋型の 2人で対戦（と、その棋譜の再生）：手番がなく両方が同時に操作するので、左の列に先手・右の列に後手の一覧とパネルを出す
    public bool SplitsHud => IsVersus && IsRealtime && !IsTutorial && !HasCpu;

    // 席 s が王将を直接動かす席か（討伐任務・合戦将棋型の通常対局の王将だけ操作。棋譜の再生などで席が Controller に任されている間は違う）
    bool UsesDirectKing(InputSeat s)
    {
        if (s == null || !s.Owner.HasValue || s.Keys == null || !s.Keys.DirectKing) return false;
        if (!IsRealtime || !UsesAllyCpu) return false;
        return seatControllers[(int)s.Owner.Value] == null;
    }

    // 席 s が本将棋型の席か（棋士戦と通常対局の共通の席。錬成・魔法は討伐任務のメニューで使い、王将はカーソルで動かす）
    bool UsesShogiRaidMenus(InputSeat s)
    {
        return s != null && s.Keys != null && s.Keys.RaidMenus && !s.Keys.DirectKing && !IsRealtime;
    }

    // 席 s が討伐任務のメニュー（Y で錬成・X で魔法）を使う席か（どのモードでもそう）
    bool UsesRaidMenus(InputSeat s) => UsesDirectKing(s) || UsesShogiRaidMenus(s);

    // メニューを使う人（合戦将棋型は席の持ち主。本将棋型の共通の席は HudSide）
    PlayerType MenuOwner(InputSeat s) => s.Owner ?? HudSide;

    // 操作中の席の一覧・選ぶ帯・説明欄で「今使えるか」を見る側（棋士戦・CPU と対戦は、相手の手番の間も人の分を見る）
    PlayerType MenuSide => IsRealtime ? FocusSide : HudSide;

    // side のメニューを持つ席（討伐任務のメニューを使う席でなければ null。本将棋型の共通の席は、今その席を使う人の分だけ）
    InputSeat MenuSeatOf(PlayerType side)
    {
        InputSeat s = SeatOf(side);
        return UsesRaidMenus(s) && MenuOwner(s) == side ? s : null;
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
    public int FocusForgeMenuIndex => ForgeMenuIndexOf(MenuSide);

    // 同じものを、side の席について（合戦将棋型の 2人で対戦は、両方の席のメニューを同時に出す）
    public int ForgeMenuIndexOf(PlayerType side)
    {
        InputSeat s = MenuSeatOf(side);
        if (s == null) return -1;
        if (s.Menu == DirectMenu.Forge) return ValidRecipeIndex(s.MenuForgeIndex);
        if (s.Menu == DirectMenu.ForgePlace) return RecipeIndexOf(s.PlacingRecipe);
        return -1;
    }

    // 操作中の席の魔法メニューで選んでいる枠の番号（編成の枠の番号。メニューを開いていなければ -1。一覧・選ぶ帯の印）
    public int FocusSkillMenuIndex => SkillMenuIndexOf(MenuSide);

    public int SkillMenuIndexOf(PlayerType side)
    {
        InputSeat s = MenuSeatOf(side);
        return s != null && s.Menu == DirectMenu.Magic ? ValidSkillSlot(GetSkillDeck(side), s.MenuSkillIndex) : -1;
    }

    // 討伐任務のメニューを開いているか（マスを選んでいる間も。王将は動かない）
    public bool IsDirectMenuOpen => UsesRaidMenus(Seat) && (Seat.Menu != DirectMenu.None || targetSelection != null);

    // 席 s が討伐任務のメニューで錬成する駒・魔法を選んでいる途中か（マスを選んでいる間は違う）。棋士戦のカーソルは、この間は動かない
    public bool IsPickingInRaidMenu(InputSeat s)
    {
        return UsesRaidMenus(s) && (s.Menu == DirectMenu.Forge || s.Menu == DirectMenu.Magic) && s.TargetSelection == null;
    }

    // 操作中の席のカーソルのマス（王将の直接操作で、マスを選んでいない間は使わないので null。チュートリアルの吹き出しがよける）
    public Vector2Int? FocusCursorCell =>
        gameCursor == null || (DrivesCursor(Seat) && targetSelection == null && Seat.Menu != DirectMenu.ForgePlace)
            ? (Vector2Int?)null : new Vector2Int(gameCursor.X, gameCursor.Y);

    // 操作中の席が開いているメニュー（討伐任務のメニューでなければ None。マスを選んでいる間は ForgePlace・Magic のまま）
    public DirectMenu FocusDirectMenu => DirectMenuOf(MenuSide);

    public DirectMenu DirectMenuOf(PlayerType side)
    {
        InputSeat s = MenuSeatOf(side);
        return s != null ? s.Menu : DirectMenu.None;
    }

    // 王将の上の選ぶ帯を出すか：錬成・魔法のメニューで駒・魔法を選んでいる間（置くマス・対象のマスを選んでいる間は出さない）
    public bool IsDirectPickerOpen => IsPickerOpenFor(MenuSide);

    public bool IsPickerOpenFor(PlayerType side)
    {
        InputSeat s = MenuSeatOf(side);
        return s != null && (s.Menu == DirectMenu.Forge || s.Menu == DirectMenu.Magic) && s.TargetSelection == null;
    }

    // 操作中の席の王将（討伐任務のメニューを使う席でなければ null。選ぶ帯を王将の上に出すのに使う）
    public GamePiece FocusDirectKing => MenuKingOf(MenuSide);

    public GamePiece MenuKingOf(PlayerType side) => MenuSeatOf(side) != null ? DirectKingOf(side) : null;

    // 操作中の席が今 recipe を錬成できるか（ルールの分：エナジーなど。一覧・選ぶ帯の地の色。操作中かどうかは見ない）
    // （要塞：その駒が持ち駒にあれば、錬成せずに置けるので使える）
    public bool IsForgeUsable(ForgeRecipe recipe) => IsForgeUsable(MenuSide, recipe);

    public bool IsForgeUsable(PlayerType side, ForgeRecipe recipe) =>
        recipe != null && FindRecipe(recipe.pieceType) == recipe && (PlaceableHandOf(side, recipe) > 0 || !IsForgeBlocked(side, recipe));

    // 操作中の席が今 skill を使えるか（ルールの分：エナジー・効果の対象・超常魔法の解放など。一覧・選ぶ帯の地の色）
    public bool IsSkillUsable(SkillDefinition skill) => IsSkillUsable(MenuSide, skill);
    public bool IsSkillUsable(PlayerType side, SkillDefinition skill) => skill != null && CanUseSkill(side, skill);

    // 錬成できない・魔法を使えない理由（できるなら null。説明欄に出す）
    public string ForgeBlockReasonOf(ForgeRecipe recipe) => ForgeBlockReasonOf(MenuSide, recipe);
    public string ForgeBlockReasonOf(PlayerType side, ForgeRecipe recipe) => recipe == null ? "錬成できない駒です" : PlaceBlockReason(side, recipe);

    // 要塞・通常対局：owner の持ち駒にある recipe の駒の数。あれば錬成せずに持ち駒から置く（エナジーも錬成の封印も関係ない）。
    // ほかの討伐任務では 0（持ち駒は、錬成した駒を置けずに残ったときだけで、味方の CPU が打つ）
    public int PlaceableHandOf(PlayerType owner, ForgeRecipe recipe)
    {
        if (recipe == null || !(IsFortress || IsVersus)) return 0;
        Player p = PlayerOf(owner);
        return p != null && p.Hand.TryGetValue(recipe.pieceType, out int n) ? n : 0;
    }

    // recipe の駒を置けない理由（置けるなら null）：持ち駒にあれば置ける（要塞・通常対局）。なければ錬成できない理由
    string PlaceBlockReason(PlayerType owner, ForgeRecipe recipe)
    {
        return PlaceableHandOf(owner, recipe) > 0 ? null : ForgeBlockReason(owner, recipe);
    }
    public string SkillBlockReasonOf(SkillDefinition skill) => SkillBlockReason(MenuSide, skill);
    public string SkillBlockReasonOf(PlayerType side, SkillDefinition skill) => SkillBlockReason(side, skill);

    // 一覧の行のクリック（魔法はスキルボタンと同じ・錬成は置くマスの選択へ）。合戦将棋型の 2人で対戦は、その列の持ち主の席の操作にする
    public void ClickSkillRow(PlayerType side, int slot)
    {
        if (!PrepareRowClick(side)) return;
        OnSkillSlotClicked(slot);
    }

    public void ClickForgeRow(PlayerType side, ForgeRecipe recipe)
    {
        if (PrepareRowClick(side)) Forge(recipe);
    }

    bool PrepareRowClick(PlayerType side)
    {
        if (!IsInTurn) return false;
        if (!IsRealtime) return ActiveSide == side;
        if (!CanSeatOperate(SeatOf(side))) return false;
        if (focusSide != side) FocusSeat(side);
        return true;
    }

    // 錬成の i 番目のレシピのキーボードのキー（パッドの案内のときは ""。一覧の行に小さく出す）
    public string ForgeHotkeyLabel(int index) => ForgeHotkeyLabel(MenuSide, index);

    public string ForgeHotkeyLabel(PlayerType side, int index)
    {
        SeatKeys k = SeatOf(side).Keys;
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

        // メニュー・対象選択・LT／RT の間に押した A は、一度離すまで攻撃にしない
        if (!k.AttackHeld) s.AttackWaitsRelease = false;
        else if (targetSelection != null || s.Menu != DirectMenu.None || k.PadModifierHeld) s.AttackWaitsRelease = true;

        // 魔法の対象を選んでいる（魔法メニューから・魔法のキー・スキルボタンから）
        if (targetSelection != null)
        {
            SetDirectCursorVisible(s, true);
            if (!IsAimingSkill(s)) DriveDirectCursor(s); // 剣・ボム：十字キーは発動する向きに使う（HandleAim）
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
            UseSkill(MenuOwner(s), skillKey);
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

    // 本将棋型（棋士戦・通常対局）の錬成・魔法のメニュー（HandleTurnUpdate から。成りの確認・持ち駒の選択の間は呼ばない）。
    // メニュー・魔法の対象選択を処理したら true。false ならふだんの本将棋型の操作（カーソルで駒を選んで動かす）へ
    bool HandleShogiRaidMenuInput()
    {
        InputSeat s = Seat;
        SeatKeys k = s.Keys;

        // 魔法の対象を選んでいる（魔法メニューから・一覧の行のクリック・RT ＋ ボタンから）。カーソルは GameCursor が動かす
        if (targetSelection != null)
        {
            HandleDirectTargetSelection(s);
            return true;
        }

        switch (s.Menu)
        {
            case DirectMenu.Magic:
                HandleMagicMenu(s);
                return true;
            case DirectMenu.Forge:
                HandleForgeMenu(s);
                return true;
            case DirectMenu.ForgePlace:
                HandleForgePlacement(s); // 置くマスを選ぶ間のカーソルは GameCursor が動かす
                return true;
        }

        if (isSelectingSnipeTarget) return false;
        bool forge = k.IsPressed(SeatAction.ForgeMenu);
        bool magic = !forge && k.IsPressed(SeatAction.MagicMenu);
        if (!forge && !magic) return false;

        DeselectForRaidMenu();
        if (magic) OpenMagicMenu(s);
        else OpenForgeMenu(s);
        return true;
    }

    // 本将棋型：駒を選んでいたら、選ぶのをやめる（メニュー・置くマスの選択に入る前）
    void DeselectForRaidMenu()
    {
        if (selectedPiece == null) return;
        selectedPiece = null;
        gameBoard.AllDeactivePanel();
        ClearBoardHighlight();
        SetDarkOverlayActive(false);
        currentMovablePositions.Clear();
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

    private PlayerType attackNoticeSide; // 「A＋方向で攻撃！」の札を出している王将の側

    // 倒している向きへ王将を 1 マス動かす（動けるときだけ。行動は次の tick の頭で実行される）
    void MoveKingByInput(InputSeat s)
    {
        Vector2Int dir = s.Keys.HeldDir8();
        if (dir == Vector2Int.zero) return;
        PlayerType me = MenuOwner(s);
        GamePiece king = DirectKingOf(me);
        if (king == null) return;
        if (Policy.IsCoolingDown(king) || IsFrozenInTimeStop(king) || HasQueuedMoveOf(me, king)) return;
        if (Time.unscaledTime < openingKingReadyAt) return; // tick 0 の移動には連打の間隔が付かないので、実時間で空ける（GameSystem.Opening.cs）

        // 画面の向き（右 +x・上 +y）→ 盤の向き（段 x は上が +、筋 y は右が +。合戦将棋型は盤を回さない）
        int dx = dir.y, dy = dir.x;
        bool attack = s.Keys.AttackHeld && !s.AttackWaitsRelease && !isShowingOpening; // 対局開始の演出の間は攻撃できない
        bool enemyAhead = false;
        bool moved = TryStepKing(king, dx, dy, attack, ref enemyAhead);
        if (!moved && dx != 0 && dy != 0)
        {
            // 斜めの先へ行けない（盤の端・自分の駒・壁・攻撃しないときの敵など）：縦、横の順に試して、壁に沿って滑るように動く
            moved = TryStepKing(king, dx, 0, attack, ref enemyAhead) || TryStepKing(king, 0, dy, attack, ref enemyAhead);
        }
        if (moved && match.Clock.Tick == 0) openingKingReadyAt = Time.unscaledTime + KingGlideSec;
        if (ruleHints == null) return;
        if (moved)
        {
            if (attackNoticeSide == me) ruleHints.HideNotice(); // 2人で対戦：相手の王将に出ている札は消さない
        }
        else if (enemyAhead && !isShowingOpening)
        {
            attackNoticeSide = me;
            ruleHints.ShowNotice(king.X, king.Y, $"{s.Keys.AttackLabel}＋方向で攻撃！");
        }
    }

    // 王将を 1 マス動かす（無敵の間は移動範囲が 2 倍なので、2 マス先へ行けるなら 2 マス）。
    // 行き先（無敵なら途中のマスも）に敵（ボス・相手の駒）か壁があれば、attack（攻撃のボタンを押している）のときだけ動かす。
    // 押していなくて止まったら enemyAhead を true にする
    bool TryStepKing(GamePiece king, int dx, int dy, bool attack, ref bool enemyAhead)
    {
        if (PieceRules.IsInvincible(king) && TryMoveKing(king, dx * 2, dy * 2, attack, ref enemyAhead)) return true;
        return TryMoveKing(king, dx, dy, attack, ref enemyAhead);
    }

    bool TryMoveKing(GamePiece king, int dx, int dy, bool attack, ref bool enemyAhead)
    {
        int tx = king.X + dx, ty = king.Y + dy;
        if (!BoardCells.InBounds(tx, ty) || !CanPieceMoveTo(king, tx, ty)) return false;
        if (!attack && IsKingAttack(king, tx, ty))
        {
            enemyAhead = true;
            return false;
        }
        bool bash = attack && CanBash(king) && BashHasTarget(king, tx, ty); // ファランクス：横のマスの敵にも当てながら進む
        return Dispatch(MatchAction.Move(new Vector2Int(king.X, king.Y), new Vector2Int(tx, ty), false, bash));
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

    // （棋士戦はカーソルで王将を動かすので、いつも出したまま）
    static void SetDirectCursorVisible(InputSeat s, bool visible)
    {
        if (s.Cursor != null) s.Cursor.SetVisible(visible || s.Keys == null || !s.Keys.DirectKing);
    }

    // カーソルを王将のマスに置く（マスを選び始めるとき）。倒したままの向きは、繰り返しの待ちから始める
    void PlaceDirectCursorAtKing(InputSeat s)
    {
        if (s.Cursor == null) return;
        GamePiece king = DirectKingOf(MenuOwner(s));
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
            ShowStatus(IsShogiBoss ? "【錬成】 棋士戦では使えない。王将と魔法で戦おう" : "【錬成】 錬成できる駒がありません");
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
        string reason = PlaceBlockReason(MenuOwner(s), r);
        int hand = PlaceableHandOf(MenuOwner(s), r);
        string price = hand > 0 ? $"持ち駒 ×{hand}" : $"{r.cost} エナジー";
        ShowStatus($"【錬成：駒を選ぶ】 {r.label}（{price}）{(reason != null ? $"　× {reason}" : "")}\n" +
                        $"{k.MenuCycleLabel}：選ぶ ／ {k.LabelOf(SeatAction.Ok)}：置く場所へ ／ {k.LabelOf(SeatAction.ForgeMenu)}・{k.LabelOf(SeatAction.Cancel)}：閉じる");
    }

    // recipe の駒を置くマスを選び始める（錬成メニューの決定・錬成のキー・錬成パネルのボタン）。エナジーが足りなければ理由を出して始めない
    void BeginForgePlacement(InputSeat s, ForgeRecipe recipe)
    {
        if (recipe == null) return;
        string reason = PlaceBlockReason(MenuOwner(s), recipe);
        if (reason != null)
        {
            ShowStatus($"【錬成：{recipe.label}】 {reason}");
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
        bool moved = DrivesCursor(s) ? DriveDirectCursor(s) : PlacementCursorMoved(s);
        bool changed = RefreshDirectPlacement(s);
        if (OkPressed())
        {
            TryPlaceForged(s);
            return;
        }
        if (moved || changed) ShowPlacementPrompt(s);
    }

    // 棋士戦：カーソルは GameCursor が動かすので、前に見たマスから動いたかだけを調べる
    static bool PlacementCursorMoved(InputSeat s)
    {
        if (s.Cursor == null) return false;
        Vector2Int cursor = new Vector2Int(s.Cursor.X, s.Cursor.Y);
        if (cursor == s.LastPreviewCursor) return false;
        s.LastPreviewCursor = cursor;
        return true;
    }

    void ShowPlacementPrompt(InputSeat s)
    {
        ForgeRecipe r = s.PlacingRecipe;
        if (r == null || s.Cursor == null) return;
        SeatKeys k = s.Keys;
        bool placeable = s.MovablePositions.Contains(new Vector2Int(s.Cursor.X, s.Cursor.Y));
        string reason = PlaceBlockReason(MenuOwner(s), r);
        string warn = reason != null ? $"　× {reason}" : placeable ? "" : "　× そのマスには置けません";
        int hand = PlaceableHandOf(MenuOwner(s), r);
        string price = hand > 0 ? $"持ち駒から。残り {hand} 枚" : $"{r.cost} エナジー";
        ShowStatus($"【錬成：{r.label}を置く】 光っているマスに置ける（{price}）{warn}\n" +
                        $"{k.KingMoveLabel}：マスを選ぶ ／ {k.LabelOf(SeatAction.Ok)}：置く ／ {k.LabelOf(SeatAction.Cancel)}：駒の選び直し ／ {k.LabelOf(SeatAction.ForgeMenu)}：閉じる");
    }

    // 置けるマス（光らせるマス）を今の盤面で作り直す。変わったら true
    static readonly List<Vector2Int> placementBuffer = new List<Vector2Int>();

    bool RefreshDirectPlacement(InputSeat s)
    {
        if (s.PlacingRecipe == null) return false;
        placementBuffer.Clear();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (CanDropPieceTo(MenuOwner(s), s.PlacingRecipe.pieceType, x, y)) placementBuffer.Add(new Vector2Int(x, y));
            }
        }
        bool same = placementBuffer.Count == s.MovablePositions.Count;
        for (int i = 0; same && i < placementBuffer.Count; i++) same = placementBuffer[i] == s.MovablePositions[i];
        if (same) return false;
        s.MovablePositions.Clear();
        s.MovablePositions.AddRange(placementBuffer);
        MarkSelectionsDirty();
        if (!IsRealtime)
        {
            // 本将棋型（棋士戦）は RenderSeatSelections が描かないので、ここで光らせる
            gameBoard.AllDeactivePanel();
            foreach (Vector2Int pos in placementBuffer) gameBoard.ActivePanel(GameHelper.CalcPanelNum(pos.x, pos.y));
        }
        return true;
    }

    void ClearDirectPlacement(InputSeat s)
    {
        if (s.MovablePositions.Count == 0) return;
        s.MovablePositions.Clear();
        MarkSelectionsDirty();
        if (!IsRealtime) gameBoard.AllDeactivePanel(); // 本将棋型（棋士戦）：光らせたマスを消す
    }

    // カーソルのマスに錬成した駒を置く：「錬成」と「打つ」を続けてキューに入れる（次の tick の頭で、錬成 → 打つの順に実行される。
    // 打つの判定は実行するときに、錬成した駒が持ち駒に入ってから行う。そのときに置けなくなっていたら、駒は持ち駒に残り、味方の CPU が打つ）
    void TryPlaceForged(InputSeat s)
    {
        ForgeRecipe r = s.PlacingRecipe;
        PlayerType me = MenuOwner(s);
        Vector2Int cell = new Vector2Int(s.Cursor.X, s.Cursor.Y);
        string reason = PlaceBlockReason(me, r);
        if (reason != null)
        {
            ShowStatus($"【錬成：{r.label}を置く】 {reason}");
            return;
        }
        if (!CanDropPieceTo(me, r.pieceType, cell.x, cell.y))
        {
            ShowPlacementPrompt(s);
            return;
        }
        int hand = PlaceableHandOf(me, r);
        if (hand > 0)
        {
            // 要塞・通常対局：持ち駒にあるので、錬成せずにそのまま打つ
            CloseDirectMenu(s, $"【持ち駒】 {r.label}を置いた（残り {hand - 1} 枚）");
            SubmitMenuDrop(MatchAction.Drop(r.pieceType, cell), me);
            return;
        }
        if (!Dispatch(MatchAction.Forge(r.pieceType)))
        {
            ShowStatus($"【錬成：{r.label}】 今は錬成できません");
            return;
        }
        if (IsOnlineMatch) return; // オンライン：錬成がサーバーから戻って持ち駒に入るのを待つ（置くマスの選択のまま。もう一度決定で置く）
        SubmitMenuDrop(MatchAction.Drop(r.pieceType, cell), me);
        CloseDirectMenu(s, $"【錬成】 {r.label}を置いた（エナジー -{r.cost}）");
    }

    // 錬成した駒を置く：合戦将棋型は次の tick に（EnqueueRealtime）、本将棋型（棋士戦）はすぐ打つ（錬成は手番を使わないので、打つ手で手番が終わる）
    void SubmitMenuDrop(MatchAction drop, PlayerType me)
    {
        if (IsRealtime) EnqueueRealtime(drop, me);
        else Dispatch(drop);
    }

    // ------------------------------------------------------------
    //  魔法メニュー（X）→ 対象を選ぶ／すぐ発動
    // ------------------------------------------------------------

    // 魔法メニューを開く：いちばん安い魔法を選んだところから始める
    void OpenMagicMenu(InputSeat s)
    {
        GetSkillMenuOrder(MenuOwner(s), menuOrderBuffer);
        if (menuOrderBuffer.Count == 0)
        {
            ShowStatus("【魔法】 編成した魔法がありません");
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
            GetSkillMenuOrder(MenuOwner(s), menuOrderBuffer);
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
        PlayerType me = MenuOwner(s);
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
        PlayerType me = MenuOwner(s);
        SkillDeck deck = GetSkillDeck(me);
        int i = ValidSkillSlot(deck, s.MenuSkillIndex);
        if (i < 0) return;
        SkillDefinition skill = deck.skills[i];
        SeatKeys k = s.Keys;
        string reason = SkillBlockReason(me, skill);
        ShowStatus($"【魔法を選ぶ】 {skill.skillName}（{skill.cost} エナジー）{(reason != null ? $"　× {reason}" : "")}\n" +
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
        if (!IsAimingSkill(s) && k.IsPressed(SeatAction.MenuNext)) RotateTargetOrient(); // RB（剣・ボムの向きは HandleAim が読む）（LB は範囲の向きのボタン：HandleTargetSelection が読む）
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
        ShowStatus(notice ?? (s.Keys.DirectKing ? DirectIdleHint(s.Keys) : ShogiRaidIdleHint(s.Keys, ForgeRecipes.Count > 0, IsVersus)));
    }

    // 局面を読み込んだときなど：席のメニューを閉じる（案内文は変えない。合戦将棋型は両方の席、本将棋型（棋士戦）は共通の席）
    void ResetDirectMenus()
    {
        if (realtimeSeats == null)
        {
            if (sharedSeat.Menu != DirectMenu.None)
            {
                sharedSeat.Menu = DirectMenu.None;
                sharedSeat.PlacingRecipe = null;
                MarkSelectionsDirty();
            }
            return;
        }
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
        return $"{k.KingMoveLabel}：王将を動かす（斜めも） ／ {k.AttackLabel}＋方向：攻撃 ／ {k.LabelOf(SeatAction.ForgeMenu)}：錬成 ／ {k.LabelOf(SeatAction.MagicMenu)}：魔法";
    }

    // 本将棋型の短い案内（メニューを閉じたとき）。駒はカーソルで選んで動かす。forge：この対局で錬成できるか（棋士戦は NORMAL の設定）。
    // versus：通常対局（自分の駒を全部動かせる。棋士戦は王将だけ）
    public static string ShogiRaidIdleHint(SeatKeys k, bool forge, bool versus)
    {
        string piece = versus ? "駒" : "王将";
        return $"{k.MoveLabel}：カーソル ／ {piece}で {k.LabelOf(SeatAction.Ok)} → 光っているマスで {k.LabelOf(SeatAction.Ok)}：{piece}を動かす ／ " +
               (forge ? $"{k.LabelOf(SeatAction.ForgeMenu)}：錬成 ／ " : "") + $"{k.LabelOf(SeatAction.MagicMenu)}：魔法";
    }

    // 王将の直接操作の操作の一覧（開始時の案内文・HUD・ルール説明）
    public static string DirectKeyHint(SeatKeys k)
    {
        return $"王将の移動 {k.KingMoveLabel}（斜めも。倒し続けると続けて動く）・攻撃 {k.AttackLabel}＋方向・錬成 {k.LabelOf(SeatAction.ForgeMenu)}・魔法 {k.LabelOf(SeatAction.MagicMenu)}・" +
               $"メニューの中：{k.MenuCycleLabel} で選ぶ／{k.LabelOf(SeatAction.Ok)} で決定／{k.LabelOf(SeatAction.Cancel)} で戻る・時間停止の解除 {k.LabelOf(SeatAction.Release)}";
    }
}

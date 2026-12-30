using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// 操作する席 1 つ分の入力の状態（カーソル・駒や持ち駒の選択・成りの確認・狙撃や魔法の対象選択）。
//
//  ・本将棋型：席は 1 つ（Shared）。手番のプレイヤーが操作する（キーは棋士戦と同じ SeatKeys.ShogiRaid）
//  ・合戦将棋型：席は先手・後手の 2 つ。1 台のキーボードを左右に分け（SeatKeys.KassenSente / KassenGote）、
//    それぞれのカーソルで同時に操作する。自分の駒・自分の持ち駒・自分の魔法のキーを使えば、その人の行動になる
//
// GameSystem の選択状態のフィールド（selectedPiece など）は、今の席（GameSystem の seat）のここを指す。
// 席の入力を処理する間と、その席の行動を実行する間だけ、GameSystem がその席に切り替える（GameSystem.Realtime.cs）
public class InputSeat
{
    public readonly PlayerType? Owner; // 合戦将棋型の席の持ち主（本将棋型の共通の席は null）
    public readonly SeatKeys Keys;
    public GameCursor Cursor;

    // ---- 選択の状態（もとは GameSystem のフィールド） ----
    public GamePiece SelectedPiece;
    public bool IsSelectingHand;
    public bool IsDroppingHand;
    public PieceType SelectedHandType;
    public readonly List<PieceType> AvailableHandTypes = new List<PieceType>();
    public int SelectedHandIndex;

    public bool IsWaitingForPromoteChoice;
    public int PendingFromX, PendingFromY, PendingToX, PendingToY;
    public bool PromoteChoice = true;

    public readonly List<Vector2Int> MovablePositions = new List<Vector2Int>();
    public readonly List<GamePiece> HighlightedPieces = new List<GamePiece>();

    public object TargetSelection;                 // GameSystem.TargetSelection（魔法・必殺技の対象選択中。なければ null）
    public Vector2Int LastPreviewCursor;
    public readonly List<Vector2Int> PreviewPanels = new List<Vector2Int>(); // 対象選択中に光らせているマス（合戦将棋型の表示の重ね合わせ用）

    public bool IsSelectingSnipeTarget;
    public GamePiece SnipingPiece;
    public readonly List<Vector2Int> SnipeTargets = new List<Vector2Int>();

    // この席で最後に出した案内文（合戦将棋型の HUD に席ごとに出す）
    public string Status = "";

    // パッドの錬成で選んでいるレシピの番号（LT を押しながら十字キーで選び、LT ＋ A で錬成する）
    public int PadForgeIndex;

    // ---- 討伐任務のメニュー（SeatKeys.RaidMenus）・王将の直接操作（SeatKeys.DirectKing）。GameSystem.DirectKing.cs ----
    public DirectMenu Menu;              // 開いているメニュー（None なら王将を動かせる）
    public readonly RingMenu Ring = new RingMenu(); // リングの開き方・ページ・倒している方向（RingMenu.cs・GameSystem.Ring.cs）
    public int MenuForgeIndex = -1;      // 錬成のリングで選んでいるレシピの番号（-1 = まだ選んでいない）
    public int MenuSkillIndex = -1;      // 魔法のリングで選んでいる魔法の枠の番号（-1 = まだ選んでいない）
    public ForgeRecipe PlacingRecipe;    // 置く場所を選んでいる錬成の駒（Menu = ForgePlace のとき）
    public Vector2Int CursorHeldDir;     // カーソルを動かしている向き（倒し続けたときの繰り返し用）
    public float CursorRepeatAt;         // 次にカーソルを繰り返し動かす時刻（Time.unscaledTime）
    // 攻撃のボタン（A）を一度離すまで攻撃しないか。メニューの決定・RT ＋ A の A を押したままにしても、体当たりにならないようにする
    public bool AttackWaitsRelease = true;

    public InputSeat(PlayerType? owner, SeatKeys keys)
    {
        Owner = owner;
        Keys = keys;
    }

    // 何かを選んでいる途中か
    public bool IsBusySelecting =>
        SelectedPiece != null || IsSelectingHand || IsDroppingHand || IsWaitingForPromoteChoice || TargetSelection != null || IsSelectingSnipeTarget;
}

// 王将の直接操作（討伐任務）で開いているメニュー
//  None       … メニューなし（左スティック・十字キーで王将が動く）
//  Forge      … 錬成する駒をリングで選んでいる（RB を押したまま方向で選び、離して決定。Y で開いたときは A で決定）
//  ForgePlace … 錬成した駒を置くマスを選んでいる（カーソルで盤全体から選び、A で置く）
//  Magic      … 発動する魔法をリングで選んでいる（LB を押したまま方向で選び、離して決定。X で開いたときは A で決定。対象を選ぶ魔法はそのまま対象選択へ）
// Forge・ForgePlace・Magic の間は王将は動かない
public enum DirectMenu { None, Forge, ForgePlace, Magic }

// 席の操作（キーボードのキーとパッドのボタンの両方に割り当てる）。
// ForgeMenu・MagicMenu（開いたままのリング）・ForgeRing・MagicRing（押したままのリング。パッドだけ）は討伐任務のメニュー（SeatKeys.RaidMenus）だけで使う。
// MenuPrev・MenuNext は、対象を選ぶときの範囲の向き（LB・RB）
// Attack は王将の直接操作（SeatKeys.DirectKing）だけで使う（押しながら動かすと体当たり）
public enum SeatAction { Up, Down, Left, Right, Ok, Cancel, Hand, Special, Release, Orient, NoPromote, ForgeMenu, MagicMenu, MenuPrev, MenuNext, ForgeRing, MagicRing, Attack }

// 席のキーの割り当て（キーボード）と、パッドの割り当て。
//
// パッド（Xbox のコントローラーの名前。どの席も同じ割り当て）：
//   十字キー・左スティック：カーソル　A 決定　B 取消　View 時間停止の解除
//   LB 魔法のリング　RB 錬成のリング（押したまま方向で選び、離して決定）　X 魔法　Y 錬成（押すと開いたまま）　対象を選ぶ間の LB・RB は範囲の向き
//   RT を押しながら A・B・X・Y・RB：魔法 1〜5（編成の枠の順）
//   LT を押しながら十字キー：錬成するレシピを選ぶ　LT を押しながら A：錬成
//   （LT・RT を押している間は、ほかのボタンと十字キーはふだんの操作にならない）
//   Menu は一時停止（RulesOverlayView が読む）。成らないの J に当たるボタンはない（十字キーで「成らない」を選んで A）
// どのパッドを読むかは PadSlot（合戦将棋型の 2 人対戦は先手 0・後手 1。ほかは -1 = どのパッドでも）
public class SeatKeys
{
    public string Name;
    public Key[] Up, Down, Left, Right;
    public Key[] Ok, Cancel;
    public Key[] Hand, Special, Release, Orient, NoPromote;
    public Key[] Forge;  // 錬成（レシピの順）
    public Key[] Attack; // 押しながら動かすと攻撃（王将の直接操作だけ）
    public Key[] Skills; // 魔法（編成の枠の順。空なら キーでは使えない＝スキルボタンをクリック）

    // 決定・取消を GameController（F・Space の押下の検出）で読むか（本将棋型の今までの操作）
    public bool UsesGameController;

    // 読むパッドの番号（-1 = どのパッドでも。合戦将棋型の 2 人対戦は先手 0・後手 1）
    public int PadSlot = -1;

    // 王将を直接動かす席か（討伐任務。GameSystem.DirectKing.cs）：
    //   左スティック・十字キー（キーボードは W・A・S・D／矢印。同時押しで斜め）で王将が 8 方向へ 1 マスずつ動く（倒し続けると続けて動く）。
    //   ボス・相手の駒のマスへは、A（キーボードは F・Enter・Space）を押しながら動かしたときだけ入る（体当たり）。
    //   錬成は RB（キーボード H）を押したまま方向で駒を選んで離す → 盤全体からマスを選んで A で置く。
    //   魔法は LB（キーボード E）を押したまま方向で魔法を選んで離す → 対象を選ぶ魔法はマスを選んで A、選ばない魔法はすぐ発動（超常魔法は A も要る）。
    //   Y・X（キーボードは短く押す）なら開いたままになり、方向で選んで A で決定。リングを開いている間は王将は動かない
    public bool DirectKing;

    // 錬成・魔法を、討伐任務のメニュー（リング。RB・Y（H）で錬成・LB・X（E）で魔法 → 方向で選ぶ）で使う席か。
    // DirectKing の席はいつもそう。棋士戦（ShogiRaid）は王将をカーソルで動かす（本将棋型の操作）まま、メニューだけほかのボスと同じにする
    public bool RaidMenus;

    static Key[] K(params Key[] keys) => keys;

    // 本将棋型（今までどおり）：WASD・矢印でカーソル、F 決定、Space 取消、H 持ち駒、E 必殺技、G 狙撃、Q 解除、R 向き、J 成らない、Z・X・C・V 錬成
    public static readonly SeatKeys Shared = new SeatKeys
    {
        Name = "共通",
        Up = K(Key.W, Key.UpArrow), Down = K(Key.S, Key.DownArrow), Left = K(Key.A, Key.LeftArrow), Right = K(Key.D, Key.RightArrow),
        Ok = K(Key.F), Cancel = K(Key.Space),
        Hand = K(Key.H), Special = K(Key.E), Release = K(Key.Q), Orient = K(Key.R), NoPromote = K(Key.J),
        Forge = K(Key.Z, Key.X, Key.C, Key.V),
        Skills = K(),
        UsesGameController = true,
    };

    // 棋士戦・本将棋型の通常対局：キーは Shared と同じ。錬成・魔法はほかのボスと同じメニュー（RaidMenus）で使う
    //   （持ち駒のキー H・パッドの Y で錬成のリング、必殺技のキー E・パッドの X で魔法のリング。持ち駒も錬成のリングから置く。駒の必殺技はない）
    public static readonly SeatKeys ShogiRaid = new SeatKeys
    {
        Name = "プレイヤー",
        Up = Shared.Up, Down = Shared.Down, Left = Shared.Left, Right = Shared.Right,
        Ok = Shared.Ok, Cancel = Shared.Cancel,
        Hand = Shared.Hand, Special = Shared.Special, Release = Shared.Release, Orient = Shared.Orient, NoPromote = Shared.NoPromote,
        Forge = K(Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N, Key.M, Key.Comma, Key.Period, Key.Slash, Key.Semicolon),
        Skills = Shared.Skills,
        UsesGameController = true,
        RaidMenus = true,
    };

    // 合戦将棋型の 2人で対戦は、討伐任務の操作（王将の直接操作とメニュー）を、キーボードの左右に 1 人分ずつ置く。
    // 先手（左側）：WASD で王将、F・Space を押しながらで攻撃、H 錬成のリング、E 魔法のリング（メニューの中は F 決定・Space 戻る）、Q 解除、R 向き、Z・X・C・V 錬成、1〜5 魔法
    public static readonly SeatKeys KassenSente = new SeatKeys
    {
        Name = "先手",
        Up = K(Key.W), Down = K(Key.S), Left = K(Key.A), Right = K(Key.D),
        Ok = K(Key.F), Cancel = K(Key.Space),
        Hand = K(Key.H), Special = K(Key.E), Release = K(Key.Q), Orient = K(Key.R), NoPromote = K(),
        Forge = K(Key.Z, Key.X, Key.C, Key.V),
        Attack = K(Key.F, Key.Space),
        Skills = K(Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5),
        PadSlot = 0, // 1 つ目のパッド
        DirectKing = true,
        RaidMenus = true,
    };

    // 後手（右側）：矢印で王将、Enter・右 Shift を押しながらで攻撃、K 錬成のリング、O 魔法のリング（メニューの中は Enter 決定・右 Shift か Backspace で戻る）、U 解除、P 向き、N・M・,・. 錬成、6〜0 魔法
    public static readonly SeatKeys KassenGote = new SeatKeys
    {
        Name = "後手",
        Up = K(Key.UpArrow), Down = K(Key.DownArrow), Left = K(Key.LeftArrow), Right = K(Key.RightArrow),
        Ok = K(Key.Enter, Key.NumpadEnter), Cancel = K(Key.RightShift, Key.Backspace),
        Hand = K(Key.K), Special = K(Key.O), Release = K(Key.U), Orient = K(Key.P), NoPromote = K(),
        Forge = K(Key.N, Key.M, Key.Comma, Key.Period),
        Attack = K(Key.Enter, Key.RightShift, Key.NumpadEnter),
        Skills = K(Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0),
        PadSlot = 1, // 2 つ目のパッド
        DirectKing = true,
        RaidMenus = true,
    };

    // 討伐任務・合戦将棋型の CPU と対戦：人の席は 1 つなので、キーボード全体を使う（name は「プレイヤー」「先手」「後手」）。
    // 錬成できる駒が多いので、錬成のキーを Z・X・C・V・B・N・M・,・.・/・; まで使う（押すとその駒を置く場所の選択へ。12 種目からはメニューだけ）。
    // 王将を直接動かす（DirectKing）：H で錬成のリング、E で魔法のリング、Q 解除、R 向き、1〜8 魔法。
    // 攻撃は決定のキーと Space（メニューの外では取消を使わない。W・A・S・D を押しながら親指で押せる）
    public static SeatKeys RaidSolo(string name)
    {
        return new SeatKeys
        {
            Name = name,
            Up = K(Key.W, Key.UpArrow), Down = K(Key.S, Key.DownArrow), Left = K(Key.A, Key.LeftArrow), Right = K(Key.D, Key.RightArrow),
            Ok = K(Key.F, Key.Enter, Key.NumpadEnter), Cancel = K(Key.Space, Key.Backspace),
            Hand = K(Key.H), Special = K(Key.E), Release = K(Key.Q), Orient = K(Key.R), NoPromote = K(),
            Forge = K(Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N, Key.M, Key.Comma, Key.Period, Key.Slash, Key.Semicolon),
            Attack = K(Key.F, Key.Space, Key.Enter, Key.NumpadEnter),
            Skills = K(Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8),
            DirectKing = true,
            RaidMenus = true,
        };
    }

    // keys のどれかがこのフレームに押されたか
    public static bool Pressed(Key[] keys)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || keys == null) return false;
        foreach (Key k in keys)
        {
            if (kb[k].wasPressedThisFrame) return true;
        }
        return false;
    }

    // key がこのフレームに押されたか（1 キー版。毎フレーム new[] { key } を作らないためのもの）
    public static bool Pressed(Key key)
    {
        Keyboard kb = Keyboard.current;
        return kb != null && kb[key].wasPressedThisFrame;
    }

    // この席のキーのどれかがこのフレームに押されたか（合戦将棋型で、どちらの席の入力を処理するかを決める）。
    // 毎フレーム両方の席で呼ばれるので、yield の列挙（GC が出る）を使わずに、各配列を順に調べる
    public bool AnyPressed()
    {
        return Pressed(Up) || Pressed(Down) || Pressed(Left) || Pressed(Right)
            || Pressed(Ok) || Pressed(Cancel)
            || Pressed(Hand) || Pressed(Special) || Pressed(Release) || Pressed(Orient) || Pressed(NoPromote)
            || Pressed(Forge) || Pressed(Skills)
            || PadInput.AnyDir(PadSlot) || PadInput.AnyButton(PadSlot);
    }

    // ------------------------------------------------------------
    //  操作ごとの判定（キーボードとパッドの両方）
    // ------------------------------------------------------------

    public Key[] KeysOf(SeatAction a)
    {
        switch (a)
        {
            case SeatAction.Up: return Up;
            case SeatAction.Down: return Down;
            case SeatAction.Left: return Left;
            case SeatAction.Right: return Right;
            case SeatAction.Ok: return Ok;
            case SeatAction.Cancel: return Cancel;
            case SeatAction.Hand: return Hand;
            case SeatAction.Special: return Special;
            case SeatAction.Release: return Release;
            case SeatAction.Orient: return Orient;
            case SeatAction.NoPromote: return NoPromote;
            case SeatAction.ForgeMenu: return Hand;     // 王将の直接操作：持ち駒のキー（H）で錬成のリング
            case SeatAction.MagicMenu: return Special;  // 王将の直接操作：必殺技のキー（E）で魔法のリング
            case SeatAction.Attack: return Attack;
            // MenuPrev・MenuNext・ForgeRing・MagicRing はキーボードのキーなし（リングは H・E を押したままでも同じ）
        }
        return null;
    }

    // 操作 a がこのフレームに押されたか（キーボードのキーかパッドのボタン）
    public bool IsPressed(SeatAction a) => Pressed(KeysOf(a)) || PadPressed(a);

    // 操作 a のパッドのボタン（なければ null）
    static PadInput.Button? PadButtonOf(SeatAction a)
    {
        switch (a)
        {
            case SeatAction.Ok: return PadInput.Button.A;
            case SeatAction.Cancel: return PadInput.Button.B;
            case SeatAction.Hand: return PadInput.Button.X;
            case SeatAction.Special: return PadInput.Button.Y;
            case SeatAction.Orient: return PadInput.Button.LB;
            case SeatAction.Release: return PadInput.Button.View;
            case SeatAction.ForgeMenu: return PadInput.Button.Y;
            case SeatAction.MagicMenu: return PadInput.Button.X;
            case SeatAction.MenuPrev: return PadInput.Button.LB;
            case SeatAction.MenuNext: return PadInput.Button.RB;
            case SeatAction.MagicRing: return PadInput.Button.LB;
            case SeatAction.ForgeRing: return PadInput.Button.RB;
            case SeatAction.Attack: return PadInput.Button.A;
        }
        return null;
    }

    // カーソル・王将を今倒している方向（斜めを含む 8 方向。x = 右 +1・左 -1、y = 上 +1・下 -1。なければ (0, 0)）。
    // キーボードは上下左右のキーを押している分を合わせる（同時押しで斜め）。パッドは十字キー・左スティック（PadInput.HeldDir8）。
    // LT・RT を押している間のパッドは読まない。リングで方向を選んだあとは、一度中央に戻るまで倒していないことにする
    public Vector2Int HeldDir8() => IsDirBlocked ? Vector2Int.zero : RawDir8();

    // リングで選んだ方向を倒したまま閉じた：中央に戻るまで、王将・カーソル・発動する向きに使わない
    public void BlockDirUntilNeutral() => dirBlocked = RawDir8() != Vector2Int.zero;
    private bool dirBlocked;

    bool IsDirBlocked
    {
        get
        {
            if (dirBlocked && RawDir8() == Vector2Int.zero) dirBlocked = false;
            return dirBlocked;
        }
    }

    // 操作 a のボタン・キーを押しているか（リングを押したままにしているか）
    public bool IsHeld(SeatAction a)
    {
        PadInput.Button? b = PadButtonOf(a);
        return Held(KeysOf(a)) || (b.HasValue && PadInput.Held(b.Value, PadSlot));
    }

    // 倒している方向をそのまま読む（リングの選択に使う）
    public Vector2Int RawDir8()
    {
        int x = (Held(Right) ? 1 : 0) - (Held(Left) ? 1 : 0);
        int y = (Held(Up) ? 1 : 0) - (Held(Down) ? 1 : 0);
        if (x != 0 || y != 0) return new Vector2Int(x, y);
        if (!PadInput.Has(PadSlot) || PadModifierHeld) return Vector2Int.zero;
        return PadInput.HeldDir8(PadSlot);
    }

    // keys のどれかを押しているか
    public static bool Held(Key[] keys)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || keys == null) return false;
        foreach (Key k in keys)
        {
            if (kb[k].isPressed) return true;
        }
        return false;
    }

    // 攻撃のボタン（A）・キーを押しているか（王将の直接操作。LT・RT を押しているかは見ない）
    public bool AttackHeld => Held(Attack) || PadInput.Held(PadInput.Button.A, PadSlot);

    // 操作 a がパッドでこのフレームに押されたか。LT（錬成）・RT（魔法）を押している間は、ふだんの操作にしない
    public bool PadPressed(SeatAction a)
    {
        if (!PadInput.Has(PadSlot) || PadModifierHeld) return false;
        if ((a == SeatAction.Up || a == SeatAction.Down || a == SeatAction.Left || a == SeatAction.Right) && IsDirBlocked) return false;
        switch (a)
        {
            case SeatAction.Up: return PadInput.Pressed(PadInput.Dir.Up, PadSlot);
            case SeatAction.Down: return PadInput.Pressed(PadInput.Dir.Down, PadSlot);
            case SeatAction.Left: return PadInput.Pressed(PadInput.Dir.Left, PadSlot);
            case SeatAction.Right: return PadInput.Pressed(PadInput.Dir.Right, PadSlot);
        }
        PadInput.Button? b = PadButtonOf(a);
        return b.HasValue && PadInput.Pressed(b.Value, PadSlot);
    }

    // LT（錬成）か RT（魔法）を押しているか
    public bool PadModifierHeld => PadForgeHeld || PadSkillHeld;
    public bool PadForgeHeld => PadInput.Held(PadInput.Button.LT, PadSlot);
    public bool PadSkillHeld => !PadForgeHeld && PadInput.Held(PadInput.Button.RT, PadSlot);

    // 魔法のパッドのボタン（RT を押しながら。編成の枠の順）
    static readonly PadInput.Button[] PadSkillButtons =
        { PadInput.Button.A, PadInput.Button.B, PadInput.Button.X, PadInput.Button.Y, PadInput.Button.RB };

    // このフレームに押された魔法の番号（キーボードの Skills か、RT ＋ A・B・X・Y・RB。なければ -1）
    public int SkillPressedIndex()
    {
        if (Skills != null)
        {
            for (int i = 0; i < Skills.Length; i++)
            {
                if (Pressed(Skills[i])) return i;
            }
        }
        if (PadInput.Has(PadSlot) && PadSkillHeld)
        {
            for (int i = 0; i < PadSkillButtons.Length; i++)
            {
                if (PadInput.Pressed(PadSkillButtons[i], PadSlot)) return i;
            }
        }
        return -1;
    }

    // パッドの錬成：LT を押しながらの十字キー（-1 前・+1 次・0 なし）と、LT ＋ A
    public int PadForgeStep()
    {
        if (!PadInput.Has(PadSlot) || !PadForgeHeld) return 0;
        if (PadInput.Pressed(PadInput.Dir.Left, PadSlot) || PadInput.Pressed(PadInput.Dir.Up, PadSlot)) return -1;
        if (PadInput.Pressed(PadInput.Dir.Right, PadSlot) || PadInput.Pressed(PadInput.Dir.Down, PadSlot)) return 1;
        return 0;
    }

    public bool PadForgeConfirm() => PadInput.Has(PadSlot) && PadForgeHeld && PadInput.Pressed(PadInput.Button.A, PadSlot);

    // ------------------------------------------------------------
    //  表示名（ふだんは Xbox のコントローラーのボタン名。PadInput.AlwaysPadLabels）
    // ------------------------------------------------------------

    // 案内をパッドのボタン名で出すか
    public bool ShowsPad => PadInput.ShowPadLabelsFor(PadSlot);

    // 操作 a の表示名（パッドならボタン名、キーボードなら 1 つ目のキー）
    public string LabelOf(SeatAction a)
    {
        if (ShowsPad)
        {
            if (a == SeatAction.Up || a == SeatAction.Down || a == SeatAction.Left || a == SeatAction.Right) return PadInput.DirName;
            PadInput.Button? b = PadButtonOf(a);
            return b.HasValue ? PadInput.Name(b.Value) : "";
        }
        return Label(KeysOf(a));
    }

    // カーソル移動の表示名（「W・A・S・D」／「十字キー」）
    public string MoveLabel => ShowsPad ? PadInput.DirName : Labels(Up, Left, Down, Right);

    // 魔法 index の表示名（「1」／「RT+A」。なければ ""）。討伐任務のパッドはリング（LB）から選ぶので ""
    public string SkillLabel(int index)
    {
        if (ShowsPad)
        {
            if (RaidMenus) return "";
            return index >= 0 && index < PadSkillButtons.Length ? "RT+" + PadInput.Name(PadSkillButtons[index]) : "";
        }
        return Label(Skills, index);
    }

    // リングを開くボタンの表示名（「LB」「RB」／「E」「H」）
    public string RingLabel(bool forge) => LabelOf(ShowsPad ? (forge ? SeatAction.ForgeRing : SeatAction.MagicRing) : (forge ? SeatAction.ForgeMenu : SeatAction.MagicMenu));

    // リングの中で選ぶ操作の表示名（「左スティック」／「W・A・S・D」）
    public string RingPickLabel => ShowsPad ? "左スティック" : Labels(Up, Left, Down, Right);

    // 対象を選ぶときに、範囲の向きを変える操作の表示名（「LB・RB」／「A・D」）
    public string MenuCycleLabel => ShowsPad ? $"{PadInput.Name(PadInput.Button.LB)}・{PadInput.Name(PadInput.Button.RB)}" : Labels(Left, Right);

    // 王将を動かす操作の表示名（王将の直接操作。「左スティック・十字キー」／「W・A・S・D」）
    public string KingMoveLabel => ShowsPad ? "左スティック・" + PadInput.DirName : Labels(Up, Left, Down, Right);

    // 攻撃のボタンの表示名（王将の直接操作。「A」／「F・Space」）
    public string AttackLabel => ShowsPad ? LabelOf(SeatAction.Attack) : $"{Label(Attack, 0)}・{Label(Attack, 1)}";

    // 魔法のキーのまとめ（「1〜5」／「RT+A・B・X・Y・RB」。なければ ""）
    public string SkillRangeLabel
    {
        get
        {
            if (ShowsPad && RaidMenus) return $"{RingLabel(false)}（リング）";
            if (ShowsPad) return "RT+A・B・X・Y・RB";
            if (Skills == null || Skills.Length == 0) return "";
            return $"{Label(Skills, 0)}〜{Label(Skills, Skills.Length - 1)}";
        }
    }

    // 錬成のキーのまとめ（「Z・X」「Z〜;（錬成パネルの順）」／「LT+十字キーで選んで LT+A」。王将の直接操作のパッドは「RB（リング）」）
    public string ForgeRangeLabel
    {
        get
        {
            if (ShowsPad && RaidMenus) return $"{RingLabel(true)}（リング）";
            if (ShowsPad) return "LT+十字キーで選んで LT+A";
            if (Forge == null || Forge.Length == 0) return "";
            if (Forge.Length > 4) return $"{Label(Forge, 0)}〜{Label(Forge, Forge.Length - 1)}（錬成パネルの順）";
            List<string> names = new List<string>();
            for (int i = 0; i < Forge.Length; i++) names.Add(Label(Forge, i));
            return string.Join("・", names);
        }
    }

    // keys[index] の表示名（なければ ""）
    public static string Label(Key[] keys, int index = 0)
    {
        if (keys == null || index < 0 || index >= keys.Length) return "";
        return KeyName(keys[index]);
    }

    // 複数のキーをまとめた表示名（「W・A・S・D」など）
    public static string Labels(params Key[][] groups)
    {
        List<string> names = new List<string>();
        foreach (Key[] keys in groups)
        {
            string n = Label(keys);
            if (!string.IsNullOrEmpty(n)) names.Add(n);
        }
        return string.Join("・", names);
    }

    public static string KeyName(Key k)
    {
        switch (k)
        {
            case Key.UpArrow: return "↑";
            case Key.DownArrow: return "↓";
            case Key.LeftArrow: return "←";
            case Key.RightArrow: return "→";
            case Key.Enter: return "Enter";
            case Key.NumpadEnter: return "Enter";
            case Key.Backspace: return "BackSpace";
            case Key.RightShift: return "右Shift";
            case Key.Space: return "Space";
            case Key.Digit0: return "0";
            case Key.Digit1: return "1";
            case Key.Digit2: return "2";
            case Key.Digit3: return "3";
            case Key.Digit4: return "4";
            case Key.Digit5: return "5";
            case Key.Digit6: return "6";
            case Key.Digit7: return "7";
            case Key.Digit8: return "8";
            case Key.Digit9: return "9";
            case Key.Comma: return ",";
            case Key.Period: return ".";
            case Key.Slash: return "/";
            case Key.Semicolon: return ";";
            default: return CachedName(k);
        }
    }

    // 上の一覧にないキーの表示名（k.ToString()）。ForgePanelView などが毎フレーム呼ぶので、キーごとに 1 回だけ作って使い回す
    static readonly Dictionary<int, string> otherKeyNames = new Dictionary<int, string>();

    static string CachedName(Key k)
    {
        if (!otherKeyNames.TryGetValue((int)k, out string name))
        {
            name = k.ToString();
            otherKeyNames[(int)k] = name;
        }
        return name;
    }
}

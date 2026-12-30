using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;

// 駒錬成と火薬の爆発（Prototype の effects.js の forge / explode・play.js の stepPiece）。GameSystem の続き（partial）。
//
//  ・錬成：エナジーを払って駒を作り、持ち駒に加える（錬成ボタン・Z〜V キー・パッド）。MatchConfig.ForgeEndsTurn が false なら手番は続く
//  ・火薬：駒が火薬のマスに入ると、重なった瞬間に爆発する（EnterGunpowder）。爆発（Explode）は火薬と魔法「爆発」で共通
//  ・レシピの一覧の設定（forgeRecipeBook）は GameSystem.cs にある
public partial class GameSystem
{
    private static readonly List<ForgeRecipe> NoRecipes = new List<ForgeRecipe>();

    public IReadOnlyList<ForgeRecipe> ForgeRecipes
    {
        get
        {
            if (raidRecipes != null) return raidRecipes; // 討伐任務：編成で選んだ錬成駒。通常対局：全部の種類（席ごとに IsForgePicked で絞る）
            if (forgeRecipeBook == null) forgeRecipeBook = ForgeRecipeBook.LoadDefault();
            return forgeRecipeBook != null ? forgeRecipeBook.recipes : NoRecipes;
        }
    }

    // side が編成で recipe を選んでいるか（錬成できる駒か）。通常対局は席ごとに錬成駒を選び、選んでいない種類は持ち駒にあるときだけ置ける。ほかは ForgeRecipes がそのまま選んだ駒
    public bool IsForgePicked(PlayerType side, ForgeRecipe recipe)
    {
        if (recipe == null) return false;
        if (!IsVersus) return true;
        SkillDeck deck = GetSkillDeck(side);
        return deck == null || deck.CanForge(recipe.pieceType);
    }

    // side の一覧・リングに recipe を出すか：編成で選んだ駒と、持ち駒にある駒
    public bool IsForgeShown(PlayerType side, ForgeRecipe recipe) => IsForgePicked(side, recipe) || PlaceableHandOf(side, recipe) > 0;

    // 錬成した（演出用）
    public event System.Action<PlayerType, ForgeRecipe> Forged;
    // 爆発が起きた（範囲の駒が消失する前に呼ばれる。演出用）
    public event System.Action<ExplosionInfo> Exploded;

    public const string ReasonExplosion = "爆発";

    // 演出の長さ（秒）。盤面はすぐ変わるので、手番の交代をこの分だけ遅らせて演出を見せる
    public const float ExplosionFxDuration = 0.9f; // 爆発が始まってから手番が替わるまで

    // 火薬のマスに入る（Prototype の play.js の stepPiece）：重なった瞬間に爆発する。
    // 取りではないので、エナジー・持ち駒化はなし。入った駒も吹き飛ぶ（王将だけは爆発に耐えて、そのマスに残る。討伐任務なら HP が 1 減る）。対局が終わったら true
    bool EnterGunpowder(GamePiece piece, int x, int y, bool promote)
    {
        Explode(x, y, MoveArrivalDelay(piece), piece, arriving: piece);

        // 爆発に耐えた（王将）：火薬が消えたマスへ進む
        if (IsOnBoard(piece) && !gameBoard.HasPieceAt(x, y))
        {
            gameBoard.UpdateBoardData(piece.X, piece.Y, x, y);
            piece.X = x;
            piece.Y = y;
            AnimatePieceMove(piece, GameHelper.CalcPanelLocation(x, y));
            BlastKing(piece);
            if (EnterCell(piece, x, y))
            {
                if (promote) PromotePiece(piece);
                CountMove(piece);
            }
        }
        return ResolveKingLoss();
    }

    // 火薬のマスに入って爆発させた駒 piece が討伐任務の王将なら、HP が 1 減る（BossEngine.BlastKing）。
    // 時間停止中は爆発が予定になるので、ここでは減らさず、時間が動き出して爆発したときに呼ぶ（ResolveTimeStopPending）
    public void BlastKing(GamePiece piece)
    {
        if (timeStop != null || piece == null || piece.type != PieceType.King) return;
        if (IsRaid && bossHost != null && !Policy.KingBlastproof) BossEngine<GamePiece>.BlastKing(bossHost, piece);
    }

    // 駒 piece が (x, y) に入ると、火薬の爆発で吹き飛ぶか（成りの確認を出さないために使う）
    bool WillBeDestroyedEntering(GamePiece piece, int x, int y)
    {
        GamePiece target = gameBoard.GetPieceAt(x, y);
        return target != null && target != piece && PieceRules.Detonates(piece, target) && PieceRules.IsDestroyedByExplosion(piece.type)
            && !PieceRules.IsInvincible(piece);
    }

    // 駒が移動先に着くまでの秒数（爆発の見た目を合わせる。PieceMoveAnimator の既定の長さ）
    static float MoveArrivalDelay(GamePiece piece)
    {
        return PieceMoveAnimator.StyleFor(piece) == PieceMoveStyle.Jump ? 0.35f : 0.28f;
    }

    // 爆発（Prototype の effects.js の explode）：中心 (cx, cy) の 3×3（MatchConfig.ExplosionRadius）の駒をすべて消失させる。
    // 消失なので、エナジー・持ち駒化はなし。王将は爆発では倒せない（MatchConfig.ExplosionSparesKing）。
    // entering は火薬のマスに入った駒（範囲の外から来ても一緒に吹き飛ぶ）。fxDelay は見た目を始めるまでの秒数。
    // 火薬・爆発スキル共通。王将が消えることはないが、呼び出し側で ResolveKingLoss を呼ぶこと
    // held は盤のデータにはいないが、その場に残っている駒（時間停止の「取られる予定」の駒など。範囲内なら一緒に消失する）。
    // 時間停止中は爆発の予定にする（火薬はその場に残り、火薬に入った駒はもう動かせない）。
    // arriving は、このマスに着いて爆発させた駒（合戦将棋型では、駒が着いて爆発するまでボスへのダメージを待つ。GameSystem.Strike.cs）
    public void Explode(int cx, int cy, float fxDelay = 0f, GamePiece entering = null, IEnumerable<GamePiece> held = null, GamePiece arriving = null)
    {
        if (timeStop != null)
        {
            DeferExplode(cx, cy, entering);
            return;
        }
        Debug.Log($"({cx}, {cy}) で爆発！");
        Exploded?.Invoke(new ExplosionInfo(cx, cy, fxDelay, entering));
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, fxDelay + ExplosionFxDuration);

        // 消す順は Prototype の explode と同じ（MagicKit.SquareArea の並び。火薬に入った駒は中心のマスの駒の前。
        // Prototype では入った駒が中心のマスに重なっている）。倒された初期配置の駒の記録の順がこの並びになる
        List<GamePiece> victims = new List<GamePiece>();
        int r = MatchConfig.ExplosionRadius;
        foreach (Vector2Int c in MagicKit.SquareArea(cx, cy, r))
        {
            if (c.x == cx && c.y == cy && entering != null && !victims.Contains(entering)) victims.Add(entering);
            GamePiece piece = gameBoard.GetPieceAt(c.x, c.y);
            if (piece != null && piece != entering && !victims.Contains(piece)) victims.Add(piece); // 巨人は何マス重なっても 1 回
        }
        if (entering != null && !victims.Contains(entering)) victims.Add(entering);
        if (held != null)
        {
            foreach (GamePiece q in held)
            {
                if (q == null || victims.Contains(q) || !IsOnBoard(q)) continue;
                if (Mathf.Abs(q.X - cx) <= r && Mathf.Abs(q.Y - cy) <= r) victims.Add(q);
            }
        }

        List<Vector2Int> chain = new List<Vector2Int>();
        bool effect = bossEffectActive;
        bossEffectActive = false; // 剣・弓矢などで爆発させても、爆発の分は魔法のダメージにしない（巨人は HP -1）
        foreach (GamePiece piece in victims)
        {
            if (!IsOnBoard(piece)) continue;
            if (!PieceRules.IsDestroyedByExplosion(piece.type))
            {
                Debug.Log($"({piece.X}, {piece.Y}) の王将は爆発に耐えた。");
                continue;
            }
            bool isOtherBomb = PieceRules.IsExplosive(piece.type) && (piece.X != cx || piece.Y != cy);
            int px = piece.X;
            int py = piece.Y;
            if (VanishPiece(piece, ReasonExplosion) && MatchConfig.ChainExplosion && isOtherBomb)
            {
                chain.Add(new Vector2Int(px, py));
            }
        }
        bossEffectActive = effect;

        // 討伐任務：範囲がボスに重なれば、1 回の爆発につき 1 回ダメージ
        if (Boss != null)
        {
            Vector2Int at = new Vector2Int(cx, cy);
            if (arriving == null || LaunchStrike(StrikeKind.Explosion, at, at, 0, arriving.player) == null)
            {
                HitBossCells(MagicKit.SquareArea(cx, cy, r), BossHit.Explosion);
            }
        }
        HitWallCells(MagicKit.SquareArea(cx, cy, r), "爆発", fxDelay); // 範囲の壁は 1 回ずつ攻撃を受ける

        // 誘爆（MatchConfig.ChainExplosion のときだけ）
        foreach (Vector2Int c in chain)
        {
            Explode(c.x, c.y, fxDelay + 0.3f, arriving: arriving);
        }
    }

    // 錬成のボタンを押せるか（操作できるとき・狙撃の対象選択中でない・ルールで錬成できる）
    public bool CanForge(ForgeRecipe recipe)
    {
        if (recipe == null || !CanActNow || isSelectingSnipeTarget || CurrentPlayer == null) return false;
        // 要塞・通常対局：持ち駒にある駒は、錬成せずに置ける（王将の直接操作の置くマスの選択へ）
        return FindRecipe(recipe.pieceType) == recipe && (PlaceableHandOf(ActiveSide, recipe) > 0 || !IsForgeBlocked(ActiveSide, recipe));
    }

    // 錬成する（錬成ボタン・Z・X キー）：「錬成」行動を Dispatch。できたら true。
    // 討伐任務（王将の直接操作・棋士戦）は、錬成した駒を自分で置くので、その駒を置くマスの選択を始める（GameSystem.DirectKing.cs）
    public bool Forge(ForgeRecipe recipe)
    {
        if (!CanForge(recipe)) return false;
        if (UsesRaidMenus(Seat))
        {
            if (!UsesDirectKing(Seat)) DeselectForRaidMenu();
            BeginForgePlacement(Seat, recipe);
            return true;
        }
        return Dispatch(MatchAction.Forge(recipe.pieceType));
    }

    // 錬成の実行（Dispatch の ExecutePlan から）
    void ExecuteForge(ForgeRecipe recipe)
    {
        Player player = CurrentPlayer;
        PlayerType side = player.PlayerType;
        player.ConsumePoint(recipe.cost);
        player.AddPieceToHand(recipe.pieceType);
        Debug.Log($"{side}：エナジーを {recipe.cost} 消費して「{recipe.label}」を錬成した！");

        if (Hud != null)
        {
            Hud.UpdateActiveHandDisplay(side, player.Hand);
        }
        if (isSelectingHand)
        {
            UpdateHandList();
            UpdateSelectingHandUI();
        }
        else if (!isDroppingHand && selectedPiece == null && Hud != null && !UsesDirectKing(Seat))
        {
            // （王将の直接操作は、錬成した駒をすぐ置くので出さない。置いたときの案内文を残す）
            Hud.SetStatusText($"【錬成】 {recipe.label}を持ち駒に加えた（エナジー -{recipe.cost}）" +
                (string.IsNullOrEmpty(IdleStatusText) ? "" : "\n" + IdleStatusText));
        }
        UpdateActivePlayerSkillUI();
        Forged?.Invoke(side, recipe);

        if (MatchConfig.ForgeEndsTurn)
        {
            ResetSelectionState();
            EndActionTurn();
        }
    }

    // キーボードで錬成（Z = 1つ目のレシピ、X = 2つ目、C = 3つ目）
    static readonly Key[] ForgeKeys = { Key.Z, Key.X, Key.C, Key.V };
    public static string ForgeKeyLabel(int index)
    {
        return index >= 0 && index < ForgeKeys.Length ? ForgeKeys[index].ToString() : "";
    }

    // 今の席（合戦将棋型は操作している席）の錬成のキー（ボタンの表示用）。
    // パッドの案内のときは、LT ＋ 十字キーで選んでいるレシピにだけ「LT+A」と出す。
    // 王将の直接操作（討伐任務）は、錬成のリングで選んでいるレシピに「A で決定」（置く場所を選んでいる間は「置く場所を選択中」）
    public string FocusForgeKeyLabel(int index)
    {
        if (UsesDirectKing(Seat))
        {
            if (index == FocusForgeMenuIndex)
            {
                if (Seat.Menu == DirectMenu.ForgePlace) return "置く場所を選択中";
                string ok = Seat.Keys.LabelOf(SeatAction.Ok);
                if (ok != forgeDecideKey)
                {
                    forgeDecideKey = ok;
                    forgeDecideLabel = $"{ok} で決定";
                }
                return forgeDecideLabel;
            }
            if (Seat.Keys.ShowsPad) return "";
            return SeatKeys.Label(Seat.Keys.Forge ?? ForgeKeys, index);
        }
        if (Seat.Keys.ShowsPad) return index == PadForgeSelection(ForgeRecipes, Seat.PadForgeIndex, 0) ? "LT+A" : "";
        return SeatKeys.Label(Seat.Keys.Forge ?? ForgeKeys, index);
    }

    // 「A で決定」の文字列（錬成パネルが毎フレーム読むので、キーが変わったときだけ作る）
    private string forgeDecideKey;
    private string forgeDecideLabel;

    void HandleForgeKeys(SeatKeys keys)
    {
        IReadOnlyList<ForgeRecipe> recipes = ForgeRecipes;

        // パッド：LT を押しながら十字キーでレシピを選び、LT ＋ A で錬成する
        int selected = PadForgeSelection(recipes, Seat.PadForgeIndex, keys.PadForgeStep());
        if (selected >= 0)
        {
            Seat.PadForgeIndex = selected;
            if (keys.PadForgeConfirm())
            {
                TryForgeByInput(recipes[selected]);
                return;
            }
        }

        Key[] forgeKeys = keys.Forge ?? ForgeKeys;
        for (int i = 0; i < recipes.Count && i < forgeKeys.Length; i++)
        {
            if (SeatKeys.Pressed(forgeKeys[i]))
            {
                TryForgeByInput(recipes[i]);
                return;
            }
        }
    }

    // パッドの錬成で選ぶレシピの番号：current から step（-1・0・+1）だけ進めた、空でないレシピ（なければ -1）。端は反対の端へ回る
    static int PadForgeSelection(IReadOnlyList<ForgeRecipe> recipes, int current, int step)
    {
        int n = recipes != null ? recipes.Count : 0;
        if (n == 0) return -1;
        int dir = step < 0 ? -1 : 1;
        int i = Mathf.Clamp(current, 0, n - 1);
        if (step != 0) i = (i + dir + n) % n;
        for (int tries = 0; tries < n; tries++)
        {
            if (recipes[i] != null) return i;
            i = (i + dir + n) % n;
        }
        return -1;
    }

    // キー・パッドで錬成する（エナジーが足りなければログに出す）
    void TryForgeByInput(ForgeRecipe recipe)
    {
        if (!Forge(recipe) && recipe != null && CurrentPlayer != null && !CurrentPlayer.HasEnoughPoint(recipe.cost))
        {
            Debug.Log($"「{recipe.label}」の錬成にはエナジーが {recipe.cost} 必要です");
        }
    }
}

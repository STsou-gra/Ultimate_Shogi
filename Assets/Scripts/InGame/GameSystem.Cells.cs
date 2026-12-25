using System.Collections.Generic;
using UnityEngine;

// マスの状態（破壊・炎上・落とし穴・壁）の共通入口（Prototype の effects.js の breakCell / setBurning / setTrap / setWall / enterCell）。
// GameSystem の続き（partial）。データは GameBoard.Cells（BoardCells）が持ち、見た目は BoardCellView が Cells.Changed を受けて更新する
public partial class GameSystem
{
    // マスの効果（炎上・落とし穴など）で消える駒が、そのマスに着くまでの秒数（EnterCell が消失の通知の間だけ入れる。演出が読む）
    private float enterCellFxDelay = 0f;
    public float EnterCellFxDelay => enterCellFxDelay;

    public BoardCells Cells => gameBoard != null ? gameBoard.Cells : null;
    public GameBoard Board => gameBoard;

    // マスを破壊する（対局終了まで戻らない）。そこにいた駒は消失し（魔法「翼」の駒は残る。鳥は消失する）、壁は崩れる。破壊したら true。
    // 王将が消えることもあるので、呼び出し側で ResolveKingLoss を呼ぶこと（スキルなら ExecuteSkill が呼ぶ）
    public bool BreakCell(int x, int y)
    {
        BoardCells cells = Cells;
        if (cells == null) return false;
        // 討伐任務：防壁・防壁に守られた駒のマスは壊さない（Prototype の effects.js の breakCell）
        GamePiece guarded = gameBoard.GetPieceAt(x, y);
        if (guarded != null && (PieceRules.IsWallPiece(guarded.type) || IsShieldedByWall(x, y))) return false;
        if (timeStop != null)
        {
            // 時間停止中は予定にする（時間が動き出してから破壊する）
            BoardCell c = cells.At(x, y);
            if (c == null || c.IsBroken) return false;
            DeferCell(TimeStopCellEffect.Break, x, y, timeStop.Owner, 0);
            return true;
        }
        GamePiece piece = gameBoard.GetPieceAt(x, y);
        // 巨人のマスは壊れない（巨人への攻撃は呼び出し側で 1 回だけ当てる：破壊砲・世界の終わり。Prototype の effects.js の breakCell）
        if (PieceRules.IsGiant(piece)) return false;
        if (!cells.Break(x, y)) return false;
        if (piece != null && !PieceRules.HasMagicWing(piece)) VanishPiece(piece, BoardCells.ReasonBroken);
        return true;
    }

    // マスを turns ターンのあいだ炎上させる（今のターンを 1 ターン目として数え、最後のターンの終わりに鎮火）。
    // 合戦将棋型は 1 ターン = 2 秒（MatchPolicy.BurnUntilFor）。
    // すでにいる駒には影響せず、あとから入った駒が消失する。破壊マス・壁のマス・空（飛竜）は炎上しない。炎上させたら true。
    // igniteTicks（合戦将棋型。隕石の MatchPolicy.MeteorIgniteTicks）なら、その tick だけたってから炎上し始める：それまでは通常のマスで、
    // 炎上の長さは着火してから数える（着火は RealtimeTick の BoardCells.IgniteDue。対局の時間なので、停止世界の間は進まない）
    public bool SetBurning(int x, int y, int turns, int igniteTicks = 0)
    {
        BoardCells cells = Cells;
        if (cells == null || match == null) return false;
        if (timeStop != null)
        {
            // 時間停止中は予定にする（時間が動き出したターンから数える）
            BoardCell c = cells.At(x, y);
            if (c == null || c.IsBlocked || cells.NeverBurns(x, y) || turns <= 0) return false;
            DeferCell(TimeStopCellEffect.Burn, x, y, timeStop.Owner, turns);
            return true;
        }
        if (turns <= 0) return false;
        if (igniteTicks > 0 && IsRealtime)
        {
            return cells.ScheduleBurning(x, y, match.Policy.Now + igniteTicks, match.Policy.BurnUntilFor(turns) + igniteTicks);
        }
        return cells.SetBurningUntil(x, y, match.Policy.BurnUntilFor(turns)); // 期限の単位は戦闘型で違う（ターン数／対局の時間）
    }

    // 落とし穴を仕掛ける（owner は仕掛けたプレイヤー。穴は両プレイヤーに見える）。
    // 駒がいるマス・破壊マス・炎上のマスには置けない。仕掛けたら true
    public bool SetTrap(int x, int y, PlayerType owner)
    {
        BoardCells cells = Cells;
        if (cells == null || gameBoard.HasPieceAt(x, y)) return false;
        if (timeStop != null)
        {
            // 時間停止中は予定にする（時間が動き出してから仕掛ける）
            BoardCell c = cells.At(x, y);
            if (c == null || c.State != CellState.Normal || c.HasTrap) return false;
            DeferCell(TimeStopCellEffect.Trap, x, y, owner, 0);
            return true;
        }
        return cells.SetTrap(x, y, owner);
    }

    // 壁を建てる（通常魔法「壁」。owner は建てたプレイヤー。Prototype の effects.js の setWall）。
    // 駒がいるマス・破壊マス・炎上のマス・落とし穴のマス・壁のマスには建てられない。建てたら true。
    // 壁のマスは敵味方問わず移動・通過・打ち込みができない（判定は GamePiece.CanMove・GameHelper.IsPathBlocked・CellStateDropRule）。
    // 敵味方問わず MatchConfig.WallHp 回攻撃されると崩れる（HitWallCell。BreakCell でも壁ごと崩れる。天変地異ではマスと一緒に動く）
    public bool SetWall(int x, int y, PlayerType owner)
    {
        BoardCells cells = Cells;
        if (cells == null || gameBoard.HasPieceAt(x, y)) return false;
        if (timeStop != null)
        {
            // 時間停止中は予定にする（時間が動き出してから建つ。そのときマスに駒がいれば建たない）
            BoardCell c = cells.At(x, y);
            if (c == null || c.State != CellState.Normal || c.HasTrap) return false;
            DeferCell(TimeStopCellEffect.Wall, x, y, owner, 0);
            return true;
        }
        return cells.SetWall(x, y, owner);
    }

    // 壁への攻撃が届くまでの秒数（HitWallCell が Cells.Changed の通知の間だけ入れる。BoardCellView が読む）
    public float WallHitFxDelay { get; private set; }

    // (x, y) の魔法「壁」を 1 回攻撃する：敵味方問わず耐久が減り（ふつうは 1）、0 になったら崩れて通常のマスに戻る（討伐任務の防壁は別。HitWall）。
    // 移動・必殺技・剣・ボム・弓矢・爆発・隕石・狙撃・ファランクスの槍・ボスの攻撃が、1 回の攻撃につき 1 マス 1 回だけ呼ぶ。
    // by は攻撃の名前（ログ用）、fxDelay は攻撃が届くまでの秒数（省略すると、今の攻撃の演出に合わせる）。攻撃できる壁でなければ false。
    // damage は減らす耐久（巨人の移動だけ GiantRules.WallDamage で、一撃で崩す）。時間停止中は予定にして、時間が動き出してから耐久を減らす
    public bool HitWallCell(int x, int y, string by, float? fxDelay = null, int damage = 1)
    {
        BoardCells cells = Cells;
        if (cells == null || !cells.CanHitWall(x, y)) return false;
        if (timeStop != null)
        {
            DeferCell(TimeStopCellEffect.WallHit, x, y, timeStop.Owner, damage, fxDelay ?? 0f);
            return true;
        }
        float delay = fxDelay ?? (ActiveSpecial != null ? Mathf.Max(0f, ActiveSpecial.HitTime) : Mathf.Max(captureFxDelay, enterCellFxDelay));
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, delay + 0.3f);
        boardChangedThisStep = true;
        WallHitFxDelay = delay;
        bool broken = cells.HitWall(x, y, damage);
        WallHitFxDelay = 0f;
        string by2 = string.IsNullOrEmpty(by) ? "" : $"{by}の";
        Debug.Log(broken ? $"({x}, {y}) の壁が{by2}攻撃で崩れた！" : $"({x}, {y}) の壁が{by2}攻撃を受けた（耐久 {cells.At(x, y).WallHp} / {MatchConfig.WallHp}）");
        return true;
    }

    // 範囲 area の壁を 1 回ずつ攻撃する。1 つでも当たったら true
    public bool HitWallCells(IEnumerable<Vector2Int> area, string by, float? fxDelay = null)
    {
        bool any = false;
        foreach (Vector2Int c in area)
        {
            if (HitWallCell(c.x, c.y, by, fxDelay)) any = true;
        }
        return any;
    }

    // 駒 piece が (x, y) に入ったときのマスの効果（移動・持ち駒を打つ・スキルで動かしたあとに呼ぶ）。
    //  落とし穴：敵味方に関係なく消失し、穴も消える
    //  炎上    ：消失する。討伐任務の王将だけは消失せず HP が 1 減る（fromFire：炎上マスから動いてきたなら減らない。BossEngine.BurnKing）
    //  破壊    ：消失する（通常は入れない。念のため）
    //  壁      ：何もしない（入れないマス。GamePiece.CanMove などが除く）
    // そのマスに残れたら true（false = 消失した）。消失は VanishPiece を通すので、盾などの割り込みで残ることもある。
    // 翼状態の駒（鳥・魔法「翼」）はマスの効果を受けない（落とし穴も閉じずに残る。時間停止中も消失の予定にならない）
    public bool EnterCell(GamePiece piece, int x, int y, bool fromFire = false)
    {
        BoardCells cells = Cells;
        BoardCell cell = cells != null ? cells.At(x, y) : null;
        if (piece == null || cell == null) return true;
        if (PieceRules.IsInvincible(piece))
        {
            ClearCell(x, y); // 無敵の駒は炎上・落とし穴・ブラックホールを消す（時間停止中もその場で）
            return true;
        }
        if (PieceRules.HasWing(piece)) return true;
        if (PieceRules.IsGiant(piece)) return EnterGiantCells(piece, GameBoard.Footprint(piece, piece.X, piece.Y)); // 巨人は占めるマス全部を見る

        // 討伐任務の王将は、炎上マスに入っても HP が 1 減るだけ（時間停止中もその場で）
        if (cell.IsBurning && !cell.HasTrap && piece.type == PieceType.King && IsRaid && bossHost != null && !Policy.KingBurnsAway)
        {
            BossEngine<GamePiece>.BurnKing(bossHost, piece, fromFire);
            return true;
        }

        // 時間停止中は消失の予定にする（駒はそのマスに残るが、もう動かせない）
        if (timeStop != null && cell.IsHazard)
        {
            DeferEnterVanish(piece, x, y, cell.HasTrap ? BoardCells.ReasonTrap : BoardCells.ReasonBurning);
            return true;
        }

        string reason = null;
        if (cell.HasTrap)
        {
            cells.SpringTrap(x, y);
            reason = BoardCells.ReasonTrap;
        }
        else if (cell.IsBurning)
        {
            reason = BoardCells.ReasonBurning;
        }
        else if (cell.IsBroken)
        {
            reason = BoardCells.ReasonBroken;
        }
        if (reason == null) return true;

        // 移動の見た目の途中なら、そのマスに着いてから消える（BoardCellView の写しが 0.2 秒で進む）
        enterCellFxDelay = DG.Tweening.DOTween.IsTweening(piece.transform) ? 0.2f : 0f;
        VanishPiece(piece, reason);
        enterCellFxDelay = 0f;
        return IsOnBoard(piece);
    }
}

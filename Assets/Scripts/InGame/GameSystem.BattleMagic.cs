using System.Collections.Generic;
using UnityEngine;

// 落とし穴・カウンター・ファランクスの、今の決まり（MatchPolicy.UsesBattleMagicRules の対局）の盤面の処理。GameSystem の続き（partial）。
// 数と形は Match/BattleMagicRules.cs。BoardSimulator.BattleMagic.cs と同じ（ここを変えたら、そちらも同じように変えること）
//
//  ・落とし穴　：落ちた駒は消える（EnterCell）。巨大な駒は 1 ダメージを受けて、しばらく動けない（EnterGiantCells → HoldInPitfall）。
//  　　　　　　　討伐任務のボスは BossEngine.SpringTraps
//  ・カウンター：期限まで攻撃を無効化し、攻撃してきた相手に 1.5 倍のダメージを返す（CapturePiece・BossEngine.HitPiece → CounterAttack）
//  ・ファランクス：合戦将棋型は、王将の攻撃が進む向きの 3 マス・2 倍になる（MovePieceCore → BashAhead）。
//  　　　　　　　　本将棋型は、手番の終わりに目標へ 1 マス進んで攻撃する（PhalanxAdvance → PhalanxGoal・PhalanxStep・BashCells）
public partial class GameSystem
{
    // 巨大な駒が落とし穴にはまった・抜け出した（演出用）
    public event System.Action<GamePiece> PitfallCaught;
    public event System.Action<GamePiece> PitfallEscaped;
    // カウンターが切れた・ファランクスが終わった（演出用）
    public event System.Action<GamePiece> CounterEnded;
    public event System.Action<GamePiece> PhalanxEnded;

    // ------------------------------------------------------------
    //  期限のある状態
    // ------------------------------------------------------------

    // カウンター・落とし穴の残り（本将棋型：ターン ／ 合戦将棋型：tick。その状態でなければ 0）
    public int CounterRemaining(GamePiece piece) => StateRemaining(piece != null ? piece.counterUntil : 0);
    public int StuckRemaining(GamePiece piece) => StateRemaining(piece != null ? piece.stuckUntil : 0);

    int StateRemaining(int until) => until > 0 ? Mathf.Max(1, until - Policy.Now) : 0;

    // 期限の来た状態を終える（ExpireInvincible から。now は MatchPolicy.Now と同じ単位）。
    // 本将棋型のカウンターだけは、使った側の次の手番の始まりで終わる（EndCountersOf）
    void ExpireBattleStates(int now)
    {
        gameBoard.Pieces(invincibleScratch);
        foreach (GamePiece p in invincibleScratch)
        {
            if (IsRealtime && p.counterUntil > 0 && p.counterUntil <= now) EndCounter(p);
            if (p.stuckUntil <= 0 || p.stuckUntil > now) continue;
            p.stuckUntil = 0;
            boardChangedThisStep = true;
            Debug.Log($"({p.X}, {p.Y})：{PieceNames.Full(p.type)}が落とし穴から抜け出した");
            PitfallEscaped?.Invoke(p);
        }
    }

    // 本将棋型：side の手番が始まった。side のカウンターを終える
    void EndCountersOf(PlayerType side)
    {
        if (IsRealtime) return;
        gameBoard.Pieces(invincibleScratch);
        foreach (GamePiece p in invincibleScratch)
        {
            if (p.player == side && p.counterUntil > 0 && p.counterUntil <= match.Turn.TurnNumber) EndCounter(p);
        }
    }

    void EndCounter(GamePiece p)
    {
        p.counterUntil = 0;
        boardChangedThisStep = true;
        Debug.Log($"({p.X}, {p.Y})：{HandUIManager.GetJapaneseName(p.type)}のカウンターが終わった");
        CounterEnded?.Invoke(p);
    }

    // 盾が割れた駒のファランクスを終える（盾状態の間だけの力。前の決まりでは、割れても続く）
    void EndPhalanx(GamePiece p)
    {
        if (!p.hasPhalanx || !Policy.UsesBattleMagicRules) return;
        p.hasPhalanx = false;
        Debug.Log($"({p.X}, {p.Y})：盾が割れて、{HandUIManager.GetJapaneseName(p.type)}のファランクスが終わった");
        PhalanxEnded?.Invoke(p);
    }

    // ------------------------------------------------------------
    //  落とし穴
    // ------------------------------------------------------------

    // 巨大な駒が落とし穴にはまった：しばらく動けない（1 ダメージは EnterGiantCells の VanishPiece で受けてある）
    void HoldInPitfall(GamePiece p)
    {
        if (!Policy.UsesBattleMagicRules) return;
        p.stuckUntil = Mathf.Max(p.stuckUntil, Policy.StateUntil(PitfallRules.StuckSec, PitfallRules.StuckTurns));
        boardChangedThisStep = true;
        string time = IsRealtime ? $"{PitfallRules.StuckSec:0} 秒間" : $"{PitfallRules.StuckTurns} ターンの間";
        Debug.Log($"({p.X}, {p.Y})：{TurnEndAction.SideName(p.player)}の{PieceNames.Full(p.type)}が落とし穴にはまった！（{time}動けない）");
        PitfallCaught?.Invoke(p);
    }

    // ------------------------------------------------------------
    //  カウンター
    // ------------------------------------------------------------

    // カウンター状態の駒 target が攻撃を無効化し、攻撃した駒 attacker に 1.5 倍のダメージで反撃する（ふつうの駒は倒れ、巨人は HP が減る。盾は割れる）。
    // attacker が null（遠距離・範囲の攻撃、ボス本体の攻撃）なら、無効化するだけ
    void CounterAttack(GamePiece target, GamePiece attacker, PlayerType by)
    {
        bool strikes = attacker != null && attacker.player != target.player && IsOnBoard(attacker) && !PieceRules.RepelsAttack(attacker);
        float delay = ActiveSpecial != null ? Mathf.Max(0f, ActiveSpecial.HitTime) : Mathf.Max(captureFxDelay, enterCellFxDelay);
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, delay + CounterGuardFxDuration);
        string back = strikes ? $"攻撃を無効化して、{HandUIManager.GetJapaneseName(attacker.type)}に反撃した" : "攻撃を無効化した";
        Debug.Log($"({target.X}, {target.Y})：カウンター状態の{HandUIManager.GetJapaneseName(target.type)}が{back}！");
        CounterGuarded?.Invoke(new CounterGuard(target, strikes ? attacker : null, by, delay));
        if (!strikes) return;

        SpecialContext tl = ActiveSpecial;
        Vector2Int dir = tl != null ? tl.HitDirection : Vector2Int.zero;
        if (tl != null) tl.HitDirection = -dir; // 来た向きへ飛ばされる
        RunAsAttack(BossHit.Counter, () => CapturePiece(attacker, target.player, target));
        if (tl != null) tl.HitDirection = dir;
    }

    // act の間の攻撃を、hit の種類の攻撃として扱う（巨人・壁に与えるダメージが変わる。GiantDamageOf・WallDamageRate）
    void RunAsAttack(BossHit hit, System.Action act)
    {
        bool active = bossEffectActive;
        int done = bossEffectDone;
        BossHit before = bossEffectHit;
        BeginBossEffect(hit);
        try
        {
            act();
        }
        finally
        {
            bossEffectActive = active;
            bossEffectDone = done;
            bossEffectHit = before;
        }
    }

    // 今の攻撃が壁・防壁に与えるダメージの倍率（シールドバッシュだけ 2 倍。無敵なら、さらに 2 倍）
    int WallDamageRate => bossEffectActive && bossEffectHit.kind == BossHitKind.Bash
        ? PhalanxRules.DamageRate * (bossEffectHit.invincible ? InvincibleRules.DamageRate : 1) : 1;

    // ------------------------------------------------------------
    //  ファランクス
    // ------------------------------------------------------------

    // 合戦将棋型で、攻撃が 3 マス・2 倍になる王将か
    bool CanBash(GamePiece p)
    {
        return p != null && IsRealtime && Policy.UsesBattleMagicRules && p.type == PieceType.King && p.hasPhalanx;
    }

    // p を (x, y) へ動かす行動が、3 マスの攻撃になるか（asked：横の敵を狙って攻撃のボタンを押している。行き先に攻撃する相手がいれば、いつも）
    bool IsBash(GamePiece p, int x, int y, bool asked) => CanBash(p) && (asked || IsAttackSquare(p, x, y));

    // p を (x, y) へ動かすときに攻撃する 3 マス（2 マス動く無敵の王将は、行き先の 1 つ手前から）
    static List<MatchSquare> BashSquares(GamePiece p, int x, int y)
    {
        int dx = System.Math.Sign(x - p.X), dy = System.Math.Sign(y - p.Y);
        return PhalanxRules.Squares(p.player, x - dx, y - dy, dx, dy);
    }

    // その 3 マスに攻撃する相手（ボス・壁・相手の駒）がいるか
    bool BashHasTarget(GamePiece p, int x, int y) => BashSquares(p, x, y).Exists(c => IsAttackSquare(p, c.x, c.y));

    // 合戦将棋型：王将 king が (x, y) へ動く前に、その向きの 3 マスを攻撃する。行き先に入れない（攻撃した相手が残った・ボス・壁だった）なら true
    bool BashAhead(GamePiece king, int x, int y, float reach)
    {
        bool invincible = PieceRules.IsInvincible(king);
        GamePiece before = gameBoard.GetPieceAt(x, y);
        bool solid = BossAt(x, y) || (!invincible && (Cells.CanHitWall(x, y) || (before != null && before.player != king.player && PieceRules.IsWallPiece(before.type))));
        BashCells(king, BashSquares(king, x, y), null, reach);
        if (solid || !IsOnBoard(king)) return true;
        GamePiece left = gameBoard.GetPieceAt(x, y);
        return left != null && left != king && !PieceRules.Detonates(king, left) && !(invincible && PieceRules.IsWallPiece(left.type));
    }

    // シールドバッシュ：マス cells の敵・ボス・壁を 2 倍のダメージで攻撃する。tl は手番の終わりの自動行動の時間軸（合戦将棋型の移動では null）
    public void BashCells(GamePiece king, List<MatchSquare> cells, SpecialContext tl, float reach)
    {
        List<Vector2Int> area = cells.ConvertAll(c => (Vector2Int)c);
        if (magicFx != null) magicFx.PhalanxBash(king, area, tl != null ? tl.Time : 0f, reach);
        if (tl != null)
        {
            tl.Wait(reach);
            tl.HitTime = tl.Time;
        }
        float fxBefore = captureFxDelay;
        captureFxDelay = reach;
        BossHit hit = BossHit.Bash.ByInvincible(HasInvinciblePower(king));
        RunAsAttack(hit, () =>
        {
            HitBossCells(area, hit);
            List<GamePiece> targets = PiecesIn(cells).FindAll(q => q.player != king.player);
            foreach (GamePiece q in targets)
            {
                if (!IsOnBoard(king)) return; // 反撃されて倒れた
                if (!IsOnBoard(q) || PieceRules.IsExplosive(q.type)) continue;
                if (tl != null) tl.Capture(q, new Vector2Int(System.Math.Sign(q.X - king.X), System.Math.Sign(q.Y - king.Y)), king);
                else CapturePiece(q, king.player, king);
            }
            foreach (GamePiece q in targets)
            {
                if (IsOnBoard(q) && PieceRules.IsExplosive(q.type)) Explode(q.X, q.Y, tl != null ? tl.Time : reach);
            }
            if (!IsOnBoard(king)) return;
            foreach (Vector2Int c in area) HitWallCell(c.x, c.y, PhalanxAdvance.BashName, null, WallDamageRate);
        });
        captureFxDelay = fxBefore;
    }

    // 本将棋型：ファランクスの駒 p が向かう目標のマス（相手の王将 → ボス → 残った敵の順に、いちばん近いもの。いなければ null）
    public MatchSquare? PhalanxGoal(GamePiece p)
    {
        List<MatchSquare> kings = new List<MatchSquare>(), boss = new List<MatchSquare>(), others = new List<MatchSquare>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (BossAt(x, y)) boss.Add(new MatchSquare(x, y));
                GamePiece q = gameBoard.GetPieceAt(x, y);
                if (q == null || q.player == p.player || PieceRules.IsExplosive(q.type)) continue;
                (q.type == PieceType.King ? kings : others).Add(new MatchSquare(x, y));
            }
        }
        return PhalanxRules.Nearest(p.X, p.Y, kings.Count > 0 ? kings : boss.Count > 0 ? boss : others);
    }

    // 目標 goal へ 1 マス進む先（隣まで来ている・敵に塞がれている・入れるマスがないなら null）。炎上・落とし穴のマスには入らない
    public MatchSquare? PhalanxStep(GamePiece p, MatchSquare goal)
    {
        return PhalanxRules.StepToward(p.X, p.Y, goal, c =>
        {
            GamePiece q = gameBoard.GetPieceAt(c.x, c.y);
            if (BossAt(c.x, c.y) || (q != null && q.player != p.player)) return PhalanxRules.Way.Enemy;
            return q != null || PieceRules.IsBlockedFor(Cells, p, c.x, c.y) || PieceRules.IsHazardFor(Cells, p, c.x, c.y) ? PhalanxRules.Way.Closed : PhalanxRules.Way.Open;
        });
    }
}

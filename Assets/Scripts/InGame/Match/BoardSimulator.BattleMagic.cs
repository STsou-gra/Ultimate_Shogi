using System.Collections.Generic;

// 落とし穴・カウンター・ファランクスの、今の決まり（GameModeDef.UsesBattleMagicRules の対局）。BoardSimulator の続き（partial）。
// GameSystem.BattleMagic.cs と同じ（ここを変えたら、そちらも同じように変えること）。数と形は BattleMagicRules.cs
public static partial class BoardSimulator
{
    // しばらく続く状態の期限（MatchPolicy.StateUntil）
    static int StateUntil(BoardSnapshot s, float sec, int turns) => s.IsRealtime ? s.clockTime + Ticks(sec) : s.turnNumber + turns;

    // 期限の来た状態を終える（GameSystem.ExpireBattleStates。本将棋型のカウンターは EndCountersOf）
    static void ExpireBattleStates(BoardSnapshot s, int now)
    {
        foreach (SnapshotPiece p in s.pieces)
        {
            if (s.IsRealtime && p.counterUntil > 0 && p.counterUntil <= now) p.counterUntil = 0;
            if (p.stuckUntil > 0 && p.stuckUntil <= now) p.stuckUntil = 0;
        }
    }

    // 本将棋型：side の手番が始まった。side のカウンターを終える（GameSystem.EndCountersOf）
    static void EndCountersOf(BoardSnapshot s, PlayerType side)
    {
        foreach (SnapshotPiece p in s.pieces)
        {
            if (p.Owner == side && p.counterUntil > 0 && p.counterUntil <= s.turnNumber) p.counterUntil = 0;
        }
    }

    // 盾が割れた（GameSystem.BreakShield・EndPhalanx）
    static void LoseShield(BoardSnapshot s, SnapshotPiece p)
    {
        p.shield = false;
        if (s.Mode.UsesBattleMagicRules) p.phalanx = false;
    }

    // 巨大な駒が落とし穴にはまった（GameSystem.HoldInPitfall）
    static void HoldInPitfall(BoardSnapshot s, SnapshotPiece p)
    {
        if (s.Mode.UsesBattleMagicRules) p.stuckUntil = System.Math.Max(p.stuckUntil, StateUntil(s, PitfallRules.StuckSec, PitfallRules.StuckTurns));
    }

    // カウンター状態の駒 target が攻撃を無効化し、攻撃した駒 attacker に反撃する（GameSystem.CounterAttack。null なら無効化するだけ）
    static void CounterAttack(BoardSnapshot s, SnapshotPiece target, SnapshotPiece attacker)
    {
        if (attacker == null || attacker.owner == target.owner || !s.Contains(attacker) || attacker.RepelsAttack) return;
        RunAsAttack(s, BossHit.Counter, () => Capture(s, attacker, target.Owner, target));
    }

    // GameSystem.RunAsAttack
    static void RunAsAttack(BoardSnapshot s, BossHit hit, System.Action act)
    {
        bool active = s.bossEffectActive;
        int done = s.bossEffectDone;
        BossHit before = s.bossEffectHit;
        BeginBossEffect(s, hit);
        act();
        s.bossEffectActive = active;
        s.bossEffectDone = done;
        s.bossEffectHit = before;
    }

    // GameSystem.WallDamageRate
    static int WallDamageRate(BoardSnapshot s) => s.bossEffectActive && s.bossEffectHit.kind == BossHitKind.Bash
        ? PhalanxRules.DamageRate * (s.bossEffectHit.invincible ? InvincibleRules.DamageRate : 1) : 1;

    // ------------------------------------------------------------
    //  ファランクス
    // ------------------------------------------------------------

    // GameSystem.CanBash
    static bool CanBash(BoardSnapshot s, SnapshotPiece p)
    {
        return p != null && s.IsRealtime && s.Mode.UsesBattleMagicRules && p.type == PieceType.King && p.phalanx;
    }

    // GameSystem.IsBash
    static bool IsBash(BoardSnapshot s, SnapshotPiece p, int x, int y, bool asked) => CanBash(s, p) && (asked || IsAttackSquare(s, p, x, y));

    // GameSystem.BashSquares
    static List<MatchSquare> BashSquares(SnapshotPiece p, int x, int y)
    {
        int dx = System.Math.Sign(x - p.x), dy = System.Math.Sign(y - p.y);
        return PhalanxRules.Squares(p.Owner, x - dx, y - dy, dx, dy);
    }

    // p を (x, y) へ動かすとき、行き先の横にだけ攻撃する相手がいるか（CPU の合法手に、攻撃しながら動く手を足すため）
    static bool HasSideBash(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        return CanBash(s, p) && !IsAttackSquare(s, p, x, y) && BashSquares(p, x, y).Exists(c => IsAttackSquare(s, p, c.x, c.y));
    }

    // GameSystem.BashAhead
    static bool BashAhead(BoardSnapshot s, SnapshotPiece king, int x, int y)
    {
        bool invincible = king.IsInvincible;
        SnapshotPiece before = s.At(x, y);
        bool solid = s.BossAt(x, y) || (!invincible && (s.CanHitWall(x, y) || (before != null && before.owner != king.owner && before.IsWallPiece)));
        BashCells(s, king, BashSquares(king, x, y));
        if (solid || !s.Contains(king)) return true;
        SnapshotPiece left = s.At(x, y);
        return left != null && left != king && !BoardSnapshot.Detonates(king, left) && !(invincible && left.IsWallPiece);
    }

    // GameSystem.BashCells
    static void BashCells(BoardSnapshot s, SnapshotPiece king, List<MatchSquare> cells)
    {
        BossHit hit = BossHit.Bash.ByInvincible(HasInvinciblePower(s, king));
        RunAsAttack(s, hit, () =>
        {
            if (s.HasBoss) HitBossCells(s, cells, hit);
            List<SnapshotPiece> targets = PiecesIn(s, cells).FindAll(q => q.owner != king.owner);
            foreach (SnapshotPiece q in targets)
            {
                if (!s.Contains(king)) return;
                if (!s.Contains(q) || PieceRules.IsExplosive(q.type)) continue;
                Capture(s, q, king.Owner, king);
            }
            foreach (SnapshotPiece q in targets)
            {
                if (s.Contains(q) && PieceRules.IsExplosive(q.type)) Explode(s, q.x, q.y, null);
            }
            if (!s.Contains(king)) return;
            foreach (MatchSquare c in cells) s.HitWall(c.x, c.y, WallDamageRate(s));
        });
    }

    // GameSystem.PhalanxGoal
    static MatchSquare? PhalanxGoal(BoardSnapshot s, SnapshotPiece p)
    {
        List<MatchSquare> kings = new List<MatchSquare>(), boss = new List<MatchSquare>(), others = new List<MatchSquare>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (s.BossAt(x, y)) boss.Add(new MatchSquare(x, y));
                SnapshotPiece q = s.At(x, y);
                if (q == null || q.owner == p.owner || PieceRules.IsExplosive(q.type)) continue;
                (q.type == PieceType.King ? kings : others).Add(new MatchSquare(x, y));
            }
        }
        return PhalanxRules.Nearest(p.x, p.y, kings.Count > 0 ? kings : boss.Count > 0 ? boss : others);
    }

    // GameSystem.PhalanxStep
    static MatchSquare? PhalanxStep(BoardSnapshot s, SnapshotPiece p, MatchSquare goal)
    {
        return PhalanxRules.StepToward(p.x, p.y, goal, c =>
        {
            SnapshotPiece q = s.At(c.x, c.y);
            if (s.BossAt(c.x, c.y) || (q != null && q.owner != p.owner)) return PhalanxRules.Way.Enemy;
            return q != null || s.IsBlockedFor(p, c.x, c.y) || s.IsHazardFor(p, c.x, c.y) ? PhalanxRules.Way.Closed : PhalanxRules.Way.Open;
        });
    }

    // 本将棋型：手番の終わりの自動行動（PhalanxAdvance.March）
    static void PhalanxMarch(BoardSnapshot s, SnapshotPiece p)
    {
        MatchSquare? goal = PhalanxGoal(s, p);
        if (!goal.HasValue) return;
        MatchSquare? to = PhalanxStep(s, p, goal.Value);
        if (to.HasValue && Step(s, p, to.Value.x, to.Value.y, false) != true) return;
        BashCells(s, p, PhalanxRules.Squares(p.Owner, p.x, p.y, goal.Value.x - p.x, goal.Value.y - p.y));
    }
}

using System.Collections.Generic;

// 王手・打ち歩詰めの判定を、盤面のスナップショット（BoardSnapshot）の上で行う（Rules/GameRules.cs の CheckRules を移したもの）。
// 判定の中身は CheckRules と同じにしている（王将が 2 枚以上なら王手・詰みはない、走り駒の利きは破壊・壁・炎上・落とし穴で止まる、翼状態の駒はマスの効果を受けない、
// 火薬に入る手は爆発まで読む、狙撃手がいれば打った歩を撃ち抜ける、巨人は先頭の 1 列で取る・HP が残れば取れない など）。
// CheckRules を変えたら、こちらも同じように変えること
public static class SnapshotRules
{
    const int NONE = -1;

    // player が王手されているか（CheckRules.IsInCheck）
    public static bool IsInCheck(BoardSnapshot s, PlayerType player)
    {
        return IsInCheck(s.Grid, s, null, NONE, player);
    }

    // player が (x, y) に歩を打つと打ち歩詰めになるか（CheckRules.IsUchifuzume）
    public static bool IsUchifuzume(BoardSnapshot s, PlayerType player, int x, int y)
    {
        SnapshotPiece[] cells = s.Grid;
        PlayerType opponent = BoardZones.Opponent(player);
        if (CountKings(cells, opponent) != 1) return false;

        // 炎上のマスに打った歩はすぐ消失するので、王手にならない
        if (s.IsHazard(x, y)) return false;

        // 打った歩のすぐ前に相手の王将がいなければ王手ではない
        int front = GameHelper.CalcPanelNum(x + PieceMoves.Forward(player), y);
        if (front == NONE) return false;
        SnapshotPiece king = cells[front];
        if (king == null || king.Owner != opponent || king.type != PieceType.King) return false;
        if (king.shield || king.RepelsAttack) return false; // 盾・無敵の王将は歩で取れないので、王手にならない

        int pawn = GameHelper.CalcPanelNum(x, y);
        return !CanEscapePawnCheck(cells, s, pawn, front, opponent);
    }

    // その移動の後に、自分の王将が取られる状態にならないか（CheckRules.IsMoveSafe。詰みの判定）
    public static bool IsMoveSafe(BoardSnapshot s, SnapshotPiece piece, int toX, int toY)
    {
        SnapshotPiece[] cells = s.Grid;
        if (CountKings(cells, piece.Owner) != 1) return true;
        int from = GameHelper.CalcPanelNum(piece.x, piece.y);
        int to = GameHelper.CalcPanelNum(toX, toY);
        if (from == NONE || to == NONE) return true;

        // 壁への攻撃では、駒は動かない（壁が崩れても、王手は防げない）
        if (s.MoveAttacksWall(piece, toX, toY)) return !IsInCheck(cells, s, null, NONE, piece.Owner);

        if (piece.IsGiant)
        {
            // 巨人・ボスの駒：攻撃するマスに相手の最後の王将がいれば、取って勝ち
            foreach (MatchSquare c in GiantRules.HitCells(piece.type, piece.x, piece.y, new MatchSquare(toX, toY)))
            {
                SnapshotPiece q = At(cells, c.x, c.y);
                if (q != null && q.owner != piece.owner && q.type == PieceType.King && CountKings(cells, q.Owner) == 1 && !q.RepelsAttack) return true;
            }
            return !IsInCheck(SimulateGiantMove(cells, s, piece, toX, toY, out _), s, null, NONE, piece.Owner);
        }

        // 相手の最後の王将を取る手は、その時点で勝ちなので指せる
        SnapshotPiece target = cells[to];
        if (target != null && target.owner != piece.owner && target.type == PieceType.King && CountKings(cells, target.Owner) == 1 && !target.RepelsAttack) return true;
        // 無敵の駒は、通るマスにいる王将も取る
        if (piece.IsInvincible)
        {
            foreach (MatchSquare c in InvincibleRules.Path(piece.type, piece.promoted, piece.x, piece.y, toX, toY))
            {
                SnapshotPiece q = At(cells, c.x, c.y);
                if (q != null && q.owner != piece.owner && q.type == PieceType.King && CountKings(cells, q.Owner) == 1 && !Guarded(q)) return true;
            }
        }
        // 王将で無敵の駒を攻撃すると、反射で自分が取られる
        if (piece.type == PieceType.King && DiesByReflection(piece, target)) return false;

        // 最後の王将が炎上・落とし穴のマスに入ると消失して負けになる（翼状態の王将は消失しない）
        if (piece.type == PieceType.King && s.IsHazardFor(piece, toX, toY) && !Bounces(piece, target)) return false;

        SnapshotPiece[] sim = SimulateMove(cells, s, piece, from, to);
        return !IsInCheck(sim, s, null, NONE, piece.Owner);
    }

    // 狙撃した後に、自分の王将が取られる状態にならないか（CheckRules.IsSnipeSafe）
    public static bool IsSnipeSafe(BoardSnapshot s, SnapshotPiece sniper, int targetX, int targetY)
    {
        SnapshotPiece[] cells = s.Grid;
        if (CountKings(cells, sniper.Owner) != 1) return true;
        int target = GameHelper.CalcPanelNum(targetX, targetY);
        if (s.CanHitWall(targetX, targetY)) return !IsInCheck(cells, s, null, NONE, sniper.Owner); // 壁を撃っても、王手は防げない
        if (target == NONE || cells[target] == null) return true;
        SnapshotPiece[] sim = (SnapshotPiece[])cells.Clone();
        if (sim[target].RepelsAttack)
        {
            if (DiesByReflection(sniper, sim[target])) RemoveFrom(sim, sniper); // 無敵の駒を撃つと、狙撃手に返る
        }
        else if (PieceRules.IsExplosive(sim[target].type)) Explode(sim, targetX, targetY);
        else if (GiantSurvives(sim[target], 1)) return !IsInCheck(cells, s, null, NONE, sniper.Owner); // 巨人の HP が残る
        else RemoveFrom(sim, sim[target]);
        return !IsInCheck(sim, s, null, NONE, sniper.Owner);
    }

    // 持ち駒 type を打った後に、自分の王将が取られる状態にならないか（CheckRules.IsDropSafe）
    public static bool IsDropSafe(BoardSnapshot s, PlayerType player, PieceType type, int x, int y)
    {
        SnapshotPiece[] cells = s.Grid;
        if (CountKings(cells, player) != 1) return true;
        // 炎上のマスに打った駒はすぐ消失するので、通り道をふさげない（鳥は消失しないので、ふさげる）。ブラックホールに飲み込まれるマスも同じ
        if (s.InBlackHole(x, y) || (!PieceRules.IsGiant(type) && s.IsHazardForType(type, x, y))) return !IsInCheck(cells, s, null, NONE, player);
        return !IsInCheck(cells, s, DropBlockers(type, x, y), NONE, player);
    }

    // owner が (x, y) に駒 type を打つと、打った駒が相手の王将に利くか（王手になる打ち。棋士戦 EX-HARD の援軍は、こう打てない）
    public static bool DropGivesCheck(BoardSnapshot s, PlayerType owner, PieceType type, int x, int y)
    {
        int at = GameHelper.CalcPanelNum(x, y);
        if (at == NONE) return false;
        SnapshotPiece[] cells = (SnapshotPiece[])s.Grid.Clone();
        int king = FindKing(cells, BoardZones.Opponent(owner));
        if (king == NONE) return false;
        cells[at] = new SnapshotPiece { type = type, owner = (int)owner, x = x, y = y };
        return CanAttack(cells, s, null, at, king);
    }

    // 打った駒がふさぐマス（巨人は 3×3）
    static int[] DropBlockers(PieceType type, int x, int y)
    {
        if (!PieceRules.IsGiant(type)) return new[] { GameHelper.CalcPanelNum(x, y) };
        List<MatchSquare> c = GiantRules.Cells(x, y);
        int[] res = new int[c.Count];
        for (int i = 0; i < c.Count; i++) res[i] = GameHelper.CalcPanelNum(c[i].x, c[i].y);
        return res;
    }

    // 歩で王手された側が、駒を動かして王手を回避できるか
    static bool CanEscapePawnCheck(SnapshotPiece[] cells, BoardSnapshot s, int pawn, int pawnAttack, PlayerType defender)
    {
        int[] pawnBlocker = { pawn };
        for (int from = 0; from < cells.Length; from++)
        {
            SnapshotPiece piece = cells[from];
            if (piece == null || piece.Owner != defender || piece.undead) continue; // アンデッドは持ち主が動かせない
            if (!BoardSnapshot.IsAnchor(piece, from)) continue;                    // 巨人は中央のマスで 1 回だけ

            // 狙撃手がいれば、打った歩を撃ち抜いて王手を外せる
            if (PieceRules.IsSniper(piece.type)) return true;

            if (piece.IsGiant)
            {
                // 巨人・ボスの駒を動かす手（打った歩は攻撃するマスで取れる）
                foreach (MatchSquare m in GiantMovesOn(cells, s, piece, pawnBlocker))
                {
                    SnapshotPiece[] gsim = SimulateGiantMove(cells, s, piece, m.x, m.y, out bool moved);
                    bool tookPawn = moved && HitsOrStrikes(piece.type, piece.Owner, piece.x, piece.y, m, pawn);
                    if (!IsInCheck(gsim, s, tookPawn ? null : pawnBlocker, tookPawn ? NONE : pawnAttack, defender)) return true;
                }
                continue;
            }

            for (int to = 0; to < cells.Length; to++)
            {
                if (to == from) continue;
                SnapshotPiece target = cells[to];
                bool intoBomb = BoardSnapshot.Detonates(piece, target); // 鳥は火薬を爆発させない（味方の火薬には入れない）
                if (target != null && target.Owner == defender && !intoBomb) continue;
                if (!CanAttack(cells, s, pawnBlocker, from, to, true)) continue;

                // 王将が炎上・落とし穴のマスへ逃げても消失するだけなので、回避にならない
                int toX, toY;
                GameHelper.CalcPanelPosition(out toX, out toY, to);
                if (piece.type == PieceType.King && s.IsHazardFor(piece, toX, toY) && !Bounces(piece, target)) continue;
                if (piece.type == PieceType.King && DiesByReflection(piece, target)) continue; // 無敵の駒を攻撃すると、反射で取られる

                SnapshotPiece[] sim = SimulateMove(cells, s, piece, from, to);

                // 打った歩を取ったら（火薬の爆発に巻き込んだら）、仮の歩は盤上から消える
                int pawnX, pawnY;
                GameHelper.CalcPanelPosition(out pawnX, out pawnY, pawn);
                bool capturedPawn = (to == pawn) || (intoBomb && PieceRules.IsInExplosion(toX, toY, pawnX, pawnY))
                    || (piece.IsInvincible && InvincibleRules.Path(piece.type, piece.promoted, piece.x, piece.y, toX, toY).Contains(new MatchSquare(pawnX, pawnY)));
                if (!IsInCheck(sim, s, capturedPawn ? null : pawnBlocker, capturedPawn ? NONE : pawnAttack, defender))
                {
                    return true;
                }
            }
        }
        return false;
    }

    // piece が target のマスへ入ろうとして跳ね返るか（HP が残る相手の巨人・無敵の相手の駒）
    static bool Bounces(SnapshotPiece piece, SnapshotPiece target)
    {
        return target != null && target.owner != piece.owner && (GiantSurvives(target, 1) || target.RepelsAttack);
    }

    // 取りを 1 回防ぐ駒か（盾・カウンター・無敵）
    static bool Guarded(SnapshotPiece p)
    {
        return p.shield || p.counter || p.RepelsAttack;
    }

    // piece が無敵の相手の駒 target を攻撃すると、反射で取られるか
    static bool DiesByReflection(SnapshotPiece piece, SnapshotPiece target)
    {
        return target != null && target.owner != piece.owner && target.RepelsAttack && !Guarded(piece) && !GiantSurvives(piece, target.IsCountering ? CounterRules.Damage : 1);
    }

    // 巨人 g が hits 回の攻撃を受けても残るか（巨人でなければ false）
    static bool GiantSurvives(SnapshotPiece g, int hits)
    {
        if (g == null || !g.IsGiant) return false;
        int hp = g.hp > 0 ? g.hp : GiantRules.MaxHpOf(g.type);
        return hp - hits > 0;
    }

    static SnapshotPiece At(SnapshotPiece[] cells, int x, int y)
    {
        int i = GameHelper.CalcPanelNum(x, y);
        return i == NONE ? null : cells[i];
    }

    // 配列から駒 q を取り除く（巨人は占めるマス全部）
    static void RemoveFrom(SnapshotPiece[] sim, SnapshotPiece q)
    {
        if (q == null) return;
        for (int i = 0; i < sim.Length; i++)
        {
            if (sim[i] == q) sim[i] = null;
        }
    }

    // 配列をコピーして、from の駒を to へ動かした後の配列を作る（炎上・落とし穴のマスに入った駒は消失する。火薬なら爆発させる。
    // HP が残る相手の巨人のマスなら跳ね返って動かない。最後の HP の巨人なら取って入る）
    static SnapshotPiece[] SimulateMove(SnapshotPiece[] cells, BoardSnapshot s, SnapshotPiece piece, int from, int to)
    {
        int toX, toY;
        GameHelper.CalcPanelPosition(out toX, out toY, to);
        SnapshotPiece[] sim = (SnapshotPiece[])cells.Clone();
        // 無敵の駒：通ったマスの相手の駒を取る（火薬は爆発する）
        if (piece.IsInvincible)
        {
            foreach (MatchSquare c in InvincibleRules.Path(piece.type, piece.promoted, piece.x, piece.y, toX, toY))
            {
                SnapshotPiece q = At(sim, c.x, c.y);
                if (q == null || q.owner == piece.owner) continue;
                if (BoardSnapshot.Detonates(piece, q)) Explode(sim, c.x, c.y);
                else if (!Guarded(q) && !GiantSurvives(q, 1)) RemoveFrom(sim, q);
            }
        }
        SnapshotPiece target = sim[to];
        if (Bounces(piece, target))
        {
            if (DiesByReflection(piece, target)) sim[from] = null;
            return sim;
        }
        if (target != null && target.IsGiant && target != piece) RemoveFrom(sim, target);
        sim[from] = null;
        bool landed = true;
        if (target != null && target != piece && BoardSnapshot.Detonates(piece, target))
        {
            Explode(sim, toX, toY);
            landed = (piece.IsInvincible || !PieceRules.IsDestroyedByExplosion(piece.type)) && sim[to] == null;
        }
        if (landed) sim[to] = s.IsHazardFor(piece, toX, toY) || (piece.type != PieceType.King && !piece.IsInvincible && s.InBlackHole(toX, toY)) ? null : piece;
        return sim;
    }

    // 巨人 g が配列 cells の上で動ける先（GiantRules.Moves。blockers は仮の駒のマス：相手の駒として扱う）
    static List<MatchSquare> GiantMovesOn(SnapshotPiece[] cells, BoardSnapshot s, SnapshotPiece g, int[] blockers)
    {
        if (s.timeStopped || g.stuckUntil > 0) return new List<MatchSquare>(); // 時間停止中・落とし穴にはまっている間は動けない
        return GiantRules.Moves(g.type, g.Owner, g.x, g.y,
            (x, y) =>
            {
                int i = GameHelper.CalcPanelNum(x, y);
                SnapshotPiece q = cells[i];
                if (q == null) return IsBlocker(blockers, i) ? GiantRules.Occupant.Enemy : GiantRules.Occupant.Empty;
                if (q == g) return GiantRules.Occupant.Empty;
                if (PieceRules.IsExplosive(q.type)) return GiantRules.Occupant.Bomb;
                if (q.owner == g.owner) return GiantRules.Occupant.Own;
                return q.type == PieceType.King ? GiantRules.Occupant.King : GiantRules.Occupant.Enemy;
            },
            (x, y) => s.IsBlockedFor(g, x, y),
            (x, y) => s.IsHazard(x, y));
    }

    // 巨人・ボスの駒が移動先 to へ動いたとき、攻撃か追撃がマス index（打った歩）に当たるか
    static bool HitsOrStrikes(PieceType type, PlayerType owner, int cx, int cy, MatchSquare to, int index)
    {
        MatchSquare center = GiantRules.CenterAfter(cx, cy, to);
        return GiantRules.HitCells(type, cx, cy, to).Exists(c => GameHelper.CalcPanelNum(c.x, c.y) == index)
            || GiantRules.StrikeCells(type, owner, center.x, center.y).Exists(c => GameHelper.CalcPanelNum(c.x, c.y) == index);
    }

    // 巨人 g を移動先 (toX, toY)（動く向きの先頭のマス）へ動かした後の配列（BoardSimulator.ApplyGiantMove と同じ流れ）：
    // 攻撃するマスの相手の駒を取り（盾・HP が残る巨人がいれば跳ね返って動かない。仮の駒（打った歩）は配列にないので、そのまま取ったことになる）、火薬は爆発、
    // 新しく入ったマスが落とし穴・炎上なら 1 回の攻撃。最後に追撃。moved：動けたか
    static SnapshotPiece[] SimulateGiantMove(SnapshotPiece[] cells, BoardSnapshot s, SnapshotPiece g, int toX, int toY, out bool moved)
    {
        SnapshotPiece[] sim = (SnapshotPiece[])cells.Clone();
        moved = false;
        MatchSquare center = GiantRules.CenterAfter(g.x, g.y, new MatchSquare(toX, toY));
        List<MatchSquare> row = GiantRules.HitCells(g.type, g.x, g.y, new MatchSquare(toX, toY));
        bool blocked = false;
        List<MatchSquare> bombs = new List<MatchSquare>();
        foreach (MatchSquare c in row)
        {
            int i = GameHelper.CalcPanelNum(c.x, c.y);
            SnapshotPiece q = sim[i];
            if (q == null) continue;
            if (!GiantRules.Covers(center.x, center.y, c.x, c.y) && (PieceRules.IsExplosive(q.type) || q.owner == g.owner)) continue; // 突進で飛び越える
            if (PieceRules.IsExplosive(q.type)) { bombs.Add(c); continue; }
            if (q.owner == g.owner) { blocked = true; continue; }
            if (q.shield || q.RepelsAttack || GiantSurvives(q, 1))
            {
                blocked = true;
                if (DiesByReflection(g, q)) RemoveFrom(sim, g);
                continue;
            }
            RemoveFrom(sim, q);
        }
        if (blocked) return sim;
        int hits = 0;
        RemoveFrom(sim, g);
        foreach (MatchSquare c in bombs) sim[GameHelper.CalcPanelNum(c.x, c.y)] = null;
        foreach (MatchSquare c in GiantRules.Cells(center.x, center.y)) sim[GameHelper.CalcPanelNum(c.x, c.y)] = g;
        foreach (MatchSquare c in bombs)
        {
            hits++;
            ExplodeAround(sim, c.x, c.y, g);
        }
        bool hazard = false;
        foreach (MatchSquare c in row)
        {
            if (GiantRules.Covers(center.x, center.y, c.x, c.y) && s.IsHazard(c.x, c.y)) hazard = true;
        }
        if (hazard) hits++;
        moved = true;
        if (!GiantSurvives(g, hits) && hits > 0)
        {
            RemoveFrom(sim, g);
            return sim;
        }
        // 追撃：1 回の攻撃で取れる相手の駒が消える（王将には当たらない）。無敵の駒には、攻撃を返される
        List<SnapshotPiece> struck = new List<SnapshotPiece>();
        foreach (MatchSquare c in GiantRules.StrikeCells(g.type, g.Owner, center.x, center.y))
        {
            SnapshotPiece q = At(sim, c.x, c.y);
            if (q == null || q.owner == g.owner || !GiantRules.IsStruck(q.type) || struck.Contains(q)) continue;
            struck.Add(q);
            if (q.IsInvincible)
            {
                hits++;
                if (GiantSurvives(g, hits)) continue;
                RemoveFrom(sim, g);
                break;
            }
            if (!Guarded(q) && !GiantSurvives(q, 1) && !q.IsWallPiece) RemoveFrom(sim, q);
        }
        return sim;
    }

    // 爆発（巨人 self の 1 回の攻撃は呼び出し側で数える。self 以外は Explode と同じ）
    static void ExplodeAround(SnapshotPiece[] sim, int cx, int cy, SnapshotPiece self)
    {
        int r = MatchConfig.ExplosionRadius;
        List<SnapshotPiece> victims = new List<SnapshotPiece>();
        for (int x = cx - r; x <= cx + r; x++)
        {
            for (int y = cy - r; y <= cy + r; y++)
            {
                SnapshotPiece q = At(sim, x, y);
                if (q != null && q != self && !victims.Contains(q)) victims.Add(q);
            }
        }
        foreach (SnapshotPiece q in victims)
        {
            if (!PieceRules.IsDestroyedByExplosion(q.type) || q.IsInvincible || GiantSurvives(q, 1)) continue;
            RemoveFrom(sim, q);
        }
    }

    // 配列の上で爆発させる（GameSystem.Explode と同じ範囲・同じ王将の扱い。巨人は HP が残れば残る）
    static void Explode(SnapshotPiece[] sim, int cx, int cy)
    {
        int r = MatchConfig.ExplosionRadius;
        List<(int x, int y)> chain = new List<(int x, int y)>();
        for (int x = cx - r; x <= cx + r; x++)
        {
            for (int y = cy - r; y <= cy + r; y++)
            {
                int i = GameHelper.CalcPanelNum(x, y);
                if (i == NONE || sim[i] == null || sim[i].IsInvincible || !PieceRules.IsDestroyedByExplosion(sim[i].type)) continue;
                if (sim[i].IsGiant)
                {
                    if (!GiantSurvives(sim[i], 1)) RemoveFrom(sim, sim[i]);
                    continue;
                }
                if (MatchConfig.ChainExplosion && PieceRules.IsExplosive(sim[i].type) && (x != cx || y != cy)) chain.Add((x, y));
                sim[i] = null;
            }
        }
        foreach ((int x, int y) c in chain) Explode(sim, c.x, c.y);
    }

    // blockers: 仮の駒（打つ駒）がいるマス／blockerAttack: その仮の駒が利きを持つマス
    static bool IsInCheck(SnapshotPiece[] cells, BoardSnapshot s, int[] blockers, int blockerAttack, PlayerType player)
    {
        if (CountKings(cells, player) != 1) return false;

        int king = FindKing(cells, player);
        if (king == NONE) return false;
        if (cells[king].shield || cells[king].RepelsAttack) return false; // 盾の王将は、次の取りを 1 回防ぐので王手ではない（詰みもない）。無敵の王将も同じ
        if (king == blockerAttack) return true;

        PlayerType attacker = BoardZones.Opponent(player);
        for (int i = 0; i < cells.Length; i++)
        {
            SnapshotPiece p = cells[i];
            if (p == null || p.Owner != attacker) continue;
            if (p.IsGiant)
            {
                if (BoardSnapshot.IsAnchor(p, i) && GiantAttacks(cells, s, blockers, p, king)) return true;
                continue;
            }
            if (CanAttack(cells, s, blockers, i, king, blockerAttack == NONE)) return true; // blockerAttack があれば、仮の駒は攻撃側の駒
        }
        return false;
    }

    // 巨人 g の攻撃するマスが、動いたときに to のマスへ届くか（取れる）
    static bool GiantAttacks(SnapshotPiece[] cells, BoardSnapshot s, int[] blockers, SnapshotPiece g, int to)
    {
        int toX, toY;
        GameHelper.CalcPanelPosition(out toX, out toY, to);
        foreach (MatchSquare m in GiantMovesOn(cells, s, g, blockers))
        {
            foreach (MatchSquare c in GiantRules.HitCells(g.type, g.x, g.y, m))
            {
                if (c.x == toX && c.y == toY) return true;
            }
        }
        return false;
    }

    // cells[from] の駒が to のマスに利いているか（駒の動き・破壊マス・途中の駒やマス）。
    // enemyBlockers：仮の駒が、cells[from] の駒から見て相手の駒か（無敵の駒は貫いて進める）
    static bool CanAttack(SnapshotPiece[] cells, BoardSnapshot s, int[] blockers, int from, int to, bool enemyBlockers = false)
    {
        SnapshotPiece piece = cells[from];
        if (piece == null || from == to) return false;

        int fromX, fromY, toX, toY;
        GameHelper.CalcPanelPosition(out fromX, out fromY, from);
        GameHelper.CalcPanelPosition(out toX, out toY, to);

        // GamePiece.CanMove と同じ：破壊マス・壁には行けない（翼状態の駒は破壊マスには行ける）＋駒の動きの形
        if (s.IsBlockedFor(piece, toX, toY)) return false;
        if (!piece.CanMoveByReach(toX - fromX, toY - fromY)) return false;

        // 障害物チェック（桂馬以外）
        if (enemyBlockers && piece.IsInvincible) blockers = null;
        if (!InvincibleRules.Jumps(piece.type, piece.promoted) && IsPathBlocked(cells, s, blockers, fromX, fromY, toX, toY))
        {
            return false;
        }
        return true;
    }

    static bool IsBlocker(int[] blockers, int index)
    {
        if (blockers == null) return false;
        foreach (int b in blockers)
        {
            if (b == index) return true;
        }
        return false;
    }

    static bool IsPathBlocked(SnapshotPiece[] cells, BoardSnapshot s, int[] blockers, int fromX, int fromY, int toX, int toY)
    {
        if (BoardSimulator.IsPathBlocked(cells, s, cells[GameHelper.CalcPanelNum(fromX, fromY)], fromX, fromY, toX, toY)) return true;
        if (blockers == null) return false;

        int dx = toX - fromX;
        int dy = toY - fromY;
        if (System.Math.Abs(dx) <= 1 && System.Math.Abs(dy) <= 1) return false;

        int stepX = System.Math.Sign(dx);
        int stepY = System.Math.Sign(dy);
        int x = fromX + stepX;
        int y = fromY + stepY;
        for (int i = 0; i < 9 && (x != toX || y != toY); i++)
        {
            if (IsBlocker(blockers, GameHelper.CalcPanelNum(x, y))) return true;
            x += stepX;
            y += stepY;
        }
        return false;
    }

    static int CountKings(SnapshotPiece[] cells, PlayerType player)
    {
        int count = 0;
        foreach (SnapshotPiece piece in cells)
        {
            if (piece != null && piece.Owner == player && piece.type == PieceType.King) count++;
        }
        return count;
    }

    static int FindKing(SnapshotPiece[] cells, PlayerType player)
    {
        for (int i = 0; i < cells.Length; i++)
        {
            if (cells[i] != null && cells[i].Owner == player && cells[i].type == PieceType.King) return i;
        }
        return NONE;
    }
}

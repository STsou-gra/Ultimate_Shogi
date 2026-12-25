using System.Collections.Generic;
using UnityEngine;

// 魔法スキルで使い回す判定（Prototype の src/defs/magic/kit.js の MagicKit）。
// Unity の盤は X が段（Player1 は +X へ進む）、Y が筋
public static class MagicKit
{
    // 自分の魔法の対象・起点に選べる自分の駒か（Prototype の ownPieceSquares）。
    // アンデッド・巨人は選べない（相手の魔法・駒の効果は通常どおり受ける。巨人は盾・ファランクス・カウンターにも魔法の起点にもできない）
    // 討伐任務は王将だけ（GameModeDef.MagicTargetsKingOnly）
    public static bool IsOwnPiece(SkillContext context, GamePiece piece)
    {
        if (piece != null && piece.type != PieceType.King && context.GameSystem != null && context.GameSystem.MagicTargetsKingOnly) return false;
        return piece != null && piece.player == context.Player && !piece.isUndead && !PieceRules.IsGiant(piece);
    }

    // マスの一覧にいる駒（巨人は 3×3 マスで引けるので、何マス重なっても 1 つ。先に出たほうの順。Prototype の piecesIn）。
    // 範囲の効果（爆発・隕石・破壊砲・剣など）は、これで集めて 1 回の効果につき 1 回だけ当てる
    public static List<GamePiece> PiecesIn(GameBoard board, IEnumerable<Vector2Int> cells)
    {
        List<GamePiece> result = new List<GamePiece>();
        foreach (Vector2Int c in cells)
        {
            GamePiece q = board.GetPieceAt(c.x, c.y);
            if (q != null && !result.Contains(q)) result.Add(q);
        }
        return result;
    }

    // 駒がいない通常状態（破壊・炎上・落とし穴・壁がない）のマスか（Prototype の emptyNormalSquares・kit.js の空きマス）
    public static bool IsEmptyNormal(GameBoard board, Vector2Int pos)
    {
        if (!BoardCells.InBounds(pos.x, pos.y) || board.HasPieceAt(pos.x, pos.y) || board.BossAt(pos.x, pos.y)) return false; // ボスのマスも除く
        // 時間停止中、予定の駒が残っているマス・マスの変化の予定があるマスは空きマスにしない
        TimeStopState ts = board.TimeStop;
        if (ts != null && (ts.IsHeldSquare(pos.x, pos.y) || ts.HasPendingCell(pos.x, pos.y))) return false;
        BoardCell cell = board.Cells.At(pos.x, pos.y);
        return cell != null && cell.State == CellState.Normal && !cell.HasTrap && !board.Cells.NoPlace(pos.x, pos.y); // 月面要塞の空洞・氷漬けのマスも除く
    }

    // 自陣の、駒がいない通常状態（落とし穴なし）のマス（Prototype の ownZoneEmptySquares。アンデッド・パラダイスの復活先）
    public static List<Vector2Int> OwnZoneEmptySquares(GameBoard board, PlayerType owner)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            if (!BoardZones.IsOwnZone(owner, x)) continue;
            for (int y = 0; y < BoardCells.Size; y++)
            {
                Vector2Int pos = new Vector2Int(x, y);
                if (IsEmptyNormal(board, pos)) result.Add(pos);
            }
        }
        return result;
    }

    // 倒された自分の初期配置の駒のうち、復活できるもの（Prototype の revivableFallen。王将は対象外）。倒された順
    public static List<PieceType> RevivableFallen(MatchState match, PlayerType owner)
    {
        List<PieceType> result = new List<PieceType>();
        if (match == null) return result;
        foreach (FallenPieceRecord f in match.FallenInitial(owner))
        {
            if (f.Type != PieceType.King) result.Add(f.Type);
        }
        return result;
    }

    // 駒 p の前方 1×3 マス（左前・前・右前）。盤外・破壊マス（駒のいない）は除く（Prototype の frontSquares）
    public static List<Vector2Int> FrontSquares(GameBoard board, GamePiece p)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        if (p == null) return result;
        int x = p.X + SpecialContext.Forward(p.player);
        for (int y = p.Y - 1; y <= p.Y + 1; y++)
        {
            // 破壊マスは除く。ただし破壊マスの上の駒（翼状態の駒）は残す（剣・槍は届く）
            if (!BoardCells.InBounds(x, y) || (board.Cells.IsBroken(x, y) && !board.HasPieceAt(x, y))) continue;
            result.Add(new Vector2Int(x, y));
        }
        return result;
    }

    // 駒 p の前方 1×3 マスにいる相手の駒（Prototype の frontEnemies）
    public static List<GamePiece> FrontEnemies(GameBoard board, GamePiece p)
    {
        List<GamePiece> result = new List<GamePiece>();
        foreach (GamePiece q in PiecesIn(board, FrontSquares(board, p)))
        {
            if (q.player != p.player) result.Add(q); // 巨人は何マス重なっても 1 つ
        }
        return result;
    }

    // 駒 p の前方 1×3 マスにボスがいるか（討伐任務。Prototype の frontHasBoss）
    public static bool FrontHasBoss(GameBoard board, GamePiece p)
    {
        return p != null && board.BossOverlap(FrontSquares(board, p)).HasValue;
    }

    // 駒 p の前方 1×3 マスに、攻撃できる壁があるか（ファランクスの槍）
    public static bool FrontHasWall(GameBoard board, GamePiece p)
    {
        return p != null && FrontSquares(board, p).Exists(c => board.Cells.CanHitWall(c.x, c.y));
    }

    // 剣の範囲：駒 p のまわりのうち、向き orient の 3 マス（上下左右は 1×3、斜めは鍵括弧の形。PieceRules.SwordSquares）。
    // 盤外・破壊マス（駒のいない）は除く。orient 0（前）は FrontSquares と同じ
    public static List<Vector2Int> SwordSquares(GameBoard board, GamePiece p, int orient)
    {
        return p == null ? new List<Vector2Int>() : SwordSquares(board, p.player, p.X, p.Y, orient);
    }

    // (x, y) から見た剣の範囲
    public static List<Vector2Int> SwordSquares(GameBoard board, PlayerType owner, int x, int y, int orient)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        foreach (MatchSquare c in PieceRules.SwordSquares(owner, x, y, orient))
        {
            if (!BoardCells.InBounds(c.x, c.y) || (board.Cells.IsBroken(c.x, c.y) && !board.HasPieceAt(c.x, c.y))) continue;
            result.Add(new Vector2Int(c.x, c.y));
        }
        return result;
    }

    // 剣の範囲に斬れるもの（相手の駒・壁・討伐任務のボス）があるか
    public static bool SwordHasTarget(GameBoard board, GamePiece p, int orient)
    {
        if (p == null) return false;
        List<Vector2Int> cells = SwordSquares(board, p, orient);
        foreach (Vector2Int c in cells)
        {
            GamePiece q = board.GetPieceAt(c.x, c.y);
            if ((q != null && q.player != p.player) || board.Cells.CanHitWall(c.x, c.y)) return true;
        }
        return board.BossOverlap(cells).HasValue;
    }

    // 帯状の範囲（Prototype の band。範囲を選ぶ魔法用）：
    // horizontal なら 9 筋 × 3 段（x を中央の段とする連続 3 段）、そうでなければ 3 筋 × 9 段（y を中央の筋とする連続 3 筋）。
    // 盤の端では、盤からはみ出さないように内側へずらす。
    // 並びは Prototype の band と同じ（Prototype の段 y = 0（後手の奥）から＝ Unity の x の大きい方から）。
    // 範囲の駒を消す順（倒された初期配置の駒の記録の順）がこの並びになる（Prototype の討伐任務の棋譜と照らし合わせて直した）
    public static List<Vector2Int> Band(int x, int y, bool horizontal)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        int mx = Mathf.Clamp(x, 1, 7);
        int my = Mathf.Clamp(y, 1, 7);
        for (int a = 0; a < 9; a++)
        {
            for (int b = -1; b <= 1; b++)
            {
                result.Add(horizontal ? new Vector2Int(mx - b, a) : new Vector2Int(8 - a, my + b));
            }
        }
        return result;
    }

    // (cx, cy) を中心とした (2r+1)×(2r+1) のうち盤内のマス（Prototype の squareArea）
    // 並びは Prototype の squareArea と同じ（Prototype の段 y = 0（後手の奥）から＝ Unity の x の大きい方から、筋 y の小さい方から）。
    // 範囲の駒を消す順（倒された初期配置の駒の記録の順）がこの並びになる
    public static List<Vector2Int> SquareArea(int cx, int cy, int r = 1)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        for (int x = cx + r; x >= cx - r; x--)
        {
            for (int y = cy - r; y <= cy + r; y++)
            {
                if (BoardCells.InBounds(x, y)) result.Add(new Vector2Int(x, y));
            }
        }
        return result;
    }

    // 駒 p を段 toX に置くと行き所のない駒になるか（成っていない歩・香の最奥段、桂の奥 2 段。持ち駒を打つときと同じ。
    // Prototype の warp.js の dropMinDistance。成った駒はどこでも動けるので false）。ワープの行き先の判定用
    public static bool IsDeadEnd(GamePiece p, int toX)
    {
        if (p == null || p.isPromoted) return false;
        int depth = p.player == PlayerType.Player1 ? toX : BoardCells.Size - 1 - toX; // 自分から見て何段奥か（0 = 自陣の一番手前）
        int last = BoardCells.Size - 1;
        switch (p.type)
        {
            case PieceType.Pawn:
            case PieceType.Lance:
                return depth >= last;
            case PieceType.Knight:
                return depth >= last - 1;
            default:
                return false;
        }
    }

    // 駒 p がボムで (x, y) を狙えるか：ちょうど 2 マス先（駒を中心とした 5×5 の外周。どの向きにも投げられる）の盤内のマスで、
    // そこを中心とした 3×3 にどちらの王将もいない（破壊マスにも落ちて爆発する）。
    // Prototype の bomb.js の aimSquares と違い、前方 1×3 だけでなく全方向（PieceRules.BombLanding）
    public static bool CanBombAim(GameBoard board, GamePiece p, int x, int y)
    {
        return p != null && BoardCells.InBounds(x, y) && PieceRules.IsBombRange(p.X, p.Y, x, y) && KingSquares(board, SquareArea(x, y, 1)).Count == 0;
    }

    // 駒 p がボムで狙えるマス（前から右回り）。空なら、その駒ではボムを使えない
    public static List<Vector2Int> BombAimSquares(GameBoard board, GamePiece p)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        if (p == null) return result;
        for (int aim = 0; aim < PieceRules.BombAimCount; aim++)
        {
            MatchSquare c = PieceRules.BombLanding(p.player, p.X, p.Y, aim);
            if (CanBombAim(board, p, c.x, c.y)) result.Add(c);
        }
        return result;
    }

    // 駒 p が弓矢で (x, y) を狙えるか：p から見えるマス（PieceRules.IsInView）にいる、王将以外の相手の駒。
    // 魔法「壁」も狙える（耐久 -1）。討伐任務では、ボスのマスも狙える。防壁に守られた駒は狙えない（防壁は狙える。狙撃と同じ）。
    // 途中に駒・壁があっても狙えるが、矢はそれに当たる（BowHitAt）。途中で王将・守られた駒に当たるときは狙えない
    public static bool CanBowHit(GameBoard board, GamePiece p, int x, int y)
    {
        if (p == null || !BoardCells.InBounds(x, y) || !PieceRules.IsInView(p.player, p.X, x)) return false;
        GamePiece q = board.GetPieceAt(x, y);
        if (!board.BossAt(x, y) && !board.Cells.CanHitWall(x, y) && (q == null || q.player == p.player)) return false;
        Vector2Int at = BowHitAt(board, p, x, y);
        if (board.BossAt(at.x, at.y)) return true;
        if (board.Cells.IsWall(at.x, at.y)) return board.Cells.CanHitWall(at.x, at.y);
        GamePiece hit = board.GetPieceAt(at.x, at.y);
        return hit != null && hit.type != PieceType.King && !(hit.player != p.player && board.IsShieldedByWall(at.x, at.y));
    }

    // 駒 p が (x, y) を狙って射た矢が当たるマス：軌道（PieceRules.ArrowPath）の上でいちばん手前の、敵味方の駒・壁・ボスのマス。
    // 途中に何もなければ (x, y)
    public static Vector2Int BowHitAt(GameBoard board, GamePiece p, int x, int y)
    {
        foreach (MatchSquare c in PieceRules.ArrowPath(p.X, p.Y, x, y))
        {
            if (board.BossAt(c.x, c.y) || board.Cells.IsWall(c.x, c.y) || board.GetPieceAt(c.x, c.y) != null) return c;
        }
        return new Vector2Int(x, y);
    }

    // 駒 p が弓矢で狙えるマス（盤の x → y の順）。空なら、その駒では弓矢を使えない
    public static List<Vector2Int> BowTargets(GameBoard board, GamePiece p)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (CanBowHit(board, p, x, y)) result.Add(new Vector2Int(x, y));
            }
        }
        return result;
    }

    // マスの一覧のうち、どちらかの王将がいるマス（Prototype の kingSquares。王将を巻き込めない範囲魔法の blockers 用）
    public static List<Vector2Int> KingSquares(GameBoard board, List<Vector2Int> cells)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        foreach (Vector2Int c in cells)
        {
            GamePiece q = board.GetPieceAt(c.x, c.y);
            if (q != null && q.type == PieceType.King) result.Add(c);
        }
        return result;
    }
}

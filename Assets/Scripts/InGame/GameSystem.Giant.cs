using UnityEngine;
using System.Collections.Generic;

// 巨人（Prototype の play.js の moveGiant・effects.js の hitGiant・enterGiantCells）。GameSystem の続き（partial）。
// 巨人の大きさ・HP・先頭の列は Match/GiantRules.cs
public partial class GameSystem
{
    // 巨人が攻撃を 1 回受けた（HP が減った。MagicFx が演出を出す）
    public event System.Action<GiantHitInfo> GiantHit;

    // 巨人 p を前へ動かす（移動先 (tx, ty) は先頭の 1 列の中央のマス）。先頭の 1 列の相手の駒（火薬を除く）を全部取る。
    // 1 つでも取れなければ（盾・HP が残る巨人）元の位置へ跳ね返る。入れたら先頭の 1 列の火薬が爆発し（巨人も 1 回の攻撃を受ける）、
    // 新しく入ったマスの落とし穴・炎上で 1 回の攻撃を受ける（落とし穴は閉じる）。跳ね返っても移動として数える。対局が終わったら true
    bool MoveGiant(GamePiece p, int tx, int ty)
    {
        Vector2Int to = GiantRules.CenterAfter(p.player, new MatchSquare(tx, ty));
        List<MatchSquare> row = GiantRules.FrontRow(p.player, to.x, to.y);
        // 討伐任務：先頭の 1 列にボスがいれば、攻撃して跳ね返る（移動として数える）
        foreach (MatchSquare c in row)
        {
            if (!BossAt(c.x, c.y)) continue;
            if (magicFx != null) magicFx.Bounce(p, tx, ty, MoveArrivalDelay(p) * 0.55f);
            DamageBoss(BossHit.OfPiece(p.type, false), new Vector2Int(c.x, c.y));
            CountMove(p);
            return ResolveKingLoss();
        }
        List<GamePiece> occupants = PiecesIn(row);
        float reach = MoveArrivalDelay(p) * 0.55f;
        // 討伐任務：先頭の 1 列に防壁があれば、どれも攻撃して跳ね返る（移動として数える。Prototype の play.js の moveGiant）
        List<GamePiece> walls = occupants.FindAll(q => q.player != p.player && PieceRules.IsWallPiece(q.type));
        // 魔法「壁」も同じ（どれも一撃で崩す：GiantRules.WallDamage）
        bool cellWalls = row.Exists(c => Cells.CanHitWall(c.x, c.y));
        if (walls.Count > 0 || cellWalls)
        {
            if (magicFx != null) magicFx.Bounce(p, tx, ty, reach);
            captureFxDelay = reach;
            foreach (GamePiece w in walls) HitWall(w, HandUIManager.GetJapaneseName(p.type));
            foreach (MatchSquare c in row) HitWallCell(c.x, c.y, HandUIManager.GetJapaneseName(p.type), null, GiantRules.WallDamage);
            captureFxDelay = 0f;
            CountMove(p);
            return ResolveKingLoss();
        }
        bool bounced = false;
        List<GamePiece> enemies = occupants.FindAll(q => q.player != p.player && !PieceRules.IsExplosive(q.type));
        if (enemies.Count > 0)
        {
            bool blocked = false;
            captureFxDelay = reach;
            foreach (GamePiece q in enemies)
            {
                if (IsOnBoard(q) && !CapturePiece(q, p.player, p)) blocked = true;
            }
            captureFxDelay = 0f;
            if (!IsOnBoard(p)) return ResolveKingLoss();
            if (!blocked)
            {
                foreach (MatchSquare c in row)
                {
                    GamePiece q = gameBoard.GetPieceAt(c.x, c.y);
                    if (q != null && !PieceRules.IsExplosive(q.type)) blocked = true;
                }
            }
            bounced = blocked;
            if (bounced && magicFx != null) magicFx.Bounce(p, tx, ty, reach); // 盾・巨人に防がれた：元の位置へ跳ね返る
        }
        if (!bounced)
        {
            List<GamePiece> bombs = occupants.FindAll(q => PieceRules.IsExplosive(q.type) && IsOnBoard(q));
            List<Vector2Int> before = GameBoard.Footprint(p, p.X, p.Y);
            List<Vector2Int> bombAt = bombs.ConvertAll(b => new Vector2Int(b.X, b.Y));
            // 火薬のマスにも重なる（火薬は盤から外れ、すぐに爆発する）
            foreach (GamePiece b in bombs)
            {
                gameBoard.DetachPiece(b);
                RemoveDefeatedPiece(new PieceDefeat(b, DefeatKind.Vanish, null, ReasonExplosion));
            }
            gameBoard.MoveGiant(p, to.x, to.y);
            AnimatePieceMove(p, GameHelper.CalcPanelLocation(to.x, to.y));
            foreach (Vector2Int b in bombAt) Explode(b.x, b.y, MoveArrivalDelay(p));
            if (!IsOnBoard(p)) return ResolveKingLoss();
            List<Vector2Int> entered = GameBoard.Footprint(p, p.X, p.Y).FindAll(c => !before.Contains(c));
            enterCellFxDelay = 0.2f;
            bool alive = EnterGiantCells(p, entered);
            enterCellFxDelay = 0f;
            if (!alive) return ResolveKingLoss();
        }
        CountMove(p);
        return ResolveKingLoss();
    }

    // マスの一覧にいる駒（巨人は何マス重なっても 1 つ。先に出たほうの順）
    public List<GamePiece> PiecesIn(IEnumerable<MatchSquare> cells)
    {
        List<GamePiece> res = new List<GamePiece>();
        foreach (MatchSquare c in cells)
        {
            GamePiece q = gameBoard.GetPieceAt(c.x, c.y);
            if (q != null && !res.Contains(q)) res.Add(q);
        }
        return res;
    }

    public List<GamePiece> PiecesIn(IEnumerable<Vector2Int> cells)
    {
        List<MatchSquare> list = new List<MatchSquare>();
        foreach (Vector2Int c in cells) list.Add(c);
        return PiecesIn(list);
    }

    // 巨人 q への 1 回の攻撃：HP を 1 減らす（by は攻撃の名前。演出・ログ用）。0 になったら true（呼び出し側が倒す）
    bool HitGiant(GamePiece q, string by)
    {
        q.hp = Mathf.Max(0, (q.hp > 0 ? q.hp : GiantRules.MaxHp) - 1);
        float delay = ActiveSpecial != null ? Mathf.Max(0f, ActiveSpecial.HitTime) : Mathf.Max(captureFxDelay, enterCellFxDelay);
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, delay + 0.5f);
        string by2 = string.IsNullOrEmpty(by) ? "" : $"{by}の";
        Debug.Log($"({q.X}, {q.Y})：{TurnEndAction.SideName(q.player)}の巨人が{by2}攻撃を受けた（HP {q.hp} / {GiantRules.MaxHp}）{(q.hp > 0 ? "" : " 倒れた！")}");
        GiantHit?.Invoke(new GiantHitInfo(q, q.hp, by, delay));
        return q.hp <= 0;
    }

    // 巨人 p が新しく入ったマス cells の効果：落とし穴・炎上のマスが 1 つでもあれば 1 回の攻撃を受ける（落とし穴は全部閉じる。炎上はそのまま）。
    // HP が 0 になったら消失する。残れたら true
    bool EnterGiantCells(GamePiece p, List<Vector2Int> cells)
    {
        BoardCells board = Cells;
        if (board == null) return true;
        bool hit = false, trap = false;
        foreach (Vector2Int c in cells)
        {
            BoardCell cell = board.At(c.x, c.y);
            if (cell == null) continue;
            if (cell.HasTrap)
            {
                board.SpringTrap(c.x, c.y);
                trap = true;
                hit = true;
            }
            else if (cell.IsBurning) hit = true;
        }
        if (!hit) return true;
        VanishPiece(p, trap ? BoardCells.ReasonTrap : BoardCells.ReasonBurning);
        return IsOnBoard(p);
    }
}

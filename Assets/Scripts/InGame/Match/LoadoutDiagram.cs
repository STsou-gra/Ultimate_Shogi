using System;

// 編成の画面の説明欄に出す、小さなマスの図：駒の動けるマス・魔法の届くマス。
// 図は決まりのコード（PieceMoves・GiantRules・PieceRules・BoardZones など）から作るので、決まりを変えると図も変わる。
// 上が前（敵陣の側）。cells[行, 列] は上から・左から。GameObject に依存しない（単体テスト：EditorUiTests）
public enum DiagramCell
{
    None,
    Body,  // その駒（魔法なら王将）がいるマス
    Main,  // 動ける・当たるマス
    Sub,   // 選べる向き・置ける場所など、補足のマス
}

public class LoadoutDiagram
{
    public string Caption;           // 図の見出し（「動けるマス」など）
    public DiagramCell[,] Cells;
    public int MarkRow = -1, MarkCol = -1; // 駒の字を出すマス（なければ -1）

    public int Rows => Cells.GetLength(0);
    public int Cols => Cells.GetLength(1);

    const PlayerType Own = PlayerType.Player1;

    // 図の中の座標は盤と同じ向き（x = 段。前が +、y = 筋。右が +）。行は上から並ぶので x を裏返す
    LoadoutDiagram(string caption, int rows, int cols)
    {
        Caption = caption;
        Cells = new DiagramCell[rows, cols];
    }

    public DiagramCell At(int x, int y) => Cells[Rows - 1 - x, y];
    bool Has(int x, int y) => x >= 0 && x < Rows && y >= 0 && y < Cols;

    // 補足のマス（Sub）の上には重ねる。駒のマス（Body）と、先に決まった Main は変えない
    void Put(int x, int y, DiagramCell kind)
    {
        if (!Has(x, y)) return;
        DiagramCell now = At(x, y);
        if (now == DiagramCell.Body || (now == DiagramCell.Main && kind == DiagramCell.Sub)) return;
        Cells[Rows - 1 - x, y] = kind;
    }

    void Fill(DiagramCell kind, Func<int, int, bool> match)
    {
        for (int x = 0; x < Rows; x++)
        {
            for (int y = 0; y < Cols; y++) if (match(x, y)) Put(x, y, kind);
        }
    }

    // 図の (x, y) に駒を置く（radius 1 なら 3×3 の駒）
    LoadoutDiagram Mark(int x, int y, int radius = 0)
    {
        Fill(DiagramCell.Body, (cx, cy) => Math.Abs(cx - x) <= radius && Math.Abs(cy - y) <= radius);
        MarkRow = Rows - 1 - x;
        MarkCol = y;
        return this;
    }

    // ------------------------------------------------------------
    //  駒
    // ------------------------------------------------------------

    public static LoadoutDiagram OfPiece(PieceType type)
    {
        if (PieceRules.IsGiant(type)) return OfGiant(type);
        if (PieceRules.IsExplosive(type))
        {
            LoadoutDiagram bomb = new LoadoutDiagram("爆発するマス", 5, 5).Mark(2, 2);
            bomb.Fill(DiagramCell.Main, (x, y) => PieceRules.IsInExplosion(2, 2, x, y));
            return bomb;
        }
        bool slides = type == PieceType.Rook || type == PieceType.Bishop || type == PieceType.Lance;
        int n = slides || PieceRules.IsSniper(type) ? 7 : 5, c = n / 2;
        if (PieceRules.IsSniper(type))
        {
            LoadoutDiagram snipe = new LoadoutDiagram("撃てるマス", n, n).Mark(c, c);
            snipe.Fill(DiagramCell.Sub, (x, y) => true); // 遠さも、間の駒も関係ない
            return snipe;
        }
        LoadoutDiagram d = new LoadoutDiagram("動けるマス", n, n).Mark(c, c);
        d.Fill(DiagramCell.Main, (x, y) => PieceMoves.CanMoveByPattern(type, Own, false, x - c, y - c));
        return d;
    }

    const int GiantReach = 3; // 何マスでも進めるボスの駒は、ここまでを図に出す

    static LoadoutDiagram OfGiant(PieceType type)
    {
        GiantRules.GiantSpec spec = GiantRules.Spec(type);
        int reach = spec.ForwardOnly ? spec.MaxSteps : Math.Min(spec.MaxSteps, GiantReach);
        int size = GiantRules.Size + reach * 2;
        int cx = spec.ForwardOnly ? GiantRules.Radius : GiantRules.Radius + reach;
        LoadoutDiagram d = spec.ForwardOnly ? new LoadoutDiagram("動けるマス", GiantRules.Size + reach, GiantRules.Size + 2) : new LoadoutDiagram("動けるマス", size, size);
        int cy = d.Cols / 2;
        d.Mark(cx, cy, GiantRules.Radius);
        foreach (int orient in spec.Orients)
        {
            PieceRules.SwordDirection(Own, orient, out int dx, out int dy);
            for (int k = 1; k <= reach; k++) d.Fill(DiagramCell.Main, (x, y) => GiantRules.Covers(cx + dx * k, cy + dy * k, x, y));
        }
        return d;
    }

    // ------------------------------------------------------------
    //  魔法（SkillDefinition.Id）。範囲のない魔法（盾・翼・カウンター・停止世界）は null
    // ------------------------------------------------------------

    public static LoadoutDiagram OfMagic(string id)
    {
        const int N = BoardCells.Size, Mid = N / 2;
        switch (id)
        {
            case "Sword":
            {
                LoadoutDiagram d = new LoadoutDiagram("斬るマス（8 方向）", 5, 5).Mark(2, 2);
                foreach (MatchSquare s in PieceRules.SwordSquares(Own, 2, 2, 0)) d.Put(s.x, s.y, DiagramCell.Main);
                d.Fill(DiagramCell.Sub, (x, y) => Math.Abs(x - 2) <= 1 && Math.Abs(y - 2) <= 1);
                return d;
            }
            case "Phalanx":
            {
                LoadoutDiagram d = new LoadoutDiagram("攻撃するマス", 5, 5).Mark(2, 2);
                foreach (MatchSquare s in PhalanxRules.Squares(Own, 2, 2, 1, 0)) d.Put(s.x, s.y, DiagramCell.Main);
                return d;
            }
            case "Bomb":
            {
                LoadoutDiagram d = new LoadoutDiagram("爆発するマス", 7, 7).Mark(3, 3);
                MatchSquare to = PieceRules.BombLanding(Own, 3, 3, 0);
                d.Fill(DiagramCell.Main, (x, y) => PieceRules.IsInExplosion(to.x, to.y, x, y));
                d.Fill(DiagramCell.Sub, (x, y) => PieceRules.IsBombRange(3, 3, x, y));
                return d;
            }
            case "Bow":
            {
                LoadoutDiagram d = new LoadoutDiagram("狙えるマス", N, N).Mark(1, Mid);
                d.Fill(DiagramCell.Main, (x, y) => PieceRules.IsInView(Own, 1, x));
                return d;
            }
            case "Invincible":
            {
                LoadoutDiagram d = new LoadoutDiagram("動けるマス", 7, 7).Mark(3, 3);
                d.Fill(DiagramCell.Main, (x, y) => PieceMoves.CanMoveByPattern(PieceType.King, Own, false, x - 3, y - 3)
                                                   || InvincibleRules.IsDoubleMove(PieceType.King, Own, false, x - 3, y - 3));
                return d;
            }
            case "BlackHole":
            {
                LoadoutDiagram d = new LoadoutDiagram("吸いこむマス", 7, 7);
                d.Fill(DiagramCell.Main, (x, y) => Math.Abs(x - 3) <= 1 && Math.Abs(y - 3) <= 1);
                d.Fill(DiagramCell.Sub, (x, y) => Math.Abs(x - 3) <= 2 && Math.Abs(y - 3) <= 2);
                return d;
            }
            case "Meteor":
            {
                LoadoutDiagram d = OnBoard("落とすマス", x => !BoardZones.IsOwnZone(PlayerType.Player2, x));
                d.Fill(DiagramCell.Main, (x, y) => Math.Abs(x - 4) <= 1 && Math.Abs(y - Mid) <= 1);
                return d;
            }
            case "Cannon":
            {
                LoadoutDiagram d = OnBoard("撃つマス（縦 3 列）", x => false);
                d.Fill(DiagramCell.Main, (x, y) => Math.Abs(y - Mid) <= 1);
                return d;
            }
            case "Warp":
            {
                LoadoutDiagram d = OnBoard("飛べるマス", x => !BoardZones.IsOwnZone(PlayerType.Player2, x)).Mark(0, Mid);
                d.Put(4, 6, DiagramCell.Main);
                return d;
            }
            case "Wall":
            {
                LoadoutDiagram d = OnBoard("建てられるマス", x => !BoardZones.IsOwnZone(PlayerType.Player2, x));
                d.Put(3, Mid, DiagramCell.Main);
                return d;
            }
            case "Pitfall":
            {
                LoadoutDiagram d = OnBoard("仕掛けられるマス", x => true);
                d.Put(4, Mid, DiagramCell.Main);
                return d;
            }
            case "UndeadParadise":
            {
                LoadoutDiagram d = OnBoard("復活するマス", x => false);
                d.Fill(DiagramCell.Main, (x, y) => BoardZones.IsOwnZone(Own, x));
                return d;
            }
            default: return null;
        }
    }

    // 盤全体の図。area の段を補足のマスにする
    static LoadoutDiagram OnBoard(string caption, Func<int, bool> area)
    {
        LoadoutDiagram d = new LoadoutDiagram(caption, BoardCells.Size, BoardCells.Size);
        d.Fill(DiagramCell.Sub, (x, y) => area(x));
        return d;
    }
}

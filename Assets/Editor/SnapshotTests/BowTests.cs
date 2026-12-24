// 通常魔法「弓矢」のテスト（BoardSimulator.Skills.cs の BowTargets・MagicKind.Bow）。
// Unity 版だけの魔法なので、Prototype のテストはない。座標は Unity のまま（x = 段、y = 筋。先手は +x へ進む）
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestBow()
    {
        TestBowView();
        TestBowPath();
        TestBowHit();
        TestBowRaid();
    }

    static BoardSnapshot BowBoard(PlayerType current = PlayerType.Player1)
    {
        BoardSnapshot s = Known(Basic(current), new[] { "Bow" }, new[] { "Bow" });
        s.players[0].energy = 20;
        s.players[1].energy = 20;
        return s;
    }

    static List<string> BowKeys(BoardSnapshot s, PlayerType side, int x, int y)
        => BoardSimulator.LegalActions(s, side).Where(a => a.skill == "Bow" && a.targets[0].x == x && a.targets[0].y == y)
            .Select(a => $"{a.to.x},{a.to.y}").ToList();

    // 狙える範囲：同じ段と前方すべて（距離は関係ない。間に駒・壁があっても狙えるが、矢はそれに当たる）。後ろ・斜め後ろと王将は射れない
    static void TestBowView()
    {
        BoardSnapshot s = BowBoard();
        Put(s, PieceType.SilverGeneral, P1, 4, 4);
        Put(s, PieceType.Pawn, P2, 7, 4);      // 前（間に駒と壁）
        Put(s, PieceType.Pawn, P1, 5, 4);      // 味方
        s.Cell(6, 4).state = CellState.Wall; s.Cell(6, 4).wall = 1;
        Put(s, PieceType.Pawn, P2, 8, 0);      // 遠くの斜め前（直線上にない）
        Put(s, PieceType.Pawn, P2, 4, 8);      // 横
        Put(s, PieceType.Pawn, P2, 3, 4);      // 後ろ
        Put(s, PieceType.Pawn, P2, 3, 5);      // 斜め後ろ
        Put(s, PieceType.Pawn, P2, 1, 0);      // 遠くの後ろ
        List<string> keys = BowKeys(s, P1, 4, 4);
        Check(keys.SequenceEqual(new[] { "4,8", "6,4", "7,4", "8,0" }), $"弓矢: 横と前方の相手と壁だけ（{string.Join(" ", keys)}）");
        Check(!BoardSimulator.CanApply(s, MgTo("Bow", 4, 4, 3, 4)) && !BoardSimulator.CanApply(s, MgTo("Bow", 4, 4, 3, 5)), "弓矢: 後ろ・斜め後ろは射れない");
        Check(!BoardSimulator.CanApply(s, MgTo("Bow", 4, 4, 8, 8)), "弓矢: 王将は射れない");
        Check(!BoardSimulator.CanApply(s, MgTo("Bow", 4, 4, 5, 4)) && !BoardSimulator.CanApply(s, MgTo("Bow", 4, 4, 6, 6)), "弓矢: 味方・空きマスは射れない");
        Check(!BoardSimulator.CanApply(s, Mg("Bow", (4, 4))), "弓矢: 射る相手のない行動は不可");

        // 後手は逆向き
        BoardSnapshot g = BowBoard(P2);
        Put(g, PieceType.SilverGeneral, P2, 4, 4);
        Put(g, PieceType.Pawn, P1, 2, 7);
        Put(g, PieceType.Pawn, P1, 5, 4);
        keys = BowKeys(g, P2, 4, 4);
        Check(keys.SequenceEqual(new[] { "2,7" }), $"弓矢: 後手は段の小さい側が前方（{string.Join(" ", keys)}）");

        // 見える相手がいない駒は選べない。だれも射れなければ使えない
        BoardSnapshot n = BowBoard();
        Check(!BoardSimulator.LegalActions(n, P1).Any(a => a.skill == "Bow"), "弓矢: 射れる相手がいなければ使えない");
    }

    // 軌道：まっすぐ飛び、途中の駒・壁に当たったら、狙った相手には届かない
    static void TestBowPath()
    {
        string Path(int fx, int fy, int tx, int ty) => string.Join(" ", PieceRules.ArrowPath(fx, fy, tx, ty).Select(c => $"{c.x}{c.y}"));
        Check(Path(2, 4, 5, 4) == "34 44 54" && Path(2, 4, 2, 1) == "23 22 21" && Path(6, 6, 4, 4) == "55 44", "弓矢の軌道: まっすぐ・斜め");
        Check(Path(2, 4, 4, 5) == "34 35 45" && Path(2, 4, 4, 3) == "34 33 43", "弓矢の軌道: 桂馬の位置は、間の 2 マスの両方を通る");
        Check(Path(1, 1, 6, 3) == "21 32 42 53 63", $"弓矢の軌道: 半端な角度は、直線にいちばん近いマス（{Path(1, 1, 6, 3)}）");

        // 途中の相手の駒：それを取る
        BoardSnapshot s = BowBoard();
        Put(s, PieceType.SilverGeneral, P1, 2, 4);
        Put(s, PieceType.Pawn, P2, 4, 4);
        SnapshotPiece rook = Put(s, PieceType.Rook, P2, 7, 4);
        Check(BoardSimulator.Apply(s, MgTo("Bow", 2, 4, 7, 4)) && s.At(4, 4) == null && s.Contains(rook) && Hand(s, P1, PieceType.Pawn) == 1 && Hand(s, P1, PieceType.Rook) == 0, "弓矢の軌道: 手前の相手に当たり、狙った駒には届かない");

        // 途中の壁：耐久が 1 減る
        BoardSnapshot w = BowBoard();
        Put(w, PieceType.SilverGeneral, P1, 2, 4);
        w.Cell(5, 4).state = CellState.Wall; w.Cell(5, 4).wall = 0; w.Cell(5, 4).wallHp = 5;
        rook = Put(w, PieceType.Rook, P2, 7, 4);
        Check(BoardSimulator.Apply(w, MgTo("Bow", 2, 4, 7, 4)) && w.Cell(5, 4).wallHp == 4 && w.Contains(rook), "弓矢の軌道: 手前の壁に当たる");

        // 途中の味方：消失する（持ち駒にもエナジーにもならない）。盾は効かない。火薬なら爆発
        BoardSnapshot o = BowBoard();
        Put(o, PieceType.SilverGeneral, P1, 2, 4);
        SnapshotPiece own = Put(o, PieceType.GoldGeneral, P1, 5, 4);
        rook = Put(o, PieceType.Rook, P2, 7, 4);
        Check(BoardSimulator.Apply(o, MgTo("Bow", 2, 4, 7, 4)) && !o.Contains(own) && o.Contains(rook) && o.players[0].hand.Sum() == 0 && o.players[1].hand.Sum() == 0 && o.players[0].energy == 15, "弓矢の軌道: 手前の味方は消失する");
        BoardSnapshot x = BowBoard();
        Put(x, PieceType.SilverGeneral, P1, 1, 4);
        Put(x, PieceType.Gunpowder, P1, 6, 4);
        rook = Put(x, PieceType.Rook, P2, 7, 4);
        Check(BoardSimulator.Apply(x, MgTo("Bow", 1, 4, 7, 4)) && !x.Contains(rook) && x.At(6, 4) == null, "弓矢の軌道: 手前の火薬は爆発する");

        // 途中が王将（自分・相手）なら、その先は狙えない
        foreach (PlayerType side in new[] { P1, P2 })
        {
            BoardSnapshot k = BowBoard();
            Put(k, PieceType.SilverGeneral, P1, 2, 4);
            k.MovePiece(k.pieces.First(p => p.type == PieceType.King && p.Owner == side), 4, 4);
            Put(k, PieceType.Rook, P2, 7, 4);
            Put(k, PieceType.Pawn, P2, 7, 1);
            Check(BowKeys(k, P1, 2, 4).SequenceEqual(new[] { "7,1" }), $"弓矢の軌道: 王将の向こうは狙えない（{side}）");
        }

        // 軌道の外の駒はさえぎらない。後手も同じ
        BoardSnapshot g = BowBoard(P2);
        Put(g, PieceType.SilverGeneral, P2, 7, 4);
        Put(g, PieceType.Pawn, P1, 5, 5); Put(g, PieceType.Pawn, P1, 5, 3);
        Put(g, PieceType.Rook, P1, 2, 4);
        Check(BoardSimulator.Apply(g, MgTo("Bow", 7, 4, 2, 4)) && g.At(2, 4) == null && Hand(g, P2, PieceType.Rook) == 1, "弓矢の軌道: 横の駒はさえぎらない・後手も同じ");
    }

    static void TestBowHit()
    {
        // 取り：持ち駒になる・コスト 5・手番を使う。射た駒は動かない
        BoardSnapshot s = BowBoard();
        SnapshotPiece archer = Put(s, PieceType.SilverGeneral, P1, 2, 4);
        Put(s, PieceType.Rook, P2, 7, 1);
        Check(BoardSimulator.Apply(s, MgTo("Bow", 2, 4, 7, 1)), "弓矢: apply");
        Check(s.At(7, 1) == null && Hand(s, P1, PieceType.Rook) == 1 && s.At(2, 4) == archer, "弓矢: 取って持ち駒にする・射た駒は動かない");
        Check(s.players[0].energy == 20 - 5 + PieceValues.CapturerGain(PieceType.Rook) && s.Current == P2, $"弓矢: コスト 5・取りのエナジー・手番を使う（{s.players[0].energy}）");

        // 盾は 1 回だけ防ぐ
        BoardSnapshot g = BowBoard();
        Put(g, PieceType.SilverGeneral, P1, 2, 4);
        SnapshotPiece gold = Put(g, PieceType.GoldGeneral, P2, 6, 4);
        gold.shield = true;
        BoardSimulator.Apply(g, MgTo("Bow", 2, 4, 6, 4));
        Check(g.Contains(gold) && !gold.shield, "弓矢: 盾は割れて駒は残る");

        // 火薬は爆発する（周りの駒も消える）
        BoardSnapshot b = BowBoard();
        Put(b, PieceType.SilverGeneral, P1, 1, 4);
        Put(b, PieceType.Gunpowder, P2, 5, 4);
        SnapshotPiece near = Put(b, PieceType.Pawn, P2, 6, 5);
        BoardSimulator.Apply(b, MgTo("Bow", 1, 4, 5, 4));
        Check(b.At(5, 4) == null && !b.Contains(near) && Hand(b, P1, PieceType.Pawn) == 0, "弓矢: 火薬はその場で爆発");

        // カウンター：無効にされる。離れていれば反撃されない・前方 1×3 にいれば反撃される
        foreach (int x in new[] { 2, 5 })
        {
            BoardSnapshot c = BowBoard();
            SnapshotPiece a = Put(c, PieceType.SilverGeneral, P1, x, 4);
            SnapshotPiece q = Put(c, PieceType.GoldGeneral, P2, 6, 4);
            q.counter = true;
            BoardSimulator.Apply(c, MgTo("Bow", x, 4, 6, 4));
            Check(c.Contains(q) && !q.counter && c.Contains(a) == (x == 2), $"弓矢: カウンター（段 {x} から）");
        }
    }

    // 討伐任務：射るのは王将だけ。ボスは見えるマスだけ射れて、2 ダメージ
    static void TestBowRaid()
    {
        BoardSnapshot s = Raid(null, 1, null, new[] { "Bow" });
        FreezeAi(s);
        s.players[0].energy = 20;
        SnapshotPiece king = KingOf(s);
        List<MatchAction> legal = BoardSimulator.LegalActions(s, P1).FindAll(a => a.skill == "Bow");
        Check(legal.Count == 9 && legal.TrueForAll(a => a.targets[0] == new MatchSquare(king.x, king.y)), $"弓矢（討伐任務）: 王将からボスの 9 マス（{legal.Count}）");
        int hp = s.boss.hp;
        MatchSquare to = legal[0].to;
        Check(BoardSimulator.Apply(s, Own(MgTo("Bow", king.x, king.y, to.x, to.y), P1)) && s.boss.hp == hp - 2, $"弓矢（討伐任務）: ボスに 2 ダメージ（{hp} → {s.boss.hp}）");

        // ボスより奥に回り込んだら、後ろになるので射れない
        s.MovePiece(king, 8, 0);
        SetBoss(s, 3, 4);
        Check(!BoardSimulator.LegalActions(s, P1).Any(a => a.skill == "Bow"), "弓矢（討伐任務）: 王将より手前のボスは射れない");
    }
}

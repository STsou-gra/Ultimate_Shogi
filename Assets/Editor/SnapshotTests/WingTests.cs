// 翼状態の駒（鳥・通常魔法「翼」）の、必殺技・ファランクス・入れ替えのテスト。
// 期待値は本編（SpecialContext の CanLandOn・Step・Push、SpecialKit.ChargePath、PhalanxAdvance、SwapPieceEffect）と同じ
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static SnapshotPiece Winged(SnapshotPiece p, bool wing = true)
    {
        p.wing = wing;
        p.moveCount = 9; // 必殺技がたまっている
        return p;
    }

    static void TestWing()
    {
        foreach (bool wing in new[] { true, false })
        {
            string name = wing ? "翼あり" : "翼なし";

            // 突進：翼の駒は破壊マスを通り抜ける
            BoardSnapshot s = Known(Basic());
            SnapshotPiece fu = Winged(Put(s, PieceType.Pawn, P1, 2, 4), wing);
            SnapshotPiece foe = Put(s, PieceType.SilverGeneral, P2, 5, 4);
            s.Cell(4, 4).state = CellState.Broken;
            BoardSimulator.Apply(s, Spc(2, 4));
            Check(wing ? s.At(5, 4) == fu && !s.Contains(foe) : s.At(3, 4) == fu && s.Contains(foe), $"翼（突進・破壊マス）: {name}");

            // 突進：翼の駒は火薬を飛び越える（なければ爆発）
            s = Known(Basic());
            fu = Winged(Put(s, PieceType.Pawn, P1, 2, 4), wing);
            foe = Put(s, PieceType.SilverGeneral, P2, 6, 4);
            SnapshotPiece bomb = Put(s, PieceType.Gunpowder, P2, 4, 4);
            BoardSimulator.Apply(s, Spc(2, 4));
            Check(wing ? s.At(6, 4) == fu && s.Contains(bomb) : !s.Contains(fu) && !s.Contains(bomb), $"翼（突進・火薬）: {name}");

            // 桂の跳躍：翼の駒は破壊マスにも降りられる
            s = Known(Basic());
            Winged(Put(s, PieceType.Knight, P1, 3, 4), wing);
            Put(s, PieceType.Pawn, P2, 5, 5);
            int before = BoardSimulator.LegalActions(s, P1).Count(a => a.type == MatchActionType.Special && a.from.x == 3 && a.from.y == 4);
            s.Cell(5, 3).state = CellState.Broken;
            int after = BoardSimulator.LegalActions(s, P1).Count(a => a.type == MatchActionType.Special && a.from.x == 3 && a.from.y == 4);
            Check(before > 0 && after == (wing ? before : before - 1), $"翼（跳躍・破壊マス）: {name}（{before} → {after}）");

            // 金剛衝：翼の駒は破壊マスへも押し出される
            s = Known(Basic());
            Winged(Put(s, PieceType.GoldGeneral, P1, 4, 4), false);
            SnapshotPiece gi = Winged(Put(s, PieceType.SilverGeneral, P2, 5, 4), wing);
            s.Cell(6, 4).state = CellState.Broken;
            BoardSimulator.Apply(s, Spc(4, 4));
            Check(s.At(wing ? 6 : 5, 4) == gi, $"翼（押し出し・破壊マス）: {name}");

            // ファランクス：翼の駒は破壊マスへも前進する
            s = Known(Basic());
            SnapshotPiece kin = Winged(Put(s, PieceType.GoldGeneral, P1, 3, 4), wing);
            kin.phalanx = true;
            SnapshotPiece mover = Put(s, PieceType.Pawn, P1, 2, 0);
            s.Cell(4, 4).state = CellState.Broken;
            BoardSimulator.Apply(s, Mv(mover.x, mover.y, 3, 0));
            Check(s.At(wing ? 4 : 3, 4) == kin, $"翼（ファランクス・破壊マス）: {name}");

            // 入れ替え：落とし穴の上の駒とは、翼の駒だけ入れ替えられる
            s = Known(Basic(), new[] { "SwapPiece" });
            s.players[0].energy = 50;
            Winged(Put(s, PieceType.GoldGeneral, P1, 3, 4), wing);
            Winged(Put(s, PieceType.SilverGeneral, P1, 4, 6));
            s.Cell(4, 6).trap = (int)P2;
            Check(BoardSimulator.Apply(s, Mg("SwapPiece", (3, 4), (4, 6))) == wing, $"翼（入れ替え・落とし穴）: {name}");
        }

        // 押し出された鳥は、火薬のマスの手前で止まる（爆発させない）
        BoardSnapshot b = Known(Basic());
        Winged(Put(b, PieceType.GoldGeneral, P1, 4, 4), false);
        SnapshotPiece bird = Put(b, PieceType.Bird, P2, 5, 4);
        SnapshotPiece powder = Put(b, PieceType.Gunpowder, P2, 6, 4);
        BoardSimulator.Apply(b, Spc(4, 4));
        Check(b.At(5, 4) == bird && b.Contains(powder), "翼（押し出し）: 鳥は火薬のマスで止まる");
    }
}

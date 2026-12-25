using System.Collections.Generic;

// 盤面のシミュレーションの続き：棋士戦 EX-HARD の援軍（GameModeDef.KishiReinforceEvery）。GameSystem.ShogiBoss.cs も同じ決まりをここで使う。
//
//  ・棋士（後手）の手番の始めに、ターン数が KishiReinforceEvery の倍数なら、ふつうの駒（歩・香・桂・銀・金・角・飛）から 1 枚を
//    対局の乱数で選んで持ち駒に足す（打てるマスがある種類だけから選ぶ。なければ援軍なし）
//  ・その手番、棋士は最初にその駒を打つ（ふだんの 1 手とは別の追加行動：打ったあとも手番が続く ＝ 2回行動と同じ extraTurn）
//  ・打てるのは、ふつうに打てるマス（二歩・行き所のない駒など）のうち、プレイヤーの王将に王手がかからないマスだけ
//  ・援軍を打つまでは、ほかの行動はできない（BoardSnapshot.reinforce・GameSystem の reinforcePiece）
public static partial class BoardSimulator
{
    // 援軍に選ぶ駒（この順の中から乱数で 1 つ）
    public static readonly PieceType[] ReinforceTypes =
    {
        PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral, PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook,
    };

    // 援軍を打つ席（棋士）
    public const PlayerType ReinforceSide = PlayerType.Player2;

    // side の手番の始まりが援軍の手番か（turnNumber は今のターン数）
    public static bool IsReinforceTurn(GameModeDef mode, PlayerType side, int turnNumber)
    {
        int every = mode != null ? mode.KishiReinforceEvery : 0;
        return every > 0 && side == ReinforceSide && turnNumber > 0 && turnNumber % every == 0;
    }

    // 次の援軍までのターン数（今のターンが援軍のターンで、まだ棋士の手番が来ていなければ 0。援軍がなければ -1）
    public static int TurnsUntilReinforce(GameModeDef mode, int turnNumber)
    {
        int every = mode != null ? mode.KishiReinforceEvery : 0;
        if (every <= 0) return -1;
        int r = turnNumber % every;
        return r == 0 ? 0 : every - r;
    }

    // 援軍の駒 type を (x, y) に打てるか（ふつうに打てて、プレイヤーの王将に王手がかからない）
    public static bool CanReinforceDropTo(BoardSnapshot s, PieceType type, int x, int y)
    {
        if (!CanDropTo(s, ReinforceSide, type, x, y)) return false;
        return !SnapshotRules.DropGivesCheck(s, ReinforceSide, type, x, y);
    }

    // 援軍の駒 type を打てるマスが 1 つでもあるか
    public static bool HasReinforceSquare(BoardSnapshot s, PieceType type)
    {
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (CanReinforceDropTo(s, type, x, y)) return true;
            }
        }
        return false;
    }

    // 援軍の駒を選ぶ（打てるマスがある種類から、rng で 1 つ。なければ null で、乱数は引かない）
    public static PieceType? PickReinforcement(BoardSnapshot s, GameRng rng)
    {
        List<PieceType> candidates = new List<PieceType>();
        foreach (PieceType t in ReinforceTypes)
        {
            if (HasReinforceSquare(s, t)) candidates.Add(t);
        }
        if (candidates.Count == 0) return null;
        return candidates[rng.Range(candidates.Count)];
    }

    // 手番の始まり（NextState）：援軍の手番なら、駒を持ち駒に足し、それを打つまで手番が続くようにする
    static void GrantReinforcement(BoardSnapshot s)
    {
        if (s.gameOver || !IsReinforceTurn(s.Mode, s.Current, s.turnNumber)) return;
        GameRng rng = RngOf(s);
        PieceType? type = PickReinforcement(s, rng);
        s.rngState = rng.State;
        if (!type.HasValue) return;
        AddToHand(s, ReinforceSide, type.Value, true);
        s.reinforce = (int)type.Value;
        s.extraTurn = true;
    }

    // 援軍を打つ前に、me ができない行動の理由（できるなら null）
    public static string ReinforceBlockReason(BoardSnapshot s, PlayerType me, MatchAction a)
    {
        if (s.reinforce < 0 || me != ReinforceSide) return null;
        PieceType type = (PieceType)s.reinforce;
        if (a.type != MatchActionType.Drop || a.piece != type) return $"先に持ち駒の{PieceNames.Full(type)}を打ちます";
        if (!a.to.IsOnBoard || !CanReinforceDropTo(s, type, a.to.x, a.to.y)) return "この持ち駒は王手になるマスには打てません";
        return null;
    }
}

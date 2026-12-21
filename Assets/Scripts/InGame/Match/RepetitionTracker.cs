using System.Collections.Generic;

// 千日手の判定（本将棋型。MatchPolicy.JudgesRepetition）。GameObject に依存しない（Tests/SnapshotTests でも動く）。
//
//  ・手番の始めに、その局面（GameSystem.BuildPositionKey の文字列）・手番・手番の側が王手されているかを Record で記録する
//  ・同じ局面が RepeatLimit（4）回目になったら対局を終える：
//      繰り返しの間（その局面が最初に出てから今まで）、片方の手番の局面がすべて王手されていた → 連続王手の千日手。王手をかけ続けた側の負け
//      そうでなければ → 引き分け
//  ・局面の書き出し・読み込み（MatchSnapshot.positions）は History と Add で同じ記録を写す
public enum RepetitionOutcome
{
    None,           // まだ千日手ではない
    Draw,           // 千日手：引き分け
    PerpetualCheck, // 連続王手の千日手：王手をかけ続けた側の負け
}

public sealed class RepetitionTracker
{
    // 同じ局面が何回目になったら千日手か
    public const int RepeatLimit = 4;

    // 連続王手を調べる順（先手から。順序を変えないこと）
    private static readonly PlayerType[] Sides = { PlayerType.Player1, PlayerType.Player2 };

    // 記録した局面 1 つ
    public struct Position
    {
        public string Key;
        public PlayerType SideToMove;
        public bool InCheck; // 手番の側が王手されていたか
    }

    private readonly List<Position> history = new List<Position>();
    private readonly Dictionary<string, int> counts = new Dictionary<string, int>();

    // 記録した順の局面
    public IReadOnlyList<Position> History => history;

    public void Clear()
    {
        history.Clear();
        counts.Clear();
    }

    // 局面を記録するだけ（判定しない。局面の読み込みで使う）。key が null なら "" として記録する
    public void Add(string key, PlayerType sideToMove, bool inCheck)
    {
        Count(key ?? "", sideToMove, inCheck);
    }

    // 局面を記録して、千日手になったかを返す。PerpetualCheck のときは winner に勝った側（王手をかけられ続けた側）が入る
    public RepetitionOutcome Record(string key, PlayerType sideToMove, bool inCheck, out PlayerType winner)
    {
        winner = PlayerType.Player1;
        key = key ?? "";
        if (Count(key, sideToMove, inCheck) < RepeatLimit) return RepetitionOutcome.None;

        // 連続王手の千日手：繰り返しの間、片方の手番の局面がすべて王手されていたら、王手をかけ続けた側の負け（先手から調べる）
        int first = history.FindIndex(r => r.Key == key);
        foreach (PlayerType checkedSide in Sides)
        {
            bool found = false;
            bool allInCheck = true;
            for (int i = first; i < history.Count; i++)
            {
                if (history[i].SideToMove != checkedSide) continue;
                found = true;
                if (!history[i].InCheck)
                {
                    allInCheck = false;
                    break;
                }
            }
            if (found && allInCheck)
            {
                winner = checkedSide;
                return RepetitionOutcome.PerpetualCheck;
            }
        }
        return RepetitionOutcome.Draw;
    }

    // 最後に記録した局面が、これまでに何回出たか（まだ何も記録していなければ 0）。千日手の手前の警告で使う
    public int LastCount => history.Count == 0 ? 0 : counts[history[history.Count - 1].Key];

    // 記録して、その局面が何回目かを返す
    int Count(string key, PlayerType sideToMove, bool inCheck)
    {
        history.Add(new Position { Key = key, SideToMove = sideToMove, InCheck = inCheck });
        counts.TryGetValue(key, out int count);
        count++;
        counts[key] = count;
        return count;
    }
}

// 千日手の判定（Match/RepetitionTracker.cs。GameSystem が本将棋型の手番の始めに使う）のテスト。
// 局面の文字列は GameSystem.BuildPositionKey が作るので、ここでは "A"・"B" などの文字列で代わりにする
using System.Linq;

static partial class SnapshotSuite
{
    static RepetitionOutcome Rec(RepetitionTracker t, string key, PlayerType side, bool inCheck)
    {
        return t.Record(key, side, inCheck, out _);
    }

    static void TestRepetition()
    {
        // 同じ局面が 4 回目で千日手（引き分け）。3 回目まではまだ
        {
            var t = new RepetitionTracker();
            for (int i = 0; i < 3; i++)
            {
                Check(Rec(t, "A", P1, false) == RepetitionOutcome.None, $"千日手: {i + 1} 回目はまだ");
                Check(Rec(t, "B", P2, false) == RepetitionOutcome.None, $"千日手: 相手の局面 {i + 1} 回目はまだ");
            }
            Check(Rec(t, "A", P1, false) == RepetitionOutcome.Draw, "千日手: 同じ局面の 4 回目で引き分け");
            Check(t.History.Count == 7, "千日手: 記録した局面は全部残る");
        }
        // 最後に記録した局面の回数（棋士戦の「あと 1 回で千日手」の警告で使う）
        {
            var t = new RepetitionTracker();
            Check(t.LastCount == 0, "千日手: 何も記録していなければ回数は 0");
            Rec(t, "A", P1, false); Rec(t, "B", P2, false); Rec(t, "A", P1, false);
            Check(t.LastCount == 2, "千日手: 最後の局面の回数を数える（A の 2 回目）");
            Rec(t, "B", P2, false);
            Check(t.LastCount == 2, "千日手: 局面ごとに数える（B の 2 回目）");
            Rec(t, "A", P1, false);
            Check(t.LastCount == RepetitionTracker.RepeatLimit - 1, "千日手: 3 回目＝千日手の 1 回前");
            Rec(t, "C", P2, false);
            Check(t.LastCount == 1, "千日手: 新しい局面は 1 回目");
        }
        // 違う局面は数を分けて数える（手番が違えば文字列が違う＝別の局面）
        {
            var t = new RepetitionTracker();
            foreach (string k in new[] { "A", "B", "C", "A", "B", "C", "A", "B", "C" })
            {
                Check(Rec(t, k, P1, false) == RepetitionOutcome.None, "千日手: 違う局面は 3 回ずつではまだ");
            }
            Check(Rec(t, "C", P1, false) == RepetitionOutcome.Draw, "千日手: C の 4 回目で引き分け");
        }
        // 連続王手の千日手：繰り返しの間、後手の局面がすべて王手 → 王手をかけ続けた先手の負け（勝ちは後手）
        {
            var t = new RepetitionTracker();
            RepetitionOutcome last = RepetitionOutcome.None;
            PlayerType winner = P1;
            for (int i = 0; i < 4; i++)
            {
                last = t.Record("A", P1, false, out winner);
                if (i < 3) t.Record("B", P2, true, out _);
            }
            Check(last == RepetitionOutcome.PerpetualCheck && winner == P2, "連続王手の千日手: 王手をかけられ続けた後手の勝ち");
        }
        // 後手が王手をかけ続けた → 先手の勝ち
        {
            var t = new RepetitionTracker();
            RepetitionOutcome last = RepetitionOutcome.None;
            PlayerType winner = P2;
            for (int i = 0; i < 4; i++)
            {
                t.Record("A", P1, true, out _);
                last = t.Record("B", P2, false, out winner);
            }
            Check(last == RepetitionOutcome.PerpetualCheck && winner == P1, "連続王手の千日手: 王手をかけられ続けた先手の勝ち");
        }
        // 繰り返しの間に 1 回でも王手でない局面があれば、ただの引き分け
        {
            var t = new RepetitionTracker();
            RepetitionOutcome last = RepetitionOutcome.None;
            for (int i = 0; i < 4; i++)
            {
                last = Rec(t, "A", P1, false);
                if (i < 3) Rec(t, i == 1 ? "C" : "B", P2, i != 1);
            }
            Check(last == RepetitionOutcome.Draw, "千日手: 王手でない局面が混じれば引き分け");
        }
        // 調べるのは、その局面が最初に出てから（それより前の王手でない局面は関係しない）
        {
            var t = new RepetitionTracker();
            Rec(t, "X", P2, false);
            PlayerType winner = P1;
            RepetitionOutcome last = RepetitionOutcome.None;
            for (int i = 0; i < 4; i++)
            {
                last = t.Record("A", P1, false, out winner);
                if (i < 3) Rec(t, "B", P2, true);
            }
            Check(last == RepetitionOutcome.PerpetualCheck && winner == P2, "連続王手の千日手: 繰り返しが始まる前の局面は見ない");
        }
        // 両方とも王手され続けた（ありえない局面の確認用）：先手から調べる
        {
            var t = new RepetitionTracker();
            PlayerType winner = P2;
            RepetitionOutcome last = RepetitionOutcome.None;
            for (int i = 0; i < 4; i++)
            {
                last = t.Record("A", P1, true, out winner);
                if (i < 3) Rec(t, "B", P2, true);
            }
            Check(last == RepetitionOutcome.PerpetualCheck && winner == P1, "連続王手の千日手: 両方なら先手から調べる");
        }
        // 局面の読み込み（Add）：記録を写したあとも、続けて数える。null は "" として扱う
        {
            var src = new RepetitionTracker();
            Rec(src, "A", P1, false);
            Rec(src, null, P2, true);
            Rec(src, "A", P1, false);
            var t = new RepetitionTracker();
            foreach (RepetitionTracker.Position p in src.History) t.Add(p.Key, p.SideToMove, p.InCheck);
            Check(t.History.Select(p => p.Key).SequenceEqual(new[] { "A", "", "A" }), "千日手: 読み込んだ記録は同じ順に残る（null は \"\"）");
            Check(t.History[1].SideToMove == P2 && t.History[1].InCheck, "千日手: 手番と王手も写す");
            Check(Rec(t, "A", P1, false) == RepetitionOutcome.None, "千日手: 読み込んだ 2 回 + 1 回 = 3 回目はまだ");
            // 4 回目：繰り返しの間の後手の局面（読み込んだ "" の 1 つ）は王手なので、連続王手の千日手になる（読み込んだ王手の記録も使う）
            Check(t.Record("A", P1, false, out PlayerType w) == RepetitionOutcome.PerpetualCheck && w == P2, "千日手: 読み込んだ記録から続けて 4 回目で判定する");
            t.Clear();
            Check(t.History.Count == 0 && Rec(t, "A", P1, false) == RepetitionOutcome.None, "千日手: Clear で記録を消す");
        }
    }
}

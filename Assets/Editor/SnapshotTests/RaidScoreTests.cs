using System;
using System.Collections.Generic;
using System.Linq;

// 討伐任務のスコア（Match/RaidScore.cs）：ランク・ゲージ・本日のランキング・表示・JSON
static partial class SnapshotSuite
{
    static RaidScoreEntry Score(string boss, int level, int turns, int ms, string at = "2026-12-26T10:00:00")
    {
        return new RaidScoreEntry { bossId = boss, level = level, turns = turns, timeMs = ms, at = at };
    }

    static void TestRaidScore()
    {
        // どのボス・難易度でも：区切りちょうどは上のランク、1 でも遅ければ下のランク。ゲージは点線（1/4 ごと）と一致し、遅いほど短い
        foreach (BossDef def in BossDefs.All)
        {
            for (int level = 0; level < def.LevelCount; level++)
            {
                string at = $"{def.Id} Lv{level}";
                RaidRankLimits l = RaidScores.LimitsOf(def.Id, level);
                Check(0 < l.S && l.S < l.A && l.A < l.B, $"スコア {at}: 区切りは S < A < B");
                (int limit, RaidRank rank, float line)[] lines = { (l.S, RaidRank.S, 0.75f), (l.A, RaidRank.A, 0.5f), (l.B, RaidRank.B, 0.25f) };
                foreach (var x in lines)
                {
                    Check(RaidScores.RankOf(def.Id, level, x.limit) == x.rank, $"スコア {at}: 区切りちょうどは {x.rank}");
                    Check(RaidScores.RankOf(def.Id, level, x.limit + 1) == x.rank - 1, $"スコア {at}: 区切りを過ぎたら {x.rank - 1}");
                    Check(Math.Abs(RaidScores.GaugeOf(def.Id, level, x.limit) - x.line) < 0.001f, $"スコア {at}: {x.rank} の区切りでゲージが点線に届く");
                    Check(RaidScores.GaugeOf(def.Id, level, x.limit + 1) < x.line, $"スコア {at}: 区切りを過ぎたらゲージは点線の手前");
                }
                float last = 2f;
                for (int i = 0; i <= 60; i++)
                {
                    int score = l.B * 3 * i / 60;
                    float g = RaidScores.GaugeOf(def.Id, level, score);
                    Check(g > 0f && g <= 1f && g <= last, $"スコア {at}: ゲージ {score} → {g}");
                    last = g;
                }
                Check(RaidScores.RankOf(def.Id, level, int.MaxValue) == RaidRank.C, $"スコア {at}: 討伐できれば C より下にならない");
            }
        }

        // HP が難易度で増える赤鬼王・大将軍・要塞・飛竜は、区切りも難しいほど長い
        foreach (string id in new[] { "akaoni", "daishogun", "yousai", "hiryu" })
        {
            for (int level = 1; level < KishiLevels.Count; level++)
            {
                RaidRankLimits easy = RaidScores.LimitsOf(id, level - 1), hard = RaidScores.LimitsOf(id, level);
                Check(hard.S > easy.S && hard.A > easy.A && hard.B > easy.B, $"スコア {id} Lv{level}: 区切りは 1 つ下の難易度より長い");
            }
        }

        // 盤上のボスはタイム、棋士戦はターン数で決まる
        Check(!RaidScores.UsesTurns("akaoni") && RaidScores.UsesTurns("kishi"), "スコア: ターン数で競うのは棋士戦だけ");
        Check(Score("kishi", 0, 10, 9000000).Rank == RaidRank.S, "スコア: 棋士戦のランクに時間は関係ない");

        // ランキング：同じボス・難易度・日付だけ、よい順、同じ記録は先に出した人が上
        List<RaidScoreEntry> all = new List<RaidScoreEntry>
        {
            Score("akaoni", 0, 0, 200000), Score("akaoni", 0, 0, 100000), Score("akaoni", 0, 0, 150000, "2026-12-25T23:59:59"),
            Score("daishogun", 0, 0, 90000), Score("kishi", 0, 20, 500000), Score("kishi", 1, 5, 1000), Score("kishi", 0, 12, 900000), Score("kishi", 0, 20, 400000),
        };
        List<RaidScoreEntry> r = RaidScores.Ranking(all, "akaoni", 0, "2026-12-26");
        Check(r.Select(e => e.timeMs).SequenceEqual(new[] { 100000, 200000 }), "ランキング: 前の日・ほかのボスは入らず、速い順");
        r = RaidScores.Ranking(all, "kishi", 0, "2026-12-26");
        Check(r.Select(e => e.turns).SequenceEqual(new[] { 12, 20, 20 }) && r[1].timeMs == 400000, "ランキング: 棋士戦はターン数の順、同じなら時間の短い順");
        r = RaidScores.Ranking(all, "akaoni", 0, "2026-12-26");
        Check(RaidScores.InsertIndex(r, Score("akaoni", 0, 0, 100000)) == 1 && RaidScores.InsertIndex(r, Score("akaoni", 0, 0, 99999)) == 0
            && RaidScores.InsertIndex(r, Score("akaoni", 0, 0, 999999)) == 2, "ランキング: 入る順位（同じタイムは後から来た方が下）");
        Check(RaidScores.InsertIndex(new List<RaidScoreEntry>(), Score("akaoni", 0, 0, 1)) == 0, "ランキング: 最初の記録は 1 位");

        // 表示
        Check(RaidScores.TimeLabel(108350) == "1:48.3" && RaidScores.TimeLabel(59960) == "0:59.9" && RaidScores.TimeLabel(0) == "0:00.0", "表示: タイム");
        Check(RaidScores.ScoreLabel("kishi", 18) == "18 ターン" && RaidScores.LimitLabel("akaoni", 270000) == "4:30 以内", "表示: ターン・区切り");
        Check(RaidScores.NextRankLabel("akaoni", 0, 1) == null && RaidScores.NextRankLabel("akaoni", 0, 180001) == "Aランクまで あと 0.1 秒", "表示: 次のランクまで");
        Check(RaidScores.ClockLabel(all[2]) == "23:59" && RaidScores.DayOf(new DateTime(2026, 1, 2)) == "2026-01-02", "表示: 時刻・日付");

        // JSON の往復と、壊れたファイル
        RaidScoreFile f = RaidScores.FromJson(RaidScores.ToJson(new RaidScoreFile { entries = all }));
        Check(f != null && f.entries.Count == all.Count && f.entries[4].turns == 20 && f.entries[4].timeMs == 500000 && f.entries[2].at == all[2].at, "JSON: 往復");
        Check(RaidScores.FromJson("") == null && RaidScores.FromJson("{ こわれた") == null, "JSON: 読めないものは null");
    }
}

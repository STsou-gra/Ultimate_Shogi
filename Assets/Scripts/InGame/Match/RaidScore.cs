using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// 討伐任務のスコア（展示のタイムアタック）：ランク（S・A・B・C・D）と、本日のランキングの並べ方。
//  ・盤上のボス（赤鬼王・大将軍・要塞・飛竜）は討伐したタイム、棋士戦は決着したターン数で競う（どちらも少ないほどよい）。
//    棋士戦は実際にかかった時間も残すが、参考の値（ターン数が同じときの順だけに使う）
//  ・ランキングはボスごと・難易度ごとに分かれ、同じ日の記録だけを比べる
//  ・討伐に失敗したら D。記録は残さない
// 画面・保存に関わらない決まりだけを置く（保存は Exhibition/RaidScoreStore.cs、画面は RaidResultView.cs・RaidRankingPanel.cs）
public enum RaidRank { D, C, B, A, S }

// 記録 1 件（JSON に保存する。フィールドの名前を変えると前の記録が読めなくなる）
[Serializable]
public class RaidScoreEntry
{
    public string bossId = "";
    public int level;       // 難易度（KishiLevels）
    public int turns;       // 棋士戦：決着したターン数（ほかのボスは 0）
    public int timeMs;      // かかった時間（ミリ秒。棋士戦では参考の値）
    public string at = "";  // 記録した日時（この PC の時刻。RaidScores.AtFormat）

    // 順位を決める値（棋士戦はターン数、ほかはミリ秒）
    public int Score => RaidScores.UsesTurns(bossId) ? turns : timeMs;
    public RaidRank Rank => RaidScores.RankOf(bossId, level, Score);
}

// 保存するファイルの中身
[Serializable]
public class RaidScoreFile
{
    public int version = 1;
    public List<RaidScoreEntry> entries = new List<RaidScoreEntry>();
}

// ランクの区切り（この値以内なら、そのランク。C は討伐できればいつでも）
public class RaidRankLimits
{
    public readonly int S, A, B;

    public RaidRankLimits(int s, int a, int b)
    {
        S = s;
        A = a;
        B = b;
    }
}

public static class RaidScores
{
    public const string AtFormat = "yyyy-MM-dd'T'HH:mm:ss";
    const string DayFormat = "yyyy-MM-dd";

    // ------------------------------------------------------------
    //  ランクの区切り（値は仮。試遊のタイムを見て、ここを直す）
    // ------------------------------------------------------------

    static RaidRankLimits Sec(int s, int a, int b) => new RaidRankLimits(s * 1000, a * 1000, b * 1000);

    // 盤上のボス：元のボスの Id ごと。NORMAL・HARD・EX-HARD の順（足りない難易度は、最後の値を使う）。
    // 赤鬼王・大将軍は飛竜と同じ割合で延ばす（HP が同じ 100・200・300。赤鬼王は 5 秒単位に丸めた）。
    // 要塞もそれに近い割合（分単位。HARD＝天空要塞、EX-HARD＝月面要塞）
    static readonly Dictionary<string, RaidRankLimits[]> TimeLimits = new Dictionary<string, RaidRankLimits[]>
    {
        { "akaoni", new[] { Sec(120, 180, 270), Sec(190, 285, 405), Sec(265, 385, 540) } },
        { "daishogun", new[] { Sec(150, 210, 300), Sec(240, 330, 450), Sec(330, 450, 600) } },
        { "yousai", new[] { Sec(300, 420, 600), Sec(480, 660, 900), Sec(660, 900, 1200) } },
        { "hiryu", new[] { Sec(150, 210, 300), Sec(240, 330, 450), Sec(330, 450, 600) } },
    };
    static readonly RaidRankLimits DefaultTimeLimits = Sec(120, 180, 270);

    // 棋士戦：難易度（NORMAL・HARD・EX-HARD）ごとのターン数
    static readonly RaidRankLimits[] TurnLimits =
    {
        new RaidRankLimits(15, 25, 40),
        new RaidRankLimits(20, 30, 45),
        new RaidRankLimits(25, 35, 50),
    };

    public static bool UsesTurns(string bossId)
    {
        BossDef def = BossDefs.ById(bossId);
        return def != null && def.IsShogiBoss;
    }

    public static RaidRankLimits LimitsOf(string bossId, int level)
    {
        if (UsesTurns(bossId)) return TurnLimits[KishiLevels.Clamp(level)];
        return bossId != null && TimeLimits.TryGetValue(bossId, out RaidRankLimits[] l) ? l[Math.Max(0, Math.Min(l.Length - 1, level))] : DefaultTimeLimits;
    }

    // 討伐できたときのランク（失敗は D。ここでは C より下にならない）
    public static RaidRank RankOf(string bossId, int level, int score)
    {
        RaidRankLimits l = LimitsOf(bossId, level);
        return score <= l.S ? RaidRank.S : score <= l.A ? RaidRank.A : score <= l.B ? RaidRank.B : RaidRank.C;
    }

    // ゲージの伸び（0〜1）。C・B・A・S が左から 1/4 ずつで、区切りの点線をちょうど越えたところが次のランク。
    // C の左端は B の区切りの 2 倍、S の右端は S の区切りの半分。討伐できれば、どんなに遅くても少しは伸ばす
    public static float GaugeOf(string bossId, int level, int score)
    {
        const float Min = 0.03f;
        RaidRankLimits l = LimitsOf(bossId, level);
        if (score <= l.S) return Between(score, l.S, l.S * 0.5f, 0.75f);
        if (score <= l.A) return Between(score, l.A, l.S, 0.5f);
        if (score <= l.B) return Between(score, l.B, l.A, 0.25f);
        return Math.Max(Min, Between(score, l.B * 2f, l.B, 0f));
    }

    // 区間（slow → fast）の中の位置を、from から 1/4 の幅に直す
    static float Between(float score, float slow, float fast, float from)
    {
        float t = slow > fast ? (slow - score) / (slow - fast) : 0f;
        return from + 0.25f * Math.Min(1f, Math.Max(0f, t));
    }

    // ------------------------------------------------------------
    //  ランキング
    // ------------------------------------------------------------

    public static string DayOf(DateTime t) => t.ToString(DayFormat, CultureInfo.InvariantCulture);

    // bossId・level の、day（DayOf）の日の記録を、よい順に並べた新しいリスト
    public static List<RaidScoreEntry> Ranking(IEnumerable<RaidScoreEntry> all, string bossId, int level, string day)
    {
        List<RaidScoreEntry> list = new List<RaidScoreEntry>();
        foreach (RaidScoreEntry e in all)
        {
            if (e == null || e.bossId != bossId || e.level != level || e.at == null || !e.at.StartsWith(day, StringComparison.Ordinal)) continue;
            list.Insert(InsertIndex(list, e), e);
        }
        return list;
    }

    // よい順に並んだ list に e を入れる位置（0 が 1 位）。同じ記録なら、先に出した人が上
    public static int InsertIndex(IList<RaidScoreEntry> list, RaidScoreEntry e)
    {
        int i = 0;
        while (i < list.Count && Compare(list[i], e) <= 0) i++;
        return i;
    }

    static int Compare(RaidScoreEntry a, RaidScoreEntry b)
    {
        int c = a.Score.CompareTo(b.Score);
        return c != 0 ? c : a.timeMs.CompareTo(b.timeMs);
    }

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    // m:ss.s（0.1 秒より下は切り捨て。59.96 秒が「0:60.0」にならないように、整数で計算する）
    public static string TimeLabel(int ms)
    {
        int tenths = Math.Max(0, ms) / 100;
        return $"{tenths / 600}:{tenths / 10 % 60:00}.{tenths % 10}";
    }

    // m:ss（ランクの区切り・参考の時間）
    public static string ShortTimeLabel(int ms)
    {
        int sec = Math.Max(0, ms) / 1000;
        return $"{sec / 60}:{sec % 60:00}";
    }

    public static string ScoreLabel(string bossId, int score) => UsesTurns(bossId) ? $"{score} ターン" : TimeLabel(score);

    // ゲージの点線の下に出す文
    public static string LimitLabel(string bossId, int limit) => UsesTurns(bossId) ? $"{limit} ターン以内" : $"{ShortTimeLabel(limit)} 以内";

    // 記録した時刻（HH:mm）
    public static string ClockLabel(RaidScoreEntry e) => e.at != null && e.at.Length >= 16 ? e.at.Substring(11, 5) : "";

    // 「Aランクまで あと …」（S なら null）
    public static string NextRankLabel(string bossId, int level, int score)
    {
        RaidRankLimits l = LimitsOf(bossId, level);
        RaidRank rank = RankOf(bossId, level, score);
        if (rank == RaidRank.S) return null;
        int limit = rank == RaidRank.A ? l.S : rank == RaidRank.B ? l.A : l.B;
        int gap = score - limit;
        return $"{rank + 1}ランクまで あと {(UsesTurns(bossId) ? $"{gap} ターン" : GapLabel(gap))}";
    }

    // 縮める必要のある秒数（切り上げ。「あと 0.0 秒」にならないように）
    static string GapLabel(int ms)
    {
        int tenths = (ms + 99) / 100;
        return tenths < 600 ? $"{tenths / 10}.{tenths % 10} 秒" : TimeLabel(tenths * 100);
    }

    // ------------------------------------------------------------
    //  JSON
    // ------------------------------------------------------------

    public static string ToJson(RaidScoreFile file) => JsonUtility.ToJson(file, true);

    // 読めなければ null
    public static RaidScoreFile FromJson(string json)
    {
        try
        {
            RaidScoreFile f = string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<RaidScoreFile>(json);
            return f != null && f.entries != null ? f : null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

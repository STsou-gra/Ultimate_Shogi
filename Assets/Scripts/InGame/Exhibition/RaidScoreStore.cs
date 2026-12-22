using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

// 討伐任務の記録の保存（決まりは Match/RaidScore.cs）。
//  ・この PC の Application.persistentDataPath/RaidScores.json に 1 つのファイルで残す（ゲームを起動し直しても消えない）。
//    記録を消したいとき（展示の前のテストの記録など）は、ゲームを閉じてからこのファイルを消す
//  ・書いている途中で落ちても前の記録が残るように、別のファイルに書いてから入れ替える
//  ・読めないファイルは RaidScores.broken.json に移して、空から始める（展示の進行は止めない）
public static class RaidScoreStore
{
    static RaidScoreFile file;

    public static string FilePath => Path.Combine(Application.persistentDataPath, "RaidScores.json");

    static RaidScoreFile Data => file ?? (file = Load());

    // bossId・level の、今日の記録（よい順）
    public static List<RaidScoreEntry> Today(string bossId, int level)
    {
        return RaidScores.Ranking(Data.entries, bossId, level, RaidScores.DayOf(DateTime.Now));
    }

    // 記録を足して保存する（日時はここで入れる）
    public static void Add(RaidScoreEntry entry)
    {
        entry.at = DateTime.Now.ToString(RaidScores.AtFormat, CultureInfo.InvariantCulture);
        Data.entries.Add(entry);
        Save();
    }

    static RaidScoreFile Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new RaidScoreFile();
            RaidScoreFile f = RaidScores.FromJson(File.ReadAllText(FilePath));
            if (f != null) return f;
            string broken = Path.ChangeExtension(FilePath, ".broken.json");
            File.Copy(FilePath, broken, true);
            Debug.LogWarning($"[記録] 討伐任務の記録を読めないので、空から始めます（元のファイル：{broken}）");
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            Debug.LogWarning($"[記録] 討伐任務の記録を読めません：{e.Message}");
        }
        return new RaidScoreFile();
    }

    static void Save()
    {
        try
        {
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, RaidScores.ToJson(Data));
            if (File.Exists(FilePath)) File.Delete(FilePath);
            File.Move(temp, FilePath);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            // 保存できなくても、起動している間のランキングには残る
            Debug.LogWarning($"[記録] 討伐任務の記録を保存できません：{e.Message}");
        }
    }

    // ドメインの再読み込みなしで再生したとき（エディター）も、ファイルから読み直す
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache()
    {
        file = null;
    }
}

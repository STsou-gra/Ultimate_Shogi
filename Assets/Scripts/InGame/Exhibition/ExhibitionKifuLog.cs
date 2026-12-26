using System;
using System.Globalization;
using System.IO;
using UnityEngine;

// 展示の「討伐任務だけ」（ExhibitionConfig.RaidOnly）で、来場者の対局の棋譜を裏で残す（あとで不具合を調べる・対局を見返すため）。
//  ・対局のシーンを離れるときに 1 回だけ書く（GameSystem.Kifu.cs の OnDestroyKifu）。勝ち・負けのほか、途中でタイトルへ戻った対局も残る。
//    ゲームが固まった・強制終了した対局は残らない
//  ・この PC の Application.persistentDataPath/Kifu に、1 対局 1 ファイルで残す（ランキングの RaidScores.json とは別）。
//    ファイル名は「始めた時刻（この PC の時刻）_ボス-難易度_結果」。例：20261226-101500_akaoni-NORMAL_win.json
//  ・画面には何も出さない。書けなくても、展示の進行は止めない（ログに残すだけ）
//  ・残さないもの：チュートリアル・棋譜の再生・局面を読み込んだ対局・1 手も行動していない対局
public static class ExhibitionKifuLog
{
    public static string Folder => Path.Combine(Application.persistentDataPath, "Kifu");

    // boss：ボスと難易度（ファイル名に使う）、result：win・lose・quit
    public static void Save(KifuFile kifu, string boss, string result)
    {
        if (kifu == null || kifu.Count == 0) return;
        try
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, $"{StartedAt(kifu)}_{boss}_{result}.json");
            // 書いている途中で落ちても、壊れた .json が残らないように、別のファイルに書いてから名前を変える
            string temp = path + ".tmp";
            File.WriteAllText(temp, kifu.ToJson(), new System.Text.UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
            Debug.Log($"[Kifu] 展示の棋譜を残した：{path}");
        }
        catch (Exception e) // シーンを離れる後片付けの途中なので、どんな理由でも止めない
        {
            Debug.LogWarning($"[Kifu] 展示の棋譜を残せません：{e.Message}");
        }
    }

    // 対局を始めた時刻（createdAt は UTC なので、この PC の時刻に直す）
    static string StartedAt(KifuFile kifu)
    {
        DateTime t;
        if (!DateTime.TryParse(kifu.createdAt, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) t = DateTime.UtcNow;
        return t.ToLocalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
    }
}

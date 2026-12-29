using System.Collections.Generic;
using UnityEngine;

// チュートリアルの組み立て：章（TutorialChapter）＝ 場面（TutorialScene）の並び。場面 ＝ 説明ページ → 局面 → 課題（TutorialStep）の並び。
// 中身は TutorialLessons、進めるのは TutorialDirector

// 説明 1 ページ。本文は開くときに作る（キーの名前が、キーボードとパッドで変わるので）
public class TutorialPage
{
    public readonly string Title;
    public readonly System.Func<string> Body;

    public TutorialPage(string title, System.Func<string> body)
    {
        Title = title;
        Body = body;
    }

    public TutorialPage(string title, string body) : this(title, () => body) { }
}

// 課題 1 つ
public class TutorialStep
{
    public System.Func<string> Text;                       // 課題パネルの文（くわしい手順）
    public System.Func<string> Guide;                      // 駒のそばの吹き出しの文：次にすること 1 つだけ（null なら Text の最初の段落。空なら出さない）
    public bool GuideAsGoal;                               // 始めの大きな表示にも Guide を使う（Text の最初の段落が、説明だけのとき）
    public System.Func<bool> Done;                         // 達成したか（毎フレーム見る）
    public string DoneText = "できた！";                   // 達成したときの文

    public System.Func<MatchAction, bool> Allow;           // 許す行動（移動・打つ・必殺技・狙撃。null なら、どれも許さない）
    public string[] Magic = new string[0];                 // 使ってよい魔法の Id（ほかの魔法はボタンが押せない）
    public bool MagicSelectOnly;                           // 魔法を選ぶ・取り消すだけの課題（発動はさせない）
    public PieceType[] Forge = new PieceType[0];           // 錬成してよい駒
    public string Hint = "";                               // 違う行動をしたときの案内（空なら決まった文）

    public Vector2Int[] Cells = new Vector2Int[0];         // 枠を付ける盤のマス
    public System.Func<RectTransform> Ui;                  // 枠で囲むボタン

    public System.Action Begin;                            // 始まったとき
    public System.Func<GameSystem, MatchAction> Enemy;     // 本将棋型：相手の手番に指す手（null ならパス）
    public bool Repeats;                                   // 何手もかけてよい課題か。false なら、1 手で達成しなければ局面を作り直す
    public float MissAfter = 2.5f;                         // 行動してから、これだけたっても達成していなければ「もう一度」（秒）
    public System.Func<string> Failed;                     // 失敗したときの文を返すと、局面を作り直してやり直す（null・空なら続ける）
    public bool BossActs;                                  // 討伐任務：ボスと手下を動かす課題か
    public bool RealAllies;                                // 合戦将棋型：味方の駒を本番と同じ CPU に任せる課題か（false なら台本）
    public bool WaitsTurn = true;                          // 達成したあと、自分の番に戻ってから次へ進むか（選ぶだけの課題は false）

    public string GuideText() => Guide != null ? Guide() : GoalText();

    // 課題の始めに、画面中央に大きく出す文：Text の最初の段落（手順の ① や、小さい字の補足は除く）
    public string GoalText()
    {
        if (GuideAsGoal && Guide != null) return Guide();
        string text = Text();
        int end = text.Length;
        foreach (string mark in new[] { "\n\n", "\n①", "\n<size" })
        {
            int at = text.IndexOf(mark, System.StringComparison.Ordinal);
            if (at >= 0 && at < end) end = at;
        }
        return text.Substring(0, end);
    }
}

// 場面
public class TutorialScene
{
    public List<TutorialPage> Pages = new List<TutorialPage>();
    public System.Func<TutorialBoard> Board;               // null なら、盤はそのまま
    public List<TutorialStep> Steps = new List<TutorialStep>();
}

// 章（章の選択の 1 行）
public class TutorialChapter
{
    public string Title;
    public string Summary;                                 // 章の選択で出す説明
    public List<TutorialScene> Scenes = new List<TutorialScene>();
}

using System.Collections;
using UnityEngine;
using TMPro;
using DG.Tweening;

// 通常対局（2人で対戦・CPU と対戦）の結果画面。討伐任務の結果画面（RaidResultView）と同じ見た目で、勝ち負け・手数・対局時間を出す
public class VersusResultView : ResultView
{
    static readonly Color SenteColor = RuntimeUi.Hex(0x4f95ff), GoteColor = RuntimeUi.Hex(0xff5a6e);

    CanvasGroup resultGroup, statGroup;

    // kifu：終わった対局の棋譜（手数・時間を出す。なければ null）。labels：ボタンの文字（左から）
    public static VersusResultView Open(KifuFile kifu, params string[] labels)
    {
        VersusResultView v = Create<VersusResultView>("VersusResultCanvas");
        v.Build(kifu);
        v.BuildButtons(labels);
        return v;
    }

    void Start()
    {
        StartCoroutine(Play());
    }

    IEnumerator Play()
    {
        yield return new WaitForSecondsRealtime(0.25f);
        yield return PopIn(resultGroup, 0.4f);
        content.DOShakeAnchorPos(0.35f, 16f, 28, 90f, false, true).SetUpdate(true).SetLink(content.gameObject);
        yield return new WaitForSecondsRealtime(0.4f);
        content.anchoredPosition = Vector2.zero;
        yield return PopIn(statGroup, 0.3f);
        yield return new WaitForSecondsRealtime(0.2f);
        yield return ShowButtons();
    }

    void Build(KifuFile kifu)
    {
        PlayerType? winner = GameResult.IsDraw ? null : GameResult.Winner;
        bool lost = winner.HasValue && MatchSetup.IsCpu(winner.Value);
        bool won = winner.HasValue && !lost;
        BattleRuleset ruleset = kifu != null && kifu.config != null && kifu.config.Ruleset != null ? kifu.config.Ruleset : MatchSetup.Ruleset;

        BuildBand(won ? RuntimeUi.ArcadeYellow : RuntimeUi.Hex(0x3a3a46));
        Color ink = won ? Color.black : Color.white;
        At(Label("Title", won ? "対局終了！" : "対局終了", 76f, ink, TextAlignmentOptions.Left, display).rectTransform, Left, 56f, 1000f, 86f);
        At(Label("Sub", $"通常対局　{ruleset.Name}　　☗ {NameOf(PlayerType.Player1)}　対　☖ {NameOf(PlayerType.Player2)}", 30f, ink, TextAlignmentOptions.Left, font).rectTransform, Left, 142f, 1000f, 44f);

        // 勝ち負け
        string head = GameResult.IsDraw ? "引き分け" : !winner.HasValue ? "結果なし"
            : MatchSetup.IsVsCpu ? (won ? "あなたの勝ち！" : "あなたの負け…")
            : winner == PlayerType.Player1 ? "☗ 先手の勝ち！" : "☖ 後手の勝ち！";
        Color color = !winner.HasValue || lost ? RuntimeUi.Hex(0xc3c3cf) : winner == PlayerType.Player1 ? SenteColor : GoteColor;
        resultGroup = Group("Result", Left, 300f, 1500f, 240f);
        TextMeshProUGUI t = RuntimeUi.CreateText("Text", resultGroup.transform, head, 170f, color, TextAlignmentOptions.Left, display);
        t.fontStyle = FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        RuntimeUi.Stretch(t.rectTransform, Vector2.zero, Vector2.zero);

        // 手数・対局時間（時間は合戦将棋型だけ。本将棋型は記録していない）
        statGroup = Group("Stats", Left, 600f, LeftWidth, 220f);
        if (kifu == null) return;
        AddStat(0f, ruleset.Realtime ? "行動の数" : "手数", ruleset.Realtime ? kifu.Count.ToString() : $"{kifu.Count}<size=45%> 手</size>");
        if (kifu.endTick >= 0) AddStat(580f, "対局時間", RaidScores.TimeLabel(kifu.endTick * MatchConfig.TickMs));
    }

    void AddStat(float x, string head, string value)
    {
        TextMeshProUGUI h = RuntimeUi.CreateText("Head", statGroup.transform, head, 32f, Color.white, TextAlignmentOptions.Left, font);
        RuntimeUi.Place(h.rectTransform, new Vector2(0f, 1f), new Vector2(x, 0f), new Vector2(560f, 44f));
        TextMeshProUGUI v = RuntimeUi.CreateText("Value", statGroup.transform, value, 110f, Color.white, TextAlignmentOptions.Left, display);
        v.fontStyle = FontStyles.Normal;
        v.textWrappingMode = TextWrappingModes.NoWrap;
        RuntimeUi.Place(v.rectTransform, new Vector2(0f, 1f), new Vector2(x, 48f), new Vector2(560f, 140f));
    }

    static string NameOf(PlayerType side)
    {
        if (!MatchSetup.IsVsCpu) return side == PlayerType.Player1 ? "先手" : "後手";
        if (!MatchSetup.IsCpu(side)) return "あなた";
        return MatchSetup.CpuOpponent != null ? MatchSetup.CpuOpponent.displayName : $"CPU {CpuLevels.Label(MatchSetup.CpuLevel)}";
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 自由練習の設定の画面。TutorialDirector の続き（partial）。
// 相手・難易度・盤（フィールド）・HP・動きを ← → で選び、駒の配置は PracticePlacementView で変える。
// 「この設定で始める」を押すまで、練習には反映しない
public partial class TutorialDirector
{
    private const int PlacementRow = 7;
    private PracticeConfig draft;       // 変えている途中の設定
    private bool setupDone;             // 設定の画面を閉じたか
    private bool setupAccepted;         // 「この設定で始める」で閉じたか
    private PracticePlacementView placement;

    // 自由練習に入る前：設定を選ぶ。やめたら setupAccepted = false
    IEnumerator ChooseSetup()
    {
        OpenSetup();
        while (!setupDone) yield return null;
    }

    // 練習の途中から（課題パネルのボタン・メニュー）
    void OpenSetupInPractice()
    {
        if (!practicing || holding || view.IsModalOpen || PracticePlacementView.IsOpen) return;
        OpenSetup();
    }

    void OpenSetup()
    {
        draft = PracticeSetup.Current.Clone();
        setupDone = false;
        setupAccepted = false;
        ShowSetupMenu(0);
    }

    void CloseSetup(bool accept)
    {
        view.CloseMenu();
        setupDone = true;
        setupAccepted = accept;
        if (accept && practicing) command = Command.Setup;
    }

    void ShowSetupMenu(int focus)
    {
        List<TutorialView.MenuItem> items = new List<TutorialView.MenuItem>();
        // ← → で変える行。決定・クリックでも次へ進む
        void Row(System.Action<int> step)
        {
            void Change(int dir)
            {
                step(dir);
                RefreshSetupLabels(items);
            }
            items.Add(new TutorialView.MenuItem { Step = Change, Choose = () => Change(1) });
        }
        items.Add(new TutorialView.MenuItem { Choose = () => CloseSetup(true) });
        Row(draft.StepFoe);
        Row(draft.StepLevel);
        Row(draft.StepField);
        Row(dir => { if (draft.HasBoss) draft.BossHp = (PracticeBossHp)(((int)draft.BossHp + dir + 3) % 3); });
        Row(dir => { if (draft.IsRaid) draft.KingEndless = !draft.KingEndless; });
        Row(dir => { if (draft.Foe != PracticeFoe.HonshogiNone) draft.FoeMoves = !draft.FoeMoves; });
        items.Add(new TutorialView.MenuItem { Choose = OpenPlacement });
        items.Add(new TutorialView.MenuItem
        {
            Choose = () =>
            {
                draft = PracticeSetup.Default();
                ShowSetupMenu(0);
            },
        });
        SetSetupLabels(items);
        view.OpenMenu("練習の設定", items, focus, SetupNote, () => CloseSetup(false));
    }

    void RefreshSetupLabels(List<TutorialView.MenuItem> items)
    {
        SetSetupLabels(items);
        view.RefreshMenu();
    }

    void SetSetupLabels(List<TutorialView.MenuItem> items)
    {
        string Value(string name, string value) => value == null ? $"{name}　－" : $"{name}　◀ {value} ▶";
        items[0].Label = "この設定で始める";
        items[1].Label = Value("相手", draft.FoeName);
        items[2].Label = Value("難易度", draft.HasLevel ? draft.LevelName : null);
        items[3].Label = Value("フィールド", draft.FieldName);
        items[4].Label = Value("ボスの HP", !draft.HasBoss ? null : BossHpName(draft));
        items[5].Label = Value("あなたの王将の HP", !draft.IsRaid ? null : draft.KingEndless ? "無限（倒れない）" : "本番と同じ");
        items[6].Label = Value("相手の動き", draft.Foe == PracticeFoe.HonshogiNone ? null : draft.FoeMoves ? "動く" : "動かない");
        items[PlacementRow].Label = $"駒の配置を変える（今は「{(draft.Placement != null ? "自分で決めた配置" : "最初の配置")}」）";
        items[8].Label = "設定を最初に戻す";
    }

    static string BossHpName(PracticeConfig c)
    {
        switch (c.BossHp)
        {
            case PracticeBossHp.Real: return $"本番と同じ（{c.Boss.Hp}）";
            case PracticeBossHp.Endless: return "無限（トレーニング）";
            default: return $"練習用（{PracticeConfig.PracticeHp}）";
        }
    }

    string SetupNote(int row)
    {
        switch (row)
        {
            case 0:
                return $"{draft.FoeName}{(draft.HasLevel ? $"　{draft.LevelName}" : "")}\n{draft.FieldName}";
            case 1:
                return (draft.HasNobody ? "だれにもじゃまされずに、魔法や錬成を試せます。動かない駒を、的として置くこともできます。"
                    : draft.HasBoss ? "討伐任務のボスです。本番と同じ攻撃をしてきます。"
                    : draft.Foe == PracticeFoe.Kishi ? "本将棋型のボスです。ふつうの将棋を指してきます。"
                    : "ふつうの将棋の駒 20 枚です。王将を倒すと、すべて湧き直します。") + "\n<size=85%>相手を変えると、フィールドと配置は、その相手の最初の形になります。</size>";
            case 2:
                return !draft.HasLevel ? "相手がいないので、選べません。" : draft.HasBoss || draft.Foe == PracticeFoe.Kishi
                    ? "難しいほど、攻撃の間隔が短くなるなど、手ごわくなります。" : CpuLevels.Note(draft.Level);
            case 3:
                return draft.FieldNote + "\n<size=85%>フィールドを変えると、駒の配置は最初の形に戻ります。</size>";
            case 4:
                return !draft.HasBoss ? "盤上にボスがいるときだけ選べます。" : draft.BossHp == PracticeBossHp.Endless
                    ? "いくら攻撃しても倒れません。与えたダメージの合計が、課題パネルに出ます。"
                    : "HP を 0 にすると倒せます。倒すと、また並べ直します。";
            case 5:
                return !draft.IsRaid ? "討伐任務の盤だけで選べます。" : draft.KingEndless
                    ? "ボスの攻撃を何回受けても倒れません。よける練習に向いています。" : "ボスの攻撃を決まった回数受けると、並べ直しになります。";
            case 6:
                return draft.Foe == PracticeFoe.HonshogiNone ? "相手がいないので、選べません。" : "「動かない」にすると、落ち着いて試せます。練習の途中でも変えられます。";
            case PlacementRow:
                return "自分の駒と相手の駒を、好きなマスに置けます。";
            default:
                return "チュートリアルに入ったときの設定に戻します。";
        }
    }

    void OpenPlacement()
    {
        view.CloseMenu();
        if (placement == null) placement = gameObject.AddComponent<PracticePlacementView>();
        placement.Open(game, draft, pieces =>
        {
            draft.Placement = pieces;
            ShowSetupMenu(PlacementRow);
        }, () => ShowSetupMenu(PlacementRow));
    }
}

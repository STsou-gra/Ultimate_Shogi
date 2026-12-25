using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 自由練習（チュートリアルの最後）。TutorialDirector の続き（partial）。
//  ・始める前に「練習の設定」（TutorialDirector.Setup.cs）で、相手・難易度・フィールド・HP・駒の配置を選ぶ。練習の途中でも変えられる
//  ・エナジー 50・超常魔法は解放済みで始まる。編成の数に関係なく、その戦闘型で使える魔法の全部と、錬成駒の全種類を使える。
//    超常魔法も何度でも使える（TutorialBoard.WithEverything）
//  ・相手がボス・棋士：倒しても倒れても、両軍を並べ直して続ける
//  ・相手が将棋の駒（魔法・錬成は使わない）：王将を倒すと、相手の駒がすべて沸き直す（自分の駒と持ち駒はそのまま。エナジーは 50 に戻る）
//  ・キー（課題パネルのボタン）… 討伐任務の操作の対局は T：並べ直す　Y：練習の設定　U：相手を動かす・止める　I：メニュー、
//    通常対戦の操作の対局は T：並べ直す　N：キーで使う魔法を替える　M：練習の設定　Y：章を選ぶ
public partial class TutorialDirector
{
    private List<string> allMagic;         // 使える魔法の全部（先頭の 5 つは、課題で使った魔法）
    private int keyPage;                   // 通常対戦：キー（1〜5・RT ＋ ボタン）で使う魔法を、5 つずつ何回替えたか
    private PracticeMagicList magicList;   // 通常対戦：全部の魔法の一覧（討伐任務は、いつもの一覧に全部出る）
    private int waves;                     // 倒した王将・ボスの数
    private int damageTotal, damageLast;   // ボスに与えたダメージ（並べ直すまでの合計・最後の 1 回）
    private int kingHitTotal;              // 王将がボスの攻撃を受けた回数（並べ直すまで）

    // 今の対局が、討伐任務の操作（赤鬼王などのボス・棋士・合戦将棋型の「だれもいない」）か
    bool ForRaid => game.IsRaidTutorial;
    PracticeConfig Config => PracticeSetup.Current;

    // resumed：相手を替えて盤を読み直したところ（設定はもう選んである）
    IEnumerator Practice(bool resumed)
    {
        holding = true;
        step = null;
        view.HideTask();
        ClearMarks();
        if (!resumed)
        {
            yield return ChooseSetup();
            if (!setupAccepted) yield break; // 章の選択に戻る
            if (PracticeSetup.Apply(draft)) while (true) yield return null; // 読み直しを待つ
        }
        waves = 0;
        if (allMagic == null) allMagic = TutorialLessons.AllMagic(ForRaid ? TutorialLessons.RaidDeck(game.IsShogiBoss) : TutorialBoard.DefaultDeck, game.Policy.HasTurns, ForRaid);
        keyPage = 0;
        yield return LoadBoard(NewPracticeBoard);
        ShowMagicList(true);
        view.OpenPages($"チュートリアル（{game.Policy.Ruleset.Name}）", new[] { new TutorialPage("自由練習", PracticeText) }, "はじめる ▶");
        while (view.IsPageOpen) yield return null;

        ApplyOpponent();
        practicing = true;
        command = Command.None;
        game.RefreshTutorialButtons();
        game.BossEventRaised += CountDamage;
        ShowPracticeButtons();
        holding = false;
        float textAt = 0f;
        while (command != Command.Chapters)
        {
            if (Time.unscaledTime >= textAt)
            {
                view.ShowTask("自由練習", PracticePanelText(), false);
                textAt = Time.unscaledTime + 0.25f;
            }
            if (command == Command.Setup)
            {
                command = Command.None;
                holding = true;
                if (PracticeSetup.Apply(draft)) while (true) yield return null;
                waves = 0;
                ApplyOpponent();
                yield return Restart(NewPracticeBoard, "新しい設定で並べます", true);
                textAt = 0f;
            }
            else if (command == Command.Retry)
            {
                command = Command.None;
                yield return Restart(NewPracticeBoard, "両軍を並べ直します", true);
                textAt = 0f;
            }
            else if (game.TutorialDefeated.HasValue)
            {
                bool won = game.TutorialDefeated == PlayerType.Player2;
                bool mate = game.TutorialDefeatedByMate;
                if (won) waves++;
                bool again = won && !ForRaid; // 将棋の駒：相手だけ沸き直す
                string text = won
                    ? (mate ? "詰み！" : $"{Config.TargetName}を倒した！") + (again ? "\n相手の駒が、すべて沸き直します" : "\n並べ直して、もう一度")
                    : (mate ? "あなたの王将が詰んだ……" : "あなたの王将が倒れた……") + "\n並べ直して続けよう";
                yield return Restart(again ? NextWaveBoard : (System.Func<TutorialBoard>)NewPracticeBoard, text, won);
                textAt = 0f;
            }
            yield return null;
        }
        practicing = false;
        holding = true;
        game.BossEventRaised -= CountDamage;
        ShowMagicList(false);
        game.UseTutorialScript();
    }

    void ShowPracticeButtons()
    {
        List<TutorialView.PanelButton> buttons = new List<TutorialView.PanelButton> { PanelButton(0, "並べ直す", () => command = Command.Retry, ForRaid ? "" : ViewName) };
        if (ForRaid)
        {
            buttons.Add(PanelButton(1, "練習の設定", OpenSetupInPractice));
            buttons.Add(PanelButton(2, "相手の動き", ToggleFoeMoves));
            buttons.Add(PanelButton(3, "メニュー", OpenRaidMenu, ViewName));
        }
        else
        {
            buttons.Add(PanelButton(1, "キーの魔法", NextKeyMagic, "RT+LB"));
            buttons.Add(PanelButton(2, "練習の設定", OpenSetupInPractice, "RT+" + ViewName));
            buttons.Add(PanelButton(3, "章を選ぶ", () => command = Command.Chapters));
        }
        view.SetPanelButtons(buttons);
    }

    void CountDamage(BossEvent e)
    {
        if (e.Type == BossEventType.Damaged)
        {
            damageLast = e.Amount;
            damageTotal += e.Amount;
        }
        else if (e.Type == BossEventType.KingHit) kingHitTotal++;
    }

    // 通常対戦：左の列を、全部の魔法の一覧に替える（false なら、いつものスキルボタンに戻す）
    void ShowMagicList(bool on)
    {
        if (ForRaid) return;
        if (magicList == null)
        {
            magicList = gameObject.AddComponent<PracticeMagicList>();
            magicList.Bind(game);
        }
        magicList.Show(on);
    }

    IEnumerator Restart(System.Func<TutorialBoard> board, string text, bool good)
    {
        holding = true;
        view.ShowTask("自由練習", good ? Praise(text) : $"<color={TutorialView.Pink}>{text}</color>", good);
        yield return Wait(MissSeconds);
        yield return LoadBoard(board);
        command = Command.None;
        holding = false;
    }

    // ------------------------------------------------------------
    //  局面
    // ------------------------------------------------------------

    TutorialBoard NewPracticeBoard()
    {
        damageTotal = damageLast = kingHitTotal = 0;
        return Config.BuildBoard(game.Board, PracticeDeck);
    }

    // 相手の駒だけを初期配置から並べ直した局面。自分の駒と持ち駒は今のまま
    TutorialBoard NextWaveBoard()
    {
        MatchSnapshot now = game.ExportState();
        TutorialBoard b = Config.EmptyBoard(PracticeDeck);
        foreach (HandCount h in now.Player(PlayerType.Player1).hand) b.Hand[h.piece] = h.count;

        b.Pieces.AddRange(Config.Pieces(game.Board).Where(p => p.owner == (int)PlayerType.Player2));
        // 自分の駒：王将から先に場所を決める。相手の初期配置と重なる駒は、近くの空いたマスへ寄せる
        IEnumerable<PieceSnapshot> mine = now.pieces.Where(p => p.owner == (int)PlayerType.Player1 && !p.held && !p.undead)
            .OrderBy(p => p.type == PieceType.King ? 0 : PieceRules.IsGiant(p.type) ? 1 : 2).ThenBy(p => p.x);
        foreach (PieceSnapshot p in mine)
        {
            // 相手陣に攻め込んでいる王将は、沸いた駒にすぐ取られてしまうので自陣に戻す
            if (p.type == PieceType.King && p.x > 4)
            {
                p.x = 0;
                p.y = 4;
            }
            Vector2Int? at = NearestFree(b, p);
            if (at.HasValue)
            {
                p.x = at.Value.x;
                p.y = at.Value.y;
                p.cooldownUntil = 0;
                b.Pieces.Add(p);
            }
            else if (PieceRules.GoesToHand(p.type)) b.Hand[p.type] = (b.Hand.TryGetValue(p.type, out int n) ? n : 0) + 1;
        }
        if (!b.Pieces.Exists(p => p.owner == (int)PlayerType.Player1 && p.type == PieceType.King))
        {
            // 相打ちで両方の王将がいなくなった
            PieceSnapshot king = new PieceSnapshot { type = PieceType.King, owner = (int)PlayerType.Player1, x = 0, y = 4, initial = true };
            Vector2Int? at = NearestFree(b, king);
            if (!at.HasValue) return NewPracticeBoard();
            king.x = at.Value.x;
            king.y = at.Value.y;
            b.Pieces.Add(king);
        }
        return b;
    }

    // p を置ける、元のマスにいちばん近い空いたマス（同じ近さなら手前の段）。なければ null
    static Vector2Int? NearestFree(TutorialBoard b, PieceSnapshot p)
    {
        int r = PieceRules.IsGiant(p.type) ? GiantRules.Radius : 0;
        Vector2Int? best = null;
        int bestScore = int.MaxValue;
        for (int x = r; x < BoardCells.Size - r; x++)
        {
            for (int y = r; y < BoardCells.Size - r; y++)
            {
                bool free = true;
                for (int dx = -r; dx <= r && free; dx++)
                {
                    for (int dy = -r; dy <= r && free; dy++) free = !b.IsOccupied(x + dx, y + dy);
                }
                int score = (Mathf.Abs(x - p.x) + Mathf.Abs(y - p.y)) * 10 + x;
                if (!free || score >= bestScore) continue;
                bestScore = score;
                best = new Vector2Int(x, y);
            }
        }
        return best;
    }

    // ------------------------------------------------------------
    //  相手の強さ・キーで使う魔法
    // ------------------------------------------------------------

    string MovesLabel => Config.FoeMoves ? "動く" : "動かない";

    void ApplyOpponent()
    {
        bool moves = Config.FoeMoves && Config.Foe != PracticeFoe.HonshogiNone;
        game.UseTutorialCpu(ForRaid ? CpuLevels.Max : Config.Level, moves);
    }

    void ToggleFoeMoves()
    {
        if (view.IsModalOpen || holding) return;
        Config.FoeMoves = !Config.FoeMoves;
        ApplyOpponent();
        view.ShowNote($"相手の動き：{MovesLabel}");
    }

    // 通常対戦：キー（1〜5・RT ＋ ボタン）で使う 5 つの魔法を、次の 5 つに替える（魔法はどれも、左の一覧のクリックでも使える）
    void NextKeyMagic()
    {
        if (ForRaid || view.IsModalOpen || holding) return;
        keyPage = (keyPage + 1) % Mathf.CeilToInt(allMagic.Count / (float)SkillRanks.SlotCount);
        game.SetTutorialDeck(PracticeDeck);
        string keys = game.KeysOf(PlayerType.Player1).SkillLabel(0).Length > 0 && !PadInput.ShowPadLabels ? "1〜5 のキー" : "RT ＋ ボタン";
        view.ShowNote($"{keys}：{string.Join("・", PracticeDeck.Take(SkillRanks.SlotCount).Select(id => TutorialLessons.FindSkill(id).skillName))}");
    }

    // 練習の編成：使える魔法の全部。先頭の 5 つがキーで使える魔法
    List<string> PracticeDeck
    {
        get
        {
            int from = keyPage * SkillRanks.SlotCount;
            return allMagic.Skip(from).Concat(allMagic.Take(from)).ToList();
        }
    }

    // ------------------------------------------------------------
    //  文
    // ------------------------------------------------------------

    static string Em(string text) => $"<color={TutorialView.Accent}>{text}</color>";

    // 章の選択・最後の章のあとに出す、自由練習の説明
    string PracticeSummary => $"エナジー {MatchConfig.EnergyMax} で始めて、全部の魔法スキルと錬成駒を自由に試せます。\n相手（ボス・将棋の駒・だれもいない）・難易度・フィールド・HP・駒の配置を選べます。";

    // 相手と難易度（「大将軍　HARD」）
    string FoeLabel => Config.FoeName + (Config.HasLevel ? "　" + Config.LevelName : "");

    string PracticeText()
    {
        PracticeConfig c = Config;
        string goal = c.HasNobody ? "だれもいない盤です。好きなだけ試せます。"
            : c.HasBoss && c.BossHp == PracticeBossHp.Endless ? $"{c.FoeName}の HP は{Em("無限")}です。与えたダメージの合計が、課題パネルに出ます。"
            : ForRaid ? $"{c.TargetName}を倒すと、また最初から並べ直します。何度でも続きます。"
            : "相手の王将を倒すと、相手の駒がすべて沸き直します。何度でも続きます。";
        string king = c.IsRaid && c.KingEndless ? "・あなたの王将は、ボスの攻撃を何回受けても倒れません。\n" : c.HasNobody ? "" : "・あなたの王将が倒れても、並べ直して続けます。\n";
        string keys = !ForRaid
            ? $"T：並べ直す　／　N：キーで使う魔法を次の 5 つに替える（パッドは RT＋LB）　／　M：練習の設定（パッドは RT＋{ViewName}）　／　Y：章を選び直す"
            : PadInput.ShowPadLabels ? $"{ViewName}：メニュー（並べ直す・練習の設定・相手を止める・{game.LeaveLabel}）"
            : "T：並べ直す　／　Y：練習の設定　／　U：相手を止める・動かす　／　I：メニュー";
        return $"ここからは自由に試せます。勝ち負けの記録は残りません。\n\n" +
               $"相手：{Em(FoeLabel)}\nフィールド：{Em(c.FieldName)}\n\n" +
               $"・{Em($"エナジー {MatchConfig.EnergyMax}")} で始まります。{allMagic.Count} 種類の魔法スキルと {game.ForgeRecipes.Count} 種類の錬成駒が、編成の数に関係なく全部使えます。超常魔法も何度でも使えます。\n" +
               $"・{goal}\n" + king +
               $"・相手やフィールドは、{Em("「練習の設定」")}でいつでも変えられます。\n\n" +
               $"<color={TutorialView.Pink}>練習を助ける操作</color>（課題パネルのボタンでも押せます）\n{keys}";
    }

    string PracticePanelText()
    {
        PracticeConfig c = Config;
        string text = $"相手：{Em(FoeLabel)}{(c.HasNobody || c.FoeMoves ? "" : "（動かない）")}\nフィールド：{Em(c.FieldName)}\n";
        if (c.HasBoss) text += $"与えたダメージ：{Em(damageTotal.ToString())}{(damageLast > 0 ? $"（最後は {damageLast}）" : "")}\n";
        if (c.IsRaid && c.KingEndless) text += $"受けた攻撃：{Em(kingHitTotal.ToString())} 回\n";
        if (!c.HasNobody && !(c.HasBoss && c.BossHp == PracticeBossHp.Endless)) text += $"倒した回数：{Em(waves.ToString())}\n";
        return text + $"<size=85%>終わる：{(ForRaid ? "「メニュー」" : TutorialLessons.PauseKey)} →「{game.LeaveLabel}」</size>";
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

// チュートリアルの進行役。GameSystem.SetupTutorial が付ける。
//  ・章の選択 → 章（説明ページ → 局面 → 課題 …）を順に → 最後まで終えたら自由練習
//  ・課題の始めに、することを画面中央に大きく出し、そのあとは動かしている駒のそばに出す（TutorialGuideView）
//  ・課題の間は、課題で使う行動だけを通す（Allows・CanUseMagic・CanForge）。違う行動は実行せず、案内を出す
//  ・T：やり直す（局面を並べ直す）　N：この課題をとばす　M：章を選ぶ（パッドは View でやり直す）
//  ・討伐任務のチュートリアル（ボス選択から。GameSystem.IsRaidTutorial）：N・M は錬成のキーなので、T・Y・U・I を使う（ReadKeys）。
//    パッドだけでも遊べるように、View（キーボードは I）でメニュー（やり直す・とばす・章を選ぶ・ボス選択に戻る）を開く
//  ・自由練習（TutorialDirector.Practice.cs）：エナジー 50 で始まり、相手の王将を倒すと、相手の駒がすべて沸き直す
// 一時停止（本将棋型）は Time.timeScale = 0 にするので、待ち時間は unscaledDeltaTime で数え、止めている間は進めない
public partial class TutorialDirector : MonoBehaviour
{
    private enum Command { None, Retry, Skip, Chapters, Setup }

    private const float OpponentDelay = 0.7f;   // 本将棋型：相手の手番に、手を指す・パスするまで
    private const float DoneSeconds = 1.3f;     // 「できた！」を見せる時間
    private const float QuickDoneSeconds = 0.45f; // 選ぶだけの課題
    private const float MissSeconds = 1.6f;     // 「もう一度」を見せる時間

    private static TutorialDirector active;

    // 対局の入力・時間を止めているか（説明・メニューを開いている・局面を作り直している間）
    public static bool IsBlockingInput => active != null && (active.holding || active.view.IsModalOpen || PracticePlacementView.IsOpen);

    private GameSystem game;
    private TutorialView view;
    private List<TutorialChapter> chapters;

    private bool holding = true;      // 課題と課題の間
    private bool practicing;          // 自由練習
    private TutorialStep step;        // 今の課題（なければ null）
    private Command command;
    private float opponentWait;

    // 今の課題で、プレイヤーがした行動
    private readonly List<MatchAction> stepActions = new List<MatchAction>();
    private float actedAt;
    private bool rejected;

    private float clock;              // 一時停止・ルール説明の間は進まない時計（秒）

    public void Bind(GameSystem system)
    {
        game = system;
        active = this;
        view = gameObject.AddComponent<TutorialView>();
        view.Bind(system);
    }

    void Start()
    {
        chapters = new TutorialLessons(game, this).Build();
        game.ActionExecuting += OnActionExecuting;
        StartCoroutine(Run());
    }

    void OnDestroy()
    {
        if (active == this) active = null;
        if (game != null) game.ActionExecuting -= OnActionExecuting;
    }

    // ------------------------------------------------------------
    //  課題で許す行動（GameSystem.Tutorial.cs から）
    // ------------------------------------------------------------

    public bool Allows(MatchAction a)
    {
        if (IsBlockingInput) return false;
        if (practicing) return true;
        if (step != null && IsAllowedNow(a)) return true;
        rejected = true;
        view.ShowNote(step == null || string.IsNullOrEmpty(step.Hint) ? "今は、上の課題をやってみよう" : step.Hint);
        return false;
    }

    bool IsAllowedNow(MatchAction a)
    {
        switch (a.type)
        {
            case MatchActionType.Forge: return step.Forge.Contains(a.piece);
            case MatchActionType.Magic: return !step.MagicSelectOnly && step.Magic.Contains(a.skill) && (step.Allow == null || step.Allow(a));
            case MatchActionType.ReleaseTimeStop: return true;
            // 錬成は、作った駒をすぐ置く（錬成と「打つ」が続けて来る）
            case MatchActionType.Drop: return (step.Allow != null && step.Allow(a)) || step.Forge.Contains(a.piece);
            default: return step.Allow != null && step.Allow(a);
        }
    }

    public bool CanUseMagic(string skillId) => practicing || (step != null && step.Magic.Contains(skillId));
    public bool CanForge(PieceType type) => practicing || (step != null && step.Forge.Contains(type));

    void OnActionExecuting(MatchAction a)
    {
        if (a == null || (a.Owner ?? game.ActiveSide) != PlayerType.Player1) return;
        if (game.IsRealtime && !IsHumanAction(a)) return; // 味方の駒の台本の手は、プレイヤーの行動に数えない
        stepActions.Add(a);
        actedAt = clock;
    }

    // 合戦将棋型で、プレイヤーの行動か（王将の移動・魔法・錬成）
    bool IsHumanAction(MatchAction a)
    {
        if (a.type == MatchActionType.Magic || a.type == MatchActionType.Forge) return true;
        if (a.type == MatchActionType.Drop) return true; // 錬成した駒・持ち駒はプレイヤーが置く
        GamePiece p = a.from.IsOnBoard ? game.Board.GetPieceAt(a.from.x, a.from.y) : null;
        return p != null && p.type == PieceType.King;
    }

    // 今の課題で、type の行動をした回数（TutorialLessons の達成の条件に使う）
    public int Did(MatchActionType type) => stepActions.Count(a => a.type == type);

    // 今の課題を始めてからの秒数（一時停止・大きな表示の間は進まない）
    public float StepSeconds => clock - stepStartedAt;
    private float stepStartedAt;

    // ------------------------------------------------------------
    //  全体の流れ
    // ------------------------------------------------------------

    IEnumerator Run()
    {
        while (!game.IsInTurn) yield return null;
        yield return null;
        int focus = 0;
        // 自由練習の相手を替えて、盤を読み直したところ：章の選択をとばして続きから
        if (PracticeSetup.TakeResume())
        {
            focus = chapters.Count;
            yield return Practice(true);
        }
        while (true)
        {
            // 課題は、入口の対局（赤鬼王・棋士など）で行う。自由練習で替えていたら、戻してから
            if (PracticeSetup.ReturnToLessons()) yield break;
            holding = true;
            step = null;
            practicing = false;
            view.HideTask();
            ClearMarks();
            yield return PickChapter(focus);
            focus = picked;

            command = Command.None;
            for (int c = picked; c < chapters.Count && command != Command.Chapters; c++)
            {
                focus = c;
                yield return PlayChapter(c);
            }
            if (command == Command.Chapters) continue;

            if (game.IsRaidTutorial && focus < chapters.Count)
            {
                // 最後の章まで終えた：自由練習か、ボス選択に戻って本番か
                yield return PickNext();
                if (picked < 0) continue;
            }
            focus = chapters.Count;
            yield return Practice(false);
        }
    }

    // 画面の見出しに出す名前
    string LessonName => game.IsRaidTutorial ? $"討伐任務・{game.Policy.Ruleset.Name}" : game.Policy.Ruleset.Name;

    // 討伐任務のチュートリアル：最後の章のあと、次にすることを選ぶ（picked：自由練習なら章の数、章の選び直しなら -1）
    IEnumerator PickNext()
    {
        bool chosen = false;
        view.HideTask();
        view.OpenMenu("つぎはどうする？", new[]
        {
            new TutorialView.MenuItem { Label = "自由練習", Choose = () => { picked = chapters.Count; chosen = true; } },
            new TutorialView.MenuItem { Label = "ボス選択に戻って、本番に挑戦する", Choose = () => game.LeaveTutorial() },
            new TutorialView.MenuItem { Label = "章を選び直す", Choose = () => { picked = -1; chosen = true; } },
        }, 0, i => i == 0 ? PracticeSummary : i == 1 ? "ボスを選ぶ画面に戻ります。腕だめしに行こう！" : "もう一度確かめたいところを選べます。");
        while (!chosen) yield return null;
        view.CloseMenu();
    }

    private int picked;

    IEnumerator PickChapter(int focus)
    {
        picked = -1;
        List<TutorialView.MenuItem> items = new List<TutorialView.MenuItem>();
        for (int i = 0; i < chapters.Count; i++)
        {
            int index = i;
            items.Add(new TutorialView.MenuItem { Label = chapters[i].Title, Choose = () => picked = index });
        }
        items.Add(new TutorialView.MenuItem { Label = "自由練習", Choose = () => picked = chapters.Count });
        items.Add(new TutorialView.MenuItem { Label = $"◀ {game.LeaveLabel}", Choose = () => game.LeaveTutorial() });
        view.OpenMenu($"チュートリアル　{LessonName}", items, focus, i => i < chapters.Count
            ? chapters[i].Summary + (i == 0 ? "\n<color=" + TutorialView.Accent + ">はじめての人は、ここから順に進めよう。</color>" : "\n<size=85%>選んだところから、最後まで続けて進みます。</size>")
            : i == chapters.Count ? PracticeSummary : "チュートリアルを終わります。");
        while (picked < 0) yield return null;
        view.CloseMenu();
    }

    IEnumerator PlayChapter(int c)
    {
        game.UseTutorialScript();
        List<TutorialScene> scenes = chapters[c].Scenes;
        for (int i = 0; i < scenes.Count; i++)
        {
            command = Command.None;
            yield return PlayScene(chapters[c], scenes[i], $"{chapters[c].Title}　（{i + 1}/{scenes.Count}）");
            if (command == Command.Chapters) yield break;
        }
        command = Command.None;
    }

    IEnumerator PlayScene(TutorialChapter chapter, TutorialScene scene, string head)
    {
        holding = true;
        step = null;
        view.HideTask();
        ClearMarks();
        // 説明の後ろに、次に使う盤を先に並べておく
        if (scene.Board != null) yield return LoadBoard(scene.Board);
        if (scene.Pages.Count > 0)
        {
            view.OpenPages($"チュートリアル（{LessonName}）　{chapter.Title}", scene.Pages, scene.Steps.Count > 0 ? "やってみる ▶" : "次へ ▶");
            while (view.IsPageOpen) yield return null;
        }
        if (scene.Steps.Count == 0) yield break;

        ShowLessonButtons();
        int s = 0;
        int introduced = -1; // 中央に大きく出した課題の番号（やり直しでは、もう出さない）
        while (s < scene.Steps.Count)
        {
            command = Command.None;
            // 選ぶだけの課題の続き（holding でない）は、操作の流れを切らないように、はじめから駒のそばに出す
            bool intro = holding && s > introduced;
            introduced = Mathf.Max(introduced, s);
            yield return PlayStep(scene.Steps[s], scene.Steps.Count > 1 ? $"{head}　課題 {s + 1}/{scene.Steps.Count}" : head, intro);
            game.TutorialBossActs = false;
            if (scene.Steps[s].RealAllies) game.UseTutorialScript();
            if (command == Command.Skip || command == Command.Chapters) break;
            if (command == Command.Retry)
            {
                // 局面から並べ直して、場面の最初の課題に戻る
                holding = true;
                step = null;
                ClearMarks();
                if (scene.Board != null) yield return LoadBoard(scene.Board);
                s = scene.Board != null ? 0 : s;
                continue;
            }
            s++;
        }
        holding = true;
        step = null;
        ClearMarks();
        // 選ぶだけの課題で終わったとき：「OK！」が消えてから、次の説明を開く
        while (command == Command.None && view.IsOkPlaying) yield return null;
    }

    // 課題 1 つ。終わったときの command が None なら達成、それ以外はその指示で抜けた
    // intro：始めに、することを画面中央に大きく出す（その間、対局は止まる）
    IEnumerator PlayStep(TutorialStep next, string head, bool intro)
    {
        stepActions.Clear();
        rejected = false;
        opponentWait = 0f;
        view.ClearNote();
        step = next;
        if (next.RealAllies) game.UseTutorialAllies();
        game.TutorialBossActs = next.BossActs;
        next.Begin?.Invoke();
        view.MarkCells(next.Cells);
        view.MarkUi(next.Ui);
        game.RefreshTutorialButtons();
        stepStartedAt = clock;
        if (intro)
        {
            view.ShowTask(head, next.Text(), false, next.GoalText());
            view.PlayIntro();
            while (view.IsIntroPlaying) yield return null;
            stepStartedAt = clock;
        }
        holding = false;
        float textAt = 0f;

        while (true)
        {
            if (Time.unscaledTime >= textAt)
            {
                view.ShowTask(head, next.Text(), false, next.GuideText()); // 操作の段階・キーの名前（キーボード・パッド）が変わっても追いつくように、ときどき書き直す
                textAt = Time.unscaledTime + 0.1f;
            }
            if (command != Command.None) yield break;
            if (next.Done())
            {
                if (next.MagicSelectOnly && rejected && !game.IsSelectingSkillTarget)
                {
                    // 取り消す前に対象を決めてしまった：選び直しから
                    yield return Miss(head, "まだ発動しないで、取り消しを試してみよう。もう一度！");
                    yield break;
                }
                break;
            }
            if (game.TutorialDefeated.HasValue)
            {
                bool mine = game.TutorialDefeated == PlayerType.Player1;
                yield return Miss(head, !mine ? "相手がいなくなったので、並べ直します。"
                    : (game.IsRaid ? "あなたの王将が倒れてしまった！" : "あなたの王将が取られてしまった！") + "　実戦なら負けです。もう一度やってみよう。");
                yield break;
            }
            string failed = next.Failed?.Invoke();
            if (!string.IsNullOrEmpty(failed))
            {
                yield return Miss(head, failed);
                yield break;
            }
            bool acted = stepActions.Exists(a => a.type != MatchActionType.Forge);
            if (acted && !next.Repeats && game.IsTutorialSettled && game.IsTutorialPlayerTurn && clock - actedAt > next.MissAfter)
            {
                yield return Miss(head, "おしい！　もう一度やってみよう。");
                yield break;
            }
            yield return null;
        }

        view.ClearCellMarks();
        view.MarkUi(null);
        view.ClearNote();
        view.PlayOk();
        if (!next.WaitsTurn)
        {
            view.ShowTask(head, Praise(next.DoneText), true, PraiseGuide(next.DoneText));
            yield return new WaitForSecondsRealtime(QuickDoneSeconds); // メニューの章は一時停止・ルール説明の間も次の案内を出すので、止まらない時計で待つ
            yield break;
        }
        holding = true;
        view.ShowTask(head, Praise(next.DoneText), true, PraiseGuide(next.DoneText));
        yield return Wait(DoneSeconds + next.DoneText.Length * 0.03f);
        if (!game.TutorialDefeated.HasValue)
        {
            // 自分の行動の演出と、相手の手番が終わるのを待つ
            for (float t = 0f; t < 8f && !(game.IsTutorialSettled && game.IsTutorialPlayerTurn); t += Time.unscaledDeltaTime) yield return null;
        }
    }

    static string Praise(string text) => $"<size=120%><color={TutorialView.Green}>◎ {text}</color></size>";
    static string PraiseGuide(string text) => $"<color={TutorialView.Green}>{text}</color>";

    IEnumerator Miss(string head, string text)
    {
        holding = true;
        string pink = $"<color={TutorialView.Pink}>{text}</color>";
        view.ShowTask(head, pink, false, pink);
        yield return Wait(MissSeconds);
        command = Command.Retry;
    }

    // 演出が終わるのを待ってから、局面を並べる
    IEnumerator LoadBoard(System.Func<TutorialBoard> board)
    {
        for (float t = 0f; t < 10f; t += Time.unscaledDeltaTime)
        {
            if (game.IsUserPaused) t = 0f; // 一時停止の間は待つ
            else if (game.IsTutorialSettled) break;
            else if (game.TutorialDefeated.HasValue && t > 1.5f) break; // 王将が取られて、手番の処理が途中で終わっている
            yield return null;
        }
        if (!game.LoadTutorialBoard(board()))
        {
            yield return Wait(0.5f);
            game.LoadTutorialBoard(board());
        }
        yield return null;
    }

    IEnumerator Wait(float seconds)
    {
        float until = clock + seconds;
        while (clock < until) yield return null;
    }

    void ClearMarks()
    {
        view.ClearCellMarks();
        view.MarkUi(null);
    }

    // ------------------------------------------------------------
    //  毎フレーム
    // ------------------------------------------------------------

    void LateUpdate()
    {
        wasTimeStopped = game != null && game.IsTimeStopped;
    }

    void Update()
    {
        if (game == null || SceneTransition.IsLeaving) return;
        if (game.IsPausedForTutorial || RulesOverlayView.IsBlockingInput || KifuMenuView.IsBlockingInput) return;
        clock += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        PlayOpponent();
        if (view.IsModalOpen || PracticePlacementView.IsOpen) return;
        ReadKeys();
    }

    // 本将棋型：相手の手番に、課題の手を指す（なければパス）
    void PlayOpponent()
    {
        if (IsBlockingInput && practicing || view.IsModalOpen || !game.CanTutorialOpponentAct)
        {
            opponentWait = 0f;
            return;
        }
        opponentWait += Time.unscaledDeltaTime;
        if (opponentWait < OpponentDelay) return;
        opponentWait = 0f;
        MatchAction a = !practicing && step != null && step.Enemy != null ? step.Enemy(game) : null;
        game.TutorialOpponentPlays(a);
    }

    // 課題パネルのボタンのキー（左上・右上・左下・右下の順）。Z〜/・N・M などは錬成のキーなので、使わないキーにする
    private static readonly Key[] PanelKeys = { Key.T, Key.Y, Key.U, Key.I };

    // 課題パネルのボタン（キーは PanelKeys の順）。pad はパッドのボタンの名前（なければ ""）
    TutorialView.PanelButton PanelButton(int index, string label, System.Action press, string pad = "")
    {
        return new TutorialView.PanelButton { Label = label, Key = PanelKeys[index].ToString(), PadKey = pad, Press = press };
    }

    void ShowLessonButtons()
    {
        List<TutorialView.PanelButton> list = new List<TutorialView.PanelButton>
        {
            PanelButton(0, "やり直す", () => command = Command.Retry),
            PanelButton(1, "とばす", () => command = Command.Skip),
            PanelButton(2, "章を選ぶ", () => command = Command.Chapters),
            PanelButton(3, "メニュー", OpenLessonMenu, ViewName),
        };
        view.SetPanelButtons(list);
    }

    static string ViewName => PadInput.Name(PadInput.Button.View);

    private bool wasTimeStopped; // 前のフレームの終わりに、停止世界の最中だったか

    void ReadKeys()
    {
        if (!practicing && (holding || step == null)) return;
        // 停止世界の間の View は「解除」。解除したその 1 回で、メニューを開いたり課題をやり直したりもしない
        bool padView = !game.IsTimeStopped && !wasTimeStopped && PadInput.Pressed(PadInput.Button.View);
        Keyboard k = Keyboard.current;
        int key = k == null ? -1 : System.Array.FindIndex(PanelKeys, x => k[x].wasPressedThisFrame);
        if (padView) key = 3;
        if (key == 0) command = Command.Retry;
        else if (key == 3) OpenLessonMenu();
        else if (practicing)
        {
            if (key == 1) OpenSetupInPractice();
            else if (key == 2) ToggleFoeMoves();
        }
        else if (key == 1) command = Command.Skip;
        else if (key == 2) command = Command.Chapters;
    }

    // 討伐任務のチュートリアルのメニュー（パッドの View・キーボードの I・課題パネルのボタン）。開いている間、対局は止まる
    void OpenLessonMenu()
    {
        if (view.IsModalOpen || holding) return;
        List<TutorialView.MenuItem> items = new List<TutorialView.MenuItem>();
        void Add(string label, System.Action choose) => items.Add(new TutorialView.MenuItem
        {
            Label = label,
            Choose = () =>
            {
                view.CloseMenu();
                choose?.Invoke();
            },
        });
        Add("続ける", null);
        Add(practicing ? "並べ直す（エナジーも戻る）" : "この課題をやり直す", () => command = Command.Retry);
        if (practicing)
        {
            Add("練習の設定（相手・フィールド・HP・配置）", OpenSetupInPractice);
            Add($"相手の動き：今は「{MovesLabel}」", ToggleFoeMoves);
        }
        else Add("この課題をとばす", () => command = Command.Skip);
        Add("章を選び直す", () => command = Command.Chapters);
        Add($"◀ {game.LeaveLabel}", () => game.LeaveTutorial());
        view.OpenMenu(practicing ? "自由練習のメニュー" : "チュートリアルのメニュー", items, 0, i =>
            i == items.Count - 1 ? "チュートリアルを終わります。" : "", view.CloseMenu);
    }
}

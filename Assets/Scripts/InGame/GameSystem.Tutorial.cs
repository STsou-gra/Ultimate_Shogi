using System.Collections.Generic;
using UnityEngine;

// チュートリアル（モード選択の「チュートリアル」）。GameSystem の続き（partial）。
//
//  ・進行（説明 → 局面 → 課題 → 次へ・自由練習）は Tutorial/TutorialDirector、内容は TutorialLessons、画面は TutorialView。
//    ここは、対局の側に必要なこと（局面を並べる・課題と違う行動を止める・勝敗で終わらせない・相手の席）だけを持つ
//  ・対局のルールと操作は本番と同じもの（同じ Dispatch・同じ UI）を使う。違いは GameModes.Tutorial の
//    「勝敗で対局を終えない・千日手なし・敵陣への打ち込みの禁止なし」だけ
//  ・相手（後手）の席：課題の間は動かない（本将棋型は手番をパスする）。課題が台本の手を決めているときだけ、それを指す。
//    自由練習では CPU（魔法・錬成は使わない）が指す
//  ・合戦将棋型の味方の駒：課題の間は台本の手だけ。自由練習では本番と同じ味方の CPU
//  ・討伐任務のチュートリアル（ボス選択の「チュートリアル」。IsRaidTutorial）：討伐任務・棋士戦と同じ準備（SetupRaid・SetupShogiBoss）で始めるので、
//    画面も操作も本番と同じ。ボスと手下は、動く課題・自由練習の間だけ動く（TutorialBossActs）
public partial class GameSystem
{
    // チュートリアルか（対局の始めに決まる。棋譜の再生では false）
    public bool IsTutorial => match != null && match.Mode.Tutorial;

    // 討伐任務（赤鬼王・棋士）のチュートリアルか
    public bool IsRaidTutorial => IsTutorial && (IsRaid || IsShogiBoss);

    private TutorialDirector tutorial;

    // 討伐任務のチュートリアル：ボスと手下を動かすか（ボスの攻撃をよける課題・自由練習だけ）
    public bool TutorialBossActs { get; set; }

    // チュートリアルで、ボスが止まっているか（TickBoss・ボスのパネルの表示）
    public bool IsTutorialBossResting => IsTutorial && !TutorialBossActs;

    // 王将が取られた・詰んだプレイヤー（局面を作り直すまで。なければ null）。この間は時間・手番・行動を止める
    public PlayerType? TutorialDefeated { get; private set; }

    // TutorialDefeated が詰みによるものか（false なら王将が取られた）
    public bool TutorialDefeatedByMate { get; private set; }

    // 詰みを判定するか（詰みの課題・自由練習だけ。動き方の課題の途中で詰みにならないように）
    public bool TutorialJudgesMate { get; set; }

    // 自由練習の局面か（TutorialBoard.AllUsable。課題の局面を並べると false に戻る）：
    // 錬成駒は全種類（討伐任務の編成の数に関係なく）、超常魔法は「1 対局に 1 回」の制限なしで使える
    public bool TutorialAllUsable { get; private set; }
    private List<ForgeRecipe> allRaidRecipes;

    // 自由練習の盤（TutorialBoard の同じ名前の項目。課題・本番では、どれも初期値のまま）
    public bool TutorialFoeless { get; private set; }        // 相手がいない
    public bool TutorialBossEndless { get; private set; }    // ボスの HP が無限（TickBoss で満タンに戻す）
    public bool TutorialKingEndless { get; private set; }    // 自分の王将の HP が無限
    public int TutorialFieldFloor { get; private set; }      // 要塞の階層の形（FortressView が奈落を描く）
    public BossDef TutorialStage { get; private set; }       // 床の色を借りる要塞

    // 途中でやめるボタンの文。戻る画面の名前を出す（LeaveMatch の行き先と合わせる）
    public string LeaveLabel => IsTutorial && PracticeSetup.EntryIsRaid ? "ボス選択に戻る"
        : LeavesToTitle ? "タイトルに戻る" : "モード選択に戻る";

    void SetTutorialField(TutorialBoard board)
    {
        TutorialFoeless = board.Foeless;
        TutorialBossEndless = board.BossEndless;
        TutorialKingEndless = board.KingEndless;
        TutorialFieldFloor = board.FieldFloor;
        TutorialStage = board.Stage;
        if ((TutorialFieldFloor > 0 || TutorialStage != null || IsFortress) && FindAnyObjectByType<FortressView>() == null) new GameObject("FortressView").AddComponent<FortressView>();
        if (Boss != null && Boss.skyFrom < BoardCells.Size && FindAnyObjectByType<SkyView>() == null) new GameObject("SkyView").AddComponent<SkyView>();
        if (Raid != null && Raid.moon && FindAnyObjectByType<MoonFortressView>() == null) new GameObject("MoonFortressView").AddComponent<MoonFortressView>();
        if (!IsRaid || bossHost == null) return;
        foreach (PieceSnapshot p in board.Pieces)
        {
            if (PieceRules.IsMinion(p.type)) BossEngine<GamePiece>.PlaceMinion(bossHost, p.type, p.x, p.y);
        }
    }

    // HP 無限：減った分を、次の tick に戻す（行動の処理の途中では戻さない。盤面のシミュレーションとの照合がずれるため）
    void RefillTutorialHp()
    {
        if (TutorialBossEndless && match.Boss.hp < match.Boss.maxHp) match.Boss.hp = match.Boss.maxHp;
        if (TutorialKingEndless && match.Raid.kingHits > 0) match.Raid.kingHits = 0;
    }

    // ImportState から：自由練習なら、討伐任務で錬成できる駒を全種類にする（通常対戦は、もともとレシピ帳の全種類）
    void ApplyTutorialRecipes()
    {
        if (!TutorialAllUsable || raidRecipes == null) return;
        if (allRaidRecipes == null) allRaidRecipes = BuildRaidRecipes(RaidRules.KishiFormation(RaidRules.ForgePickTypes));
        raidRecipes = allRaidRecipes;
    }

    // 後手の席を CPU が指すか（自由練習）。false なら課題の台本
    public bool TutorialCpuEnabled { get; private set; }

    // 自由練習の相手・味方の強さ
    public int TutorialCpuLevel { get; private set; } = CpuLevels.Min;
    int TutorialAllyLevel => Mathf.Max(1, TutorialCpuLevel); // 味方は、相手を弱くしても「ふつう」で動く

    // 本将棋型の CPU を待たせるか（CanCpuAct）
    bool TutorialHoldsCpu => IsTutorial && (!TutorialCpuEnabled || TutorialDefeated.HasValue || TutorialDirector.IsBlockingInput);

    // 合戦将棋型の台本の席（味方の駒・相手の駒）
    private readonly TutorialSeat tutorialAlly = new TutorialSeat();
    private readonly TutorialSeat tutorialEnemy = new TutorialSeat();

    // ------------------------------------------------------------
    //  始まり
    // ------------------------------------------------------------

    // DecideStartMode から：チュートリアルのモード。討伐任務のチュートリアルなら、def にボス・formation に編成（王将 1 枚と錬成駒）
    static GameModeDef DecideTutorialMode(out BossDef def, out RaidFormation formation)
    {
        def = MatchSetup.TutorialBoss;
        formation = def != null ? TutorialLessons.RaidTutorialFormation(def) : null;
        if (def == null) return GameModes.Tutorial;
        return def.IsShogiBoss ? GameModes.TutorialShogiRaidOf(PracticeSetup.KishiLevel) : GameModes.TutorialRaid;
    }

    // GameSystem.Start（SetupCpu）から：後手の席を CPU の席にして、進行役を付ける
    void SetupTutorial()
    {
        if (!IsRaid) // 討伐任務（赤鬼王）の後手の席はボス。CPU はない
        {
            cpuSide = PlayerType.Player2;
            Cpu = gameObject.AddComponent<CpuPlayer>();
            InitTutorialCpu();
        }
        tutorial = gameObject.AddComponent<TutorialDirector>();
        tutorial.Bind(this);
        Debug.Log($"{Policy.Mode.Name}（{Policy.Ruleset.Name}）");
    }

    void InitTutorialCpu()
    {
        Cpu.Init(this, PlayerType.Player2, IsShogiBoss ? CpuLevels.Max : TutorialCpuLevel);
        if (IsShogiBoss) Cpu.UseKishiEngine(shogiBoss, Policy.KishiLevel); // 棋士戦の自由練習：本番と同じ棋士
        else Cpu.ActionFilter = a => a != null && a.type != MatchActionType.Magic && a.type != MatchActionType.Forge; // 「一般の将棋駒」として動く
    }

    // 合戦将棋型：両方の席を台本にする（SetupRealtimeControllers と、課題に戻るときに）
    void AttachTutorialSeats()
    {
        if (!IsRealtime) return;
        tutorialAlly.Clear();
        tutorialEnemy.Clear();
        if (allyBrains[0] != null) allyBrains[0].CancelThinking();
        if (Cpu != null) Cpu.CancelThinking();
        allyCpus[(int)PlayerType.Player1] = tutorialAlly;
        SetSeatController(PlayerType.Player2, tutorialEnemy);
    }

    // 後手の席を課題の台本に戻す
    public void UseTutorialScript()
    {
        TutorialCpuEnabled = false;
        TutorialJudgesMate = false;
        TutorialBossActs = false;
        if (Cpu != null) Cpu.CancelThinking();
        AttachTutorialSeats();
    }

    // 自由練習：後手の席を CPU（Lv level）にする。moves が false なら後手は動かない（味方の CPU は動く）。
    // 討伐任務のチュートリアルでは、後手はボス・棋士（level は使わない）
    public void UseTutorialCpu(int level, bool moves)
    {
        TutorialCpuLevel = CpuLevels.Clamp(level);
        TutorialCpuEnabled = moves;
        TutorialJudgesMate = true;
        TutorialBossActs = IsRaid && moves;
        if (Cpu != null)
        {
            Cpu.CancelThinking();
            InitTutorialCpu();
        }
        if (!IsRealtime) return;
        tutorialEnemy.Clear();
        UseTutorialAllies();
        if (IsRaid) return; // 後手の席はボス（何もしない席のまま。動かすのは TickBoss）
        realtimeCpu = new RealtimeCpuPacer(TutorialCpuLevel, Cpu);
        SetSeatController(PlayerType.Player2, moves ? realtimeCpu : tutorialEnemy);
    }

    // 合戦将棋型：味方の駒を、本番と同じ味方の CPU に任せる（自由練習・討伐任務の仕上げの課題）
    public void UseTutorialAllies()
    {
        if (!IsRealtime) return;
        tutorialAlly.Clear();
        if (allyBrains[0] != null)
        {
            allyBrains[0].CancelThinking();
            if (!IsRaid) allyBrains[0].Init(this, PlayerType.Player1, TutorialAllyLevel);
        }
        allyCpus[(int)PlayerType.Player1] = null;
        AttachAllyCpus();
    }

    // 討伐任務のチュートリアルのメニューの「ボス選択に戻る」
    public void LeaveTutorial()
    {
        if (!IsTutorial || SceneTransition.IsLeaving) return;
        LeaveMatch();
    }

    // 合戦将棋型：delaySec 秒後に、味方の駒／相手の駒に choose の行動をさせる（null を返したら何もしない）
    public void TutorialAllyPlays(float delaySec, System.Func<GameSystem, MatchAction> choose) => tutorialAlly.Schedule(this, delaySec, choose);
    public void TutorialEnemyPlays(float delaySec, System.Func<GameSystem, MatchAction> choose) => tutorialEnemy.Schedule(this, delaySec, choose);

    // ------------------------------------------------------------
    //  本将棋型の相手の手番（課題の間・自由練習で「動かない」のとき。TutorialDirector から）
    // ------------------------------------------------------------

    // 相手の手番で、手を指せる状態か
    public bool CanTutorialOpponentAct => !IsRealtime && IsCpuTurn && !TutorialCpuEnabled && !IsBusy && !isRunningTurnEnd
        && !IsPauseHeld && !TutorialDefeated.HasValue && !RulesOverlayView.IsBlockingInput;

    // 相手の手番を進める：a を指す。a が null・指せない手なら、何もせずに手番を返す（パス）
    public void TutorialOpponentPlays(MatchAction a)
    {
        if (!CanTutorialOpponentAct) return;
        if (a != null && DispatchFromCpu(a)) return;
        NextState();
    }

    // ------------------------------------------------------------
    //  課題と違う行動を止める
    // ------------------------------------------------------------

    // 人の行動 a を実行してよいか（Dispatch から。止めたら進行役が案内を出す）
    bool IsTutorialAllowed(MatchAction a)
    {
        return !IsTutorial || tutorial == null || tutorial.Allows(a);
    }

    // 魔法を今使えない理由（課題で使わない魔法は、ボタンを押せなくする。使えるなら null）
    string TutorialMagicBlock(PlayerType player, SkillDefinition skill)
    {
        if (!IsTutorial || tutorial == null) return null;
        if (player != PlayerType.Player1) return "使えません";
        return tutorial.CanUseMagic(skill.Id) ? null : "今の課題では使いません";
    }

    bool IsTutorialForgeBlocked(PlayerType owner, ForgeRecipe recipe)
    {
        if (!IsTutorial || tutorial == null) return false;
        return owner != PlayerType.Player1 || !tutorial.CanForge(recipe.pieceType);
    }

    // ------------------------------------------------------------
    //  勝敗：対局を終えずに、進行役に知らせる
    // ------------------------------------------------------------

    // loser の王将が取られた（mate なら詰んだ）。いつも true（呼び出し元は、終局と同じくそこで処理をやめる）
    bool EndTutorialBout(PlayerType loser, bool mate)
    {
        if (TutorialDefeated.HasValue) return true;
        TutorialDefeated = loser;
        TutorialDefeatedByMate = mate;
        if (Cpu != null) Cpu.CancelThinking();
        realtimeQueue.Clear();
        Debug.Log($"[チュートリアル] {(loser == PlayerType.Player1 ? "プレイヤー" : "相手")}の王将が{(mate ? "詰んだ" : "取られた")}");
        return true;
    }

    // ------------------------------------------------------------
    //  局面を並べる
    // ------------------------------------------------------------

    // 演出・手番の処理が終わっていて、局面を作り直せるか
    public bool IsTutorialSettled => IsInTurn && !IsBusy && !isRunningTurnEnd && !isResolvingAction && !isShowingUnlock && !IsUserPaused;

    // 一時停止中か（再開した直後のフレームも含む。メニューの決定のキーを、説明の「次へ」として読まないように）
    public bool IsPausedForTutorial => IsPauseHeld;

    // 課題が変わった：使える魔法・錬成のボタンの表示を合わせる
    public void RefreshTutorialButtons() => UpdateActivePlayerSkillUI();

    // 今、プレイヤーが操作できる手番か（合戦将棋型はいつでも）
    public bool IsTutorialPlayerTurn => IsInTurn && (IsRealtime || !IsCpuTurn);

    // 局面を board にする（先手の番から）。演出の途中なら false
    public bool LoadTutorialBoard(TutorialBoard board)
    {
        // 王将が取られて処理が途中で終わったときは、「演出中」の印が残っている（終局なら、そのまま結果画面へ移るため）
        if (TutorialDefeated.HasValue)
        {
            isResolvingAction = false;
            isRunningTurnEnd = false;
        }
        TutorialDefeated = null;
        TutorialDefeatedByMate = false;
        tutorialAlly.Clear();
        tutorialEnemy.Clear();
        if (Cpu != null) Cpu.CancelThinking();
        foreach (IAllyCpuPacer ally in allyCpus) ally?.Reset();
        realtimeCpu?.Reset();

        MatchSnapshot s = ExportState();
        if (s == null) return false;
        board.WriteTo(s);
        bool wasAll = TutorialAllUsable;
        TutorialAllUsable = board.AllUsable;
        if (!ImportState(s, out string reason))
        {
            TutorialAllUsable = wasAll;
            Debug.LogWarning($"[チュートリアル] 局面を並べられません：{reason}");
            return false;
        }
        SetTutorialField(board);
        if (board.Cursor.HasValue && gameCursor != null) gameCursor.SetPosition(board.Cursor.Value.x, board.Cursor.Value.y);
        if (board.CheckUnlock) CheckTranscendentUnlock();
        return true;
    }

    // 自由練習：魔法の編成を ids（枠の順の Id）に替える。選んでいる途中なら、選択をやめてから
    public void SetTutorialDeck(IReadOnlyList<string> ids)
    {
        if (IsSelectingSkillTarget) CancelTargetSelection();
        PlayerOf(PlayerType.Player1).SetSkillDeck(MatchSnapshotIO.BuildDeck(ids, FindSkillById));
        UpdateActivePlayerSkillUI();
    }

    // プレイヤー（持ち駒・エナジー）
    public Player TutorialPlayer => PlayerOf(PlayerType.Player1);

    // 盤上の owner の駒（巨人は 1 回だけ）
    public List<GamePiece> TutorialPieces(PlayerType owner)
    {
        List<GamePiece> res = new List<GamePiece>();
        if (gameBoard == null) return res;
        foreach (GamePiece p in gameBoard.GetBoardData())
        {
            if (p != null && p.player == owner && !res.Contains(p)) res.Add(p);
        }
        return res;
    }

    // owner の王将が王手されているか
    public bool IsTutorialKingInCheck(PlayerType owner) => CheckRules.IsInCheck(gameBoard, owner);
}

// 合戦将棋型の台本の席：決めた時刻（tick）になったら、決めた行動を 1 つ出す。時刻でなければ何もしない。
// まだ実行できない行動（連打の間隔の途中など）は、少し待って何度か出し直す
public class TutorialSeat : IAllyCpuPacer
{
    private const int RetryTicks = 6;
    private const int MaxRetries = 20;

    private class Entry
    {
        public int At;
        public int Retries;
        public System.Func<GameSystem, MatchAction> Choose;
    }

    private readonly List<Entry> entries = new List<Entry>();
    private Entry last;

    public void Clear()
    {
        entries.Clear();
        last = null;
    }

    public void Schedule(GameSystem system, float delaySec, System.Func<GameSystem, MatchAction> choose)
    {
        MatchClock clock = system.Match != null ? system.Match.Clock : null;
        if (clock == null || choose == null) return;
        entries.Add(new Entry { At = clock.Tick + MatchPolicy.SecToTicks(delaySec), Choose = choose });
    }

    public IEnumerable<MatchAction> RealtimeActions(GameSystem system, PlayerType seat)
    {
        List<MatchAction> res = new List<MatchAction>();
        int now = system.Match.Clock.Tick;
        for (int i = 0; i < entries.Count; i++)
        {
            Entry e = entries[i];
            if (now < e.At) continue;
            entries.RemoveAt(i);
            MatchAction a = e.Choose(system);
            if (a == null) break;
            last = e;
            res.Add(a);
            break; // 1 tick に 1 つ
        }
        return res;
    }

    public void OnRejected(GameSystem system, MatchAction action, string reason)
    {
        if (last == null || last.Retries >= MaxRetries) return;
        last.Retries++;
        last.At = system.Match.Clock.Tick + RetryTicks;
        entries.Add(last);
        last = null;
    }

    public void OnAction(GameSystem system, MatchAction entry) { }

    // 停止世界の間などに呼ばれる。台本は消さない（時刻になったら出す）
    public void Reset() { }
}

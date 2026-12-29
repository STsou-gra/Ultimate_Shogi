using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

// CPU のプレイヤー（Prototype の src/controller/CpuController.js と src/cpu/workerClient.js）。GameSystem が CPU と対戦のときに足す。
//
//  CPU の手番で操作できるようになったら（GameSystem.CanCpuAct）：
//   1. 今の局面のスナップショット（CaptureSnapshot）と合法手（GameSystem.LegalActions。CanDispatch と同じ判定）を取る
//   2. CpuSearch で考える。画面が止まらないように、別スレッドで考える（WebGL などスレッドが使えないときは、
//      1 フレームに FrameBudgetMs ミリ秒ずつ考える）
//   3. MinThinkSeconds 秒たって（すぐ指すと何が起きたか分かりにくいので）考え終わったら、CanDispatch で確かめて DispatchFromCpu
//  2回行動・手番を使わない魔法・停止世界で手番が続くときは、操作できるようになったらまた考える。
//  考えている間に局面が変わったら（ありえないはずだが）、その答えは捨てて考え直す
//
//  合戦将棋型（手番がない）では Update で手番を待たず、GameSystem が CPU の席に付けた RealtimeCpuPacer から呼ばれる（IRealtimeCpuBrain）：
//   BeginThinking … その席の合法手（GameSystem.LegalActions）と、その席を手番（current）にした写しの局面を作って考え始める
//                   （Prototype の CpuController.realtimeActions の view.current = owner）
//   PollThinking  … 考え終わったら行動を返す（最低限かける秒数はない。間隔は RealtimeCpuPacer が数える）。行動はその tick の局面で判定される
//
//  棋士（討伐任務の本将棋型のボス。GameSystem.ShogiBoss.cs）も同じクラスを使う（UseKishiEngine）：考えるのは CpuSearch ではなく
//   KishiSearch（ふつうの将棋だけを深く読む）。行動は移動・打つだけに絞る（魔法・錬成・必殺技・狙撃は使わない）。
//   千日手を避けるため、今までの棋士の手番の局面を覚えて KishiSearch に渡す。毎局同じ将棋にならないよう、対局の乱数の種で少し揺らす（kishiJitter）。難易度（KishiLevels）で考える時間・揺らぎが変わる（盾の張り直しは、どの難易度でも読む）
//
//  味方の CPU（合戦将棋型：人が動かすのは王将だけ。GameSystem.Cpu.cs の AttachAllyCpus）も同じクラスを使う：
//   ActionFilter で考える行動を「王将以外の駒の移動・狙撃と、持ち駒を打つ」に絞り（必殺技は使わない）、IsAlly で席の案内文を出さない
//   （人の案内文を「考えています」で上書きしない）。
//   討伐任務は駒ごとに考える（BeginThinkingPiece。AllyPiecePacer から）：その駒の手だけを調べ、待機のほうが良ければ動かない
public class CpuPlayer : MonoBehaviour, IRealtimeCpuBrain
{
    public PlayerType Side { get; private set; }
    public int Level { get; private set; }

    [Tooltip("1 手に最低限かける秒数（すぐ指すと、何が起きたか分かりにくいので）")]
    public float MinThinkSeconds = 0.6f;

    [Tooltip("考える時間の上限（ミリ秒。Prototype と同じ 1500）")]
    public double TimeLimitMs = 1500;

    [Tooltip("スレッドが使えないとき、1 フレームに考える時間（ミリ秒）")]
    public double FrameBudgetMs = 6;

    // 考え中か（状況の表示用）
    public bool IsThinking => thinking;

    // 合戦将棋型：考える行動を絞る（null なら合法手すべて。味方の CPU は王将以外の駒の行動だけ）。メインスレッドで呼ぶ
    public System.Predicate<MatchAction> ActionFilter { get; set; }

    // 人の席の王将以外の駒を動かす味方の CPU か（席の案内文を出さない）
    public bool IsAlly { get; set; }

    // 合戦将棋型の CPU の席の、王将の側だけを考えるか（王将・魔法・錬成。VersusCpuController）。動かないほうがよければ待機する
    public bool IsKingSide { get; set; }

    // 棋士（本将棋型のボス）として KishiSearch で考えるか（UseKishiEngine）
    public bool IsKishi { get; private set; }
    string displayName;                                                  // 案内文に出す名前（棋士の名前。なければ「先手」「後手」）
    readonly KishiSearch.PositionHistory kishiHistory = new KishiSearch.PositionHistory(); // 今までの棋士の手番の局面（千日手を避ける）
    KishiSearch.Table kishiTable;                                        // 棋士の置換表（対局の間、使い回す）
    int kishiJitter = 100;                                               // 棋士の揺らぎ（根の手に足す点の上限。歩 1 枚 = 100。40 では毎局ほぼ同じ将棋のままだった。難易度で変わる）

    // 棋士（本将棋型のボス）にする：KishiSearch で考え、移動・打つだけを指す。level は難易度（KishiLevels）：
    //  NORMAL  … ボスの定義の時間（BossDef.ThinkMs）だけ考え、揺らぎ 100
    //  HARD    … 4 秒・揺らぎ 50
    //  EX-HARD … 6 秒・揺らぎ 25
    // どの難易度でも、相手の盾の張り直しを読む（KishiSearch.Options.ReadShield。読まないと、盾つきの王将への攻撃を見送りやすい）。ほかの魔法は読まない
    public void UseKishiEngine(BossDef def, int level = KishiLevels.Normal)
    {
        IsKishi = true;
        displayName = def != null ? def.Name : "棋士";
        if (def != null) TimeLimitMs = def.ThinkMs;
        level = KishiLevels.Clamp(level);
        if (level >= KishiLevels.Hard) TimeLimitMs = System.Math.Max(TimeLimitMs, level >= KishiLevels.ExHard ? 6000 : 4000);
        kishiJitter = level >= KishiLevels.ExHard ? 25 : level >= KishiLevels.Hard ? 50 : 100;
        MinThinkSeconds = 0.5f;
        ActionFilter = a => a != null && (a.type == MatchActionType.Move || a.type == MatchActionType.Drop);
        kishiTable = new KishiSearch.Table(CanUseThreads ? 20 : 17);
    }

    GameSystem game;
    bool thinking;
    float startedAt;
    int startedMove;
    int startedHistory;
    List<MatchAction> legal;

    // 別スレッド
    Task<MatchAction> task;
    // フレームごとに区切る
    ICpuThinker sliced;
    System.Diagnostics.Stopwatch slicedClock;

    int settleFrames;     // 行動を実行したあと、局面が落ち着くまで待つフレーム数
    bool reportedStuck;

    static bool CanUseThreads => Application.platform != RuntimePlatform.WebGLPlayer;

    public void Init(GameSystem system, PlayerType side, int level)
    {
        game = system;
        Side = side;
        Level = CpuLevels.Clamp(level);
    }

    void Update()
    {
        if (game == null || game.IsRealtime) return; // 合戦将棋型は RealtimeCpuPacer から呼ばれる
        if (settleFrames > 0)
        {
            settleFrames--;
            return;
        }
        if (!game.CanCpuAct)
        {
            if (thinking && !game.IsCpuTurn) Abandon(); // 終局・シーン移動など
            return;
        }
        if (!thinking)
        {
            Begin();
            return;
        }
        Poll();
    }

    // 合戦将棋型：その席の次の一手を考え始める（RealtimeCpuPacer から）
    public bool BeginThinking(GameSystem system, PlayerType seat)
    {
        if (thinking) CancelThinking();
        legal = system.LegalActions(seat);
        if (ActionFilter != null) legal = legal.FindAll(ActionFilter);
        if (!legal.Exists(a => a.type != MatchActionType.Forge)) return false;
        BoardSnapshot snapshot = system.CaptureSnapshot(false);
        snapshot.current = (int)seat; // 考える席を手番にする（BoardSimulator・CpuSearch は current を CPU の席として読む）
        StartSearch(snapshot, SeedFromHash(system.StateHash()), legal.ConvertAll(a => a.Clone()), IsKingSide);
        if (!IsAlly) system.ShowSeatStatus(seat, $"【CPU】 {CpuLevels.Label(Level)}が考えています……");
        return true;
    }

    // 討伐任務の味方の駒：piece（null なら持ち駒を打つ手）だけの次の一手を考え始める（AllyPiecePacer から）。
    // 動かないほうがよければ、結果は null（待機）。できる手がなければ false
    public bool BeginThinkingPiece(GameSystem system, PlayerType seat, GamePiece piece)
    {
        if (thinking) CancelThinking();
        legal = system.LegalPieceActions(seat, piece);
        if (ActionFilter != null) legal = legal.FindAll(ActionFilter);
        if (legal.Count == 0) return false;
        BoardSnapshot snapshot = system.CaptureSnapshot(false);
        snapshot.current = (int)seat;
        snapshot.HideEnemyTraps(seat); // 自動で動く駒は、相手の落とし穴に気づかない（王将の側は BeginThinking なので避ける）
        StartSearch(snapshot, null, legal.ConvertAll(a => a.Clone()), true); // 乱数の種は写しの局面から作る（考える側で。ハッシュを取るより軽い）
        return true;
    }

    // 合戦将棋型：考え終わったか（スレッドが使えないときは、1 フレームに 1 回だけ少し考える）
    public bool PollThinking(GameSystem system, out MatchAction result)
    {
        result = null;
        if (!thinking) return true;
        if (sliced != null && slicedFrame == Time.frameCount) return false;
        slicedFrame = Time.frameCount;
        if (!TryFinish(out result)) return false;
        task = null;
        sliced = null;
        thinking = false;
        if (result != null)
        {
            result = result.Clone();
            result.Owner = Side;
            Debug.Log($"[{(IsAlly ? "味方CPU" : "CPU")}] {SideName}（{CpuLevels.Label(Level)}）：{result}");
            if (!IsAlly) system.ShowSeatStatus(Side, $"【CPU】 {result}");
        }
        return true;
    }

    public void CancelThinking()
    {
        Abandon();
    }

    int slicedFrame = -1;

    void Begin()
    {
        legal = game.LegalActions(Side);
        if (ActionFilter != null) legal = legal.FindAll(ActionFilter); // 棋士：移動・打つだけ
        if (!legal.Exists(a => a.type != MatchActionType.Forge))
        {
            if (!reportedStuck) Debug.LogWarning($"[CPU] {SideName}：指せる手がありません");
            reportedStuck = true;
            return;
        }
        reportedStuck = false;

        BoardSnapshot snapshot = game.CaptureSnapshot(false);
        StartSearch(snapshot, SeedFromHash(game.StateHash()), legal.ConvertAll(a => a.Clone()));
        startedMove = game.CurrentMoveNumber;
        startedHistory = game.ActionHistory.Count;
        if (HandUIManager.Instance != null)
        {
            HandUIManager.Instance.SetStatusText(IsKishi ? $"【{displayName}】 考えています……" : $"【CPU】 {SideName}（{CpuLevels.Label(Level)}）が考えています……");
        }
    }

    // 写しの局面 snapshot で考え始める（別スレッド、またはフレームごとに区切る）。allowWait なら、何もしない（結果は null）も選べる
    void StartSearch(BoardSnapshot snapshot, uint? seed, List<MatchAction> rootLegal, bool allowWait = false)
    {
        thinking = true;
        startedAt = Time.unscaledTime;
        if (IsKishi)
        {
            StartKishiSearch(snapshot, rootLegal);
            return;
        }
        CpuSearch.Options options = new CpuSearch.Options { Level = Level, TimeLimitMs = TimeLimitMs, Seed = seed, AllowWait = allowWait, Lv0WaitChance = IsKingSide ? 0.5 : 0 };

        if (CanUseThreads)
        {
            task = Task.Run(() => CpuSearch.Choose(snapshot, options, rootLegal));
        }
        else
        {
            // 考えている時間だけを測る（フレームの残りの時間は数えない）
            slicedClock = new System.Diagnostics.Stopwatch();
            System.Diagnostics.Stopwatch clock = slicedClock;
            options.Now = () => clock.Elapsed.TotalMilliseconds;
            sliced = new CpuSearch(snapshot, options, rootLegal);
        }
    }

    // 棋士：KishiSearch で考え始める（今の局面を覚えてから。覚えた局面に戻る手は千日手として読む）
    void StartKishiSearch(BoardSnapshot snapshot, List<MatchAction> rootLegal)
    {
        KishiSearch.PositionHistory seen = kishiHistory.Clone(); // 別スレッドで読むので写しを渡す
        kishiHistory.Add(snapshot);
        // 揺らぎ：対局の乱数の種で、毎局すこし違う手を選ぶ（同じ対局・同じ局面なら同じ手。KishiSearch.Options.Jitter）
        KishiSearch.Options options = new KishiSearch.Options { TimeLimitMs = TimeLimitMs, History = seen, Table = kishiTable, Jitter = kishiJitter, Seed = snapshot.rngSeed, ReadShield = true };
        if (CanUseThreads)
        {
            task = Task.Run(() =>
            {
                KishiSearch s = new KishiSearch(snapshot, options, rootLegal);
                s.Run();
                Debug.Log($"[棋士] 深さ {s.CompletedDepth}・{s.Nodes} 局面・評価値 {s.BestScore}");
                return s.Result;
            });
        }
        else
        {
            slicedClock = new System.Diagnostics.Stopwatch();
            System.Diagnostics.Stopwatch clock = slicedClock;
            options.Now = () => clock.Elapsed.TotalMilliseconds;
            sliced = new KishiSearch(snapshot, options, rootLegal);
        }
    }

    void Poll()
    {
        if (!TryFinish(out MatchAction result)) return;
        if (Time.unscaledTime - startedAt < MinThinkSeconds) return; // 答えは出ているが、少し待つ

        task = null;
        sliced = null;
        thinking = false;

        if (game.CurrentMoveNumber != startedMove || game.ActionHistory.Count != startedHistory)
        {
            Debug.LogWarning("[CPU] 考えている間に局面が変わったので、考え直します");
            return;
        }
        Play(result);
    }

    // 考え終わっていれば true と結果（スレッドが使えないときは、ここで FrameBudgetMs ミリ秒だけ考える）
    bool TryFinish(out MatchAction result)
    {
        result = null;
        bool done = false;
        if (task != null)
        {
            if (!task.IsCompleted) return false;
            if (task.IsFaulted) Debug.LogException(task.Exception);
            else result = task.Result;
            done = true;
        }
        else if (sliced != null)
        {
            double until = slicedClock.Elapsed.TotalMilliseconds + FrameBudgetMs;
            slicedClock.Start();
            try
            {
                while (slicedClock.Elapsed.TotalMilliseconds < until && sliced.Step()) { }
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                sliced = null;
                done = true;
            }
            slicedClock.Stop();
            if (sliced != null && sliced.Done)
            {
                result = sliced.Result;
                done = true;
            }
        }
        else
        {
            done = true;
        }
        return done;
    }

    void Play(MatchAction action)
    {
        string reason = null;
        if (action == null || !game.CanDispatch(action, out reason))
        {
            // 先読みの盤面（BoardSimulator）と GameSystem の判定が食い違った：合法手から選び直す（CanDispatch と同じ判定）
            if (action != null) Debug.LogWarning($"[CPU] 選んだ行動が実行できない（{reason}）：{action}。合法手から選び直します");
            action = legal.Find(a => a.type != MatchActionType.Forge && game.CanDispatch(a));
            if (action == null) return;
        }
        Debug.Log(IsKishi ? $"[棋士] {displayName}：{action}" : $"[CPU] {SideName}（{CpuLevels.Label(Level)}）：{action}");
        if (game.DispatchFromCpu(action)) settleFrames = 1;
    }

    void Abandon()
    {
        thinking = false;
        task = null; // 別スレッドの答えは捨てる（スナップショットの写しを読むだけなので、放っておいてよい）
        sliced = null;
    }

    string SideName => Side == PlayerType.Player1 ? "先手" : "後手";

    // GameSystem.StateHash（16 進 8 桁）を CPU の乱数のシードにする（Prototype の parseInt(hashState(state), 16)）
    static uint? SeedFromHash(string hash)
    {
        if (uint.TryParse(hash, System.Globalization.NumberStyles.HexNumber, null, out uint v)) return v;
        return null;
    }
}

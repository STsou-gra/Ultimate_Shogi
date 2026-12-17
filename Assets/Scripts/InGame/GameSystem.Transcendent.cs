using UnityEngine;
using System.Collections.Generic;

// 超常魔法（Prototype の turn.js の checkTranscendentUnlock・skills.js の magicStatus・Game.js の showTranscendentUnlock）。
// GameSystem の続き（partial）。
//
//  ・解放条件（TranscendentRules）を満たすと解放され（一度解放されたらそのまま）、1 対局に 1 回だけ使える。
//    解放したら「超常魔法 解放！」のカットインを出す（その間は操作できない）
//  ・天変地異・世界の終わり・アンデッド・パラダイスの盤面の処理もここ（停止世界は GameSystem.TimeStop.cs）
public partial class GameSystem
{
    // 超常魔法が解放された（カットインのあと。スキルボタンの「解放！」の演出用）
    public event System.Action<PlayerType> TranscendentUnlocked;
    // 超常魔法「世界の終わり」が始まった（盤の下の「進行中」表示・背景の赤み）
    public event System.Action<PlayerType> WorldEndStarted;
    // 超常魔法「アンデッド・パラダイス」で駒がアンデッドとして復活した（データはもう盤にある。見た目は MagicFx.UndeadRise）
    public event System.Action<GamePiece> UndeadRisen;

    // アンデッドが倒されたときの消失の理由（取られても持ち駒にならず、エナジーも動かない）
    public const string ReasonUndeadRest = "成仏";

    private readonly Queue<PlayerType> unlockQueue = new Queue<PlayerType>(); // 解放の演出待ち
    private bool isShowingUnlock = false;

    // ------------------------------------------------------------
    //  超常魔法の解放（Prototype の turn.js の checkTranscendentUnlock・Game.js の showTranscendentUnlock）
    // ------------------------------------------------------------

    // owner が編成した超常魔法（なければ null）
    public SkillDefinition GetTranscendentSkill(PlayerType owner)
    {
        Player p = PlayerOf(owner);
        if (p == null || p.SkillDeck == null || p.SkillDeck.skills == null) return null;
        foreach (SkillDefinition skill in p.SkillDeck.skills)
        {
            if (skill != null && skill.rank == SkillRank.Transcendent) return skill;
        }
        return null;
    }

    public bool IsTranscendentUnlocked(PlayerType owner) => match != null && match.IsTranscendentUnlocked(owner);
    public bool IsTranscendentUsed(PlayerType owner) => match != null && match.IsTranscendentUsed(owner);

    // 解放条件の達成状況（盤上の今の状態。魔法ボタンの下の表示用）
    public TranscendentProgress GetTranscendentProgress(PlayerType owner)
    {
        return TranscendentRules.Progress(gameBoard, owner);
    }

    // 両プレイヤーの解放条件を調べ、満たしていれば解放する（以後は条件が崩れても解放のまま）。
    // 超常魔法を編成していれば「超常魔法 解放！」のカットインを出す。
    // 手番の始まりと、手番を続ける行動（2回行動・手番を使わない魔法）のあとに呼ぶ
    void CheckTranscendentUnlock()
    {
        if (match == null || gameBoard == null || !IsInTurn) return;
        if (Policy.TranscendentUnlockedFromStart) return; // 討伐任務：最初から解放済み（解放の演出は出さない）
        foreach (PlayerType owner in BothSides)
        {
            if (match.IsTranscendentUnlocked(owner) || !TranscendentRules.Progress(gameBoard, owner).Met) continue;
            match.UnlockTranscendent(owner);
            SkillDefinition skill = GetTranscendentSkill(owner);
            Debug.Log($"{TurnEndAction.SideName(owner)}：超常魔法の解放条件を満たした" + (skill != null ? $"（「{skill.skillName}」が使える。1対局に1回だけ）" : ""));
            if (skill == null) continue;
            if (Policy.ShowsCutIns)
            {
                unlockQueue.Enqueue(owner);
            }
            else
            {
                // 合戦将棋型：カットインは出さず、スキルボタンの「解放！」だけ（演出で進行を止めない）
                TranscendentUnlocked?.Invoke(owner);
                ShowSeatNotice(owner, $"【超常魔法 解放！】 「{skill.skillName}」が使えるようになった（1対局に1回だけ）");
            }
        }
        UpdateActivePlayerSkillUI();
        if (unlockQueue.Count > 0 && !isShowingUnlock) ShowTranscendentUnlocks();
    }

    // 解放の演出：カットイン →（TranscendentUnlocked でスキルボタンに「解放！」）→ 少し待つ。その間は操作できない
    async void ShowTranscendentUnlocks()
    {
        isShowingUnlock = true;
        try
        {
            while (unlockQueue.Count > 0 && IsInTurn)
            {
                PlayerType owner = unlockQueue.Dequeue();
                SkillDefinition skill = GetTranscendentSkill(owner);
                if (skill == null) continue;
                if (HandUIManager.Instance != null)
                {
                    HandUIManager.Instance.SetStatusText($"【超常魔法 解放！】 {TurnEndAction.SideName(owner)}の「{skill.skillName}」が使えるようになった（1対局に1回だけ）");
                }
                Color color = SkillRanks.ColorOf(SkillRank.Transcendent);
                await CutInEffect.Instance.PlayAsync("超常魔法 解放！", $"{TurnEndAction.SideName(owner)}・「{skill.skillName}」が使えるようになった", color, destroyCancellationToken);
                UpdateActivePlayerSkillUI();
                TranscendentUnlocked?.Invoke(owner);
                await Awaitable.WaitForSecondsAsync(0.8f, destroyCancellationToken);
            }
        }
        catch (System.OperationCanceledException)
        {
            return; // シーンを離れた
        }
        finally
        {
            isShowingUnlock = false;
        }
        unlockQueue.Clear();
        if (!IsInTurn) return;
        UpdateActivePlayerSkillUI();
        if (HandUIManager.Instance != null) HandUIManager.Instance.SetStatusText(IdleStatusText);
    }

    // ------------------------------------------------------------
    //  天変地異・世界の終わり（Prototype の effects.js の shuffleCells・play.js の startWorldEnd・worldEndCollapse）
    //  乱数は対局の乱数（match.Rng）を使う
    // ------------------------------------------------------------

    // 破壊されていないすべてのマスを、駒・マスの状態（炎上と残りターン・落とし穴・壁）ごとランダムに入れ替える。
    // 破壊マスは動かない。マスごとの移動なので、成り・火薬の爆発・炎上・落とし穴は発動しない（盾・必殺技の移動回数なども、そのまま駒と一緒に動く）。
    // 盤面のデータだけ変える（見た目は呼び出し側が MagicFx.Cataclysm で飛ばす）。入れ替えの一覧を返す
    public List<CellMove> ShuffleCells()
    {
        List<CellMove> moves = new List<CellMove>();
        if (gameBoard == null || match == null) return moves;

        List<Vector2Int> squares = new List<Vector2Int>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                // 巨人のいるマスも動かさない（Prototype の effects.js の shuffleCells）
                if (!Cells.IsBroken(x, y) && !PieceRules.IsGiant(gameBoard.GetPieceAt(x, y))) squares.Add(new Vector2Int(x, y));
            }
        }
        // squares[i] には、シャッフルした from[i] にあった駒・マスの状態が入る
        List<Vector2Int> from = match.Rng.Shuffle(squares);
        for (int i = 0; i < squares.Count; i++)
        {
            BoardCell cell = Cells.At(from[i].x, from[i].y);
            moves.Add(new CellMove
            {
                From = from[i],
                To = squares[i],
                Piece = gameBoard.GetPieceAt(from[i].x, from[i].y),
                Burning = cell != null && cell.IsBurning,
                Trap = cell != null && cell.HasTrap,
                Wall = cell != null && cell.IsWall,
            });
        }
        gameBoard.RearrangePieces(from, squares);
        Cells.Rearrange(from, squares);
        return moves;
    }

    // ------------------------------------------------------------
    //  アンデッド・パラダイス（Prototype の effects.js の reviveUndead）
    // ------------------------------------------------------------

    // type の駒を owner のアンデッドとして (x, y) に復活させる（成っていない状態。空きの通常マスに置くこと）。作った駒を返す。
    // データはすぐ盤に入る。見た目（地面から這い上がる）は呼び出し側が MagicFx.UndeadRise で再生する
    public GamePiece ReviveUndead(PieceType type, PlayerType owner, int x, int y)
    {
        if (gameBoard == null || gameBoard.HasPieceAt(x, y)) return null;
        GamePiece piece = gameBoard.SpawnPiece(type, owner, x, y);
        if (piece == null) return null;
        piece.MakeUndead(); // 初期配置の駒ではない（倒されても記録しない）
        UndeadRisen?.Invoke(piece);
        return piece;
    }

    // 世界の終わりが進行中か（どちらかが発動した）
    public bool IsWorldEndActive => match != null && match.IsWorldEndActive;

    // 世界の終わりを始める（今のターンから。以後、ターンの終わりごとに WorldEndCollapse が崩す）
    public void StartWorldEnd(PlayerType owner)
    {
        if (match == null) return;
        match.StartWorldEnd(owner);
        Debug.Log($"世界の終わりが始まった…… 1ターンごとに {MatchConfig.WorldEndCells} マスが崩れ落ちる（{TurnEndAction.SideName(owner)}が発動）");
        WorldEndStarted?.Invoke(owner);
    }

    // 世界の終わりで崩れる候補：破壊されていないマスのうち、王将がいないマス
    public List<Vector2Int> WorldEndCandidates()
    {
        List<Vector2Int> pool = new List<Vector2Int>();
        if (gameBoard == null) return pool;
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (Cells.IsBroken(x, y)) continue;
                GamePiece q = gameBoard.GetPieceAt(x, y);
                if (q != null && q.type == PieceType.King) continue;
                pool.Add(new Vector2Int(x, y));
            }
        }
        return pool;
    }

    // 候補から n マスをランダムに選ぶ（対局の乱数。候補が n マス未満なら候補全部）
    public List<Vector2Int> PickWorldEndCells(int n)
    {
        List<Vector2Int> pool = WorldEndCandidates();
        if (match == null || pool.Count == 0 || n <= 0) return new List<Vector2Int>();
        List<Vector2Int> shuffled = match.Rng.Shuffle(pool);
        return shuffled.GetRange(0, Mathf.Min(n, shuffled.Count));
    }
}

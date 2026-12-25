using UnityEngine;
using System.Collections.Generic;

// 必殺技（Prototype の play.js の special・skills.js の canUseSpecial / specialTargets）。GameSystem の続き（partial）。
//
//  ・駒ごとに移動回数を数え、技ごとの回数に達するとオーラが出て発動できる（成った駒も同じ技）。
//  ・オーラの出ている自分の駒を選ぶと「必殺技」ボタン（E キー）→ 対象を選ぶ技なら対象選択 → カットイン → 効果。
//  ・手番を消費する（A-5）。発動後は移動回数が 0 に戻る。取った駒は持ち駒になる（A-7）。王将も取れる（R-4）。
//  ・オンライン対戦中はまだ使えない（未同期）。詰みの判定にも含めない
//  ・対象の選び方（TargetSelection）は魔法と共通（GameSystem.Magic.cs）。技の一覧の設定（specialMoveBook）は GameSystem.cs にある
public partial class GameSystem
{
    private SpecialMoveFx specialFx;

    public SpecialMoveBook SpecialMoves
    {
        get
        {
            if (specialMoveBook == null) specialMoveBook = SpecialMoveBook.LoadDefault();
            return specialMoveBook;
        }
    }

    // 移動回数がちょうど必要数に達した（「必殺技 解放！」の演出用）
    public event System.Action<GamePiece> SpecialReady;

    // 発動中の必殺技・魔法の時間軸（効果を処理している間だけ。演出が倒された駒の飛ばし方・盾が割れる時刻を読む）
    public SpecialContext ActiveSpecial { get; private set; }

    // 駒の必殺技（なければ null。アンデッドは必殺技を使えない）
    public SpecialMove GetSpecialMove(GamePiece piece)
    {
        if (piece == null || piece.isUndead) return null;
        return SpecialMoveOf(piece.type);
    }

    // 駒の種類の必殺技（なければ null）。棋士戦は駒の必殺技がない（棋士はふつうの将棋だけ。オーラ・「必殺技 解放！」も出ない。GameSystem.ShogiBoss.cs）。
    // 討伐任務だけの展示（ExhibitionConfig.PieceSpecials）も同じくなし。棋譜の再生では、記録どおりに使えるよう残す
    SpecialMove SpecialMoveOf(PieceType type)
    {
        if (IsShogiBoss || SpecialMoves == null || (!ExhibitionConfig.PieceSpecials && !IsReplaying)) return null;
        return SpecialMoves.For(type);
    }

    // 通常の移動を 1 回数える（Prototype の play.js の move の moveCount++ と noteSpecialReady）
    void CountMove(GamePiece piece)
    {
        if (!IsOnBoard(piece)) return;
        piece.moveCount++;
        MarkTimeStopMoveCounted(piece); // 盾で押し戻されたら数え直す
        bool wasReady = piece.isSpecialReady;
        RefreshSpecialReady(piece);
        if (piece.isSpecialReady && !wasReady)
        {
            Debug.Log($"{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}：必殺技「{GetSpecialMove(piece).moveName}」が使えるようになった！");
            SpecialReady?.Invoke(piece);
        }
    }

    // 移動回数から isSpecialReady（オーラ）を設定し直す
    public void RefreshSpecialReady(GamePiece piece)
    {
        if (piece == null) return;
        SpecialMove move = GetSpecialMove(piece);
        piece.isSpecialReady = move != null && piece.moveCount >= move.requiredMoves;
    }

    // 駒を選んだときの案内（Prototype の PlayerPanel.js の駒の情報）
    string SpecialStatusText(GamePiece piece)
    {
        SpecialMove move = GetSpecialMove(piece);
        if (move == null) return IdleStatusText;
        string name = HandUIManager.GetJapaneseName(piece.type);
        if (!piece.isSpecialReady)
        {
            int rest = Mathf.Max(0, move.requiredMoves - piece.moveCount);
            return $"【{name}】 移動 {piece.moveCount} 回　必殺技「{move.moveName}」はあと {rest} 回移動で使える (取消: Space)";
        }
        if (IsOnlineMatch) return $"【{name}】 必殺技「{move.moveName}」★発動可能★（オンライン対戦ではまだ使えません）";
        string usage = move.CanUse(new SpecialContext(this, gameBoard, piece, specialFx))
            ? "発動: E /「必殺技」ボタン"
            : "今は使えない";
        return $"【{name}】 必殺技「{move.moveName}」★発動可能★ {usage} (取消: Space)\n{move.description}";
    }

    // 選んでいる駒で必殺技のボタンを出すか（自分の手番に、オーラの出ている自分の駒を選んでいる）
    public bool CanBeginSpecial
    {
        get
        {
            return CanActNow && !isSelectingHand && !isDroppingHand && !isSelectingSnipeTarget
                && selectedPiece != null && IsMyPiece(selectedPiece) && selectedPiece.isSpecialReady
                && !IsFrozenInTimeStop(selectedPiece) && GetSpecialMove(selectedPiece) != null && !IsOnlineMatch;
        }
    }

    // 選んでいる駒の必殺技（ボタンの表示用。対象選択中はその技）
    public SpecialMove SelectedSpecial
    {
        get
        {
            if (IsSelectingSpecialTarget) return GetSpecialMove(targetSelection.Caster);
            return selectedPiece != null ? GetSpecialMove(selectedPiece) : null;
        }
    }

    // 選んでいる駒の必殺技を今の盤面で使えるか（効果の対象があるか）
    public bool CanUseSelectedSpecial
    {
        get
        {
            if (!CanBeginSpecial) return false;
            return GetSpecialMove(selectedPiece).CanUse(new SpecialContext(this, gameBoard, selectedPiece, specialFx));
        }
    }

    // 「必殺技」ボタン・E キー：対象を選ぶ技なら対象選択へ、選ばない技はすぐ発動する
    public void BeginSpecial()
    {
        if (!CanBeginSpecial) return;
        GamePiece caster = selectedPiece;
        SpecialMove move = GetSpecialMove(caster);
        SpecialContext probe = new SpecialContext(this, gameBoard, caster, specialFx);
        if (!move.CanUse(probe))
        {
            ShowStatus($"【{move.moveName}】 今は使えない (取消: Space)");
            return;
        }

        Vector2Int from = new Vector2Int(caster.X, caster.Y);
        List<Vector2Int> targets = move.GetTargets(probe);
        if (targets == null)
        {
            Dispatch(MatchAction.Special(from)); // 対象を選ばない技はすぐ発動
            return;
        }

        // 対象を選ぶ技（天馬跳躍）：スキルと同じ対象選択モードで 1 マス選ぶ → 「必殺技」行動を Dispatch
        List<Vector2Int> chosen = new List<Vector2Int>();
        BeginTargetSelection(new TargetSelection
        {
            Title = move.moveName,
            Count = 1,
            Chosen = chosen,
            IsValid = pos => targets.Contains(pos),
            Prompt = index => move.GetTargetPrompt(),
            Preview = cursor => SkillPreview.FromPanels(targets),
            OnComplete = () => Dispatch(MatchAction.Special(from, chosen[0])),
            Caster = caster,
        });
    }

    // 必殺技の実行（Dispatch の ExecutePlan から）
    void StartSpecial(GamePiece caster, SpecialMove move, Vector2Int? target)
    {
        ResetSelectionState();
        if (!Policy.AwaitsEffects)
        {
            ExecuteSpecialNow(caster, move, target); // 合戦将棋型：カットインなし・その場で効果
            return;
        }
        ExecuteSpecial(caster, move, target);
    }

    // 発動（Prototype の play.js の special）：カットイン → 効果 → 移動回数を 0 に → 成り → 演出を待って手番交代
    async void ExecuteSpecial(GamePiece caster, SpecialMove move, Vector2Int? target)
    {
        if (!IsOnBoard(caster)) return;
        isResolvingAction = true;
        PlayerType owner = caster.player;
        string pieceName = HandUIManager.GetJapaneseName(caster.type);
        Debug.Log($"{owner} の{pieceName}が必殺技「{move.moveName}」を発動！");
        ShowStatus($"【必殺技】 {pieceName}の「{move.moveName}」！");

        try
        {
            if (specialFx != null) specialFx.PlayCast(caster, move);
            await Awaitable.WaitForSecondsAsync(0.25f, destroyCancellationToken);
            string side = owner == PlayerType.Player1 ? "先手" : "後手";
            await CutInEffect.Instance.PlayAsync(move.moveName, $"{side}・{pieceName}の必殺技", move.color, destroyCancellationToken);
        }
        catch (System.OperationCanceledException)
        {
            return; // シーンを離れた
        }

        if (!IsInTurn || !IsOnBoard(caster))
        {
            isResolvingAction = false;
            return;
        }
        if (specialFx != null) specialFx.PopName(caster, move);

        // 効果（盤面はすぐ変わり、演出は SpecialMoveFx が時刻どおりに再生する）
        SpecialContext context = new SpecialContext(this, gameBoard, caster, specialFx) { Target = target };
        int fromX = caster.X;
        pendingActionFxTime = 0f;
        ActiveSpecial = context;
        try
        {
            move.Apply(context);
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
        }
        finally
        {
            ActiveSpecial = null;
        }

        // 発動後は移動回数（チャージ）を 0 に戻す。敵陣に入る・出ると成る（Prototype と同じく自動で成る）
        if (IsOnBoard(caster))
        {
            caster.moveCount = 0;
            RefreshSpecialReady(caster);
            if (CanPromote(caster, fromX, caster.X))
            {
                if (timeStop != null)
                {
                    DeferPromote(caster); // 時間停止中は成りの予定にする
                }
                else
                {
                    caster.isPromoted = true;
                    context.Schedule(caster.UpdateVisual);
                }
            }
        }
        RunCounters(context); // 技の取りがカウンターに無効にされたら反撃される（Prototype の special の resolveCounters）

        // 演出を見せ終わってから、勝敗の判定と手番の交代
        float wait = Mathf.Max(pendingActionFxTime, context.Time + 0.5f);
        pendingActionFxTime = 0f;
        try
        {
            await Awaitable.WaitForSecondsAsync(wait, destroyCancellationToken);
        }
        catch (System.OperationCanceledException)
        {
            return;
        }
        FlushScheduledFx(); // 演出の時刻に合わせた盤面の変更を、手番を進める前に必ず済ませる
        isResolvingAction = false;
        UpdateActivePlayerSkillUI();
        if (ResolveKingLoss()) return;
        if (IsInTurn) NextState();
    }
}

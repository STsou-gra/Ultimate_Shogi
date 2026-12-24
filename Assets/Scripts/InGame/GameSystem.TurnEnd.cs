using UnityEngine;
using System.Collections.Generic;

// 手番交代の前の自動行動（Prototype の turn.js の afterAction：ファランクス → アンデッド → …）。GameSystem の続き（partial）。
//
//  ・手番を終える行動（移動・打つ・手番を使う魔法・必殺技・狙撃）のあと、手番を相手に渡す前に、
//    手番側の自動行動をこの順に 1 つずつ行う（演出を見せ終わってから次へ）。2回行動で手番が続くときは行わない
//  ・自動行動の中身は Skill/TurnEndAction.cs を継承したクラス（PhalanxAdvance・UndeadMarch・WorldEndCollapse）
public partial class GameSystem
{
    private readonly List<TurnEndAction> turnEndActions = new List<TurnEndAction> { new PhalanxAdvance(), new UndeadMarch() };

    // 1 ターンの終わり（後手の手番の終わり）に起きること（Prototype の turn.js の roundEnd のうち、演出を見せるもの）。
    // 手番側の自動行動（ファランクス・アンデッド …）のあと、OnRoundEnd（手番交代）の直前に、同じ仕組みで 1 つずつ行う。
    // 世界の終わりの崩壊は「赤く点滅 → 崩落」を見せてから手番を渡したいので、OnRoundEnd の中ではなくここで行う
    private readonly List<TurnEndAction> roundEndActions = new List<TurnEndAction> { new WorldEndCollapse() };

    // 手番交代の前に行う自動行動を、行う順に並べたもの（手番側の自動行動 → 1 ターンの終わり）
    List<TurnEndAction> TurnEndActionsInOrder()
    {
        List<TurnEndAction> all = new List<TurnEndAction>(turnEndActions);
        all.AddRange(roundEndActions);
        return all;
    }
    private bool isRunningTurnEnd = false;
    public bool IsRunningTurnEnd => isRunningTurnEnd;

    // 自動行動を足す（足した順に、ファランクス・アンデッドのあとに動く）
    public void AddTurnEndAction(TurnEndAction action)
    {
        if (action != null && !turnEndActions.Contains(action)) turnEndActions.Add(action);
    }

    bool HasTurnEndWork(PlayerType side)
    {
        foreach (TurnEndAction action in TurnEndActionsInOrder())
        {
            if (action.HasWork(this, side)) return true;
        }
        return false;
    }

    // 手番側の自動行動を順に行う：小さなカットイン → 効果（盤面はすぐ変わり、演出は時間軸どおりに再生）→ 演出を待つ → 勝敗の判定。
    // 全部終わったら手番を相手に渡す
    async void RunTurnEndActions(PlayerType side)
    {
        isRunningTurnEnd = true;
        isResolvingAction = true;
        ResetSelectionState();
        try
        {
            foreach (TurnEndAction action in TurnEndActionsInOrder())
            {
                if (!IsInTurn) return;
                if (!action.HasWork(this, side)) continue;

                ShowStatus($"【{action.Title}】 {action.GetStatusText(side)}");
                if (!string.IsNullOrEmpty(action.CutInName))
                {
                    await CutInEffect.Instance.PlayMiniAsync(action.CutInName, action.GetCutInSub(this, side), action.Color, destroyCancellationToken, 0f, action.CutInStyle);
                }
                if (!IsInTurn) return;

                SpecialContext timeline = new SpecialContext(this, gameBoard, side, specialFx);
                pendingActionFxTime = 0f;
                ActiveSpecial = timeline;
                try
                {
                    action.Run(new TurnEndContext(this, gameBoard, side, timeline, magicFx));
                }
                catch (System.Exception e)
                {
                    Debug.LogException(e);
                }
                finally
                {
                    ActiveSpecial = null;
                }
                RunCounters(timeline); // 自動行動は 1 体ごとに反撃まで済ませている（PhalanxAdvance・UndeadMarch）。残っていれば念のため

                float wait = Mathf.Max(pendingActionFxTime, timeline.Time + 0.2f);
                pendingActionFxTime = 0f;
                await Awaitable.WaitForSecondsAsync(wait, destroyCancellationToken);
                FlushScheduledFx();
                UpdateActivePlayerSkillUI();
                if (ResolveKingLoss()) return; // 自動行動で王将を取った・巻き込んだ
                // 開いているブラックホールに入った駒は、次の自動行動の前に飲み込まれる
                if (SwallowOpenHoles()) await Awaitable.WaitForSecondsAsync(MagicFx.BlackHolePullTime, destroyCancellationToken);
            }
        }
        catch (System.OperationCanceledException)
        {
            return; // シーンを離れた
        }
        finally
        {
            isRunningTurnEnd = false;
        }

        isResolvingAction = false;
        if (IsInTurn) PassTurn();
    }
}

using UnityEngine;
using System.Collections.Generic;

// 狙撃（Prototype の play.js の snipe）。GameSystem の続き（partial）。
//
//  ・狙撃手を選んで「狙撃」→ 王将以外の相手の駒（火薬を含む）か、魔法「壁」を選ぶ。射程は無制限で、間の駒も無視する。
//  ・撃った駒は「取り」（エナジー配分・持ち駒化あり）、火薬ならその場で爆発。手番を消費する
//  ・合戦将棋型は、照準のあと弾が届いた時（SnipeImpactSec 秒後）に、そのマスにいるものに当たる（GameSystem.Strike.cs → LandSnipe）
public partial class GameSystem
{
    // 狙撃した（撃たれた駒が取られる・爆発する前に呼ばれる。演出用）
    public event System.Action<SnipeShot> Sniped;

    // 演出の長さ（秒）。盤面はすぐ変わるので、手番の交代をこの分だけ遅らせて演出を見せる
    public const float SnipeImpactDelay = 0.85f;  // 照準が合ってビームが着弾するまで
    public const float SnipeAfterDelay = 0.6f;    // 着弾してから手番が替わるまで（着弾の火花を見せる）

    // 狙撃の対象選択
    private bool isSelectingSnipeTarget { get => Seat.IsSelectingSnipeTarget; set => Seat.IsSelectingSnipeTarget = value; }
    private GamePiece snipingPiece { get => Seat.SnipingPiece; set => Seat.SnipingPiece = value; }
    private List<Vector2Int> snipeTargets => Seat.SnipeTargets;
    public bool IsSelectingSnipeTarget => isSelectingSnipeTarget;

    // 狙撃手 sniper が撃てるマス
    public List<Vector2Int> GetSnipeTargets(GamePiece sniper)
    {
        List<Vector2Int> targets = new List<Vector2Int>();
        if (sniper == null || !PieceRules.IsSniper(sniper.type)) return targets;
        for (int x = 0; x < 9; x++)
        {
            for (int y = 0; y < 9; y++)
            {
                GamePiece q = gameBoard.GetPieceAt(x, y);
                if (Cells.CanHitWall(x, y)) targets.Add(new Vector2Int(x, y)); // 魔法「壁」も撃てる（耐久 -1）
                // 討伐任務：防壁に守られた駒は撃てない（防壁は撃てる）
                else if (q != null && q.player != sniper.player && q.type != PieceType.King && !IsShieldedByWall(x, y)) targets.Add(new Vector2Int(x, y));
            }
        }
        // 討伐任務：ボスのマスも撃てる
        if (Boss != null && Boss.IsAlive)
        {
            for (int x = 0; x < 9; x++)
            {
                for (int y = 0; y < 9; y++)
                {
                    if (BossAt(x, y)) targets.Add(new Vector2Int(x, y));
                }
            }
        }
        return targets;
    }

    // 選んでいる狙撃手で狙撃できるか（「狙撃」ボタンを出すか）
    public bool CanBeginSnipe
    {
        get
        {
            return CanActNow && !isSelectingHand && !isDroppingHand && !isSelectingSnipeTarget
                && selectedPiece != null && IsMyPiece(selectedPiece) && PieceRules.IsSniper(selectedPiece.type)
                && !IsFrozenInTimeStop(selectedPiece) && !IsOnlineMatch;
        }
    }

    // 「狙撃」ボタン・G キー：狙撃の対象選択を始める
    public void BeginSnipe()
    {
        if (!CanBeginSnipe) return;
        List<Vector2Int> targets = GetSnipeTargets(selectedPiece);
        if (targets.Count == 0)
        {
            ShowStatus("【狙撃】 撃てる相手がいない (取消: Space)");
            return;
        }

        snipingPiece = selectedPiece;
        snipeTargets.Clear();
        snipeTargets.AddRange(targets);
        isSelectingSnipeTarget = true;

        gameBoard.AllDeactivePanel();
        ClearBoardHighlight();
        SetDarkOverlayActive(true);
        currentMovablePositions.Clear();
        currentMovablePositions.AddRange(snipeTargets);
        gameBoard.ActivePanel(GameHelper.CalcPanelNum(snipingPiece.X, snipingPiece.Y));
        snipingPiece.SetHighlight(true);
        highlightedPieces.Add(snipingPiece);
        foreach (Vector2Int t in snipeTargets)
        {
            gameBoard.ActivePanel(GameHelper.CalcPanelNum(t.x, t.y));
            GamePiece q = gameBoard.GetPieceAt(t.x, t.y);
            if (q != null)
            {
                q.SetHighlight(true);
                highlightedPieces.Add(q);
            }
        }
        ShowStatus("【狙撃】 撃つ駒を選択（王将以外。火薬は撃つと爆発） (決定: F / 取消: Space)");
    }

    // 「狙撃をやめる」ボタン・Space：駒を選ぶ前の状態に戻す
    public void CancelSnipe()
    {
        if (!isSelectingSnipeTarget) return;
        EndSnipeTargetSelection();
        ShowIdleStatus();
    }

    void EndSnipeTargetSelection()
    {
        isSelectingSnipeTarget = false;
        snipingPiece = null;
        snipeTargets.Clear();
        selectedPiece = null;
        gameBoard.AllDeactivePanel();
        ClearBoardHighlight();
        SetDarkOverlayActive(false);
        currentMovablePositions.Clear();
    }

    void HandleSnipeTargetSelection()
    {
        if (OkPressed())
        {
            Vector2Int cursor = new Vector2Int(gameCursor.X, gameCursor.Y);
            if (!snipeTargets.Contains(cursor))
            {
                Debug.Log("そこは狙撃できません");
                return;
            }
            // 対象が決まった：「狙撃」行動を Dispatch
            MatchAction snipe = MatchAction.Snipe(new Vector2Int(snipingPiece.X, snipingPiece.Y), cursor);
            EndSnipeTargetSelection();
            Dispatch(snipe);
        }
        else if (CancelPressed())
        {
            CancelSnipe();
        }
    }

    // 狙撃の実行（Dispatch の ExecutePlan から）
    void ExecuteSnipe(GamePiece sniper, int tx, int ty)
    {
        if (sniper == null || !IsOnBoard(sniper)) return;
        Vector2Int from = new Vector2Int(sniper.X, sniper.Y), at = new Vector2Int(tx, ty);
        if (LaunchStrike(StrikeKind.Snipe, at, from, 0, sniper.player) != null)
        {
            // 合戦将棋型：照準とビームだけ出して、弾が届いたら当てる（LandSnipe）
            Debug.Log($"狙撃！ ({from.x}, {from.y}) → ({tx}, {ty})（{Policy.Ruleset.Durations.SnipeImpactSec:0.00} 秒後に着弾）");
            Sniped?.Invoke(new SnipeShot(sniper.player, sniper, from, at, PieceType.Kooni, false, SnipeImpactDelay) { Phase = SnipePhase.Aim });
            EndActionTurn();
            return;
        }
        string status = HitBySnipe(sniper.player, sniper, from, at, SnipeImpactDelay, SnipePhase.Whole);
        if (status == null) return;
        ResolveCountersAfterAction(); // カウンターに無効にされたら、狙撃手が前方 1×3 にいれば反撃される
        ShowStatus(status);
        if (ResolveKingLoss()) return;
        EndActionTurn();
    }

    // 弾が at に届いた（LandStrikes から）：その時点でそのマスにいるものに当たる（BoardSimulator.LandSnipe と同じ）
    void LandSnipe(PlayerType owner, Vector2Int from, Vector2Int at)
    {
        GamePiece sniper = gameBoard.GetPieceAt(from.x, from.y); // 撃った駒（いなくなっていれば null）
        if (sniper != null && sniper.player != owner) sniper = null;
        pendingActionFxTime = 0f;
        string status = HitBySnipe(owner, sniper, from, at, 0f, SnipePhase.Land);
        RunCounters(new SpecialContext(this, gameBoard, owner, specialFx));
        pendingActionFxTime = 0f;
        ShowSeatNotice(owner, status ?? "【狙撃】 外れた！（相手が動いていた）");
        UpdateActivePlayerSkillUI();
    }

    // 狙撃の弾を at にあるもの（ボス・壁・駒）に当て、案内文を返す（当たるものがなければ null）。delay は着弾の演出までの秒数
    string HitBySnipe(PlayerType owner, GamePiece sniper, Vector2Int from, Vector2Int at, float delay, SnipePhase phase)
    {
        void Shoot(PieceType type, bool explosive, bool guarded, bool missed = false)
        {
            pendingActionFxTime = Mathf.Max(pendingActionFxTime, delay + SnipeAfterDelay);
            Sniped?.Invoke(new SnipeShot(owner, sniper, from, at, type, explosive, delay, guarded) { Phase = phase, Missed = missed });
        }

        if (BossAt(at.x, at.y))
        {
            // 討伐任務：ボスを撃つ
            string bossName = BossDefinition != null ? BossDefinition.Name : "ボス";
            Debug.Log($"狙撃！ ({from.x}, {from.y}) → ({at.x}, {at.y}) の{bossName}");
            Shoot(PieceType.Kooni, false, false);
            int dealt = DamageBoss(BossHit.Snipe, at, delay);
            return timeStop != null ? $"【狙撃】 {bossName}を撃ち抜いた！" : $"【狙撃】 {bossName}に命中！（{dealt} ダメージ）";
        }
        if (Cells.CanHitWall(at.x, at.y))
        {
            // 魔法「壁」を撃つ（耐久 -1）
            Debug.Log($"狙撃！ ({from.x}, {from.y}) → ({at.x}, {at.y}) の壁");
            Shoot(PieceType.Kooni, false, false);
            HitWallCell(at.x, at.y, "狙撃", delay);
            BoardCell hitCell = Cells.At(at.x, at.y);
            return timeStop != null ? "【狙撃】 壁を撃ち抜いた！" : hitCell.IsWall ? $"【狙撃】 壁に命中！（残り耐久 {hitCell.WallHp}）" : "【狙撃】 壁を崩した！";
        }

        GamePiece target = gameBoard.GetPieceAt(at.x, at.y);
        bool explosive = target != null && PieceRules.IsExplosive(target.type);
        if (target == null || (!explosive && (target.type == PieceType.King || target.player == owner)))
        {
            // 弾が届く前にいなくなった（入れ替わりに入った王将・自分の駒には当たらない）
            if (phase == SnipePhase.Land) Shoot(PieceType.Kooni, false, false, true);
            return null;
        }

        string targetName = HandUIManager.GetJapaneseName(target.type);
        Debug.Log($"狙撃！ ({from.x}, {from.y}) → ({at.x}, {at.y}) の {targetName}");
        // 盾・カウンターで防がれる。時間停止中は盾・カウンターの判定も時間が動き出してから
        bool invincible = !explosive && PieceRules.IsInvincible(target); // 無敵なら、時間停止中でも弾が狙撃手に返る
        bool countering = !explosive && PieceRules.IsCountering(target);
        bool guarded = invincible || countering || (!explosive && (target.hasShield || target.hasCounter) && timeStop == null);
        bool countered = guarded && (countering || target.hasCounter);
        Shoot(target.type, explosive, guarded);

        if (explosive)
        {
            Explode(at.x, at.y, delay);
            return timeStop != null ? "【狙撃】 火薬を撃ち抜いた！" : "【狙撃】 火薬を撃ち抜いた！ 大爆発！";
        }
        captureFxDelay = delay;
        isSnipeCapture = true;
        bool captured = CapturePiece(target, owner, sniper, true); // 盾・カウンターなら防がれる
        isSnipeCapture = false;
        captureFxDelay = 0f;
        return invincible ? $"【狙撃】 無敵の{targetName}が弾をはね返した！"
            : countering ? $"【狙撃】 {targetName}のカウンターが弾を無効にした！"
            : timeStop != null || captured ? $"【狙撃】 {targetName}を撃ち抜いた！"
            : PieceRules.IsWallPiece(target.type) ? (target.hp > 0 ? $"【狙撃】 {targetName}に命中！（残り HP {target.hp}）" : $"【狙撃】 {targetName}を崩した！")
            : PieceRules.IsGiant(target) ? $"【狙撃】 {targetName}に命中！（残り HP {target.hp}）"
            : countered ? $"【狙撃】 {targetName}のカウンターが弾を無効にした！"
            : $"【狙撃】 {targetName}の盾が弾を防いだ！（盾は割れた）";
    }
}

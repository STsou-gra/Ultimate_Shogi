using UnityEngine;
using System.Collections.Generic;

// 駒を倒す処理の共通入口（取り・消失）と、盾・ファランクス・翼・カウンターの付与。GameSystem の続き（partial）。
//
//  ・盤上の駒を倒すときは、必ず CapturePiece（取り）か VanishPiece（消失）を通すこと（盾・時間停止・アンデッドがここで割り込む）
//  ・カウンターが取りを無効にしたら反撃の予定を積み、同じ行動の終わりに ResolveCounters でまとめて処理する
public partial class GameSystem
{
    // 駒が倒された（取り・消失）あと。駒の GameObject はもう破棄されているので、PieceDefeat の Type・X・Y などを使う
    public event System.Action<PieceDefeat> PieceDefeated;

    // 駒を倒す処理への割り込み（盾・時間停止・アンデッドなど）
    private readonly List<IPieceDefeatInterceptor> defeatInterceptors = new List<IPieceDefeatInterceptor>();

    // 盾状態になった・盾が取りを防いで割れた・ファランクス状態になった（演出用）
    public event System.Action<GamePiece> ShieldGiven;
    public event System.Action<ShieldBreak> ShieldBroken;
    public event System.Action<GamePiece> PhalanxGiven;
    // 駒が翼状態になった（魔法「翼」。MagicFx が翼が広がる演出を出す）
    public event System.Action<GamePiece> WingGiven;
    // カウンター状態になった・カウンターが取りを無効にした・カウンターの反撃（通常魔法「カウンター」。MagicFx が演出を出す）
    public event System.Action<GamePiece> CounterGiven;
    public event System.Action<CounterGuard> CounterGuarded;
    public event System.Action<CounterStrike> CounterStruck;

    // 盾が割れるまでの秒数（移動・狙撃で取ろうとしたとき、攻撃が届くまで。CapturePiece を呼ぶ側が入れて、呼んだら 0 に戻す）
    private float captureFxDelay = 0f;
    // 今の取りの攻撃が届くまでの秒数（取り・消失の通知の中で演出が読む。必殺技・自動行動の中では ActiveSpecial.HitTime を使う）
    public float CaptureFxDelay => captureFxDelay;
    // 狙撃の取りの通知中か（狙撃の演出は NewPieceFx が出すので、普段の取りの演出 BasicMoveFx は出さない）
    private bool isSnipeCapture = false;
    public bool IsSnipeCapture => isSnipeCapture;
    public const float ShieldBreakFxDuration = 0.6f; // 盾が割れてから手番が替わるまで（破片と閃光を見せる）
    public const float CounterGuardFxDuration = 0.6f; // カウンターが取りを無効にしてから手番が替わるまで（衝撃波と閃光を見せる）
    // カウンターが取りを無効にしてから反撃を始めるまで（攻撃した駒が元のマスへ跳ね返るのを見せる。MagicFx.Bounce の戻り 0.22 秒より少し長く）
    public const float CounterStrikeLag = 0.3f;

    // カウンターの反撃の予定（Prototype の s.counters）。CapturePiece でカウンターが取りを無効にしたら積み、
    // 同じ行動の終わり（移動・狙撃・必殺技・魔法・ファランクスやアンデッドの 1 体ごと）に ResolveCounters で処理して空にする
    private readonly List<KeyValuePair<GamePiece, GamePiece>> pendingCounters = new List<KeyValuePair<GamePiece, GamePiece>>();
    // 反撃を始めてよい時刻（行動の時間軸の秒数。無効にした取りの攻撃が届く時刻 + CounterStrikeLag）
    private float counterStrikeFrom = 0f;

    public void AddDefeatInterceptor(IPieceDefeatInterceptor interceptor)
    {
        if (interceptor != null && !defeatInterceptors.Contains(interceptor)) defeatInterceptors.Add(interceptor);
    }

    public void RemoveDefeatInterceptor(IPieceDefeatInterceptor interceptor)
    {
        defeatInterceptors.Remove(interceptor);
    }

    // 取り：by が piece を取る。エナジーは取られた側が駒の価値の全額、取った側が半分（切り捨て。棋士戦のプレイヤーは全額）を得る。
    // 取った駒は by の持ち駒になる（王将・火薬は持ち駒にならない）。取れたら true（盾などで防がれたら false）。
    // attacker は取ろうとした駒（演出・ログ用。わからなければ null）。
    // ranged は遠くからの攻撃（狙撃・弓矢・光線）か：今の決まりのカウンターは、無効化するだけで反撃しない。
    // 王将が全部取られたかの判定は呼び出し側で行う（ResolveKingLoss）
    public bool CapturePiece(GamePiece piece, PlayerType by, GamePiece attacker = null, bool ranged = false)
    {
        if (!IsOnBoard(piece)) return false;

        // 討伐任務：防壁は取れない（HP が減る）。防壁に守られた駒は取れない（Prototype の effects.js の tryCapture）
        if (PieceRules.IsWallPiece(piece.type))
        {
            HitWall(piece, attacker != null ? HandUIManager.GetJapaneseName(attacker.type) : null);
            return false;
        }
        if (IsUntouchable(piece)) return false;

        // 無敵：取れない（盾・カウンターも減らない。時間停止中もその場で防ぐ）。攻撃した駒に返る（GameSystem.Invincible.cs）
        if (PieceRules.IsInvincible(piece) && piece.player != by)
        {
            Reflect(piece, attacker);
            return false;
        }

        // 今の決まりのカウンター：期限までは、何度でも攻撃を無効化して反撃する（盾は減らない。時間停止中もその場で。GameSystem.BattleMagic.cs）
        if (PieceRules.IsCountering(piece) && piece.player != by)
        {
            CounterAttack(piece, ranged ? null : attacker, by);
            return false;
        }

        // 巨人（Prototype の effects.js の tryCapture）：1 回の攻撃で HP -1。HP が残れば取れない（取ろうとした駒は跳ね返る）。
        // 0 になったら下の取りになる（盾・カウンターは付かない）。時間停止中は攻撃の予定にして跳ね返る
        if (PieceRules.IsGiant(piece))
        {
            if (timeStop != null)
            {
                DeferGiantHit(piece, by, attacker, null);
                return false;
            }
            if (!HitGiant(piece, attacker != null ? HandUIManager.GetJapaneseName(attacker.type) : null)) return false;
        }

        // 時間停止中：取りの予定にして、取れたことにする（盾の判定・エナジー・持ち駒化は時間が動き出してから）
        if (timeStop != null)
        {
            DeferCapture(piece, by, attacker);
            return true;
        }

        // カウンター（Prototype の effects.js の tryCapture / isCountering）：相手の取りを 1 回だけ無効にし（カウンター状態は解ける）、
        // 攻撃した駒への反撃を予定する（反撃は行動の終わりの ResolveCounters）。盾より先に効く（盾は残る）。
        // 時間停止の解除で処理する取り（停止世界の中での取り）は無効にできない（Prototype の noCounter）
        if (IsCountering(piece, by) && resolvingTimeStop == null)
        {
            BlockByCounter(piece, attacker, by);
            return false;
        }

        // アンデッド（Prototype の effects.js の capture）：取られても持ち駒にならず、「成仏」で消失する（エナジーもなし）。
        // 盾は自分の魔法でしかかけられず、アンデッドは自分の魔法の対象にならないので、盾状態のアンデッドはいない
        if (piece.isUndead && !(piece.hasShield && piece.player != by))
        {
            return VanishPiece(piece, ReasonUndeadRest);
        }

        PieceDefeat defeat = new PieceDefeat(piece, DefeatKind.Capture, by, "取り");
        if (IsDefeatIntercepted(defeat)) return false;

        // 盾（Prototype の effects.js の tryCapture / isGuarded）：相手の取りを1回だけ防いで割れる。駒はそのマスに残る
        if (piece.hasShield && piece.player != by)
        {
            BreakShield(piece, attacker, by);
            return false;
        }

        defeat.AddEnergyGained(defeat.Owner, AddPoint(defeat.Owner, PieceValues.CapturedSideGain(defeat.Type)));
        defeat.AddEnergyGained(by, AddPoint(by, Policy.CaptureEnergy(by, defeat.Type))); // 棋士戦のプレイヤーは全額
        BeginKingFall(defeat, attacker); // 通常対局・棋士戦の決着なら、スローモーションの演出（GameSystem.KingFall.cs）
        RemoveDefeatedPiece(defeat);
        AddPieceToHand(by, defeat.Type); // 成った駒も元の駒として持ち駒になる
        return true;
    }

    // 駒を盾状態にする（魔法「盾」）。盾状態にしたら true（もう盾状態なら false）
    public bool GiveShield(GamePiece piece)
    {
        if (!IsOnBoard(piece) || piece.hasShield) return false;
        piece.hasShield = true;
        Debug.Log($"({piece.X}, {piece.Y})：{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}が盾状態になった！");
        ShieldGiven?.Invoke(piece);
        return true;
    }

    // 駒をファランクス状態にする（必殺魔法「ファランクス」。Prototype の effects.js の givePhalanx）。盾状態はそのまま。
    // ファランクス状態にしたら true（もうファランクス状態なら false）
    public bool GivePhalanx(GamePiece piece)
    {
        if (!IsOnBoard(piece) || piece.hasPhalanx) return false;
        piece.hasPhalanx = true;
        Debug.Log($"({piece.X}, {piece.Y})：{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}がファランクス状態になった！");
        PhalanxGiven?.Invoke(piece);
        return true;
    }

    // 駒を翼状態にする（通常魔法「翼」。Prototype の effects.js の giveWing）。マスの効果を受けなくなる（PieceRules.HasWing）。
    // 翼状態にしたら true（もう翼状態・鳥なら false）
    public bool GiveWing(GamePiece piece)
    {
        if (!IsOnBoard(piece) || PieceRules.HasWing(piece)) return false;
        piece.hasWing = true;
        Debug.Log($"({piece.X}, {piece.Y})：{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}が翼状態になった！（マスの効果を受けない）");
        WingGiven?.Invoke(piece);
        return true;
    }

    // 駒をカウンター状態にする（通常魔法「カウンター」。Prototype の effects.js の giveCounter）。
    // カウンター状態にしたら true（もうカウンター状態なら false）
    public bool GiveCounter(GamePiece piece)
    {
        if (!IsOnBoard(piece) || piece.hasCounter || PieceRules.IsCountering(piece)) return false;
        if (Policy.UsesBattleMagicRules)
        {
            piece.counterUntil = Policy.StateUntil(CounterRules.Sec, CounterRules.Turns);
            string time = IsRealtime ? $"{CounterRules.Sec:0} 秒間" : "次の自分の手番まで";
            Debug.Log($"({piece.X}, {piece.Y})：{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}がカウンター状態になった！（{time}、攻撃を無効化して反撃する）");
            CounterGiven?.Invoke(piece);
            return true;
        }
        piece.hasCounter = true;
        Debug.Log($"({piece.X}, {piece.Y})：{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}がカウンター状態になった！（相手の取りを 1 回無効にして反撃する）");
        CounterGiven?.Invoke(piece);
        return true;
    }

    // by による取りをカウンターで無効にできる駒か（Prototype の isCountering。時間停止中・解除中かは見ない）
    public static bool IsCountering(GamePiece piece, PlayerType by)
    {
        return piece != null && piece.hasCounter && piece.player != by;
    }

    // カウンター状態の駒が取りを無効にする（Prototype の effects.js の counterGuard）：カウンター状態を解き、
    // 攻撃した駒（attacker）がいれば反撃の予定に積む（攻撃した駒は、呼び出し側で元のマスへ跳ね返る。盾と同じ）
    void BlockByCounter(GamePiece piece, GamePiece attacker, PlayerType by)
    {
        piece.hasCounter = false;
        float delay = ActiveSpecial != null ? Mathf.Max(0f, ActiveSpecial.HitTime) : captureFxDelay;
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, delay + CounterGuardFxDuration);
        string by2 = attacker != null ? $"{HandUIManager.GetJapaneseName(attacker.type)}の" : "";
        Debug.Log($"({piece.X}, {piece.Y})：{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}が{by2}攻撃を無効にした！（カウンター）");
        CounterGuarded?.Invoke(new CounterGuard(piece, attacker, by, delay));
        if (attacker != null && attacker.player != piece.player)
        {
            pendingCounters.Add(new KeyValuePair<GamePiece, GamePiece>(piece, attacker));
            counterStrikeFrom = Mathf.Max(counterStrikeFrom, delay + CounterStrikeLag);
        }
    }

    bool HasPendingCounters => pendingCounters.Count > 0;

    void ClearCounters()
    {
        pendingCounters.Clear();
        counterStrikeFrom = 0f;
    }

    // 必殺技・魔法・自動行動の時間軸 tl の続きで反撃を処理する（予定がなければ何もしない）
    void RunCounters(SpecialContext tl)
    {
        if (!HasPendingCounters || tl == null) return;
        SpecialContext before = ActiveSpecial;
        ActiveSpecial = tl;
        try
        {
            ResolveCounters(tl);
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
            ClearCounters();
        }
        finally
        {
            ActiveSpecial = before;
        }
    }

    // 移動・狙撃のあと（必殺技・魔法・自動行動の時間軸がないとき）に反撃を処理する。演出は行動の始まりからの秒数で並べ、
    // 手番の交代はその演出が終わるまで待つ（pendingActionFxTime）
    void ResolveCountersAfterAction()
    {
        if (!HasPendingCounters) return;
        SpecialContext tl = new SpecialContext(this, gameBoard, ActiveSide, specialFx);
        RunCounters(tl);
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, tl.Time + 0.2f);
    }

    // カウンターの反撃（Prototype の play.js の resolveCounters）：積んだ予定を順に処理して空にする。
    // 攻撃した駒は元のマスへ跳ね返っている。その駒が、カウンター状態だった駒の前方 1×3 マス（前・左前・右前の順に探す）にいれば、
    // そのマスへ動いて取る（SpecialContext.Step：盾は有効・巨人駒は今はいない。入れないマス（翼のない駒にとっての破壊マス）なら反撃しない）。
    // 反撃の移動は移動回数に数えないが、敵陣に入る・出ると成る（自動で成る）。反撃がさらにカウンターに阻まれれば、その反撃も続けて処理する。
    // 行動（移動・必殺技・狙撃・魔法）と、ファランクス・アンデッドの自動行動の 1 体ごとの終わりに呼ぶ
    public void ResolveCounters(SpecialContext tl)
    {
        if (tl == null) return;
        if (pendingCounters.Count > 0) tl.Time = Mathf.Max(tl.Time, counterStrikeFrom);
        while (pendingCounters.Count > 0)
        {
            KeyValuePair<GamePiece, GamePiece> e = pendingCounters[0];
            pendingCounters.RemoveAt(0);
            GamePiece c = e.Key, a = e.Value;
            if (!IsOnBoard(c) || !IsOnBoard(a) || a.player == c.player) continue;
            int x = c.X + SpecialContext.Forward(c.player);
            int? hitY = null;
            foreach (int y in new[] { c.Y, c.Y - 1, c.Y + 1 })
            {
                if (!BoardCells.InBounds(x, y) || gameBoard.GetPieceAt(x, y) != a || PieceRules.IsBlockedFor(Cells, c, x, y)) continue;
                hitY = y;
                break;
            }
            if (!hitY.HasValue) continue;

            Vector2Int at = new Vector2Int(x, hitY.Value);
            int fromX = c.X;
            Debug.Log($"{TurnEndAction.SideName(c.player)}の{HandUIManager.GetJapaneseName(c.type)}がカウンター！ {TurnEndAction.SideName(a.player)}の{HandUIManager.GetJapaneseName(a.type)}へ反撃");
            CounterStruck?.Invoke(new CounterStrike(c, a, at, tl.Time));
            tl.Wait(0.2f);
            bool? alive = tl.Step(c, at.x, at.y, PieceMoveStyle.Dash, 0.16f);
            if (alive == true && IsOnBoard(c))
            {
                tl.Landed(c, 3);
                if (CanPromote(c, fromX, c.X))
                {
                    if (timeStop != null) DeferPromote(c);
                    else
                    {
                        c.isPromoted = true;
                        tl.Schedule(c.UpdateVisual);
                    }
                }
            }
            tl.Wait(0.2f);
            // 反撃がさらにカウンターに阻まれたときは、その取りの攻撃が届く時刻から続ける
            if (pendingCounters.Count > 0) tl.Time = Mathf.Max(tl.Time, counterStrikeFrom);
        }
        counterStrikeFrom = 0f;
    }

    // 盾が取りを防いで割れる（Prototype の effects.js の breakShield）
    void BreakShield(GamePiece piece, GamePiece attacker, PlayerType by)
    {
        piece.hasShield = false;
        EndPhalanx(piece); // 今の決まりのファランクスは、盾が割れると終わる
        if (piece.type == PieceType.King && match != null) match.MarkKingShieldBroken(piece.player); // 棋士戦：しばらく張り直せない
        float delay = ActiveSpecial != null ? Mathf.Max(0f, ActiveSpecial.HitTime) : captureFxDelay;
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, delay + ShieldBreakFxDuration);
        string by2 = attacker != null ? $"{HandUIManager.GetJapaneseName(attacker.type)}の" : "";
        Debug.Log($"({piece.X}, {piece.Y})：{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}の盾が{by2}攻撃を防いだ！（盾は割れた）");
        ShieldBroken?.Invoke(new ShieldBreak(piece, attacker, by, delay));
    }

    // 消失：エナジー・持ち駒化なしで盤から消える（爆発など）。盾では防げない。消えたら true（割り込みで止められたら false）
    public bool VanishPiece(GamePiece piece, string reason)
    {
        if (!IsOnBoard(piece)) return false;

        // 討伐任務：防壁は HP が減る（消えたかは返さない）。防壁に守られた駒は消えない（Prototype の effects.js の vanish）
        if (PieceRules.IsWallPiece(piece.type))
        {
            HitWall(piece, reason);
            return false;
        }
        if (IsUntouchable(piece)) return false;
        if (PieceRules.IsInvincible(piece))
        {
            GuardByInvincible(piece, null); // 無敵の駒は消失しない
            return false;
        }

        // 巨人：1 回の攻撃で HP -1（0 になったら消失）。時間停止中は攻撃の予定にする（駒は盤に残す）
        if (PieceRules.IsGiant(piece))
        {
            if (timeStop != null)
            {
                DeferGiantHit(piece, PlayerType.Player1, null, reason ?? "");
                return false;
            }
            if (!HitGiant(piece, reason)) return false;
        }

        // 時間停止中：消失の予定にする（駒は灰色でその場に残り、以降はないものとして扱う）
        if (timeStop != null)
        {
            DeferDoom(piece, reason);
            return true;
        }

        PieceDefeat defeat = new PieceDefeat(piece, DefeatKind.Vanish, null, reason);
        if (IsDefeatIntercepted(defeat)) return false;

        if (reason != BoardCells.ReasonTrap || !Policy.UsesBattleMagicRules) GainMinionEnergy(defeat); // 落とし穴に落ちた駒からは、エナジーを得られない
        RemoveDefeatedPiece(defeat);
        return true;
    }

    // 討伐任務：手下が消失で倒れた・防壁が崩れた：プレイヤーが種類ごとのエナジーを得る（手下でなければ何もしない。
    // 取りの分は CapturePiece の Policy.CaptureEnergy。階層の片づけ・ボスの攻撃で消えた駒はここを通らない）
    void GainMinionEnergy(PieceDefeat defeat)
    {
        defeat.AddEnergyGained(PlayerType.Player1, AddPoint(PlayerType.Player1, Policy.MinionEnergy(defeat.Type)));
    }

    bool IsOnBoard(GamePiece piece)
    {
        if (piece == null || gameBoard == null) return false;
        if (gameBoard.GetPieceAt(piece.X, piece.Y) == piece) return true;
        // 時間停止の解除中は、予定の駒として残していた駒も盤上の駒として倒せる
        return resolvingTimeStop != null && resolvingTimeStop.IsHeld(piece);
    }

    bool IsDefeatIntercepted(PieceDefeat defeat)
    {
        // 割り込みの中で登録が増減しても大丈夫なように、写しを回す
        foreach (IPieceDefeatInterceptor interceptor in defeatInterceptors.ToArray())
        {
            if (interceptor.TryIntercept(defeat)) return true;
        }
        return false;
    }

    // 取り・消失の共通処理：初期配置の駒なら記録 → 盤から取り除く → 通知
    void RemoveDefeatedPiece(PieceDefeat defeat)
    {
        if (defeat.WasInitial)
        {
            match.RecordFallenInitial(defeat.Owner, defeat.Type, defeat.Kind);
        }
        if (gameBoard.GetPieceAt(defeat.X, defeat.Y) == defeat.Piece)
        {
            gameBoard.RemovePieceAt(defeat.X, defeat.Y);
        }
        else
        {
            // 時間停止の予定の駒（盤のデータから外してある。そのマスに今いる別の駒は消さない）
            gameBoard.DestroyDetached(defeat.Piece);
        }
        if (resolvingTimeStop != null) resolvingTimeStop.Held.Remove(defeat.Piece);
        PieceDefeated?.Invoke(defeat);
    }
}

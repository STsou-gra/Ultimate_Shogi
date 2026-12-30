using System.Collections.Generic;
using UnityEngine;

// 無敵の駒が攻撃を受け付けなかった（InvincibleGuarded の中身。演出用）
public class InvincibleGuard
{
    public readonly GamePiece Piece;    // 無敵の駒
    public readonly GamePiece Attacker; // 攻撃した駒（この駒に攻撃が返る。駒の攻撃でなければ null）
    public readonly float Delay;        // 攻撃が届くまでの秒数

    public InvincibleGuard(GamePiece piece, GamePiece attacker, float delay)
    {
        Piece = piece;
        Attacker = attacker;
        Delay = delay;
    }
}

// 超常魔法「無敵」の盤面の処理。GameSystem の続き（partial）。決まりは Match/InvincibleRules.cs。
// BoardSimulator.cs の PassThrough・SmashObstacle・ClearCell・EraseBlackHolesNearInvincible・Reflect・ExpireInvincible と同じ
//
//  ・取り・消失・押し出し・ボスの攻撃を受けない（CapturePiece・VanishPiece・SpecialContext.Push・BossEngine.HitPiece）。攻撃した駒に返る（Reflect）
//  ・移動すると、通ったマスにも攻撃が当たる（PassThrough。MovePieceCore から）。壁・防壁は一撃で壊し、炎上・落とし穴・ブラックホールは消す
//  ・攻撃のダメージが 2 倍・王将の攻撃の間隔が半分（HasInvinciblePower・AttackIntervalDivisor）
//  ・期限が来たら終わる（ExpireInvincible。炎上の鎮火と同じ所）
// ここを変えたら、BoardSimulator.cs も同じように変えること
public partial class GameSystem
{
    public const float InvincibleGuardFxDuration = 0.6f; // 攻撃をはね返してから手番が替わるまで

    // 無敵状態になった・攻撃を受け付けなかった・切れた（演出用）
    public event System.Action<GamePiece> InvincibleGiven;
    public event System.Action<InvincibleGuard> InvincibleGuarded;
    public event System.Action<GamePiece> InvincibleEnded;

    private readonly List<GamePiece> invincibleScratch = new List<GamePiece>();

    // 駒を無敵状態にする（turns ターン。発動したターンを含む。合戦将棋型は 1 ターン = 2 秒）。無敵状態にしたら true（もう無敵・火薬なら false）
    public bool GiveInvincible(GamePiece piece, int turns)
    {
        if (!IsOnBoard(piece) || PieceRules.IsInvincible(piece) || PieceRules.IsExplosive(piece.type)) return false;
        piece.invincibleUntil = Policy.BurnUntilFor(turns);
        Debug.Log($"({piece.X}, {piece.Y})：{piece.player} の{HandUIManager.GetJapaneseName(piece.type)}が無敵になった！（{turns} ターンの間、攻撃を受けず、はね返す）");
        InvincibleGiven?.Invoke(piece);
        EraseBlackHolesNearInvincible();
        return true;
    }

    // 無敵の残り（本将棋型：ターン ／ 合戦将棋型：tick。無敵でなければ 0）
    public int InvincibleRemaining(GamePiece piece)
    {
        if (!PieceRules.IsInvincible(piece)) return 0;
        return Mathf.Max(1, piece.invincibleUntil - Policy.Now + (IsRealtime ? 0 : 1));
    }

    // 無敵の駒 piece が (x, y) へ動くときに、通るマスを手前から順に攻撃する：壁・防壁を壊し、炎上・落とし穴・ブラックホールを消し、
    // 相手の駒を取る（火薬は爆発）。自分の駒には当たらない（桂馬は飛び越える）
    void PassThrough(GamePiece piece, int x, int y)
    {
        List<MatchSquare> path = InvincibleRules.Path(piece.type, piece.isPromoted, piece.X, piece.Y, x, y);
        if (path.Count == 0) return;
        float arrival = MoveArrivalDelay(piece);
        float before = captureFxDelay;
        for (int i = 0; i < path.Count; i++)
        {
            MatchSquare c = path[i];
            captureFxDelay = arrival * (i + 1) / (path.Count + 1); // 通り過ぎる時刻に合わせて倒れる
            SmashObstacle(piece, c.x, c.y);
            if (timeStop != null)
            {
                // 時間停止中：防壁への攻撃は予定になる（時間が動き出すと崩れる）
                GamePiece w = gameBoard.GetPieceAt(c.x, c.y);
                if (w != null && w.player != piece.player && PieceRules.IsWallPiece(w.type)) HitWall(w, HandUIManager.GetJapaneseName(piece.type));
            }
            ClearCell(c.x, c.y);
            GamePiece q = gameBoard.GetPieceAt(c.x, c.y);
            if (q == null || q.player == piece.player || PieceRules.IsWallPiece(q.type)) continue;
            if (PieceRules.Detonates(piece, q)) Explode(c.x, c.y, captureFxDelay);
            else CapturePiece(q, piece.player, piece);
        }
        captureFxDelay = before;
    }

    // 無敵で攻撃が強くなっている駒か（ダメージ 2 倍・間隔が半分・動くだけで体当たり。版 23 までの棋譜の再生では、強くならない）
    bool HasInvinciblePower(GamePiece piece) => PieceRules.IsInvincible(piece) && !Policy.OldInvincible;

    // 駒 piece の移動で、相手の駒 target を取る。無敵なら、HP のある巨人へのダメージが 2 倍になる（GiantDamageOf）。取れたら true
    bool CaptureByMove(GamePiece target, GamePiece piece)
    {
        if (!HasInvinciblePower(piece)) return CapturePiece(target, piece.player, piece);
        bool captured = false;
        RunAsAttack(BossHit.OfPiece(piece.type, piece.isPromoted).ByInvincible(true), () => captured = CapturePiece(target, piece.player, piece));
        return captured;
    }

    // 王将 king の攻撃の間隔を割る数（ファランクス・無敵なら半分。両方でも半分のまま）
    int AttackIntervalDivisor(GamePiece king)
    {
        return Mathf.Max(CanBash(king) ? PhalanxRules.IntervalDivisor : 1, HasInvinciblePower(king) ? InvincibleRules.IntervalDivisor : 1);
    }

    // 無敵の駒 piece が (x, y) の壁・防壁を一撃で壊す（なければ何もしない）。
    // 時間停止中は、壁はその場で壊し、防壁は HP を 1 にするだけ（攻撃は呼び出し側が予定にする）
    public void SmashObstacle(GamePiece piece, int x, int y)
    {
        string name = HandUIManager.GetJapaneseName(piece.type);
        if (Cells != null && Cells.CanHitWall(x, y))
        {
            if (timeStop != null) Cells.HitWall(x, y, MatchConfig.WallHp);
            else HitWallCell(x, y, name, null, MatchConfig.WallHp);
        }
        GamePiece w = gameBoard.GetPieceAt(x, y);
        if (w == null || w.player == piece.player || !PieceRules.IsWallPiece(w.type)) return;
        w.hp = 1;
        if (timeStop == null) HitWall(w, name);
    }

    // 無敵の駒が (x, y) を通った・入った：炎上・落とし穴を消し、範囲に (x, y) が入るブラックホールを消す
    void ClearCell(int x, int y)
    {
        if (match != null && match.BlackHoles.RemoveAll(h => h.Covers(x, y)) > 0) OnBlackHoleErased();
        if (Cells == null || Cells.IsWall(x, y) || !Cells.IsHazard(x, y)) return;
        SwallowCenter = new Vector2Int(x, y); // 消える演出（BoardCellView）は、その場で散る
        if (Cells.Swallow(x, y)) boardChangedThisStep = true;
    }

    // 無敵の駒が範囲にいるブラックホールを消す（飲み込む前に必ず呼ぶ）
    void EraseBlackHolesNearInvincible()
    {
        if (match == null || match.BlackHoles.Count == 0) return;
        if (match.BlackHoles.RemoveAll(h => HasInvincibleIn(h.x, h.y)) > 0) OnBlackHoleErased();
    }

    // (x, y) を中心としたブラックホールの範囲（5×5）に、無敵の駒がいるか（いれば、開いたとたんに消される。BlackHoleEffect）
    public bool HasInvincibleIn(int x, int y)
    {
        gameBoard.Pieces(invincibleScratch);
        foreach (GamePiece p in invincibleScratch)
        {
            if (PieceRules.IsInvincible(p) && Mathf.Abs(p.X - x) <= MatchConfig.BlackHoleRadius && Mathf.Abs(p.Y - y) <= MatchConfig.BlackHoleRadius) return true;
        }
        return false;
    }

    void OnBlackHoleErased()
    {
        boardChangedThisStep = true;
        Debug.Log("無敵の駒がブラックホールを消し飛ばした！");
    }

    // 無敵の駒 target が攻撃を受け付けず、攻撃した駒 attacker に返す：attacker が代わりに取られる（盾・カウンターは効く。attacker も無敵なら何も起きない）
    void Reflect(GamePiece target, GamePiece attacker)
    {
        bool returns = attacker != null && attacker.player != target.player && !PieceRules.IsInvincible(attacker) && IsOnBoard(attacker);
        GuardByInvincible(target, returns ? attacker : null);
        if (!returns) return;
        SpecialContext tl = ActiveSpecial;
        Vector2Int dir = tl != null ? tl.HitDirection : Vector2Int.zero;
        if (tl != null) tl.HitDirection = -dir; // 来た向きへ飛ばされる
        CapturePiece(attacker, target.player, target);
        if (tl != null) tl.HitDirection = dir;
    }

    // 攻撃を受け付けなかったことを知らせる（演出・ログ）
    void GuardByInvincible(GamePiece piece, GamePiece attacker)
    {
        float delay = ActiveSpecial != null ? Mathf.Max(0f, ActiveSpecial.HitTime) : Mathf.Max(captureFxDelay, enterCellFxDelay);
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, delay + InvincibleGuardFxDuration);
        string back = attacker != null ? $"攻撃を{HandUIManager.GetJapaneseName(attacker.type)}にはね返した" : "攻撃を受け付けない";
        Debug.Log($"({piece.X}, {piece.Y})：無敵の{HandUIManager.GetJapaneseName(piece.type)}が{back}！");
        InvincibleGuarded?.Invoke(new InvincibleGuard(piece, attacker, delay));
    }

    // 期限の来た無敵を終える（now は MatchPolicy.Now と同じ単位）
    void ExpireInvincible(int now)
    {
        gameBoard.Pieces(invincibleScratch);
        foreach (GamePiece p in invincibleScratch)
        {
            if (!PieceRules.IsInvincible(p) || p.invincibleUntil > now) continue;
            p.invincibleUntil = 0;
            boardChangedThisStep = true;
            Debug.Log($"({p.X}, {p.Y})：{HandUIManager.GetJapaneseName(p.type)}の無敵が切れた");
            InvincibleEnded?.Invoke(p);
        }
        ExpireBattleStates(now); // カウンター・落とし穴（GameSystem.BattleMagic.cs）
    }
}

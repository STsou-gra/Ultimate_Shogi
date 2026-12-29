using System.Collections.Generic;
using UnityEngine;

// ファランクス（必殺魔法）の自動行動（Prototype の src/core/turn.js の runPhalanx・phalanxAct・phalanxStrike）。
// 持ち主の手番の行動のあと・手番交代の前に、ファランクス状態の駒を盤の奥（相手の陣地側）にいる駒から順に動かす。
//  1. 1 マス前進する。盤外・破壊マス・壁・駒（味方・相手とも）で塞がっていたら前進しない。
//     炎上・落とし穴のマスなら入って消失、火薬なら爆発（SpecialContext.Step）。敵陣に入る・出ると成る
//  2. 生き残っていれば（前進したかどうかに関係なく）前方 1×3 マスの相手の駒を取る（盾は有効。相手の火薬は爆発）。壁があれば耐久を 1 減らす
// 盾が割れてもファランクス状態は続く。取られて持ち駒になると解除される（駒の GameObject ごと消える）
// 1 体の行動が終わるたびに、カウンターの反撃を処理する（槍の取りがカウンターに無効にされたら反撃される。Prototype の phalanxAct の resolveCounters）
public class PhalanxAdvance : TurnEndAction
{
    public static readonly Color PhalanxColor = SpecialMove.Hex(0xffc400);

    // 演出の長さ（MagicFx の PhalanxStep・PhalanxThrust と合わせる）
    public const float StepPause = 0.15f;  // 槍が弾んでから動き出すまで
    public const float MoveTime = 0.3f;    // 1 マス前進
    public const float ThrustTime = 0.12f; // 槍の穂先が届くまで

    public override string Title => "ファランクス";
    public override string CutInName => "ファランクス前進！";
    public override string GetCutInSub(PlayerType owner) => $"{SideName(owner)}・必殺魔法";
    public override Color Color => PhalanxColor;
    public override string GetStatusText(PlayerType owner) => $"{SideName(owner)}のファランクスが前進！";

    // owner のファランクス状態の駒が 1 体でもいれば動く。
    // 合戦将棋型では tick ごとに呼ばれるので、並べ替えた List（Pieces）は作らずに、使い回しの List で有無だけ調べる
    public override bool HasWork(GameSystem system, PlayerType owner)
    {
        GameBoard board = system != null ? system.Board : null;
        if (board == null || !Runs(system)) return false;
        board.Pieces(scratch);
        foreach (GamePiece p in scratch)
        {
            if (p != null && p.player == owner && p.hasPhalanx) return true;
        }
        return false;
    }

    // 今の決まりの合戦将棋型では、自動では動かない（王将の攻撃が強くなる。GameSystem.BashAhead）
    static bool Runs(GameSystem system) => !(system.IsRealtime && system.MagicTargetsKingOnly);

    // 今の決まりの攻撃の名前
    public const string BashName = "シールドバッシュ";

    // HasWork の作業用（メインスレッドの中だけで使う）
    private static readonly List<GamePiece> scratch = new List<GamePiece>();

    // owner のファランクス状態の駒を、盤の奥（相手の陣地側）にいる駒から順に並べる（同じ段は筋の小さい方から。Prototype の phalanxPieces）
    public static List<GamePiece> Pieces(GameBoard board, PlayerType owner)
    {
        List<GamePiece> list = new List<GamePiece>();
        foreach (GamePiece p in board.Pieces())
        {
            if (p != null && p.player == owner && p.hasPhalanx) list.Add(p);
        }
        int f = SpecialContext.Forward(owner);
        list.Sort((a, b) =>
        {
            int byRank = (b.X - a.X) * f;
            return byRank != 0 ? byRank : a.Y - b.Y;
        });
        return list;
    }

    public override void Run(TurnEndContext context)
    {
        foreach (GamePiece p in Pieces(context.Board, context.Owner))
        {
            if (!context.Timeline.IsAlive(p)) continue; // 先に動いた駒の爆発などで消えた
            if (context.GameSystem.MagicTargetsKingOnly) March(context, p);
            else Act(context, p);
            context.GameSystem.ResolveCounters(context.Timeline);
            if (context.GameSystem.IsMatchDecided()) return; // 王将を取った・巻き込んだ・ボスを倒した（勝敗は GameSystem が判定する）
        }
        context.Timeline.Wait(0.2f);
    }

    // 今の決まり（本将棋型）：目標（相手の王将 → ボス → 近い敵）へ 1 マス進み、その向きの 3 マスを 2 倍で攻撃する
    static void March(TurnEndContext context, GamePiece p)
    {
        SpecialContext tl = context.Timeline;
        GameSystem system = context.GameSystem;
        MatchSquare? goal = system.PhalanxGoal(p);
        if (!goal.HasValue) return;
        if (context.Fx != null) context.Fx.PhalanxStep(p, tl.Time);
        tl.Wait(StepPause);
        MatchSquare? to = system.PhalanxStep(p, goal.Value);
        if (to.HasValue)
        {
            Debug.Log($"{SideName(p.player)}：ファランクスの{HandUIManager.GetJapaneseName(p.type)}が ({p.X}, {p.Y}) → ({to.Value.x}, {to.Value.y}) へ進む");
            tl.Afterimage(p, PhalanxColor);
            if (tl.Step(p, to.Value.x, to.Value.y, PieceMoveStyle.Normal, MoveTime, false) != true) return;
            tl.Landed(p, 3);
        }
        system.BashCells(p, PhalanxRules.Squares(p.player, p.X, p.Y, goal.Value.x - p.X, goal.Value.y - p.Y), tl, ThrustTime);
        tl.Wait(0.2f);
    }

    // 前の決まり。駒 p の自動行動：1 マス前進（塞がっていれば前進しない）→ 前方 1×3 の相手の駒を取る
    static void Act(TurnEndContext context, GamePiece p)
    {
        SpecialContext tl = context.Timeline;
        GameSystem system = context.GameSystem;
        int f = SpecialContext.Forward(p.player);
        int fromX = p.X, fromY = p.Y;
        int tx = p.X + f, ty = p.Y;
        string name = HandUIManager.GetJapaneseName(p.type);

        if (context.Fx != null) context.Fx.PhalanxStep(p, tl.Time);
        tl.Wait(StepPause);

        GamePiece q = SpecialContext.InBounds(tx, ty) ? tl.PieceAt(tx, ty) : null;
        // 盤外・破壊マス（翼の駒は除く）・壁・駒で塞がっていれば前進しない（鳥は火薬のマスでも止まる＝爆発させない）
        // 討伐任務：ボスの前では前進しない（槍でボスを突く）
        if (SpecialContext.InBounds(tx, ty) && !tl.IsBlockedFor(p, tx, ty) && !tl.BossAt(tx, ty) && (q == null || PieceRules.Detonates(p, q)))
        {
            Debug.Log($"{TurnEndAction.SideName(p.player)}：ファランクスの{name}が ({fromX}, {fromY}) → ({tx}, {ty}) へ前進{(q != null ? "（火薬に突入！）" : "")}");
            tl.Afterimage(p, PhalanxColor);
            bool? alive = tl.Step(p, tx, ty, PieceMoveStyle.Normal, MoveTime, false);
            if (alive != true) return; // 炎上・落とし穴・火薬で消失した
            tl.Landed(p, 3);
            // 敵陣に入る・出ると成る（Prototype の tryPromote。自動で成る）
            if (system.CanPromote(p, fromX, p.X))
            {
                p.isPromoted = true;
                tl.Schedule(p.UpdateVisual);
            }
        }
        else
        {
            Debug.Log($"{TurnEndAction.SideName(p.player)}：ファランクスの{name}（({fromX}, {fromY})）は前が塞がっていて前進できない");
            if (tl.Fx != null) tl.Fx.Bump(p, new Vector2Int(f, 0), tl.Time);
            tl.Wait(0.14f);
        }
        Strike(context, p);
    }

    // ファランクスの槍：前方 1×3 の相手の駒を取る（盾は有効。火薬は爆発）
    static void Strike(TurnEndContext context, GamePiece p)
    {
        SpecialContext tl = context.Timeline;
        // 討伐任務：前方 1×3 にボスがいれば槍のダメージ
        if (MagicKit.FrontHasBoss(context.Board, p))
        {
            if (context.Fx != null) context.Fx.PhalanxThrust(p, new List<GamePiece>(), tl.Time);
            context.GameSystem.HitBossCells(MagicKit.FrontSquares(context.Board, p), BossHit.Phalanx);
        }
        List<GamePiece> targets = MagicKit.FrontEnemies(context.Board, p);
        if (targets.Count == 0 && !MagicKit.FrontHasWall(context.Board, p)) return;

        if (context.Fx != null) context.Fx.PhalanxThrust(p, targets, tl.Time);
        tl.Wait(ThrustTime);

        int f = SpecialContext.Forward(p.player);
        foreach (GamePiece q in targets)
        {
            if (!tl.IsAlive(q) || SpecialContext.IsExplosive(q)) continue;
            string name = HandUIManager.GetJapaneseName(q.type);
            int qx = q.X, qy = q.Y;
            if (tl.Capture(q, new Vector2Int(f, q.Y - p.Y), p))
            {
                Debug.Log($"({qx}, {qy})：{q.player} の{name}をファランクスの槍で取った！");
            }
        }
        foreach (GamePiece q in targets)
        {
            if (tl.IsAlive(q) && SpecialContext.IsExplosive(q)) tl.Explode(q.X, q.Y);
        }
        // 前方 1×3 の壁も突く（爆発に巻き込まれて自分が消えたら突かない）
        if (tl.IsAlive(p)) tl.HitWalls(MagicKit.FrontSquares(context.Board, p), "ファランクスの槍");
        tl.Wait(0.2f);
    }
}

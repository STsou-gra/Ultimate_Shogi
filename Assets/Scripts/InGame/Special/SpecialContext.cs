using System.Collections.Generic;
using UnityEngine;

// 必殺技 1 回分の実行環境（Prototype の src/core/context.js の、必殺技が使う部分）。
//
// 盤面のデータはその場ですぐに変わり、演出は「発動からの秒数」Time に合わせて SpecialMoveFx が後から再生する。
// 技は Step・Capture・Push などを順に呼ぶだけでよい（呼ぶたびに Time が進み、演出の順番がそろう）。
// 駒を倒すのは必ず GameSystem.CapturePiece（取り）/ VanishPiece（消失）/ Explode を通す（このクラスもそれを呼ぶ）
public class SpecialContext
{
    // 周りの駒 1 つ分（Neighbors の結果）
    public struct Neighbor
    {
        public GamePiece Piece;
        public int DX; // 発動駒から見た向き（Unity の X ＝ 段）
        public int DY; // 〃（Unity の Y ＝ 筋）
    }

    public GameSystem GameSystem { get; }
    public GameBoard Board { get; }
    public GamePiece Caster { get; }
    public PlayerType Owner { get; }
    public SpecialMoveFx Fx { get; }          // 演出（null なら演出なしで盤面だけ変える）

    // 対象を選ぶ技で選んだマス（選ばない技は null）
    public Vector2Int? Target { get; set; }

    // 演出の時刻（発動からの秒数）。Step・Wait などで進む。
    // いくつかの駒を同時に動かすときは、開始時刻に戻してから 1 つずつ処理する（金剛衝）
    public float Time { get; set; }

    // 次に倒される駒の演出用（SpecialMoveFx が GameSystem.PieceDefeated で読む）
    public float HitTime { get; internal set; }          // 倒される瞬間
    public Vector2Int HitDirection { get; internal set; } // 飛ばされる向き（(0,0) ならその場で落ちて消える）

    public SpecialContext(GameSystem system, GameBoard board, GamePiece caster, SpecialMoveFx fx)
    {
        GameSystem = system;
        Board = board;
        Caster = caster;
        Owner = caster != null ? caster.player : PlayerType.Player1;
        Fx = fx;
    }

    // 発動する駒がない行動（魔法スキル）の時間軸。Caster は null
    public SpecialContext(GameSystem system, GameBoard board, PlayerType owner, SpecialMoveFx fx)
    {
        GameSystem = system;
        Board = board;
        Caster = null;
        Owner = owner;
        Fx = fx;
    }

    // ------------------------------------------------------------
    //  盤面を見る（判定だけ。CanUse・GetTargets からも使う）
    // ------------------------------------------------------------
    public BoardCells Cells => Board.Cells;

    // 前方（Unity の盤は X が段。Player1 は +X へ進む）
    public static int Forward(PlayerType player)
    {
        return player == PlayerType.Player1 ? 1 : -1;
    }

    public static bool InBounds(int x, int y) => BoardCells.InBounds(x, y);
    public GamePiece PieceAt(int x, int y) => Board.GetPieceAt(x, y);
    public bool IsBroken(int x, int y) => Cells != null && Cells.IsBroken(x, y);
    public bool IsWall(int x, int y) => Cells != null && Cells.IsWall(x, y);       // 壁（通常魔法「壁」）
    public bool IsBlocked(int x, int y) => Cells != null && Cells.IsBlocked(x, y); // 入れない・通れない（破壊マス・壁）
    public bool IsHazard(int x, int y) => Cells != null && Cells.IsHazard(x, y); // 炎上・落とし穴（入ると消失）
    public static bool IsExplosive(GamePiece q) => q != null && PieceRules.IsExplosive(q.type);
    // 駒ごとのマスの効果（翼状態の駒は破壊マスにも入れて、炎上・落とし穴で消失しない。PieceRules の翼状態の判定）
    public bool IsBlockedFor(GamePiece p, int x, int y) => PieceRules.IsBlockedFor(Cells, p, x, y); // 入れない・通れない（破壊マス・壁）
    public bool IsHazardFor(GamePiece p, int x, int y) => PieceRules.IsHazardFor(Cells, p, x, y);   // 入ると消失（炎上・落とし穴）

    // 駒がまだ盤上にいるか
    public bool IsAlive(GamePiece p)
    {
        return p != null && Board.GetPieceAt(p.X, p.Y) == p;
    }

    // 駒 p が (x, y) に入れるか：破壊マス・壁のマス以外の 空き / 相手の駒 / 火薬（Prototype の board.js の canLandOn）。
    // 翼状態の駒は破壊マスにも入れる。鳥は味方の火薬には入れない
    public bool CanLandOn(GamePiece p, int x, int y)
    {
        if (InBounds(x, y) && CanAttackWall(p, x, y)) return true; // 壁のマス：入れないが、攻撃として選べる（元のマスに残る）
        if (!InBounds(x, y) || IsBlockedFor(p, x, y)) return false;
        if (BossAt(x, y)) return true; // 討伐任務：ボスのマスにも入れる（入ると攻撃して跳ね返る）
        if (Board.IsShieldedTarget(p, x, y)) return false; // 討伐任務：防壁に守られた相手の駒のマスには入れない
        return PieceRules.CanLandOn(p, PieceAt(x, y));
    }

    // 討伐任務：(x, y) がボスのマスか
    public bool BossAt(int x, int y) => GameSystem != null && GameSystem.BossAt(x, y);

    // 討伐任務：駒が防壁か・(x, y) の駒が防壁に守られているか（守られた駒はプレイヤーの攻撃を受けない）
    public static bool IsWallPiece(GamePiece q) => q != null && PieceRules.IsWallPiece(q.type);
    public bool IsShieldedByWall(int x, int y) => Board != null && Board.IsShieldedByWall(x, y);

    // 討伐任務：範囲 cells がボスに重なれば、この必殺技・魔法で 1 回だけダメージを与える（Prototype の ctx.hitBoss）。当てたら true
    public bool HitBoss(IEnumerable<Vector2Int> cells)
    {
        return GameSystem != null && GameSystem.EffectHitBoss(cells);
    }

    // 攻撃できる壁か（魔法「壁」。版 7 までの棋譜では壊れないので false）・駒 p が (x, y) の壁へ動いて攻撃できるか
    public bool CanHitWall(int x, int y) => Cells != null && Cells.CanHitWall(x, y);
    public bool CanAttackWall(GamePiece p, int x, int y) => PieceRules.CanAttackWall(Cells, p, x, y);

    // 範囲 cells の壁を、今の時刻 Time に 1 回ずつ攻撃する（敵味方問わず耐久 -1）。1 つでも当たったら true
    public bool HitWalls(IEnumerable<Vector2Int> cells, string by)
    {
        return GameSystem != null && GameSystem.HitWallCells(cells, by, Mathf.Max(0f, Time));
    }

    // 周囲 8 マスの駒
    public List<Neighbor> Neighbors(GamePiece p)
    {
        List<Neighbor> result = new List<Neighbor>();
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                GamePiece q = PieceAt(p.X + dx, p.Y + dy);
                if (q == null || q == p || result.Exists(n => n.Piece == q)) continue; // 巨人は最初に見つかったマスで 1 回だけ
                result.Add(new Neighbor { Piece = q, DX = dx, DY = dy });
            }
        }
        return result;
    }

    // ------------------------------------------------------------
    //  時間・演出
    // ------------------------------------------------------------

    // 次に倒される駒の演出を、今の時刻 Time・向き dir にする（時間停止の解除で、予定をまとめて処理するときに使う）
    public void MarkHit(Vector2Int dir)
    {
        HitTime = Time;
        HitDirection = dir;
    }

    // 演出を sec 秒待つ（このあとの演出・取りの見た目が遅れる）
    public void Wait(float sec)
    {
        if (sec > 0f) Time += sec;
    }

    // 今の時刻 Time に action を行う（演出がなければすぐ行う）
    public void Schedule(System.Action action)
    {
        if (action == null) return;
        if (Fx != null) Fx.At(Time, action);
        else action();
    }

    // 今の時刻 Time に、盤面を変える action（マスの破壊・炎上・落とし穴の設置・時間停止の開始など）を行う。
    // 本将棋型は演出の時刻に合わせて行う（手番の交代は演出が終わるまで待つ）。
    // 合戦将棋型は演出を待たずに進むので、結果がフレームの時間に左右されないように、すぐ行う（Prototype と同じく盤面はすぐ変わる）
    public void ScheduleState(System.Action action)
    {
        if (action == null) return;
        if (GameSystem != null && GameSystem.AppliesStateImmediately) action();
        else Schedule(action);
    }

    // 残像（Prototype の ghost）
    public void Afterimage(GamePiece p, Color color)
    {
        if (Fx != null) Fx.Afterimage(p, color, Time);
    }

    // 着地の衝撃（Prototype の landed）
    public void Landed(GamePiece p, int power)
    {
        if (Fx != null) Fx.Landed(p, power, Time);
    }

    // ------------------------------------------------------------
    //  盤面を変える
    // ------------------------------------------------------------

    // 駒 p を (tx, ty) へ動かす（Prototype の play.js の stepPiece）。duration 秒かけて動く見た目にする。
    //  ・移動先の相手の駒は取る（CapturePiece）
    //  ・移動先が火薬なら重なった瞬間に爆発する（王将以外の p も吹き飛ぶ。鳥は爆発させずに火薬を取る：PieceRules.Detonates）
    //  ・炎上・落とし穴のマスなら消失する（EnterCell。翼状態の駒は消失しない）
    //  ・壁のマスなら、壁を攻撃して元のマスに残る（null）
    //  ・討伐任務：ボスのマスなら、攻撃して元のマスに残る（null）。必殺技・魔法の効果の途中（viaEffect）ならその技のダメージで 1 回だけ、
    //    それ以外（押し出された駒・アンデッドの移動など）は駒の種類のダメージ
    // 戻り値: 移動先に入れたら true / 消失したら false / 取りが防がれて元のマスに残ったら null
    public bool? Step(GamePiece p, int tx, int ty, PieceMoveStyle style, float duration, bool viaEffect = true)
    {
        if (!IsAlive(p) || !InBounds(tx, ty)) return false;
        GamePiece target = PieceAt(tx, ty);
        Vector2Int dir = new Vector2Int(System.Math.Sign(tx - p.X), System.Math.Sign(ty - p.Y));
        float arrive = Time + duration;
        if (BossAt(tx, ty))
        {
            if (Fx != null) Fx.Bump(p, dir, Time);
            Time = arrive;
            HitTime = arrive;
            HitDirection = dir;
            GameSystem.AttackBossByStep(p, tx, ty, viaEffect);
            return null;
        }
        if (PieceRules.IsInvincible(p))
        {
            // 無敵の駒：壁・防壁は一撃で壊して入る（時間停止中の防壁だけは、下で攻撃の予定にして元のマスに残る）
            HitTime = arrive;
            HitDirection = dir;
            GameSystem.SmashObstacle(p, tx, ty);
            target = PieceAt(tx, ty);
        }
        if (IsWall(tx, ty))
        {
            // 壁へ入ろうとした → 壁を攻撃して（耐久 -1）、元のマスに残る
            if (Fx != null) Fx.Bump(p, dir, Time);
            Time = arrive;
            HitTime = arrive;
            HitDirection = dir;
            GameSystem.HitWallCell(tx, ty, HandUIManager.GetJapaneseName(p.type));
            return null;
        }
        if (target != null && target != p && target.player != p.player && IsWallPiece(target))
        {
            // 討伐任務：防壁へ入ろうとした → 防壁を攻撃して（HP -1）、元のマスに残る（Prototype の play.js の attackWall）
            if (Fx != null) Fx.Bump(p, dir, Time);
            Time = arrive;
            HitTime = arrive;
            HitDirection = dir;
            GameSystem.HitWall(target, HandUIManager.GetJapaneseName(p.type));
            return null;
        }
        GameSystem.RecordTimeStopMove(p, tx, ty); // 時間停止中は 1 マスごとの移動を記録する（盾で押し戻すときに使う）

        if (target != null && target != p)
        {
            if (PieceRules.Detonates(p, target))
            {
                // 火薬のマスに重なった → 即爆発（爆発の演出が p を火薬のマスまで運ぶ）
                if (Fx != null) Fx.MovePiece(p, tx, ty, style, duration, Time);
                GameSystem.Explode(tx, ty, arrive, p, arriving: p);
                Time = arrive;
                if (!IsAlive(p)) return false;
                if (Board.HasPieceAt(tx, ty)) return null;
                MoveData(p, tx, ty);
                GameSystem.BlastKing(p);
                return EnterCell(p, tx, ty);
            }

            HitTime = arrive;
            HitDirection = dir;
            if (!GameSystem.CapturePiece(target, p.player, p))
            {
                // 取りが防がれた（盾など）：ぶつかって元のマスへ戻る。無敵の駒を攻撃したら、はね返されて自分が倒れることがある
                if (Fx != null && IsAlive(p)) Fx.Bump(p, dir, Time);
                Time = arrive;
                return IsAlive(p) ? (bool?)null : false;
            }
        }

        MoveData(p, tx, ty);
        if (Fx != null) Fx.MovePiece(p, tx, ty, style, duration, Time);
        else p.MoveTo(GameHelper.CalcPanelLocation(tx, ty));
        Time = arrive;
        return EnterCell(p, tx, ty);
    }

    // 相手の駒 target を取る（CapturePiece）。dir は飛ばされる向き（演出用）。attacker は取ろうとした駒（省略すると Caster）。
    // 取れたら true（盾で防がれたら false）
    // ranged は遠くからの攻撃か（GameSystem.CapturePiece）
    public bool Capture(GamePiece target, Vector2Int dir, GamePiece attacker = null, bool ranged = false)
    {
        if (!IsAlive(target)) return false;
        HitTime = Time;
        HitDirection = dir;
        return GameSystem.CapturePiece(target, Owner, attacker != null ? attacker : Caster, ranged);
    }

    // 駒 q を消失させる（VanishPiece。エナジー・持ち駒化なし。盾では防げない）。dir は飛ばされる向き（演出用。(0,0) ならその場で消える）。
    // 隕石・破壊砲など。火薬もこれで消すと爆発しない。消えたら true
    public bool Vanish(GamePiece q, string reason, Vector2Int dir)
    {
        if (!IsAlive(q)) return false;
        HitTime = Time;
        HitDirection = dir;
        return GameSystem.VanishPiece(q, reason);
    }

    // (x, y) の火薬を爆発させる（爆発の演出は今の時刻から）
    public void Explode(int x, int y)
    {
        GameSystem.Explode(x, y, Time);
    }

    // 駒 q を (dx, dy) へ 1 マス押し出す（Prototype の play.js の pushPiece。金剛衝）。
    //  盤外 … 取り（持ち駒になる。火薬は持ち駒にならない）
    //  空き・火薬 … そのマスへ動く（炎上・落とし穴なら消失、火薬なら爆発）。翼状態の駒は破壊マスへも押し出される
    //  駒・破壊マス・壁 … ぶつかって止まる（鳥は火薬のマスでも止まる＝爆発させない）
    public void Push(GamePiece q, int dx, int dy)
    {
        if (!IsAlive(q)) return;
        int tx = q.X + dx;
        int ty = q.Y + dy;
        Vector2Int dir = new Vector2Int(dx, dy);

        if (PieceRules.IsGiant(q))
        {
            // 巨人は押せない：1 回の攻撃になる（Prototype の play.js の pushPiece）
            if (!Capture(q, dir) && Fx != null && IsAlive(q)) Fx.Bump(q, dir, Time);
            return;
        }

        if (IsWallPiece(q))
        {
            // 防壁は押せない：HP が減る（残れば、ぶつかった演出）
            HitTime = Time;
            HitDirection = dir;
            GameSystem.HitWall(q, Caster != null ? HandUIManager.GetJapaneseName(Caster.type) : null);
            if (Fx != null && IsAlive(q)) Fx.Bump(q, dir, Time);
            return;
        }
        if (IsShieldedByWall(q.X, q.Y)) return; // 防壁に守られた駒には効かない

        if (PieceRules.IsCountering(q))
        {
            Capture(q, dir); // カウンター状態の駒は押し出されず、反撃する
            if (Fx != null && IsAlive(q)) Fx.Bump(q, dir, Time);
            return;
        }

        if (!InBounds(tx, ty))
        {
            if (!Capture(q, dir) && Fx != null) Fx.Bump(q, dir, Time);
            return;
        }

        if (PieceRules.IsInvincible(q)) return; // 無敵の駒は押し出されない

        GamePiece d = PieceAt(tx, ty);
        if (!IsBlockedFor(q, tx, ty) && (d == null || PieceRules.Detonates(q, d)))
        {
            Afterimage(q, SpecialMove.Hex(0xffd54a));
            Step(q, tx, ty, PieceMoveStyle.Dash, 0.14f, false); // ボスのマスへ押されたら、押された駒の種類のダメージ
            return;
        }

        if (Fx != null) Fx.Bump(q, dir, Time); // 押し出し先が塞がっている
    }

    // 駒 p を (tx, ty) へ瞬間移動させる（Prototype の play.js の warpPiece。魔法「ワープ」）。盤面のデータだけ動かす（見た目は呼び出し側）。
    // 移動ではないので、取り・成り・移動回数（必殺技のチャージ）は起こらず、時間停止の移動の記録にも残さない。
    // 移動先は空きマスであること（入ったマスの効果 EnterCell は通常どおり）。そのマスに残れたら true
    public bool Teleport(GamePiece p, int tx, int ty)
    {
        if (!IsAlive(p) || !InBounds(tx, ty) || Board.HasPieceAt(tx, ty)) return false;
        MoveData(p, tx, ty);
        return EnterCell(p, tx, ty);
    }

    // 盤面のデータだけ動かす（見た目は呼び出し側）
    void MoveData(GamePiece p, int tx, int ty)
    {
        Board.UpdateBoardData(p.X, p.Y, tx, ty);
        p.X = tx;
        p.Y = ty;
    }

    // マスの効果（炎上・落とし穴で消失）。残れたら true
    bool EnterCell(GamePiece p, int x, int y)
    {
        HitTime = Time;
        HitDirection = Vector2Int.zero;
        return GameSystem.EnterCell(p, x, y);
    }
}

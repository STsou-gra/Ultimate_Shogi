using System.Collections.Generic;

// 盤面のスナップショット（BoardSnapshot）に行動（MatchAction）を当てはめるシミュレーション（演出なし。Prototype の applyTurn の一部）。
// GameObject に依存しないので、CPU の先読み・棋譜の再生・照合に使える。判定・処理は GameSystem と同じにしている：
//
//  合法手（LegalActions・CanApply）
//    移動 … BaseMoveRule（駒の動き・破壊マス・通り道の駒／破壊・炎上・落とし穴・自分の駒）と成りの選び方（IsPromoteChoiceAllowed）
//    打つ … 持ち駒を打つルール（空きマス・破壊／落とし穴・行き所のない駒・二歩・序盤の敵陣・打ち歩詰め・時間停止の予定のマス）
//    狙撃 … 王将以外の相手の駒／錬成 … エナジー／解除 … 時間停止を発動したプレイヤー
//    必殺技・魔法 … スナップショットを作った局面で GameSystem が出した合法手（skillActions）だけ。行動を当てはめたあとは分からない
//  当てはめる（Apply）：移動・打つ・狙撃・錬成
//    取り（取られた側が駒の価値の全額、取った側が半分のエナジー・持ち駒になる）、盾（取りを 1 回防いで割れる。移動した駒は元のマスに残る）、
//    カウンター（盾より先に取りを 1 回無効にし、攻撃した駒が前方 1×3 にいれば行動の終わりに反撃して取る。ResolveCounters）、
//    アンデッド（取られると成仏＝消失）、火薬（入ると 3×3 が爆発。王将は残る）、マスの状態（炎上・落とし穴に入ると消失・落とし穴は消える）、
//    成り、移動回数（必殺技のチャージ）、倒された初期配置の駒の記録、王将が全部いなくなったら終局、
//    手番の交代（2回行動なら続く。後手の手番の終わりに期限の来た炎上を鎮火、手番の始まりにエナジー +1）
//
//
// スナップショットが skillsKnown（GameSystem.CaptureSnapshot が必殺技・魔法の種類を入れたもの）なら、さらに（BoardSimulator.Skills.cs）：
//    必殺技・魔法の合法手と効果（6 つの必殺技・14 の魔法）、手番交代の前の自動行動（ファランクス・アンデッド・世界の終わり）、
//    超常魔法の解放、手番の始まりの詰み。乱数（天変地異・世界の終わり・アンデッド）はスナップショットの rngSeed・rngState の GameRng
//
// シミュレーションしないこと：千日手（局面の記録がないので）。
// 時間停止中の行動は、Apply では当てはめない。CPU の先読み（ApplyForSearch）だけ、効果を予定にせずすぐ起こす近似で当てはめる。
//
// 合戦将棋型（BoardSnapshot.IsRealtime）は手番がない：行動は MatchAction.owner のプレイヤーのもの（どちらの席も行動でき、手番は交代しない）。
// 時間は Tick で進める（BoardSimulator.Realtime.cs）
public static partial class BoardSimulator
{
    // 当てはめられる行動の種類か（必殺技・魔法・解除は skillsKnown のスナップショットだけ）
    public static bool CanSimulate(MatchActionType type)
    {
        return type == MatchActionType.Move || type == MatchActionType.Drop || type == MatchActionType.Snipe || type == MatchActionType.Forge;
    }

    public static bool CanSimulate(BoardSnapshot s, MatchActionType type)
    {
        return CanSimulate(type) || (s.skillsKnown && type != MatchActionType.ReleaseTimeStop);
    }

    // side の手番の終わりに、シミュレーションしない自動行動が起きるかもしれないか
    // （skillsKnown のスナップショットはファランクス・アンデッド・世界の終わりもシミュレーションするので false）
    public static bool HasUnsimulatedTurnEnd(BoardSnapshot s, PlayerType side)
    {
        if (s.skillsKnown) return false;
        foreach (SnapshotPiece p in s.pieces)
        {
            if (p.Owner == side && (p.phalanx || p.undead)) return true;
        }
        foreach (SnapshotPlayer p in s.players)
        {
            if (p.worldEndSince >= 0) return true;
        }
        return false;
    }

    // ------------------------------------------------------------
    //  合法手
    // ------------------------------------------------------------

    // player が選べる行動をすべて返す（GameSystem.LegalActions と同じ並び。手番でない・終局なら空）。
    // 合戦将棋型はどちらの席でも返し（相手の時間停止中は空）、どの行動にも owner が付く（Prototype の legalActions）
    public static List<MatchAction> LegalActions(BoardSnapshot s, PlayerType player)
    {
        List<MatchAction> res = new List<MatchAction>();
        if (s.gameOver) return res;
        if (!s.IsPlayerSeat(player)) return res; // 討伐任務：後手の席はボス（行動できない）
        if (s.IsRealtime)
        {
            if (s.timeStopped && s.timeStopOwner != (int)player) return res;
        }
        else if (player != s.Current) return res;

        // 棋士戦 EX-HARD の援軍：打つまでは、援軍の駒を打つ手だけ（BoardSimulator.Kishi.cs）
        if (s.reinforce >= 0 && player == ReinforceSide)
        {
            PieceType rt = (PieceType)s.reinforce;
            for (int x = 0; x < BoardCells.Size; x++)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    if (CanReinforceDropTo(s, rt, x, y)) res.Add(MatchAction.Drop(rt, new UnityEngine.Vector2Int(x, y)));
                }
            }
            return res;
        }

        // 盤上の駒（盤の添字の順）
        SnapshotPiece[] grid = s.Grid;
        for (int i = 0; i < grid.Length; i++)
        {
            SnapshotPiece p = grid[i];
            if (p == null || p.Owner != player || !BoardSnapshot.IsAnchor(p, i)) continue; // 巨人は中央のマスで 1 回だけ
            if (IsCoolingDown(s, p)) continue; // 合戦将棋型：動いたばかりの駒は移動・狙撃・必殺技ができない
            MatchSquare from = new MatchSquare(p.x, p.y);

            if (!p.undead && !p.frozen)
            {
                for (int x = 0; x < BoardCells.Size; x++)
                {
                    for (int y = 0; y < BoardCells.Size; y++)
                    {
                        if (!CanMoveTo(s, p, x, y)) continue;
                        if (IsPromoteChoiceAllowed(s, p, x, y, false)) res.Add(Move(from, x, y, false));
                        if (HasSideBash(s, p, x, y)) res.Add(MatchAction.Move(new UnityEngine.Vector2Int(p.x, p.y), new UnityEngine.Vector2Int(x, y), false, true));
                        if (IsPromoteChoiceAllowed(s, p, x, y, true)) res.Add(Move(from, x, y, true));
                    }
                }
            }
            if (PieceRules.IsSniper(p.type) && CanSnipeWith(s, p))
            {
                foreach (MatchSquare t in SnipeTargets(s, p)) res.Add(Snipe(from, t));
            }
            if (s.skillsKnown) AddSpecialActions(s, res, p);
            else if (s.skillActionsKnown)
            {
                foreach (MatchAction a in s.skillActions)
                {
                    if (a.type == MatchActionType.Special && a.from == from) res.Add(a.Clone());
                }
            }
        }

        // 持ち駒
        foreach (PieceType type in PieceRules.HandOrder)
        {
            if (s.HandCount(player, type) <= 0) continue;
            for (int x = 0; x < BoardCells.Size; x++)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    if (CanDropTo(s, player, type, x, y)) res.Add(MatchAction.Drop(type, new UnityEngine.Vector2Int(x, y)));
                }
            }
        }

        // 魔法
        if (s.skillsKnown) AddMagicActions(s, res, player);
        else if (s.skillActionsKnown)
        {
            foreach (MatchAction a in s.skillActions)
            {
                if (a.type == MatchActionType.Magic) res.Add(a.Clone());
            }
        }

        // 錬成（同じ駒のレシピは 1 つ目だけ）
        HashSet<PieceType> seen = new HashSet<PieceType>();
        foreach (SnapshotRecipe r in s.recipes)
        {
            if (r == null || !r.IsFor(player) || !seen.Add(r.piece)) continue;
            if (CanForge(s, player, r)) res.Add(MatchAction.Forge(r.piece));
        }

        // 停止世界の解除
        if (CanRelease(s, player)) res.Add(MatchAction.ReleaseTimeStop());

        // 合戦将棋型：行動するプレイヤーを付ける
        if (s.IsRealtime)
        {
            foreach (MatchAction a in res) a.owner = (int)player;
            // 王将だけ操作の停止世界の間は、王将の行動・魔法・錬成・解除だけ
            if (s.timeStopped && KingOnly(s)) res.RemoveAll(a => IsBlockedInKingOnlyTimeStop(s, a));
        }
        return res;
    }

    static MatchAction Move(MatchSquare from, int x, int y, bool promote)
    {
        return new MatchAction { type = MatchActionType.Move, from = from, to = new MatchSquare(x, y), promote = promote };
    }

    static MatchAction Snipe(MatchSquare from, MatchSquare target)
    {
        MatchAction a = new MatchAction { type = MatchActionType.Snipe, from = from };
        a.targets.Add(target);
        return a;
    }

    // その行動を当てはめられる（合法な）か。必殺技・魔法は skillActions にあるか
    public static bool CanApply(BoardSnapshot s, MatchAction a)
    {
        return CanApply(s, a, out _);
    }

    public static bool CanApply(BoardSnapshot s, MatchAction a, out string reason)
    {
        reason = null;
        if (a == null) { reason = "行動がありません"; return false; }
        if (s.gameOver) { reason = "対局は終わっています"; return false; }
        PlayerType? actor = ActorOf(s, a);
        if (!actor.HasValue) { reason = "手番のプレイヤーの行動ではありません"; return false; }
        PlayerType me = actor.Value;
        if (!s.IsPlayerSeat(me)) { reason = "ボスの席は行動できません"; return false; }
        if (s.timeStopped && s.timeStopOwner != (int)me) { reason = "相手の時間停止中は動けません"; return false; }
        if (IsBlockedInKingOnlyTimeStop(s, a)) { reason = "時間停止中に動けるのは王将だけです"; return false; }
        reason = ReinforceBlockReason(s, me, a); // 棋士戦 EX-HARD：援軍を先に打つ
        if (reason != null) return false;

        switch (a.type)
        {
            case MatchActionType.Move:
            {
                SnapshotPiece p = OwnPieceAt(s, a.from, me);
                if (p == null) reason = "動かす自分の駒がありません";
                else if (p.undead) reason = "アンデッドは操作できません";
                else if (p.frozen) reason = "この駒はもう動かせない";
                else if (IsCoolingDown(s, p)) reason = "まだ動けない駒です";
                else if (a.bash && !CanBash(s, p)) reason = "ファランクス状態の王将ではありません";
                else if (!a.to.IsOnBoard || !CanMoveTo(s, p, a.to.x, a.to.y)) reason = "そこには移動できません";
                else if (!IsPromoteChoiceAllowed(s, p, a.to.x, a.to.y, a.promote)) reason = a.promote ? "成れません" : "成らないと行き所がなくなります";
                break;
            }
            case MatchActionType.Drop:
                if (s.HandCount(me, a.piece) <= 0) reason = "その駒は持ち駒にありません";
                else if (!a.to.IsOnBoard || !CanDropTo(s, me, a.piece, a.to.x, a.to.y)) reason = "そこには配置できません";
                break;
            case MatchActionType.Snipe:
            {
                SnapshotPiece p = OwnPieceAt(s, a.from, me);
                if (p == null || !PieceRules.IsSniper(p.type)) reason = "狙撃する自分の狙撃手がありません";
                else if (IsCoolingDown(s, p)) reason = "動いたばかりの駒です";
                else if (!CanSnipeWith(s, p)) reason = "今は狙撃できません";
                else if (a.TargetCount != 1 || !SnipeTargets(s, p).Contains(a.Target)) reason = "そこは狙撃できません";
                break;
            }
            case MatchActionType.Special:
                if (s.skillsKnown) reason = SpecialReason(s, a, me);
                else if (!s.skillActionsKnown) reason = "この局面の必殺技・魔法の合法手は分かりません（スナップショットを作った局面だけ）";
                else if (!ContainsKey(s.skillActions, a.Key)) reason = "今は使えません";
                break;
            case MatchActionType.Magic:
                if (s.skillsKnown) reason = MagicReason(s, a, me);
                else if (!s.skillActionsKnown) reason = "この局面の必殺技・魔法の合法手は分かりません（スナップショットを作った局面だけ）";
                else if (!ContainsKey(s.skillActions, a.Key)) reason = "今は使えません";
                break;
            case MatchActionType.Forge:
            {
                SnapshotRecipe r = FindRecipe(s, me, a.piece);
                if (r == null) reason = "錬成できない駒です";
                else if (!CanForge(s, me, r)) reason = s.online ? "オンライン対戦ではまだ使えません" : "エナジーが足りない";
                break;
            }
            case MatchActionType.ReleaseTimeStop:
                if (!CanRelease(s, me)) reason = "今は解除できません";
                break;
            default:
                reason = "知らない行動です";
                break;
        }
        return reason == null;
    }

    static bool ContainsKey(List<MatchAction> list, string key)
    {
        foreach (MatchAction a in list)
        {
            if (a.Key == key) return true;
        }
        return false;
    }

    static SnapshotPiece OwnPieceAt(BoardSnapshot s, MatchSquare sq, PlayerType me)
    {
        if (!sq.IsOnBoard) return null;
        SnapshotPiece p = s.At(sq.x, sq.y);
        return p != null && p.Owner == me ? p : null;
    }

    // 駒 p が (x, y) へ動けるか（BaseMoveRule と同じ）
    public static bool CanMoveTo(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        if (!BoardCells.InBounds(x, y)) return false;
        if (p.IsGiant) return GiantRules.IsInReach(p.type, p.Owner, p.x, p.y, x, y) && GiantMoves(s, p).Contains(new MatchSquare(x, y)); // 巨人・ボスの駒（移動先は動く向きの先頭のマス）
        // 駒の動き（GamePiece.CanMove：破壊マス・壁には行けない。翼状態の駒は破壊マスには行ける）。
        // 壁のマスは、攻撃として選べる（GamePiece.CanAttackWall。耐久が 1 減り、元のマスへ跳ね返る）
        bool wall = s.CanAttackWall(p, x, y);
        if (!wall && s.IsBlockedFor(p, x, y)) return false;
        if (!p.CanMoveByReach(x - p.x, y - p.y)) return false;
        // 通り道（桂馬以外）：途中の駒・破壊マス・壁・炎上・落とし穴（翼の駒は壁以外と火薬を通り抜ける。無敵の駒は IsPathBlocked）
        if (!InvincibleRules.Jumps(p.type, p.promoted) && IsPathBlocked(s.Grid, s, p, p.x, p.y, x, y)) return false;
        if (wall) return true;
        // 討伐任務：ボスのマスには入れる（入ると攻撃して跳ね返る）
        if (s.BossAt(x, y)) return true;
        // 移動先：空き・相手の駒・火薬（自分の火薬にも入れる。鳥は味方の火薬には入れない。PieceRules.CanLandOn）
        SnapshotPiece target = s.At(x, y);
        if (target == p) return false;
        // 討伐任務：防壁に守られた相手の駒のマスには入れない（防壁そのもののマスは攻撃として選べる）
        if (target != null && target.owner != p.owner && !BoardSnapshot.Detonates(p, target) && s.IsShieldedByWall(x, y)) return false;
        return target == null || target.owner != p.owner || BoardSnapshot.Detonates(p, target);
    }

    // 巨人 p の移動先（GameSystem.GiantMoves と同じ。GiantRules.Moves。時間停止中は動けない）
    public static List<MatchSquare> GiantMoves(BoardSnapshot s, SnapshotPiece p)
    {
        if (s.timeStopped || p.stuckUntil > 0) return new List<MatchSquare>(); // 落とし穴にはまっている間も動けない
        return GiantRules.Moves(p.type, p.Owner, p.x, p.y,
            (x, y) =>
            {
                if (s.BossAt(x, y)) return GiantRules.Occupant.Solid; // 討伐任務：新しく入るマスにボスがいれば、そこまで（攻撃して跳ね返る）
                SnapshotPiece q = s.At(x, y);
                if (q == null) return GiantRules.Occupant.Empty;
                if (PieceRules.IsExplosive(q.type)) return GiantRules.Occupant.Bomb;
                if (q.owner != p.owner && s.IsShieldedByWall(x, y)) return GiantRules.Occupant.Barrier; // 防壁に守られた駒のマスには入れない
                if (q.owner == p.owner) return GiantRules.Occupant.Own;
                return q.IsWallPiece ? GiantRules.Occupant.Solid : q.type == PieceType.King ? GiantRules.Occupant.King : GiantRules.Occupant.Enemy;
            },
            (x, y) => s.IsBlockedFor(p, x, y),
            (x, y) => s.IsHazard(x, y),
            (x, y) => s.CanAttackWall(p, x, y));
    }

    // 走り駒の通り道（GameHelper.IsPathBlocked と同じ）：移動先の手前までに駒・破壊マス・炎上・落とし穴があれば通れない。
    // 駒は grid（SnapshotRules では動かしたあとの配列）、マスの状態は s から見る
    public static bool IsPathBlocked(SnapshotPiece[] grid, BoardSnapshot s, int fromX, int fromY, int toX, int toY)
    {
        return IsPathBlocked(grid, s, null, fromX, fromY, toX, toY);
    }

    // mover が翼状態なら、破壊・炎上・落とし穴のマスと火薬の上を通り抜ける（壁は通れない。GameHelper.IsPathBlocked の mover と同じ）
    public static bool IsPathBlocked(SnapshotPiece[] grid, BoardSnapshot s, SnapshotPiece mover, int fromX, int fromY, int toX, int toY)
    {
        bool wing = mover != null && mover.HasWing;
        bool invincible = mover != null && mover.IsInvincible;
        int dx = toX - fromX;
        int dy = toY - fromY;
        if (System.Math.Abs(dx) <= 1 && System.Math.Abs(dy) <= 1) return false;

        int stepX = System.Math.Sign(dx);
        int stepY = System.Math.Sign(dy);
        int checkX = fromX + stepX;
        int checkY = fromY + stepY;
        int safetyCount = 0;
        while ((checkX != toX || checkY != toY) && safetyCount < 10)
        {
            safetyCount++;
            if (checkX < 0 || checkX > 8 || checkY < 0 || checkY > 8) break;
            int index = GameHelper.CalcPanelNum(checkX, checkY);
            SnapshotPiece q = index != -1 ? grid[index] : null;
            if (invincible)
            {
                // 無敵の駒：取れる相手の駒・壊せる壁・炎上・落とし穴は、攻撃しながら通り抜ける
                if (q != null && !PassesThrough(s, mover, q, checkX, checkY)) return true;
                if (s.IsWall(checkX, checkY) ? !s.CanAttackWall(mover, checkX, checkY) : s.IsBlockedFor(mover, checkX, checkY)) return true;
            }
            else
            {
                if (q != null && !(wing && PieceRules.IsExplosive(q.type))) return true;
                if (s.IsBlockedFor(mover, checkX, checkY) || s.IsHazardFor(mover, checkX, checkY)) return true;
            }
            if (s.BossAt(checkX, checkY)) return true; // 討伐任務：走り駒はボスで止まる
            checkX += stepX;
            checkY += stepY;
        }
        return false;
    }

    // 無敵の駒 mover が、途中のマス (x, y) の駒 q を攻撃して通り抜けられるか（GameHelper.PassesThrough と同じ）。
    // 自分の駒（翼なら火薬の上は通れる）と、一撃では倒せない相手の駒（盾・カウンター・無敵・HP が残る巨人・防壁に守られた駒）は通れない
    static bool PassesThrough(BoardSnapshot s, SnapshotPiece mover, SnapshotPiece q, int x, int y)
    {
        if (q.owner == mover.owner) return mover.HasWing && PieceRules.IsExplosive(q.type);
        if (q.IsWallPiece) return true; // 防壁も一撃で崩す
        if (s.IsShieldedByWall(x, y)) return false;
        return !q.shield && !q.counter && !q.RepelsAttack && !(q.IsGiant && q.hp != 1);
    }

    // owner が持ち駒 type を (x, y) に打てるか（GameSystem の gameRules と CanDropPieceTo と同じ）
    public static bool CanDropTo(BoardSnapshot s, PlayerType owner, PieceType type, int x, int y)
    {
        if (!BoardCells.InBounds(x, y)) return false;
        // 巨人：中央のマスを選ぶ（GiantRules.CanDropAt。9 マスとも空いた通常のマス）
        if (PieceRules.IsGiant(type))
        {
            return GiantRules.CanDropAt(type, owner, x, y, (cx, cy) =>
            {
                SnapshotCell c = s.Cell(cx, cy);
                return s.At(cx, cy) == null && c.state == CellState.Normal && !c.HasTrap && !s.boss.IsSky(cx, cy) && !s.boss.IsIced(cx, cy) && !s.BossAt(cx, cy) && !s.heldSquares.Contains(new MatchSquare(cx, cy));
            }, IsDropLocked(s));
        }
        // 時間停止中、予定の駒が残っているマス
        if (s.heldSquares.Contains(new MatchSquare(x, y))) return false;
        // EmptyCellDropRule（討伐任務：ボスのマスにも打てない）
        if (s.At(x, y) != null || s.BossAt(x, y)) return false;
        // CellStateDropRule：破壊マス・落とし穴・壁には打てない（炎上には打てる。鳥は破壊マス・落とし穴にも打てる）
        SnapshotCell cell = s.Cell(x, y);
        if (s.IsBlockedForType(type, x, y)) return false;
        if (cell.HasTrap && !PieceRules.IsWingType(type)) return false;
        // NoLegalMoveDropRule：行き所のない駒（鳥は歩と同じ）
        if (type == PieceType.Pawn || type == PieceType.Lance || type == PieceType.Bird)
        {
            if (owner == PlayerType.Player1 && x == 8) return false;
            if (owner == PlayerType.Player2 && x == 0) return false;
        }
        else if (type == PieceType.Knight)
        {
            if (owner == PlayerType.Player1 && x >= 7) return false;
            if (owner == PlayerType.Player2 && x <= 1) return false;
        }
        // NifuDropRule：同じ筋に自分の成っていない歩（成った歩は数えない。Prototype の getDropSquares と同じ）
        if (type == PieceType.Pawn)
        {
            for (int rank = 0; rank < BoardCells.Size; rank++)
            {
                SnapshotPiece q = s.At(rank, y);
                if (q != null && q.Owner == owner && q.type == PieceType.Pawn && !q.promoted) return false;
            }
        }
        // EnemyZoneDropLockRule：序盤は敵陣に打てない（本将棋型：第10ターンまで ／ 合戦将棋型：開始から DropLockSec 秒）
        if (IsDropLocked(s) && BoardZones.IsEnemyZone(owner, x)) return false;
        // UchifuzumeRule：打ち歩詰め（合戦将棋型は詰みがないので禁止しない）
        if (type == PieceType.Pawn && !s.IsRealtime && SnapshotRules.IsUchifuzume(s, owner, x, y)) return false;
        return true;
    }

    // 成れるか（GameSystem.CanPromote と同じ）：成れる駒で、まだ成っていない・時間停止中の成りの予定がない・敵陣に入る／出る
    public static bool CanPromote(SnapshotPiece p, int fromX, int toX)
    {
        if (p.promoted || !PieceRules.CanPromote(p.type) || p.pendingPromote) return false;
        return BoardZones.IsEnemyZone(p.Owner, fromX) || BoardZones.IsEnemyZone(p.Owner, toX);
    }

    // 成らないと行き所がなくなるか（GameSystem.MustPromote と同じ）
    public static bool MustPromote(SnapshotPiece p, int toX)
    {
        if (p.type == PieceType.Pawn || p.type == PieceType.Lance)
        {
            return (p.Owner == PlayerType.Player1 && toX == 8) || (p.Owner == PlayerType.Player2 && toX == 0);
        }
        if (p.type == PieceType.Knight)
        {
            return (p.Owner == PlayerType.Player1 && toX >= 7) || (p.Owner == PlayerType.Player2 && toX <= 1);
        }
        return false;
    }

    // 駒 p が (x, y) に入ると、火薬の爆発で吹き飛ぶか
    public static bool WillBeDestroyedEntering(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        SnapshotPiece target = s.At(x, y);
        return target != null && target != p && BoardSnapshot.Detonates(p, target) && PieceRules.IsDestroyedByExplosion(p.type) && !p.IsInvincible;
    }

    // 成る（promote）／成らないを選べるか（GameSystem.IsPromoteChoiceAllowed と同じ）
    public static bool IsPromoteChoiceAllowed(BoardSnapshot s, SnapshotPiece p, int toX, int toY, bool promote)
    {
        bool canChoose = CanPromote(p, p.x, toX) && !WillBeDestroyedEntering(s, p, toX, toY);
        if (!canChoose) return !promote;
        if (MustPromote(p, toX)) return promote;
        return true;
    }

    // 狙撃手 p で狙撃できるか（撃てる駒があるかは見ない）
    static bool CanSnipeWith(BoardSnapshot s, SnapshotPiece p)
    {
        return !p.undead && !p.frozen && !s.online;
    }

    // 狙撃手 p が撃てるマス（GameSystem.GetSnipeTargets と同じ：王将以外の相手の駒。盤の x → y の順）
    public static List<MatchSquare> SnipeTargets(BoardSnapshot s, SnapshotPiece p)
    {
        List<MatchSquare> targets = new List<MatchSquare>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                SnapshotPiece q = s.At(x, y);
                if (s.CanHitWall(x, y)) targets.Add(new MatchSquare(x, y)); // 魔法「壁」も撃てる（耐久 -1）
                // 討伐任務：防壁に守られた駒は撃てない（防壁は撃てる）
                else if (q != null && q.owner != p.owner && q.type != PieceType.King && !s.IsShieldedByWall(x, y)) targets.Add(new MatchSquare(x, y));
            }
        }
        // 討伐任務：ボスのマスも撃てる
        if (s.HasBoss && s.boss.hp > 0)
        {
            for (int x = 0; x < BoardCells.Size; x++)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    if (s.BossAt(x, y)) targets.Add(new MatchSquare(x, y));
                }
            }
        }
        return targets;
    }

    static SnapshotRecipe FindRecipe(BoardSnapshot s, PlayerType side, PieceType piece)
    {
        foreach (SnapshotRecipe r in s.recipes)
        {
            if (r != null && r.piece == piece && r.IsFor(side)) return r;
        }
        return null;
    }

    static bool CanForge(BoardSnapshot s, PlayerType owner, SnapshotRecipe r)
    {
        if (!s.Mode.CanForgeSeat(owner)) return false; // 棋士戦の棋士は錬成しない（プレイヤーはレシピがあれば錬成できる：NORMAL の設定）
        if (FortressRules.ForgeBlockReason(s.FortressFloor) != null) return false; // 要塞：第 1・2 階層は錬成できない
        return !s.online && s.Player(owner).energy >= r.cost;
    }

    static bool CanRelease(BoardSnapshot s, PlayerType me)
    {
        return s.timeStopped && s.timeStopReleasable && s.timeStopOwner == (int)me;
    }

    // ------------------------------------------------------------
    //  当てはめる
    // ------------------------------------------------------------

    // 行動を当てはめる（s を書き換える）。当てはめたら true。合法でない・シミュレーションしない行動なら何もせずに false
    public static bool Apply(BoardSnapshot s, MatchAction a)
    {
        return Apply(s, a, out _);
    }

    public static bool Apply(BoardSnapshot s, MatchAction a, out string reason)
    {
        return Apply(s, a, false, out reason);
    }

    // CPU の先読み用：Apply と同じだが、時間停止中の行動も当てはめる（効果を予定にせず、その場で起こす近似。
    // 本当の対局では、取り・爆発・成りなどは解除したときにまとめて起こり、盾で押し戻されることもある）
    public static bool ApplyForSearch(BoardSnapshot s, MatchAction a)
    {
        return Apply(s, a, true, out _);
    }

    static bool Apply(BoardSnapshot s, MatchAction a, bool approximate, out string reason)
    {
        if (!CanApply(s, a, out reason)) return false;
        if (!CanSimulate(s, a.type) && !(approximate && a.type == MatchActionType.ReleaseTimeStop))
        {
            reason = "必殺技・魔法・停止世界の解除の効果はシミュレーションしません";
            return false;
        }
        if (s.timeStopped && !approximate)
        {
            reason = "時間停止中の行動はシミュレーションしません";
            return false;
        }

        PlayerType me = ActorOf(s, a).Value;
        if (s.IsRealtime)
        {
            ApplyRealtime(s, a, me);
        }
        else switch (a.type)
        {
            case MatchActionType.Move:
                ApplyMove(s, s.At(a.from.x, a.from.y), a.to.x, a.to.y, a.promote, a.bash);
                ResolveCounters(s);
                AfterAction(s, true);
                break;
            case MatchActionType.Drop:
                if (me == ReinforceSide) s.reinforce = -1; // 援軍を打った（手番は extraTurn で続く）
                ApplyDrop(s, me, a.piece, a.to.x, a.to.y);
                AfterAction(s, true);
                break;
            case MatchActionType.Snipe:
                ApplySnipe(s, s.At(a.from.x, a.from.y), a.Target.x, a.Target.y);
                ResolveCounters(s);
                AfterAction(s, true);
                break;
            case MatchActionType.Special:
                ApplySpecial(s, s.At(a.from.x, a.from.y), a.TargetCount > 0 ? a.Target : MatchSquare.None);
                ResolveCounters(s);
                AfterAction(s, true);
                break;
            case MatchActionType.Magic:
            {
                SnapshotSkill skill = FindSkill(s, me, a.skill);
                ApplyMagic(s, me, skill, a);
                ResolveCounters(s);
                AfterAction(s, skill.endsTurn);
                break;
            }
            case MatchActionType.Forge:
            {
                SnapshotRecipe r = FindRecipe(s, me, a.piece);
                s.Player(me).energy -= r.cost;
                AddToHand(s, me, r.piece, true);
                if (MatchConfig.ForgeEndsTurn) AfterAction(s, true);
                break;
            }
            case MatchActionType.ReleaseTimeStop:
                EndTimeStop(s, true);
                break;
        }

        // 盤面・エナジーが変わったので、記録していた必殺技・魔法の合法手はもう使えない（skillsKnown なら作り直せる）
        s.skillActionsKnown = false;
        s.skillActions.Clear();
        return true;
    }

    // 合戦将棋型の行動（GameSystem.RunRealtimeAction：実行 → AfterRealtimeAction。手番は交代しない）
    static void ApplyRealtime(BoardSnapshot s, MatchAction a, PlayerType me)
    {
        SnapshotPiece piece = null;
        bool kingAttack = false;
        int divisor = 1; // 王将の攻撃の間隔を割る数
        switch (a.type)
        {
            case MatchActionType.Move:
                piece = s.At(a.from.x, a.from.y);
                kingAttack = a.bash || IsKingAttack(s, piece, a.to.x, a.to.y);
                if (kingAttack) divisor = AttackIntervalDivisor(s, piece);
                ApplyMove(s, piece, a.to.x, a.to.y, a.promote, a.bash);
                ResolveCounters(s);
                break;
            case MatchActionType.Drop:
                ApplyDrop(s, me, a.piece, a.to.x, a.to.y);
                break;
            case MatchActionType.Snipe:
                piece = s.At(a.from.x, a.from.y);
                ApplySnipe(s, piece, a.Target.x, a.Target.y);
                ResolveCounters(s);
                break;
            case MatchActionType.Special:
                piece = s.At(a.from.x, a.from.y);
                ApplySpecial(s, piece, a.TargetCount > 0 ? a.Target : MatchSquare.None);
                ResolveCounters(s);
                break;
            case MatchActionType.Magic:
                ApplyMagic(s, me, FindSkill(s, me, a.skill), a);
                ResolveCounters(s);
                break;
            case MatchActionType.Forge:
            {
                SnapshotRecipe r = FindRecipe(s, me, a.piece);
                s.Player(me).energy -= r.cost;
                AddToHand(s, me, r.piece, true);
                break;
            }
            case MatchActionType.ReleaseTimeStop:
                ClearTimeStop(s);
                break;
        }
        AfterRealtimeAction(s, piece, a.type, me, kingAttack, divisor);
    }

    // 移動（GameSystem.ApplyMove と同じ）
    static void ApplyMove(BoardSnapshot s, SnapshotPiece p, int x, int y, bool promote, bool bash = false)
    {
        if (p.IsGiant)
        {
            ApplyGiantMove(s, p, x, y);
            return;
        }
        if (IsBash(s, p, x, y, bash) && BashAhead(s, p, x, y)) // 合戦将棋型のファランクス：進む向きの 3 マスを攻撃してから、空いていれば進む
        {
            if (s.Contains(p)) p.moveCount++;
            return;
        }
        if (p.IsInvincible) PassThrough(s, p, x, y); // 無敵の駒：通ったマスにも攻撃が当たる
        if (s.BossAt(x, y))
        {
            // 討伐任務：ボスのマスへの移動は攻撃。駒の種類のダメージを与えて、元のマスへ跳ね返る。
            // 移動として数え（必殺技のチャージ）、攻撃したマスが敵陣なら成る（Prototype の play.js の attackBoss・movePiece）
            DamageBoss(s, BossHit.OfPiece(p.type, p.promoted).ByInvincible(HasInvinciblePower(s, p)), new MatchSquare(x, y));
            if (promote) p.promoted = true;
            p.moveCount++;
            return;
        }
        if (p.IsInvincible) SmashObstacle(s, p, x, y); // 無敵の駒：移動先の壁・防壁は一撃で壊して、そのまま入る
        if (s.CanHitWall(x, y))
        {
            // 魔法「壁」のマスへの移動は攻撃。壁の耐久を 1 減らして、元のマスへ跳ね返る（防壁と同じく、移動として数え、攻撃したマスが敵陣なら成る）
            s.HitWall(x, y);
            if (promote) p.promoted = true;
            p.moveCount++;
            return;
        }
        SnapshotPiece target = s.At(x, y);
        if (target != null && target != p && target.owner != p.owner && target.IsWallPiece)
        {
            // 討伐任務：防壁のマスへの移動は攻撃。防壁の HP を 1 減らして、元のマスへ跳ね返る（ボスと同じ）。
            // 移動として数え、攻撃したマスが敵陣なら成る（Prototype の play.js の attackWall・movePiece）
            HitWall(s, target);
            if (promote) p.promoted = true;
            p.moveCount++;
            return;
        }
        // 火薬のマスに入ったら爆発する（鳥は爆発させずに火薬を取る：下の取りの処理へ）
        if (target != null && target != p && BoardSnapshot.Detonates(p, target))
        {
            EnterGunpowder(s, p, x, y, promote);
            return;
        }
        if (target != null && target.owner != p.owner)
        {
            // 取りが防がれた（盾・カウンター）：元のマスへ跳ね返る。移動回数は数えない（手番は使う）。
            // 巨人への攻撃（HP が残って跳ね返った）は移動として数え、攻撃したマスが敵陣なら成る（Prototype の play.js の movePiece）
            if (!CaptureByMove(s, target, p))
            {
                if (target.IsGiant && s.Contains(p))
                {
                    if (promote) p.promoted = true;
                    p.moveCount++;
                }
                return;
            }
        }
        bool fromFire = s.IsBurning(p.x, p.y);
        s.MovePiece(p, x, y);
        if (!EnterCell(s, p, x, y, fromFire)) return; // 炎上・落とし穴のマスに入って消失した（成りも起きない）
        if (promote) p.promoted = true;
        p.moveCount++;
    }

    // ------------------------------------------------------------
    //  超常魔法「無敵」（GameSystem.Invincible.cs と同じ。決まりは InvincibleRules）
    // ------------------------------------------------------------

    // 無敵の駒 p が (x, y) へ動くときに、通るマスを手前から順に攻撃する：壁・防壁を壊し、炎上・落とし穴・ブラックホールを消し、
    // 相手の駒を取る（火薬は爆発）。自分の駒には当たらない（桂馬は飛び越える）
    static void PassThrough(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        foreach (MatchSquare c in InvincibleRules.Path(p.type, p.promoted, p.x, p.y, x, y))
        {
            SmashObstacle(s, p, c.x, c.y);
            ClearCell(s, c.x, c.y);
            SnapshotPiece q = s.At(c.x, c.y);
            if (q == null || q.owner == p.owner) continue;
            if (BoardSnapshot.Detonates(p, q)) Explode(s, c.x, c.y, null);
            else Capture(s, q, p.Owner, p);
        }
    }

    // 無敵で攻撃が強くなっている駒か（GameSystem.HasInvinciblePower）
    static bool HasInvinciblePower(BoardSnapshot s, SnapshotPiece p) => p != null && p.IsInvincible && !s.oldInvincible;

    // 駒 p の移動で、相手の駒 target を取る（GameSystem.CaptureByMove）。無敵なら、HP のある巨人へのダメージが 2 倍になる
    static bool CaptureByMove(BoardSnapshot s, SnapshotPiece target, SnapshotPiece p)
    {
        if (!HasInvinciblePower(s, p)) return Capture(s, target, p.Owner, p);
        bool captured = false;
        RunAsAttack(s, BossHit.OfPiece(p.type, p.promoted).ByInvincible(true), () => captured = Capture(s, target, p.Owner, p));
        return captured;
    }

    // 王将 king の攻撃の間隔を割る数（GameSystem.AttackIntervalDivisor。ファランクス・無敵なら半分。両方でも半分のまま）
    static int AttackIntervalDivisor(BoardSnapshot s, SnapshotPiece king)
    {
        return System.Math.Max(CanBash(s, king) ? PhalanxRules.IntervalDivisor : 1, HasInvinciblePower(s, king) ? InvincibleRules.IntervalDivisor : 1);
    }

    // 無敵の駒 p が (x, y) の壁・防壁を一撃で壊す（なければ何もしない）
    static void SmashObstacle(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        s.HitWall(x, y, MatchConfig.WallHp);
        SnapshotPiece q = s.At(x, y);
        if (q == null || q.owner == p.owner || !q.IsWallPiece) return;
        q.hp = 1;
        HitWall(s, q);
    }

    // 無敵の駒が (x, y) を通った・入った：炎上・落とし穴を消し、範囲に (x, y) が入るブラックホールを消す
    static void ClearCell(BoardSnapshot s, int x, int y)
    {
        s.blackHoles.RemoveAll(h => h.Covers(x, y));
        SnapshotCell cell = s.Cell(x, y);
        if (cell == null || cell.IsWall || !cell.IsHazard) return;
        cell.state = CellState.Normal;
        cell.burnUntil = -1;
        cell.trap = -1;
        cell.igniteAt = 0;
        cell.igniteUntil = 0;
    }


    // 無敵の駒が範囲にいるブラックホールを消す（飲み込む前に必ず呼ぶ。GameSystem.EraseBlackHolesNearInvincible）
    static void EraseBlackHolesNearInvincible(BoardSnapshot s)
    {
        if (s.blackHoles.Count == 0) return;
        s.blackHoles.RemoveAll(h => s.pieces.Exists(p => p.IsInvincible && h.Covers(p.x, p.y)));
    }

    // 無敵の駒 target への攻撃を、攻撃した駒 attacker に返す：attacker が代わりに取られる（盾・カウンターは効く。attacker も無敵なら何も起きない）
    static void Reflect(BoardSnapshot s, SnapshotPiece target, SnapshotPiece attacker)
    {
        if (attacker == null || attacker.owner == target.owner || attacker.IsInvincible || !s.Contains(attacker)) return;
        Capture(s, attacker, target.Owner, target);
    }

    // 期限（炎上と同じ数え方）の来た無敵を終える
    static void ExpireInvincible(BoardSnapshot s, int now)
    {
        foreach (SnapshotPiece p in s.pieces)
        {
            if (p.invincibleUntil > 0 && p.invincibleUntil <= now) p.invincibleUntil = 0;
        }
        ExpireBattleStates(s, now);
    }

    // 巨人・ボスの駒の移動（GameSystem.MoveGiant と同じ。Prototype の play.js の moveGiant）：to は動く向きの先頭のマス。
    // 攻撃するマス row（GiantRules.HitCells。巨人は先頭の 1 列）の相手の駒（火薬を除く）を全部取る。1 つでも取れなければ（巨人が残った）元の位置へ跳ね返る。
    // 入れたら止まったマスの火薬が爆発し、新しく入ったマスに落とし穴・炎上があれば 1 回の攻撃を受ける（落とし穴は閉じる）。そのあと追撃（Strike）。
    // 跳ね返っても移動として数える
    static void ApplyGiantMove(BoardSnapshot s, SnapshotPiece p, int tx, int ty)
    {
        MatchSquare to = GiantRules.CenterAfter(p.x, p.y, new MatchSquare(tx, ty));
        List<MatchSquare> row = GiantRules.HitCells(p.type, p.x, p.y, new MatchSquare(tx, ty));
        List<MatchSquare> landing = GiantRules.Cells(to.x, to.y);
        // 討伐任務：攻撃するマスにボスがいれば、攻撃して跳ね返る（移動として数える）
        foreach (MatchSquare c in row)
        {
            if (!s.BossAt(c.x, c.y)) continue;
            DamageBoss(s, BossHit.OfPiece(p.type, false), c);
            p.moveCount++;
            return;
        }
        List<SnapshotPiece> occupants = PiecesIn(s, row);
        // 討伐任務：攻撃するマスに防壁があれば、どれも攻撃して跳ね返る（移動として数える）
        List<SnapshotPiece> walls = occupants.FindAll(q => q.owner != p.owner && q.IsWallPiece);
        bool cellWalls = row.Exists(c => s.CanHitWall(c.x, c.y)); // 魔法「壁」も同じ（一撃で崩す）
        if (walls.Count > 0 || cellWalls)
        {
            foreach (SnapshotPiece w in walls) HitWall(s, w);
            foreach (MatchSquare c in row) s.HitWall(c.x, c.y, GiantRules.WallDamage); // 巨人は壁を一撃で崩す
            p.moveCount++;
            return;
        }
        bool bounced = false;
        List<SnapshotPiece> enemies = occupants.FindAll(q => q.owner != p.owner && !PieceRules.IsExplosive(q.type));
        if (enemies.Count > 0)
        {
            bool blocked = false;
            foreach (SnapshotPiece q in enemies)
            {
                if (s.Contains(q) && !Capture(s, q, p.Owner, p)) blocked = true;
            }
            if (!s.Contains(p)) return;
            if (!blocked)
            {
                foreach (MatchSquare c in landing)
                {
                    SnapshotPiece q = s.At(c.x, c.y);
                    if (q != null && q != p && !PieceRules.IsExplosive(q.type)) blocked = true;
                }
            }
            bounced = blocked;
        }
        if (!bounced)
        {
            List<SnapshotPiece> bombs = occupants.FindAll(q => PieceRules.IsExplosive(q.type) && s.Contains(q) && landing.Contains(new MatchSquare(q.x, q.y))); // 突進で飛び越えた火薬は爆発しない
            List<MatchSquare> before = p.Footprint();
            foreach (SnapshotPiece b in bombs) Kill(s, b); // 火薬のマスにも重なる（火薬は盤から外れ、すぐに爆発する）
            s.MovePiece(p, to.x, to.y);
            foreach (SnapshotPiece b in bombs) Explode(s, b.x, b.y, null, p);
            if (!s.Contains(p)) return;
            List<MatchSquare> entered = p.Footprint().FindAll(c => !before.Contains(c));
            if (!EnterGiantCells(s, p, entered)) return;
            if (!Strike(s, p)) return;
        }
        p.moveCount++;
    }

    // ボスの駒 p の追撃（GameSystem.StrikeAfterMove と同じ）：範囲（GiantRules.StrikeCells）の相手の駒を 1 回ずつ攻撃する（ふつうの取りと同じ。
    // 盾・カウンター・無敵も効く）。王将と火薬には当たらない。討伐任務のボスが範囲に重なれば、1 回だけ攻撃する。残れたら true
    static bool Strike(BoardSnapshot s, SnapshotPiece p)
    {
        List<MatchSquare> cells = GiantRules.StrikeCells(p.type, p.Owner, p.x, p.y);
        if (cells.Count == 0) return true;
        foreach (SnapshotPiece q in PiecesIn(s, cells))
        {
            if (q.owner == p.owner || !GiantRules.IsStruck(q.type) || !s.Contains(q)) continue;
            Capture(s, q, p.Owner, p);
            if (!s.Contains(p)) return false; // 無敵の駒に攻撃を返されて倒れた
        }
        MatchSquare at = new MatchSquare(p.x, p.y);
        if (s.HasBoss && !LaunchStrike(s, StrikeKind.PieceStrike, at, at, (int)p.type, p.Owner)) HitBossCells(s, cells, BossHit.OfPiece(p.type, false));
        return true;
    }

    // 巨人 p が新しく入ったマスの効果（GameSystem.EnterGiantCells と同じ）：落とし穴・炎上のマスが 1 つでもあれば 1 回の攻撃を受ける
    // （落とし穴は全部閉じる。炎上はそのまま）。残れたら true
    static bool EnterGiantCells(BoardSnapshot s, SnapshotPiece p, List<MatchSquare> cells)
    {
        bool hit = false, trap = false;
        foreach (MatchSquare c in cells)
        {
            SnapshotCell cell = s.Cell(c.x, c.y);
            if (cell == null) continue;
            if (cell.HasTrap)
            {
                cell.trap = -1;
                trap = true;
                hit = true;
            }
            else if (cell.IsBurning) hit = true;
        }
        if (hit) Vanish(s, p, trap);
        if (trap && s.Contains(p)) HoldInPitfall(s, p);
        return s.Contains(p);
    }

    // マスの一覧にいる駒（巨人は何マス重なっても 1 つ。先に出たほうの順）
    static List<SnapshotPiece> PiecesIn(BoardSnapshot s, List<MatchSquare> cells)
    {
        List<SnapshotPiece> res = new List<SnapshotPiece>();
        foreach (MatchSquare c in cells)
        {
            SnapshotPiece q = s.At(c.x, c.y);
            if (q != null && !res.Contains(q)) res.Add(q);
        }
        return res;
    }

    // 火薬のマスに入る（GameSystem.EnterGunpowder と同じ）：爆発する。入った駒も吹き飛ぶ（王将は残ってそのマスへ進む。討伐任務なら HP が 1 減る）
    static void EnterGunpowder(BoardSnapshot s, SnapshotPiece p, int x, int y, bool promote)
    {
        Explode(s, x, y, p, p);
        if (s.Contains(p) && s.At(x, y) == null)
        {
            s.MovePiece(p, x, y);
            BlastKing(s, p);
            if (EnterCell(s, p, x, y))
            {
                if (promote) p.promoted = true;
                p.moveCount++;
            }
        }
    }

    // 火薬のマスに入って爆発させた駒 p が討伐任務の王将なら、HP が 1 減る（GameSystem.BlastKing と同じ）
    static void BlastKing(BoardSnapshot s, SnapshotPiece p)
    {
        if (p.type == PieceType.King && s.IsRaid && !s.kingBlastproof) BossEngine<SnapshotPiece>.BlastKing(BossHost(s), p);
    }

    // 打つ（GameSystem.DropPiece と同じ）
    static void ApplyDrop(BoardSnapshot s, PlayerType owner, PieceType type, int x, int y)
    {
        int i = BoardSnapshot.HandIndex(type);
        if (i >= 0 && s.Player(owner).hand[i] > 0) s.Player(owner).hand[i]--;
        SnapshotPiece p = new SnapshotPiece { type = type, owner = (int)owner, x = x, y = y };
        if (p.IsGiant) p.hp = GiantRules.MaxHpOf(type);
        s.Place(p);
        if (!p.IsGiant) EnterCell(s, p, x, y); // 炎上のマスに打ったら消失する（巨人は通常のマスにしか打てない）
    }

    // 狙撃（GameSystem.ExecuteSnipe と同じ）：合戦将棋型は、照準のあと弾が届いた時に当たる（LandStrikes）
    static void ApplySnipe(BoardSnapshot s, SnapshotPiece sniper, int x, int y)
    {
        MatchSquare at = new MatchSquare(x, y);
        if (!LaunchStrike(s, StrikeKind.Snipe, at, new MatchSquare(sniper.x, sniper.y), 0, sniper.Owner)) LandSnipe(s, sniper.Owner, sniper, at);
    }

    // 弾が at に届いた（GameSystem.LandSnipe と同じ）：火薬なら爆発、それ以外は取り（盾・カウンターなら防がれる）。
    // 何もいなくなっていれば外れ。入れ替わりに入った王将・自分の駒には当たらない。sniper は撃った駒（いなくなっていれば null）
    static void LandSnipe(BoardSnapshot s, PlayerType owner, SnapshotPiece sniper, MatchSquare at)
    {
        if (s.BossAt(at.x, at.y))
        {
            DamageBoss(s, BossHit.Snipe, at); // 討伐任務：ボスを撃つ
            return;
        }
        if (s.CanHitWall(at.x, at.y))
        {
            s.HitWall(at.x, at.y);
            return;
        }
        SnapshotPiece target = s.At(at.x, at.y);
        if (target == null) return;
        if (PieceRules.IsExplosive(target.type)) Explode(s, at.x, at.y, null);
        else if (target.type != PieceType.King && target.Owner != owner) Capture(s, target, owner, sniper, true);
    }

    // 取り（GameSystem.CapturePiece と同じ）。取れたら true（盾・カウンターで防がれたら false）。attacker は取ろうとした駒（なければ null）
    // ranged は遠くからの攻撃か（今の決まりのカウンターは反撃しない）
    static bool Capture(BoardSnapshot s, SnapshotPiece target, PlayerType by, SnapshotPiece attacker, bool ranged = false)
    {
        // 討伐任務：防壁は取れない（HP が減る）。防壁に守られた駒は取れない（Prototype の effects.js の tryCapture）
        if (target.IsWallPiece)
        {
            HitWall(s, target);
            return false;
        }
        if (s.IsUntouchable(target)) return false;
        // 無敵：取れない（盾・カウンターも減らない）。攻撃した駒に返る
        if (target.IsInvincible && target.Owner != by)
        {
            Reflect(s, target, attacker);
            return false;
        }
        // 今の決まりのカウンター：期限までは、何度でも無効化して反撃する
        if (target.IsCountering && target.Owner != by)
        {
            CounterAttack(s, target, ranged ? null : attacker);
            return false;
        }
        // 巨人：1 回の攻撃で HP -1。HP が残れば取れない（攻撃した駒は跳ね返る）。0 になったら取り（盾・カウンターは付かない）
        if (target.IsGiant && !HitGiant(s, target)) return false;
        // カウンター：取りを 1 回だけ無効にし（盾より先。盾は残る）、攻撃した駒への反撃を予定する（行動の終わりの ResolveCounters）。
        // 時間停止中（CPU の先読みの近似）は、本当の対局では解除のときに取りになり、カウンターは効かないので無効にしない
        if (target.counter && target.Owner != by && !s.timeStopped)
        {
            target.counter = false;
            if (attacker != null && attacker.owner != target.owner)
            {
                if (s.counters == null) s.counters = new List<SnapshotPiece[]>();
                s.counters.Add(new[] { target, attacker });
            }
            return false;
        }
        bool guarded = target.shield && target.Owner != by;
        // アンデッドは取られると成仏する（持ち駒にもエナジーにもならない）
        if (target.undead && !guarded) return Vanish(s, target);
        // 盾：相手の取りを 1 回だけ防いで割れる
        if (guarded)
        {
            LoseShield(s, target);
            if (target.type == PieceType.King) s.Player(target.Owner).kingShieldReadyTurn = s.Mode.KingShieldReadyTurn(s.turnNumber); // 棋士戦：しばらく張り直せない
            return false;
        }
        AddEnergy(s, target.Owner, PieceValues.CapturedSideGain(target.type));
        AddEnergy(s, by, s.CaptureEnergy(by, target.type)); // 棋士戦のプレイヤーは全額
        Kill(s, target);
        if (s.Mode.CapturesGoToHand(by)) AddToHand(s, by, target.type); // 成った駒も元の駒として持ち駒になる（王将・火薬はならない。棋士戦のプレイヤーは持ち駒にしない）
        return true;
    }

    // カウンターの反撃（GameSystem.ResolveCounters と同じ）：予定を順に処理して空にする。攻撃した駒（元のマスに戻っている）が、
    // カウンター状態だった駒の前方 1×3（前・左前・右前の順）にいて、そのマスに入れれば、動いて取る（盾は有効）。
    // 移動回数は数えないが、敵陣に入る・出ると成る。反撃がさらにカウンターに阻まれれば、それも続けて処理する
    static void ResolveCounters(BoardSnapshot s)
    {
        while (s.counters != null && s.counters.Count > 0)
        {
            SnapshotPiece c = s.counters[0][0], a = s.counters[0][1];
            s.counters.RemoveAt(0);
            if (!s.Contains(c) || !s.Contains(a) || a.owner == c.owner) continue;
            int x = c.x + (c.Owner == PlayerType.Player1 ? 1 : -1);
            int hitY = -1;
            foreach (int y in new[] { c.y, c.y - 1, c.y + 1 })
            {
                if (!BoardCells.InBounds(x, y) || s.At(x, y) != a || s.IsBlockedFor(c, x, y)) continue;
                hitY = y;
                break;
            }
            if (hitY < 0) continue;
            int fromX = c.x;
            if (Step(s, c, x, hitY) == true && s.Contains(c) && CanPromote(c, fromX, c.x)) c.promoted = true;
        }
        s.counters = null;
    }

    // 範囲 cells の魔法「壁」を 1 回ずつ攻撃する（GameSystem.HitWallCells と同じ。敵味方問わず耐久 -1）
    static void HitWallCells(BoardSnapshot s, List<MatchSquare> cells)
    {
        foreach (MatchSquare c in cells) s.HitWall(c.x, c.y);
    }

    // 防壁がプレイヤーの攻撃を受けた（討伐任務。GameSystem.HitWall と同じ。Prototype の effects.js の hitWall）：何で当てても 1 回につき
    // WallRules.DamagePerHit だけ HP が減り、0 になったら崩れて盤から消える（持ち駒にならない。プレイヤーがエナジーを得る）。崩れたら true
    static bool HitWall(BoardSnapshot s, SnapshotPiece w)
    {
        if (!s.Contains(w) || !w.IsWallPiece) return false;
        if (w.hp <= 0) w.hp = WallRules.MaxHp;
        w.hp = System.Math.Max(0, w.hp - WallRules.DamagePerHit * WallDamageRate(s));
        if (w.hp > 0) return false;
        Kill(s, w);
        AddEnergy(s, PlayerType.Player1, s.MinionEnergy(w.type));
        return true;
    }

    // 消失（爆発・隕石・炎上など）：盤から取り除く。巨人は 1 回の攻撃（HP -1。0 になったら消える）。消えたら true。
    // 討伐任務：防壁は HP が減り（消えたかは返さない）、防壁に守られた駒は消えない
    // trap：落とし穴に落ちた（今の決まりでは、エナジーを得られない）
    static bool Vanish(BoardSnapshot s, SnapshotPiece p, bool trap = false)
    {
        if (!s.Contains(p)) return false;
        if (p.IsWallPiece)
        {
            HitWall(s, p);
            return false;
        }
        if (s.IsUntouchable(p) || p.IsInvincible) return false; // 無敵の駒は消失しない
        if (p.IsGiant && !HitGiant(s, p)) return false;
        if (!Kill(s, p)) return false;
        if (!trap || !s.Mode.UsesBattleMagicRules) AddEnergy(s, PlayerType.Player1, s.MinionEnergy(p.type)); // 討伐任務：手下は消失で倒してもエナジーになる（手下でなければ 0）
        return true;
    }

    // 盤から取り除く（取り・消失の共通。初期配置の駒なら記録する）
    static bool Kill(BoardSnapshot s, SnapshotPiece p)
    {
        if (!s.Contains(p)) return false;
        if (p.initial) s.Player(p.Owner).fallenInitial.Add(p.type);
        s.Remove(p);
        return true;
    }

    // 巨人への 1 回の攻撃（GameSystem.HitGiant）：HP を GiantDamageOf だけ減らす。0 になったら true（倒れる）
    static bool HitGiant(BoardSnapshot s, SnapshotPiece g)
    {
        if (g.hp <= 0) g.hp = GiantRules.MaxHpOf(g.type);
        g.hp = System.Math.Max(0, g.hp - GiantDamageOf(s, g));
        return g.hp <= 0;
    }

    // 巨人 g が今の攻撃で減る HP（GameSystem.GiantDamageOf と同じ）：ふつうは 1。討伐任務の敵の駒が魔法の効果の途中で当たったら、魔法の攻撃力の半分
    static int GiantDamageOf(BoardSnapshot s, SnapshotPiece g)
    {
        if (s.bossEffectActive && RaidRules.IsKingArt(s.bossEffectHit)) return RaidRules.GiantDamage(s.bossEffectHit); // シールドバッシュ・カウンターの反撃
        bool byEffect = s.IsRaid && s.bossEffectActive && g.Owner == PlayerType.Player2 && !s.oldGiantDamage;
        return byEffect ? RaidRules.GiantDamage(s.bossEffectHit) : 1;
    }

    // 爆発（GameSystem.Explode と同じ）：中心の 3×3 の駒と、入った駒（entering）を消失させる。王将は残る。
    // arriving は、このマスに着いて爆発させた駒（合戦将棋型では、駒が着いて爆発するまでボスへのダメージを待つ。LandStrikes）
    static void Explode(BoardSnapshot s, int cx, int cy, SnapshotPiece entering, SnapshotPiece arriving = null)
    {
        // 消す順は GameSystem.Explode と同じ（Prototype の explode：x の大きい方から、y の小さい方から。入った駒は中心のマスの駒の前）
        List<SnapshotPiece> victims = new List<SnapshotPiece>();
        int r = MatchConfig.ExplosionRadius;
        foreach (MatchSquare c in SquareArea(cx, cy, r))
        {
            if (c.x == cx && c.y == cy && entering != null && !victims.Contains(entering)) victims.Add(entering);
            SnapshotPiece q = s.At(c.x, c.y);
            if (q != null && q != entering && !victims.Contains(q)) victims.Add(q); // 巨人は何マス重なっても 1 回
        }
        if (entering != null && !victims.Contains(entering)) victims.Add(entering);

        List<MatchSquare> chain = new List<MatchSquare>();
        bool effect = s.bossEffectActive;
        s.bossEffectActive = false; // 剣・弓矢などで爆発させても、爆発の分は魔法のダメージにしない（巨人は HP -1）
        foreach (SnapshotPiece q in victims)
        {
            if (!s.Contains(q) || !PieceRules.IsDestroyedByExplosion(q.type)) continue;
            bool isOtherBomb = PieceRules.IsExplosive(q.type) && (q.x != cx || q.y != cy);
            MatchSquare at = new MatchSquare(q.x, q.y);
            if (Vanish(s, q) && MatchConfig.ChainExplosion && isOtherBomb) chain.Add(at);
        }
        s.bossEffectActive = effect;
        // 討伐任務：範囲がボスに重なれば、1 回の爆発につき 1 回ダメージ
        if (s.HasBoss)
        {
            MatchSquare at = new MatchSquare(cx, cy);
            if (arriving == null || !LaunchStrike(s, StrikeKind.Explosion, at, at, 0, arriving.Owner)) HitBossCells(s, SquareArea(cx, cy, r), BossHit.Explosion);
        }
        HitWallCells(s, SquareArea(cx, cy, r)); // 範囲の壁は 1 回ずつ攻撃を受ける
        foreach (MatchSquare c in chain) Explode(s, c.x, c.y, null, arriving);
    }

    // 駒が (x, y) に入ったときのマスの効果（GameSystem.EnterCell と同じ）。そのマスに残れたら true。
    // fromFire：炎上マスから動いてきた（討伐任務の王将だけが見る）
    static bool EnterCell(BoardSnapshot s, SnapshotPiece p, int x, int y, bool fromFire = false)
    {
        if (p.IsGiant) return EnterGiantCells(s, p, p.Footprint());
        SnapshotCell cell = s.Cell(x, y);
        if (cell == null) return true;
        if (p.IsInvincible)
        {
            ClearCell(s, x, y); // 無敵の駒は炎上・落とし穴・ブラックホールを消す
            return true;
        }
        if (p.HasWing) return true; // 翼状態の駒はマスの効果を受けない（落とし穴も残る）
        if (cell.IsBurning && !cell.HasTrap && p.type == PieceType.King && s.IsRaid && !s.kingBurnsAway)
        {
            BossEngine<SnapshotPiece>.BurnKing(BossHost(s), p, fromFire); // 討伐任務の王将は消失せず、HP が 1 減るだけ
            return true;
        }
        bool trap = cell.HasTrap;
        if (trap) cell.trap = -1; // 落とし穴：敵味方に関係なく落ちて、穴は消える
        else if (!cell.IsBurning && !cell.IsBroken) return true;
        Vanish(s, p, trap);
        return s.Contains(p);
    }

    // 持ち駒に加える。取った駒は PieceRules.GoesToHand の駒だけ（GameSystem.AddPieceToHand）、
    // 錬成した駒（forged）は王将以外すべて（Player.AddPieceToHand。火薬も持ち駒になる）
    static void AddToHand(BoardSnapshot s, PlayerType owner, PieceType type, bool forged = false)
    {
        if (forged ? type == PieceType.King : !PieceRules.GoesToHand(type)) return;
        int i = BoardSnapshot.HandIndex(type);
        if (i >= 0) s.Player(owner).hand[i]++;
    }

    // エナジーを加える（GameSystem.AddPoint・EnergyState.Gain と同じ。上限は BoardSnapshot.energyMax）
    static void AddEnergy(BoardSnapshot s, PlayerType owner, int amount)
    {
        if (amount <= 0) return;
        SnapshotPlayer p = s.Player(owner);
        int after = p.energy + amount;
        if (s.energyMax > 0 && after > s.energyMax) after = System.Math.Max(p.energy, s.energyMax);
        p.energy = after;
    }

    // 行動のあと（GameSystem の ResolveKingLoss → EndActionTurn → NextState。手番を使わない魔法は ExecuteSkill の続き）
    static void AfterAction(BoardSnapshot s, bool endsTurn)
    {
        if (ResolveKingLoss(s)) return;
        // 時間停止中（TimeStopAfterAction）：発動した行動は数えない。回数を使い切ったら時間を動かす
        if (s.timeStopped)
        {
            if (s.timeStopJustStarted)
            {
                s.timeStopJustStarted = false;
                s.timeStopReleasable = true;
                return;
            }
            s.timeStopRemaining--;
            if (s.timeStopRemaining <= 0) EndTimeStop(s, endsTurn);
            return;
        }
        SwallowOpenHoles(s); // 開いているブラックホールの範囲に入った駒・できた炎上などは、行動のあとに飲み込まれる
        if (!endsTurn)
        {
            if (s.skillsKnown) CheckTranscendentUnlock(s); // 手番を続ける行動のあとも解放を判定する
            return;
        }
        NextState(s);
    }

    // 時間停止を終える（GameSystem.ResolveTimeStop。予定はシミュレーションでは近似ですでに起こしてある）
    static void EndTimeStop(BoardSnapshot s, bool endsTurn)
    {
        s.timeStopped = false;
        s.timeStopOwner = -1;
        s.timeStopReleasable = false;
        s.timeStopJustStarted = false;
        s.timeStopRemaining = 0;
        s.heldSquares.Clear();
        foreach (SnapshotPiece p in s.pieces)
        {
            p.frozen = false;
            p.pendingPromote = false;
        }
        if (ResolveKingLoss(s)) return;
        SwallowOpenHoles(s); // 止まっていた間に入った駒を飲み込む
        if (endsTurn) NextState(s);
        else if (s.skillsKnown) CheckTranscendentUnlock(s);
    }

    // 手番を使う行動のあと（GameSystem.NextState → RunTurnEndActions → PassTurn → OnTurnStarted）
    static void NextState(BoardSnapshot s)
    {
        if (s.extraTurn)
        {
            s.extraTurn = false; // 2回行動：同じプレイヤーの手番が続く
            if (s.skillsKnown) CheckTranscendentUnlock(s);
            return;
        }
        // 手番交代の前の自動行動（ファランクス → アンデッド → 世界の終わりの崩壊）。skillsKnown のときだけ
        if (s.skillsKnown && RunTurnEndActions(s)) return;

        // 手番の終わり（TurnState.EndTurn）：後手の手番の終わりなら、期限の来た炎上を鎮火する
        if (s.Current == s.SecondPlayer)
        {
            ExtinguishExpired(s, s.turnNumber);
            ExpireInvincible(s, s.turnNumber);
        }
        s.current = (int)BoardZones.Opponent(s.Current);
        s.moveNumber++;
        // 手番の始まり（TurnState.BeginTurn・OnTurnStarted）：先手の番ならターン数を進め、エナジー +1
        if (s.Current == s.FirstPlayer) s.turnNumber++;
        EndCountersOf(s, s.Current);
        AddEnergy(s, s.Current, s.Mode.TurnEnergy(s.Current)); // 棋士戦のプレイヤーは多め（GameModeDef.PlayerTurnEnergy）
        if (!s.skillsKnown)
        {
            GrantReinforcement(s); // 棋士戦 EX-HARD の援軍（BoardSimulator.Kishi.cs）
            return; // 今までのシミュレーション（詰み・解放は見ない）
        }

        // 詰み（王将が 1 枚のときのみ。GameSystem.IsCheckmated。棋士戦のプレイヤーは、使える魔法があれば詰みにしない）。千日手は局面の記録がないので見ない
        if (SnapshotRules.IsInCheck(s, s.Current) && IsCheckmated(s, s.Current) && !CanGuardByMagic(s, s.Current))
        {
            s.gameOver = true;
            s.winner = (int)BoardZones.Opponent(s.Current);
            return;
        }
        GrantReinforcement(s); // 棋士戦 EX-HARD の援軍（BoardSimulator.Kishi.cs）
        CheckTranscendentUnlock(s);
    }

    // 王将が全部いなくなったプレイヤーがいれば終局（両方なら引き分け）。終わったら true
    static bool ResolveKingLoss(BoardSnapshot s)
    {
        if (s.IsRaid) return ResolveRaid(s); // 討伐任務：ボスの HP 0・王将が倒れた・王将の被弾の上限（BoardSimulator.Boss.cs）
        bool p1 = s.KingCount(PlayerType.Player1) > 0;
        bool p2 = s.KingCount(PlayerType.Player2) > 0;
        if (p1 && p2) return false;
        s.gameOver = true;
        s.winner = !p1 && !p2 ? BoardSnapshot.Draw : (int)(p1 ? PlayerType.Player1 : PlayerType.Player2);
        return true;
    }

    // BoardCells.ExtinguishExpired と同じ：炎上の期限（BurnUntil）が turnNumber 以下なら通常に戻す
    static void ExtinguishExpired(BoardSnapshot s, int turnNumber)
    {
        foreach (SnapshotCell c in s.cells)
        {
            if (!c.IsBurning || (c.burnUntil >= 0 && c.burnUntil > turnNumber)) continue;
            c.state = CellState.Normal;
            c.burnUntil = -1;
        }
    }
}

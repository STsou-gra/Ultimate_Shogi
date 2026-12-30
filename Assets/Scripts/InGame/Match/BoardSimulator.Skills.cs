using System.Collections.Generic;

// 盤面のシミュレーションの続き：必殺技・魔法・手番交代の前の自動行動・超常魔法の解放・詰み（skillsKnown のスナップショットだけ）。
// GameObject の側の処理を、BoardSnapshot の上に移したもの。元のクラスを変えたら、ここも同じように変えること：
//  必殺技 … Special/SpecialKit.cs・Special/*Special.cs・SpecialContext（Step・Capture・Push）・GameSystem.ExecuteSpecial（移動回数・成り）
//  魔法   … Skill/SkillData/*Effect.cs・Skill/MagicKit.cs・GameSystem.SkillBlockReason・ExecuteSkill
//  自動行動 … Skill/PhalanxAdvance.cs・Skill/UndeadMarch.cs・Skill/WorldEndCollapse.cs・Skill/SkillData/WorldEndEffect.cs
//  解放・詰み … Match/TranscendentRules.cs・GameSystem.CheckTranscendentUnlock・IsCheckmated・Rules/GameRules.cs の CheckRules
// 乱数は GameSystem と同じ順に、スナップショットの GameRng（rngSeed・rngState）から引く（同じ状態から始めれば同じ結果になる）
public static partial class BoardSimulator
{
    static int Forward(PlayerType owner) => owner == PlayerType.Player1 ? 1 : -1;

    static GameRng RngOf(BoardSnapshot s) => new GameRng(s.rngSeed, s.rngState);

    // ------------------------------------------------------------
    //  必殺技
    // ------------------------------------------------------------

    static SpecialKind SpecialOf(BoardSnapshot s, SnapshotPiece p)
    {
        if (p == null || p.undead || s.specialKinds == null) return SpecialKind.None; // アンデッドは必殺技を使えない
        int i = (int)p.type;
        return i >= 0 && i < s.specialKinds.Length ? s.specialKinds[i] : SpecialKind.None;
    }

    // 駒 p で必殺技を使えない理由（GameSystem.SpecialBlockReason。使えるなら null。効果の対象があるかは見ない）
    static string SpecialBlockReason(BoardSnapshot s, SnapshotPiece p)
    {
        SpecialKind kind = SpecialOf(s, p);
        if (kind == SpecialKind.None) return "必殺技がありません";
        if (kind == SpecialKind.Unknown) return "シミュレーションできない必殺技です";
        if (IsCoolingDown(s, p)) return "動いたばかりの駒です";
        if (!s.IsSpecialReady(p)) return "まだ必殺技を使えません";
        if (p.frozen) return "この駒はもう動かせない";
        if (s.online) return "オンライン対戦ではまだ使えません";
        return null;
    }

    // 対象を選ぶ技なら選べるマス、選ばない技なら null（SpecialMove.GetTargets）
    static List<MatchSquare> SpecialTargets(BoardSnapshot s, SnapshotPiece p)
    {
        if (SpecialOf(s, p) != SpecialKind.KnightLeap) return null;
        List<MatchSquare> result = new List<MatchSquare>();
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                int x = p.x + dx, y = p.y + dy;
                if (CanLandOn(s, p, x, y)) result.Add(new MatchSquare(x, y));
            }
        }
        return result;
    }

    // SpecialMove.CanUse
    static bool SpecialCanUse(BoardSnapshot s, SnapshotPiece p)
    {
        switch (SpecialOf(s, p))
        {
            case SpecialKind.PawnCharge: return ChargePath(s, p, false).Count > 0;
            case SpecialKind.LancePierce: return ChargePath(s, p, true).Count > 0;
            case SpecialKind.KnightLeap: return SpecialTargets(s, p).Count > 0;
            case SpecialKind.GoldShock:
                foreach (Neighbor n in Neighbors(s, p))
                {
                    if (n.Piece.owner != p.owner) return true;
                }
                return AroundHasBoss(s, p) || Around(p).Exists(c => s.CanHitWall(c.x, c.y)); // 討伐任務のボス・壁が周囲にあれば使える
            case SpecialKind.BishopBeam: return AnyBeamHits(s, p, Diagonal);
            case SpecialKind.RookBeam: return AnyBeamHits(s, p, Orthogonal);
            default: return false;
        }
    }

    // 盤上の駒 p の必殺技の行動（GameSystem.AddPieceActions の必殺技の部分と同じ）
    static void AddSpecialActions(BoardSnapshot s, List<MatchAction> res, SnapshotPiece p)
    {
        if (SpecialBlockReason(s, p) != null || !SpecialCanUse(s, p)) return;
        MatchSquare from = new MatchSquare(p.x, p.y);
        List<MatchSquare> targets = SpecialTargets(s, p);
        if (targets == null)
        {
            res.Add(new MatchAction { type = MatchActionType.Special, from = from });
            return;
        }
        foreach (MatchSquare t in targets)
        {
            MatchAction a = new MatchAction { type = MatchActionType.Special, from = from };
            a.targets.Add(t);
            res.Add(a);
        }
    }

    // 必殺技を使えない理由（GameSystem.PlanSpecial）
    static string SpecialReason(BoardSnapshot s, MatchAction a, PlayerType me)
    {
        SnapshotPiece p = OwnPieceAt(s, a.from, me);
        if (p == null) return "必殺技を使う自分の駒がありません";
        string reason = SpecialBlockReason(s, p);
        if (reason != null) return reason;
        if (!SpecialCanUse(s, p)) return "今は使えない";
        List<MatchSquare> targets = SpecialTargets(s, p);
        if (targets == null) return a.TargetCount > 0 ? "対象を選ばない技です" : null;
        if (a.TargetCount != 1 || !targets.Contains(a.Target)) return "そのマスは選べません";
        return null;
    }

    // 必殺技の効果（GameSystem.ExecuteSpecial）：効果 → 移動回数を 0 に → 敵陣に入る・出ると成る
    static void ApplySpecial(BoardSnapshot s, SnapshotPiece p, MatchSquare target)
    {
        int fromX = p.x;
        // 討伐任務：必殺技は 1 回の発動で 1 回だけボスに当たる（必殺技のダメージ）
        BeginBossEffect(s, BossHit.OfSpecial(p.type));
        switch (SpecialOf(s, p))
        {
            case SpecialKind.PawnCharge: Charge(s, p, false); break;
            case SpecialKind.LancePierce: Charge(s, p, true); break;
            case SpecialKind.KnightLeap: Step(s, p, target.x, target.y); break;
            case SpecialKind.GoldShock:
                EffectHitBoss(s, Around(p)); // 周囲にボスがいれば攻撃（ボスは押せない）
                foreach (Neighbor n in Neighbors(s, p))
                {
                    if (n.Piece.owner == p.owner || !s.Contains(n.Piece)) continue;
                    Push(s, p, n.Piece, n.DX, n.DY);
                }
                HitWallCells(s, Around(p)); // 周囲の壁も 1 回ずつ攻撃する（駒を吹き飛ばしたあと）
                break;
            case SpecialKind.BishopBeam: FireBeams(s, p, Diagonal); break;
            case SpecialKind.RookBeam: FireBeams(s, p, Orthogonal); break;
        }
        EndBossEffect(s);
        if (s.Contains(p))
        {
            p.moveCount = 0;
            if (CanPromote(p, fromX, p.x)) p.promoted = true;
        }
    }

    static readonly MatchSquare[] Orthogonal = { new MatchSquare(1, 0), new MatchSquare(-1, 0), new MatchSquare(0, 1), new MatchSquare(0, -1) };
    static readonly MatchSquare[] Diagonal = { new MatchSquare(1, 1), new MatchSquare(1, -1), new MatchSquare(-1, 1), new MatchSquare(-1, -1) };

    struct Neighbor
    {
        public SnapshotPiece Piece;
        public int DX, DY;
    }

    // 周囲 8 マスの駒（SpecialContext.Neighbors と同じ順）
    static List<Neighbor> Neighbors(BoardSnapshot s, SnapshotPiece p)
    {
        List<Neighbor> result = new List<Neighbor>();
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                SnapshotPiece q = s.At(p.x + dx, p.y + dy);
                if (q == null || q == p || result.Exists(n => n.Piece == q)) continue; // 巨人は最初に見つかったマスで 1 回だけ
                result.Add(new Neighbor { Piece = q, DX = dx, DY = dy });
            }
        }
        return result;
    }

    // 駒 p が (x, y) に入れるか（SpecialContext.CanLandOn：破壊マス以外の 空き / 相手の駒 / 火薬。翼状態の駒は破壊マスにも入れる。鳥は味方の火薬には入れない）
    static bool CanLandOn(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        if (!BoardCells.InBounds(x, y)) return false;
        if (s.IsWall(x, y)) return s.CanAttackWall(p, x, y); // 壁のマスには跳べない（攻撃して跳ね返る）
        if (s.IsBlockedFor(p, x, y)) return false; // 破壊マス・空（飛竜）へは、翼のない駒は跳べない
        if (s.BossAt(x, y)) return true; // 討伐任務：ボスのマスにも跳べる（攻撃して跳ね返る）
        SnapshotPiece t = s.At(x, y);
        if (t != null && t.owner != p.owner && !BoardSnapshot.Detonates(p, t) && s.IsShieldedByWall(x, y)) return false; // 防壁に守られた駒のマスには入れない
        return t == null || t.owner != p.owner || BoardSnapshot.Detonates(p, t);
    }

    // 前方への突進経路（SpecialKit.ChargePath）
    static List<MatchSquare> ChargePath(BoardSnapshot s, SnapshotPiece p, bool pierce)
    {
        List<MatchSquare> path = new List<MatchSquare>();
        int f = Forward(p.Owner);
        int y = p.y;
        for (int x = p.x + f; BoardCells.InBounds(x, y); x += f)
        {
            if (s.IsWall(x, y))
            {
                if (s.CanAttackWall(p, x, y)) path.Add(new MatchSquare(x, y)); // 壁に突っ込む → 攻撃して跳ね返る
                break;
            }
            if (s.IsBlockedFor(p, x, y)) break; // 破壊マスの手前で止まる（翼の駒は破壊マスを通り抜ける）
            if (s.BossAt(x, y))
            {
                path.Add(new MatchSquare(x, y)); // ボスに突っ込む → 攻撃して跳ね返る（討伐任務）
                break;
            }
            SnapshotPiece q = s.At(x, y);
            if (q == null)
            {
                path.Add(new MatchSquare(x, y));
                if (s.IsHazardFor(p, x, y)) break; // 炎上・落とし穴に入ると消失（翼・無敵の駒は通り抜ける）
                continue;
            }
            if (PieceRules.IsExplosive(q.type))
            {
                if (p.HasWing) continue; // 翼の駒は火薬を飛び越える
                path.Add(new MatchSquare(x, y));
                break;
            }
            if (s.IsShieldedByWall(x, y)) break; // 防壁に守られた駒の手前で止まる（討伐任務）
            if (q.owner != p.owner)
            {
                path.Add(new MatchSquare(x, y));
                if (pierce && !q.IsWallPiece) continue; // 防壁は貫けない（攻撃して跳ね返る）
                break;
            }
            break;
        }
        return path;
    }

    // SpecialKit.Charge
    static void Charge(BoardSnapshot s, SnapshotPiece p, bool pierce)
    {
        foreach (MatchSquare sq in ChargePath(s, p, pierce))
        {
            if (Step(s, p, sq.x, sq.y) != true) return;
        }
    }

    struct Beam
    {
        public SnapshotPiece Hit;
        public MatchSquare Direction;
        public bool HitsBoss;       // 討伐任務：ボスに当たって止まった
        public bool HitsWall;       // 攻撃できる壁に当たって止まった
        public MatchSquare End;     // ボス・壁に当たったマス
    }

    // SpecialKit.BeamPlan（当たる駒だけ）
    static List<Beam> BeamPlan(BoardSnapshot s, SnapshotPiece p, MatchSquare[] dirs)
    {
        List<Beam> plan = new List<Beam>();
        foreach (MatchSquare d in dirs)
        {
            Beam beam = new Beam { Direction = d };
            int x = p.x + d.x, y = p.y + d.y;
            while (BoardCells.InBounds(x, y))
            {
                if (s.IsBroken(x, y) && s.At(x, y) == null) break; // 破壊マスの上の駒（翼・無敵）には当たる
                if (s.IsWall(x, y))
                {
                    beam.HitsWall = s.CanHitWall(x, y);
                    beam.End = new MatchSquare(x, y);
                    break;
                }
                if (s.BossAt(x, y))
                {
                    beam.HitsBoss = true;
                    beam.End = new MatchSquare(x, y);
                    break;
                }
                SnapshotPiece q = s.At(x, y);
                if (q != null)
                {
                    // 防壁に守られた駒には当たらない（光線はそこで止まる）
                    if ((q.owner != p.owner || PieceRules.IsExplosive(q.type)) && !s.IsShieldedByWall(x, y)) beam.Hit = q;
                    break;
                }
                x += d.x;
                y += d.y;
            }
            plan.Add(beam);
        }
        return plan;
    }

    static bool AnyBeamHits(BoardSnapshot s, SnapshotPiece p, MatchSquare[] dirs)
    {
        foreach (Beam b in BeamPlan(s, p, dirs))
        {
            if (b.Hit != null || b.HitsBoss || b.HitsWall) return true;
        }
        return false;
    }

    // SpecialKit.FireBeams：各方向で最初に当たった相手の駒を取る（火薬なら爆発）
    static void FireBeams(BoardSnapshot s, SnapshotPiece p, MatchSquare[] dirs)
    {
        PlayerType owner = p.Owner;
        List<SnapshotPiece> hit = new List<SnapshotPiece>(); // 巨人は複数の光線に当たっても 1 回
        foreach (Beam b in BeamPlan(s, p, dirs))
        {
            if (b.HitsBoss)
            {
                EffectHitBoss(s, new List<MatchSquare> { b.End }); // 討伐任務：ボスに当たった光線（何本当たっても 1 回）
                continue;
            }
            if (b.HitsWall)
            {
                s.HitWall(b.End.x, b.End.y);
                continue;
            }
            if (b.Hit == null || !s.Contains(b.Hit) || hit.Contains(b.Hit)) continue;
            hit.Add(b.Hit);
            if (PieceRules.IsExplosive(b.Hit.type)) Explode(s, b.Hit.x, b.Hit.y, null);
            else Capture(s, b.Hit, owner, p, true);
        }
    }

    // SpecialContext.Step：駒 p を (tx, ty) へ動かす。入れたら true / 消失したら false / 取りが防がれて元のマスに残ったら null
    // 討伐任務：ボスのマスへ入ろうとしたら、攻撃して元のマスに残る（null）。必殺技・魔法の中（viaEffect）なら、その技のダメージで 1 回だけ。
    // それ以外（押し出された駒・アンデッドの移動など）は駒の種類のダメージ
    static bool? Step(BoardSnapshot s, SnapshotPiece p, int tx, int ty, bool viaEffect = true)
    {
        if (!s.Contains(p) || !BoardCells.InBounds(tx, ty)) return false;
        if (s.BossAt(tx, ty))
        {
            if (viaEffect && s.bossEffectActive) EffectHitBoss(s, new List<MatchSquare> { new MatchSquare(tx, ty) });
            else DamageBoss(s, BossHit.OfPiece(p.type, p.promoted), new MatchSquare(tx, ty));
            return null;
        }
        if (p.IsInvincible) SmashObstacle(s, p, tx, ty); // 無敵の駒は壁・防壁を一撃で壊して入る
        if (s.IsWall(tx, ty))
        {
            s.HitWall(tx, ty); // 壁へ入ろうとした → 壁を攻撃して（耐久 -1）、元のマスに残る
            return null;
        }
        SnapshotPiece target = s.At(tx, ty);
        if (target != null && target != p && target.owner != p.owner && target.IsWallPiece)
        {
            HitWall(s, target); // 討伐任務：防壁へ入ろうとした → 防壁を攻撃して（HP -1）、元のマスに残る
            return null;
        }
        if (target != null && target != p)
        {
            if (BoardSnapshot.Detonates(p, target)) // 鳥は爆発させずに火薬を取る
            {
                Explode(s, tx, ty, p, p);
                if (!s.Contains(p)) return false;
                if (s.At(tx, ty) != null) return null;
                s.MovePiece(p, tx, ty);
                BlastKing(s, p);
                return EnterCell(s, p, tx, ty);
            }
            if (!Capture(s, target, p.Owner, p)) return s.Contains(p) ? (bool?)null : false; // 無敵の駒を攻撃したら、反射で自分が消えることがある
        }
        s.MovePiece(p, tx, ty);
        return EnterCell(s, p, tx, ty);
    }

    // SpecialContext.Push：駒 q を (dx, dy) へ 1 マス押し出す（盤外なら取り。by は押し出した駒）
    static void Push(BoardSnapshot s, SnapshotPiece by, SnapshotPiece q, int dx, int dy)
    {
        if (!s.Contains(q)) return;
        if (q.IsGiant)
        {
            Capture(s, q, by.Owner, by); // 巨人は押せない：1 回の攻撃になる
            return;
        }
        if (q.IsWallPiece)
        {
            HitWall(s, q); // 防壁は押せない：HP が減る
            return;
        }
        if (s.IsShieldedByWall(q.x, q.y)) return; // 防壁に守られた駒には効かない
        if (q.IsCountering)
        {
            Capture(s, q, by.Owner, by); // カウンター状態の駒は押し出されず、反撃する
            return;
        }
        int tx = q.x + dx, ty = q.y + dy;
        if (!BoardCells.InBounds(tx, ty))
        {
            Capture(s, q, by.Owner, by);
            return;
        }
        if (q.IsInvincible) return; // 無敵の駒は押し出されない
        SnapshotPiece d = s.At(tx, ty);
        if (!s.IsBlockedFor(q, tx, ty) && (d == null || BoardSnapshot.Detonates(q, d))) Step(s, q, tx, ty, false); // ボスのマスへ押されたら、押された駒の種類のダメージ
    }

    // ------------------------------------------------------------
    //  魔法
    // ------------------------------------------------------------

    static SnapshotSkill FindSkill(BoardSnapshot s, PlayerType owner, string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (SnapshotSkill k in s.Player(owner).skills)
        {
            if (k != null && k.id == id) return k;
        }
        return null;
    }

    // owner が編成した Id の魔法の種類（編成していなければ Unknown）
    public static MagicKind MagicKindOf(BoardSnapshot s, PlayerType owner, string id)
    {
        SnapshotSkill k = FindSkill(s, owner, id);
        return k != null ? k.kind : MagicKind.Unknown;
    }

    // GameSystem.SkillBlockReason（使えるなら null）
    static string SkillBlockReason(BoardSnapshot s, PlayerType owner, SnapshotSkill skill)
    {
        if (skill == null || skill.kind == MagicKind.Unknown) return "シミュレーションできない魔法です";
        if (s.Mode.RestrictsMagic && !RaidRules.IsMagicUsable(skill.id)) return RaidRules.MagicBlockedText;
        string sealedMagic = FortressRules.MagicBlockReason(s.FortressFloor, skill.id); // 要塞：階層で使える魔法が決まる
        if (sealedMagic != null) return sealedMagic;
        SnapshotPlayer p = s.Player(owner);
        if (skill.transcendent)
        {
            if (p.transcendentUsed) return "使用済み";
            if (!p.transcendentUnlocked) return "未解放";
        }
        if (p.energy < skill.cost) return "エナジーが足りない";
        if (skill.endsTurn && s.online) return "オンライン対戦ではまだ使えません";
        if (s.timeStopped && skill.kind == MagicKind.DoubleTurn) return "時間停止中は使えません";
        if (s.IsRealtime && skill.kind == MagicKind.DoubleTurn) return "合戦将棋型では使えません（手番がない）";
        if (!SkillCanUse(s, owner, skill)) return "今は使えない";
        return null;
    }

    // SkillEffect.CanUse
    static bool SkillCanUse(BoardSnapshot s, PlayerType owner, SnapshotSkill skill)
    {
        switch (skill.kind)
        {
            case MagicKind.DoubleTurn:
            case MagicKind.TimeStop:
                return !s.timeStopped;
            case MagicKind.UndeadParadise:
                return RevivableFallen(s, owner).Count > 0 && OwnZoneEmptySquares(s, owner).Count > 0;
        }
        if (skill.TargetCount <= 0) return true;
        List<MatchSquare> none = new List<MatchSquare>();
        for (int orient = 0; orient < System.Math.Max(1, skill.OrientCount); orient++)
        {
            for (int x = 0; x < BoardCells.Size; x++)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    if (IsValidTarget(s, owner, skill, none, x, y, orient)) return true;
                }
            }
        }
        return false;
    }

    // 対象選択で、次の対象として (x, y) を選べるか（GameSystem.IsSkillTargetSelectable：範囲が赤くなく、IsValidTarget）
    static bool IsTargetSelectable(BoardSnapshot s, PlayerType owner, SnapshotSkill skill, List<MatchSquare> chosen, int x, int y, int orient)
    {
        if (!BoardCells.InBounds(x, y)) return false;
        if (IsAreaBlocked(s, owner, skill, x, y, orient)) return false;
        return IsValidTarget(s, owner, skill, chosen, x, y, orient);
    }

    // SkillEffect.IsValidTarget（orient は範囲の向き。剣だけが使う）
    static bool IsValidTarget(BoardSnapshot s, PlayerType owner, SnapshotSkill skill, List<MatchSquare> chosen, int x, int y, int orient)
    {
        SnapshotPiece p = s.At(x, y);
        // 討伐任務：自分の駒にかける魔法は王将だけ（MagicKit.IsOwnPiece と同じ）
        if (skill.PicksOwnPiece && s.Mode.MagicTargetsKingOnly && (p == null || p.type != PieceType.King)) return false;
        switch (skill.kind)
        {
            case MagicKind.Shield: return IsOwnPiece(owner, p) && !p.shield && !(p.type == PieceType.King && s.KingShieldWait(owner) > 0);
            case MagicKind.Counter: return IsOwnPiece(owner, p) && !p.counter && !p.IsCountering;
            case MagicKind.Invincible: return IsOwnPiece(owner, p) && !p.IsInvincible && !PieceRules.IsExplosive(p.type);
            case MagicKind.Spark: return IsOwnPiece(owner, p);
            case MagicKind.Sword: return IsOwnPiece(owner, p) && SwordHasTarget(s, p, orient);
            case MagicKind.Pitfall: return IsEmptyNormal(s, x, y);
            case MagicKind.Swap:
                return !chosen.Contains(new MatchSquare(x, y)) && IsOwnPiece(owner, p)
                    && (chosen.Count == 0 || (CanSwapTo(s, p, chosen[0].x, chosen[0].y) && CanSwapTo(s, s.At(chosen[0].x, chosen[0].y), x, y)));
            case MagicKind.Explosion: return true;
            case MagicKind.Phalanx: return IsOwnPiece(owner, p) && p.shield && !p.phalanx && (p.type != PieceType.King || s.Mode.UsesBattleMagicRules);
            case MagicKind.Bomb: return IsOwnPiece(owner, p) && HasBombAim(s, p);
            case MagicKind.Bow: return IsOwnPiece(owner, p) && BowTargets(s, p).Count > 0;
            case MagicKind.Meteor:
            case MagicKind.Cannon:
            case MagicKind.BlackHole:
            {
                // 範囲を選ぶ魔法（SkillEffect.IsAreaSelectable）：範囲が空でなく、選べない原因のマスがない
                List<MatchSquare> area = AreaCells(s, owner, skill, x, y, orient);
                return area != null && area.Count > 0 && AreaBlockers(s, owner, skill, x, y, orient, area).Count == 0;
            }
            default: return true;
        }
    }

    // SkillEffect.IsValidDestination：選んだ対象 chosen から、(x, y) を行き先に選べるか
    static bool IsValidDestination(BoardSnapshot s, PlayerType owner, SnapshotSkill skill, List<MatchSquare> chosen, int x, int y)
    {
        if (chosen.Count == 0 || !BoardCells.InBounds(x, y)) return false;
        switch (skill.kind)
        {
            case MagicKind.Bomb:
            {
                SnapshotPiece p = s.At(chosen[0].x, chosen[0].y);
                return IsOwnPiece(owner, p) && CanBombAim(s, p, x, y);
            }
            case MagicKind.Bow:
            {
                SnapshotPiece p = s.At(chosen[0].x, chosen[0].y);
                return IsOwnPiece(owner, p) && CanBowHit(s, p, x, y);
            }
            default: return false;
        }
    }

    // カーソル (x, y) の範囲が選べない（赤い）か（GameSystem.IsSkillAreaBlocked）
    static bool IsAreaBlocked(BoardSnapshot s, PlayerType owner, SnapshotSkill skill, int x, int y, int orient)
    {
        List<MatchSquare> area = AreaCells(s, owner, skill, x, y, orient);
        if (area == null || area.Count == 0) return false;
        return AreaBlockers(s, owner, skill, x, y, orient, area).Count > 0;
    }

    // SkillEffect.GetAreaCells（範囲を塗らない魔法は null）
    static List<MatchSquare> AreaCells(BoardSnapshot s, PlayerType owner, SnapshotSkill skill, int x, int y, int orient)
    {
        switch (skill.kind)
        {
            case MagicKind.Sword:
            {
                SnapshotPiece p = s.At(x, y);
                return IsOwnPiece(owner, p) ? SwordSquares(s, p, orient) : null;
            }
            case MagicKind.Explosion: return SquareArea(x, y, MatchConfig.ExplosionRadius);
            case MagicKind.Meteor: return SquareArea(x, y, 1);
            case MagicKind.BlackHole: return SquareArea(x, y, MatchConfig.BlackHoleRadius);
            case MagicKind.Cannon: return Band(x, y, false);
            default: return null;
        }
    }

    // SkillEffect.GetAreaBlockers
    static List<MatchSquare> AreaBlockers(BoardSnapshot s, PlayerType owner, SnapshotSkill skill, int x, int y, int orient, List<MatchSquare> area)
    {
        List<MatchSquare> blockers = new List<MatchSquare>();
        switch (skill.kind)
        {
            case MagicKind.Sword:
            {
                SnapshotPiece p = s.At(x, y);
                if (!SwordHasTarget(s, p, orient)) blockers.AddRange(area);
                break;
            }
            case MagicKind.Meteor:
            {
                // 討伐任務（ボスがいる）は敵陣も中心にできる
                bool centerOk = (s.HasBoss || BoardZones.IsOwnZone(owner, x) || BoardZones.ZoneOf(x) == BoardZone.Neutral) && !s.IsBroken(x, y);
                if (!centerOk) blockers.Add(new MatchSquare(x, y));
                blockers.AddRange(KingSquares(s, area));
                break;
            }
            case MagicKind.Cannon:
            case MagicKind.BlackHole:
                blockers.AddRange(KingSquares(s, area));
                break;
        }
        return blockers;
    }

    // 魔法の行動（GameSystem.AddMagicActions と同じ並び：編成の順 → 範囲の向き → 対象を選ぶ順）
    static void AddMagicActions(BoardSnapshot s, List<MatchAction> res, PlayerType player)
    {
        HashSet<string> seen = new HashSet<string>();
        foreach (SnapshotSkill skill in s.Player(player).skills)
        {
            if (skill == null || !seen.Add(skill.id)) continue;
            if (SkillBlockReason(s, player, skill) != null) continue;
            if (skill.TargetCount <= 0)
            {
                res.Add(new MatchAction { type = MatchActionType.Magic, skill = skill.id });
                continue;
            }
            for (int orient = 0; orient < System.Math.Max(1, skill.OrientCount); orient++)
            {
                AddMagicTargets(s, res, player, skill, new List<MatchSquare>(), orient);
            }
        }
    }

    static void AddMagicTargets(BoardSnapshot s, List<MatchAction> res, PlayerType player, SnapshotSkill skill, List<MatchSquare> chosen, int orient)
    {
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (!IsTargetSelectable(s, player, skill, chosen, x, y, orient)) continue;
                chosen.Add(new MatchSquare(x, y));
                if (chosen.Count < skill.TargetCount)
                {
                    AddMagicTargets(s, res, player, skill, chosen, orient);
                }
                else if (!skill.UsesDestination)
                {
                    res.Add(new MatchAction { type = MatchActionType.Magic, skill = skill.id, targets = new List<MatchSquare>(chosen), orient = orient });
                }
                else
                {
                    // 2 段階で選ぶ魔法：行き先ごとに 1 つ（GameSystem.AddMagicTargets と同じく x → y の順）
                    for (int tx = 0; tx < BoardCells.Size; tx++)
                    {
                        for (int ty = 0; ty < BoardCells.Size; ty++)
                        {
                            if (!IsValidDestination(s, player, skill, chosen, tx, ty)) continue;
                            res.Add(new MatchAction { type = MatchActionType.Magic, skill = skill.id, targets = new List<MatchSquare>(chosen), orient = orient, to = new MatchSquare(tx, ty) });
                        }
                    }
                }
                chosen.RemoveAt(chosen.Count - 1);
            }
        }
    }

    // 魔法を使えない理由（GameSystem.PlanMagic）
    static string MagicReason(BoardSnapshot s, MatchAction a, PlayerType me)
    {
        SnapshotSkill skill = FindSkill(s, me, a.skill);
        if (skill == null) return "編成していない魔法です";
        string reason = SkillBlockReason(s, me, skill);
        if (reason != null) return reason;
        if (!skill.UsesDestination && a.to.IsOnBoard) return "行き先を選ばない魔法です";
        if (skill.TargetCount <= 0) return a.TargetCount > 0 ? "対象を選ばない魔法です" : null;
        if (a.TargetCount != skill.TargetCount) return "対象の数が違います";
        if (a.orient < 0 || a.orient >= System.Math.Max(1, skill.OrientCount)) return "範囲の向きが違います";
        List<MatchSquare> chosen = new List<MatchSquare>();
        foreach (MatchSquare t in a.targets)
        {
            if (!IsTargetSelectable(s, me, skill, chosen, t.x, t.y, a.orient)) return "そのマスは選べません";
            chosen.Add(t);
        }
        if (skill.UsesDestination)
        {
            if (!a.to.IsOnBoard) return "行き先がありません";
            if (!IsValidDestination(s, me, skill, chosen, a.to.x, a.to.y)) return "その行き先は選べません";
        }
        return null;
    }

    // 魔法の効果（GameSystem.ExecuteSkill のコストの支払い・超常魔法の使用 → SkillEffect.Execute）
    static void ApplyMagic(BoardSnapshot s, PlayerType owner, SnapshotSkill skill, MatchAction a)
    {
        SnapshotPlayer sp = s.Player(owner);
        sp.energy -= skill.cost;
        if (skill.transcendent) sp.transcendentUsed = true;
        MatchSquare t0 = a.TargetCount > 0 ? a.targets[0] : MatchSquare.None;

        // 討伐任務：魔法は 1 回の発動で 1 回だけボスに当たる（魔法ごとのダメージ。RaidRules.MagicBossDamage）
        BeginBossEffect(s, BossHit.OfMagic(skill.id));
        ApplyMagicEffect(s, owner, skill, a, sp, t0);
        EndBossEffect(s);
    }

    static void ApplyMagicEffect(BoardSnapshot s, PlayerType owner, SnapshotSkill skill, MatchAction a, SnapshotPlayer sp, MatchSquare t0)
    {
        switch (skill.kind)
        {
            case MagicKind.Shield:
            {
                SnapshotPiece p = s.At(t0.x, t0.y);
                if (p != null) p.shield = true;
                break;
            }
            case MagicKind.Phalanx:
            {
                SnapshotPiece p = s.At(t0.x, t0.y);
                if (p != null) p.phalanx = true;
                break;
            }
            case MagicKind.Counter:
            {
                SnapshotPiece p = s.At(t0.x, t0.y);
                if (p == null) break;
                if (s.Mode.UsesBattleMagicRules) p.counterUntil = StateUntil(s, CounterRules.Sec, CounterRules.Turns);
                else p.counter = true;
                break;
            }
            case MagicKind.Invincible:
            {
                SnapshotPiece p = s.At(t0.x, t0.y);
                if (p == null) break;
                p.invincibleUntil = BurnUntilFor(s, InvincibleRules.Turns);
                EraseBlackHolesNearInvincible(s);
                break;
            }
            case MagicKind.Sword:
            {
                if (s.At(t0.x, t0.y) == null) break;
                if (!LaunchStrike(s, StrikeKind.Sword, t0, t0, a.orient, owner)) LandSword(s, owner, t0, a.orient);
                break;
            }
            case MagicKind.Pitfall:
                SetTrap(s, t0.x, t0.y, owner);
                break;
            case MagicKind.DoubleTurn:
                s.extraTurn = true;
                break;
            case MagicKind.Swap:
            {
                SnapshotPiece pa = s.At(a.targets[0].x, a.targets[0].y);
                SnapshotPiece pb = s.At(a.targets[1].x, a.targets[1].y);
                if (pa != null) s.Remove(pa);
                if (pb != null) s.Remove(pb);
                if (pa != null) { pa.x = a.targets[1].x; pa.y = a.targets[1].y; s.Place(pa); }
                if (pb != null) { pb.x = a.targets[0].x; pb.y = a.targets[0].y; s.Place(pb); }
                break;
            }
            case MagicKind.Explosion:
                Explode(s, t0.x, t0.y, null);
                break;
            case MagicKind.ReplicateKing:
            {
                int kx = owner == PlayerType.Player1 ? 0 : 8, ky = 4;
                SnapshotCell cell = s.Cell(kx, ky);
                if (s.At(kx, ky) == null && cell != null && !cell.IsBroken && !cell.IsHazard)
                {
                    s.Place(new SnapshotPiece { type = PieceType.King, owner = (int)owner, x = kx, y = ky });
                }
                break;
            }
            case MagicKind.Meteor:
            {
                List<MatchSquare> area = SquareArea(t0.x, t0.y, 1);
                MeteorStrike strike = new MeteorStrike { at = s.clockTime + s.meteorImpactTicks, x = t0.x, y = t0.y, owner = (int)owner };
                // 合戦将棋型：着弾してから当たる（Tick の LandMeteors）。時間停止中は予定になる（近似ですぐ起こす）
                if (s.IsRealtime && s.meteorImpactTicks > 0 && !s.timeStopped) s.meteors.Add(strike);
                else LandMeteor(s, strike);
                // 合戦将棋型：着弾してから炎上する（meteorIgniteTicks。Tick の IgniteDue が着火する）
                foreach (MatchSquare sq in area) SetBurning(s, sq.x, sq.y, MeteorBurnTurns, s.IsRealtime ? s.meteorIgniteTicks : 0);
                break;
            }
            case MagicKind.BlackHole:
            {
                // 合戦将棋型は、穴が開ききってから飲み込み始める（Tick の TickBlackHoles）。時間停止中・本将棋型・版 13 までの棋譜は発動したときに飲み込む。
                // そのまま開き続ける（合戦将棋型は Tick の TickBlackHoles、本将棋型は AfterAction などの SwallowOpenHoles）。
                // 対局が終わるまで残る。討伐任務（盤上にボスがいる）だけは BlackHoleSec 秒で消える
                // 範囲に無敵の駒がいれば、開いたとたんに消される（何も飲み込まない）
                if (PiecesIn(s, SquareArea(t0.x, t0.y, MatchConfig.BlackHoleRadius)).Exists(q => q.IsInvincible)) break;
                int open = DelaysNow(s) ? Ticks(Durations(s).BlackHoleOpenSec) : 0;
                if (open <= 0) SwallowByBlackHole(s, t0.x, t0.y);
                if (!s.HasBoss || !s.timeStopped) s.blackHoles.Add(BlackHoleField.Open(Now(s) + open, t0.x, t0.y, owner, s.HasBoss));
                break;
            }
            case MagicKind.Cannon:
            {
                if (!LaunchStrike(s, StrikeKind.Cannon, t0, t0, 0, owner)) LandCannon(s, t0);
                break;
            }
            case MagicKind.Bomb:
            {
                if (!LaunchStrike(s, StrikeKind.Bomb, a.to, t0, 0, owner)) LandBomb(s, a.to);
                break;
            }
            case MagicKind.Bow:
            {
                // BowEffect：t0 の駒が a.to を狙って射る。途中に駒・壁・ボスがあれば、いちばん手前のものに当たる
                // （ボスならダメージ・壁なら耐久 -1・火薬なら爆発・相手の駒は取り・味方の駒は消失）
                SnapshotPiece archer = s.At(t0.x, t0.y);
                if (archer == null) break;
                MatchSquare at = BowHitAt(s, archer, a.to.x, a.to.y); // 当たるマスは射た時点で決まる
                if (!s.BossAt(at.x, at.y) && !s.CanHitWall(at.x, at.y) && s.At(at.x, at.y) == null) break;
                if (!LaunchStrike(s, StrikeKind.Bow, at, t0, 0, owner)) LandBow(s, owner, t0, at);
                break;
            }
            case MagicKind.Cataclysm:
                ShuffleCells(s);
                break;
            case MagicKind.WorldEnd:
                if (sp.worldEndSince < 0) sp.worldEndSince = Now(s); // 本将棋型：ターン数 ／ 合戦将棋型：対局の時間
                WorldEndCollapse(s, MatchConfig.WorldEndCells);
                break;
            case MagicKind.UndeadParadise:
            {
                List<PieceType> fallen = RevivableFallen(s, owner);
                GameRng rng = RngOf(s);
                List<MatchSquare> squares = rng.Shuffle(OwnZoneEmptySquares(s, owner));
                s.rngState = rng.State;
                int n = System.Math.Min(fallen.Count, squares.Count);
                sp.fallenInitial.Clear();
                for (int i = 0; i < n; i++)
                {
                    if (s.At(squares[i].x, squares[i].y) != null) continue;
                    s.Place(new SnapshotPiece { type = fallen[i], owner = (int)owner, x = squares[i].x, y = squares[i].y, undead = true });
                }
                break;
            }
            case MagicKind.TimeStop:
                s.timeStopped = true;
                s.timeStopOwner = (int)owner;
                s.timeStopRemaining = TimeStopLimitsMoves(s) ? MatchConfig.TimeStopMoves : -1; // 討伐任務・王将だけ操作は回数の上限なし（-1）
                s.timeStopJustStarted = true;
                s.timeStopReleasable = false;
                s.timeStopElapsed = 0; // 合戦将棋型：止まっている tick（TimeStopSec 秒で解除）
                break;
            case MagicKind.Spark:
                break; // 魔力の火花（SparkEffect）：盤面への効果はない（動作確認用）
        }
    }

    // ------------------------------------------------------------
    //  少しあとで当たる攻撃（GameSystem.Strike.cs と同じ。合戦将棋型だけ）
    // ------------------------------------------------------------

    // 今、発動した攻撃を演出の爆発・着弾まで待たせるか（時間停止中は予定になる：近似ですぐ起こす）
    static bool DelaysNow(BoardSnapshot s) => s.IsRealtime && s.delaysStrikes && !s.timeStopped;

    // 攻撃の予定を入れる（GameSystem.LaunchStrike）。待たないときは false（呼び出し側がその場で当てる）
    static bool LaunchStrike(BoardSnapshot s, StrikeKind kind, MatchSquare to, MatchSquare from, int orient, PlayerType owner)
    {
        int ticks = DelaysNow(s) ? MatchPolicy.StrikeTicksOf(Durations(s), kind) : 0;
        if (ticks <= 0) return false;
        s.strikes.Add(new MagicStrike { at = s.clockTime + ticks, kind = kind, x = to.x, y = to.y, fromX = from.x, fromY = from.y, orient = orient, owner = (int)owner });
        return true;
    }

    // 時刻が now 以下になった攻撃を、発動した順に当てる（GameSystem.LandStrikes）。1 つでも当てたら true
    static bool LandStrikes(BoardSnapshot s, int now)
    {
        bool any = false;
        for (int i = 0; i < s.strikes.Count;)
        {
            MagicStrike m = s.strikes[i];
            if (m.at > now)
            {
                i++;
                continue;
            }
            s.strikes.RemoveAt(i);
            LandStrike(s, m);
            ResolveCounters(s);
            any = true;
        }
        return any;
    }

    static void LandStrike(BoardSnapshot s, MagicStrike m)
    {
        MatchSquare at = new MatchSquare(m.x, m.y), from = new MatchSquare(m.fromX, m.fromY);
        switch (m.kind)
        {
            case StrikeKind.Snipe:
                LandSnipe(s, m.Owner, AttackerAt(s, m.Owner, from), at);
                return;
            case StrikeKind.Explosion:
                HitBossCells(s, SquareArea(m.x, m.y, MatchConfig.ExplosionRadius), BossHit.Explosion);
                return;
            case StrikeKind.PieceStrike:
                HitBossCells(s, GiantRules.StrikeCells((PieceType)m.orient, m.Owner, m.x, m.y), BossHit.OfPiece((PieceType)m.orient, false));
                return;
        }
        // 魔法：1 回の発動で 1 回だけボスに当たる（StrikeKind の名前は魔法の Id と同じ）
        BeginBossEffect(s, BossHit.OfMagic(m.kind.ToString()));
        switch (m.kind)
        {
            case StrikeKind.Bomb: LandBomb(s, at); break;
            case StrikeKind.Sword: LandSword(s, m.Owner, from, m.orient); break;
            case StrikeKind.Bow: LandBow(s, m.Owner, from, at); break;
            case StrikeKind.Cannon: LandCannon(s, at); break;
        }
        EndBossEffect(s);
    }

    // 攻撃した駒（まだ起点のマスにいる、自分の駒。いなければ null）
    static SnapshotPiece AttackerAt(BoardSnapshot s, PlayerType owner, MatchSquare from)
    {
        SnapshotPiece p = s.At(from.x, from.y);
        return p != null && p.Owner == owner ? p : null;
    }

    // ボム（BombEffect.Land）：at を中心に 3×3 の駒がすべて消失（盾は無効。火薬は MatchConfig.ChainExplosion のときだけ誘爆）。
    // 狙うときに王将を巻き込めないのと同じで、飛んでいる間に入ってきた王将は残る
    static void LandBomb(BoardSnapshot s, MatchSquare center)
    {
        List<MatchSquare> area = SquareArea(center.x, center.y, 1);
        List<MatchSquare> chain = new List<MatchSquare>();
        foreach (SnapshotPiece q in PiecesIn(s, area)) // 巨人は 1 回
        {
            if (q.type == PieceType.King) continue;
            MatchSquare at = new MatchSquare(q.x, q.y);
            bool explosive = PieceRules.IsExplosive(q.type);
            if (Vanish(s, q) && MatchConfig.ChainExplosion && explosive) chain.Add(at);
        }
        EffectHitBoss(s, area); // 討伐任務：3×3 がボスに重なれば当たる
        HitWallCells(s, area);  // 範囲の壁は 1 回ずつ攻撃を受ける
        foreach (MatchSquare c in chain) Explode(s, c.x, c.y, null);
    }

    // 剣（SwordEffect.Land）：from から見て orient の向きの 3 マスを斬る（from は発動したときのマス。使った駒が動いても変わらない）
    static void LandSword(BoardSnapshot s, PlayerType owner, MatchSquare from, int orient)
    {
        SnapshotPiece caster = AttackerAt(s, owner, from);
        List<MatchSquare> cells = SwordSquares(s, owner, from.x, from.y, orient);
        List<SnapshotPiece> inRange = PiecesIn(s, cells); // 巨人は 1 回だけ
        EffectHitBoss(s, cells); // 討伐任務：範囲がボスに重なれば斬る
        foreach (SnapshotPiece q in inRange)
        {
            if (!s.Contains(q) || q.Owner == owner || PieceRules.IsExplosive(q.type)) continue;
            Capture(s, q, owner, caster);
        }
        foreach (SnapshotPiece q in inRange)
        {
            if (s.Contains(q) && PieceRules.IsExplosive(q.type)) Explode(s, q.x, q.y, null);
        }
        HitWallCells(s, SwordSquares(s, owner, from.x, from.y, orient)); // 範囲の壁も 1 回ずつ斬る
    }

    // 弓矢（BowEffect.Land）：矢が届いたマス at にあるものに当たる（何もなくなっていれば外れ。飛んでいる間に入ってきた王将は残る）
    static void LandBow(BoardSnapshot s, PlayerType owner, MatchSquare from, MatchSquare at)
    {
        SnapshotPiece target = s.At(at.x, at.y);
        if (s.BossAt(at.x, at.y)) EffectHitBoss(s, new List<MatchSquare> { at });
        else if (s.CanHitWall(at.x, at.y)) s.HitWall(at.x, at.y);
        else if (target == null || target.type == PieceType.King) return;
        else if (PieceRules.IsExplosive(target.type)) Explode(s, at.x, at.y, null);
        else if (target.Owner == owner) Vanish(s, target);
        else Capture(s, target, owner, AttackerAt(s, owner, from), true);
    }

    // 破壊砲（CannonEffect.Land）：帯の駒がすべて消失し、マスが壊れる（撃つまでに入ってきた王将は残り、そのマスは壊れない）
    static void LandCannon(BoardSnapshot s, MatchSquare center)
    {
        List<MatchSquare> cells = Band(center.x, center.y, false);
        // 討伐任務：当たる時点で防壁に守られていた駒のマスは壊さない（防壁は HP が 1 減り、守られた駒は消えない：Vanish）
        List<MatchSquare> kept = cells.FindAll(c => s.IsShieldedByWall(c.x, c.y) || (s.At(c.x, c.y) != null && s.At(c.x, c.y).type == PieceType.King));
        foreach (SnapshotPiece q in PiecesIn(s, cells)) // 巨人は 1 回（生き残れば、そのマスは壊れない：BreakCell）
        {
            if (q.type != PieceType.King) Vanish(s, q);
        }
        EffectHitBoss(s, cells); // 討伐任務：帯がボスに重なれば当たる
        foreach (MatchSquare sq in cells)
        {
            if (!s.BossAt(sq.x, sq.y) && !kept.Contains(sq)) BreakCell(s, sq.x, sq.y); // ボスのいるマスは壊さない
        }
    }

    // 隕石の着弾（MeteorEffect.Land）：その時点で 3×3 にいる駒がすべて消失し、ボスに重なれば当たる。
    // 選ぶときに王将を巻き込めないのと同じで、落下中に入ってきた王将は残る
    // 範囲がすべて空なら激突せずに落ちていき、飛んでいるボスにだけ当たる（2 倍のダメージと気絶。駒・壁には当たらない）
    static void LandMeteor(BoardSnapshot s, MeteorStrike m)
    {
        List<MatchSquare> area = SquareArea(m.x, m.y, 1);
        if (s.FallsIntoSky(area))
        {
            HitBossCells(s, area, BossHit.OfMeteor(true));
            return;
        }
        foreach (SnapshotPiece q in PiecesIn(s, area)) // 巨人は何マス重なっても 1 回
        {
            if (q.type != PieceType.King) Vanish(s, q);
        }
        HitBossCells(s, area, BossHit.OfMeteor(false)); // 炎上はボスに効かない
        HitWallCells(s, area); // 範囲の壁は 1 回ずつ攻撃を受ける
    }

    // 着弾の時刻が now 以下になった隕石を、発動した順に着弾させる（GameSystem.LandMeteors）。1 つでも着弾したら true
    static bool LandMeteors(BoardSnapshot s, int now)
    {
        bool any = false;
        for (int i = 0; i < s.meteors.Count;)
        {
            MeteorStrike m = s.meteors[i];
            if (m.at > now)
            {
                i++;
                continue;
            }
            s.meteors.RemoveAt(i);
            BeginBossEffect(s, BossHit.OfMeteor(false));
            LandMeteor(s, m);
            EndBossEffect(s);
            any = true;
        }
        return any;
    }

    // CPU の先読み用：落下中の隕石と、これから当たる攻撃（ボム・弓矢・狙撃など）を今すぐ当てる（時間を進めずに、当たったあとの局面を評価する）
    public static void LandAllMeteors(BoardSnapshot s)
    {
        if (s.gameOver) return;
        bool any = LandMeteors(s, int.MaxValue);
        if (LandStrikes(s, int.MaxValue)) any = true;
        if (any) ResolveKingLoss(s);
    }

    // ブラックホールが飲み込む（GameSystem.SwallowByBlackHole）：(x, y) を中心とした 5×5 の駒（敵味方問わず。王将は残る）と、炎上・落とし穴・壁がなくなる（破壊マスは変わらない）。
    // 攻撃ではなく丸ごと飲み込むので、盾・巨人と防壁の HP・防壁の後ろの守りは効かず、火薬も爆発しない。手下はほかの倒し方と同じくエナジーになる
    static void SwallowByBlackHole(BoardSnapshot s, int x, int y)
    {
        List<MatchSquare> area = SquareArea(x, y, MatchConfig.BlackHoleRadius);
        foreach (SnapshotPiece q in PiecesIn(s, area))
        {
            if (q.type == PieceType.King || !Kill(s, q)) continue;
            AddEnergy(s, PlayerType.Player1, s.MinionEnergy(q.type));
        }
        foreach (MatchSquare c in area)
        {
            SnapshotCell cell = s.Cell(c.x, c.y);
            if (cell == null || cell.IsBroken) continue;
            cell.state = CellState.Normal;
            cell.burnUntil = -1;
            cell.trap = -1;
            cell.igniteAt = 0;
            cell.igniteUntil = 0;
            cell.ClearWall();
        }
    }

    // 開いているブラックホールが、範囲に入った駒・マスの状態を飲み込む（GameSystem.SwallowOpenHoles）。停止世界の間は何もしない。
    // 本将棋型は行動・自動行動のたびに行う。CPU の先読み（合戦将棋型）でも、次の tick に飲み込まれたあとの局面を評価するために使う
    public static void SwallowOpenHoles(BoardSnapshot s)
    {
        if (s.timeStopped || s.gameOver) return;
        EraseBlackHolesNearInvincible(s);
        foreach (BlackHoleField hole in s.blackHoles) SwallowByBlackHole(s, hole.x, hole.y);
    }

    // 開いているブラックホールを 1 tick 進める（GameSystem.TickBlackHoles）：駒・マスの状態を飲み込み、ボスへダメージ・引き寄せ → 討伐任務では時間が来たら消える。
    // 1 つでも開いていたら true
    static bool TickBlackHoles(BoardSnapshot s)
    {
        EraseBlackHolesNearInvincible(s);
        if (s.blackHoles.Count == 0) return false;
        for (int i = 0; i < s.blackHoles.Count;)
        {
            BlackHoleField hole = s.blackHoles[i];
            if (s.clockTime < hole.since) // まだ開ききっていない
            {
                i++;
                continue;
            }
            SwallowByBlackHole(s, hole.x, hole.y);
            if (s.HasBoss && s.clockTime > hole.since) BossEngine<SnapshotPiece>.BlackHoleTick(new SnapshotBossHost(s), hole);
            if (s.clockTime >= hole.until) s.blackHoles.RemoveAt(i);
            else i++;
        }
        return true;
    }

    // MeteorEffect.BurnTurns
    const int MeteorBurnTurns = 10;

    // MagicKit.IsOwnPiece：自分の駒（アンデッドは選べない）
    static bool IsOwnPiece(PlayerType owner, SnapshotPiece p)
    {
        return p != null && p.Owner == owner && !p.undead && !p.IsGiant; // 巨人も選べない（盾・ファランクス・カウンター・魔法の起点にできない）
    }

    // MagicKit.IsEmptyNormal：駒がいない通常状態（破壊・炎上・落とし穴がない）のマス（時間停止中、予定の駒が残るマスは除く）
    static bool IsEmptyNormal(BoardSnapshot s, int x, int y)
    {
        if (!BoardCells.InBounds(x, y) || s.At(x, y) != null || s.BossAt(x, y)) return false; // ボスのマスも除く
        if (s.timeStopped && s.heldSquares.Contains(new MatchSquare(x, y))) return false;
        SnapshotCell c = s.Cell(x, y);
        return c.state == CellState.Normal && !c.HasTrap && !s.boss.NoPlace(x, y); // 月面要塞の空洞・氷漬けのマスも除く
    }

    // MagicKit.OwnZoneEmptySquares（x → y の順）
    static List<MatchSquare> OwnZoneEmptySquares(BoardSnapshot s, PlayerType owner)
    {
        List<MatchSquare> result = new List<MatchSquare>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            if (!BoardZones.IsOwnZone(owner, x)) continue;
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (IsEmptyNormal(s, x, y)) result.Add(new MatchSquare(x, y));
            }
        }
        return result;
    }

    // MagicKit.RevivableFallen（王将以外。倒された順）
    static List<PieceType> RevivableFallen(BoardSnapshot s, PlayerType owner)
    {
        List<PieceType> result = new List<PieceType>();
        foreach (PieceType t in s.Player(owner).fallenInitial)
        {
            if (t != PieceType.King) result.Add(t);
        }
        return result;
    }

    // SwapPieceEffect.CanStandOn：駒 p が入れ替えで (x, y) に移れるか（破壊マス・落とし穴は翼状態の駒だけ）
    static bool CanSwapTo(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        if (p == null) return true;
        if (s.IsBlockedFor(p, x, y)) return false;
        SnapshotCell cell = s.Cell(x, y);
        return cell == null || !cell.HasTrap || p.HasWing;
    }

    // MagicKit.FrontSquares：前方 1×3（盤外・駒のいない破壊マスは除く。破壊マスの上の駒（翼・無敵）には届く）
    static List<MatchSquare> FrontSquares(BoardSnapshot s, SnapshotPiece p)
    {
        List<MatchSquare> result = new List<MatchSquare>();
        if (p == null) return result;
        int x = p.x + Forward(p.Owner);
        for (int y = p.y - 1; y <= p.y + 1; y++)
        {
            if (!BoardCells.InBounds(x, y) || (s.IsBroken(x, y) && s.At(x, y) == null)) continue;
            result.Add(new MatchSquare(x, y));
        }
        return result;
    }

    // MagicKit.FrontEnemies
    static List<SnapshotPiece> FrontEnemies(BoardSnapshot s, SnapshotPiece p)
    {
        List<SnapshotPiece> result = new List<SnapshotPiece>();
        foreach (SnapshotPiece q in PiecesIn(s, FrontSquares(s, p)))
        {
            if (q.owner != p.owner) result.Add(q); // 巨人は何マス重なっても 1 つ
        }
        return result;
    }

    // MagicKit.FrontHasWall
    static bool FrontHasWall(BoardSnapshot s, SnapshotPiece p)
    {
        return FrontSquares(s, p).Exists(c => s.CanHitWall(c.x, c.y));
    }

    // MagicKit.SwordSquares：剣の範囲（向き orient の 3 マス。盤外・駒のいない破壊マスは除く）
    static List<MatchSquare> SwordSquares(BoardSnapshot s, SnapshotPiece p, int orient)
    {
        return p == null ? new List<MatchSquare>() : SwordSquares(s, p.Owner, p.x, p.y, orient);
    }

    // (x, y) から見た剣の範囲
    static List<MatchSquare> SwordSquares(BoardSnapshot s, PlayerType owner, int x, int y, int orient)
    {
        List<MatchSquare> result = PieceRules.SwordSquares(owner, x, y, orient);
        result.RemoveAll(c => !BoardCells.InBounds(c.x, c.y) || (s.IsBroken(c.x, c.y) && s.At(c.x, c.y) == null));
        return result;
    }

    // MagicKit.SwordHasTarget：剣の範囲に斬れるもの（相手の駒・壁・討伐任務のボス）があるか
    static bool SwordHasTarget(BoardSnapshot s, SnapshotPiece p, int orient)
    {
        if (p == null) return false;
        foreach (MatchSquare c in SwordSquares(s, p, orient))
        {
            SnapshotPiece q = s.At(c.x, c.y);
            if (q != null && q.owner != p.owner) return true;
            if ((s.HasBoss && s.BossAt(c.x, c.y)) || s.CanHitWall(c.x, c.y)) return true;
        }
        return false;
    }

    // MagicKit.CanBombAim：2 マス先（5×5 の外周）のマスで、そこを中心とした 3×3 にどちらの王将もいないか（破壊マスにも落ちる）
    static bool CanBombAim(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        return p != null && BoardCells.InBounds(x, y) && PieceRules.IsBombRange(p.x, p.y, x, y) && KingSquares(s, SquareArea(x, y, 1)).Count == 0;
    }

    // 駒 p が狙えるマスが 1 つでもあるか
    static bool HasBombAim(BoardSnapshot s, SnapshotPiece p)
    {
        for (int aim = 0; aim < PieceRules.BombAimCount; aim++)
        {
            MatchSquare c = PieceRules.BombLanding(p.Owner, p.x, p.y, aim);
            if (CanBombAim(s, p, c.x, c.y)) return true;
        }
        return false;
    }

    // MagicKit.CanBowHit：駒 p から見えるマスにいる、王将以外の相手の駒・壁・ボスのマス（途中で王将・守られた駒に当たるなら狙えない）
    static bool CanBowHit(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        if (p == null || !BoardCells.InBounds(x, y) || !PieceRules.IsInView(p.Owner, p.x, x)) return false;
        SnapshotPiece q = s.At(x, y);
        if (!s.BossAt(x, y) && !s.CanHitWall(x, y) && (q == null || q.owner == p.owner)) return false;
        MatchSquare at = BowHitAt(s, p, x, y);
        if (s.BossAt(at.x, at.y)) return true;
        if (s.Cell(at.x, at.y).IsWall) return s.CanHitWall(at.x, at.y);
        SnapshotPiece hit = s.At(at.x, at.y);
        return hit != null && hit.type != PieceType.King && !(hit.owner != p.owner && s.IsShieldedByWall(at.x, at.y));
    }

    // MagicKit.BowHitAt：(x, y) を狙った矢が当たるマス（軌道の上でいちばん手前の駒・壁・ボス）
    static MatchSquare BowHitAt(BoardSnapshot s, SnapshotPiece p, int x, int y)
    {
        foreach (MatchSquare c in PieceRules.ArrowPath(p.x, p.y, x, y))
        {
            if (s.BossAt(c.x, c.y) || s.Cell(c.x, c.y).IsWall || s.At(c.x, c.y) != null) return c;
        }
        return new MatchSquare(x, y);
    }

    // MagicKit.BowTargets：駒 p が弓矢で狙えるマス
    static List<MatchSquare> BowTargets(BoardSnapshot s, SnapshotPiece p)
    {
        List<MatchSquare> result = new List<MatchSquare>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (CanBowHit(s, p, x, y)) result.Add(new MatchSquare(x, y));
            }
        }
        return result;
    }

    // MagicKit.SquareArea
    static List<MatchSquare> SquareArea(int cx, int cy, int r)
    {
        // 並びは MagicKit.SquareArea と同じ（Prototype の squareArea：x の大きい方から、y の小さい方から）
        List<MatchSquare> result = new List<MatchSquare>();
        for (int x = cx + r; x >= cx - r; x--)
        {
            for (int y = cy - r; y <= cy + r; y++)
            {
                if (BoardCells.InBounds(x, y)) result.Add(new MatchSquare(x, y));
            }
        }
        return result;
    }

    // MagicKit.Band（並びは Prototype の band と同じ：x の大きい方から）
    static List<MatchSquare> Band(int x, int y, bool horizontal)
    {
        List<MatchSquare> result = new List<MatchSquare>();
        int mx = System.Math.Max(1, System.Math.Min(7, x));
        int my = System.Math.Max(1, System.Math.Min(7, y));
        for (int a = 0; a < 9; a++)
        {
            for (int b = -1; b <= 1; b++)
            {
                result.Add(horizontal ? new MatchSquare(mx - b, a) : new MatchSquare(8 - a, my + b));
            }
        }
        return result;
    }

    // MagicKit.KingSquares
    static List<MatchSquare> KingSquares(BoardSnapshot s, List<MatchSquare> cells)
    {
        List<MatchSquare> result = new List<MatchSquare>();
        foreach (MatchSquare c in cells)
        {
            SnapshotPiece q = s.At(c.x, c.y);
            if (q != null && q.type == PieceType.King) result.Add(c);
        }
        return result;
    }

    // ------------------------------------------------------------
    //  マスの状態（GameSystem.BreakCell・SetBurning・SetTrap と BoardCells）
    // ------------------------------------------------------------

    static void BreakCell(BoardSnapshot s, int x, int y)
    {
        SnapshotCell c = s.Cell(x, y);
        if (c == null || c.IsBroken) return;
        SnapshotPiece q = s.At(x, y);
        if (q != null && (q.IsWallPiece || s.IsShieldedByWall(x, y))) return; // 討伐任務：防壁・防壁に守られた駒のマスは壊さない
        if (q != null && q.IsGiant) return; // 巨人のマスは壊れない（巨人への攻撃は呼び出し側で 1 回だけ当てる：破壊砲・世界の終わり）
        c.state = CellState.Broken;
        c.burnUntil = -1;
        c.igniteAt = 0;
        c.igniteUntil = 0;
        c.trap = -1;
        c.ClearWall(); // 壁は崩れる
        if (q != null && !q.wing) Vanish(s, q); // 魔法「翼」の駒は残る（鳥は消失する）
    }

    // delayTicks：合戦将棋型で、炎上し始めるまでの tick（0 ならすぐ）。炎上の長さは着火してから数える
    static void SetBurning(BoardSnapshot s, int x, int y, int turns, int delayTicks)
    {
        SnapshotCell c = s.Cell(x, y);
        if (c == null || c.IsBlocked || s.NeverBurns(x, y) || turns <= 0) return; // 破壊マス・壁・空は炎上しない
        int until = BurnUntilFor(s, turns); // 本将棋型：最後のターン ／ 合戦将棋型：期限の clockTime
        if (delayTicks > 0)
        {
            // BoardCells.ScheduleBurning：着火は早い方・期限は遅い方
            int at = s.clockTime + delayTicks;
            c.igniteAt = c.igniteAt > 0 ? System.Math.Min(c.igniteAt, at) : at;
            c.igniteUntil = System.Math.Max(c.igniteUntil, until + delayTicks);
            return;
        }
        BurnUntil(c, until);
    }

    // BoardCells.SetBurningUntil：すでに炎上中なら、終わるのが遅い方を残す
    static void BurnUntil(SnapshotCell c, int until)
    {
        if (c.IsBlocked) return;
        c.burnUntil = c.IsBurning && c.burnUntil >= 0 ? System.Math.Max(c.burnUntil, until) : until;
        c.state = CellState.Burning;
    }

    // BoardCells.IgniteDue：着火の時刻が now 以下になったマスを炎上させる（待つ間に壁が建ったマスは炎上しない）
    static void IgniteDue(BoardSnapshot s, int now)
    {
        for (int i = 0; i < s.cells.Length; i++)
        {
            SnapshotCell c = s.cells[i];
            if (c.igniteAt <= 0 || c.igniteAt > now) continue;
            int until = c.igniteUntil;
            c.igniteAt = 0;
            c.igniteUntil = 0;
            GameHelper.CalcPanelPosition(out int x, out int y, i);
            if (!s.NeverBurns(x, y)) BurnUntil(c, until);
        }
    }

    static void SetTrap(BoardSnapshot s, int x, int y, PlayerType owner)
    {
        SnapshotCell c = s.Cell(x, y);
        if (c == null || s.At(x, y) != null || c.state != CellState.Normal || c.HasTrap) return;
        c.trap = (int)owner;
    }

    // 天変地異（GameSystem.ShuffleCells）：破壊されていないマスを、駒・マスの状態ごと入れ替える
    static void ShuffleCells(BoardSnapshot s)
    {
        List<MatchSquare> squares = new List<MatchSquare>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                SnapshotPiece q = s.At(x, y);
                if (!s.IsBroken(x, y) && !(q != null && q.IsGiant)) squares.Add(new MatchSquare(x, y)); // 巨人のマスも動かさない
            }
        }
        GameRng rng = RngOf(s);
        List<MatchSquare> from = rng.Shuffle(squares);
        s.rngState = rng.State;

        MoveCells(s, from, squares);
    }

    // from[i] のマスの状態と駒を squares[i] へ移す（from と squares は同じマスの集まり。マスの効果は発動しない。天変地異・月面要塞の回る床）
    static void MoveCells(BoardSnapshot s, List<MatchSquare> from, List<MatchSquare> squares)
    {
        // squares[i] には from[i] にあった駒・マスの状態が入る
        SnapshotPiece[] pieceAt = new SnapshotPiece[squares.Count];
        SnapshotCell[] cellAt = new SnapshotCell[squares.Count];
        for (int i = 0; i < squares.Count; i++)
        {
            pieceAt[i] = s.At(from[i].x, from[i].y);
            cellAt[i] = s.Cell(from[i].x, from[i].y);
        }
        foreach (SnapshotPiece p in pieceAt)
        {
            if (p != null) s.Remove(p);
        }
        for (int i = 0; i < squares.Count; i++)
        {
            s.cells[GameHelper.CalcPanelNum(squares[i].x, squares[i].y)] = cellAt[i];
            SnapshotPiece p = pieceAt[i];
            if (p == null) continue;
            p.x = squares[i].x;
            p.y = squares[i].y;
            s.Place(p);
        }
    }

    // 世界の終わりの崩壊 1 回分（WorldEndEffect.Collapse・GameSystem.PickWorldEndCells）
    static void WorldEndCollapse(BoardSnapshot s, int n)
    {
        List<MatchSquare> pool = WorldEndCandidates(s);
        if (pool.Count == 0 || n <= 0) return;
        GameRng rng = RngOf(s);
        List<MatchSquare> shuffled = rng.Shuffle(pool);
        s.rngState = rng.State;
        List<MatchSquare> picked = shuffled.GetRange(0, System.Math.Min(n, shuffled.Count));
        // 巨人は何マス崩れても 1 回の攻撃（生き残れば、そのマスは崩れない：BreakCell）
        foreach (SnapshotPiece g in PiecesIn(s, picked))
        {
            if (g.IsGiant) Vanish(s, g);
        }
        foreach (MatchSquare c in picked) BreakCell(s, c.x, c.y);
    }

    // GameSystem.WorldEndCandidates：破壊されていない、王将がいないマス
    static List<MatchSquare> WorldEndCandidates(BoardSnapshot s)
    {
        List<MatchSquare> pool = new List<MatchSquare>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (s.IsBroken(x, y)) continue;
                SnapshotPiece q = s.At(x, y);
                if (q != null && q.type == PieceType.King) continue;
                pool.Add(new MatchSquare(x, y));
            }
        }
        return pool;
    }

    // MatchState.WorldEndCellsThisRound（発動した時刻（Now）の分は発動したときに崩れているので数えない）
    static int WorldEndCellsThisRound(BoardSnapshot s)
    {
        int n = 0, now = Now(s);
        foreach (SnapshotPlayer p in s.players)
        {
            if (p.worldEndSince >= 0 && p.worldEndSince < now) n += MatchConfig.WorldEndCells;
        }
        return n;
    }

    // ------------------------------------------------------------
    //  手番交代の前の自動行動（GameSystem.RunTurnEndActions：ファランクス → アンデッド → 世界の終わりの崩壊）
    // ------------------------------------------------------------

    // 自動行動を行う。王将がいなくなって終局したら true
    static bool RunTurnEndActions(BoardSnapshot s)
    {
        PlayerType side = s.Current;
        RunPhalanx(s, side);
        if (ResolveKingLoss(s)) return true;
        SwallowOpenHoles(s); // 開いているブラックホールに入った駒は、自動行動ごとに飲み込まれる
        RunUndead(s, side);
        if (ResolveKingLoss(s)) return true;
        SwallowOpenHoles(s);
        if (side == s.SecondPlayer && WorldEndCellsThisRound(s) > 0) WorldEndCollapse(s, WorldEndCellsThisRound(s));
        return ResolveKingLoss(s);
    }

    // PhalanxAdvance.Run
    static void RunPhalanx(BoardSnapshot s, PlayerType owner)
    {
        if (s.IsRealtime && s.Mode.UsesBattleMagicRules) return; // 今の決まりの合戦将棋型では、自動では動かない
        List<SnapshotPiece> list = new List<SnapshotPiece>();
        foreach (SnapshotPiece p in s.Grid)
        {
            if (p != null && p.Owner == owner && p.phalanx) list.Add(p);
        }
        if (list.Count == 0) return;
        int f = Forward(owner);
        list.Sort((a, b) =>
        {
            int byRank = (b.x - a.x) * f;
            return byRank != 0 ? byRank : a.y - b.y;
        });
        foreach (SnapshotPiece p in list)
        {
            if (!s.Contains(p)) continue;
            if (s.Mode.UsesBattleMagicRules) PhalanxMarch(s, p);
            else PhalanxAct(s, p);
            ResolveCounters(s); // 槍の取りがカウンターに無効にされたら反撃される（1 体ごと。PhalanxAdvance.Run）
            if (IsDecided(s)) return;
        }
    }

    static void PhalanxAct(BoardSnapshot s, SnapshotPiece p)
    {
        int f = Forward(p.Owner);
        int fromX = p.x, tx = p.x + f, ty = p.y;
        SnapshotPiece q = BoardCells.InBounds(tx, ty) ? s.At(tx, ty) : null;
        if (BoardCells.InBounds(tx, ty) && !s.IsBlockedFor(p, tx, ty) && !s.BossAt(tx, ty) && (q == null || BoardSnapshot.Detonates(p, q)))
        {
            if (Step(s, p, tx, ty, false) != true) return;
            if (CanPromote(p, fromX, p.x)) p.promoted = true;
        }
        // 討伐任務：前方 1×3 にボスがいれば槍のダメージ（ボスの前では前進しない）
        if (FrontHasBoss(s, p)) HitBossCells(s, FrontSquares(s, p), BossHit.Phalanx);
        // 前方 1×3 の相手の駒を取る（盾は有効。火薬は爆発）
        List<SnapshotPiece> targets = FrontEnemies(s, p);
        foreach (SnapshotPiece t in targets)
        {
            if (!s.Contains(t) || PieceRules.IsExplosive(t.type)) continue;
            Capture(s, t, p.Owner, p);
        }
        foreach (SnapshotPiece t in targets)
        {
            if (s.Contains(t) && PieceRules.IsExplosive(t.type)) Explode(s, t.x, t.y, null);
        }
        // 前方 1×3 の壁も突く（爆発に巻き込まれて自分が消えたら突かない）
        if (s.Contains(p)) HitWallCells(s, FrontSquares(s, p));
    }

    // UndeadMarch.Run
    static void RunUndead(BoardSnapshot s, PlayerType owner)
    {
        PlayerType enemy = BoardZones.Opponent(owner);
        if (s.HasBoss && !s.IsPlayerSeat(enemy))
        {
            RunUndeadRaid(s, owner); // 討伐任務：相手の王将の代わりにボスへ進む（BoardSimulator.Boss.cs）
            return;
        }
        if (s.KingCount(enemy) == 0) return;
        List<SnapshotPiece> order = new List<SnapshotPiece>();
        foreach (SnapshotPiece p in s.Grid)
        {
            if (p != null && p.Owner == owner && p.undead) order.Add(p);
        }
        if (order.Count == 0) return;
        // UndeadMarch.HasWork：動ける駒が 1 体でもいれば動く
        bool any = false;
        foreach (SnapshotPiece p in order)
        {
            if (UndeadMoves(s, p).Count > 0) { any = true; break; }
        }
        if (!any) return;

        List<int> dist = order.ConvertAll(p => KingDistance(s, p, enemy));
        List<int> index = new List<int>();
        for (int i = 0; i < order.Count; i++) index.Add(i);
        index.Sort((a, b) => dist[a] != dist[b] ? dist[a] - dist[b] : a - b);
        foreach (int i in index)
        {
            SnapshotPiece p = order[i];
            if (s.KingCount(enemy) == 0 || s.KingCount(owner) == 0) break;
            if (!s.Contains(p)) continue;
            MatchSquare? m = ChooseUndeadMove(s, p);
            if (!m.HasValue) continue;
            int fromX = p.x;
            if (Step(s, p, m.Value.x, m.Value.y) == true)
            {
                p.moveCount++;
                if (CanPromote(p, fromX, p.x)) p.promoted = true;
            }
            ResolveCounters(s); // 取りがカウンターに無効にされたら反撃される（1 体ごと。UndeadMarch.Run）
        }
    }

    // UndeadMarch.Moves：通常の動きのうち、炎上・落とし穴のマスを除く
    static List<MatchSquare> UndeadMoves(BoardSnapshot s, SnapshotPiece p)
    {
        List<MatchSquare> result = new List<MatchSquare>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (s.IsHazardFor(p, x, y) || s.MoveAttacksWall(p, x, y)) continue; // 壁は攻撃しない
                if (CanMoveTo(s, p, x, y)) result.Add(new MatchSquare(x, y));
            }
        }
        return result;
    }

    // UndeadMarch.Choose（乱数は対局の GameRng。同じ距離で同じ優先度の手が複数あれば引く）
    static MatchSquare? ChooseUndeadMove(BoardSnapshot s, SnapshotPiece p)
    {
        List<MatchSquare> moves = UndeadMoves(s, p);
        if (moves.Count == 0) return null;
        PlayerType enemy = BoardZones.Opponent(p.Owner);
        SnapshotPiece king = NearestKing(s, p, enemy);
        if (king == null) return null;
        foreach (MatchSquare m in moves)
        {
            SnapshotPiece q = s.At(m.x, m.y);
            if (q != null && q.Owner == enemy && q.type == PieceType.King) return m;
        }
        int best = int.MaxValue;
        foreach (MatchSquare m in moves) best = System.Math.Min(best, Chebyshev(m.x, m.y, king.x, king.y));
        List<MatchSquare> closest = moves.FindAll(m => Chebyshev(m.x, m.y, king.x, king.y) == best);
        List<MatchSquare> takes = closest.FindAll(m =>
        {
            SnapshotPiece q = s.At(m.x, m.y);
            return q != null && q.owner != p.owner && !BoardSnapshot.Detonates(p, q);
        });
        List<MatchSquare> pool = takes.Count > 0 ? takes : closest;
        GameRng rng = RngOf(s);
        MatchSquare pick = rng.Pick(pool);
        s.rngState = rng.State;
        return pick;
    }

    static SnapshotPiece NearestKing(BoardSnapshot s, SnapshotPiece p, PlayerType enemy)
    {
        SnapshotPiece best = null;
        int bestD = int.MaxValue;
        foreach (SnapshotPiece k in s.Grid)
        {
            if (k == null || k.Owner != enemy || k.type != PieceType.King) continue;
            int d = Chebyshev(p.x, p.y, k.x, k.y);
            if (d < bestD)
            {
                bestD = d;
                best = k;
            }
        }
        return best;
    }

    static int KingDistance(BoardSnapshot s, SnapshotPiece p, PlayerType enemy)
    {
        SnapshotPiece k = NearestKing(s, p, enemy);
        return k != null ? Chebyshev(p.x, p.y, k.x, k.y) : int.MaxValue;
    }

    static int Chebyshev(int ax, int ay, int bx, int by)
    {
        return System.Math.Max(System.Math.Abs(ax - bx), System.Math.Abs(ay - by));
    }

    // ------------------------------------------------------------
    //  超常魔法の解放（GameSystem.CheckTranscendentUnlock・TranscendentRules.Progress）と詰み（GameSystem.IsCheckmated）
    // ------------------------------------------------------------

    // 両プレイヤー分：相手の駒が自陣にいて、盤上の駒数（火薬を除く）が相手のほうが多ければ解放（一度解放したらそのまま）
    public static void CheckTranscendentUnlock(BoardSnapshot s)
    {
        if (s.Mode.TranscendentUnlockedFromStart) return; // 討伐任務：最初から解放済み（判定しない）
        foreach (PlayerType owner in new[] { PlayerType.Player1, PlayerType.Player2 })
        {
            SnapshotPlayer sp = s.Player(owner);
            if (sp.transcendentUnlocked) continue;
            bool invaded = false;
            int mine = 0, theirs = 0;
            foreach (SnapshotPiece p in s.pieces)
            {
                if (p.Owner != owner && BoardZones.IsOwnZone(owner, p.x)) invaded = true;
                if (PieceRules.IsExplosive(p.type)) continue;
                if (p.Owner == owner) mine++;
                else theirs++;
            }
            if (invaded && theirs > mine) sp.transcendentUnlocked = true;
        }
    }

    // 棋士戦のプレイヤー：使える魔法が 1 つでもあれば、王手の逃げ場がなくても詰みにしない（GameSystem.CanGuardByMagic）
    public static bool CanGuardByMagic(BoardSnapshot s, PlayerType side)
    {
        if (!s.Mode.IsSoloKingSeat(side)) return false;
        foreach (SnapshotSkill skill in s.Player(side).skills)
        {
            if (skill != null && SkillBlockReason(s, side, skill) == null) return true;
        }
        return false;
    }

    // 王手を回避できる手（駒の移動・狙撃・持ち駒を打つ）が 1 つもないか（GameSystem.IsCheckmated。魔法・必殺技・錬成は含めない）
    public static bool IsCheckmated(BoardSnapshot s, PlayerType side)
    {
        SnapshotPiece[] grid = s.Grid;
        for (int i = 0; i < grid.Length; i++)
        {
            SnapshotPiece p = grid[i];
            if (p == null || p.Owner != side || p.undead || !BoardSnapshot.IsAnchor(p, i)) continue;
            for (int x = 0; x < BoardCells.Size; x++)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    if (CanMoveTo(s, p, x, y) && SnapshotRules.IsMoveSafe(s, p, x, y)) return false;
                }
            }
        }
        foreach (SnapshotPiece p in s.Grid)
        {
            if (p == null || p.Owner != side || !PieceRules.IsSniper(p.type)) continue;
            foreach (MatchSquare t in SnipeTargets(s, p))
            {
                if (SnapshotRules.IsSnipeSafe(s, p, t.x, t.y)) return false;
            }
        }
        foreach (PieceType type in PieceRules.HandOrder)
        {
            if (s.HandCount(side, type) <= 0) continue;
            for (int x = 0; x < BoardCells.Size; x++)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    if (CanDropTo(s, side, type, x, y) && SnapshotRules.IsDropSafe(s, side, type, x, y)) return false;
                }
            }
        }
        return true;
    }
}

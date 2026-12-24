// 通常魔法「壁」の耐久のテスト（BoardSnapshot.HitWall・BoardCells.HitWall）：敵味方問わず 5 回（MatchConfig.WallHp）攻撃されると壊れる。
// 壊れる決まりは Unity 版だけなので、Prototype のテストはない。座標は Unity のまま（x = 段、y = 筋。先手の前は +x）
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestWall()
    {
        TestWallMoves();
        TestWallCheck();
        TestWallSpecials();
        TestWallMagic();
        TestWallTurnEnd();
        TestWallRaid();
        TestWallState();
        TestWallRandom();
    }

    static SnapshotCell PutWall(BoardSnapshot s, int x, int y, PlayerType owner, int hp = 0)
    {
        SnapshotCell c = s.Cell(x, y);
        c.state = CellState.Wall;
        c.wall = (int)owner;
        c.wallHp = hp;
        return c;
    }

    static int WallHpAt(BoardSnapshot s, int x, int y) => s.Cell(x, y).WallHpLeft;

    // 移動での攻撃：先手・後手のどちらの攻撃でも 1 ずつ減り、5 回目で通常のマスに戻る
    static void TestWallMoves()
    {
        Check(MatchConfig.WallHp == 5, "壁: 耐久は 5");
        foreach (PlayerType builder in new[] { P1, P2 })
        {
            BoardSnapshot s = Basic();
            PutWall(s, 4, 4, builder);
            SnapshotPiece mine = Put(s, PieceType.GoldGeneral, P1, 3, 4);
            SnapshotPiece foe = Put(s, PieceType.GoldGeneral, P2, 5, 4);
            for (int i = 1; i <= 4; i++)
            {
                MatchAction a = i % 2 == 1 ? Mv(3, 4, 4, 4) : Mv(5, 4, 4, 4);
                int e = s.players[i % 2 == 1 ? 0 : 1].energy;
                Check(BoardSimulator.Apply(s, a) && WallHpAt(s, 4, 4) == 5 - i && s.Cell(4, 4).IsWall, $"壁（{builder}）: {i} 回目の攻撃で耐久 {5 - i}");
                Check(mine.x == 3 && foe.x == 5 && s.At(4, 4) == null, $"壁（{builder}）: {i} 回目の攻撃で駒は元のマスに残る");
            }
            Check(mine.moveCount == 2 && foe.moveCount == 2, "壁: 攻撃も移動として数える");
            Check(BoardSimulator.Apply(s, Mv(3, 4, 4, 4)), "壁: 5 回目の攻撃");
            SnapshotCell c = s.Cell(4, 4);
            Check(c.state == CellState.Normal && c.wall == -1 && c.wallHp == 0 && mine.x == 3, "壁: 5 回目で崩れて通常のマスに戻る（駒は進まない）");
            Check(BoardSimulator.Apply(s, Mv(5, 4, 4, 4)) && foe.x == 4, "壁: 崩れたあとは入れる");
        }

        // 走り駒は壁の手前まで動けて、壁そのものも選べる。先へは行けない。桂は飛び越せる。王将も攻撃できる。打てない
        BoardSnapshot r = Basic();
        PutWall(r, 4, 4, P2);
        SnapshotPiece rook = Put(r, PieceType.Rook, P1, 2, 4);
        SnapshotPiece knight = Put(r, PieceType.Knight, P1, 3, 3);
        Check(BoardSimulator.CanMoveTo(r, rook, 3, 4) && BoardSimulator.CanMoveTo(r, rook, 4, 4) && !BoardSimulator.CanMoveTo(r, rook, 5, 4), "壁: 飛車は壁まで（先へは行けない）");
        Check(BoardSimulator.CanMoveTo(r, knight, 5, 4) && BoardSimulator.CanMoveTo(r, knight, 5, 2), "壁: 桂は飛び越せる");
        r.players[0].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)]++;
        Check(!BoardSimulator.LegalActions(r, P1).Any(a => a.type == MatchActionType.Drop && a.to.x == 4 && a.to.y == 4), "壁: 持ち駒は打てない");
        PutWall(r, 1, 1, P1);
        Check(BoardSimulator.Apply(r, Mv(0, 0, 1, 1)) && WallHpAt(r, 1, 1) == 4 && r.At(0, 0) != null, "壁: 王将も、自分の壁も攻撃できる");

        // 敵陣の壁を攻撃したら成れる（防壁と同じ）
        BoardSnapshot p = Basic();
        PutWall(p, 6, 4, P2);
        SnapshotPiece silver = Put(p, PieceType.SilverGeneral, P1, 5, 4);
        Check(BoardSimulator.Apply(p, Mv(5, 4, 6, 4, true)) && silver.promoted && silver.x == 5, "壁: 敵陣の壁を攻撃したら成れる");

        // 巨人：先頭の 1 列の壁を全部、一撃で崩して跳ね返る
        BoardSnapshot g = Basic();
        SnapshotPiece giant = Put(g, PieceType.Giant, P1, 3, 4);
        giant.hp = GiantRules.MaxHp;
        PutWall(g, 6, 3, P1); PutWall(g, 6, 5, P2, 1);
        Check(BoardSimulator.GiantMoves(g, giant).Select(m => m.x).SequenceEqual(new[] { 5, 6 }), "壁: 巨人は壁のある列まで");
        Check(BoardSimulator.Apply(g, Mv(3, 4, 6, 4)) && giant.x == 3 && giant.moveCount == 1, "壁: 巨人は跳ね返る");
        Check(g.Cell(6, 3).state == CellState.Normal && g.Cell(6, 3).wall == -1 && g.Cell(6, 5).state == CellState.Normal, "壁: 巨人は先頭の 1 列の壁を、耐久に関係なく一撃で崩す");
        PutWall(g, 6, 2, P1);
        g.current = (int)P1;
        Check(BoardSimulator.Apply(g, Mv(3, 4, 6, 4)) && giant.x == 5 && WallHpAt(g, 6, 2) == 5, "壁: 崩したあとは進める・列の外の壁は減らない");

        // 狙撃
        BoardSnapshot n = Basic();
        PutWall(n, 6, 2, P2); PutWall(n, 1, 7, P1);
        SnapshotPiece sniper = Put(n, PieceType.Sniper, P1, 2, 4);
        Check(BoardSimulator.SnipeTargets(n, sniper).Count == 2, "壁: 狙撃で撃てる（敵味方問わず）");
        Check(BoardSimulator.Apply(n, MatchAction.Snipe(new Vector2Int(2, 4), new Vector2Int(6, 2))) && WallHpAt(n, 6, 2) == 4 && n.Current == P2, "壁: 狙撃で耐久が減り、手番を使う");
    }

    // 王手・詰み：壁は利きをさえぎったまま。壁への攻撃では王手を防げない
    static void TestWallCheck()
    {
        BoardSnapshot s = Empty(3, P1);
        Put(s, PieceType.King, P1, 0, 4);
        Put(s, PieceType.King, P2, 8, 8);
        Put(s, PieceType.Rook, P2, 7, 4);
        PutWall(s, 4, 4, P1, 1);
        Check(!SnapshotRules.IsInCheck(s, P1), "壁: 飛車の利きをさえぎる");
        s.Cell(4, 4).state = CellState.Normal; s.Cell(4, 4).ClearWall();
        Check(SnapshotRules.IsInCheck(s, P1), "壁: なくなれば王手");
        SnapshotPiece gold = Put(s, PieceType.GoldGeneral, P1, 2, 2);
        SnapshotPiece sniper = Put(s, PieceType.Sniper, P1, 0, 0);
        PutWall(s, 3, 2, P1);
        Check(BoardSimulator.CanMoveTo(s, gold, 3, 2) && !SnapshotRules.IsMoveSafe(s, gold, 3, 2), "壁: 壁への攻撃では王手を防げない");
        Check(!SnapshotRules.IsSnipeSafe(s, sniper, 3, 2) && SnapshotRules.IsSnipeSafe(s, sniper, 7, 4), "壁: 壁を撃っても王手は防げない");
    }

    static BoardSnapshot SpecialBoard(PieceType type, out SnapshotPiece p)
    {
        BoardSnapshot s = Known(Basic());
        p = Put(s, type, P1, 3, 4);
        p.moveCount = 5;
        return s;
    }

    static void TestWallSpecials()
    {
        // 突撃・貫通槍：壁の手前まで進んで攻撃する
        foreach (PieceType t in new[] { PieceType.Pawn, PieceType.Lance })
        {
            BoardSnapshot s = SpecialBoard(t, out SnapshotPiece p);
            PutWall(s, 6, 4, P2);
            SnapshotPiece behind = Put(s, PieceType.GoldGeneral, P2, 7, 4);
            Check(BoardSimulator.Apply(s, Spc(3, 4)) && p.x == 5 && WallHpAt(s, 6, 4) == 4 && s.Contains(behind), $"壁: {t} の突進は手前で止まり、耐久が 1 減る");
        }
        // 天馬跳躍：壁を選べて、元のマスに残る
        {
            BoardSnapshot s = SpecialBoard(PieceType.Knight, out SnapshotPiece p);
            PutWall(s, 5, 5, P1);
            Check(BoardSimulator.Apply(s, Spc(3, 4, 5, 5)) && p.x == 3 && p.y == 4 && WallHpAt(s, 5, 5) == 4, "壁: 天馬跳躍で攻撃して、元のマスに残る");
        }
        // 金剛衝：周囲の壁を全部。押された駒がぶつかっても減らない（周囲 8 マスの外の壁）
        {
            BoardSnapshot s = SpecialBoard(PieceType.GoldGeneral, out SnapshotPiece _);
            PutWall(s, 4, 5, P1); PutWall(s, 2, 4, P2); PutWall(s, 5, 4, P2);
            SnapshotPiece foe = Put(s, PieceType.Pawn, P2, 4, 4);
            Check(BoardSimulator.Apply(s, Spc(3, 4)) && WallHpAt(s, 4, 5) == 4 && WallHpAt(s, 2, 4) == 4, "壁: 金剛衝は周囲の壁を 1 回ずつ攻撃する");
            Check(foe.x == 4 && foe.y == 4 && WallHpAt(s, 5, 4) == 5, "壁: 押された駒は壁で止まり、その壁の耐久は減らない");
            BoardSnapshot alone = SpecialBoard(PieceType.GoldGeneral, out SnapshotPiece _);
            Check(!BoardSimulator.CanApply(alone, Spc(3, 4)), "壁: 周囲に何もなければ金剛衝は使えない");
            PutWall(alone, 4, 4, P2);
            Check(BoardSimulator.CanApply(alone, Spc(3, 4)), "壁: 周囲に壁があれば金剛衝を使える");
        }
        // 光線：壁で止まり、壁に当たる
        foreach (PieceType t in new[] { PieceType.Rook, PieceType.Bishop })
        {
            BoardSnapshot s = SpecialBoard(t, out SnapshotPiece _);
            int y = t == PieceType.Rook ? 4 : 6;
            PutWall(s, 5, y, P2, 1);
            SnapshotPiece behind = Put(s, PieceType.GoldGeneral, P2, 6, t == PieceType.Rook ? 4 : 7);
            Check(BoardSimulator.Apply(s, Spc(3, 4)) && s.Cell(5, y).state == CellState.Normal && s.Contains(behind), $"壁: {t} の光線は壁で止まり、壁を崩す");
        }
    }

    static void TestWallMagic()
    {
        BoardSnapshot Ready(string id)
        {
            BoardSnapshot b = Known(Basic(), new[] { id });
            b.players[0].energy = 30;
            b.players[0].transcendentUnlocked = true;
            return b;
        }
        // 剣：前方 1×3 の壁だけでも使える
        {
            BoardSnapshot s = Ready("Sword");
            Put(s, PieceType.GoldGeneral, P1, 3, 4);
            Check(!BoardSimulator.CanApply(s, Mg("Sword", (3, 4))), "壁: 前方に何もなければ剣は使えない");
            PutWall(s, 4, 3, P1); PutWall(s, 4, 5, P2); PutWall(s, 5, 4, P2);
            Check(BoardSimulator.Apply(s, Mg("Sword", (3, 4))) && WallHpAt(s, 4, 3) == 4 && WallHpAt(s, 4, 5) == 4 && WallHpAt(s, 5, 4) == 5, "壁: 剣は前方 1×3 の壁を 1 回ずつ斬る");
        }
        // ボム・隕石・爆発：3×3 の壁に 1 回ずつ
        {
            BoardSnapshot s = Ready("Bomb");
            Put(s, PieceType.GoldGeneral, P1, 2, 4);
            PutWall(s, 4, 4, P1); PutWall(s, 5, 5, P2, 1); PutWall(s, 6, 4, P2);
            Check(BoardSimulator.Apply(s, MgTo("Bomb", 2, 4, 4, 4)) && WallHpAt(s, 4, 4) == 4 && !s.Cell(5, 5).IsWall && WallHpAt(s, 6, 4) == 5, "壁: ボムは 3×3 の壁を 1 回ずつ攻撃する");
        }
        {
            BoardSnapshot s = Ready("Meteor");
            PutWall(s, 4, 4, P1); PutWall(s, 5, 5, P2, 1);
            Check(BoardSimulator.Apply(s, Mg("Meteor", (4, 4))) && WallHpAt(s, 4, 4) == 4 && !s.Cell(4, 4).IsBurning && s.Cell(5, 5).IsBurning, "壁: 隕石で 1 減り、残った壁は炎上しない（崩れたマスは炎上する）");
        }
        {
            BoardSnapshot s = Ready("Shield");
            Put(s, PieceType.Gunpowder, P2, 4, 4);
            Put(s, PieceType.GoldGeneral, P1, 3, 4);
            PutWall(s, 5, 5, P1); PutWall(s, 5, 3, P2);
            Check(BoardSimulator.Apply(s, Mv(3, 4, 4, 4)) && WallHpAt(s, 5, 5) == 4 && WallHpAt(s, 5, 3) == 4, "壁: 火薬の爆発で 1 ずつ減る");
        }
        // 弓矢
        {
            BoardSnapshot s = Ready("Bow");
            Put(s, PieceType.GoldGeneral, P1, 3, 4);
            PutWall(s, 6, 1, P2);
            Check(BoardSimulator.Apply(s, MgTo("Bow", 3, 4, 6, 1)) && WallHpAt(s, 6, 1) == 4, "壁: 弓矢で 1 減る");
        }
        // 破壊砲はマスごと壊す
        {
            BoardSnapshot s = Ready("Cannon");
            PutWall(s, 4, 4, P1);
            Check(BoardSimulator.Apply(s, Mg("Cannon", (4, 4))) && s.Cell(4, 4).IsBroken && s.Cell(4, 4).wall == -1 && s.Cell(4, 4).wallHp == 0, "壁: 破壊砲はマスごと壊す");
        }
    }

    // 手番の終わりの自動行動：ファランクスの槍は壁を突く。アンデッドは壁を攻撃しない
    static void TestWallTurnEnd()
    {
        BoardSnapshot s = Known(Basic());
        SnapshotPiece ph = Put(s, PieceType.SilverGeneral, P1, 3, 4);
        ph.phalanx = true;
        PutWall(s, 4, 4, P2); PutWall(s, 4, 3, P1, 1);
        Check(BoardSimulator.Apply(s, Mv(0, 0, 0, 1)) && ph.x == 3 && WallHpAt(s, 4, 4) == 4 && !s.Cell(4, 3).IsWall, "壁: ファランクスは壁の前で止まり、前方 1×3 の壁を突く");

        BoardSnapshot u = Known(Basic());
        SnapshotPiece dead = Put(u, PieceType.Pawn, P1, 3, 4);
        dead.undead = true;
        PutWall(u, 4, 4, P2);
        Check(BoardSimulator.Apply(u, Mv(0, 0, 0, 1)) && dead.x == 3 && WallHpAt(u, 4, 4) == 5, "壁: アンデッドは壁を攻撃しない");
    }

    // 討伐任務：ボスの攻撃でも減る・王将の体当たり（攻撃の間隔が付く）・ボスは壁へ進めない
    static void TestWallRaid()
    {
        BoardSnapshot s = Raid();
        FreezeAi(s);
        PutWall(s, 4, 4, P1);
        PutWall(s, 4, 5, P1, 1);
        BossEngine<SnapshotPiece>.HitCells(Host(s), new List<MatchSquare> { new MatchSquare(4, 4), new MatchSquare(4, 5), new MatchSquare(4, 6) }, "sweep");
        Check(WallHpAt(s, 4, 4) == 4 && s.Cell(4, 5).state == CellState.Normal, "壁（討伐）: ボスの攻撃でも 1 ずつ減る");

        // 前へ進む手下（軍歩兵）は、前の壁を攻撃してとどまる（崩したら進む）
        BoardSnapshot d = RaidD();
        FreezeAi(d);
        ClearEnemies(d, PieceType.GunJu); // 王将が撃たれて負けないように
        SnapshotPiece foot = EnemyP(d, PieceType.GunFu, 0, 3, false); // (5, 0)
        SnapshotCell front = PutWall(d, 4, 0, P1, 2);
        for (int sec = 0; sec < 20 && front.IsWall; sec++)
        {
            BoardSimulator.Advance(d, MatchPolicy.SecToTicks(1));
            Check(!front.IsWall || foot.x == 5, "壁（討伐）: 軍歩兵は壁の前でとどまる");
        }
        Check(front.state == CellState.Normal, "壁（討伐）: 軍歩兵が壁を崩す");
        for (int sec = 0; sec < 5 && foot.x == 5; sec++) BoardSimulator.Advance(d, MatchPolicy.SecToTicks(1));
        Check(foot.x == 4, "壁（討伐）: 崩したあとは進む");

        // 軍銃兵：照準を固めたマスに壁が建っていれば、壁に当たる
        BoardSnapshot j = RaidD();
        FreezeAi(j);
        SnapshotPiece gunner = EnemyP(j, PieceType.GunJu, 8, 0, false);
        PutWall(j, 3, 2, P1);
        gunner.aim = new AimData { active = true, target = 1, hasCell = true, x = 3, y = 2, locked = true };
        gunner.gunNext = j.clockTick + 1;
        BoardSimulator.Advance(j, 2);
        Check(WallHpAt(j, 3, 2) == 4, "壁（討伐）: 軍銃兵の弾が壁に当たる");

        // 炎の息：吐き始めに 1 回だけ当たる（吐いている間は減らない）
        BossDef hiryu = HiryuLevels[0];
        using (FixedOn(hiryu, "hiryuBreath"))
        {
            BoardSnapshot b = RaidH(hiryu);
            BoardSimulator.Advance(b, MatchPolicy.SecToTicks(hiryu.CooldownSec) + 3 * Sec - 1);
            Check(b.boss.ai.phase == BossAiState.Telegraph, "壁（討伐）: 炎の息の予告");
            b.boss.ai.cells = new List<MatchSquare> { new MatchSquare(3, 6), new MatchSquare(2, 6) };
            PutWall(b, 3, 6, P1);
            BoardSimulator.Advance(b, 1);
            Check(WallHpAt(b, 3, 6) == 4, "壁（討伐）: 炎の息は吐き始めに当たる");
            BoardSimulator.Advance(b, Sec);
            Check(b.boss.ai.phase == BossAiState.Acting && WallHpAt(b, 3, 6) == 4, "壁（討伐）: 吐いている間は減らない");
        }

        SnapshotPiece king = KingOf(s);
        s.MovePiece(king, 3, 4);
        MatchAction hit = Own(Mv(3, 4, 4, 4), P1);
        Check(BoardSimulator.Apply(s, hit) && WallHpAt(s, 4, 4) == 3 && king.x == 3, "壁（討伐）: 王将の体当たり");
        Check(king.cooldownUntil - s.clockTick == MatchPolicy.SecToTicks(GameModes.BossRaid.KingAttackCooldownSec), $"壁（討伐）: 攻撃の間隔が付く（{king.cooldownUntil - s.clockTick}）");
        Check(!BoardSimulator.CanApply(s, hit), "壁（討伐）: 間隔の間は続けて攻撃できない");
    }

    // 局面の書き出し・ハッシュ・千日手・版 7 までの棋譜の決まり
    static void TestWallState()
    {
        BoardCells cells = new BoardCells();
        cells.SetWall(4, 4, P2);
        string Key(BoardCells c) { System.Text.StringBuilder sb = new System.Text.StringBuilder(); c.AppendKey(sb); return sb.ToString(); }
        string Hash(BoardCells c) => MatchHash.BuildText(new MatchSnapshot { cells = c.Capture() });
        string key0 = Key(cells), hash0 = Hash(cells);
        Check(cells.At(4, 4).WallHp == 5 && hash0.Contains("[\"Wall\",1]"), "壁: 傷がなければ、ハッシュは今までと同じ");
        List<CellChange> changes = new List<CellChange>();
        cells.Changed += (x, y, c) => changes.Add(c);
        Check(!cells.HitWall(4, 4) && cells.At(4, 4).WallHp == 4, "壁（本体）: 耐久 4");
        Check(Key(cells) != key0 && Hash(cells) != hash0, "壁: 傷ついたら、千日手の同じ局面・ハッシュも変わる");
        BoardCells back = new BoardCells();
        back.Restore(cells.Capture());
        Check(back.At(4, 4).WallHp == 4 && back.At(4, 4).WallOwner == P2 && Hash(back) == Hash(cells), "壁: 書き出して読み直しても耐久が残る");
        back.Restore(new List<CellSnapshot> { new CellSnapshot { x = 1, y = 1, state = CellState.Wall, burnUntil = -1, trap = -1, wall = 0 } });
        Check(back.At(1, 1).WallHp == 5, "壁: 耐久のない局面データは、傷のない壁として読む");
        for (int i = 0; i < 3; i++) cells.HitWall(4, 4);
        Check(cells.HitWall(4, 4) && !cells.IsWall(4, 4) && cells.At(4, 4).WallHp == 0 && cells.At(4, 4).WallOwner == null && !cells.HitWall(4, 4), "壁（本体）: 5 回で崩れる");
        Check(changes.SequenceEqual(new[] { CellChange.WallHit, CellChange.WallHit, CellChange.WallHit, CellChange.WallHit, CellChange.WallBroken }), "壁（本体）: 変化の通知");
        cells.SetWall(4, 4, P1);
        Check(cells.At(4, 4).WallHp == 5, "壁: 建て直せば耐久 5");

        BoardSnapshot s = Basic();
        PutWall(s, 4, 4, P1, 2);
        BoardSnapshot copy = BoardSnapshot.FromJson(s.ToJson());
        Check(WallHpAt(copy, 4, 4) == 2 && WallHpAt(s.Clone(), 4, 4) == 2, "壁: スナップショットの JSON・写し");

        // 版 7 までの棋譜：攻撃できず、壊れない
        cells.WallsUnbreakable = true;
        Check(!cells.CanHitWall(4, 4) && !cells.HitWall(4, 4) && cells.At(4, 4).WallHp == 5, "壁（版 7）: 本体の壁は壊れない");
        BoardSnapshot old = Known(Basic(), new[] { "Bomb" });
        old.unbreakableWalls = true;
        old.players[0].energy = 30;
        PutWall(old, 4, 4, P2);
        SnapshotPiece gold = Put(old, PieceType.GoldGeneral, P1, 3, 4);
        Put(old, PieceType.GoldGeneral, P1, 2, 4);
        Check(!BoardSimulator.CanMoveTo(old, gold, 4, 4), "壁（版 7）: 移動先に選べない");
        Check(BoardSimulator.Apply(old, MgTo("Bomb", 2, 4, 4, 4)) && WallHpAt(old, 4, 4) == 5, "壁（版 7）: ボムでも壊れない");
    }

    // 壁だらけの盤でランダムに指しても、駒が壁のマスに入らず、耐久が範囲を外れない
    static void TestWallRandom()
    {
        System.Random r = new System.Random(20);
        int hits = 0, broken = 0;
        for (int game = 0; game < 40; game++)
        {
            BoardSnapshot s = Known(Basic(), new[] { "Sword", "Bomb", "Meteor", "Bow" }, new[] { "Sword", "Bomb", "Meteor", "Bow" }, (uint)game + 1);
            foreach (PlayerType o in new[] { P1, P2 })
            {
                foreach (PieceType t in new[] { PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook, PieceType.Sniper, PieceType.SilverGeneral })
                {
                    PlaceRandom(s, r, t, o);
                }
                PlaceGiant(s, r, o);
                s.players[(int)o].energy = 30;
            }
            for (int k = 0; k < 14; k++)
            {
                int x = r.Next(9), y = r.Next(9);
                if (s.At(x, y) == null) PutWall(s, x, y, r.Next(2) == 0 ? P1 : P2, 1 + r.Next(5));
            }
            for (int m = 0; m < 80 && !s.gameOver; m++)
            {
                List<MatchAction> legal = BoardSimulator.LegalActions(s, s.Current);
                if (legal.Count == 0) break;
                int before = Enumerable.Range(0, 81).Sum(i => s.cells[i].WallHpLeft), walls = s.cells.Count(c => c.IsWall);
                Check(BoardSimulator.Apply(s, legal[r.Next(legal.Count)]), "壁（ランダム）: 合法手を当てはめられる");
                int after = Enumerable.Range(0, 81).Sum(i => s.cells[i].WallHpLeft);
                hits += before - after;
                broken += walls - s.cells.Count(c => c.IsWall);
                Check(after <= before && s.cells.All(c => c.IsWall ? c.WallHpLeft >= 1 && c.WallHpLeft <= 5 : c.wallHp == 0 && c.wall == -1), "壁（ランダム）: 耐久が範囲を外れた");
                Check(Enumerable.Range(0, 81).All(i => !s.cells[i].IsWall || s.Grid[i] == null), "壁（ランダム）: 駒が壁のマスに入った");
            }
        }
        Check(hits > 0 && broken > 0, "壁（ランダム）: 壁が攻撃されていない");
        Log($"wall random: 40 局・減った耐久 {hits}・崩れた壁 {broken}");
    }
}

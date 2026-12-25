// 天空要塞（要塞の HARD。BossDefs.YousaiHard・Match/SkyFortressEngine.cs）のテスト。
//  ・階層：中央の 3×3 の床と天使駒 10 体 ／ 「田」の字の床と狙撃手型 4 体・戦士型 10 体 ／ 「王」の字の床と飛車型・角行型・巨天使 4 体 ／ 番人 ／ 天空王
//  ・攻撃の間隔と速さ・照準が止まる時刻・めった斬りで翼を失う・飛んでいる間は無敵
//  ・古い棋譜（版 17 まで）の天空要塞は、要塞と同じ仕組みのまま
// 座標は Unity のまま（x = 段：九段 = 0、y = 9 − 筋）。5一 = (8, 4)・5五 = (4, 4)
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestSkyFortress()
    {
        TestSkyDefs();
        TestSkyFloors();
        TestSkyFloor1();
        TestSkyFloor2();
        TestSkyFloor3();
        TestSkyGiants();
        TestSkyOldFloor3();
        TestSkyFlurry();
        TestSkyBodies();
        TestSkyKing();
        TestSkyOldKifu();
        TestSkyRandom();
    }

    static BossDef SKY => BossDefs.YousaiHard;

    static BoardSnapshot RaidS(uint seed = 1, PieceType[] forge = null)
    {
        BoardSnapshot s = Kassen(seed, new[] { "Bow", "Sword", "Shield", "Bomb", "Meteor" }, new string[0]);
        BoardSimulator.SetupRaid(s, SKY, RaidRules.KingStartFormation(new RaidFormation { forgePicks = (forge ?? new[] { PieceType.Giant, PieceType.Bird }).ToList() }, SKY));
        return s;
    }

    static BoardSnapshot RaidSAt(int floor, uint seed = 1, PieceType[] forge = null)
    {
        BoardSnapshot s = RaidS(seed, forge);
        if (floor > 1) MoonEngine<SnapshotPiece>.EnterFloor(Host(s), floor);
        return s;
    }

    static List<SnapshotPiece> SkyUnits(BoardSnapshot s) => s.pieces.Where(p => PieceRules.IsSkyPiece(p.type)).ToList();

    // 王将が倒れないように回復しながら進める。起きた通知を返す
    static List<BossEvent> SkyRun(BoardSnapshot s, float sec, Func<bool> until = null)
    {
        List<BossEvent> all = new List<BossEvent>();
        s.bossEvents = new List<BossEvent>();
        for (int i = 0; i < T(sec) && !s.gameOver && !(until != null && until()); i++)
        {
            s.raid.kingHits = 0;
            s.bossEvents.Clear();
            BoardSimulator.Tick(s);
            foreach (BossEvent e in s.bossEvents) e.Until = s.clockTime; // 起きた時刻（この確認の中だけ）
            all.AddRange(s.bossEvents);
        }
        return all;
    }

    // 敵の駒を全部倒す
    static void SkyClear(BoardSnapshot s)
    {
        foreach (SnapshotPiece p in SkyUnits(s)) Host(s).Smash(p);
    }

    static readonly string[] OldSkyKing = { "maouStep", "maouJump", "maouSlash" }; // 天空王の、前からの技

    static void TestSkyDefs()
    {
        Check(SKY.IsMoon && SKY.IsSkyFort && SKY.IsFortress && !SKY.IsMoonBody && SKY.Hp == 200 && SKY.W == 3 && SKY.CooldownSec == 3f, "天空要塞: 天空王は 3×3・HP 200・間隔 3 秒");
        Check(BossDefs.SkyGiant.Hp == 10 && BossDefs.SkyGiant.W == 3 && BossDefs.SkySentinel.Hp == 30 && BossDefs.SkySentinel.W == 1 && BossDefs.SkySentinel.CooldownSec == 3f, "天空要塞: 巨天使は 3×3・HP 10、番人は 1×1・HP 30");
        Check(!BossDefs.YousaiExHard.IsSkyFort && !BossDefs.Yousai.IsMoon, "天空要塞: ほかの要塞は違う");
        foreach (BossDef d in new[] { BossDefs.SkyGiant, BossDefs.SkySentinel })
        {
            Check(BossDefs.ById(d.Id) == d && d.IsMoonBody && BossDefs.MainOf(d) == SKY && !BossDefs.All.Contains(d) && BossDefs.Validate(d).Count == 0, $"{d.Id}: 引ける・一覧には出ない");
        }
        foreach (BossAttackDef a in new[] { SKY, BossDefs.SkyGiant, BossDefs.SkySentinel }.SelectMany(d => d.Attacks).Select(e => BossAttacks.ById(e.Id)).Distinct())
        {
            if (a == null) { Check(false, "天空要塞: 攻撃の定義がない"); continue; }
            if (OldSkyKing.Contains(a.Id))
            {
                Check(!a.IsMoon && SKY.TelegraphOf(a) == 3f && BossDefs.Yousai.TelegraphOf(a) == a.TelegraphSec, $"{a.Name}: 天空王が使うときは速さ 3 秒（大魔王は今までのまま）");
                continue;
            }
            Check(SkyRules.Owns(a.Id) && a.IsMoon, $"{a.Id}: 天空要塞の攻撃");
            if (a == BossAttacks.SkyBow) Check(a.TelegraphSec == 5f && a.LockSecBefore == 3f && a.Retarget && SKY.LockSecOf(a) == 3f, "弓矢: 速さ 5 秒・3 秒前に照準が止まる");
            else if (!a.Harmless && !a.Invulnerable) Check(a.TelegraphSec == 3f, $"{a.Name}: 攻撃の速さは 3 秒");
        }
        string[] all = { "skySword", "skyLongSword", "skySpin", "skySpinMove", "skyGuard", "skyPhalanx", "skyBow" };
        Check(all.All(id => SKY.Attacks.Any(e => e.Id == id) && BossDefs.SkySentinel.Attacks.Any(e => e.Id == id)), "剣・縦斬り・回転斬り・旋回移動・盾・ファランクス・弓矢は、番人と天空王の両方が使う");
        Check(new[] { "skySummon", "skyForge" }.All(id => SKY.Attacks.Any(e => e.Id == id)) && new[] { "skyFlash", "skyFly" }.All(id => BossDefs.SkySentinel.Attacks.Any(e => e.Id == id)), "召喚と錬成は天空王、一閃と飛翔は番人");
        Check(OldSkyKing.All(id => SKY.Attacks.Any(e => e.Id == id) && !BossDefs.SkyGiant.Attacks.Concat(BossDefs.SkySentinel.Attacks).Any(e => e.Id == id)), "進撃・跳躍・斬り払いは天空王だけが使う");
        Check(new[] { "skyLongSword", "skySpin", "skyFlurry", "skyGuard", "skyPhalanx" }.All(id => BossDefs.SkyGiant.Attacks.Any(e => e.Id == id)), "巨天使の攻撃");
        foreach (PieceType t in PieceNames.All.Where(PieceRules.IsSkyPiece))
        {
            Check(PieceRules.IsMinion(t) && !PieceRules.IsGiant(t) && !PieceRules.GoesToHand(t) && !PieceRules.CanPromote(t) && PieceValues.MinionGain(t) > 0 && PieceNames.Full(t).Length > 0, $"{PieceNames.Full(t)}: ボスの席の駒");
        }
        Check(PieceNames.All.Count(PieceRules.IsSkyPiece) == 6, "天使駒は 6 種類");
    }

    // 床の形・王将の始めのマス・出口
    static void TestSkyFloors()
    {
        string[][] want =
        {
            // 画面の向き（上が一段）。# が床
            new[] { ".........", ".........", ".........", "...###...", "...###...", "...###...", ".........", ".........", "........." },
            new[] { "#########", "#...#...#", "#.#.#.#.#", "#...#...#", "#########", "#...#...#", "#.#.#.#.#", "#...#...#", "#########" },
            new[] { "#########", "...###...", "...###...", "...###...", "#########", "...###...", "...###...", "...###...", "#########" },
            new[] { "#########", ".#######.", ".#######.", ".#######.", ".#######.", ".#######.", ".#######.", ".#######.", "#########" },
            new[] { "#########", "#########", "#########", "#########", "#########", "#########", "#########", "#########", "#########" },
        };
        for (int floor = 1; floor <= 5; floor++)
        {
            BoardSnapshot s = RaidSAt(floor);
            string[] got = Enumerable.Range(0, 9).Select(i => string.Concat(Enumerable.Range(0, 9).Select(y => s.boss.IsSky(8 - i, y) ? "." : "#"))).ToArray();
            Check(got.SequenceEqual(want[floor - 1]), $"天空要塞 第 {floor} 階層: 床の形\n{string.Join("\n", got)}");
            SnapshotPiece king = KingOf(s);
            Check(At(king) == (floor == 1 ? new MatchSquare(4, 4) : new MatchSquare(0, 4)) && s.raid.moon && s.raid.floor == floor, $"天空要塞 第 {floor} 階層: 王将の始めのマス {At(king)}");
            Check(s.boss.moon.bits.Count == 0, $"天空要塞 第 {floor} 階層: 盤の外のビットはいない");
            Check(FortressRules.FloorTitle(floor, SKY).Length > 0 && FortressRules.Objective(s.raid, SKY).Length > 0 && FortressRules.UnlockText(floor, SKY).Length > 0, $"天空要塞 第 {floor} 階層: 文言");
        }
        // 番人・巨天使・天空王の開始位置が、床の形に合っている
        Check(RaidSAt(4).boss is { id: "yousaiHardSentinel", hp: 30, x: 7, y: 4 } && RaidSAt(5).boss is { id: "yousaiHard", hp: 200 }, "第 4・第 5 階層: ボスが始めからいる");
    }

    static void TestSkyFloor1()
    {
        BoardSnapshot s = RaidS(3);
        List<BossEvent> log = SkyRun(s, 34f);
        List<BossEvent> born = log.Where(e => e.Type == BossEventType.MinionSpawned).ToList();
        Check(born.Count == 10 && SkyUnits(s).Count == 10 && SkyUnits(s).All(p => p.type == PieceType.SkyAngel && p.HasWing && s.boss.IsSky(p.x, p.y)), $"第 1 階層: 翼の天使駒が 10 体沸いて、空の上にいる（{born.Count}・{SkyUnits(s).Count}）");
        Check(born.Zip(born.Skip(1), (a, b) => b.Until - a.Until).All(d => d == T(1f)), "第 1 階層: 1 体ずつ、1 秒ずれて沸く");
        Check(SkyUnits(s).All(p => Math.Max(Math.Abs(p.x - 4), Math.Abs(p.y - 4)) <= 3), "第 1 階層: 王将に向かってくる");
        // 1 体の攻撃：間隔 5 秒＋速さ 5 秒、当たる 3 秒前に照準が止まる。同時には撃たない
        List<BossEvent> fires = log.Where(e => e.Type == BossEventType.MoonFire && e.Attack == SkyRules.AngelBow).ToList();
        foreach (IGrouping<object, BossEvent> g in fires.GroupBy(e => e.Piece))
        {
            List<int> at = g.Select(e => e.Until).ToList();
            BossEvent spawn = born.First(e => e.Piece == g.Key);
            Check(at[0] - spawn.Until == T(10f) && at.Zip(at.Skip(1), (a, b) => b - a).All(d => d == T(10f)), $"第 1 階層: 間隔 5 秒 ＋ 速さ 5 秒で撃つ（{string.Join("・", at.Select(t => t - spawn.Until))}）");
            List<BossEvent> aims = log.Where(e => e.Type == BossEventType.GunnerAim && e.Piece == g.Key && e.HasTo && e.Until <= at[0]).ToList();
            Check(aims.Count > 0 && at[0] - aims[0].Until == T(5f) && aims.Any(e => e.Locked) && at[0] - aims.First(e => e.Locked).Until == T(3f), "第 1 階層: 5 秒前に狙い始め、3 秒前に照準が止まる");
        }
        Check(fires.Count >= 20 && fires.Select(e => e.Until).Distinct().Count() == fires.Count, $"第 1 階層: 同時に撃たない（{fires.Count} 本）");

        // 照準が止まったあとに動けば当たらず、止まっていれば当たる
        foreach (bool dodge in new[] { false, true })
        {
            BoardSnapshot d = RaidS(3);
            SkyRun(d, 40f, () => SkyUnits(d).Any(p => p.gunner && p.aim.locked));
            foreach (SnapshotPiece p in SkyUnits(d).Where(p => !p.aim.locked)) Host(d).Smash(p);
            d.boss.moon.shots.Clear();
            d.raid.kingHits = 0;
            if (dodge) d.MovePiece(KingOf(d), 3, 3);
            BoardSimulator.Advance(d, T(3.2f));
            Check(d.raid.kingHits == (dodge ? 0 : 1), $"第 1 階層: 矢は照準の止まったマスに当たる（避けた {dodge}・被弾 {d.raid.kingHits}）");
        }

        // 10 体倒すと、一段がすべて床になって、5一 が出口になる。ワープか翼でないと届かない
        Check(!s.raid.gateOpen && s.boss.IsSky(8, 4), "第 1 階層: 倒すまで一段は空");
        SkyClear(s);
        BoardSimulator.Advance(s, 2);
        Check(s.raid.gateOpen && s.raid.floorKills == 10 && Enumerable.Range(0, 9).All(y => !s.boss.IsSky(8, y)) && Enumerable.Range(0, 9).All(y => s.boss.IsSky(7, y)), "第 1 階層: 全滅させると一段（9一〜1一）が床になる");
        Check(!s.boss.moon.item, "天空要塞: 回復アイテムは出ない");
        SnapshotPiece king = KingOf(s);
        s.MovePiece(king, 5, 4);
        king.cooldownUntil = 0;
        Check(s.IsBlockedFor(king, 6, 4) && !BoardSimulator.LegalActions(s, P1).Any(a => a.type == MatchActionType.Move && a.to.x >= 6), "第 1 階層: 歩いては渡れない");
        // 魔法「ワープ」「翼」そのものは Unity の対局だけの効果なので、ここでは移ったあと・翼状態になったあとから確かめる
        BoardSnapshot warp = s.Clone(), wing = s.Clone();
        warp.MovePiece(KingOf(warp), 8, 4);
        BoardSimulator.Advance(warp, T(1.5f));
        Check(warp.raid.floor == 2, $"第 1 階層: 出口に乗ると第 2 階層へ（{warp.raid.floor}）");
        KingOf(wing).wing = true;
        Check(!wing.IsBlockedFor(KingOf(wing), 6, 4), "第 1 階層: 翼があれば空を渡れる");
        foreach (int x in new[] { 6, 7, 8 })
        {
            BoardSimulator.Advance(wing, 20);
            Check(BoardSimulator.Apply(wing, KMv(P1, x - 1, 4, x, 4)), $"第 1 階層: 翼で {x} 段目へ");
        }
        BoardSimulator.Advance(wing, T(1.5f));
        Check(wing.raid.floor == 2 && KingOf(wing).HasWing, "第 1 階層: 翼で渡って第 2 階層へ（翼は残る）");
        // 一段の端に着いても、歩いて出口へ行ける
        BoardSnapshot side = s.Clone();
        side.MovePiece(KingOf(side), 8, 0);
        BoardSimulator.Advance(side, 20);
        Check(BoardSimulator.Apply(side, KMv(P1, 8, 0, 8, 1)), "第 1 階層: 現れた一段の床は歩ける");
    }

    static void TestSkyFloor2()
    {
        BoardSnapshot s = RaidSAt(2, 5);
        List<BossEvent> log = SkyRun(s, 1.6f);
        Check(OfType(s, PieceType.SkySniper).Count == 4 && OfType(s, PieceType.SkySniper).All(p => new[] { 2, 6 }.Contains(p.x) && new[] { 2, 6 }.Contains(p.y)), "第 2 階層: 狙撃手型が、4 つの空の真ん中に 1 体ずつ");
        log.AddRange(SkyRun(s, 32f));
        List<BossEvent> born = log.Where(e => e.Type == BossEventType.MinionSpawned).ToList();
        Check(born.Count == 14 && born.Count(e => ((SnapshotPiece)e.Piece).type == PieceType.SkyWarrior) == 10, $"第 2 階層: 戦士型は 10 体（{born.Count}）");
        List<BossEvent> fires = log.Where(e => e.Type == BossEventType.MoonFire && e.Attack == SkyRules.UnitSnipe).ToList();
        Check(fires.Count >= 8 && fires.Select(e => e.Until).Distinct().Count() == fires.Count, $"第 2 階層: 狙撃手は同時に撃たない（{fires.Count} 発）");
        Check(fires.GroupBy(e => e.Piece).All(g => g.Zip(g.Skip(1), (a, b) => b.Until - a.Until).All(d => d == T(10f))), "第 2 階層: 狙撃手の間隔 5 秒 ＋ 速さ 5 秒");
        Check(log.Where(e => e.Type == BossEventType.MinionStep).All(e => !s.boss.IsSky(e.To.x, e.To.y)), "第 2 階層: 戦士は床の上を歩く");
        Check(log.Any(e => e.Type == BossEventType.Attack && e.Attack == SkyRules.UnitSword && e.Hits > 0) && OfType(s, PieceType.SkyWarrior).Any(p => Math.Max(Math.Abs(p.x), Math.Abs(p.y - 4)) <= 1), "第 2 階層: 戦士が王将まで来て、剣で斬る");
        foreach (SnapshotPiece p in OfType(s, PieceType.SkyWarrior)) Host(s).Smash(p);
        BoardSimulator.Advance(s, 2);
        Check(!s.raid.gateOpen, "第 2 階層: 狙撃手が残っていれば開かない");
        SkyClear(s);
        BoardSimulator.Advance(s, 2);
        Check(s.raid.gateOpen && s.boss.IsSky(1, 1), "第 2 階層: 全滅させると出口が開く（空はそのまま）");
        s.MovePiece(KingOf(s), 8, 4);
        BoardSimulator.Advance(s, T(1.5f));
        Check(s.raid.floor == 3, "第 2 階層: 5一 から第 3 階層へ");
    }

    static void TestSkyFloor3()
    {
        BoardSnapshot s = RaidSAt(3, 4);
        List<BossEvent> log = SkyRun(s, 20f);
        Check(OfType(s, PieceType.SkyHisha).Count == 4 && OfType(s, PieceType.SkyKaku).Count == 4 && SkyUnits(s).All(p => p.HasWing), "第 3 階層: 翼の飛車型・角行型が 4 体ずつ");
        List<BossEvent> dash = log.Where(e => e.Type == BossEventType.MinionStep && e.Attack == SkyRules.Slide).ToList();
        Check(dash.Count > 8, $"第 3 階層: 飛んで突っ込んでくる（{dash.Count} 回）");
        Check(dash.All(e => (((SnapshotPiece)e.Piece).type == PieceType.SkyHisha) == (e.From.x == e.To.x || e.From.y == e.To.y)), "第 3 階層: 飛車は縦横・角行は斜め");
        Check(s.boss.dormant && !s.raid.gateOpen, "第 3 階層: 倒すまで巨天使は出ない");
        SkyClear(s);
        SnapshotPiece king = KingOf(s);
        s.MovePiece(king, 4, 4);
        SkyRun(s, 5f, () => !s.boss.dormant);
        List<MatchSquare> cells = BossEngine<SnapshotPiece>.AllBossCells(s.boss);
        Check(s.boss.id == BossDefs.SkyGiant.Id && s.boss.BodiesAlive == 4 && s.boss.TotalHp == 40 && s.boss.TotalMaxHp == 40 && s.raid.switches == 2, "第 3 階層: 全滅させると、巨天使が 4 体（HP 10 ずつ）沸いてくる");
        Check(cells.Distinct().Count() == 36 && cells.All(c => s.boss.IsSky(c.x, c.y) && s.BossAt(c.x, c.y)), "第 3 階層: 4 つの空（3×3）から 1 体ずつ");
        Check(FortressRules.Objective(s.raid, SKY).Contains("0 / 4"), "第 3 階層: 目標に、倒した数が出る");
        SkyRun(s, 60f);
        Check(!s.gameOver && !s.raid.gateOpen, "第 3 階層: 巨天使と戦い続けられる");
        for (int n = 1; n <= 4; n++)
        {
            int no = s.boss.moon.bodyNo;
            for (int i = 0; i < 60 && s.boss.IndexOfBody(no) != BossState.NoBody && s.boss.ViewOf(no).hp > 0; i++)
            {
                BossState v = s.boss.ViewOf(no);
                BossEngine<SnapshotPiece>.Damage(Host(s), BossHit.OfMagic("Cannon"), new MatchSquare(v.x + 1, v.y + 1));
                SkyRun(s, 0.5f); // 盾を構えている間は当たらないので、少しずつ進める
            }
            SkyRun(s, 0.1f);
            Check(s.raid.gateOpen == (n == 4) && s.boss.dormant == (n == 4), $"第 3 階層: {n} 体目を倒した（残り {s.boss.BodiesAlive} 体）");
            if (n < 4) Check(s.boss.BodiesAlive == 4 - n && s.raid.floorKills == n && s.boss.IndexOfBody(no) == BossState.NoBody, $"第 3 階層: {n} 体倒しても、ほかの巨天使は残る");
        }
        Check(!s.gameOver, "第 3 階層: 巨天使を全部倒すと出口が開く（討伐成功にはならない）");
    }

    // 第 3 階層で巨天使が 4 体沸いたところ
    static BoardSnapshot SkyGiantsAt(int kx, int ky, uint seed = 7)
    {
        BoardSnapshot s = RaidSAt(3, seed);
        s.boss.moon.shots.Clear();
        SkyClear(s);
        s.boss.moon.phase = 1;
        s.boss.moon.spawnNext = s.clockTime;
        s.MovePiece(KingOf(s), kx, ky);
        BoardSimulator.Advance(s, 2);
        return s;
    }

    static List<BossState> Giants(BoardSnapshot s) => Enumerable.Range(1, 4).Select(no => s.boss.ViewOf(no)).Where(b => b.hp > 0).ToList();

    // 巨天使 4 体：重ならない・攻撃の始まりがずれる・当たったマスの体だけ HP が減る・まとめて倒せる・局面の往復
    static void TestSkyGiants()
    {
        int stuck = 0, all = 0;
        for (uint seed = 1; seed <= 6; seed++)
        {
            BoardSnapshot s = SkyGiantsAt(4, 4, seed);
            Check(s.boss.BodiesAlive == 4, "巨天使: 4 体");
            List<int> begins = new List<int>();
            HashSet<int> bodies = new HashSet<int>();
            HashSet<string> used = new HashSet<string>();
            for (int i = 0; i < T(90f); i++)
            {
                foreach (BossEvent e in SkyRun(s, 0.05f))
                {
                    if (e.Type != BossEventType.Telegraph) continue;
                    used.Add(e.Attack);
                    bodies.Add(e.Body);
                    begins.Add(e.Until);
                }
                List<BossState> g = Giants(s);
                List<MatchSquare> cells = g.SelectMany(b => BossEngine<SnapshotPiece>.BossCells(b)).ToList();
                if (g.Count != 4 || cells.Distinct().Count() != 36 || cells.Any(c => !BoardCells.InBounds(c.x, c.y) || s.At(c.x, c.y) != null)) Check(false, $"巨天使: 体どうし・駒と重ならない（シード {seed}・{i} tick）");
                all++;
                if (!BoardSimulator.LegalActions(s, P1).Any(a => a.type == MatchActionType.Move)) stuck++;
            }
            Check(bodies.SetEquals(new[] { 1, 2, 3, 4 }), $"巨天使: 4 体とも攻撃する（{string.Join("・", bodies)}）");
            Check(begins.Zip(begins.Skip(1), (a, b) => b - a).All(d => d >= T(SkyRules.GiantApartSec)), $"巨天使: 攻撃の狙い始めが重ならない（{string.Join("・", begins.Zip(begins.Skip(1), (a, b) => b - a).Distinct().OrderBy(d => d).Take(4))} tick）");
            Check(used.Count >= 5, $"巨天使: いろいろな攻撃を使う（{string.Join("・", used)}）");
        }
        Check(stuck < all / 20, $"巨天使: 王将が囲まれて動けなくなることは、ほとんどない（{stuck} / {all}）");

        // 当たったマスの体だけ
        BoardSnapshot d = SkyGiantsAt(0, 4);
        MatchSquare at = new MatchSquare(SkyRules.Pits[3].x, SkyRules.Pits[3].y);
        Check(d.boss.BodyNoAt(at.x, at.y) == 4 && d.boss.BodyNoAt(4, 4) == -1, "巨天使: マスから体の番号を引く");
        d.bossEvents = new List<BossEvent>();
        int dealt = BossEngine<SnapshotPiece>.Damage(Host(d), BossHit.Snipe, at);
        Check(dealt > 0 && d.boss.ViewOf(4).hp == 10 - dealt && d.boss.hp == 10 && d.boss.TotalHp == 40 - dealt && d.boss.moon.bodyNo == 1, "巨天使: 当たった体だけ HP が減る");
        Check(d.bossEvents.Any(e => e.Type == BossEventType.Damaged && e.Body == 4), "巨天使: どの体が受けたかを通知する");
        Check(BossEngine<SnapshotPiece>.Damage(Host(d), BossHit.Snipe, new MatchSquare(4, 4)) == 0 && d.boss.TotalHp == 40 - dealt, "巨天使: だれもいないマスでは当たらない");
        Check(d.boss.DistanceTo(0, 4) == 2 && d.boss.DistanceTo(4, 4) == 2 && d.boss.DistanceTo(2, 1) == 0, "巨天使: いちばん近い体までの距離");

        // いまの体が倒れたら、残っている体に替わる。4 体同時に倒しても、出口が 1 回だけ開く
        BoardSnapshot k = SkyGiantsAt(0, 4);
        for (int i = 0; i < 9 && k.boss.IndexOfBody(1) == BossState.MainBody; i++) BossEngine<SnapshotPiece>.Damage(Host(k), BossHit.OfMagic("Cannon"), new MatchSquare(6, 1));
        Check(k.boss.hp == 10 && k.boss.IsAlive && k.boss.BodiesAlive == 3 && !k.BossAt(6, 1) && k.BossAt(6, 7), "巨天使: いまの体が倒れたら、残っている体に替わる");
        foreach (MatchSquare c in SkyRules.Pits) for (int i = 0; i < 9; i++) BossEngine<SnapshotPiece>.Damage(Host(k), BossHit.OfMagic("Cannon"), c);
        Check(k.boss.BodiesAlive == 0 && !k.boss.IsAlive && BoardSimulator.RaidOutcomeOf(k) == RaidOutcome.None, "巨天使: 全部倒しても討伐成功にはならない");
        k.bossEvents = new List<BossEvent>();
        BoardSimulator.Advance(k, 2);
        Check(k.raid.gateOpen && k.boss.dormant && k.boss.moon.bodies.Count == 0 && k.boss.moon.bodyNo == 0 && k.bossEvents.Count(e => e.Type == BossEventType.FloorOpen) == 1 && k.bossEvents.Count(e => e.Type == BossEventType.MoonBodyDown) == 4, "巨天使: 4 体を同じ時に倒しても、出口が 1 回だけ開く");

        // 局面の往復・複製・ハッシュ
        BoardSnapshot j = SkyGiantsAt(4, 4, 3);
        SkyRun(j, 8f);
        BoardSnapshot back = BoardSnapshot.FromJson(j.ToJson());
        Check(back.Diff(j, true).Count == 0 && MoonHash(back) == MoonHash(j) && MoonHash(j).Contains(" G"), "巨天使: 局面を往復できる・ハッシュに入る");
        BoardSnapshot copy = j.Clone();
        BossEngine<SnapshotPiece>.Damage(Host(copy), BossHit.Snipe, new MatchSquare(copy.boss.moon.bodies[0].x, copy.boss.moon.bodies[0].y));
        copy.boss.moon.bodies[0].hp = 1;
        Check(MoonHash(copy) != MoonHash(j) && Giants(j).All(b => b.hp == 10), "巨天使: 複製した局面は別々");
        SkyRun(back, 10f);
        SkyRun(j, 10f);
        Check(MoonHash(back) == MoonHash(j), "巨天使: 往復した局面も同じように進む");
    }

    // 版 19 までの棋譜：第 3 階層は「工」の字の床と巨天使 1 体
    static void TestSkyOldFloor3()
    {
        BoardSnapshot s = RaidS(1);
        s.oldSkyFloor3 = true;
        MoonEngine<SnapshotPiece>.EnterFloor(Host(s), 3);
        string[] got = Enumerable.Range(0, 9).Select(i => string.Concat(Enumerable.Range(0, 9).Select(y => s.boss.IsSky(8 - i, y) ? "." : "#"))).ToArray();
        Check(string.Join("", got) == "######### ######### ######### ...###... ...###... ...###... ######### ######### #########".Replace(" ", ""), "棋譜: 版 19 までの第 3 階層は「工」の字の床");
        BoardSimulator.Advance(s, T(2f));
        Check(OfType(s, PieceType.SkyHisha).Any(p => p.x == 5 && p.y == 0) && OfType(s, PieceType.SkyKaku).Any(p => p.x == 3 && p.y == 1), "棋譜: 版 19 までの飛車型・角行型の位置");
        SkyClear(s);
        SkyRun(s, 5f, () => !s.boss.dormant);
        Check(s.boss.id == BossDefs.SkyGiant.Id && s.boss.BodiesAlive == 1 && s.boss.moon.bodyNo == 0 && s.boss.x == 3 && s.raid.switches == 1 && FortressRules.Objective(s.raid, SKY) == "巨天使を倒せ！", "棋譜: 版 19 までは巨天使 1 体");
        s.boss.ai = new BossAiState { until = Never };
        for (int i = 0; i < 9 && s.boss.hp > 0; i++) BossEngine<SnapshotPiece>.Damage(Host(s), BossHit.OfMagic("Cannon"), new MatchSquare(s.boss.x, s.boss.y));
        BoardSimulator.Advance(s, 2);
        Check(s.raid.gateOpen, "棋譜: 版 19 までは、1 体倒すと出口が開く");
    }

    // 巨天使を (x, y) に置いて、攻撃 id を始めさせる
    static BoardSnapshot SkyBodyAt(int floor, string id, int bx, int by, int kx, int ky)
    {
        BoardSnapshot s = RaidSAt(floor, 7);
        s.boss.moon.shots.Clear();
        SkyClear(s);
        if (floor == 3)
        {
            s.boss.moon.phase = 1;
            s.boss.moon.spawnNext = s.clockTime;
            BoardSimulator.Advance(s, 2);
            s.boss.moon.bodies.Clear(); // 1 体だけ残して、攻撃を 1 つずつ見る
        }
        s.boss.x = bx;
        s.boss.y = by;
        s.MovePiece(KingOf(s), kx, ky);
        s.boss.ai.until = s.clockTime + 1;
        s.boss.moon.forced = id;
        s.boss.moon.roamNext = Never;
        return s;
    }

    // めった斬り：5 秒間に 5 回。受けると翼を失い、盾で防いだ 1 回では失わない
    static void TestSkyFlurry()
    {
        foreach (string kind in new[] { "翼", "翼と盾", "避ける" })
        {
            BoardSnapshot s = SkyBodyAt(3, "skyFlurry", 6, 3, 5, 4);
            SnapshotPiece king = KingOf(s);
            king.wing = true;
            king.shield = kind == "翼と盾";
            s.bossEvents = new List<BossEvent>();
            BoardSimulator.Advance(s, 3);
            Check(s.boss.ai.attack == "skyFlurry" && s.boss.ai.cells.Count == 3 && s.boss.ai.cells.All(c => c.x == 5 && c.y >= 3 && c.y <= 5), "めった斬り: 前の 3 マス");
            if (kind == "避ける") s.MovePiece(king, 1, 4);
            BoardSimulator.Advance(s, T(3f) + 2);
            Check(s.raid.kingHits == (kind == "翼" ? 1 : 0) && king.HasWing == (kind != "翼"), $"めった斬り（{kind}）: 1 回目で {s.raid.kingHits} 回・翼 {king.HasWing}");
            BoardSimulator.Advance(s, T(1f));
            if (kind == "翼と盾") Check(s.raid.kingHits == 1 && !king.HasWing, "めった斬り: 盾が割れたあとの 1 回で翼を失う");
            if (kind == "翼") s.raid.kingHits = 2; // 倒れる前に数えられるように（1 回ずつ増える）
            BoardSimulator.Advance(s, T(4.5f));
            Check(kind == "避ける" ? s.raid.kingHits == 0 && king.HasWing : s.gameOver || s.raid.kingHits >= 4, $"めった斬り（{kind}）: 合わせて {s.raid.kingHits} 回");
            Check(s.bossEvents.Count(e => e.Type == BossEventType.WingLost) == (kind == "避ける" ? 0 : 1), $"めった斬り（{kind}）: 翼を失う通知は 1 回");
        }
        // 1 秒 1 ダメージ・5 秒間 ＝ 5 回
        {
            BoardSnapshot s = SkyBodyAt(3, "skyFlurry", 6, 3, 5, 4);
            int hits = SkyRun(s, 9f).Count(e => e.Type == BossEventType.KingHit && e.Attack == "skyFlurry");
            Check(hits == 5, $"めった斬り: 中にいると 5 秒間で 5 回（{hits}）");
        }
        // 空の上で翼を失ったら、いちばん近い床へ落ちる
        {
            BoardSnapshot s = SkyBodyAt(3, "skyFlurry", 6, 0, 5, 1);
            SnapshotPiece king = KingOf(s);
            king.wing = true;
            BoardSimulator.Advance(s, T(3f) + 4);
            Check(!king.HasWing && !s.boss.IsSky(king.x, king.y) && !s.gameOver, $"めった斬り: 空の上で翼を失うと床へ落ちる（{At(king)}）");
        }
        Check(!Host(RaidS()).SetWing(new SnapshotPiece { type = PieceType.Bird }, false), "鳥の翼はなくならない");
    }

    // 番人（1×1）・巨天使・天空王（3×3）の攻撃：くり返し使えて、範囲・無敵・位置が正しい
    static void TestSkyBodies()
    {
        foreach ((BossDef def, int floor) in new[] { (BossDefs.SkyGiant, 3), (BossDefs.SkySentinel, 4), (SKY, 5) })
        {
            foreach (BossAttackEntry entry in def.Attacks)
            {
                BossAttackDef atk = BossAttacks.ById(entry.Id);
                using (FixedOn(def, entry.Id))
                {
                    BoardSnapshot s = SkyBodyAt(floor, "", floor == 4 ? 5 : 4, floor == 4 ? 4 : 3, 2, 4);
                    s.boss.moon.roamNext = s.clockTime;
                    int bad = 0, flown = 0;
                    List<BossEvent> all = new List<BossEvent>();
                    for (int i = 0; i < 24; i++)
                    {
                        all.AddRange(SkyRun(s, 2f));
                        foreach (SnapshotPiece p in SkyUnits(s)) if (i % 6 == 5) Host(s).Smash(p); // 召喚・錬成がくり返せるように
                        if (s.boss.x < 0 || s.boss.x + s.boss.h > 9 || s.boss.y < 0 || s.boss.y + s.boss.w > 9) bad++;
                        if (s.boss.moon.airborne) flown++;
                        else if (s.boss.w == 1 && s.boss.IsSky(s.boss.x, s.boss.y)) bad++;
                        if (s.pieces.Any(p => s.BossAt(p.x, p.y))) bad++;
                    }
                    string who = $"{def.PieceName} {atk.Name}";
                    Check(bad == 0 && !s.gameOver, $"{who}: 盤と床の中にいて、駒と重ならない（{bad}）");
                    List<BossEvent> tele = all.Where(e => e.Type == BossEventType.Telegraph && e.Attack == entry.Id).ToList();
                    int used = atk.TelegraphSec > 0f ? tele.Count : all.Count(e => e.Type == BossEventType.GuardStart);
                    Check(used >= 3, $"{who}: くり返し使う（{used} 回）");
                    if (!atk.Harmless && !atk.Invulnerable && atk != BossAttacks.SkyBow) Check(tele.All(e => e.Sec == 3f), $"{who}: 速さ 3 秒");
                    if (!atk.IsLasting && tele.Count > 1) // 前の攻撃が当たってから、次に狙い始めるまで 3 秒
                    {
                        Check(tele.Zip(tele.Skip(1), (a, b) => b.Until - a.Until).All(d => Math.Abs(d - T(3f + def.TelegraphOf(atk))) <= 1), $"{who}: 間隔 3 秒（{string.Join("・", tele.Zip(tele.Skip(1), (a, b) => b.Until - a.Until))}）");
                    }
                    switch (entry.Id)
                    {
                        case "skyGuard":
                            Check(all.Any(e => e.Type == BossEventType.Telegraph && e.Attack == "skyBash") && all.Any(e => e.Type == BossEventType.Step && e.Attack == "skyBash"), $"{who}: 盾のあとにシールドバッシュ");
                            break;
                        case "skyBow":
                            Check(all.Any(e => e.Type == BossEventType.MoonFire && e.Attack == "skyBow") && all.Any(e => e.Type == BossEventType.TelegraphUpdate && e.Locked), $"{who}: 照準が止まってから放つ");
                            break;
                        case "skyFlash":
                        {
                            List<BossEvent> cuts = all.Where(e => e.Type == BossEventType.MoonFire && e.Attack == "skyFlash").ToList();
                            Check(flown > 0 && cuts.Count >= 3 && cuts.All(e => e.Cells.Count == 9 && (e.Cells.Select(c => c.x).Distinct().Count() == 1 || e.Cells.Select(c => c.y).Distinct().Count() == 1)), $"{who}: 1×9 か 9×1 を一閃する（{cuts.Count}）");
                            foreach ((BossEvent up, BossEvent down) in all.Where(e => e.Type == BossEventType.MoonWarp && e.Text == "飛び立つ").Zip(all.Where(e => e.Type == BossEventType.MoonWarp && e.Text == "降り立つ"), (a, b) => (a, b)))
                            {
                                Check(up.From == down.To, $"{who}: 元の場所へ戻る（{up.From} → {down.To}）");
                            }
                            break;
                        }
                        case "skyFly":
                            Check(flown > 0 && !all.Any(e => e.Type == BossEventType.KingHit), $"{who}: 飛んでいる間は攻撃してこない");
                            break;
                        case "skySummon":
                            Check(all.Any(e => e.Type == BossEventType.MinionSpawned && ((SnapshotPiece)e.Piece).type == PieceType.SkyCherub), $"{who}: 小天使が現れる");
                            break;
                        case "skyForge":
                            Check(all.Count(e => e.Type == BossEventType.MinionSpawned) >= 3, $"{who}: 天使駒が現れる");
                            break;
                        case "skyPhalanx":
                            Check(all.Count(e => e.Type == BossEventType.Attack && e.Attack == "skyPhalanx") >= tele.Count * 4 - 4, $"{who}: 1 回に 4 回突く");
                            break;
                        case "maouStep":
                        case "maouJump":
                            Check(all.Any(e => e.Type == BossEventType.Step && e.Attack == entry.Id), $"{who}: 予告した場所へ動く");
                            break;
                        case "maouSlash":
                            Check(all.Any(e => e.Type == BossEventType.Attack && e.Attack == "maouSlash" && e.Cells.Count == 3), $"{who}: 3 マスを斬る");
                            break;
                        case "skySpinMove":
                            Check(all.Any(e => e.Type == BossEventType.Step && e.Attack == "skySpinMove"), $"{who}: 回りながら動く");
                            break;
                    }
                }
            }
        }

        // 範囲：1×1 は 3 マス・まわり 8 マス、3×3 は 5×2・縦 5・まわり 16 マス
        (int floor, string id, int bx, int by, int n)[] shapes =
        {
            (4, "skySword", 4, 4, 3), (4, "skyLongSword", 4, 4, 3), (4, "skySpin", 4, 4, 8), (4, "skyPhalanx", 4, 4, 3),
            (5, "skySword", 4, 3, 10), (5, "skyLongSword", 4, 3, 4), (5, "skySpin", 4, 3, 16), (5, "skyPhalanx", 4, 3, 6), (3, "skyFlurry", 4, 3, 3),
        };
        foreach (var t in shapes)
        {
            BoardSnapshot s = SkyBodyAt(t.floor, t.id, t.bx, t.by, 3, 4);
            BoardSimulator.Advance(s, 3);
            Check(s.boss.ai.attack == t.id && s.boss.ai.cells.Count == t.n && s.boss.ai.cells.Contains(new MatchSquare(3, 4)) && !s.boss.ai.cells.Exists(c => s.boss.Covers(c.x, c.y)), $"第 {t.floor} 階層 {t.id}: 範囲は {t.n} マス（{s.boss.ai.cells.Count}）");
        }

        // 飛んでいる間・盾の間はダメージが入らない
        BoardSnapshot f = SkyBodyAt(4, "skyFly", 5, 4, 2, 4);
        SkyRun(f, 2f, () => f.boss.moon.airborne);
        Check(f.boss.moon.airborne && BossEngine<SnapshotPiece>.Damage(Host(f), BossHit.Snipe, new MatchSquare(5, 4)) == 0 && !f.BossAt(5, 4), "番人: 飛んでいる間は攻撃が当たらない");
        BoardSnapshot g = SkyBodyAt(4, "skyGuard", 5, 4, 2, 4);
        BoardSimulator.Advance(g, 4);
        Check(g.boss.ai.phase == BossAiState.Acting && BossEngine<SnapshotPiece>.Damage(Host(g), BossHit.Snipe, new MatchSquare(5, 4)) == 0, "番人: 盾の間はダメージが入らない");

        // 番人を倒すと 5一 が出口
        BoardSnapshot w = RaidSAt(4);
        w.boss.ai.until = Never;
        for (int i = 0; i < 40 && w.boss.id == BossDefs.SkySentinel.Id && w.boss.hp > 0; i++) BossEngine<SnapshotPiece>.Damage(Host(w), BossHit.OfMagic("Cannon"), new MatchSquare(w.boss.x, w.boss.y));
        BoardSimulator.Advance(w, 2);
        Check(w.raid.gateOpen && !w.gameOver, "第 4 階層: 番人を倒すと出口が開く（討伐成功にはならない）");
        w.MovePiece(KingOf(w), 8, 4);
        BoardSimulator.Advance(w, T(1.5f));
        Check(w.raid.floor == 5 && w.boss.id == SKY.Id && w.boss.IsAlive, "第 4 階層: 5一 から天空王の間へ");
    }

    static void TestSkyKing()
    {
        BoardSnapshot s = RaidSAt(5, 3);
        Dictionary<string, int> count = new Dictionary<string, int>();
        s.boss.x = 4;
        s.MovePiece(KingOf(s), 3, 4);
        for (int i = 0; i < 600; i++)
        {
            string id = BossEngine<SnapshotPiece>.ChooseAttack(Host(s));
            count[id] = count.TryGetValue(id, out int n) ? n + 1 : 1;
        }
        Check(SKY.Attacks.All(a => count.ContainsKey(a.Id)), $"天空王: どの攻撃も使う（{string.Join("・", count.Select(c => $"{c.Key} {c.Value}"))}）");

        // 小天使：3 秒休み、3 秒前に狙い、そのあと照準は動かない
        BoardSnapshot c = RaidSAt(5, 3);
        c.boss.ai.until = Never;
        c.boss.moon.roamNext = Never;
        using (FixedOn(SKY, "skySummon"))
        {
            c.boss.ai.until = c.clockTime + 1;
            List<BossEvent> log = SkyRun(c, 4f, () => SkyUnits(c).Count > 0);
            c.boss.ai.until = Never;
            int n = SkyUnits(c).Count;
            Check(n >= 1 && n <= 2 && SkyUnits(c).All(p => p.type == PieceType.SkyCherub && p.x >= 5), $"小天使: 1〜2 体が上のほうに現れる（{n}）");
            foreach (SnapshotPiece p in SkyUnits(c).Skip(1)) Host(c).Smash(p);
            SnapshotPiece cherub = SkyUnits(c)[0];
            int start = c.clockTime;
            SkyRun(c, 10f, () => cherub.aim.active);
            Check(Math.Abs(c.clockTime - start - T(3f)) <= 1 && cherub.aim.locked && cherub.aim.Cell == At(KingOf(c)), "小天使: 3 秒後に狙い、照準はそこで止まる");
            MatchSquare aimed = cherub.aim.Cell;
            c.MovePiece(KingOf(c), 1, 1);
            List<BossEvent> shot = SkyRun(c, 4f, () => !cherub.aim.active);
            Check(shot.Any(e => e.Type == BossEventType.MoonFire && e.Attack == SkyRules.CherubShot && e.At == aimed && e.Hits == 0) && Math.Abs(c.clockTime - start - T(6f)) <= 1, "小天使: 狙ってから 3 秒後に、狙ったマスを撃つ（追わない）");
            SkyRun(c, 4f, () => cherub.aim.active);
            Check(cherub.aim.Cell == At(KingOf(c)), "小天使: 次は、その時の駒のマスを狙い直す");
        }

        // 錬成は 5 種類。盤の上の数に上限がある
        using (FixedOn(SKY, "skyForge"))
        {
            HashSet<PieceType> made = new HashSet<PieceType>();
            for (uint seed = 1; seed <= 12; seed++)
            {
                BoardSnapshot k = RaidSAt(5, seed);
                SkyRun(k, 30f);
                foreach (SnapshotPiece p in SkyUnits(k)) made.Add(p.type);
            }
            Check(SkyRules.Forges.All(made.Contains), $"天空王の錬成: {string.Join("・", made.Select(PieceNames.Full))}");
        }
        BoardSnapshot many = RaidSAt(5, 9);
        for (int i = 0; i < 90; i++)
        {
            SkyRun(many, 2f);
            int forged = many.pieces.Count(p => SkyRules.Forges.Contains(p.type)), cherubs = OfType(many, PieceType.SkyCherub).Count;
            if (forged > SkyRules.ForgeKeep || cherubs > SkyRules.CherubKeep) Check(false, $"天空王: 天使駒が増えすぎない（{forged}・{cherubs}）");
        }

        // 倒せば討伐成功
        BoardSnapshot win = RaidSAt(5);
        win.boss.ai.until = Never;
        for (int i = 0; i < 80 && win.boss.hp > 0; i++) BossEngine<SnapshotPiece>.Damage(Host(win), BossHit.OfMagic("Cannon"), new MatchSquare(win.boss.x, win.boss.y));
        BoardSimulator.Advance(win, 2);
        Check(win.gameOver && BoardSimulator.RaidOutcomeOf(win) == RaidOutcome.Cleared, "天空王を倒すと討伐成功");
    }

    static void TestSkyOldKifu()
    {
        BossDef old = BossDefs.ForKifu("yousaiHard", 17);
        Check(old != SKY && !old.IsMoon && old.Hp == 100 && old.Name == "天空要塞" && old.PieceName == "天空王" && BossDefs.HashIdOf(old.Id) == "yousaiHard", "棋譜: 版 17 までの天空要塞は、今までの仕組みのまま");
        Check(BossDefs.ForKifu("yousaiHard", 18) == SKY && BossDefs.ForKifu("yousaiExHard", 17) == MOON, "棋譜: 新しい版は新しい天空要塞");
        BoardSnapshot s = RaidYAt(FortressRules.BossFloor, 1, old);
        Check(s.FortressFloor == 5 && s.boss.IsAlive && s.boss.hp == 100, "棋譜: 古い天空要塞も最上階まで進める");
        string text = MoonHash(RaidS());
        Check(text.Contains("\"yousaiHard\"") && text.Contains("[\"moon\"") && text.Contains(" F1"), "ハッシュ: 天空要塞の状態が入る");
        Check(!MoonHash(RaidM()).Contains(" F"), "ハッシュ: 月面要塞は変わらない");
        Check(BossDefs.HashIdOf(BossDefs.SkyGiant.Id) == "yousaiHard" && BossDefs.MainId(BossDefs.SkySentinel.Id) == "yousaiHard", "棋譜: 途中のボスも天空要塞として扱う");
    }

    // どの階層も、ランダムに指し続けて壊れない・局面を往復できる・同じシードなら同じ結果
    static void TestSkyRandom()
    {
        for (int floor = 1; floor <= 5; floor++)
        {
            for (uint seed = 1; seed <= 3; seed++)
            {
                string a = PlayMoon(floor, seed, true, out int hits, RaidSAt, 0.02); // 攻撃が遅いので、行動を減らす（動き続けると全部よけてしまう）
                Check(a == PlayMoon(floor, seed, false, out _, RaidSAt, 0.02), $"天空要塞 第 {floor} 階層（シード {seed}）: 同じシードなら同じ結果");
                Check(hits > 0, $"天空要塞 第 {floor} 階層（シード {seed}）: 攻撃が当たることがある（{hits}）");
            }
        }
    }
}

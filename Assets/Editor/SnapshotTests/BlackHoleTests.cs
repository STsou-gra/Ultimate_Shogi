// 超常魔法「ブラックホール」のテスト（BoardSimulator.Skills.cs の SwallowByBlackHole・TickBlackHoles、BossEngine.BlackHoleTick・DragBoss）。
// Unity 版だけの魔法なので、Prototype のテストはない。座標は Unity のまま（x = 段、y = 筋）
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestBlackHole()
    {
        TestBlackHoleHonshogi();
        TestBlackHoleStays();
        TestBlackHoleVersusKassen();
        TestBlackHoleRaid();
        TestBlackHoleGuardAndObstacles();
        TestBlackHoleBossMoves();
        TestBlackHoleState();
        TestBlackHoleRandom();
    }

    static BoardSnapshot ReadyHole(BoardSnapshot s)
    {
        s.players[0].energy = 30;
        s.players[0].transcendentUnlocked = true;
        return s;
    }

    // 討伐任務の盤：王将は 1 段目の端、ボスの AI は止める
    static BoardSnapshot HoleRaid(BossDef def = null, bool freeze = true, uint seed = 1)
    {
        BoardSnapshot s;
        if (def == YOU) s = RaidYAt(FortressRules.BossFloor, seed);
        else if (def != null && def.HasSky) s = RaidH(def, null, seed);
        else if (def == BossDefs.Daishogun) s = RaidD(null, seed);
        else s = Raid(null, seed);
        s.players[0].skills = new List<SnapshotSkill> { Skills["BlackHole"], Skills["Shield"] };
        s.MovePiece(KingOf(s), 0, 0);
        if (freeze) FreezeAi(s);
        return ReadyHole(s);
    }

    static MatchAction Hole(int x, int y) => Own(Mg("BlackHole", (x, y)), P1);
    static void SetBoss(BoardSnapshot s, int x, int y) { s.boss.x = x; s.boss.y = y; }

    // 本将棋型：5×5 を飲み込んで、対局が終わるまで残る
    static void TestBlackHoleHonshogi()
    {
        BoardSnapshot s = ReadyHole(Known(Basic(), new[] { "BlackHole" }));
        SnapshotPiece shielded = Put(s, PieceType.GoldGeneral, P2, 6, 6);
        shielded.shield = true;
        Put(s, PieceType.Pawn, P1, 4, 4);
        Put(s, PieceType.Gunpowder, P1, 5, 4);
        SnapshotPiece near = Put(s, PieceType.Pawn, P2, 6, 7);  // 5×5 のすぐ外
        SnapshotPiece side = Put(s, PieceType.Pawn, P1, 1, 4);
        s.Cell(2, 2).state = CellState.Wall; s.Cell(2, 2).wall = 1;
        s.Cell(1, 2).state = CellState.Wall; s.Cell(1, 2).wall = 0;
        s.Cell(3, 3).trap = 1;
        s.Cell(4, 3).state = CellState.Burning; s.Cell(4, 3).burnUntil = 30;
        s.Cell(7, 3).state = CellState.Burning; s.Cell(7, 3).burnUntil = 30;
        s.Cell(5, 5).state = CellState.Broken;
        Check(BoardSimulator.LegalActions(s, P1).Count(a => a.skill == "BlackHole") == 81 - 9 - 9, "ブラックホール: 中心は、王将が 5×5 に入らないマスだけ");
        Check(!BoardSimulator.CanApply(s, Mg("BlackHole", (2, 2))) && !BoardSimulator.CanApply(s, Mg("BlackHole", (6, 6))), "ブラックホール: 王将を巻き込む中心は選べない");
        Check(BoardSimulator.CanApply(s, Mg("BlackHole", (0, 8))), "ブラックホール: 盤外にはみ出してもよい");
        int e0 = s.players[0].energy, e1 = s.players[1].energy;
        Check(BoardSimulator.Apply(s, Mg("BlackHole", (4, 4))), "ブラックホール: 発動");
        Check(s.At(6, 6) == null && s.At(4, 4) == null && s.At(5, 4) == null, "ブラックホール: 盾の駒も、味方の駒も、火薬も消える");
        Check(s.At(6, 7) == near && s.At(1, 4) == side && s.KingCount(P1) == 1 && s.KingCount(P2) == 1, "ブラックホール: 5×5 の外は残る（火薬は爆発しない）");
        Check(s.Cell(2, 2).state == CellState.Normal && s.Cell(2, 2).wall == -1 && s.Cell(1, 2).IsWall, "ブラックホール: 5×5 の壁だけがなくなる");
        Check(!s.Cell(3, 3).HasTrap && s.Cell(4, 3).state == CellState.Normal && s.Cell(4, 3).burnUntil == -1 && s.Cell(7, 3).IsBurning, "ブラックホール: 5×5 の炎上・落とし穴も吸い込んで、元のマスに戻る");
        Check(s.Cell(5, 5).IsBroken, "ブラックホール: 破壊マスは変わらない");
        Check(s.players[0].hand.Sum() == 0 && e0 - s.players[0].energy == 30 && s.players[1].energy - e1 <= MatchConfig.PointsPerTurn, "ブラックホール: コスト 30・持ち駒にもエナジーにもならない");
        Check(s.Current == P2 && s.players[0].transcendentUsed && s.blackHoles.Count == 1 && s.blackHoles[0].IsForever, "ブラックホール: 手番を使う・1 回だけ・残り続ける");

        // 巨人は HP が残っていても、一部が触れれば消える
        BoardSnapshot g = ReadyHole(Known(Basic(), new[] { "BlackHole" }));
        SnapshotPiece giant = Put(g, PieceType.Giant, P2, 4, 7);
        giant.hp = GiantRules.MaxHp;
        BoardSimulator.Apply(g, Mg("BlackHole", (4, 4)));
        Check(!g.Contains(giant) && g.At(4, 8) == null, "ブラックホール: 巨人も丸ごと消える");
    }

    // 本将棋型：残っている穴が、あとから入った駒・できた炎上などを飲み込む（王将は残る）
    static void TestBlackHoleStays()
    {
        BoardSnapshot Opened(params string[] p2)
        {
            BoardSnapshot b = ReadyHole(Known(Basic(), new[] { "BlackHole" }, p2));
            b.players[1].energy = 30;
            BoardSimulator.Apply(b, Mg("BlackHole", (4, 4)));
            return b;
        }

        // 動いて入る・打って入る・通り抜ける・王将
        BoardSnapshot s = Opened();
        SnapshotPiece walker = Put(s, PieceType.GoldGeneral, P2, 7, 4);
        walker.shield = true;
        Check(BoardSimulator.Apply(s, Mv(7, 4, 6, 4)) && !s.Contains(walker) && s.Current == P1, "ブラックホール（残る）: 動いて入った駒は、盾があっても消える");
        s.players[0].hand[BoardSnapshot.HandIndex(PieceType.SilverGeneral)]++;
        Check(BoardSimulator.Apply(s, MatchAction.Drop(PieceType.SilverGeneral, new Vector2Int(3, 3))) && s.At(3, 3) == null && Hand(s, P1, PieceType.SilverGeneral) == 0, "ブラックホール（残る）: 打った駒も消える");
        SnapshotPiece rook = Put(s, PieceType.Rook, P2, 8, 4);
        Check(BoardSimulator.Apply(s, Mv(8, 4, 1, 4)) && s.At(1, 4) == rook, "ブラックホール（残る）: 通り抜けた駒は残る");
        SnapshotPiece king = KingOf(s);
        s.MovePiece(king, 1, 1);
        Check(BoardSimulator.Apply(s, Mv(1, 1, 2, 2)) && s.At(2, 2) == king && !s.gameOver, "ブラックホール（残る）: 入った王将は残る");
        Check(s.blackHoles.Count == 1, "ブラックホール（残る）: 何手たっても消えない");

        // あとからできた炎上・落とし穴・壁（隕石の範囲は、穴の外だけ燃える）
        BoardSnapshot m = Opened("Meteor");
        Check(BoardSimulator.Apply(m, Mg("Meteor", (6, 6))) && m.Cell(6, 6).state == CellState.Normal && m.Cell(7, 6).IsBurning, "ブラックホール（残る）: あとからの炎上も吸い込む");
        // 自動行動で入ったファランクス
        BoardSnapshot f = Opened();
        SnapshotPiece ph = Put(f, PieceType.SilverGeneral, P2, 7, 5);
        ph.phalanx = true;
        Check(BoardSimulator.Apply(f, Mv(8, 8, 8, 7)) && !f.Contains(ph), "ブラックホール（残る）: 自動で前進して入った駒も消える");

        // 写し・JSON
        BoardSnapshot back = BoardSnapshot.FromJson(s.ToJson());
        Check(back.Diff(s, true).Count == 0 && back.blackHoles[0].IsForever, "ブラックホール（残る）: JSON で往復する");

        // 詰み：穴の中への合駒は消えるので、王手を防げない
        foreach (bool hole in new[] { false, true })
        {
            BoardSnapshot k = Known(Empty(3, P2));
            Put(k, PieceType.King, P1, 0, 0);
            SnapshotPiece ek = Put(k, PieceType.King, P2, 7, 4);
            Put(k, PieceType.Rook, P1, 1, 4);
            k.players[1].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)]++;
            if (hole) k.blackHoles.Add(BlackHoleField.Open(1, 4, 4, P1, false));
            Check(SnapshotRules.IsInCheck(k, P2) && SnapshotRules.IsDropSafe(k, P2, PieceType.GoldGeneral, 4, 4) == !hole, $"ブラックホール（残る）: 合駒（穴 {hole}）");
        }
    }

    // 合戦将棋型の基本対戦も、対局が終わるまで残る
    static void TestBlackHoleVersusKassen()
    {
        BoardSnapshot s = Kassen(1, new[] { "Shield" }, new string[0]);
        s.players[0].skills = new List<SnapshotSkill> { Skills["BlackHole"] };
        ReadyHole(s);
        Check(BoardSimulator.Apply(s, Hole(4, 4)) && s.blackHoles.Count == 1 && s.blackHoles[0].IsForever, "ブラックホール（合戦）: 残る");
        Check(s.pieces.All(p => p.x < 2 || p.x > 6 || p.y < 2 || p.y > 6), "ブラックホール（合戦）: 5×5 が空く");
        BoardSimulator.Advance(s, 1200);
        SnapshotPiece late = Put(s, PieceType.Pawn, P2, 4, 4);
        s.Cell(5, 5).state = CellState.Burning; s.Cell(5, 5).burnUntil = 99999;
        s.Cell(3, 5).igniteAt = s.clockTime + 5; s.Cell(3, 5).igniteUntil = 99999;
        BoardSimulator.Advance(s, 1);
        Check(!s.gameOver && s.blackHoles.Count == 1 && !s.Contains(late) && s.Cell(5, 5).state == CellState.Normal, "ブラックホール（合戦）: 1 分たっても、入った駒・炎上を飲み込む");
        BoardSimulator.Advance(s, 10);
        Check(!s.Cell(3, 5).IsBurning, "ブラックホール（合戦）: 着火の予定も消える");
    }

    // 討伐任務：5 秒残る・0.1 秒ごとに 1 ダメージ・引き寄せる・入ってきた駒を飲み込む
    static void TestBlackHoleRaid()
    {
        Check(MatchPolicy.SecToTicks(MatchConfig.BlackHoleSec) == 100 && MatchPolicy.SecToTicks(MatchConfig.BlackHoleHitSec) == 2, "ブラックホール（討伐）: 5 秒 = 100 tick・0.1 秒 = 2 tick");
        BoardSnapshot s = HoleRaid();
        s.boss.hp = s.boss.maxHp = 80;
        SetBoss(s, 6, 3);
        Check(BoardSimulator.Apply(s, Hole(4, 4)) && s.blackHoles.Count == 1 && s.boss.hp == 80, "ブラックホール（討伐）: 発動して残る");
        BoardSimulator.Advance(s, 1);
        Check(s.boss.hp == 80, "ブラックホール（討伐）: 0.05 秒ではまだ当たらない");
        BoardSimulator.Advance(s, 1);
        Check(s.boss.hp == 79 && s.boss.x == 5, $"ブラックホール（討伐）: 0.1 秒で 1 ダメージ・1 歩寄る（HP {s.boss.hp}・段 {s.boss.x}）");
        BoardSimulator.Advance(s, 18);
        Check(s.boss.hp == 70 && s.boss.x == 3 && s.boss.y == 3, $"ブラックホール（討伐）: 1 秒で 10・中心まで寄る（HP {s.boss.hp}・{s.boss.x}, {s.boss.y}）");

        // 入ってきた駒：味方も手下も消える（手下はエナジーになる）。王将は残る
        Put(s, PieceType.GoldGeneral, P1, 2, 6);
        SnapshotPiece oni = BossEngine<SnapshotPiece>.Spawn(Host(s), PieceType.Kooni, 6, 6);
        SnapshotPiece king = KingOf(s);
        s.MovePiece(king, 2, 2);
        int energy = s.players[0].energy;
        BoardSimulator.Advance(s, 1);
        Check(s.At(2, 6) == null && !s.Contains(oni) && s.players[0].energy == energy + s.MinionEnergy(PieceType.Kooni), "ブラックホール（討伐）: 入ってきた駒・手下を飲み込む");
        Check(s.Contains(king) && s.raid.kingHits == 0 && !s.gameOver, "ブラックホール（討伐）: 入ってきた王将は無傷");

        BoardSimulator.Advance(s, 78);
        Check(s.blackHoles.Count == 1 && s.clockTime == 99, "ブラックホール（討伐）: 4.95 秒では残っている");
        BoardSimulator.Advance(s, 1);
        Check(s.blackHoles.Count == 0 && s.boss.hp == 30, $"ブラックホール（討伐）: 5 秒で消える・合計 50 ダメージ（HP {s.boss.hp}）");
        SnapshotPiece after = Put(s, PieceType.Pawn, P1, 2, 6);
        BoardSimulator.Advance(s, 10);
        Check(s.boss.hp == 30 && s.Contains(after), "ブラックホール（討伐）: 消えたあとは何もしない");

        // 触れていないボスには何もしない
        BoardSnapshot far = HoleRaid();
        SetBoss(far, 6, 0);
        int hp = far.boss.hp;
        BoardSimulator.Apply(far, Hole(3, 7));
        BoardSimulator.Advance(far, 100);
        Check(far.boss.hp == hp && far.boss.x == 6 && far.boss.y == 0, "ブラックホール（討伐）: 5×5 に触れないボスは引き寄せない");

        // とどめ
        BoardSnapshot kill = HoleRaid();
        SetBoss(kill, 3, 3);
        kill.boss.hp = 1;
        BoardSimulator.Apply(kill, Hole(4, 4));
        BoardSimulator.Advance(kill, 2);
        Check(kill.boss.hp == 0 && kill.gameOver && kill.winner == 0, "ブラックホール（討伐）: とどめを刺せば討伐成功");
    }

    // 守備の間は無傷（引き寄せはする）・壁と破壊マス・大将軍の防壁・途中で押し出される王将
    static void TestBlackHoleGuardAndObstacles()
    {
        BoardSnapshot s = HoleRaid(BossDefs.Daishogun);
        s.boss.ai.phase = BossAiState.Acting;
        s.boss.ai.attack = BossDefs.Daishogun.Attacks.Select(a => a.Id).First(id => BossAttacks.ById(id).Invulnerable);
        int hp = s.boss.hp, x0 = s.boss.x;
        Check(BoardSimulator.Apply(s, Hole(5, 4)), "ブラックホール（守備）: 発動");
        Check(!s.pieces.Any(p => p.type != PieceType.King && p.x >= 3 && p.x <= 7 && p.y >= 2 && p.y <= 6), "ブラックホール: 防壁も、防壁に守られた兵も飲み込む");
        s.bossEvents = new List<BossEvent>();
        BoardSimulator.Advance(s, 40);
        Check(s.boss.hp == hp && s.boss.x == 4 && s.boss.x != x0, $"ブラックホール（守備）: ダメージはないが引き寄せる（段 {x0} → {s.boss.x}）");
        Check(!s.bossEvents.Any(e => e.Type == BossEventType.Guarded), "ブラックホール（守備）: 「防いだ」を出し続けない");

        // 間の破壊マスは飛び越える
        BoardSnapshot b = HoleRaid();
        SetBoss(b, 6, 3);
        for (int y = 0; y < 9; y++) b.Cell(5, y).state = CellState.Broken;
        BoardSimulator.Apply(b, Hole(3, 4));
        b.blackHoles[0].caught = true;
        BoardSimulator.Advance(b, 10);
        Check(b.boss.x == 2 && b.boss.y == 3, $"ブラックホール: 破壊マスの向こうへも引き寄せる（{b.boss.x}, {b.boss.y}）");

        // 引き寄せたボスの下に王将がいても、無傷で押し出すだけ
        BoardSnapshot k = HoleRaid();
        SetBoss(k, 6, 3);
        BoardSimulator.Apply(k, Hole(4, 4));
        k.MovePiece(KingOf(k), 4, 4);
        BoardSimulator.Advance(k, 20);
        SnapshotPiece king = KingOf(k);
        Check(king != null && k.raid.kingHits == 0 && !k.BossAt(king.x, king.y) && k.boss.x == 3, "ブラックホール: 引き寄せで王将は傷つかず、押し出される");

        // 盤の端の穴：ボスは盤に収まる位置まで
        BoardSnapshot c = HoleRaid();
        SetBoss(c, 6, 4);
        BoardSimulator.Apply(c, Hole(8, 8));
        BoardSimulator.Advance(c, 20);
        Check(c.boss.x == 6 && c.boss.y == 6, "ブラックホール: 端の穴でもボスは盤からはみ出さない");
    }

    // 動く技：予告した範囲へ動いて攻撃し（判定はそのまま）、また引き寄せられる
    static void TestBlackHoleBossMoves()
    {
        foreach ((BossDef def, string attack) in new[] { (YOU, "maouStep"), (YOU, "maouJump"), (BossDefs.Hiryu, "hiryuDash"), (BossDefs.Akaoni, "rampage") })
        {
            using (FixedOn(def, attack))
            {
                BoardSnapshot s = HoleRaid(def, false);
                s.boss.hp = s.boss.maxHp = 500;
                int guard = 0;
                while (!s.boss.ai.hasNext && guard++ < 2000) BoardSimulator.Advance(s, 1);
                Check(s.boss.ai.hasNext, $"{attack}: 行き先を予告する");
                // ボスの反対側に穴を開ける。ボスが触れていなくても、捕らえたあとの動きを確かめる
                s.players[0].energy = 30;
                Check(BoardSimulator.Apply(s, Hole(4, 4)), $"{attack}: 発動");
                s.blackHoles[0].caught = true;
                MatchSquare next = s.boss.ai.next;
                List<MatchSquare> cells = BossEngine<SnapshotPiece>.BossCells(s.boss, next.x, next.y);
                s.bossEvents = new List<BossEvent>();
                guard = 0;
                while (!s.bossEvents.Any(e => e.Type == BossEventType.Step) && s.blackHoles.Count > 0 && guard++ < 100)
                {
                    // 行き先に盾の駒を置いて（飲み込まれるマスは除く）、踏まれるのを確かめる
                    foreach (MatchSquare c in cells)
                    {
                        bool eaten = Math.Abs(c.x - 4) <= 2 && Math.Abs(c.y - 4) <= 2;
                        if (!eaten && s.At(c.x, c.y) == null && !s.BossAt(c.x, c.y)) Put(s, PieceType.SilverGeneral, P1, c.x, c.y);
                    }
                    BoardSimulator.Advance(s, 1);
                }
                BossEvent step = s.bossEvents.FirstOrDefault(e => e.Type == BossEventType.Step);
                bool atNext = s.boss.x == next.x && s.boss.y == next.y;
                // 引き寄せの結果、もう行き先にいて動かないこともある（進撃・暴れ回り）
                Check(step != null ? step.To.x == next.x && step.To.y == next.y : atNext || s.blackHoles.Count == 0, $"{attack}: 予告した行き先へ動く");
                if (step != null)
                {
                    Check(cells.All(c => s.At(c.x, c.y) == null || s.At(c.x, c.y).type == PieceType.King), $"{attack}: 予告した範囲の駒は踏まれる");
                    BoardSnapshot rest = s.Clone();
                    FreezeAi(rest);
                    rest.boss.ai.phase = BossAiState.Cooldown;
                    int left = rest.blackHoles[0].until - rest.clockTime;
                    BoardSimulator.Advance(rest, Math.Min(left, 24));
                    Check(left < 24 || (rest.boss.x == 3 && rest.boss.y == 3), $"{attack}: 動いたあとも中心へ引き寄せられる（{rest.boss.x}, {rest.boss.y}・残り {left}）");
                }
            }
        }
    }

    // 写し・JSON・停止世界・階層の移動
    static void TestBlackHoleState()
    {
        BoardSnapshot s = HoleRaid();
        s.boss.hp = s.boss.maxHp = 80; // 途中で討伐しない
        SetBoss(s, 6, 3);
        BoardSimulator.Apply(s, Hole(4, 4));
        BoardSimulator.Advance(s, 7);
        BoardSnapshot back = BoardSnapshot.FromJson(s.ToJson());
        Check(back.Diff(s, true).Count == 0 && back.blackHoles.Count == 1 && back.blackHoles[0].caught, "ブラックホール: JSON で往復する");
        BoardSnapshot copy = s.Clone();
        BoardSimulator.Advance(copy, 200);
        Check(copy.blackHoles.Count == 0 && s.blackHoles.Count == 1 && s.Diff(copy).Count > 0, "ブラックホール: 写しを進めても元は変わらない");
        BoardSnapshot again = s.Clone();
        BoardSimulator.Advance(again, 200);
        Check(again.Diff(copy, true).Count == 0, "ブラックホール: 同じ局面からは同じ結果になる");

        BoardSnapshot t = s.Clone();
        t.timeStopped = true;
        t.timeStopOwner = 0;
        int hp = t.boss.hp;
        BoardSimulator.Advance(t, 20);
        Check(t.boss.hp == hp && t.blackHoles.Count == 1 && t.clockTime == s.clockTime, "ブラックホール: 停止世界の間は進まない");

        Host(t).SetFloorCells(Enumerable.Repeat(true, 81).ToArray());
        Check(t.blackHoles.Count == 0, "ブラックホール: 要塞の階層を進むと消える");
    }

    // ボスの AI を動かしたまま、いろいろな場所に開いても壊れない（盤からはみ出さない・駒と重ならない・50 ダメージまで）
    static void TestBlackHoleRandom()
    {
        System.Random r = new System.Random(5);
        int games = 0;
        foreach (BossDef def in new[] { BossDefs.Akaoni, BossDefs.Daishogun, YOU, BossDefs.Hiryu })
        {
            for (int i = 0; i < 12; i++)
            {
                BoardSnapshot s = HoleRaid(def, false, (uint)(i + 1));
                BoardSimulator.Advance(s, r.Next(0, 400));
                if (s.gameOver) continue;
                s.players[0].energy = 30;
                List<MatchAction> holes = BoardSimulator.LegalActions(s, P1).FindAll(a => a.skill == "BlackHole");
                if (holes.Count == 0) continue;
                MatchAction a = Own(holes[r.Next(holes.Count)], P1);
                int hp = s.boss.hp;
                if (!BoardSimulator.Apply(s, a)) { Check(false, $"ブラックホール（乱数）: {def.Name} で発動できない"); continue; }
                bool ok = true;
                for (int k = 0; k < 110 && !s.gameOver && ok; k++)
                {
                    BoardSimulator.Tick(s);
                    BossState b = s.boss;
                    ok = b.x >= 0 && b.y >= 0 && b.x + b.h <= 9 && b.y + b.w <= 9 && (b.hp <= 0 || s.pieces.All(p => !s.BossAt(p.x, p.y)));
                }
                Check(ok && hp - s.boss.hp <= 50 && (s.gameOver || s.blackHoles.Count == 0), $"ブラックホール（乱数）: {def.Name} {i}（HP {hp} → {s.boss.hp}）");
                games++;
            }
        }
        Log($"black hole random: {games} 局");
    }
}

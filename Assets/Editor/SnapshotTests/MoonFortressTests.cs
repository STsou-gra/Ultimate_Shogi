// 月面要塞（要塞の EX-HARD。BossDefs.YousaiExHard・Match/MoonFortressEngine.cs）のテスト。
//  ・共通：魔法と錬成がはじめから使える・盤の外のビット（数・間隔・照準・ねらい・止まる条件）・出口と回復アイテム
//  ・階層：巨人型 10 体 ／ 動力源 ／ 回り続ける床 ／ 竜王型・竜馬型と番人 ／ 月王（ビット・レーザー・バリア・幻影の錬成）
//  ・古い棋譜（版 14 まで）の月面要塞は、ほかの要塞と同じ仕組みのまま
// 座標は Unity のまま（x = 段：九段 = 0、y = 9 − 筋）。5一 = (8, 4)・4一 = (8, 5)
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestMoonFortress()
    {
        TestMoonDefs();
        TestMoonStart();
        TestMoonBits();
        TestMoonFloor1();
        TestMoonExit();
        TestMoonFloor2();
        TestMoonFloor3();
        TestMoonFloor4();
        TestMoonSentinel();
        TestMoonSpinOnce();
        TestRaidKingFire();
        TestRaidKingBlast();
        TestRaidGiantMagic();
        TestMoonKing();
        TestMoonOldKifu();
        TestMoonRandom();
    }

    static BossDef MOON => BossDefs.YousaiExHard;
    static int T(float sec) => MatchPolicy.SecToTicks(sec);

    static BoardSnapshot RaidM(uint seed = 1, PieceType[] forge = null)
    {
        BoardSnapshot s = Kassen(seed, new[] { "Sword", "Shield", "Meteor", "Bomb", "Cannon" }, new string[0]);
        BoardSimulator.SetupRaid(s, MOON, RaidRules.KingStartFormation(new RaidFormation { forgePicks = (forge ?? new[] { PieceType.Giant, PieceType.Bird }).ToList() }, MOON));
        return s;
    }

    // 第 floor 階層の始めの局面（前の階層の駒は片付けてから進む）
    static BoardSnapshot RaidMAt(int floor, uint seed = 1, PieceType[] forge = null)
    {
        BoardSnapshot s = RaidM(seed, forge);
        if (floor > 1) MoonEngine<SnapshotPiece>.EnterFloor(Host(s), floor);
        return s;
    }

    static List<SnapshotPiece> OfType(BoardSnapshot s, params PieceType[] types) => s.pieces.Where(p => types.Contains(p.type)).ToList();
    static MatchSquare At(SnapshotPiece p) => new MatchSquare(p.x, p.y);

    // 守護プログラム・ビット・ボスを止める（ほかのことを確かめる間）
    static void StopMoon(BoardSnapshot s)
    {
        s.boss.moon.bits.Clear();
        s.boss.moon.shots.RemoveAll(x => x.kind != MoonShotKind.Spawn);
        s.boss.ai.until = Never;
        s.boss.moon.roamNext = Never;
        for (int i = 0; i < s.boss.moon.units.Count; i++)
        {
            MoonUnit u = s.boss.moon.units[i];
            u.next = Never;
            u.second = Never;
            s.boss.moon.units[i] = u;
        }
        foreach (SnapshotPiece p in s.pieces) if (p.Owner == P2) { p.minionNext = Never; p.gunNext = Never; }
    }

    // 旋回突撃：踏まれた王将は隣へ押し出されるが、同じ 1 歩の回転斬りにはもう当たらない（版 15 までの棋譜は 2 回当たる）
    static void TestMoonSpinOnce()
    {
        foreach (int kind in new[] { 0, 1, 2, 3 }) // 踏まれる・盾で踏まれる・踏まれずに隣にいる・古い棋譜で踏まれる
        {
            BoardSnapshot s = SentinelAt(3);
            StopMoon(s);
            s.oldMoonSpin = kind == 3;
            s.boss.x = 5;
            s.boss.y = 4;
            SnapshotPiece king = KingOf(s);
            s.MovePiece(king, kind == 2 ? 3 : 4, 4);
            king.shield = kind == 1;
            SnapshotPiece gold = Put(s, PieceType.GoldGeneral, P1, 4, 5);
            BossAiState ai = s.boss.ai;
            ai.attack = "moonSpinMove";
            ai.hasNext = true;
            ai.next = new MatchSquare(4, 4);
            ai.cells = GiantRules.Cells(4, 4);
            ai.nextAt = s.clockTime;
            s.boss.moon.count = 1;
            MoonEngine<SnapshotPiece>.LastingTick(Host(s), BossAttacks.ById("moonSpinMove"));
            int want = kind == 1 ? 0 : kind == 3 ? 2 : 1;
            Check(s.boss.x == 4 && s.boss.y == 4 && s.raid.kingHits == want && !king.shield, $"旋回突撃 {kind}: 1 歩の被弾は {want} 回（{s.raid.kingHits}）");
            Check(s.Contains(king) && At(king) != new MatchSquare(4, 4) && !s.Contains(gold), $"旋回突撃 {kind}: 王将は押し出され、隣の駒は斬られる");
        }
    }

    // 討伐任務の王将と炎上マス：消失せず HP -1。炎の中の移動・炎から出るときは減らない（版 15 までの棋譜は消失する）
    static void TestRaidKingFire()
    {
        BoardSnapshot Fire(int kx, int ky)
        {
            BoardSnapshot s = SentinelAt(3);
            StopMoon(s);
            s.boss.x = 8;
            s.boss.y = 0;
            s.MovePiece(KingOf(s), kx, ky);
            foreach (MatchSquare c in GiantRules.Cells(3, 4)) Host(s).Ignite(c.x, c.y, T(60));
            return s;
        }
        void Step(BoardSnapshot s, int tx, int ty)
        {
            SnapshotPiece k = KingOf(s);
            BoardSimulator.Advance(s, 20); // 連打の間隔が明けるまで
            Check(BoardSimulator.Apply(s, KMv(P1, k.x, k.y, tx, ty)), $"炎と王将: ({tx}, {ty}) へ動ける");
        }

        // 外から入る：HP -1。中を歩いて、外へ出る間は減らない。もう一度入ると、また減る
        BoardSnapshot a = Fire(1, 4);
        Step(a, 2, 4);
        Check(!a.gameOver && KingOf(a) != null && At(KingOf(a)) == new MatchSquare(2, 4) && a.raid.kingHits == 1, $"炎と王将: 入ると HP -1 で、消失しない（{a.raid.kingHits}）");
        BoardSimulator.Advance(a, 40);
        Check(a.raid.kingHits == 1, "炎と王将: 中で止まっていても減らない");
        Step(a, 3, 4);
        Step(a, 4, 4);
        Step(a, 5, 4);
        Check(a.raid.kingHits == 1 && !a.IsBurning(5, 4), $"炎と王将: 炎の中を動いて出る間は減らない（{a.raid.kingHits}）");
        Step(a, 4, 4);
        Check(a.raid.kingHits == 2, "炎と王将: 出てから入り直すと、また HP -1");

        // 盾では防げず、盾は割れずに残る。そのあとのボスの攻撃は、今までどおり盾が受ける
        BoardSnapshot b = Fire(1, 4);
        KingOf(b).shield = true;
        Step(b, 2, 4);
        Check(b.raid.kingHits == 1 && KingOf(b).shield, $"炎と王将: 盾があっても HP -1 で、盾は残る（{b.raid.kingHits}）");
        BossEngine<SnapshotPiece>.HitPiece(Host(b), KingOf(b), "moonSword");
        Check(b.raid.kingHits == 1 && !KingOf(b).shield, "炎と王将: 残った盾は、ボスの攻撃を受けて割れる");

        // HP が残り 1 なら、入ると負け
        BoardSnapshot c1 = Fire(1, 4);
        c1.raid.kingHits = MOON.KingMaxHits - 1;
        Step(c1, 2, 4);
        Check(c1.gameOver && BoardSimulator.RaidOutcomeOf(c1) == RaidOutcome.KingHits, "炎と王将: 残り HP 1 で入ると負け");

        // 炎の弾の真ん中で受けても、歩いて出られる（弾の 1 回だけ）
        BoardSnapshot d = Fire(3, 4);
        Step(d, 2, 3);
        Step(d, 1, 3);
        Check(!d.gameOver && d.raid.kingHits == 0 && At(KingOf(d)) == new MatchSquare(1, 3), "炎と王将: 炎の弾の真ん中から歩いて出られる");

        // 王将以外の駒は今までどおり消失する
        BoardSnapshot e = Fire(0, 0);
        SnapshotPiece gold = Put(e, PieceType.GoldGeneral, P1, 1, 4);
        Host(e).Relocate(gold, 2, 4);
        Check(!e.Contains(gold), "炎と王将: ほかの駒は消失する");

        // 版 15 までの棋譜は、王将も消失して負け
        BoardSnapshot old = Fire(1, 4);
        old.kingBurnsAway = true;
        Step(old, 2, 4);
        Check(old.gameOver && BoardSimulator.RaidOutcomeOf(old) == RaidOutcome.KingLost, "炎と王将: 古い棋譜は消失する");
        Check(BoardSnapshot.FromJson(old.ToJson()).kingBurnsAway && !BoardSnapshot.FromJson(a.ToJson()).kingBurnsAway, "炎と王将: 局面の JSON に決まりが残る");
    }

    // 討伐任務の王将と火薬：自分から踏むと HP -1 で、消失せずにそのマスへ進む（版 22 までの棋譜は減らない）
    static void TestRaidKingBlast()
    {
        BoardSnapshot Bomb(PlayerType owner)
        {
            BoardSnapshot s = SentinelAt(3);
            StopMoon(s);
            s.boss.x = 8;
            s.boss.y = 0;
            s.MovePiece(KingOf(s), 1, 4);
            Put(s, PieceType.Gunpowder, owner, 2, 4);
            return s;
        }
        void Step(BoardSnapshot s)
        {
            BoardSimulator.Advance(s, 20); // 連打の間隔が明けるまで
            Check(BoardSimulator.Apply(s, KMv(P1, 1, 4, 2, 4)), "火薬と王将: 火薬のマスへ動ける");
        }

        foreach (PlayerType owner in new[] { P1, P2 })
        {
            BoardSnapshot a = Bomb(owner);
            SnapshotPiece near = Put(a, PieceType.GoldGeneral, P1, 3, 4);
            Step(a);
            Check(!a.gameOver && At(KingOf(a)) == new MatchSquare(2, 4) && a.raid.kingHits == 1 && !a.Contains(near), $"火薬と王将: 踏むと HP -1 で、そのマスへ進む（{owner}・{a.raid.kingHits}）");
        }

        // 盾・カウンターでは防げず、盾は割れずに残る。無敵なら受けない
        BoardSnapshot b = Bomb(P1);
        KingOf(b).shield = true;
        Step(b);
        Check(b.raid.kingHits == 1 && KingOf(b).shield, $"火薬と王将: 盾があっても HP -1 で、盾は残る（{b.raid.kingHits}）");
        BoardSnapshot v = Bomb(P1);
        KingOf(v).invincibleUntil = Never;
        Step(v);
        Check(v.raid.kingHits == 0 && At(KingOf(v)) == new MatchSquare(2, 4), "火薬と王将: 無敵なら減らない");

        // HP が残り 1 なら、踏むと負け
        BoardSnapshot c = Bomb(P1);
        c.raid.kingHits = MOON.KingMaxHits - 1;
        Step(c);
        Check(c.gameOver && BoardSimulator.RaidOutcomeOf(c) == RaidOutcome.KingHits, "火薬と王将: 残り HP 1 で踏むと負け");

        // ほかの駒が踏んだ爆発に巻き込まれても減らない
        BoardSnapshot d = Bomb(P1);
        Put(d, PieceType.Pawn, P1, 1, 3);
        d.MovePiece(d.At(2, 4), 2, 3);
        BoardSimulator.Advance(d, 20);
        Check(BoardSimulator.Apply(d, KMv(P1, 1, 3, 2, 3)) && d.At(2, 3) == null && d.raid.kingHits == 0, $"火薬と王将: 巻き込まれただけなら減らない（{d.raid.kingHits}）");

        // 版 22 までの棋譜は減らない
        BoardSnapshot old = Bomb(P1);
        old.kingBlastproof = true;
        Step(old);
        Check(old.raid.kingHits == 0 && At(KingOf(old)) == new MatchSquare(2, 4), "火薬と王将: 古い棋譜は減らない");
        Check(BoardSnapshot.FromJson(old.ToJson()).kingBlastproof && !BoardSnapshot.FromJson(b.ToJson()).kingBlastproof, "火薬と王将: 局面の JSON に決まりが残る");
    }

    // 討伐任務の敵の巨人型の駒：攻撃力が決まっている魔法は、攻撃力の半分（切り捨て）の HP が減る。ほかの攻撃・味方の駒は今までどおり 1
    static void TestRaidGiantMagic()
    {
        Dictionary<string, int> keep = RaidRules.MagicBossDamages;
        RaidRules.MagicBossDamages = new Dictionary<string, int> { { "Bow", 4 }, { "Bomb", 4 }, { "Sword", 5 }, { "Meteor", 12 }, { "Cannon", 24 }, { "BlackHole", 1 } }; // 本番の値
        try
        {
            Check(RaidRules.GiantDamage(BossHit.OfMagic("Sword")) == 2 && RaidRules.GiantDamage(BossHit.OfMagic("Bow")) == 2 && RaidRules.GiantDamage(BossHit.OfMagic("Bomb")) == 2
                  && RaidRules.GiantDamage(BossHit.OfMeteor(false)) == 6 && RaidRules.GiantDamage(BossHit.OfMagic("Cannon")) == 12, "巨人と魔法: 攻撃力の半分（切り捨て）");
            Check(RaidRules.GiantDamage(BossHit.OfMagic("BlackHole")) == 1 && RaidRules.GiantDamage(BossHit.OfMagic("Shield")) == 1 && RaidRules.GiantDamage(BossHit.Explosion) == 1
                  && RaidRules.GiantDamage(BossHit.Snipe) == 1 && RaidRules.GiantDamage(BossHit.OfPiece(PieceType.Rook, false)) == 1 && RaidRules.GiantDamage(BossHit.OfSpecial(PieceType.Rook)) == 1,
                "巨人と魔法: 魔法のほかの攻撃は 1");

            // 王将 (2, 4) の前に巨人型の駒（中央 (4, 4)）。ボスは右奥で止める
            BoardSnapshot Ready(string magic, PieceType type, PlayerType owner, bool delays, out SnapshotPiece g)
            {
                BoardSnapshot s = SentinelAt(3);
                StopMoon(s);
                s.boss.x = 8;
                s.boss.y = 0;
                s.players[0].skills = Kassen(1, new[] { magic }, new string[0]).players[0].skills;
                s.players[0].energy = 100;
                s.delaysStrikes = delays;
                s.MovePiece(KingOf(s), 2, 4);
                g = Put(s, type, owner, 4, 4);
                g.hp = GiantRules.MaxHpOf(type);
                return s;
            }
            MatchAction Cast(string magic)
            {
                switch (magic)
                {
                    case "Bomb": return Own(MgTo("Bomb", 2, 4, 4, 4), P1);
                    case "Bow": return Own(MgTo("Bow", 2, 4, 3, 4), P1);
                    case "Sword": return Own(Mg("Sword", (2, 4)), P1);
                    default: return Own(Mg(magic, (5, 5)), P1);
                }
            }
            foreach (bool delays in new[] { false, true })
            {
                foreach (string magic in new[] { "Sword", "Bow", "Bomb", "Meteor" })
                {
                    string label = $"巨人と魔法（{magic}・{(delays ? "着弾を待つ" : "すぐ当たる")}）";
                    int hit = RaidRules.GiantDamage(BossHit.OfMagic(magic));
                    BoardSnapshot s = Ready(magic, PieceType.MoonAkaoni, P2, delays, out SnapshotPiece g);
                    int full = g.hp;
                    Check(BoardSimulator.Apply(s, Cast(magic), out string why), $"{label}: 使える {why}");
                    BoardSimulator.LandAllMeteors(s);
                    Check(hit >= full ? !s.Contains(g) : s.Contains(g) && g.hp == full - hit, $"{label}: HP {full} から {hit} 減る（{g.hp}）");

                    BoardSnapshot old = Ready(magic, PieceType.MoonAkaoni, P2, delays, out SnapshotPiece o);
                    old.oldGiantDamage = true;
                    BoardSimulator.Apply(old, Cast(magic));
                    BoardSimulator.LandAllMeteors(old);
                    Check(old.Contains(o) && o.hp == full - 1, $"{label}: 版 16 までの棋譜は 1 だけ減る（{o.hp}）");
                    Check(BoardSnapshot.FromJson(old.ToJson()).oldGiantDamage && !BoardSnapshot.FromJson(s.ToJson()).oldGiantDamage, $"{label}: 局面の JSON に決まりが残る");
                }
            }

            // HP 3 の守護プログラムは、剣 2 回で倒れる
            {
                BoardSnapshot s = Ready("Sword", PieceType.MoonGiant, P2, false, out SnapshotPiece g);
                BoardSimulator.Apply(s, Cast("Sword"));
                Check(s.Contains(g) && g.hp == 1, $"巨人と魔法: 守護プログラムは剣 1 回で残り 1（{g.hp}）");
                BoardSimulator.Advance(s, 60);
                if (s.Contains(g)) s.MovePiece(g, 4, 4);
                Check(BoardSimulator.Apply(s, Cast("Sword"), out string why) && !s.Contains(g), $"巨人と魔法: 剣 2 回で倒れる {why}");
            }

            // 味方の巨人は、自分のボムに巻き込んでも 1
            {
                BoardSnapshot s = Ready("Bomb", PieceType.Giant, P1, false, out SnapshotPiece g);
                Check(BoardSimulator.Apply(s, Cast("Bomb"), out string why) && g.hp == GiantRules.MaxHp - 1, $"巨人と魔法: 味方の巨人は 1（{g.hp}）{why}");
            }

            // 剣で火薬を爆発させた：剣は届かず、爆発だけが当たった巨人は 1
            {
                BoardSnapshot s = Ready("Sword", PieceType.MoonAkaoni, P2, false, out SnapshotPiece g);
                s.MovePiece(g, 5, 4);
                Put(s, PieceType.Gunpowder, P2, 3, 4);
                Check(BoardSimulator.Apply(s, Cast("Sword"), out string why) && g.hp == GiantRules.BossPieceHp - 1, $"巨人と魔法: 剣で起こした爆発は 1（{g.hp}）{why}");
            }

            // 基本対戦では、相手の巨人も剣で 1
            {
                BoardSnapshot s = Kassen(1, new[] { "Sword" }, new string[0]);
                ClearToKings(s);
                s.delaysStrikes = false;
                s.MovePiece(KingOf(s), 2, 4);
                s.players[0].energy = 40;
                SnapshotPiece g = Put(s, PieceType.Giant, P2, 4, 4);
                g.hp = GiantRules.MaxHp;
                Check(BoardSimulator.Apply(s, Cast("Sword"), out string why) && g.hp == GiantRules.MaxHp - 1, $"巨人と魔法: 基本対戦は 1（{g.hp}）{why}");
            }
        }
        finally
        {
            RaidRules.MagicBossDamages = keep;
        }
    }

    static void TestMoonDefs()
    {
        Check(MOON.IsMoon && MOON.IsFortress && !MOON.IsMoonBody && MOON.Hp == 300, "月面要塞: 月王の HP は 300");
        Check(!BossDefs.Yousai.IsMoon && !MOON.IsSkyFort && BossDefs.Yousai.Hp == 100, "月面要塞: ほかの要塞は変わらない（天空要塞は SkyFortressTests）");
        Check(BossDefs.MoonCore.Hp == 50 && BossDefs.MoonCore.W == 3 && BossDefs.MoonGuardian.Hp == 100 && BossDefs.MoonGuardian.W == 3 && BossDefs.MoonSentinel.Hp == 75 && BossDefs.MoonSentinel.W == 1, "月面要塞: 動力源 50・守護プログラム 100・番人 75（1×1）");
        foreach (BossDef d in new[] { BossDefs.MoonCore, BossDefs.MoonGuardian, BossDefs.MoonSentinel })
        {
            Check(BossDefs.ById(d.Id) == d && d.IsMoonBody && BossDefs.MainOf(d) == MOON && !BossDefs.All.Contains(d), $"{d.Id}: 引ける・一覧には出ない");
        }
        foreach (BossAttackEntry e in new[] { MOON, BossDefs.MoonGuardian, BossDefs.MoonSentinel }.SelectMany(d => d.Attacks)) Check(BossAttacks.ById(e.Id) != null, $"{e.Id}: 攻撃の定義がある");
        Check(MoonRules.Ring.Length == 24 && MoonRules.Ring.Distinct().Count() == 24 && MoonRules.Ring.All(c => Math.Max(Math.Abs(c.x - 4), Math.Abs(c.y - 4)) == 3), "第 3 階層: 床の中央は、中央から 3 マス離れた 24 マスを一周する");
        for (int i = 0; i < 24; i++)
        {
            MatchSquare a = MoonRules.Ring[i], b = MoonRules.Ring[(i + 1) % 24];
            Check(Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y) == 1, $"第 3 階層: 床は 1 マスずつ動く（{i}）");
        }
        foreach (PieceType t in PieceNames.All.Where(x => PieceRules.IsMoonPiece(x) && !PieceRules.IsSkyPiece(x)))
        {
            Check(PieceRules.IsMinion(t) && !PieceRules.GoesToHand(t) && !PieceRules.CanPromote(t) && PieceValues.MinionGain(t) > 0, $"{PieceNames.Full(t)}: ボスの席の駒（持ち駒にならない・倒すとエナジー）");
            if (PieceRules.IsMoonGiant(t)) Check(GiantRules.MaxHpOf(t) == GiantRules.MaxHpOf(GiantRules.BodyOf(t)), $"{PieceNames.Full(t)}: もとの駒と同じ HP");
        }
        Check(PieceNames.All.Count(x => PieceRules.IsMoonPiece(x) && !PieceRules.IsSkyPiece(x)) == 12, "守護プログラムの駒は 12 種類");
    }

    static void TestMoonStart()
    {
        BoardSnapshot s = RaidM();
        Check(s.raid.moon && s.raid.floor == 1 && s.boss.dormant && s.boss.id == MOON.Id && s.FortressFloor == 0, "第 1 階層: 月王は眠っていて、封印がない");
        Check(OpenKey(s) == string.Join("/", Enumerable.Repeat("ooooooooo", 9)), "第 1 階層: 9×9 の盤");
        Check(At(KingOf(s)) == new MatchSquare(0, 4), "第 1 階層: 王将は 5九");
        s.Player(P1).energy = 40;
        List<MatchAction> legal = BoardSimulator.LegalActions(s, P1);
        Check(legal.Any(a => a.type == MatchActionType.Magic && a.skill == "Shield") && legal.Any(a => a.type == MatchActionType.Forge), "第 1 階層: 魔法と錬成がはじめから使える");
        Check(s.boss.moon.bits.Count == 4, "第 1 階層: ビットは 4 つ");
        for (int f = 2; f <= 5; f++)
        {
            BoardSnapshot n = RaidMAt(f);
            Check(n.raid.floor == f && n.boss.moon.bits.Count == Math.Max(0, 5 - f), $"第 {f} 階層: ビットは {Math.Max(0, 5 - f)} つ（{n.boss.moon.bits.Count}）");
            Check(At(KingOf(n)) == MoonRules.KingStart(f), $"第 {f} 階層: 王将の始めのマス（{At(KingOf(n))}）");
            Check(!string.IsNullOrEmpty(FortressRules.FloorTitle(f, n.boss.Def)) && !string.IsNullOrEmpty(FortressRules.Objective(n.raid, n.boss.Def)), $"第 {f} 階層: 見出しと目標");
        }
    }

    static void TestMoonBits()
    {
        BoardSnapshot s = RaidM(3);
        StopMoonUnitsOnly(s);
        s.bossEvents = new List<BossEvent>();
        List<(int tick, BossEvent e)> shots = new List<(int, BossEvent)>();
        Dictionary<int, int> lockedFor = new Dictionary<int, int>();
        for (int i = 0; i < T(22f); i++)
        {
            s.raid.kingHits = 0;
            foreach (MoonOuterBit b in s.boss.moon.bits) if (b.aim.locked) lockedFor[b.corner] = lockedFor.TryGetValue(b.corner, out int n) ? n + 1 : 1;
            s.bossEvents.Clear();
            BoardSimulator.Tick(s);
            foreach (BossEvent e in s.bossEvents.Where(e => e.Type == BossEventType.MoonFire && e.Attack == MoonRules.OuterBit)) shots.Add((s.clockTime, e));
        }
        Check(shots.Select(x => x.tick).Distinct().Count() == shots.Count && shots.Count >= 12, $"ビット: 同時には撃たない（{shots.Count} 発）");
        foreach (IGrouping<int, (int tick, BossEvent e)> g in shots.GroupBy(x => x.e.Amount))
        {
            List<int> t = g.Select(x => x.tick).ToList();
            Check(t.Zip(t.Skip(1), (a, b) => b - a).All(d => d == T(5f)), $"ビット {g.Key}: 5 秒ごとに撃つ（{string.Join(",", t)}）");
        }
        Check(shots.Select(x => x.e.From).Distinct().Count() == 4 && shots.All(x => !x.e.From.IsOnBoard), "ビット: 4 つの角の、盤の外から撃つ");
        Check(shots.All(x => x.e.Hits == 1), "ビット: 動かない王将には当たる");

        // 照準は 3 秒前に止まる：止まってから動けば当たらない
        BoardSnapshot k = RaidM(3);
        StopMoonUnitsOnly(k);
        k.boss.moon.bits.RemoveRange(1, 3);
        while (!k.boss.moon.bits[0].aim.locked) BoardSimulator.Tick(k);
        int left = k.boss.moon.bits[0].fireAt - k.clockTime;
        Check(Math.Abs(left - T(3f)) <= 1, $"ビット: 照準は撃つ 3 秒前に止まる（{left}）");
        k.MovePiece(KingOf(k), 0, 6);
        BoardSimulator.Advance(k, T(3f) + 2);
        Check(k.raid.kingHits == 0, "ビット: 照準が止まってから動けば当たらない");

        // 錬成した駒がいれば、そちらを優先する
        BoardSnapshot f = RaidM(3);
        StopMoonUnitsOnly(f);
        BoardSimulator.Advance(f, T(2f));
        Check(f.boss.moon.bits[0].aim.target == KingOf(f).serial, "ビット: 駒がなければ王将を狙う");
        SnapshotPiece gold = Put(f, PieceType.GoldGeneral, P1, 3, 7);
        BoardSimulator.Advance(f, 2);
        Check(f.boss.moon.bits[0].aim.target == gold.serial && f.boss.moon.bits[0].aim.Cell == At(gold), "ビット: 錬成した駒が出たら、そちらを狙う");
        BoardSimulator.Advance(f, T(8f));
        Check(!f.pieces.Contains(gold), "ビット: 撃たれた駒は倒れる");
    }

    // 巨人型などの駒だけ止める（ビットは動く）
    static void StopMoonUnitsOnly(BoardSnapshot s)
    {
        s.boss.moon.shots.Clear();
        s.boss.moon.spawnSerial = MoonRules.Floor1Kills;
        s.raid.floorSpawned = 0;
        ClearEnemies(s);
        s.boss.moon.units.Clear();
    }

    static void TestMoonFloor1()
    {
        BoardSnapshot s = RaidM(5);
        s.boss.moon.bits.Clear();
        s.bossEvents = new List<BossEvent>();
        BoardSimulator.Advance(s, T(2f));
        List<SnapshotPiece> g = OfType(s, PieceType.MoonGiant);
        Check(g.Count == 3 && g.All(p => p.x == MoonRules.GiantTopX && p.hp == 3) && g.Select(p => p.y).Distinct().Count() == 3, $"第 1 階層: 上側に巨人型が 3 体現れる（{g.Count}）");
        HashSet<int> rows = new HashSet<int>();
        int bombs = 0, most = 0;
        for (int i = 0; i < T(45f); i++)
        {
            s.raid.kingHits = 0;
            s.bossEvents.Clear();
            BoardSimulator.Tick(s);
            bombs += s.bossEvents.Count(e => e.Type == BossEventType.MoonFire && e.Attack == MoonRules.Bomb);
            most = Math.Max(most, OfType(s, PieceType.MoonGiant).Count);
            foreach (SnapshotPiece p in OfType(s, PieceType.MoonGiant)) rows.Add(p.x);
        }
        Check(rows.Min() == MoonRules.GiantBottomX && rows.Max() == MoonRules.GiantTopX && most == 3, $"第 1 階層: 巨人型は縦に行き来する（{rows.Min()}〜{rows.Max()} 段）");
        Check(OfType(s, PieceType.MoonGiant).All(p => MoonRules.GiantLanes.Contains(p.y)), "第 1 階層: 巨人型は横には動かない");
        Check(bombs >= 3, $"第 1 階層: ときどきボムを投げる（{bombs} 回）");

        // 1 体ずつ倒すと上から補充され、10 体で出口が開く
        for (int k = 1; k <= 10; k++)
        {
            Check(!s.raid.gateOpen, $"第 1 階層: {k - 1} 体ではまだ開かない");
            SnapshotPiece q = OfType(s, PieceType.MoonGiant).FirstOrDefault();
            if (q == null) { Check(false, $"第 1 階層: {k} 体目がいない"); break; }
            s.Remove(q);
            BoardSimulator.Advance(s, 1);
            Check(s.raid.floorKills == k, $"第 1 階層: 倒した数 {s.raid.floorKills}（正しくは {k}）");
            if (k == 10) break;
            s.raid.kingHits = 0;
            for (int i = 0; i < T(4f); i++) { s.raid.kingHits = 0; BoardSimulator.Tick(s); }
            int want = Math.Min(3, 10 - k);
            Check(OfType(s, PieceType.MoonGiant).Count == want, $"第 1 階層: {k} 体倒すと、盤上は {want} 体（{OfType(s, PieceType.MoonGiant).Count}）");
        }
        Check(s.raid.gateOpen && OfType(s, PieceType.MoonGiant).Count == 0, "第 1 階層: 10 体倒すと出口が開く");

        // ボム：投げた巨人が倒れても 3×3 に落ちる
        BoardSnapshot b = RaidM(5);
        StopMoonUnitsOnly(b);
        b.boss.moon.bits.Clear();
        b.boss.moon.shots.Add(new MoonShot { kind = MoonShotKind.Bomb, attack = MoonRules.Bomb, at = b.clockTime + 5, cells = GiantRules.Cells(1, 4), to = new MatchSquare(1, 4) });
        BoardSimulator.Advance(b, 6);
        Check(b.raid.kingHits == 1 && b.boss.moon.shots.Count == 0, "第 1 階層: ボムは 3×3 に当たる");
    }

    static void TestMoonExit()
    {
        for (int floor = 1; floor <= 4; floor++)
        {
            BoardSnapshot s = RaidMAt(floor, 2);
            s.Player(P1).transcendentUsed = true;
            s.raid.kingHits = 3;
            Put(s, PieceType.GoldGeneral, P1, floor == 3 ? 0 : 1, 3);
            s.boss.moon.bits.RemoveAll(x => x.corner > 0);
            if (floor == 1) { StopMoonUnitsOnly(s); s.raid.floorSpawned = 10; BoardSimulator.Advance(s, 1); }
            else
            {
                if (floor == 4)
                {
                    BoardSimulator.Advance(s, T(1f));
                    ClearEnemies(s);
                    BoardSimulator.Advance(s, T(2f));
                }
                s.boss.hp = 0;
                BoardSimulator.Advance(s, 1);
            }
            Check(s.raid.gateOpen && !s.gameOver && s.boss.moon.bits.Count == 0 && s.boss.moon.item, $"第 {floor} 階層: 目標を果たすと出口が開き、ビットが止まり、回復アイテムが出る");
            Check(s.boss.id == MOON.Id && s.boss.dormant && s.boss.hp == 300, $"第 {floor} 階層: ボスの席は月王に戻って眠る");
            MatchSquare exit = floor == 3 ? new MatchSquare(4, 4) : new MatchSquare(8, 4);
            Check(MoonRules.ExitOf(floor) == exit && MoonRules.ItemOf(floor) == new MatchSquare(exit.x, 5), $"第 {floor} 階層: 出口は {(floor == 3 ? "中央" : "5一")}、アイテムはその右");
            Check(!s.IsBroken(exit.x, exit.y) && !s.boss.IsSky(exit.x, exit.y) && !s.boss.IsSky(exit.x, 5), $"第 {floor} 階層: 出口とアイテムのマスに床がある");
            BoardSimulator.Advance(s, T(1.2f));
            s.raid.kingHits = 3;
            KingTo(s, exit.x, 5);
            Check(s.raid.kingHits == 0 && !s.Player(P1).transcendentUsed && !s.boss.moon.item && s.raid.floor == floor, $"第 {floor} 階層: 回復アイテムで HP と超常魔法が戻る（1 回だけ）");
            KingTo(s, exit.x, exit.y);
            Check(s.raid.floor == floor + 1 && !s.raid.gateOpen, $"第 {floor} 階層: 出口に入ると次の階層へ");
            Check(s.HandCount(P1, PieceType.GoldGeneral) == 1 && OfType(s, PieceType.GoldGeneral).Count == 0, $"第 {floor} 階層: 自分の駒は持ち駒に戻る");
        }
    }

    static void TestMoonFloor2()
    {
        BoardSnapshot s = RaidMAt(2, 4);
        Check(s.boss.id == BossDefs.MoonCore.Id && s.boss.IsAlive && s.boss.x == 3 && s.boss.y == 3 && s.boss.hp == 50, "第 2 階層: 中央に動力源");
        s.boss.moon.bits.Clear();
        HashSet<PieceType> seen = new HashSet<PieceType>();
        int most = 0;
        Dictionary<string, int> attacks = new Dictionary<string, int>();
        s.bossEvents = new List<BossEvent>();
        for (int i = 0; i < T(60f); i++)
        {
            s.raid.kingHits = 0;
            s.bossEvents.Clear();
            BoardSimulator.Tick(s);
            foreach (SnapshotPiece p in OfType(s, MoonRules.Soldiers)) seen.Add(p.type);
            most = Math.Max(most, OfType(s, MoonRules.Soldiers).Count);
            foreach (MoonShot x in s.boss.moon.shots.Where(x => x.since == s.clockTime)) attacks[x.attack] = attacks.TryGetValue(x.attack, out int n) ? n + 1 : 1;
            foreach (BossEvent e in s.bossEvents.Where(e => e.Type == BossEventType.MoonFire)) attacks[e.Attack] = attacks.TryGetValue(e.Attack, out int n) ? n + 1 : 1;
        }
        Check(seen.Count == 4 && most == MoonRules.SpawnMax, $"第 2 階層: 剣・狙撃手・盾・槍が沸く（{string.Join("・", seen.Select(PieceNames.Short))}・最大 {most} 体）");
        Check(s.boss.ai.phase == BossAiState.Cooldown && s.boss.x == 3 && s.boss.y == 3, "第 2 階層: 動力源は動かない・攻撃しない");
        Check(new[] { MoonRules.UnitSnipe, MoonRules.UnitSword, MoonRules.UnitShield }.All(attacks.ContainsKey) || attacks.Count >= 4, $"第 2 階層: 守護プログラムが攻撃してくる（{string.Join("・", attacks.Select(a => $"{a.Key} {a.Value}"))}）");
        // 倒しても、また沸く
        ClearEnemies(s);
        for (int i = 0; i < T(5f); i++) { s.raid.kingHits = 0; BoardSimulator.Tick(s); }
        Check(OfType(s, MoonRules.Soldiers).Count > 0, "第 2 階層: 倒しても沸き続ける");
        // 盾は 1 回守る。割れたら張り直す
        ClearEnemies(s);
        s.boss.moon.shots.Clear();
        s.boss.moon.spawnNext = s.clockTime + 1;
        s.boss.moon.spawnSerial = 2;
        for (int i = 0; i < T(1.3f); i++) { s.raid.kingHits = 0; BoardSimulator.Tick(s); }
        SnapshotPiece sh = OfType(s, PieceType.MoonShield).FirstOrDefault();
        Check(sh != null && sh.shield, "第 2 階層: 盾の守護プログラムは盾を張って現れる");
        // 動力源を壊す：残骸が残り、残った駒は動かなくなり、出口が開く
        BoardSimulator.Advance(s, 1);
        BossEngine<SnapshotPiece>.Damage(Host(s), BossHit.Snipe, new MatchSquare(4, 4));
        Check(s.boss.hp < 50 && s.boss.hp > 0 && !s.raid.gateOpen, $"第 2 階層: 動力源にダメージが入る（{s.boss.hp}）");
        s.boss.hp = 1;
        BossEngine<SnapshotPiece>.Damage(Host(s), BossHit.Snipe, new MatchSquare(4, 4));
        BoardSimulator.Advance(s, 1);
        Check(!s.gameOver && s.raid.gateOpen && s.boss.moon.wreck && s.boss.moon.halted, "第 2 階層: 動力源が壊れると出口が開く（討伐成功にはならない）");
        Check(Enumerable.Range(0, 81).All(i => (s.IsBroken(i % 9, i / 9)) == (Math.Abs(i % 9 - 4) <= 1 && Math.Abs(i / 9 - 4) <= 1)), "第 2 階層: 残骸のマスには入れない");
        List<string> where = OfType(s, MoonRules.Soldiers).Select(p => $"{p.serial}@{p.x}{p.y}").ToList();
        s.raid.kingHits = 0;
        BoardSimulator.Advance(s, T(10f));
        Check(where.Count > 0 && s.raid.kingHits == 0 && OfType(s, MoonRules.Soldiers).Select(p => $"{p.serial}@{p.x}{p.y}").SequenceEqual(where), "第 2 階層: 残った駒は動かない・攻撃しない・もう沸かない");
    }

    static void TestMoonFloor3()
    {
        BoardSnapshot s = RaidMAt(3, 6);
        Check(s.boss.id == BossDefs.MoonGuardian.Id && s.boss.hp == 100 && s.boss.x == 3 && s.boss.y == 3, "第 3 階層: 中央に守護プログラム");
        Check(Enumerable.Range(0, 81).Count(i => !s.boss.IsSky(i / 9, i % 9)) == 9 && At(KingOf(s)) == new MatchSquare(1, 4), "第 3 階層: 床は 3×3 だけ。王将はその真ん中");
        s.boss.moon.bits.Clear();
        s.boss.ai.until = Never;
        SnapshotPiece gold = Put(s, PieceType.GoldGeneral, P1, 0, 3);
        SnapshotPiece bird = Put(s, PieceType.Bird, P1, 1, 6); // 床の行く手に浮いている鳥
        s.Cell(0, 5).trap = (int)P1;
        BoardSimulator.Advance(s, T(MoonRules.IslandStartSec));
        Check(s.boss.moon.Island == new MatchSquare(1, 5) && At(KingOf(s)) == new MatchSquare(1, 5) && At(gold) == new MatchSquare(0, 4) && s.Cell(0, 6).HasTrap, $"第 3 階層: 床と一緒に駒もマスの状態も 1 マス動く（{s.boss.moon.Island}・{At(KingOf(s))}）");
        Check(s.pieces.Contains(bird) && At(bird) == new MatchSquare(1, 3) && s.At(1, 3) == bird, "第 3 階層: 行く手に浮いていた鳥は、床の後ろへ抜ける");
        s.Remove(bird);
        s.Cell(0, 6).trap = -1;
        BoardSimulator.Advance(s, T(MoonRules.IslandStepSec) * 23);
        Check(s.boss.moon.Island == new MatchSquare(1, 4) && At(KingOf(s)) == new MatchSquare(1, 4) && At(gold) == new MatchSquare(0, 3) && s.raid.kingHits == 0, "第 3 階層: 24 回で一周して元に戻る");
        BoardSimulator.Advance(s, T(MoonRules.IslandStepSec));
        Check(s.boss.moon.Island == new MatchSquare(1, 5), "第 3 階層: 一周しても回り続ける");
        List<MatchAction> legal = BoardSimulator.LegalActions(s, P1);
        Check(legal.Where(a => a.type == MatchActionType.Move && a.from == At(KingOf(s))).All(a => s.boss.moon.IsFloor(a.to.x, a.to.y)), "第 3 階層: 王将は床の外へ出られない");

        // 隕石：床に当てずに守護プログラムへ落とすと 2 倍＋気絶。床に当てると駒が巻き込まれる
        BoardSnapshot m = RaidMAt(3, 6);
        m.boss.moon.bits.Clear();
        m.boss.ai.until = Never;
        m.boss.moon.islandNext = -1;
        m.Player(P1).energy = 100;
        MatchAction meteor = Own(Mg("Meteor", (4, 4)), P1);
        Check(BoardSimulator.Apply(m, meteor), "第 3 階層: 中央へ隕石を落とせる");
        BoardSimulator.Advance(m, T(6f));
        Check(m.boss.hp == 100 - 2 * RaidRules.BossDamage(m.boss.Def, BossHit.OfMeteor(false)) && !m.IsBroken(4, 4) && m.raid.kingHits == 0, $"第 3 階層: 空だけに落とした隕石は 2 倍のダメージ（HP {m.boss.hp}）");

        // 細光線・突進
        foreach (string id in new[] { "moonRay", "moonCharge" })
        {
            using (FixedOn(BossDefs.MoonGuardian, id))
            {
                BoardSnapshot a = RaidMAt(3, 9);
                a.boss.moon.bits.Clear();
                int seen = 0;
                for (int i = 0; i < T(60f); i++)
                {
                    a.raid.kingHits = 0;
                    BoardSimulator.Tick(a);
                    if (id == "moonRay")
                    {
                        MoonShot r = a.boss.moon.shots.FirstOrDefault(x => x.kind == MoonShotKind.Beam && x.at == a.clockTime + 1);
                        if (r == null) continue;
                        seen++;
                        Check(r.cells.GroupBy(c => Math.Max(Math.Abs(c.x - 4), Math.Abs(c.y - 4))).All(g => g.Count() == 1), "細光線: 幅 1 マス");
                    }
                    else if (a.boss.ai.phase == BossAiState.Telegraph && a.boss.ai.until == a.clockTime + 1)
                    {
                        seen++;
                        MatchSquare c = a.boss.moon.Island;
                        int safe = GiantRules.Cells(c.x, c.y).Count(q => !a.boss.ai.cells.Contains(q));
                        // 床は、着弾の tick に動くこともある（狙いは、そのときの床で決めている）
                        MatchSquare n = MoonRules.Ring[(a.boss.moon.islandStep + 1) % 24];
                        int safeNext = GiantRules.Cells(n.x, n.y).Count(q => !a.boss.ai.cells.Contains(q));
                        Check(Math.Max(safe, safeNext) >= 3, $"突進: 床の 3 マス以上は空く（{safe}・{safeNext}）");
                    }
                }
                Check(seen >= 8, $"{id}: くり返し攻撃する（{seen} 回）");
                Check(a.boss.x == 3 && a.boss.y == 3, $"{id}: 守護プログラムは中央に戻る");
            }
        }

        // 倒す：中央に床が現れて、真ん中が出口。回る床は止まり、必ず中央の床とつながる
        for (int step = 0; step < 24; step++)
        {
            BoardSnapshot w = RaidMAt(3, 6);
            w.boss.moon.islandStep = step;
            w.MovePiece(KingOf(w), MoonRules.Ring[step].x, MoonRules.Ring[step].y);
            w.boss.hp = 0;
            BoardSimulator.Advance(w, 1);
            bool ok = w.raid.gateOpen && w.boss.moon.centerFloor && GiantRules.Cells(4, 4).All(c => !w.boss.IsSky(c.x, c.y));
            BoardSimulator.Advance(w, T(3f));
            ok &= w.boss.moon.islandStep == step && Reaches(w, new MatchSquare(4, 4));
            Check(ok, $"第 3 階層: 倒すと中央に床が現れ、床が {step} 番目のマスにいても歩いて出口へ行ける");
        }
    }

    // 王将が 1 マスずつ歩いて goal へ行けるか
    static bool Reaches(BoardSnapshot s, MatchSquare goal)
    {
        SnapshotPiece k = KingOf(s);
        HashSet<MatchSquare> seen = new HashSet<MatchSquare> { At(k) };
        Queue<MatchSquare> q = new Queue<MatchSquare>(seen);
        while (q.Count > 0)
        {
            MatchSquare c = q.Dequeue();
            if (c == goal) return true;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    MatchSquare n = new MatchSquare(c.x + dx, c.y + dy);
                    if (!n.IsOnBoard || seen.Contains(n) || s.IsBlockedFor(k, n.x, n.y) || s.BossAt(n.x, n.y) || s.At(n.x, n.y) != null) continue;
                    seen.Add(n);
                    q.Enqueue(n);
                }
            }
        }
        return false;
    }

    static void TestMoonFloor4()
    {
        BoardSnapshot s = RaidMAt(4, 8);
        s.boss.moon.bits.Clear();
        BoardSimulator.Advance(s, T(1f));
        List<MatchSquare> ryuou = OfType(s, PieceType.MoonRyuou).Select(At).ToList(), ryuma = OfType(s, PieceType.MoonRyuma).Select(At).ToList();
        Check(ryuou.Count == 4 && ryuou.All(MoonRules.RyuouCells.Contains) && ryuma.Count == 4 && ryuma.All(MoonRules.RyumaCells.Contains), $"第 4 階層: 竜王型が上下左右の奥、竜馬型が四隅に沸く（{ryuou.Count}・{ryuma.Count}）");
        Check(s.boss.dormant && s.raid.switches == 0, "第 4 階層: 番人はまだいない");
        int slides = 0;
        s.bossEvents = new List<BossEvent>();
        for (int i = 0; i < T(20f); i++)
        {
            s.raid.kingHits = 0;
            s.bossEvents.Clear();
            BoardSimulator.Tick(s);
            slides += s.bossEvents.Count(e => e.Type == BossEventType.MinionStep && e.Attack == MoonRules.Slide);
        }
        Check(slides >= 12, $"第 4 階層: 竜王型・竜馬型が走って襲ってくる（{slides} 回）");
        while (OfType(s, PieceType.MoonRyuou, PieceType.MoonRyuma).Count > 1) s.Remove(OfType(s, PieceType.MoonRyuou, PieceType.MoonRyuma)[0]);
        for (int i = 0; i < T(3f); i++) { s.raid.kingHits = 0; BoardSimulator.Tick(s); }
        Check(s.boss.dormant, "第 4 階層: 1 体でも残っていれば番人は出ない");
        ClearEnemies(s);
        for (int i = 0; i < T(MoonRules.SentinelWaitSec) + 3; i++) { s.raid.kingHits = 0; BoardSimulator.Tick(s); }
        Check(s.boss.id == BossDefs.MoonSentinel.Id && s.boss.IsAlive && s.boss.hp == 75 && s.boss.w == 1 && s.raid.switches == 1, "第 4 階層: 全滅させると番人が現れる");
        HashSet<MatchSquare> places = new HashSet<MatchSquare>();
        for (uint seed = 1; seed <= 12; seed++)
        {
            BoardSnapshot t = SentinelAt(seed);
            places.Add(new MatchSquare(t.boss.x, t.boss.y));
        }
        Check(places.Count >= 6, $"第 4 階層: 番人の現れるマスはランダム（{places.Count} か所）");
        s.boss.hp = 0;
        BoardSimulator.Advance(s, 1);
        Check(s.raid.gateOpen && !s.gameOver && MoonRules.ExitOf(4) == new MatchSquare(8, 4), "第 4 階層: 番人を倒すと 5一 に出口");
    }

    // 番人が現れた直後の局面（ビットなし）
    static BoardSnapshot SentinelAt(uint seed)
    {
        BoardSnapshot s = RaidMAt(4, seed);
        s.boss.moon.bits.Clear();
        s.boss.moon.shots.Clear();
        for (int i = 0; i < T(3f) && s.boss.dormant; i++) BoardSimulator.Tick(s);
        return s;
    }

    static void TestMoonSentinel()
    {
        // どの攻撃も、選ばれて最後まで動く（王将は倒れないように、毎 tick 回復する）
        foreach (BossAttackEntry e in BossDefs.MoonSentinel.Attacks)
        {
            BossAttackDef atk = BossAttacks.ById(e.Id);
            using (FixedOn(BossDefs.MoonSentinel, e.Id))
            {
                BoardSnapshot s = SentinelAt(3);
                s.bossEvents = new List<BossEvent>();
                List<BossEvent> all = new List<BossEvent>();
                int done = 0, hits = 0;
                string last = "";
                for (int i = 0; i < T(40f) && !s.gameOver; i++)
                {
                    s.raid.kingHits = 0;
                    s.bossEvents.Clear();
                    BoardSimulator.Tick(s);
                    all.AddRange(s.bossEvents);
                    hits += s.raid.kingHits;
                    string now = s.boss.ai.attack;
                    if (last == e.Id && now != e.Id) done++;
                    last = now;
                    Check(s.boss.x >= 0 && s.boss.x < 9 && s.boss.y >= 0 && s.boss.y < 9, $"{e.Id}: 盤の中にいる");
                    SnapshotPiece on = s.At(s.boss.x, s.boss.y);
                    if (!s.boss.moon.airborne && on != null) Check(false, $"{e.Id}: 番人と駒が重なった（{PieceNames.Full(on.type)}）");
                }
                Check(done >= 3, $"番人 {atk.Name}: くり返し使う（{done} 回）");
                switch (e.Id)
                {
                    case "moonGuard": Check(all.Any(x => x.Type == BossEventType.GuardStart) && all.Any(x => x.Type == BossEventType.Telegraph && x.Attack == "moonBash"), "番人: 盾のあとにシールドバッシュ"); break;
                    case "moonWarp": Check(all.Any(x => x.Type == BossEventType.MoonWarp) && all.Any(x => x.Type == BossEventType.Telegraph && (x.Attack == "moonSword" || x.Attack == "moonLongSword")), "番人: ワープしてすぐ斬る"); break;
                    case "moonFlash":
                    {
                        int flashes = all.Count(x => x.Type == BossEventType.MoonFire && x.Attack == "moonFlash"), ups = all.Count(x => x.Type == BossEventType.MoonWarp && x.Text == "飛び立つ");
                        Check(ups >= 2 && flashes >= (ups - 1) * 5 && flashes <= ups * 5, $"番人: 飛び立って 5 回一閃する（{ups} 回・{flashes} 回）");
                        Check(all.Where(x => x.Type == BossEventType.MoonFire).All(x => x.Cells.Count == 9 && (x.Cells.Select(c => c.x).Distinct().Count() == 1 || x.Cells.Select(c => c.y).Distinct().Count() == 1)), "番人: 一閃は 1×9 か 9×1");
                        break;
                    }
                    case "moonWall": Check(Enumerable.Range(0, 81).Count(i => s.IsWall(i / 9, i % 9)) is int n && n > 0 && n <= MoonRules.WallMax + 2, "番人: 壁を建てる（建てすぎない）"); break;
                    case "moonFire": Check(all.Any(x => x.Type == BossEventType.MoonZone && x.Attack == "moonFire"), "番人: 炎の弾が着弾する"); break;
                    case "moonIce": Check(all.Any(x => x.Type == BossEventType.MoonStun && x.Hits == MoonZoneKind.Ice), "番人: 氷の弾で動けなくなる"); break;
                    case "moonBolt": Check(all.Any(x => x.Type == BossEventType.MoonStun && x.Hits == MoonZoneKind.Shock), "番人: 雷の弾でしびれる"); break;
                }
            }
        }

        // 飛んでいる間は攻撃が当たらない
        BoardSnapshot f = SentinelAt(3);
        f.boss.moon.airborne = true;
        Check(BossEngine<SnapshotPiece>.Damage(Host(f), BossHit.Snipe, new MatchSquare(f.boss.x, f.boss.y)) == 0 && !f.BossAt(f.boss.x, f.boss.y), "番人: 飛んでいる間は無敵で、マスも占めない");

        // 弾：途中の駒に当たると、そこで着弾する
        foreach (string id in new[] { "moonFire", "moonIce", "moonBolt" })
        {
            BoardSnapshot s = SentinelAt(3);
            s.boss.ai.until = Never;
            s.boss.moon.roamNext = Never;
            s.boss.x = 8;
            s.boss.y = 4;
            s.MovePiece(KingOf(s), 0, 4);
            SnapshotPiece gold = Put(s, PieceType.GoldGeneral, P1, 3, 4);
            SnapshotPiece near = Put(s, PieceType.SilverGeneral, P1, 4, 3);
            List<MatchSquare> path = PieceRules.ArrowPath(8, 4, 0, 4);
            s.boss.moon.shots.Add(new MoonShot { kind = MoonShotKind.Orb, attack = id, at = s.clockTime + 1, step = -1, cells = path, from = new MatchSquare(8, 4), to = new MatchSquare(0, 4) });
            BoardSimulator.Advance(s, 20);
            MatchSquare hit = new MatchSquare(3, 4);
            switch (id)
            {
                case "moonFire":
                    Check(!s.pieces.Contains(gold) && !s.pieces.Contains(near) && s.IsHazard(2, 4) && s.IsHazard(4, 5) && !s.IsHazard(5, 4) && s.raid.kingHits == 0, "炎の弾: 当たった駒のところで着弾して 3×3 が炎上する");
                    break;
                case "moonIce":
                    Check(s.pieces.Contains(gold) && s.boss.IsIced(2, 4) && !s.boss.IsIced(1, 4) && s.IsBlockedFor(KingOf(s), 2, 4) && !s.IsBlockedFor(KingOf(s), 1, 4), "氷の弾: 3×3 が氷漬けになり、入れない");
                    Check(gold.cooldownUntil > s.clockTick && near.cooldownUntil > s.clockTick && !BoardSimulator.LegalActions(s, P1).Any(a => a.type == MatchActionType.Move && a.from == hit), "氷の弾: 中にいた駒は動けない");
                    BoardSimulator.Advance(s, T(MoonRules.IceSec));
                    Check(!s.boss.IsIced(2, 4) && gold.cooldownUntil <= s.clockTick && BoardSimulator.LegalActions(s, P1).Any(a => a.type == MatchActionType.Move && a.from == hit), "氷の弾: 溶けると動ける");
                    break;
                default:
                    Check(gold.cooldownUntil > s.clockTick && KingOf(s).cooldownUntil <= s.clockTick && s.boss.moon.stuns.Count == 2, "雷の弾: 中にいた駒がしびれる");
                    // あとから入った駒もしびれ、電流が消えてもしびれは残る
                    BoardSimulator.Advance(s, T(MoonRules.ShockSec) - 25);
                    SnapshotPiece late = Put(s, PieceType.Lance, P1, 2, 5);
                    BoardSimulator.Advance(s, 10);
                    Check(late.cooldownUntil > s.clockTick && s.boss.moon.zones.Count == 1, "雷の弾: あとから入った駒もしびれる");
                    BoardSimulator.Advance(s, 20);
                    Check(s.boss.moon.zones.Count == 0 && late.cooldownUntil > s.clockTick, "雷の弾: 電流が消えても、しびれは自分の時間だけ残る");
                    break;
            }
            Check(s.boss.moon.shots.Count == 0, $"{id}: 弾は消える");
        }
    }

    static void TestMoonKing()
    {
        BoardSnapshot s = RaidMAt(5, 3);
        Check(s.boss.id == MOON.Id && s.boss.IsAlive && s.boss.hp == 300 && s.boss.maxHp == 300 && s.boss.moon.bits.Count == 0, "第 5 階層: 月王（HP 300）。盤の外のビットはいない");
        Dictionary<string, int> count = new Dictionary<string, int>();
        for (int i = 0; i < 600; i++)
        {
            string id = BossEngine<SnapshotPiece>.ChooseAttack(Host(s));
            count[id] = count.TryGetValue(id, out int n) ? n + 1 : 1;
        }
        Check(MOON.Attacks.All(a => count.ContainsKey(a.Id)), $"月王: もとの 3 種類と新しい 4 種類をどれも使う（{string.Join("・", count.Select(c => $"{c.Key} {c.Value}"))}）");

        using (FixedOn(MOON, "moonBits"))
        {
            HashSet<int> sizes = new HashSet<int>();
            for (uint seed = 1; seed <= 16; seed++)
            {
                BoardSnapshot b = RaidMAt(5, seed);
                BoardSimulator.Advance(b, T(FortressRules.WakeSec + 1f) + 3);
                int n = OfType(b, PieceType.MoonBit).Count;
                sizes.Add(n);
                if (seed > 1) continue;
                // 1 秒ごとに狙い、1 秒後に撃つ。狙ったあとは動かない
                SnapshotPiece bit = OfType(b, PieceType.MoonBit)[0];
                b.bossEvents = new List<BossEvent>();
                List<int> at = new List<int>();
                MatchSquare aimed = bit.Minion.Aim.Cell;
                b.MovePiece(KingOf(b), 0, 0);
                for (int i = 0; i < T(6f); i++)
                {
                    b.boss.ai.until = Never;
                    b.raid.kingHits = 0;
                    b.bossEvents.Clear();
                    BoardSimulator.Tick(b);
                    foreach (BossEvent e in b.bossEvents.Where(e => e.Type == BossEventType.MoonFire && ReferenceEquals(e.Piece, bit)))
                    {
                        if (at.Count == 0) Check(e.At == aimed && e.Hits == 0, "月王のビット: 照準は一度狙ったら動かない");
                        at.Add(b.clockTime);
                    }
                }
                Check(at.Count >= 5 && at.Zip(at.Skip(1), (x, y) => y - x).All(d => d == T(1f)), $"月王のビット: 1 秒ごとに撃つ（{string.Join(",", at)}）");
                b.MovePiece(KingOf(b), bit.x > 0 ? bit.x - 1 : 1, bit.y);
                BoardSimulator.Advance(b, T(6f));
                Check(!b.pieces.Contains(bit) || b.gameOver, "月王のビット: しばらくすると消える");
            }
            Check(sizes.Min() == 1 && sizes.Max() == 4, $"月王のビット: 1〜4 体（{string.Join(",", sizes.OrderBy(x => x))}）");
        }

        using (FixedOn(MOON, "moonLaser"))
        {
            HashSet<string> shapes = new HashSet<string>();
            for (uint seed = 1; seed <= 12; seed++)
            {
                BoardSnapshot b = RaidMAt(5, seed);
                while (b.boss.ai.phase != BossAiState.Telegraph) BoardSimulator.Tick(b);
                int rows = b.boss.ai.cells.Select(c => c.x).Distinct().Count(), cols = b.boss.ai.cells.Select(c => c.y).Distinct().Count();
                shapes.Add(cols == 3 ? "縦" : rows == 3 ? "横" : $"{rows}x{cols}"); // 縦は、月王の体のマスを除いた形
                int warn = 0, fire = 0;
                while (b.boss.ai.phase == BossAiState.Telegraph) { warn++; BoardSimulator.Tick(b); }
                Check(b.raid.kingHits == 1, "月王のレーザー: 範囲の王将に当たる");
                while (b.boss.ai.phase == BossAiState.Acting && !b.gameOver) { b.raid.kingHits = 0; fire++; BoardSimulator.Tick(b); }
                Check(Math.Abs(warn - T(3f)) <= 1 && Math.Abs(fire - T(5f)) <= 1, $"月王のレーザー: 3 秒後に放ち、5 秒続く（{warn}・{fire}）");
                Check(Enumerable.Range(0, 81).All(i => b.Cell(i / 9, i % 9).state == CellState.Normal), "月王のレーザー: マスは壊れない・炎上しない");
            }
            Check(shapes.SetEquals(new[] { "縦", "横" }), $"月王のレーザー: 縦 3 筋か横 3 段（{string.Join("・", shapes)}）");
        }

        using (FixedOn(MOON, "moonBarrier"))
        {
            BoardSnapshot b = RaidMAt(5, 3);
            while (b.boss.moon.barrierHp == 0) BoardSimulator.Tick(b);
            BoardSimulator.Tick(b);
            Check(b.boss.moon.barrierHp == 20 && b.boss.hp == 300, "月王のバリア: 20 ダメージ分");
            int until = b.boss.moon.barrierUntil;
            Check(Math.Abs(until - b.clockTime - T(10f)) <= 2, "月王のバリア: 10 秒続く");
            b.boss.ai.until = Never;
            int hit = RaidRules.BossDamage(MOON, BossHit.Snipe), n = 0;
            while (b.boss.moon.barrierHp > 0 && n < 100)
            {
                BossEngine<SnapshotPiece>.Damage(Host(b), BossHit.Snipe, new MatchSquare(b.boss.x, b.boss.y));
                n++;
            }
            Check(b.boss.hp == 300 && n == (20 + hit - 1) / hit, $"月王のバリア: 20 ダメージで壊れ、HP は減らない（{n} 回）");
            BossEngine<SnapshotPiece>.Damage(Host(b), BossHit.Snipe, new MatchSquare(b.boss.x, b.boss.y));
            Check(b.boss.hp == 300 - hit, "月王のバリア: 壊れたあとはダメージが入る");
            b.boss.moon.barrierHp = 20;
            b.boss.moon.barrierUntil = b.clockTime + 5;
            BoardSimulator.Advance(b, 6);
            Check(b.boss.moon.barrierHp == 0, "月王のバリア: 時間でも消える");
        }
        // 張ったら、すぐに別の行動へ
        for (uint seed = 1; seed <= 5; seed++)
        {
            BoardSnapshot b = RaidMAt(5, seed);
            b.boss.moon.forced = "moonBarrier";
            while (b.boss.moon.barrierHp == 0) BoardSimulator.Tick(b);
            BoardSimulator.Advance(b, 2);
            Check(b.boss.ai.phase != BossAiState.Cooldown && b.boss.ai.attack != "moonBarrier", $"月王のバリア: 張ったらすぐ別の行動（{b.boss.ai.phase} {b.boss.ai.attack}）");
        }

        using (FixedOn(MOON, "moonForge"))
        {
            HashSet<PieceType> kinds = new HashSet<PieceType>();
            for (uint seed = 1; seed <= 24; seed++)
            {
                BoardSnapshot b = RaidMAt(5, seed);
                int limit = T(8f);
                for (int i = 0; i < limit && OfType(b, MoonRules.Phantoms).Count == 0; i++) BoardSimulator.Tick(b);
                List<SnapshotPiece> ph = OfType(b, MoonRules.Phantoms);
                Check(ph.Count == 1 && ph[0].hp == GiantRules.MaxHpOf(GiantRules.BodyOf(ph[0].type)) && ph[0].Owner == P2, $"月王の錬成: 幻影のボス駒が 1 体出る（{ph.Count}）");
                if (ph.Count == 0) continue;
                kinds.Add(ph[0].type);
                b.boss.ai.until = Never;
                MatchSquare was = At(ph[0]);
                bool moved = false;
                for (int i = 0; i < T(12f) && !b.gameOver; i++)
                {
                    b.raid.kingHits = 0;
                    BoardSimulator.Tick(b);
                    moved |= At(ph[0]) != was;
                }
                Check(moved, $"月王の錬成: {PieceNames.Full(ph[0].type)}が動く");
            }
            Check(kinds.Count == 4, $"月王の錬成: 4 種類のどれも出る（{kinds.Count}）");
        }

        BoardSnapshot win = RaidMAt(5, 3);
        win.boss.hp = 0;
        BoardSimulator.Advance(win, 1);
        Check(win.gameOver && win.winner == (int)P1, "第 5 階層: 月王を倒せば討伐成功");
    }

    static void TestMoonOldKifu()
    {
        BossDef old = BossDefs.ForKifu("yousaiExHard", 14);
        Check(old != MOON && !old.IsMoon && old.Hp == 100 && old.Name == "月面要塞" && BossDefs.HashIdOf(old.Id) == "yousaiExHard", "棋譜: 版 14 までの月面要塞は、今までの仕組みのまま");
        Check(BossDefs.ForKifu("yousaiExHard", 15) == MOON && BossDefs.ForKifu("yousai", 14) == BossDefs.Yousai && BossDefs.ForKifu("akaoni", 1) == BossDefs.Akaoni, "棋譜: 新しい版は新しい月面要塞・ほかのボスは同じ");
        BoardSnapshot s = RaidYAt(FortressRules.BossFloor, 1, old);
        Check(s.FortressFloor == 5 && s.boss.IsAlive && s.boss.hp == 100, "棋譜: 古い月面要塞も最上階まで進める");
        // ハッシュ：月面要塞の状態は、月面要塞のときだけ入る
        BoardSnapshot m = RaidM();
        string text = MoonHash(m);
        Check(text.Contains("\"yousaiExHard\"") && text.Contains("[\"moon\""), "ハッシュ: 月面要塞の状態が入る");
        Check(!MoonHash(RaidY()).Contains("[\"moon\"") && !MoonHash(s).Contains("[\"moon\""), "ハッシュ: ほかの要塞には入らない");
        BoardSimulator.Advance(m, T(5f));
        Check(MoonHash(m) != text, "ハッシュ: 進めると変わる");
    }

    static string MoonHash(BoardSnapshot s)
    {
        MatchSnapshot snap = new MatchSnapshot { ruleset = "kassen", mode = "bossRaid", boss = s.boss.Clone(), raid = s.raid };
        return MatchHash.BuildText(snap);
    }

    // どの階層も、ランダムに指し続けて壊れない・局面を往復できる・同じシードなら同じ結果・写した局面も同じように進む
    static void TestMoonRandom()
    {
        for (int floor = 1; floor <= 5; floor++)
        {
            for (uint seed = 1; seed <= 3; seed++)
            {
                string a = PlayMoon(floor, seed, true, out int hits);
                Check(a == PlayMoon(floor, seed, false, out _), $"第 {floor} 階層（シード {seed}）: 同じシードなら同じ結果");
                Check(hits > 0, $"第 {floor} 階層（シード {seed}）: 攻撃が当たることがある（{hits}）");
            }
        }
    }

    static string PlayMoon(int floor, uint seed, bool copy, out int hits, Func<int, uint, PieceType[], BoardSnapshot> start = null, double rate = 0.15)
    {
        hits = 0;
        BoardSnapshot s = (start ?? RaidMAt)(floor, seed, new[] { PieceType.Giant, PieceType.Bird, PieceType.Sniper });
        s.bossEvents = new List<BossEvent>();
        GameRng r = new GameRng(seed * 131 + (uint)floor);
        for (int i = 0; i < T(120f) && !s.gameOver; i++)
        {
            if (r.Next() < rate)
            {
                List<MatchAction> legal = BoardSimulator.LegalActions(s, P1);
                if (legal.Count > 0)
                {
                    MatchAction a = r.Pick(legal).Clone();
                    a.t = s.clockTick;
                    BoardSimulator.Apply(s, a);
                }
            }
            s.bossEvents.Clear();
            BoardSimulator.Tick(s);
            hits += s.raid.kingHits;
            s.raid.kingHits = 0; // 倒れないようにして、長く続ける
            if (s.raid.floor != floor) MoonEngine<SnapshotPiece>.EnterFloor(Host(s), floor);
            if (copy && i % 97 == 0)
            {
                BoardSnapshot back = BoardSnapshot.FromJson(s.ToJson());
                List<string> diff = back.Diff(s, true);
                if (diff.Count > 0) Check(false, $"第 {floor} 階層: 局面の往復（{string.Join(" / ", diff.Take(3))}）");
                back.bossEvents = new List<BossEvent>();
                s = i % 2 == 0 ? back : s.Clone();
                s.bossEvents = new List<BossEvent>();
            }
            if (copy && i % 10 == 0) MoonInvariants(s, floor);
        }
        return $"{MatchHash.Fnv1a(MoonHash(s) + string.Join(",", s.pieces.Select(p => $"{p.serial}{p.type}{p.x}{p.y}")))} {s.clockTick} {s.gameOver}";
    }

    static void MoonInvariants(BoardSnapshot s, int floor)
    {
        foreach (SnapshotPiece p in s.pieces)
        {
            foreach (MatchSquare c in p.Footprint())
            {
                if (s.At(c.x, c.y) != p) Check(false, $"第 {floor} 階層: 盤のマスと駒がずれた（{PieceNames.Full(p.type)} {c}）");
                if (s.BossAt(c.x, c.y)) Check(false, $"第 {floor} 階層: 駒とボスが重なった（{PieceNames.Full(p.type)} {c}・{s.boss.id}）");
                if (s.boss.IsSky(c.x, c.y) && !p.HasWing) Check(false, $"第 {floor} 階層: 駒が空に浮いている（{PieceNames.Full(p.type)} {c}）");
            }
        }
        if (s.boss.moon.units.Count > 20 || s.boss.moon.shots.Count > 40) Check(false, $"第 {floor} 階層: 状態がたまり続けている");
    }
}

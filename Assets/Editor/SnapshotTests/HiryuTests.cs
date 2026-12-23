// 討伐任務のボス「飛竜」のテスト：難易度ごとの定義・空（翼のない駒は味方の陣地だけ）・突進・炎の息・しっぽ・往復とハッシュ
//
// 座標は Unity のまま（x = 段。味方の陣地は 0〜2、空は 3〜8。y = 筋）
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestHiryu()
    {
        TestHiryuDefs();
        TestHiryuKingOnlyStart();
        TestHiryuSky();
        TestHiryuDash();
        TestHiryuBreath();
        TestHiryuTail();
        TestHiryuPace();
        TestHiryuState();
        TestHiryuRandom();
    }

    static readonly BossDef[] HiryuLevels = { BossDefs.Hiryu, BossDefs.HiryuHard, BossDefs.HiryuExHard };

    // 飛竜の討伐任務の局面（王将だけの編成。王将は (0, 4)）
    static BoardSnapshot RaidH(BossDef def = null, List<RaidPlacement> formation = null, uint seed = 1, string[] loadout = null)
    {
        BoardSnapshot s = Kassen(seed, loadout ?? new[] { "Shield", "Sword", "Meteor" }, new string[0]);
        BoardSimulator.SetupRaid(s, def ?? BossDefs.Hiryu, new RaidFormation { pieces = formation ?? KingOnly() });
        return s;
    }

    static string UKey(IEnumerable<MatchSquare> cells) => string.Join(" ", cells.Select(c => $"{c.x},{c.y}").OrderBy(v => v, StringComparer.Ordinal));

    static void PutBoss(BoardSnapshot s, int x, int y)
    {
        s.boss.x = x;
        s.boss.y = y;
    }

    static void TestHiryuDefs()
    {
        int[] hp = { 100, 200, 300 };
        float[] pace = { 5f, 3f, 1f }, breath = { 3f, 5f, 7f };
        for (int i = 0; i < 3; i++)
        {
            BossDef d = HiryuLevels[i];
            Check(d.Hp == hp[i] && d.CooldownSec == pace[i] && d.BreathSec == breath[i], $"飛竜 {i}: HP・攻撃間隔・炎の息の秒数");
            Check(d.W == 3 && d.H == 3 && d.Name == "飛竜" && d.Level == i && d.GroupId == "hiryu", $"飛竜 {i}: 3×3・難易度・元のボス");
            Check(BossDefs.ById(d.Id) == d && BossDefs.OfLevel(BossDefs.Hiryu, i) == d && BossDefs.OfLevel(d, 0) == BossDefs.Hiryu, $"飛竜 {i}: Id と難易度で引ける");
            Check(BossDefs.Validate(d).Count == 0 && d.Implemented, $"飛竜 {i}: 定義の検査に通る（{string.Join("／", BossDefs.Validate(d))}）");
            Check(d.Attacks.Select(a => a.Id).SequenceEqual(new[] { "hiryuDash", "hiryuBreath", "hiryuTail" }), $"飛竜 {i}: 攻撃 3 種");
            Check(BossDefs.LevelLines(d, i)[0].Contains(hp[i].ToString()), $"飛竜 {i}: 難易度の説明");
            BoardSnapshot s = RaidH(d);
            Check(s.boss.hp == hp[i] && s.boss.maxHp == hp[i] && s.boss.skyFrom == 3, $"飛竜 {i}: 対局の HP・空の始まる段");
        }
        Check(BossDefs.Hiryu.LevelCount == 3 && BossDefs.Hiryu.HasLevels && BossDefs.Kishi.HasLevels, "飛竜と棋士に難易度がある（ほかのボスは BossLevelTests.cs）");
        BossDef single = new BossDef { Id = "test", Name = "試験" };
        Check(!single.HasLevels && BossDefs.OfLevel(single, 2) == single, "難易度のないボスはそのまま");
        Check(BossDefs.Hiryu.NameWithLevel(1) == "飛竜　HARD" && single.NameWithLevel(1) == "試験", "難易度つきの名前");
        Check(RaidScores.LimitsOf("hiryu", 2).S > RaidScores.LimitsOf("hiryu", 0).S, "飛竜: ランクの区切りは難易度ごと");
        Check(RaidH(BossDefs.Hiryu).boss.IsSky(3, 0) && !RaidH(BossDefs.Hiryu).boss.IsSky(2, 0) && !Raid().boss.IsSky(8, 8), "空: 飛竜だけ、3 段目から先");
    }

    // 初期配置は王将 1 枚だけ（錬成駒は選べる）。ほかのボスは今までどおり駒を並べる
    static void TestHiryuKingOnlyStart()
    {
        foreach (BossDef d in HiryuLevels)
        {
            Check(d.KingOnlyStart && d.NoPlacement && !d.IsFortress, $"{d.Id}: 王将だけで始まる");
            Check(RaidRules.IsSoloKingFormation(new RaidFormation { pieces = RaidRules.AutoFormation(d) }), $"{d.Id}: おまかせ配置も王将 1 枚");
            // 駒を並べた編成を渡しても王将だけになり、錬成駒は 2 種まで残る。初期配置にあった歩も錬成駒に選べる
            RaidFormation old = new RaidFormation { pieces = RaidRules.AutoFormation(BossDefs.Akaoni), forgePicks = { PieceType.Pawn, PieceType.Bird, PieceType.Sniper } };
            RaidFormation f = RaidRules.KingStartFormation(old, d);
            Check(f.pieces.Count == 1 && f.pieces[0].type == PieceType.King && f.pieces[0].x == 0 && f.pieces[0].y == 4, $"{d.Id}: 王将 1 枚（5九）");
            Check(f.forgePicks.SequenceEqual(new[] { PieceType.Pawn, PieceType.Bird }) && RaidRules.IsValid(f, d), $"{d.Id}: 錬成駒は 2 種まで（{string.Join(" ", f.forgePicks)}）");
            Check(RaidRules.ForgeRecipes(f, d).Select(o => o.Type).SequenceEqual(f.forgePicks), $"{d.Id}: 錬成できるのは選んだ駒だけ");
            // 始めから錬成して置ける
            BoardSnapshot s = Kassen(1, new[] { "Shield", "Sword", "Meteor" }, new string[0]);
            BoardSimulator.SetupRaid(s, d, f);
            Check(s.pieces.Count(p => p.Owner == P1) == 1, $"{d.Id}: 自分の駒は王将だけで始まる");
            s.players[0].energy = 2;
            Check(BoardSimulator.Apply(s, Own(MatchAction.Forge(PieceType.Pawn), P1)) && Hand(s, P1, PieceType.Pawn) == 1, $"{d.Id}: 始めから錬成できる");
            Check(BoardSimulator.Apply(s, Own(MatchAction.Drop(PieceType.Pawn, new Vector2Int(2, 4)), P1)), $"{d.Id}: 錬成した駒を自陣に置ける");
        }
        Check(BossDefs.All.Where(b => b.GroupId != "hiryu").All(b => !b.KingOnlyStart) && RaidRules.AutoFormation(BossDefs.Akaoni).Count == 20, "ほかのボスの初期配置は変わらない");
    }

    static void TestHiryuSky()
    {
        // 移動：翼のない駒は味方の陣地の中だけ。走り駒は境で止まる。鳥・翼の王将は入れる
        BoardSnapshot s = RaidH();
        FreezeAi(s);
        SnapshotPiece rook = Put(s, PieceType.Rook, P1, 1, 0);
        SnapshotPiece pawn = Put(s, PieceType.Pawn, P1, 2, 1);
        SnapshotPiece bird = Put(s, PieceType.Bird, P1, 2, 8);
        SnapshotPiece king = KingOf(s);
        Check(BoardSimulator.CanMoveTo(s, rook, 2, 0) && !BoardSimulator.CanMoveTo(s, rook, 3, 0) && !BoardSimulator.CanMoveTo(s, rook, 5, 0), "空: 飛車は味方の陣地の端で止まる");
        Check(!BoardSimulator.CanMoveTo(s, pawn, 3, 1), "空: 歩は中立陣地へ進めない");
        List<MatchAction> legal = BoardSimulator.LegalActions(s, P1);
        Check(!legal.Any(a => a.type == MatchActionType.Move && a.from.x < 3 && a.to.x >= 3 && s.At(a.from.x, a.from.y) != bird), "空: 合法手に、翼のない駒が空へ入る手はない");
        Check(legal.Any(a => a.type == MatchActionType.Move && a.to.x >= 3 && s.At(a.from.x, a.from.y) == bird), "空: 鳥は空へ動ける");
        s.MovePiece(king, 2, 4);
        Check(!BoardSimulator.CanMoveTo(s, king, 3, 4), "空: 翼のない王将は入れない");
        king.wing = true;
        Check(BoardSimulator.CanMoveTo(s, king, 3, 4), "空: 翼を受けた王将は入れる");

        // 打つ：翼のない駒は味方の陣地だけ。鳥はどこでも
        s.players[0].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)] = 1;
        s.players[0].hand[BoardSnapshot.HandIndex(PieceType.Bird)] = 1;
        legal = BoardSimulator.LegalActions(s, P1);
        List<MatchAction> gold = legal.Where(a => a.type == MatchActionType.Drop && a.piece == PieceType.GoldGeneral).ToList();
        List<MatchAction> birds = legal.Where(a => a.type == MatchActionType.Drop && a.piece == PieceType.Bird).ToList();
        Check(gold.Count > 0 && gold.All(a => a.to.x < 3), $"空: 金は味方の陣地にだけ打てる（{gold.Count}）");
        Check(birds.Any(a => a.to.x >= 3 && a.to.x < 6), "空: 鳥は空にも打てる");
        Check(!BoardSimulator.Apply(s.Clone(), Own(MatchAction.Drop(PieceType.GoldGeneral, new Vector2Int(4, 0)), P1)), "空: 金を中立陣地に打つ手は弾く");

        // 巨人（3×3）は、空にはみ出すところには打てない
        BoardSnapshot g = RaidH();
        FreezeAi(g);
        g.players[0].hand[BoardSnapshot.HandIndex(PieceType.Giant)] = 1;
        Check(BoardSimulator.CanDropTo(g, P1, PieceType.Giant, 1, 1) && !BoardSimulator.CanDropTo(g, P1, PieceType.Giant, 2, 1), "空: 巨人は味方の陣地に収まるところにだけ打てる");

        // ワープはシミュレーターにないので、ここでは確かめない（本体の WarpEffect.CanWarpTo が PieceRules.IsBlockedFor を使う）

        // ほかのボスは今までどおり
        BoardSnapshot a2 = Raid();
        Check(BoardSimulator.CanMoveTo(a2, Put(a2, PieceType.Rook, P1, 1, 0), 5, 0), "空: 赤鬼王では中立陣地へ動ける");
    }

    static void TestHiryuDash()
    {
        using (FixedOn(BossDefs.Hiryu, "hiryuDash"))
        {
            // 行き先はばらばらで、いつも盤の中・今と違う場所。範囲は行き先の 3×3
            HashSet<string> seen = new HashSet<string>();
            for (uint seed = 1; seed <= 60; seed++)
            {
                BoardSnapshot s = RaidH(null, null, seed);
                BoardSimulator.Advance(s, 5 * Sec);
                BossAiState ai = s.boss.ai;
                Check(ai.phase == BossAiState.Telegraph && ai.hasNext && ai.cells.Count == 9 && ai.cells.All(c => c.x >= ai.next.x && c.x < ai.next.x + 3 && c.y >= ai.next.y && c.y < ai.next.y + 3), $"突進 {seed}: 予告は行き先の 3×3");
                Check(ai.next.x >= 0 && ai.next.x <= 6 && ai.next.y >= 0 && ai.next.y <= 6 && (ai.next.x != 6 || ai.next.y != 3), $"突進 {seed}: 盤の中の、今と違う場所");
                seen.Add($"{ai.next.x},{ai.next.y}");
            }
            Check(seen.Count > 20, $"突進: 行き先はランダム（60 回で {seen.Count} か所）");

            // 着いた 3×3 の駒に当たり、王将は被弾して外へ出る。途中の駒には当たらない
            BoardSnapshot d = RaidH();
            SnapshotPiece mid = Put(d, PieceType.Bird, P1, 4, 4);
            SnapshotPiece hit = Put(d, PieceType.GoldGeneral, P1, 1, 5);
            BoardSimulator.Advance(d, 5 * Sec);
            d.boss.ai.next = new MatchSquare(0, 3);
            d.boss.ai.cells = Enumerable.Range(0, 9).Select(i => new MatchSquare(i / 3, 3 + i % 3)).ToList();
            BoardSimulator.Advance(d, 3 * Sec);
            Check(d.boss.x == 0 && d.boss.y == 3, $"突進: 行き先へ移る（{d.boss.x}, {d.boss.y}）");
            Check(!d.Contains(hit) && d.Contains(mid), "突進: 行き先の駒は撃破・途中の駒には当たらない");
            SnapshotPiece king = KingOf(d);
            Check(d.raid.kingHits == 1 && !d.BossAt(king.x, king.y) && king.x < 3, $"突進: 王将は被弾して、味方の陣地の中へはじき出される（{king.x}, {king.y}）");
        }
    }

    static void TestHiryuBreath()
    {
        // 範囲：まっすぐ・斜め左右の 3 通り。(6, 3) から手前へ、横 3・盤の端まで
        Func<int, string> plan = slant => UKey(Enumerable.Range(1, 6).SelectMany(k => Enumerable.Range(0, 3).Select(i => new MatchSquare(6 - k, 3 + slant * k + i))).Where(c => c.y >= 0 && c.y < 9));
        Dictionary<string, int> n = new Dictionary<string, int> { [plan(0)] = 0, [plan(-1)] = 0, [plan(1)] = 0 };
        BoardSnapshot r = RaidH();
        for (int i = 0; i < 300; i++)
        {
            string key = UKey(Cells(r, BossAttacks.HiryuBreath));
            if (n.ContainsKey(key)) n[key]++;
            else Check(false, $"炎の息: 想定外の範囲 {key}");
        }
        Check(n.Values.All(v => v > 50), $"炎の息: 縦・斜め左・斜め右を選ぶ（{string.Join("・", n.Values)}）");
        PutBoss(r, 0, 3);
        s_MoveKing(r, 5, 4);
        Check(Cells(r, BossAttacks.HiryuBreath).All(c => c.x >= 3), "炎の息: 王将が奥にいれば奥へ吐く");

        for (int level = 0; level < 3; level++)
        {
            BossDef def = HiryuLevels[level];
            int sec = new[] { 3, 5, 7 }[level];
            using (FixedOn(def, "hiryuBreath"))
            {
                BoardSnapshot s = RaidH(def);
                int start = MatchPolicy.SecToTicks(def.CooldownSec) + 3 * Sec;
                BoardSimulator.Advance(s, start - 1);
                Check(s.boss.ai.phase == BossAiState.Telegraph, $"炎の息 {level}: 吐くまで予告");
                s.boss.ai.cells = Enumerable.Range(1, 6).SelectMany(k => Enumerable.Range(0, 3).Select(i => new MatchSquare(6 - k, 3 + i))).ToList();
                SnapshotPiece gold = Put(s, PieceType.GoldGeneral, P1, 1, 3);
                SnapshotPiece shield = Put(s, PieceType.SilverGeneral, P1, 1, 5);
                shield.shield = true;
                SnapshotPiece late = Put(s, PieceType.GoldGeneral, P1, 1, 2);
                SnapshotPiece king = KingOf(s);
                king.shield = true;
                List<BossEvent> ev = AdvanceEv(s, 1);
                Check(s.boss.ai.phase == BossAiState.Acting && ev.Any(e => e.Type == BossEventType.BreathStart && e.Sec == sec), $"炎の息 {level}: 吐き始め（{sec} 秒）");
                Check(!s.Contains(gold) && s.Contains(shield) && !shield.shield && !king.shield && s.raid.kingHits == 0, $"炎の息 {level}: 吐き始めに範囲の駒へ当たる・盾は割れる");
                BoardSimulator.Advance(s, Sec - 1);
                Check(s.Contains(shield) && s.raid.kingHits == 0, $"炎の息 {level}: 同じ駒には 1 秒たつまで当たらない");
                BoardSimulator.Advance(s, 1);
                Check(!s.Contains(shield) && s.raid.kingHits == 1, $"炎の息 {level}: 1 秒後にまた当たる");
                // 途中から入った駒にも当たる
                s_MoveKing(s, 0, 0);
                s.MovePiece(late, 1, 3);
                BoardSimulator.Advance(s, 1);
                Check(!s.Contains(late), $"炎の息 {level}: 途中で入った駒にも当たる");
                Check(!s.Cell(1, 3).IsBurning, $"炎の息 {level}: 吐いている間はまだ炎上していない");
                // 吐き終わり：吐いた秒数だけ炎上
                BoardSimulator.Advance(s, sec * Sec - Sec - 2);
                Check(s.boss.ai.phase == BossAiState.Acting, $"炎の息 {level}: {sec} 秒の直前まで吐く");
                ev = AdvanceEv(s, 1);
                BossEvent end = ev.FirstOrDefault(e => e.Type == BossEventType.BreathEnd);
                Check(end != null && end.Cells.Count == 18 && end.Sec == sec && s.boss.ai.phase == BossAiState.Cooldown, $"炎の息 {level}: {sec} 秒で吐き終わり、18 マスが炎上");
                Check(s.Cell(1, 3).IsBurning && s.Cell(5, 5).IsBurning && !s.Cell(1, 2).IsBurning, $"炎の息 {level}: 範囲だけが炎上");
                FreezeAi(s);
                BoardSimulator.Advance(s, sec * Sec - 1);
                Check(s.Cell(1, 3).IsBurning, $"炎の息 {level}: {sec} 秒の直前まで炎上");
                BoardSimulator.Advance(s, 1);
                Check(!s.Cell(1, 3).IsBurning, $"炎の息 {level}: {sec} 秒で消える");
            }
        }
    }

    static void s_MoveKing(BoardSnapshot s, int x, int y) => s.MovePiece(KingOf(s), x, y);

    static void TestHiryuTail()
    {
        BoardSnapshot s = RaidH();
        PutBoss(s, 3, 3);
        FaceP(s, 0, 1); // プレイヤー側
        Check(UKey(Cells(s, BossAttacks.HiryuTail)) == "2,3 2,4 2,5", "しっぽ: 正面に接する横 3 × 縦 1");
        // 範囲に駒がいなければ選ばない・いれば選ぶ
        bool Tail()
        {
            for (int i = 0; i < 100; i++) if (BossEngine<SnapshotPiece>.ChooseAttack(Host(s)) == "hiryuTail") return true;
            return false;
        }
        Check(!Tail(), "しっぽ: 届くところに駒がいなければ選ばない");
        SnapshotPiece gold = Put(s, PieceType.GoldGeneral, P1, 2, 3);
        SnapshotPiece outside = Put(s, PieceType.GoldGeneral, P1, 2, 2);
        Check(Tail(), "しっぽ: 届くところに駒がいれば選ぶ");
        using (FixedOn(BossDefs.Hiryu, "hiryuTail"))
        {
            BoardSimulator.Advance(s, 5 * Sec);
            Check(s.boss.ai.phase == BossAiState.Telegraph && s.boss.ai.cells.Count == 3 && s.Contains(gold), "しっぽ: 予告");
            BoardSimulator.Advance(s, 2 * Sec);
            Check(!s.Contains(gold) && s.Contains(outside) && s.boss.x == 3, "しっぽ: 2 秒後に薙ぎ払い、範囲の外には当たらない・動かない");
        }
        // 前の攻撃が炎の息なら、続けて炎の息は選ばない
        s.boss.ai.last = "hiryuBreath";
        bool again = false;
        for (int i = 0; i < 100; i++) if (BossEngine<SnapshotPiece>.ChooseAttack(Host(s)) == "hiryuBreath") again = true;
        Check(!again, "炎の息: 2 回続けない");
    }

    // 攻撃の間隔：前の行動が終わってから 5・3・1 秒で次の予告
    static void TestHiryuPace()
    {
        for (int level = 0; level < 3; level++)
        {
            BossDef def = HiryuLevels[level];
            int wait = new[] { 5, 3, 1 }[level] * Sec;
            using (FixedOn(def, "hiryuDash"))
            {
                BoardSnapshot s = RaidH(def);
                BoardSimulator.Advance(s, wait - 1);
                Check(s.boss.ai.phase == BossAiState.Cooldown, $"間隔 {level}: 始めの待ち");
                BoardSimulator.Advance(s, 1 + 3 * Sec);
                Check(s.boss.ai.phase == BossAiState.Cooldown && s.boss.ai.until == wait * 2 + 3 * Sec, $"間隔 {level}: 突進のあと {wait / Sec} 秒待つ（{s.boss.ai.until}）");
            }
        }
    }

    static void TestHiryuState()
    {
        // 予告・炎の息の途中で JSON にして読み込み、続きが同じ局面・同じハッシュになる
        using (FixedOn(BossDefs.HiryuHard, "hiryuBreath"))
        {
            foreach (int at in new[] { 4 * Sec, 7 * Sec, 9 * Sec, 12 * Sec })
            {
                BoardSnapshot a = RaidH(BossDefs.HiryuHard, RaidRules.AutoFormation(BossDefs.Akaoni), 3);
                BoardSimulator.Advance(a, at);
                BoardSnapshot b = BoardSnapshot.FromJson(a.ToJson());
                Check(b != null && b.Diff(a, true).Count == 0 && b.boss.skyFrom == 3 && b.boss.id == "hiryuHard", $"飛竜の往復: {at} tick で同じ（{(b == null ? "読めない" : string.Join(" / ", b.Diff(a, true).Take(3)))}）");
                BoardSimulator.Advance(a, 20 * Sec);
                BoardSimulator.Advance(b, 20 * Sec);
                Check(b.Diff(a, true).Count == 0, $"飛竜の往復: {at} tick から 20 秒進めても同じ（{string.Join(" / ", b.Diff(a, true).Take(3))}）");
            }
        }
        MatchSnapshot m = new MatchSnapshot { ruleset = "kassen", mode = "bossRaid", clock = new ClockSnapshot { active = true, tick = 230, time = 220 } };
        m.players.Add(new PlayerSnapshot { owner = 0 });
        m.players.Add(new PlayerSnapshot { owner = 1 });
        m.boss = BossState.Create(BossDefs.Hiryu);
        m.raid = new RaidState { active = true, nextPieceId = 2 };
        m.pieces.Add(new PieceSnapshot { id = 1, type = PieceType.King, owner = 0, x = 0, y = 4, serial = 1 });
        string h = MatchHash.Compute(m);
        m.boss.ai.breathHits.Add(new BreathHit { serial = 1, until = 240 });
        string h2 = MatchHash.Compute(m);
        Check(h != h2, "飛竜の MatchHash: 炎の息が当たった駒が違えば違う");
        MatchSnapshot back = MatchSnapshot.FromJson(m.ToJson());
        Check(back != null && MatchHash.Compute(back) == h2 && back.boss.ai.breathHits.Count == 1 && back.boss.skyFrom == 3, "飛竜の MatchSnapshot: JSON で往復してもハッシュが同じ");
    }

    // ランダムな操作で最後まで：翼のない駒が空にいない・ボスのマスに駒がいない
    static void TestHiryuRandom()
    {
        int over = 0;
        for (uint seed = 1; seed <= 6; seed++)
        {
            BossDef def = HiryuLevels[seed % 3];
            List<RaidPlacement> f = KingOnly();
            for (int y = 0; y < 9; y++) f.Add(new RaidPlacement(y % 3 == 0 ? PieceType.Bird : PieceType.GoldGeneral, 2, y));
            BoardSnapshot s = RaidH(def, f, seed);
            GameRng r = new GameRng(seed * 31 + 7);
            bool inCamp = true, clear = true;
            for (int i = 0; i < MatchPolicy.SecToTicks(120f) && !s.gameOver; i++)
            {
                if (r.Next() < 0.3)
                {
                    List<MatchAction> legal = BoardSimulator.LegalActions(s, P1);
                    if (legal.Count > 0)
                    {
                        MatchAction a = r.Pick(legal).Clone();
                        a.t = s.clockTick;
                        BoardSimulator.Apply(s, a);
                    }
                }
                BoardSimulator.Tick(s);
                foreach (SnapshotPiece p in s.pieces)
                {
                    // 翼の切れた王将は、空に残っていてもよい（ほかの駒は翼が切れない）
                    if (p.x >= 3 && !p.HasWing && p.type != PieceType.King) inCamp = false;
                    if (s.BossAt(p.x, p.y)) clear = false;
                }
            }
            if (s.gameOver) over++;
            Invariants(s, $"ランダムな飛竜 {seed}");
            Check(inCamp, $"ランダムな飛竜 {seed}: 翼のない駒は味方の陣地から出ない");
            Check(clear, $"ランダムな飛竜 {seed}: ボスのマスに駒はいない");
        }
        Log($"hiryu random: 6 局のうち {over} 局が終局");
    }
}

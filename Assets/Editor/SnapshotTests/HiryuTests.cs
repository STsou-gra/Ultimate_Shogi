// 討伐任務のボス「飛竜」のテスト：難易度ごとの定義・空（翼のない駒は味方の陣地だけ）・突進・炎の息・しっぽ・空の隕石と気絶・往復とハッシュ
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
        TestHiryuSkyMeteor();
        TestHiryuStun();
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
            // 行き先はばらばらで、いつも盤の中・今と違う場所。範囲は、今の場所から行き先までに体が通るマス
            HashSet<string> seen = new HashSet<string>();
            for (uint seed = 1; seed <= 60; seed++)
            {
                BoardSnapshot s = RaidH(null, null, seed);
                BoardSimulator.Advance(s, 5 * Sec);
                BossAiState ai = s.boss.ai;
                Check(ai.phase == BossAiState.Telegraph && ai.hasNext && UKey(ai.cells) == UKey(BossEngine<SnapshotPiece>.DashCells(s.boss, ai.next.x, ai.next.y)), $"突進 {seed}: 予告は行き先までの軌跡");
                Check(BossEngine<SnapshotPiece>.BossCells(s.boss, ai.next.x, ai.next.y).All(c => ai.cells.Contains(c)), $"突進 {seed}: 予告に行き先の 3×3 が全部入る");
                Check(ai.next.x >= 0 && ai.next.x <= 6 && ai.next.y >= 0 && ai.next.y <= 6 && (ai.next.x != 6 || ai.next.y != 3), $"突進 {seed}: 盤の中の、今と違う場所");
                seen.Add($"{ai.next.x},{ai.next.y}");
            }
            Check(seen.Count > 20, $"突進: 行き先はランダム（60 回で {seen.Count} か所）");

            // 軌跡：まっすぐ・斜め・その間の向き。今いるマスは行き先と重なるところだけ。左右で対称
            BossState b = RaidH().boss; // (6, 3)
            string Path(int x, int y) => UKey(BossEngine<SnapshotPiece>.DashCells(b, x, y));
            string Rows(params (int x, int y0, int y1)[] rows) => UKey(rows.SelectMany(r => Enumerable.Range(r.y0, r.y1 - r.y0 + 1).Select(y => new MatchSquare(r.x, y))));
            Check(Path(0, 3) == Rows((5, 3, 5), (4, 3, 5), (3, 3, 5), (2, 3, 5), (1, 3, 5), (0, 3, 5)), "突進の軌跡: まっすぐ手前は 3 × 6");
            Check(Path(5, 3) == Rows((7, 3, 5), (6, 3, 5), (5, 3, 5)), "突進の軌跡: 1 マスなら行き先の 3×3");
            Check(Path(3, 0) == Rows((7, 2, 2), (6, 1, 2), (5, 0, 4), (4, 0, 3), (3, 0, 2)), $"突進の軌跡: 斜め（{Path(3, 0)}）");
            Check(Path(0, 0) == Rows((7, 2, 2), (6, 2, 2), (5, 1, 4), (4, 1, 4), (3, 0, 3), (2, 0, 3), (1, 0, 2), (0, 0, 2)), $"突進の軌跡: 斜めとまっすぐの間（{Path(0, 0)}）");
            for (int x = 0; x <= 6; x++) for (int y = 0; y <= 6; y++)
            {
                if (x == 6 && y == 3) continue;
                List<MatchSquare> path = BossEngine<SnapshotPiece>.DashCells(b, x, y);
                Check(path.Distinct().Count() == path.Count && path.All(c => BoardCells.InBounds(c.x, c.y)), $"突進の軌跡 ({x},{y}): 盤の中・重なりなし");
                Check(UKey(path.Select(c => new MatchSquare(c.x, 8 - c.y))) == Path(x, 6 - y), $"突進の軌跡 ({x},{y}): 左右対称");
            }

            // 行き先と通り道の駒に当たり、行き先の王将は被弾して外へ出る。軌跡の外の駒には当たらない
            BoardSnapshot Dash(bool old, Action<BoardSnapshot> put)
            {
                BoardSnapshot n = RaidH();
                n.dashHitsLandingOnly = old;
                put(n);
                BoardSimulator.Advance(n, 5 * Sec);
                n.boss.ai.next = new MatchSquare(0, 3);
                n.boss.ai.cells = old ? BossEngine<SnapshotPiece>.BossCells(n.boss, 0, 3) : BossEngine<SnapshotPiece>.DashCells(n.boss, 0, 3);
                BoardSimulator.Advance(n, 3 * Sec);
                return n;
            }
            SnapshotPiece mid = null, hit = null, side = null, guard = null, giant = null;
            BoardSnapshot d = Dash(false, n =>
            {
                mid = Put(n, PieceType.Bird, P1, 4, 4);
                hit = Put(n, PieceType.GoldGeneral, P1, 1, 5);
                side = Put(n, PieceType.Bird, P1, 4, 6);
                guard = Put(n, PieceType.Bird, P1, 5, 3);
                guard.shield = true;
                PutWall(n, 4, 5, P1);
            });
            Check(d.boss.x == 0 && d.boss.y == 3, $"突進: 行き先へ移る（{d.boss.x}, {d.boss.y}）");
            Check(!d.Contains(hit) && !d.Contains(mid) && d.Contains(side), "突進: 行き先と通り道の駒は撃破・軌跡の外の駒には当たらない");
            Check(d.Contains(guard) && !guard.shield && guard.x == 5 && guard.y == 2, $"突進: 通り道の盾の駒は、盾が割れて横（いた側）へはじき飛ばされる（{guard.x}, {guard.y}）");
            Check(WallHpAt(d, 4, 5) == 4, "突進: 通り道の壁にも 1 回当たる");
            SnapshotPiece king = KingOf(d);
            Check(d.raid.kingHits == 1 && !d.BossAt(king.x, king.y) && king.x < 3, $"突進: 王将は被弾して、味方の陣地の中へはじき出される（{king.x}, {king.y}）");

            // 通り道と行き先にまたがる巨人にも 1 回だけ当たる
            d = Dash(false, n =>
            {
                s_MoveKing(n, 0, 0);
                giant = Put(n, PieceType.Giant, P1, 3, 4);
                giant.hp = GiantRules.MaxHp;
            });
            Check(d.Contains(giant) && giant.hp == GiantRules.MaxHp - 1, $"突進: またがる巨人に当たるのは 1 回（{giant.hp}）");
            // 通り道だけにいた巨人：翼がないので、味方の陣地の空いたところへ
            d = Dash(false, n =>
            {
                s_MoveKing(n, 0, 0);
                giant = Put(n, PieceType.Giant, P1, 4, 4);
                giant.hp = GiantRules.MaxHp;
            });
            Check(d.Contains(giant) && giant.hp == GiantRules.MaxHp - 1 && giant.x == 1 && giant.y == 7, $"突進: 通り道の巨人も範囲の外へはじき飛ばされる（{giant.x}, {giant.y}）");
            // 横が塞がっていれば、範囲の外のいちばん近い空きマスへ（飛び立ったあとのマスも空き）
            d = Dash(false, n =>
            {
                guard = Put(n, PieceType.Bird, P1, 4, 3);
                guard.shield = true;
                Put(n, PieceType.Bird, P1, 4, 2);
                n.Cell(5, 2).state = CellState.Broken;
                n.Cell(3, 2).state = CellState.Broken;
            });
            Check(d.Contains(guard) && Math.Max(Math.Abs(guard.x - 4), Math.Abs(guard.y - 3)) == 2 && (guard.y < 3 || guard.y > 5 || guard.x > 5) && d.Cell(guard.x, guard.y).state == CellState.Normal, $"突進: 横が塞がっていれば近くの空きマスへ（{guard.x}, {guard.y}）");
            // どの向きの突進でも、通り道で生き残った駒は範囲の外に出て、ほかの駒・ボスと重ならない
            for (uint seed = 1; seed <= 60; seed++)
            {
                BoardSnapshot n = RaidH(null, null, seed);
                BoardSimulator.Advance(n, 5 * Sec);
                List<MatchSquare> path = n.boss.ai.cells;
                List<SnapshotPiece> birds = new List<SnapshotPiece>();
                for (int i = 0; i < path.Count; i += 4)
                {
                    if (n.BossAt(path[i].x, path[i].y) || n.At(path[i].x, path[i].y) != null) continue;
                    SnapshotPiece bird = Put(n, PieceType.Bird, P1, path[i].x, path[i].y);
                    bird.shield = true;
                    birds.Add(bird);
                }
                MatchSquare next = n.boss.ai.next;
                List<MatchSquare> under = BossEngine<SnapshotPiece>.BossCells(n.boss, next.x, next.y);
                List<SnapshotPiece> onPath = birds.Where(q => !under.Contains(new MatchSquare(q.x, q.y))).ToList();
                BoardSimulator.Advance(n, 3 * Sec);
                Check(birds.All(q => n.Contains(q) && !q.shield && n.At(q.x, q.y) == q && !n.BossAt(q.x, q.y)), $"突進 {seed}: 盾の駒は生き残り、重ならない");
                Check(onPath.All(q => !path.Contains(new MatchSquare(q.x, q.y))), $"突進 {seed}: 通り道の駒は範囲の外へ出る");
            }

            // 通り道の王将は被弾して、横へはじき飛ばされる（中央の線にいたので、どちらの側へも同じ近さ）
            d = Dash(false, n =>
            {
                KingOf(n).wing = true;
                s_MoveKing(n, 4, 4);
            });
            king = KingOf(d);
            Check(d.raid.kingHits == 1 && king.x == 4 && (king.y == 2 || king.y == 6), $"突進: 通り道の王将も被弾して、横へはじき飛ばされる（{d.raid.kingHits}・{king.x}, {king.y}）");

            // 版 8 までの棋譜：範囲は行き先の 3×3 だけで、通り道には当たらない
            d = Dash(true, n => mid = Put(n, PieceType.Bird, P1, 4, 4));
            Check(d.Contains(mid) && d.boss.x == 0 && d.raid.kingHits == 1, "突進（版 8）: 通り道の駒には当たらない");
            for (uint seed = 1; seed <= 10; seed++)
            {
                BoardSnapshot o = RaidH(null, null, seed), w = RaidH(null, null, seed);
                o.dashHitsLandingOnly = true;
                BoardSimulator.Advance(o, 5 * Sec);
                BoardSimulator.Advance(w, 5 * Sec);
                Check(UKey(o.boss.ai.cells) == UKey(BossEngine<SnapshotPiece>.BossCells(o.boss, o.boss.ai.next.x, o.boss.ai.next.y)), $"突進（版 8）{seed}: 予告は行き先の 3×3");
                Check(o.boss.ai.next.x == w.boss.ai.next.x && o.boss.ai.next.y == w.boss.ai.next.y && o.rngState == w.rngState, $"突進（版 8）{seed}: 行き先と乱数は変わらない");
            }
        }
    }

    static void TestHiryuBreath()
    {
        // 範囲：まっすぐ・斜め左右の 3 通り。(6, 3) から手前へ、横 3・盤の端まで
        Func<int, string> plan = slant => UKey(Enumerable.Range(1, 6).SelectMany(k => Enumerable.Range(0, 3).Select(i => new MatchSquare(6 - k, 3 + slant * k + i))).Where(c => c.y >= 0 && c.y < 9));
        Dictionary<string, int> n = new Dictionary<string, int> { [plan(0)] = 0, [plan(-1)] = 0, [plan(1)] = 0 };
        BoardSnapshot r = RaidH();
        foreach (bool old in new[] { true, false })
        {
            r.oldBossAim = old;
            foreach (string key in n.Keys.ToList()) n[key] = 0;
            for (int i = 0; i < 300; i++)
            {
                string key = UKey(Cells(r, BossAttacks.HiryuBreath));
                if (n.ContainsKey(key)) n[key]++;
                else Check(false, $"炎の息: 想定外の範囲 {key}");
            }
            if (old) Check(n.Values.All(v => v > 50), $"炎の息（版 11）: 縦・斜め左・斜め右を同じくらい選ぶ（{string.Join("・", n.Values)}）");
            else Check(n[plan(0)] > 180 && n.Values.All(v => v > 10), $"炎の息: 正面の王将を狙いやすく、斜めもときどき選ぶ（{string.Join("・", n.Values)}）");
        }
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
                int start = MatchPolicy.SecToTicks(def.CooldownSec) + (3 - level) * Sec; // 予告 3・2・1 秒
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
                Check(end != null && end.Cells.Count == 9 && end.Sec == sec && s.boss.ai.phase == BossAiState.Cooldown, $"炎の息 {level}: {sec} 秒で吐き終わり、地上の 9 マスが炎上");
                Check(BurningKey(s) == "0,3 0,4 0,5 1,3 1,4 1,5 2,3 2,4 2,5", $"炎の息 {level}: 範囲の地上のマスだけが炎上（{BurningKey(s)}）");
                FreezeAi(s);
                BoardSimulator.Advance(s, sec * Sec - 1);
                Check(s.Cell(1, 3).IsBurning, $"炎の息 {level}: {sec} 秒の直前まで炎上");
                BoardSimulator.Advance(s, 1);
                Check(!s.Cell(1, 3).IsBurning, $"炎の息 {level}: {sec} 秒で消える");
            }
        }
    }

    static string BurningKey(BoardSnapshot s)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++) if (s.Cell(x, y).IsBurning) res.Add(new MatchSquare(x, y));
        return UKey(res);
    }

    // 隕石：範囲に地上のマスがあれば激突（炎上は地上だけ）・すべて空なら落ちていき、飛竜にだけ 2 倍のダメージと気絶
    static void TestHiryuSkyMeteor()
    {
        int fall = MatchPolicy.SecToTicks(K.Durations.MeteorImpactSec), ignite = MatchPolicy.SecToTicks(K.Durations.MeteorIgniteSec);
        foreach (bool wait in new[] { true, false })
        {
            string t = wait ? "着弾を待つ" : "すぐ当たる";
            // (cx, cy) へ撃って着弾まで進める。飛竜は (bx, 3)。
            SnapshotPiece bird = null;
            BoardSnapshot Shoot(int cx, int cy, int bx, Action<BoardSnapshot> put = null)
            {
                BoardSnapshot s = RaidH();
                FreezeAi(s);
                s.players[0].energy = 100;
                PutBoss(s, bx, 3);
                s.meteorImpactTicks = wait ? fall : 0;
                s.meteorIgniteTicks = wait ? ignite : 0;
                put?.Invoke(s);
                int hp = s.boss.hp;
                Check(BoardSimulator.Apply(s, Own(Mg("Meteor", (cx, cy)), P1)), $"隕石 {t}: ({cx}, {cy}) へ撃てる");
                if (!wait) return s;
                Check(s.boss.hp == hp && s.boss.ai.phase != BossAiState.Stunned, $"隕石 {t}: 落ちてくる間は当たらない");
                BoardSimulator.Advance(s, fall);
                return s;
            }
            void Around(BoardSnapshot s, int cx, int cy)
            {
                bird = Put(s, PieceType.Bird, P1, cx - 1, cy - 1);
                PutWall(s, cx - 1, cy + 1, P1);
            }

            // すべて空（段 4〜6）：飛竜は段 6 で重なる
            BoardSnapshot d = Shoot(5, 4, 6, s => Around(s, 5, 4));
            Check(d.boss.hp == 90, $"空の隕石 {t}: ダメージは 2 倍の 10（{d.boss.hp}）");
            Check(d.boss.ai.phase == BossAiState.Stunned && d.boss.ai.until == d.clockTime + 5 * Sec, $"空の隕石 {t}: 飛竜が 5 秒間気絶する");
            Check(d.Contains(bird) && WallHpAt(d, 4, 5) == MatchConfig.WallHp, $"空の隕石 {t}: 激突しないので、範囲の駒は消えず壁も減らない");
            BoardSimulator.Advance(d, 2 * Sec);
            Check(BurningKey(d) == "", $"空の隕石 {t}: 炎上しない（{BurningKey(d)}）");
            // 飛竜に重ならなければ何も起こらない
            d = Shoot(4, 1, 6);
            Check(d.boss.hp == 100 && d.boss.ai.phase == BossAiState.Cooldown, $"空の隕石 {t}: 外れたら何も起こらない");
            // とどめなら気絶しない
            d = Shoot(5, 4, 6, s => s.boss.hp = 10);
            Check(d.boss.hp == 0 && d.boss.ai.phase != BossAiState.Stunned && d.gameOver && d.winner == (int)P1, $"空の隕石 {t}: とどめ");

            // 地上のマスが混ざる（段 2〜4）：今までどおり激突し、炎上するのは地上（段 2）だけ
            d = Shoot(3, 4, 4, s => bird = Put(s, PieceType.Bird, P1, 3, 3));
            Check(d.boss.hp == 95 && d.boss.ai.phase == BossAiState.Cooldown, $"境の隕石 {t}: ダメージは 5・気絶しない（{d.boss.hp}）");
            Check(!d.Contains(bird), $"境の隕石 {t}: 空の上の駒も消える");
            BoardSimulator.Advance(d, ignite - fall);
            Check(BurningKey(d) == "2,3 2,4 2,5", $"境の隕石 {t}: 地上のマスだけが炎上（{BurningKey(d)}）");
            // 範囲の地上のマスがすべて壊れていれば、空と同じく落ちていく。1 マスでも残っていれば激突
            d = Shoot(3, 4, 4, s => { for (int y = 3; y <= 5; y++) s.Cell(2, y).state = CellState.Broken; });
            Check(d.boss.hp == 90 && d.boss.ai.phase == BossAiState.Stunned, $"境の隕石 {t}: 地上が全部壊れていれば激突しない");
            d = Shoot(3, 4, 4, s => { for (int y = 3; y <= 4; y++) s.Cell(2, y).state = CellState.Broken; });
            BoardSimulator.Advance(d, ignite - fall);
            Check(d.boss.hp == 95 && BurningKey(d) == "2,5", $"境の隕石 {t}: 地上が 1 マス残っていれば激突して、そのマスだけ炎上（{BurningKey(d)}）");

            // 版 9 までの棋譜：空も地上と同じ
            d = Shoot(5, 4, 6, s => { s.skyActsAsGround = true; Around(s, 5, 4); });
            BoardSimulator.Advance(d, ignite - fall);
            Check(d.boss.hp == 95 && d.boss.ai.phase == BossAiState.Cooldown && !d.Contains(bird) && d.Cell(5, 4).IsBurning, $"空の隕石（版 9）{t}: 激突して炎上する");
        }

        // 対局の側の盤（BoardCells）も同じ判定・空は炎上しない
        BoardSnapshot v = RaidH();
        BoardCells cells = new BoardCells { SkyFrom = v.boss.skyFrom };
        foreach ((int x, int y) in new[] { (2, 0), (2, 1), (4, 4) })
        {
            v.Cell(x, y).state = CellState.Broken;
            cells.Break(x, y);
        }
        int sky = 0;
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++)
        {
            List<MatchSquare> area = new List<MatchSquare>();
            for (int i = x - 1; i <= x + 1; i++) for (int j = y - 1; j <= y + 1; j++) if (BoardCells.InBounds(i, j)) area.Add(new MatchSquare(i, j));
            bool a = v.FallsIntoSky(area), b = cells.FallsIntoSky(area.Select(c => new Vector2Int(c.x, c.y)));
            Check(a == b && a == (x >= 4 || (x == 3 && y == 0)), $"空へ落ちるか ({x}, {y}): {a}・{b}");
            if (a) sky++;
            bool ground = x < 3 && !cells.IsBroken(x, y);
            Check(!cells.ScheduleBurning(x, y, 5, 9) == !ground && cells.SetBurningUntil(x, y, 9) == ground && cells.At(x, y).IsBurning == ground, $"炎上するのは地上だけ ({x}, {y})");
        }
        Check(sky == 46, $"空へ落ちる中心は 46 マス（{sky}）");
        cells.SkyActsAsGround = true;
        Check(cells.SetBurningUntil(5, 5, 9) && !cells.FallsIntoSky(new[] { new Vector2Int(5, 5) }), "版 9 までの決まりなら空も炎上する");
        Check(!new BoardCells().FallsIntoSky(new[] { new Vector2Int(5, 5) }), "空のない盤の隕石は、いつも激突する");
    }

    // 気絶：今の予告・行動を取り消し、5 秒たったら行動ペースから数え直す
    static void TestHiryuStun()
    {
        foreach (string attack in new[] { "hiryuDash", "hiryuBreath" })
        {
            using (FixedOn(BossDefs.Hiryu, attack))
            {
                BoardSnapshot s = RaidH();
                BoardSimulator.Advance(s, 6 * Sec);
                Check(s.boss.ai.phase == BossAiState.Telegraph, $"気絶 {attack}: 予告の途中");
                s.bossEvents = new List<BossEvent>();
                SkyfallHit(s);
                BossAiState ai = s.boss.ai;
                Check(ai.phase == BossAiState.Stunned && ai.attack == "" && !ai.hasNext && !ai.hasCells && ai.cells.Count == 0, $"気絶 {attack}: 予告を取り消す");
                BossEvent e = s.bossEvents.FirstOrDefault(v => v.Type == BossEventType.Stunned);
                Check(e != null && e.Sec == 5f && e.At.x == 7 && e.At.y == 4 && s.bossEvents.Any(v => v.Type == BossEventType.TelegraphEnd), $"気絶 {attack}: 通知");
                BoardSnapshot copy = BoardSnapshot.FromJson(s.ToJson());
                BoardSimulator.Advance(s, 5 * Sec - 1);
                Check(s.boss.ai.phase == BossAiState.Stunned && s.boss.x == 6 && s.boss.y == 3 && s.raid.kingHits == 0, $"気絶 {attack}: 5 秒の直前まで何もしない");
                BoardSimulator.Advance(s, 1);
                Check(s.boss.ai.phase == BossAiState.Cooldown && s.boss.ai.until == s.clockTime + 5 * Sec, $"気絶 {attack}: 5 秒で起きて、行動ペースから数え直す");
                BoardSimulator.Advance(copy, 5 * Sec);
                Check(copy.Diff(s, true).Count == 0, $"気絶 {attack}: 途中で JSON にしても同じ（{string.Join(" / ", copy.Diff(s, true).Take(3))}）");
                BoardSimulator.Advance(s, 5 * Sec);
                Check(s.boss.ai.phase == BossAiState.Telegraph, $"気絶 {attack}: そのあとは、いつもどおり攻撃する");
            }
        }
        using (FixedOn(BossDefs.Hiryu, "hiryuBreath"))
        {
            // 吐いている途中：止まって、範囲は炎上しない
            BoardSnapshot s = RaidH();
            BoardSimulator.Advance(s, 9 * Sec);
            Check(s.boss.ai.phase == BossAiState.Acting, "気絶: 炎の息の途中");
            SkyfallHit(s);
            Check(s.boss.ai.phase == BossAiState.Stunned && s.boss.ai.last == "hiryuBreath" && s.boss.ai.breathHits.Count == 0, "気絶: 炎の息が止まる");
            int hits = s.raid.kingHits;
            BoardSimulator.Advance(s, 3 * Sec);
            Check(BurningKey(s) == "" && s.raid.kingHits == hits, "気絶: 止まった炎の息は、当たらず炎上もしない");
            SkyfallHit(s);
            Check(s.boss.ai.until == s.clockTime + 5 * Sec, "気絶: 気絶の間にまた当たれば、そこから 5 秒");
        }
        Check(RaidRules.BossDamage(BossDefs.Hiryu, BossHit.OfMeteor(true)) == 10 && RaidRules.BossDamage(BossDefs.Hiryu, BossHit.OfMeteor(false)) == 5, "隕石のダメージ：10・5");
    }

    // 空を落ちてきた隕石を、今すぐ飛竜に当てる
    static void SkyfallHit(BoardSnapshot s) => BossEngine<SnapshotPiece>.Damage(Host(s), BossHit.OfMeteor(true), new MatchSquare(s.boss.x, s.boss.y));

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
            int wait = new[] { 5, 3, 1 }[level] * Sec, tele = (3 - level) * Sec; // 予告 3・2・1 秒
            using (FixedOn(def, "hiryuDash"))
            {
                BoardSnapshot s = RaidH(def);
                BoardSimulator.Advance(s, wait - 1);
                Check(s.boss.ai.phase == BossAiState.Cooldown, $"間隔 {level}: 始めの待ち");
                BoardSimulator.Advance(s, 1 + tele);
                Check(s.boss.ai.phase == BossAiState.Cooldown && s.boss.ai.until == wait * 2 + tele, $"間隔 {level}: 突進のあと {wait / Sec} 秒待つ（{s.boss.ai.until}）");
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
            bool inCamp = true, clear = true, unburnt = true;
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
                for (int c = 0; c < 81; c++) if (s.Cell(c / 9, c % 9).IsBurning && c / 9 >= 3) unburnt = false;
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
            Check(unburnt, $"ランダムな飛竜 {seed}: 空は炎上しない");
        }
        Log($"hiryu random: 6 局のうち {over} 局が終局");
    }
}

// 討伐任務のボスの難易度（NORMAL・HARD・EX-HARD）のテスト：赤鬼王・大将軍・要塞の難易度ごとの定義と、攻撃の速さ・名前・往復とハッシュ
//（飛竜は HiryuTests.cs、棋士は KishiTests.cs）
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static readonly BossDef[][] LevelBosses =
    {
        new[] { BossDefs.Akaoni, BossDefs.AkaoniHard, BossDefs.AkaoniExHard },
        new[] { BossDefs.Daishogun, BossDefs.DaishogunHard, BossDefs.DaishogunExHard },
        new[] { BossDefs.Yousai, BossDefs.YousaiHard, BossDefs.YousaiExHard },
    };

    static void TestBossLevels()
    {
        TestBossLevelDefs();
        TestBossLevelNames();
        TestBossLevelTelegraph();
        TestBossLevelSeconds();
        TestBossLevelBow();
        TestOldTelegraph();
        TestBossLevelState();
        TestBossLevelRandom();
    }

    // 難易度 def の討伐任務の局面（おまかせ配置）
    static BoardSnapshot RaidL(BossDef def, uint seed = 1)
    {
        BoardSnapshot s = Kassen(seed, new[] { "Shield", "Sword", "Meteor" }, new string[0]);
        BoardSimulator.SetupRaid(s, def, new RaidFormation { pieces = RaidRules.AutoFormation(def) });
        return s;
    }

    static void TestBossLevelDefs()
    {
        string[] ids = { "akaoni", "daishogun", "yousai" };
        for (int b = 0; b < LevelBosses.Length; b++)
        {
            BossDef normal = LevelBosses[b][0];
            Check(normal.Id == ids[b] && string.IsNullOrEmpty(normal.BaseId) && normal.TelegraphRate == 1f, $"{ids[b]}: NORMAL の Id と速さは今までのまま（棋譜のハッシュに入る）");
            for (int i = 0; i < 3; i++)
            {
                BossDef d = LevelBosses[b][i];
                Check(d.Level == i && d.GroupId == ids[b] && d.LevelCount == 3 && d.HasLevels && d.Implemented, $"{d.Id}: 難易度・元のボス");
                Check(BossDefs.ById(d.Id) == d && BossDefs.OfLevel(normal, i) == d && BossDefs.OfLevel(d, 0) == normal, $"{d.Id}: Id と難易度で引ける");
                Check(BossDefs.Validate(d).Count == 0, $"{d.Id}: 定義の検査に通る（{string.Join("／", BossDefs.Validate(d))}）");
                // 難易度で変わるのは名前・見た目・HP・速さだけ（天空要塞と月面要塞は、階層の中身とボスの攻撃も違う：SkyFortressTests・MoonFortressTests。攻撃の種類・大きさ・勝ちの条件は同じ。HP は、Boss 系の組では赤鬼王の HP を一時的に変えているので TestRaidBalance で確かめる）
                Check(d.W == normal.W && d.H == normal.H && d.KingMaxHits == normal.KingMaxHits && d.CostLimit == normal.CostLimit, $"{d.Id}: 大きさ・コスト");
                if (!d.IsSkyFort) Check(d.Attacks.Where(a => !BossAttacks.ById(a.Id).IsMoon).Select(a => a.Id).SequenceEqual(normal.Attacks.Select(a => a.Id)) && (d.IsMoon || d.Attacks.Length == normal.Attacks.Length), $"{d.Id}: 攻撃の種類");
                Check(d.IsFortress == normal.IsFortress && d.MinionsOutliveBoss == normal.MinionsOutliveBoss, $"{d.Id}: 形式・勝ちの条件");
                Check(BossDefs.LevelLines(normal, i).Any(), $"{d.Id}: 難易度の説明");
                if (i == 0) continue;
                BossDef easier = LevelBosses[b][i - 1];
                if (!d.IsSkyFort && !easier.IsSkyFort) Check(d.TelegraphRate < easier.TelegraphRate && d.CooldownSec <= easier.CooldownSec, $"{d.Id}: 難しいほど攻撃が速い");
                Check(d.Color != easier.Color, $"{d.Id}: 色が違う");
                // 照準が固まってから着弾するまでの時間は残る（短くした予告が 0 秒や、照準の固定より短くならない）
                foreach (BossAttackEntry e in d.Attacks)
                {
                    BossAttackDef atk = BossAttacks.ById(e.Id);
                    if (atk.TelegraphSec <= 0f) continue; // 予告のない行動（守りの構え・月光障壁）
                    Check(d.TelegraphOf(atk) > 0.3f, $"{d.Id} {atk.Id}: 予告が短すぎない（{d.TelegraphOf(atk):0.00} 秒）");
                }
            }
        }
        // ボス選択のカード（All）には元のボスだけが並ぶ
        Check(BossDefs.All.All(d => string.IsNullOrEmpty(d.BaseId)) && BossDefs.All.Select(d => d.GroupId).Distinct().Count() == BossDefs.All.Count(), "ボス選択には難易度違いを別に並べない");
        // 稲妻のオーラ：黒鬼王は白・EX-HARD の大将軍は紫
        Check(LevelBosses.All(l => l[0].AuraColor == 0 && l[1].AuraColor == 0), "オーラは EX-HARD だけ");
        Check(BossDefs.AkaoniExHard.AuraColor == 0xffffff && BossDefs.DaishogunExHard.AuraColor != 0 && BossDefs.DaishogunExHard.AuraColor != 0xffffff, "黒鬼王・黒の大将軍のオーラ");
        // 要塞の舞台の色は天空要塞・月面要塞だけ
        Check(BossDefs.Yousai.StageColor == 0 && BossDefs.YousaiHard.StageColor != 0 && BossDefs.YousaiExHard.StageColor != 0, "要塞の舞台の色");
    }

    static void TestBossLevelNames()
    {
        Check(LevelBosses[0].Select(d => d.Name).SequenceEqual(new[] { "赤鬼王", "黄鬼王", "黒鬼王" }), "赤鬼王の難易度ごとの名前");
        Check(LevelBosses[1].All(d => d.Name == "大将軍"), "大将軍はどの難易度も同じ名前");
        Check(LevelBosses[2].Select(d => d.Name).SequenceEqual(new[] { "要塞", "天空要塞", "月面要塞" }), "要塞の難易度ごとの名前");
        Check(LevelBosses[2].Select(d => d.PieceName).SequenceEqual(new[] { "大魔王", "天空王", "月王" }), "要塞の最上階のボスの名前");
        Check(BossDefs.Akaoni.NameWithLevel(1) == "黄鬼王　HARD" && BossDefs.AkaoniExHard.NameWithLevel(2) == "黒鬼王　EX-HARD" && BossDefs.Akaoni.NameWithLevel(0) == "赤鬼王　NORMAL", "難易度つきの名前は難易度ごとの名前");
        Check(BossDefs.LevelNames(BossDefs.Akaoni) == "赤鬼王・黄鬼王・黒鬼王" && BossDefs.LevelNames(BossDefs.Daishogun) == "大将軍", "名前の一覧（同じ名前は 1 つ）");
        Check(BossDefs.Akaoni.TextOf("小赤鬼号令") == "小赤鬼号令" && BossDefs.AkaoniHard.TextOf("小赤鬼号令") == "小黄鬼号令" && BossDefs.AkaoniExHard.TextOf("小赤鬼号令") == "小黒鬼号令", "手下の呼び名");
        for (int floor = 1; floor <= FortressRules.BossFloor; floor++)
        {
            string title = FortressRules.FloorTitle(floor, BossDefs.YousaiHard);
            Check(!title.Contains("大魔王"), $"天空要塞の第 {floor} 階層の見出し「{title}」");
        }
        Check(FortressRules.FloorTitle(FortressRules.BossFloor, BossDefs.YousaiExHard).Contains("月王") && FortressRules.FloorTitle(FortressRules.BossFloor, BossDefs.Yousai).Contains("大魔王"), "最上階の見出しはボスの名前");
    }

    // 対局を進めて、予告の長さ（予告が始まってから着弾の処理まで）と、次の予告までの間隔が難易度のとおりか
    static void TestBossLevelTelegraph()
    {
        foreach (BossDef[] levels in LevelBosses.Take(2)) // 要塞のボスは第 5 階層まで出ないので、下で別に確かめる
        {
            foreach (BossDef def in levels)
            {
                BossAttackDef atk = BossAttacks.ById(def.Attacks[0].Id);
                using (FixedOn(def, atk.Id))
                {
                    BoardSnapshot s = RaidL(def);
                    CheckTelegraph(s, def, atk);
                }
            }
        }
        foreach (BossDef def in LevelBosses[2])
        {
            BossAttackDef atk = BossAttacks.ById(def.Attacks[0].Id);
            using (FixedOn(def, atk.Id))
            {
                BoardSnapshot s = def.IsSkyFort ? RaidSAt(FortressRules.BossFloor) : def.IsMoon ? RaidMAt(FortressRules.BossFloor) : RaidYAt(FortressRules.BossFloor, 1, def);
                Check(s.boss.active && s.boss.hp == def.Hp, $"{def.Id}: 最上階にボスが出る");
                CheckTelegraph(s, def, atk);
            }
        }
    }

    static void CheckTelegraph(BoardSnapshot s, BossDef def, BossAttackDef atk)
    {
        int limit = MatchPolicy.SecToTicks(40f), started = -1;
        for (int i = 0; i < limit && !s.gameOver; i++)
        {
            BoardSimulator.Tick(s);
            if (started < 0 && s.boss.ai.phase == BossAiState.Telegraph) started = s.clockTick;
            else if (started >= 0 && s.boss.ai.phase != BossAiState.Telegraph)
            {
                int took = s.clockTick - started, want = MatchPolicy.SecToTicks(atk.TelegraphSec * def.TelegraphRate);
                Check(Math.Abs(took - want) <= 1, $"{def.Id} {atk.Id}: 予告の長さ {took}（正しくは {want}）");
                return;
            }
        }
        Check(false, $"{def.Id} {atk.Id}: 予告が来ない・終わらない");
    }

    // 予告の秒数：3 秒の予告が NORMAL 3 秒・HARD 2 秒・EX-HARD 1 秒（飛竜も同じ。ほかの秒数も同じ割合）
    static void TestBossLevelSeconds()
    {
        foreach (BossDef[] levels in LevelBosses.Concat(new[] { HiryuLevels }))
        {
            for (int i = 0; i < 3; i++)
            {
                foreach (BossAttackEntry e in levels[i].Attacks)
                {
                    BossAttackDef atk = BossAttacks.ById(e.Id);
                    if (atk.IsMoon) { Check(levels[i].TelegraphOf(atk) == atk.TelegraphSec, $"{levels[i].Id} {atk.Id}: 天空要塞・月面要塞だけの攻撃は、予告の秒数をそのまま使う"); continue; }
                    if (levels[i].IsSkyFort) { Check(levels[i].TelegraphOf(atk) == SkyRules.AttackSec, $"{levels[i].Id} {atk.Id}: 天空王が使う大魔王の技は、予告 3 秒"); continue; }
                    int want = MatchPolicy.SecToTicks(atk.TelegraphSec * (3 - i) / 3f), got = MatchPolicy.SecToTicks(levels[i].TelegraphOf(atk));
                    Check(got == want, $"{levels[i].Id} {atk.Id}: 予告は NORMAL の {3 - i}/3（{got}・正しくは {want}）");
                }
            }
        }
        Check(LevelBosses[0].Select(d => MatchPolicy.SecToTicks(d.TelegraphOf(BossAttacks.Sweep))).SequenceEqual(new[] { 3 * Sec, 2 * Sec, 1 * Sec }), "薙ぎ払い: 赤鬼王 3 秒・黄鬼王 2 秒・黒鬼王 1 秒");
    }

    // 弓の照準：短い予告でも、始めは駒を追い、着弾の前に固まる（固まる時刻も同じ割合で短くなる）
    static void TestBossLevelBow()
    {
        foreach (BossDef def in LevelBosses[1])
        {
            using (FixedOn(def, "bow"))
            {
                BoardSnapshot s = RaidL(def);
                int limit = MatchPolicy.SecToTicks(20f), free = 0, locked = 0;
                for (int i = 0; i < limit && !s.gameOver; i++)
                {
                    BoardSimulator.Tick(s);
                    if (s.boss.ai.phase == BossAiState.Telegraph) { if (s.boss.ai.aim.locked) locked++; else free++; }
                    else if (free > 0) break;
                }
                int want = MatchPolicy.SecToTicks(BossAttacks.Bow.LockSecBefore * def.TelegraphRate);
                Check(free > locked && Math.Abs(locked - want) <= 1, $"{def.Id} 弓: 駒を追ってから固まる（追う {free}・固まる {locked}・正しくは {want}）");
            }
        }
    }

    // 版 10 までの棋譜の決まり（oldBossTelegraph）：予告は短くする前の秒数のまま
    static void TestOldTelegraph()
    {
        (BossDef[] levels, string attack, float[] sec)[] olds =
        {
            (LevelBosses[0], "sweep", new[] { 5f, 4f, 3f }), (LevelBosses[0], "summon", new[] { 4f, 3.2f, 2.4f }),
            (LevelBosses[1], "bow", new[] { 5f, 4f, 3f }), (HiryuLevels, "hiryuDash", new[] { 3f, 3f, 3f }),
        };
        foreach ((BossDef[] levels, string attack, float[] sec) in olds)
        {
            for (int i = 0; i < 3; i++)
            {
                using (FixedOn(levels[i], attack))
                {
                    BoardSnapshot s = levels == HiryuLevels ? RaidH(levels[i]) : RaidL(levels[i]);
                    s.oldBossTelegraph = true;
                    int limit = MatchPolicy.SecToTicks(20f), took = 0, locked = 0;
                    for (int t = 0; t < limit && !s.gameOver; t++)
                    {
                        BoardSimulator.Tick(s);
                        if (s.boss.ai.phase == BossAiState.Telegraph) { took++; if (s.boss.ai.aim.locked) locked++; }
                        else if (took > 0) break;
                    }
                    Check(took == MatchPolicy.SecToTicks(sec[i]), $"{levels[i].Id} {attack}（版 10 まで）: 予告 {sec[i]} 秒のまま（{took}）");
                    if (attack == "bow") Check(Math.Abs(locked - 2 * Sec) <= 1, $"{levels[i].Id} 弓（版 10 まで）: 着弾の 2 秒前に固まるまま（{locked}）");
                }
            }
        }
    }

    static void TestBossLevelState()
    {
        foreach (BossDef[] levels in LevelBosses)
        {
            List<string> hashes = new List<string>();
            foreach (BossDef def in levels)
            {
                BoardSnapshot s = RaidL(def);
                Check(s.boss.id == def.Id && s.boss.Def == def, $"{def.Id}: 局面には難易度ごとの Id が入る");
                for (int i = 0; i < MatchPolicy.SecToTicks(20f) && !s.gameOver; i++) BoardSimulator.Tick(s);
                BoardSnapshot back = BoardSnapshot.FromJson(s.ToJson());
                Check(back != null && back.boss.Def == def && back.Diff(s, true).Count == 0, $"{def.Id}: 局面の往復");
                hashes.Add(MatchHash.Compute(new MatchSnapshot { ruleset = "kassen", mode = "bossRaid", boss = BossState.Create(def) }));
            }
            Check(hashes.Distinct().Count() == 3, $"{levels[0].Id}: 難易度ごとに MatchHash が違う");
        }
    }

    // 難易度違いのボスでランダムに指し続けても壊れない・同じシードなら同じ結果
    static void TestBossLevelRandom()
    {
        foreach (BossDef def in LevelBosses.SelectMany(l => l.Skip(1)))
        {
            string first = PlayLevel(def, 11, out int attacks);
            Check(first == PlayLevel(def, 11, out _), $"{def.Id}: 同じシードなら同じ結果");
            if (!def.IsFortress) Check(attacks > 0, $"{def.Id}: 攻撃してくる");
        }
    }

    static string PlayLevel(BossDef def, uint seed, out int attacks)
    {
        attacks = 0;
        BoardSnapshot s = RaidL(def, seed);
        GameRng r = new GameRng(seed * 31 + 7);
        string last = s.boss.ai.phase;
        for (int i = 0; i < MatchPolicy.SecToTicks(90f) && !s.gameOver; i++)
        {
            if (r.Next() < 0.2)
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
            if (s.boss.ai.phase == BossAiState.Telegraph && last != BossAiState.Telegraph) attacks++;
            last = s.boss.ai.phase;
        }
        return $"{MatchHash.Fnv1a(PrototypeHashText(s))} {s.clockTick} {s.gameOver}";
    }
}

// 討伐任務の 4 体目のボス「要塞」（アドベンチャー形式。BossDefs.Yousai・Match/FortressEngine.cs）のテスト。
//  ・階層の形（破壊のマス）・番兵（十字に動く・一撃で倒れる・倒すと歩）・各階層の目標と出口・階層の移動（駒が持ち駒に戻る）
//  ・使える力（錬成は第 3 階層から・魔法は第 4 階層で剣だけ・第 5 階層ですべて）
//  ・大魔王（眠っている間はダメージを受けない・進撃・跳躍・斬り払い）・MatchHash
// 座標は Unity のまま（x = 段：九段 = 0、y = 9 − 筋）。5九 = (0, 4)
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestFortress()
    {
        TestFortressStart();
        TestFortressSentries();
        TestFortressFloor1();
        TestFortressFloor2();
        TestFortressFloor3();
        TestFortressFloor4();
        TestFortressBoss();
        TestFortressMaouAttacks();
        TestFortressHash();
    }

    static BossDef YOU => BossDefs.Yousai;

    // 要塞の局面（王将 1 枚・錬成駒なし）。魔法は剣・盾（ワープはシミュレーションしない）
    static BoardSnapshot RaidY(uint seed = 1, BossDef def = null)
    {
        BoardSnapshot s = Kassen(seed, new[] { "Sword", "Shield", "Meteor" }, new string[0]);
        BoardSimulator.SetupRaid(s, def ?? YOU, RaidRules.KingStartFormation(null, def ?? YOU));
        return s;
    }

    static List<SnapshotPiece> Sentries(BoardSnapshot s) => s.pieces.Where(p => p.Owner == P2 && p.type == PieceType.Banpei).ToList();

    static void StopSentries(BoardSnapshot s)
    {
        foreach (SnapshotPiece p in Sentries(s)) p.minionNext = Never;
    }

    // 王将を (x, y) に置き直して 1 tick 進める（出口に入る）
    static void KingTo(BoardSnapshot s, int x, int y)
    {
        s.MovePiece(KingOf(s), x, y);
        BoardSimulator.Advance(s, 1);
    }

    // 第 floor 階層まで進めた局面（各階層の目標を直接果たして、出口へ）
    static BoardSnapshot RaidYAt(int floor, uint seed = 1, BossDef def = null)
    {
        BoardSnapshot s = RaidY(seed, def);
        while (s.FortressFloor < floor && !s.gameOver)
        {
            int before = s.FortressFloor;
            switch (before)
            {
                case 1:
                case 3:
                case 4:
                    // 番兵をまとめて取り除く（第 4 階層は同時に倒したことになる）。第 1 階層は 10 体出るまで繰り返す
                    for (int i = 0; i < 20 && !FortressRules.ExitOpen(s.raid); i++)
                    {
                        foreach (SnapshotPiece p in Sentries(s)) s.Remove(p);
                        BoardSimulator.Advance(s, 1);
                    }
                    break;
                case 2:
                    foreach (MatchSquare c in FortressRules.Switches) Put(s, PieceType.Pawn, P1, c.x, c.y);
                    BoardSimulator.Advance(s, 1);
                    break;
            }
            MatchSquare exit = before == 4 ? FortressRules.Floor4Exit : new MatchSquare(8, 4);
            KingTo(s, exit.x, exit.y);
            if (s.FortressFloor == before) break;
        }
        return s;
    }

    static string OpenKey(BoardSnapshot s)
    {
        var sb = new System.Text.StringBuilder();
        for (int x = BoardCells.Size - 1; x >= 0; x--)
        {
            for (int y = 0; y < BoardCells.Size; y++) sb.Append(s.IsBroken(x, y) ? '.' : 'o');
            if (x > 0) sb.Append('/');
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------
    //  始め
    // ------------------------------------------------------------
    static void TestFortressStart()
    {
        Check(BossDefs.ById("yousai") == YOU && YOU.IsFortress && YOU.Implemented && BossDefs.Validate(YOU).Count == 0, "要塞: 定義がある（検査に通る）");
        RaidFormation f = RaidRules.KingStartFormation(new RaidFormation { pieces = RaidRules.AutoFormation(YOU), forgePicks = { PieceType.Pawn, PieceType.Bird, PieceType.Giant, PieceType.Gunpowder } }, YOU);
        Check(f.pieces.Count == 1 && f.pieces[0].type == PieceType.King && f.pieces[0].x == 0 && f.pieces[0].y == 4 && RaidRules.IsValid(f, YOU),
              "要塞の編成: 王将 1 枚（5九）だけ");
        Check(f.forgePicks.Count == YOU.ForgeSlots && !f.forgePicks.Contains(PieceType.Pawn) && f.forgePicks[0] == PieceType.Bird,
              $"要塞の編成: 錬成駒は枠まで・いつも錬成できる歩は外す（{string.Join(",", f.forgePicks)}）");

        RaidFormation free = RaidRules.KingStartFormation(new RaidFormation { freeForge = true, forgePicks = RaidRules.ForgePickTypes.Reverse().ToList() }, YOU);
        Check(free.freeForge && free.forgePicks.Count == RaidRules.ForgePickMax && free.forgePicks[0] == PieceType.Pawn && free.forgePicks[1] == PieceType.Sniper && RaidRules.IsValid(free, YOU),
              $"要塞の編成: 錬成駒 8 種のうち 2 種は歩・狙撃手（{string.Join(",", free.forgePicks)}）");
        Check(!RaidRules.IsValid(new RaidFormation { pieces = free.pieces, freeForge = true, forgePicks = { PieceType.Bird } }, YOU), "要塞の編成: 歩・狙撃手がないと弾く");

        BoardSnapshot s = RaidY();
        Check(s.FortressFloor == 1 && s.boss.dormant && !s.boss.IsAlive && s.boss.hp == YOU.Hp, "要塞: 第 1 階層から・大魔王は眠っている");
        Check(s.pieces.Count(p => p.Owner == P1) == 1 && KingOf(s).x == 0 && KingOf(s).y == 4, "要塞: プレイヤーは王将 1 枚（5九）");
        Check(s.recipes.Any(r => r.piece == PieceType.Pawn) && s.recipes.Any(r => r.piece == PieceType.Sniper), "要塞: 歩・狙撃手はいつも錬成できる");
        Check(OpenKey(s) == string.Join("/", Enumerable.Repeat("...ooo...", 9)), $"要塞の第 1 階層: 4〜6筋の縦 9 マスだけ（{OpenKey(s)}）");
        Check(!BoardSimulator.CanMoveTo(s, KingOf(s), 0, 2) && !BoardSimulator.CanMoveTo(s, KingOf(s), 1, 2) && BoardSimulator.CanMoveTo(s, KingOf(s), 1, 4),
              "要塞の第 1 階層: 回廊の外には動けない");
        Check(!s.BossAt(6, 4) && !s.BossAt(7, 4), "要塞: 眠っている大魔王はマスを占めない");
        Check(BossEngine<SnapshotPiece>.Damage(Host(s), BossHit.Snipe, new MatchSquare(7, 4)) == 0 && s.boss.hp == YOU.Hp, "要塞: 眠っている大魔王にはダメージが入らない");
    }

    // ------------------------------------------------------------
    //  番兵：十字に 1 マス・回廊の外に出ない・隣の王将を襲う・一撃で倒れる
    // ------------------------------------------------------------
    static void TestFortressSentries()
    {
        BoardSnapshot s = RaidY(5);
        List<SnapshotPiece> list = Sentries(s);
        Check(list.Count == FortressRules.Floor1MaxAlive && s.raid.floorSpawned == FortressRules.Floor1MaxAlive, $"番兵: 第 1 階層は盤上に {FortressRules.Floor1MaxAlive} 体（{list.Count}）");
        Check(list.All(p => p.y >= 3 && p.y <= 5 && Math.Max(Math.Abs(p.x - 0), Math.Abs(p.y - 4)) >= 3), "番兵: 回廊の、王将から離れたマスに現れる");
        bool cross = true, inside = true, moved = false;
        for (int step = 0; step < 6; step++)
        {
            Dictionary<SnapshotPiece, MatchSquare> before = Sentries(s).ToDictionary(p => p, p => new MatchSquare(p.x, p.y));
            BoardSimulator.Advance(s, MatchPolicy.SecToTicks(MinionRules.StepSec));
            foreach (var kv in before)
            {
                if (!s.Contains(kv.Key)) continue;
                int dx = Math.Abs(kv.Key.x - kv.Value.x), dy = Math.Abs(kv.Key.y - kv.Value.y);
                if (dx + dy > 1) cross = false;
                if (dx + dy == 1) moved = true;
                if (s.IsBroken(kv.Key.x, kv.Key.y)) inside = false;
            }
        }
        Check(cross && moved, "番兵: 3 秒ごとに十字の方向へ 1 マスずつ動く（斜めには動かない）");
        Check(inside, "番兵: 階層の外（破壊のマス）には出ない");

        BoardSnapshot k = RaidY();
        foreach (SnapshotPiece p in Sentries(k)) k.Remove(p);
        k.raid.floorAlive = 0;
        k.raid.floorSpawned = FortressRules.Floor1Kills; // もう現れない
        SnapshotPiece side = BossEngine<SnapshotPiece>.Spawn(Host(k), PieceType.Banpei, 1, 4, MinionRules.SentryAttackId);
        k.raid.floorAlive = 1;
        int hits = k.raid.kingHits;
        BoardSimulator.Advance(k, MatchPolicy.SecToTicks(MinionRules.StepSec) + 1);
        Check(k.raid.kingHits == hits + 1, $"番兵: 十字の隣の王将を襲う（被弾 {hits} → {k.raid.kingHits}）");

        BoardSnapshot d = RaidY();
        foreach (SnapshotPiece p in Sentries(d)) d.Remove(p);
        d.raid.floorAlive = 0;
        d.raid.floorSpawned = FortressRules.Floor1Kills;
        SnapshotPiece diag = BossEngine<SnapshotPiece>.Spawn(Host(d), PieceType.Banpei, 1, 5, MinionRules.SentryAttackId);
        diag.minionNext = Never;
        d.raid.floorAlive = 1;
        int hp0 = d.raid.kingHits;
        SnapshotPiece king = KingOf(d);
        king.cooldownUntil = 0;
        bool took = BoardSimulator.Apply(d, KMv(P1, 0, 4, 1, 5), out string why);
        BoardSimulator.Advance(d, 1);
        Check(took && !d.Contains(diag) && KingOf(d).x == 1 && KingOf(d).y == 5 && d.raid.floorKills == 1 && d.HandCount(P1, PieceType.Pawn) == 1 && d.raid.kingHits == hp0,
              $"番兵: 王将の一撃で倒れ、倒すと歩が持ち駒に入る（{why}・倒した {d.raid.floorKills}・歩 {d.HandCount(P1, PieceType.Pawn)}）");
    }

    // ------------------------------------------------------------
    //  第 1 階層：10 体倒すと一段の 3 マスが出口になる
    // ------------------------------------------------------------
    static void TestFortressFloor1()
    {
        BoardSnapshot s = RaidY(3);
        StopSentries(s);
        KingTo(s, 8, 4);
        Check(s.FortressFloor == 1, "第 1 階層: 番兵を倒す前は、一段に入っても進めない");
        s.MovePiece(KingOf(s), 0, 4);
        s.bossEvents = new List<BossEvent>();
        int maxAlive = 0;
        for (int i = 0; i < FortressRules.Floor1Kills && Sentries(s).Count > 0; i++)
        {
            s.Remove(Sentries(s)[0]);
            BoardSimulator.Advance(s, 1);
            StopSentries(s);
            maxAlive = Math.Max(maxAlive, Sentries(s).Count);
        }
        Check(s.raid.floorKills == FortressRules.Floor1Kills && s.raid.floorSpawned == FortressRules.Floor1Kills && Sentries(s).Count == 0 && maxAlive <= FortressRules.Floor1MaxAlive,
              $"第 1 階層: 番兵は合わせて {FortressRules.Floor1Kills} 体（倒した {s.raid.floorKills}・現れた {s.raid.floorSpawned}・残り {Sentries(s).Count}）");
        Check(s.HandCount(P1, PieceType.Pawn) == FortressRules.Floor1Kills, $"第 1 階層: 倒した数だけ歩が持ち駒に入る（{s.HandCount(P1, PieceType.Pawn)}）");
        Check(FortressRules.ExitOpen(s.raid) && s.bossEvents.Count(e => e.Type == BossEventType.FloorOpen) == 1, "第 1 階層: 10 体倒すと出口が開く（通知 1 回）");
        s.Player(P1).energy = 20;
        Check(!BoardSimulator.LegalActions(s, P1).Any(a => a.type == MatchActionType.Forge), "第 1 階層: 錬成はできない（持ち駒は置ける）");
        s.bossEvents = null;
        KingTo(s, 8, 3);
        Check(s.FortressFloor == 2 && KingOf(s).x == 0 && KingOf(s).y == 4, "第 1 階層: 開いた出口（一段）に入ると第 2 階層へ・王将は 5九 から");
    }

    // ------------------------------------------------------------
    //  第 2 階層：左右の道のスイッチ（持ち駒の歩で押す）
    // ------------------------------------------------------------
    static void TestFortressFloor2()
    {
        BoardSnapshot s = RaidYAt(2);
        Check(s.FortressFloor == 2, "第 2 階層に着く");
        Check(OpenKey(s) == "...ooo.../...ooo.../...ooo.../.o.ooo.o./.o.ooo.o./.o.ooo.o./...ooo.../...ooo.../...ooo...",
              $"第 2 階層: 回廊と、8筋・2筋の六段〜四段の道（{OpenKey(s)}）");
        Check(s.HandCount(P1, PieceType.Pawn) >= FortressRules.Floor2StartPawns, "第 2 階層: 歩が持ち駒にある");
        Check(BoardSimulator.CanDropTo(s, P1, PieceType.Pawn, 3, 1) && !BoardSimulator.CanDropTo(s, P1, PieceType.Pawn, 2, 1),
              "第 2 階層: 道には歩を置ける・道の外（破壊のマス）には置けない");
        Check(!BoardSimulator.LegalActions(s, P1).Any(a => a.type == MatchActionType.Magic), "第 2 階層: 魔法は使えない");

        // スイッチに直接置く
        bool dropped = BoardSimulator.Apply(s, Own(MatchAction.Drop(PieceType.Pawn, new Vector2Int(5, 1)), P1), out string why);
        BoardSimulator.Advance(s, 1);
        Check(dropped && s.raid.switches == 1, $"第 2 階層: スイッチ（8四）に歩を置くと押される（{why}・{s.raid.switches}）");
        // 道に置いて進める
        dropped = BoardSimulator.Apply(s, Own(MatchAction.Drop(PieceType.Pawn, new Vector2Int(4, 7)), P1), out why);
        BoardSimulator.Advance(s, MatchPolicy.SecToTicks(2f));
        SnapshotPiece pawn = s.At(4, 7);
        if (pawn != null) pawn.cooldownUntil = 0;
        bool moved = BoardSimulator.Apply(s, KMv(P1, 4, 7, 5, 7), out string why2);
        BoardSimulator.Advance(s, 1);
        Check(dropped && moved && s.raid.switches == FortressRules.AllSwitches && FortressRules.ExitOpen(s.raid),
              $"第 2 階層: 道の歩を進めて 2四 を押すと出口が開く（{why}・{why2}・{s.raid.switches}）");
        // 押したまま：駒がどいても戻らない
        s.Remove(s.At(5, 1));
        BoardSimulator.Advance(s, 1);
        Check(s.raid.switches == FortressRules.AllSwitches, "第 2 階層: スイッチは押したまま");
        int handBefore = s.HandCount(P1, PieceType.Pawn);
        KingTo(s, 8, 5);
        Check(s.FortressFloor == 3 && s.HandCount(P1, PieceType.Pawn) == handBefore + 1 && !s.pieces.Any(p => p.Owner == P1 && p.type == PieceType.Pawn),
              $"第 2 階層 → 第 3 階層: 盤上の歩は持ち駒に戻る（{handBefore} → {s.HandCount(P1, PieceType.Pawn)}）");

        // 歩が尽きたら足す
        BoardSnapshot t = RaidYAt(2);
        int i = BoardSnapshot.HandIndex(PieceType.Pawn);
        t.Player(P1).hand[i] = 0;
        BoardSimulator.Advance(t, 1);
        Check(t.HandCount(P1, PieceType.Pawn) == 1, "第 2 階層: 歩が尽きて道に駒もなければ、歩を 1 枚足す（進めなくならない）");
    }

    // ------------------------------------------------------------
    //  第 3 階層：狙撃手で 2二・8二 の番兵を倒す
    // ------------------------------------------------------------
    static void TestFortressFloor3()
    {
        BoardSnapshot s = RaidYAt(3);
        Check(s.FortressFloor == 3, "第 3 階層に着く");
        Check(OpenKey(s) == "...ooo.../.o.ooo.o./...ooo.../...ooo.../...ooo.../...ooo.../...ooo.../.o.ooo.o./...ooo...",
              $"第 3 階層: 回廊と 2二・8二・2八・8八（{OpenKey(s)}）");
        List<SnapshotPiece> list = Sentries(s);
        Check(list.Count == 2 && list.Any(p => p.x == 7 && p.y == 7) && list.Any(p => p.x == 7 && p.y == 1), "第 3 階層: 2二・8二 に番兵");
        BoardSimulator.Advance(s, MatchPolicy.SecToTicks(10f));
        Check(Sentries(s).Count == 2 && Sentries(s).All(p => p.x == 7 && (p.y == 7 || p.y == 1)), "第 3 階層: 番兵は動かない");
        s.Player(P1).energy = 20;
        Check(BoardSimulator.LegalActions(s, P1).Any(a => a.type == MatchActionType.Forge && a.piece == PieceType.Sniper), "第 3 階層: 錬成（狙撃手）ができる");
        Check(!BoardSimulator.LegalActions(s, P1).Any(a => a.type == MatchActionType.Magic), "第 3 階層: 魔法はまだ使えない");

        SnapshotPiece sn = Put(s, PieceType.Sniper, P1, 1, 7);
        int pawns = s.HandCount(P1, PieceType.Pawn);
        int killed = 0;
        foreach (MatchSquare target in FortressRules.Floor3Enemies)
        {
            BoardSimulator.Advance(s, MatchPolicy.SecToTicks(15f));
            if (!s.Contains(sn)) break;
            sn.cooldownUntil = 0;
            if (BoardSimulator.Apply(s, Own(MatchAction.Snipe(new Vector2Int(sn.x, sn.y), new Vector2Int(target.x, target.y)), P1), out string why) && s.At(target.x, target.y) == null) killed++;
            else Log($"第 3 階層: 狙撃できなかった（{why}）");
            BoardSimulator.Advance(s, 1);
        }
        Check(killed == 2 && s.raid.floorKills == 2 && FortressRules.ExitOpen(s.raid) && s.HandCount(P1, PieceType.Pawn) == pawns + 2,
              $"第 3 階層: 狙撃手で 2 体倒すと出口が開く（倒した {killed}・{s.raid.floorKills}）");
        KingTo(s, 8, 3);
        Check(s.FortressFloor == 4 && s.HandCount(P1, PieceType.Sniper) == 1, "第 3 階層 → 第 4 階層: 狙撃手は持ち駒に戻る");
    }

    // ------------------------------------------------------------
    //  第 4 階層：門の番兵（3 体同時に倒す。剣）と 5一 の出口
    // ------------------------------------------------------------
    static void TestFortressFloor4()
    {
        BoardSnapshot s = RaidYAt(4);
        Check(s.FortressFloor == 4, "第 4 階層に着く");
        Check(OpenKey(s) == "...ooo.../........./........./........./........./........./...ooo.../...ooo.../...ooo...",
              $"第 4 階層: 4七〜6九 と 4一〜6一（{OpenKey(s)}）");
        Check(Sentries(s).Count == 3 && FortressRules.Floor4Guards.All(c => s.At(c.x, c.y) != null && s.At(c.x, c.y).type == PieceType.Banpei), "第 4 階層: 4八〜6八 に門の番兵");

        // 1 体だけ倒しても現れ直す
        int pawns = s.HandCount(P1, PieceType.Pawn);
        s.Remove(s.At(1, 4));
        BoardSimulator.Advance(s, 1);
        Check(s.At(1, 4) != null && s.At(1, 4).type == PieceType.Banpei && !s.raid.gateOpen && s.HandCount(P1, PieceType.Pawn) == pawns,
              "第 4 階層: 1 体だけ倒しても、空いた持ち場にすぐ現れ直す（歩はもらえない）");

        // 魔法：剣は使える・盾は使えない
        s.Player(P1).energy = 30;
        List<MatchAction> legal = BoardSimulator.LegalActions(s, P1);
        Check(legal.Any(a => a.type == MatchActionType.Magic && a.skill == "Sword") && !legal.Any(a => a.type == MatchActionType.Magic && a.skill == "Shield"),
              "第 4 階層: 魔法は剣だけ使える（盾はまだ）");
        bool cut = BoardSimulator.Apply(s, Own(Mg("Sword", (0, 4)), P1), out string why);
        BoardSimulator.Advance(s, 1);
        Check(cut && Sentries(s).Count == 0 && s.raid.gateOpen && FortressRules.ExitOpen(s.raid), $"第 4 階層: 剣で 3 体同時に斬ると門が開く（{why}）");
        BoardSimulator.Advance(s, MatchPolicy.SecToTicks(3f));
        Check(Sentries(s).Count == 0, "第 4 階層: 門が開いたら番兵は現れない");
        KingTo(s, 8, 3);
        Check(s.FortressFloor == 4, "第 4 階層: 出口は 5一 だけ（4一 では進めない）");
        KingTo(s, 8, 4);
        Check(s.FortressFloor == FortressRules.BossFloor, "第 4 階層: 5一 に入ると第 5 階層へ");
    }

    // ------------------------------------------------------------
    //  第 5 階層：大魔王が目を覚ます。すべての力が使える。倒せば討伐成功
    // ------------------------------------------------------------
    static void TestFortressBoss()
    {
        BoardSnapshot s = RaidYAt(FortressRules.BossFloor);
        Check(s.FortressFloor == FortressRules.BossFloor && !s.boss.dormant && s.boss.IsAlive && s.boss.x == YOU.StartX && s.boss.y == YOU.StartY,
              "第 5 階層: 大魔王が目を覚まし、奥の中央に立つ");
        Check(OpenKey(s) == string.Join("/", Enumerable.Repeat("ooooooooo", 9)), "第 5 階層: 9×9 の盤");
        s.Player(P1).energy = 30;
        List<MatchAction> legal = BoardSimulator.LegalActions(s, P1);
        Check(legal.Any(a => a.type == MatchActionType.Magic && a.skill == "Shield") && legal.Any(a => a.type == MatchActionType.Forge), "第 5 階層: すべての魔法と錬成が使える");
        Check(s.boss.ai.phase == BossAiState.Cooldown && s.boss.ai.until >= s.clockTime + MatchPolicy.SecToTicks(FortressRules.WakeSec) - 2, "第 5 階層: 最初の攻撃は少し待ってから");
        BoardSimulator.Advance(s, MatchPolicy.SecToTicks(FortressRules.WakeSec) + 2);
        Check(s.boss.ai.phase == BossAiState.Telegraph && new[] { "maouStep", "maouJump", "maouSlash" }.Contains(s.boss.ai.attack),
              $"第 5 階層: 大魔王の攻撃を予告する（{s.boss.ai.phase}・{s.boss.ai.attack}）");

        // 攻撃の選ばれ方：進撃がいちばん多い
        Dictionary<string, int> count = new Dictionary<string, int>();
        BoardSnapshot c = RaidYAt(FortressRules.BossFloor, 7);
        for (int i = 0; i < 400; i++)
        {
            string id = BossEngine<SnapshotPiece>.ChooseAttack(Host(c));
            count[id] = count.TryGetValue(id, out int n) ? n + 1 : 1;
        }
        int step = count.TryGetValue("maouStep", out int a1) ? a1 : 0, jump = count.TryGetValue("maouJump", out int a2) ? a2 : 0, slash = count.TryGetValue("maouSlash", out int a3) ? a3 : 0;
        Check(step > jump && step > slash && jump > 0 && slash > 0, $"大魔王: 進撃を選ぶことがいちばん多い（進撃 {step}・跳躍 {jump}・斬り払い {slash}）");

        BoardSnapshot w = RaidYAt(FortressRules.BossFloor);
        FreezeAi(w);
        w.boss.hp = 1;
        int dealt = BossEngine<SnapshotPiece>.Damage(Host(w), BossHit.Snipe, new MatchSquare(w.boss.x, w.boss.y));
        BoardSimulator.Advance(w, 1);
        Check(dealt == 1 && w.boss.hp == 0 && w.gameOver && w.winner == (int)P1, "第 5 階層: 大魔王の HP が 0 になれば討伐成功");
    }

    // ------------------------------------------------------------
    //  大魔王の攻撃：進撃（8 方向に 1 マス）・跳躍（王将の場所へ 3×3 で着地）・斬り払い（正面の横 3 か縦 3）
    // ------------------------------------------------------------
    static void TestFortressMaouAttacks()
    {
        using (FixedOn(YOU, "maouStep"))
        {
            BoardSnapshot s = RaidYAt(FortressRules.BossFloor);
            int bx = s.boss.x, by = s.boss.y;
            BoardSimulator.Advance(s, MatchPolicy.SecToTicks(FortressRules.WakeSec) + 2);
            BossAiState ai = s.boss.ai;
            bool planned = ai.phase == BossAiState.Telegraph && ai.attack == "maouStep" && ai.hasNext
                && Math.Max(Math.Abs(ai.next.x - bx), Math.Abs(ai.next.y - by)) == 1;
            MatchSquare next = ai.next;
            Check(planned && ai.cells.Count >= 3 && ai.cells.All(c => !(c.x >= bx && c.x < bx + 3 && c.y >= by && c.y < by + 3)),
                  $"進撃: 8 方向のどれかへ 1 マス。予告の範囲は新しく踏むマス（{next}・{ai.cells.Count} マス）");
            BoardSimulator.Advance(s, MatchPolicy.SecToTicks(BossAttacks.MaouStep.TelegraphSec) + 1);
            Check(s.boss.x == next.x && s.boss.y == next.y, $"進撃: 予告のあと、その方向へ 1 マス進む（{s.boss.x},{s.boss.y}）");
        }
        using (FixedOn(YOU, "maouJump"))
        {
            BoardSnapshot s = RaidYAt(FortressRules.BossFloor);
            s.MovePiece(KingOf(s), 1, 4);
            BoardSimulator.Advance(s, MatchPolicy.SecToTicks(FortressRules.WakeSec) + 2);
            BossAiState ai = s.boss.ai;
            MatchSquare land = ai.next;
            bool covers = ai.cells.Any(c => c.x == 1 && c.y == 4);
            Check(ai.phase == BossAiState.Telegraph && ai.attack == "maouJump" && ai.cells.Count == 9 && covers && land.x == 0 && land.y == 3,
                  $"跳躍: 王将のいる場所を中心に 3×3 の着地点を予告する（{land}・{ai.cells.Count} マス）");
            int hits = s.raid.kingHits;
            s.MovePiece(KingOf(s), 1, 4);
            BoardSimulator.Advance(s, MatchPolicy.SecToTicks(BossAttacks.MaouJump.TelegraphSec) + 1);
            SnapshotPiece king = KingOf(s);
            bool outside = king != null && !(king.x >= s.boss.x && king.x < s.boss.x + 3 && king.y >= s.boss.y && king.y < s.boss.y + 3);
            Check(s.boss.x == land.x && s.boss.y == land.y && s.raid.kingHits == hits + 1 && outside,
                  $"跳躍: 着地して踏まれた王将は被弾し、外へはじき飛ばされる（被弾 {hits} → {s.raid.kingHits}・王将 {(king != null ? $"{king.x},{king.y}" : "なし")}）");
        }
        using (FixedOn(YOU, "maouSlash"))
        {
            bool wide = false, deep = false, ok = true;
            for (uint seed = 1; seed <= 12; seed++)
            {
                BoardSnapshot s = RaidYAt(FortressRules.BossFloor, seed);
                BoardSimulator.Advance(s, MatchPolicy.SecToTicks(FortressRules.WakeSec) + 2);
                List<MatchSquare> cells = s.boss.ai.cells;
                int bx = s.boss.x, by = s.boss.y;
                if (cells.Count != 3) { ok = false; continue; }
                if (cells.All(c => c.x == bx - 1) && cells.Select(c => c.y).OrderBy(v => v).SequenceEqual(new[] { by, by + 1, by + 2 })) wide = true;
                else if (cells.All(c => c.y == by + 1) && cells.Select(c => c.x).OrderBy(v => v).SequenceEqual(new[] { bx - 3, bx - 2, bx - 1 })) deep = true;
                else ok = false;
            }
            Check(ok && wide && deep, $"斬り払い: 正面に接する横 3 × 縦 1、または正面の中央の縦 3 × 横 1（横 {wide}・縦 {deep}・{ok}）");
            BoardSnapshot h = RaidYAt(FortressRules.BossFloor);
            Put(h, PieceType.GoldGeneral, P1, 5, 4);
            BoardSimulator.Advance(h, MatchPolicy.SecToTicks(FortressRules.WakeSec) + 2);
            bool inRange = h.boss.ai.cells.Any(c => c.x == 5 && c.y == 4);
            BoardSimulator.Advance(h, MatchPolicy.SecToTicks(BossAttacks.MaouSlash.TelegraphSec) + 1);
            Check(!inRange || h.At(5, 4) == null, "斬り払い: 範囲の駒は撃破される");
        }
    }

    // ------------------------------------------------------------
    //  MatchHash：要塞の進み具合を足す（要塞でなければ足さない）
    // ------------------------------------------------------------
    static void TestFortressHash()
    {
        MatchSnapshot m = new MatchSnapshot();
        m.players.Add(new PlayerSnapshot { owner = 0 });
        m.players.Add(new PlayerSnapshot { owner = 1 });
        m.ruleset = "kassen";
        m.mode = "bossRaid";
        m.clock = new ClockSnapshot { active = true, tick = 30, time = 30 };
        m.boss = BossState.Create(YOU);
        m.boss.dormant = true;
        m.raid = new RaidState { active = true, floor = 2, floorAlive = 0, switches = 1 };
        m.pieces.Add(new PieceSnapshot { id = 1, type = PieceType.King, owner = 0, x = 0, y = 4, serial = 1 });
        string text = MatchHash.BuildText(m);
        Check(text.Contains(",[\"fortress\",2,0,0,0,1,0,1,null]"), $"MatchHash: 要塞の進み具合を足す（{text.Substring(Math.Max(0, text.Length - 90))}）");
        string h = MatchHash.Compute(m);
        m.raid.switches = 3;
        Check(MatchHash.Compute(m) != h, "MatchHash: スイッチが違えば違うハッシュ");
        m.raid.switches = 1;
        m.boss.dormant = false;
        Check(MatchHash.Compute(m) != h, "MatchHash: 大魔王が起きていれば違うハッシュ");
        m.boss.dormant = true;
        MatchSnapshot back = MatchSnapshot.FromJson(m.ToJson());
        Check(back != null && back.raid.floor == 2 && back.raid.switches == 1 && back.boss.dormant && MatchHash.Compute(back) == h,
              "MatchSnapshot: 要塞の項目が JSON で往復し、ハッシュも同じ");
        m.boss = BossState.Create(AKAONI);
        Check(!MatchHash.BuildText(m).Contains("fortress"), "MatchHash: 要塞でなければ足さない");
    }
}

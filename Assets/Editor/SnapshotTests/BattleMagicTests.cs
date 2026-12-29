// 落とし穴・カウンター・ファランクスの、今の決まりのテスト（Match/BattleMagicRules.cs・BoardSimulator.BattleMagic.cs・BossEngine）
//  ・落とし穴　：ふつうの駒は消えてエナジーなし。巨大な駒・ボスは 1 ダメージで、10 秒／5 ターン動けない。飛んでいる相手には効かない
//  ・カウンター：3 秒／1 ターンの間、攻撃を無効化して 1.5 倍で反撃。遠距離・範囲の攻撃は無効化だけ。炎上・落とし穴は受ける
//  ・ファランクス：盾の王将だけ。合戦将棋型は 3 マス・2 倍・間隔半分、本将棋型は毎ターン目標へ進んで 3 マスを 2 倍で攻撃
//  ・討伐任務でも通常対局でも、どちらの戦闘型でも使える
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static readonly string[] BattleMagics = { "Pitfall", "Counter", "Phalanx" };

    static void TestBattleMagic()
    {
        TestBattleMagicUsable();
        TestPitfallNew();
        TestPitfallBoss();
        TestPitfallAutoPieces();
        TestCounterNew();
        TestCounterBoss();
        TestPhalanxKassen();
        TestPhalanxHonshogi();
        TestBattleMagicJson();
        TestBattleMagicPlayouts(30, new System.Random(91));
    }

    // 通常対局の本将棋型・合戦将棋型。王将 2 枚だけの盤（先手 (1, 4)・後手 (7, 4)）
    static BoardSnapshot BattleBoard(bool realtime, PlayerType current = PlayerType.Player1)
    {
        BoardSnapshot s = Empty(3, current);
        Put(s, PieceType.King, P1, 1, 4);
        Put(s, PieceType.King, P2, 7, 4);
        Known(s, BattleMagics.Concat(new[] { "Shield", "Sword", "Meteor", "Bow" }).ToArray(), BattleMagics.Concat(new[] { "Shield", "Sword", "Meteor", "Bow" }).ToArray());
        s.mode = GameModes.Versus.Id;
        s.moveNumber = 5;
        if (realtime) s.ruleset = BattleRulesets.Kassen.Id;
        s.players[0].energy = s.players[1].energy = 40;
        return s;
    }

    static SnapshotPiece KingOf(BoardSnapshot s, PlayerType o) => s.pieces.FirstOrDefault(p => p.type == PieceType.King && p.Owner == o);

    static void TestBattleMagicUsable()
    {
        foreach (string id in BattleMagics) Check(RaidRules.IsMagicUsable(id), $"3 つの魔法: {id} は選べる");
        Check(GameModes.Versus.UsesBattleMagicRules && GameModes.BossRaid.UsesBattleMagicRules && GameModes.ShogiRaid.UsesBattleMagicRules && !GameModes.VersusOld.UsesBattleMagicRules,
            "3 つの魔法: 討伐任務も通常対局も今の決まり（以前の棋譜だけ、前の決まり）");
        BoardSnapshot raid = Raid(null, 1, null, BattleMagics);
        BoardSnapshot kishi = BattleBoard(false);
        kishi.mode = GameModes.ShogiRaid.Id;
        foreach ((string label, BoardSnapshot s) in new[] { ("討伐任務・合戦将棋型", raid), ("討伐任務・本将棋型", kishi), ("通常対局・合戦将棋型", BattleBoard(true)), ("通常対局・本将棋型", BattleBoard(false)) })
        {
            s.players[0].energy = 50;
            SnapshotPiece king = KingOf(s, P1);
            List<MatchAction> legal = BoardSimulator.LegalActions(s, P1);
            Check(legal.Any(a => a.skill == "Pitfall"), $"{label}: 落とし穴を使える");
            Check(legal.Count(a => a.skill == "Counter") == 1 && legal.First(a => a.skill == "Counter").Target == new MatchSquare(king.x, king.y), $"{label}: カウンターは王将だけ");
            Check(!legal.Any(a => a.skill == "Phalanx"), $"{label}: 盾状態でないとファランクスは使えない");
            king.shield = true;
            Check(BoardSimulator.LegalActions(s, P1).Count(a => a.skill == "Phalanx") == 1, $"{label}: 盾状態ならファランクスを使える");
            Check(BoardSimulator.Apply(s, Own(Mg("Phalanx", (king.x, king.y)), P1)) && king.phalanx, $"{label}: ファランクス状態になる");
        }
    }

    // 通常対局・合戦将棋型で自動で動く駒は、相手の落とし穴に気づかず踏み入れる。自分の落とし穴は避ける（CpuPlayer.BeginThinkingPiece と同じ手順）
    static void TestPitfallAutoPieces()
    {
        List<MatchAction> PieceMoves(BoardSnapshot s, SnapshotPiece p) => BoardSimulator.LegalActions(s, P2)
            .Where(a => a.type == MatchActionType.Move && a.from == new MatchSquare(p.x, p.y)).ToList();
        int Fall(PlayerType trapOwner, bool hide)
        {
            BoardSnapshot s = Initial();
            s.mode = GameModes.Versus.Id;
            s.ruleset = BattleRulesets.Kassen.Id;
            s.current = (int)P2;
            for (int y = 0; y < 9; y++) s.Cell(5, y).trap = (int)trapOwner;
            int fall = 0;
            foreach (SnapshotPiece pawn in s.pieces.Where(p => p.Owner == P2 && p.type == PieceType.Pawn).ToList())
            {
                BoardSnapshot view = s.Clone();
                if (hide) view.HideEnemyTraps(P2);
                MatchAction a = CpuSearch.Choose(view, new CpuSearch.Options { Level = 1, AllowWait = true, TimeLimitMs = 100000 }, PieceMoves(s, pawn));
                if (a == null) continue;
                BoardSnapshot after = s.Clone();
                Check(BoardSimulator.Apply(after, Own(a, P2)), "自動の駒と落とし穴: 選んだ手を指せる");
                if (after.pieces.Count < s.pieces.Count) fall++;
            }
            return fall;
        }
        int seen = Fall(P1, false), hidden = Fall(P1, true), own = Fall(P2, true);
        Check(seen == 0, $"自動の駒と落とし穴: 見えていれば避ける（{seen} 枚）");
        Check(hidden > 0, $"自動の駒と落とし穴: 相手の穴には落ちる（{hidden} 枚）");
        Check(own == 0, $"自動の駒と落とし穴: 自分の穴は避ける（{own} 枚）");

        BoardSnapshot raid = Raid(null, 1, null, BattleMagics);
        raid.Cell(4, 4).trap = (int)P2;
        raid.HideEnemyTraps(P1);
        Check(raid.Cell(4, 4).HasTrap, "自動の駒と落とし穴: 討伐任務の味方の駒は今までどおり");
    }

    static void TestPitfallNew()
    {
        // ふつうの駒：消えて、どちらにもエナジーは入らない。盾でも防げない
        foreach (bool realtime in new[] { false, true })
        {
            string label = realtime ? "落とし穴（合戦将棋型）" : "落とし穴（本将棋型）";
            BoardSnapshot s = BattleBoard(realtime);
            Check(BoardSimulator.Apply(s, Own(Mg("Pitfall", (4, 4)), P1)) && s.Cell(4, 4).HasTrap, $"{label}: 仕掛ける");
            SnapshotPiece g = Put(s, PieceType.GoldGeneral, P2, 5, 4);
            g.shield = true;
            s.current = (int)P2;
            int e1 = s.players[0].energy, e2 = s.players[1].energy;
            BoardSimulator.Apply(s, KMv(P2, 5, 4, 4, 4));
            int turn = realtime ? 0 : s.Mode.TurnEnergy(P1); // 本将棋型は、手番の始めの分だけ増える
            Check(!s.Contains(g) && !s.Cell(4, 4).HasTrap, $"{label}: 入った駒は消え、穴も消える");
            Check(s.players[0].energy == e1 + turn && s.players[1].energy == e2 && s.players[0].hand.Sum() == 0, $"{label}: エナジーも持ち駒も得ない（{s.players[0].energy - e1}・{s.players[1].energy - e2}）");
        }
        // 翼状態の駒・鳥は落ちない（穴も残る）
        {
            BoardSnapshot s = BattleBoard(false, P2);
            s.Cell(4, 4).trap = 0;
            SnapshotPiece g = Put(s, PieceType.GoldGeneral, P2, 5, 4);
            g.wing = true;
            BoardSimulator.Apply(s, KMv(P2, 5, 4, 4, 4));
            Check(s.At(4, 4) == g && s.Cell(4, 4).HasTrap, "落とし穴: 翼状態の駒は落ちない");
        }
        // 巨人：1 ダメージ・5 ターン動けない
        {
            BoardSnapshot s = BattleBoard(false, P2);
            SnapshotPiece g = PutGiant(s, P2, 5, 1);
            s.Cell(3, 0).trap = 0;
            int hp = g.hp, turn = s.turnNumber;
            Check(BoardSimulator.Apply(s, KMv(P2, 5, 1, 3, 1)), "落とし穴（巨人・本将棋型）: 進む");
            Check(g.hp == hp - 1 && g.stuckUntil == turn + 5 && !s.Cell(3, 0).HasTrap, $"落とし穴（巨人・本将棋型）: 1 ダメージで、5 ターン動けない（HP {hp} → {g.hp}・期限 {g.stuckUntil}）");
            int missed = 0;
            for (int i = 0; i < 12 && !s.gameOver; i++)
            {
                if (s.Current == P2)
                {
                    if (BoardSimulator.LegalActions(s, P2).Any(a => a.type == MatchActionType.Move && a.from == new MatchSquare(g.x, g.y))) break;
                    missed++;
                }
                SnapshotPiece k = KingOf(s, s.Current);
                int ty = k.y == 4 ? 5 : 4;
                BoardSimulator.Apply(s, Mv(k.x, k.y, k.x, ty));
            }
            Check(missed == 5 && s.turnNumber == turn + 6, $"落とし穴（巨人・本将棋型）: 自分の手番 5 回分、動けない（動けなかった手番 {missed}・第 {s.turnNumber} ターン）");
        }
        {
            BoardSnapshot s = BattleBoard(true);
            SnapshotPiece g = PutGiant(s, P2, 5, 1);
            s.Cell(3, 0).trap = 0;
            int hp = g.hp, now = s.clockTime;
            BoardSimulator.Apply(s, KMv(P2, 5, 1, 3, 1));
            Check(g.hp == hp - 1 && g.stuckUntil == now + 10 * Sec, $"落とし穴（巨人・合戦将棋型）: 1 ダメージで、10 秒動けない（{g.stuckUntil - now} tick）");
            BoardSimulator.Advance(s, 9 * Sec);
            Check(g.stuckUntil > 0 && !BoardSimulator.CanApply(s, KMv(P2, g.x, g.y, g.x - 1, g.y)), "落とし穴（巨人・合戦将棋型）: 9 秒ではまだ動けない");
            BoardSimulator.Advance(s, 1 * Sec + 1);
            Check(g.stuckUntil == 0, "落とし穴（巨人・合戦将棋型）: 10 秒で抜け出す");
        }
    }

    static void TestPitfallBoss()
    {
        // 赤鬼王が踏む：1 ダメージ・10 秒動けない・穴は閉じる。その間は攻撃もしない
        BoardSnapshot s = Raid();
        MatchSquare foot = new MatchSquare(s.boss.x, s.boss.y);
        s.Cell(foot.x, foot.y).trap = 0;
        int hp = s.boss.hp;
        List<BossEvent> ev = AdvanceEv(s, 1);
        BossEvent stun = ev.Find(e => e.Type == BossEventType.Stunned);
        Check(s.boss.hp == hp - 1 && !s.Cell(foot.x, foot.y).HasTrap && s.boss.ai.phase == BossAiState.Stunned, $"落とし穴（ボス）: 1 ダメージで動けなくなる（{s.boss.hp}）");
        Check(stun != null && stun.Sec == 10f && stun.Text == PitfallRules.StuckText, "落とし穴（ボス）: 10 秒間（通知）");
        int x = s.boss.x, y = s.boss.y;
        ev = AdvanceEv(s, 10 * Sec - 2);
        Check(s.boss.ai.phase == BossAiState.Stunned && s.boss.x == x && s.boss.y == y && !ev.Exists(e => e.Type == BossEventType.Telegraph || e.Type == BossEventType.Attack), "落とし穴（ボス）: 10 秒間は動かず、攻撃もしない");
        BoardSimulator.Advance(s, 3);
        Check(s.boss.ai.phase != BossAiState.Stunned, "落とし穴（ボス）: 10 秒たつと動き出す");
        // 飛んでいるボスは落ちない
        Check(BossDefs.Hiryu.Floats && !BossDefs.Akaoni.Floats && !BossDefs.Daishogun.Floats, "落とし穴（ボス）: 飛竜は飛んでいる");
    }

    static void TestCounterNew()
    {
        foreach (bool realtime in new[] { false, true })
        {
            string label = realtime ? "カウンター（合戦将棋型）" : "カウンター（本将棋型）";
            BoardSnapshot s = BattleBoard(realtime);
            SnapshotPiece king = KingOf(s, P1);
            int until = realtime ? s.clockTime + 3 * Sec : s.turnNumber + 1;
            Check(BoardSimulator.Apply(s, Own(Mg("Counter", (1, 4)), P1)) && king.counterUntil == until, $"{label}: 続く長さ（{king.counterUntil}）");
            Check(!king.counter, $"{label}: 前の決まりのカウンターは付かない");
            // 近くの駒の攻撃：無効化して、攻撃した駒を倒す。カウンターは残る
            SnapshotPiece g = Put(s, PieceType.GoldGeneral, P2, 2, 4);
            BoardSimulator.Apply(s, KMv(P2, 2, 4, 1, 4));
            Check(!s.gameOver && s.At(1, 4) == king && !s.Contains(g), $"{label}: 攻撃を無効化して、攻撃した駒を倒す");
            Check(s.players[0].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)] == 1, $"{label}: 倒した駒は取った扱い");
            if (realtime)
            {
                Check(king.counterUntil == until, $"{label}: 1 回では終わらない");
                BoardSimulator.Advance(s, 3 * Sec - 1);
                Check(king.counterUntil > 0, $"{label}: 3 秒たつまで続く");
                BoardSimulator.Advance(s, 1);
                Check(king.counterUntil == 0, $"{label}: 3 秒で終わる");
            }
            else Check(king.counterUntil == 0 && s.Current == P1, $"{label}: 次の自分の手番で終わる");
        }
        // 1.5 倍（切り上げて 2）：巨人の HP が 2 減る。盾は減らない
        {
            BoardSnapshot s = BattleBoard(true);
            SnapshotPiece king = KingOf(s, P1);
            king.shield = true;
            king.counterUntil = s.clockTime + 3 * Sec;
            SnapshotPiece g = PutGiant(s, P2, 3, 4);
            int hp = g.hp;
            BoardSimulator.Apply(s, KMv(P2, 3, 4, 1, 4));
            Check(CounterRules.DamageRate == 1.5f && CounterRules.Damage == 2 && g.hp == hp - 2 && king.shield, $"カウンター: 1.5 倍（2）で反撃し、盾は減らない（HP {hp} → {g.hp}）");
        }
        // 遠距離（狙撃・弓矢）と範囲（隕石）は、無効化するだけ
        {
            BoardSnapshot s = BattleBoard(false, P2);
            SnapshotPiece king = KingOf(s, P1);
            king.counterUntil = s.turnNumber + 1;
            Check(BoardSimulator.CanApply(s, Own(Mg("Bow", (7, 4)), P2)) == false, "カウンター: 弓矢は王将を狙えない（今までどおり）");
            foreach (string id in new[] { "bow", "skyBow", "moonRay", MinionRules.GunshotAttackId, BossAttacks.BurnId }) Check(!CounterRules.CanStrikeBack(id, false) && !CounterRules.CanStrikeBack(id, true), $"カウンター: {id} には反撃しない");
            foreach (string id in new[] { "sweep", "smash", "rampage", MinionRules.AttackId }) Check(CounterRules.CanStrikeBack(id, id == MinionRules.AttackId), $"カウンター: {id} には反撃する");
        }
        // 炎上と落とし穴は防げない
        {
            BoardSnapshot s = BattleBoard(false);
            KingOf(s, P1).counterUntil = s.turnNumber + 1;
            s.Cell(2, 4).trap = 1;
            BoardSimulator.Apply(s, Mv(1, 4, 2, 4));
            Check(s.gameOver && s.winner == (int)P2, "カウンター: 落とし穴には落ちる");
        }
        // 王手・詰みの判定：カウンター状態の王将は取られない
        {
            BoardSnapshot s = BattleBoard(false, P2);
            Put(s, PieceType.Rook, P2, 5, 4);
            Check(SnapshotRules.IsInCheck(s, P1), "カウンター: 飛車の前は王手");
            KingOf(s, P1).counterUntil = s.turnNumber + 1;
            Check(!SnapshotRules.IsInCheck(s, P1), "カウンター: その間は王手ではない");
        }
    }

    static void TestCounterBoss()
    {
        // ボスのなぎ払い：被弾せず、ボスに 2 ダメージ
        using (Fixed("sweep"))
        using (SweepSides(FrontOnly))
        {
            BoardSnapshot s = RaidWith((PieceType.King, 4, 3));
            SnapshotPiece king = KingOf(s, P1);
            int hp = s.boss.hp, tries = 0;
            List<BossEvent> hits = new List<BossEvent>();
            while (hits.Count == 0 && tries++ < 20 * Sec)
            {
                king.counterUntil = s.clockTime + 3 * Sec;
                hits = AdvanceEv(s, 1).FindAll(e => e.Type == BossEventType.HitPiece);
            }
            Check(hits.Count == 1 && hits[0].Result == BossEvent.Countered && s.raid.kingHits == 0, $"カウンター（ボス）: なぎ払いを無効化する（{hits.Count}・被弾 {s.raid.kingHits}）");
            Check(s.boss.hp == hp - 2, $"カウンター（ボス）: ボスに 2 ダメージ（{hp} → {s.boss.hp}）");
        }
        // 小赤鬼の攻撃：無効化して、小赤鬼を倒す（ボスは減らない）
        {
            BoardSnapshot s = RaidWith((PieceType.King, 4, 6));
            FreezeAi(s);
            SnapshotPiece king = KingOf(s, P1), oni = SpawnP(s, 4, 5);
            int hp = s.boss.hp;
            for (int i = 0; i < 20 * Sec && s.Contains(oni); i++)
            {
                king.counterUntil = s.clockTime + 3 * Sec;
                BoardSimulator.Advance(s, 1);
            }
            Check(!s.Contains(oni) && s.raid.kingHits == 0 && s.boss.hp == hp, $"カウンター（手下）: 小赤鬼に反撃して倒す（被弾 {s.raid.kingHits}）");
        }
        // 炎上マス：カウンター中でも HP が減る
        {
            BoardSnapshot s = RaidWith((PieceType.King, 4, 6));
            FreezeAi(s);
            KingOf(s, P1).counterUntil = s.clockTime + 3 * Sec;
            SnapshotCell c = PCell(s, 4, 5);
            c.state = CellState.Burning;
            c.burnUntil = s.clockTime + 100 * Sec;
            BoardSimulator.Apply(s, PMove(s, 4, 6, 4, 5));
            Check(s.raid.kingHits == 1, $"カウンター（ボス）: 炎上は防げない（被弾 {s.raid.kingHits}）");
        }
    }

    static void TestPhalanxKassen()
    {
        // 前へ攻撃：横 3 マスの敵を全部倒す。盾が割れると終わる
        {
            BoardSnapshot s = BattleBoard(true);
            SnapshotPiece king = KingOf(s, P1);
            king.shield = king.phalanx = true;
            foreach (int y in new[] { 3, 4, 5 }) Put(s, PieceType.Pawn, P2, 2, y);
            SnapshotPiece back = Put(s, PieceType.Pawn, P2, 3, 4);
            Check(BoardSimulator.Apply(s, KMv(P1, 1, 4, 2, 4)), "ファランクス（合戦将棋型）: 攻撃する");
            Check(s.At(2, 3) == null && s.At(2, 5) == null && s.At(2, 4) == king && s.Contains(back), "ファランクス（合戦将棋型）: 横 3 マス・縦 1 マスに当たる");
        }
        // 2 倍：巨人の HP が 2 減る。壁の耐久も 2 減る
        {
            BoardSnapshot s = BattleBoard(true);
            SnapshotPiece king = KingOf(s, P1);
            king.shield = king.phalanx = true;
            SnapshotPiece g = PutGiant(s, P2, 3, 4);
            int hp = g.hp;
            BoardSimulator.Apply(s, KMv(P1, 1, 4, 2, 4));
            Check(g.hp == hp - 2 && s.At(1, 4) == king, $"ファランクス（合戦将棋型）: 巨人に 2 ダメージ・王将は元のマス（HP {hp} → {g.hp}）");
        }
        // ボスに 2 倍・間隔は半分
        {
            int normal = 0, bash = 0, cdNormal = 0, cdBash = 0;
            foreach (bool on in new[] { false, true })
            {
                BoardSnapshot s = RaidWith((PieceType.King, 4, 3));
                FreezeAi(s);
                SnapshotPiece king = KingOf(s, P1);
                king.shield = true;
                king.phalanx = on;
                int hp = s.boss.hp, now = s.clockTime;
                Check(BoardSimulator.Apply(s, PMove(s, 4, 3, 4, 2)), "ファランクス（ボス）: 攻撃する");
                if (on) { bash = hp - s.boss.hp; cdBash = king.cooldownUntil - now; }
                else { normal = hp - s.boss.hp; cdNormal = king.cooldownUntil - now; }
            }
            Check(normal > 0 && bash == normal * 2, $"ファランクス（ボス）: ダメージ 2 倍（{normal} → {bash}）");
            Check(cdNormal == 10 && cdBash == 5, $"ファランクス（ボス）: 攻撃の間隔が半分（{cdNormal} → {cdBash} tick）");
        }
        // 行き先が空いていて、横のマスだけに敵がいる：攻撃しながら進む手（bash）と、ただ進む手が選べる
        {
            BoardSnapshot s = BattleBoard(true);
            SnapshotPiece king = KingOf(s, P1);
            king.shield = king.phalanx = true;
            SnapshotPiece side = Put(s, PieceType.Pawn, P2, 2, 5);
            BoardSnapshot walk = s.Clone();
            MatchAction bash = Own(MatchAction.Move(new Vector2Int(1, 4), new Vector2Int(2, 4), false, true), P1);
            Check(BoardSimulator.LegalActions(s, P1).Any(a => a.bash && a.to == new MatchSquare(2, 4)), "ファランクス（合戦将棋型）: 横の敵を攻撃しながら進む手がある");
            Check(BoardSimulator.Apply(s, bash) && !s.Contains(side) && king.x == 2, "ファランクス（合戦将棋型）: 横の敵を倒して進む");
            Check(BoardSimulator.Apply(walk, KMv(P1, 1, 4, 2, 4)) && walk.At(2, 5) != null, "ファランクス（合戦将棋型）: 攻撃のボタンを押さなければ、進むだけ");
            BoardSnapshot plain = BattleBoard(true);
            Check(!BoardSimulator.CanApply(plain, bash), "ファランクス（合戦将棋型）: ファランクスでなければ選べない");
            // 斜め：角を囲む 3 マス
            BoardSnapshot d = BattleBoard(true);
            KingOf(d, P1).shield = KingOf(d, P1).phalanx = true;
            foreach ((int x, int y) in new[] { (2, 5), (2, 4), (1, 5) }) Put(d, PieceType.Pawn, P2, x, y);
            BoardSimulator.Apply(d, KMv(P1, 1, 4, 2, 5));
            Check(d.pieces.Count(p => p.type == PieceType.Pawn) == 0 && KingOf(d, P1).y == 5, "ファランクス（合戦将棋型）: 斜めは角を囲む 3 マス");
        }
        // 自動では動かない
        {
            BoardSnapshot s = BattleBoard(true);
            KingOf(s, P1).shield = KingOf(s, P1).phalanx = true;
            BoardSimulator.Advance(s, 10 * Sec);
            Check(KingOf(s, P1).x == 1, "ファランクス（合戦将棋型）: 自動では動かない");
        }
        // 盾が割れると終わる
        {
            BoardSnapshot s = BattleBoard(true);
            SnapshotPiece king = KingOf(s, P1);
            king.shield = king.phalanx = true;
            Put(s, PieceType.GoldGeneral, P2, 2, 4);
            BoardSimulator.Apply(s, KMv(P2, 2, 4, 1, 4));
            Check(!king.shield && !king.phalanx && !s.gameOver, "ファランクス: 盾が割れると終わる");
        }
    }

    static void TestPhalanxHonshogi()
    {
        // かけた手番の終わりから、毎ターン相手の王将へ 1 マス進む
        BoardSnapshot s = BattleBoard(false);
        SnapshotPiece king = KingOf(s, P1), other = KingOf(s, P2);
        king.shield = true;
        BoardSimulator.Apply(s, Mg("Phalanx", (1, 4)));
        Check(king.x == 2 && king.y == 4 && s.Current == P2, $"ファランクス（本将棋型）: 相手の王将へ 1 マス進む（{king.x}, {king.y}）");
        BoardSimulator.Apply(s, Mv(7, 4, 7, 5));
        Put(s, PieceType.Lance, P1, 0, 0);
        BoardSimulator.Apply(s, Mv(0, 0, 1, 0));
        Check(king.x == 3 && Math.Max(Math.Abs(king.x - other.x), Math.Abs(king.y - other.y)) == 4, $"ファランクス（本将棋型）: ほかの手を指しても、毎ターン近づく（{king.x}, {king.y}）");
        // 正面の 3 マス
        {
            BoardSnapshot t = BattleBoard(false);
            SnapshotPiece k = KingOf(t, P1);
            k.shield = true;
            foreach (int y in new[] { 3, 4, 5 }) Put(t, PieceType.Pawn, P2, 3, y);
            BoardSimulator.Apply(t, Mg("Phalanx", (1, 4)));
            Check(k.x == 2 && !new[] { 3, 4, 5 }.Any(y => t.At(3, y) != null), "ファランクス（本将棋型）: 進んだ先で、前の横 3 マスを攻撃する");
        }
        // 塞がっていれば、その場で攻撃する・巨人に 2 ダメージ
        {
            BoardSnapshot t = BattleBoard(false);
            SnapshotPiece k = KingOf(t, P1);
            k.shield = true;
            SnapshotPiece g = PutGiant(t, P2, 3, 4);
            int hp = g.hp;
            BoardSimulator.Apply(t, Mg("Phalanx", (1, 4)));
            Check(k.x == 1 && g.hp == hp - 2, $"ファランクス（本将棋型）: 塞がっていれば進まず、2 倍で攻撃する（HP {hp} → {g.hp}）");
        }
        // 相手の王将の隣まで来たら、王将を攻撃する
        {
            BoardSnapshot t = BattleBoard(false);
            SnapshotPiece k = KingOf(t, P1);
            t.MovePiece(k, 5, 4);
            k.shield = true;
            BoardSimulator.Apply(t, Mg("Phalanx", (5, 4)));
            Check(t.gameOver && t.winner == (int)P1, "ファランクス（本将棋型）: 相手の王将を攻撃して勝つ");
        }
        // 炎上・落とし穴のマスには自分から入らない
        {
            BoardSnapshot t = BattleBoard(false);
            SnapshotPiece k = KingOf(t, P1);
            k.shield = true;
            foreach (int y in new[] { 3, 4, 5 }) t.Cell(2, y).trap = 1;
            BoardSimulator.Apply(t, Mg("Phalanx", (1, 4)));
            Check(t.Contains(k) && !t.gameOver && k.x == 1, "ファランクス（本将棋型）: 落とし穴には入らない");
        }
    }

    // 期限つきの状態は、スナップショットの JSON でも残る
    static void TestBattleMagicJson()
    {
        BoardSnapshot s = BattleBoard(true);
        SnapshotPiece king = KingOf(s, P1);
        king.counterUntil = 77;
        PutGiant(s, P2, 4, 1).stuckUntil = 88;
        BoardSnapshot c = s.Clone();
        Check(KingOf(c, P1).counterUntil == 77 && c.pieces.Exists(p => p.stuckUntil == 88), "3 つの魔法: 写しにも期限が残る");
        king.counterUntil = 0;
        Check(s.Diff(c).Count == 1, "3 つの魔法: カウンター状態は別の局面");
    }

    // 3 つの魔法を入れた編成で、合法手だけで指し続けても盤が壊れない（両方の戦闘型・討伐任務も）
    static void TestBattleMagicPlayouts(int games, System.Random r)
    {
        string[] deck = { "Pitfall", "Counter", "Shield", "Phalanx", "TimeStop" };
        Dictionary<string, int> used = BattleMagics.ToDictionary(id => id, id => 0);
        int bashes = 0;
        for (int g = 0; g < games; g++)
        {
            bool realtime = g % 3 != 0, raid = g % 3 == 2;
            BoardSnapshot s = raid ? Raid(null, (uint)(g + 1), null, deck) : realtime ? Versus(Kassen((uint)(g + 1), deck, deck)) : Versus(Known(Initial(), deck, deck, (uint)(g + 1)));
            for (int i = 0; i < 160 && !s.gameOver; i++)
            {
                s.players[0].energy = Math.Max(s.players[0].energy, 12);
                s.players[1].energy = Math.Max(s.players[1].energy, 12);
                PlayerType side = realtime ? (raid || r.Next(2) == 0 ? P1 : P2) : s.Current;
                List<MatchAction> legal = BoardSimulator.LegalActions(s, side);
                List<MatchAction> magic = legal.FindAll(a => a.type == MatchActionType.Magic && a.skill != "TimeStop");
                List<MatchAction> from = magic.Count > 0 && r.Next(4) == 0 ? magic : legal;
                if (from == magic)
                {
                    List<string> ids = magic.Select(a => a.skill).Distinct().ToList(); // 落とし穴は置けるマスが多いので、先に魔法を選ぶ
                    string id = ids[r.Next(ids.Count)];
                    from = magic.FindAll(a => a.skill == id);
                }
                else if (legal.Exists(a => a.bash) && r.Next(3) == 0) from = legal.FindAll(a => a.bash);
                if (from.Count > 0)
                {
                    MatchAction a = from[r.Next(from.Count)];
                    if (!Check2(BoardSimulator.Apply(s, a), $"3 つの魔法の対局 {g}: 合法手が通らない（{a}）")) return;
                    if (a.skill != null && used.ContainsKey(a.skill)) used[a.skill]++;
                    if (a.bash) bashes++;
                }
                if (realtime) BoardSimulator.Advance(s, 1 + r.Next(10));
                foreach (SnapshotPiece p in s.pieces)
                {
                    if (s.At(p.x, p.y) != p) { Check(false, $"3 つの魔法の対局 {g}: 駒と盤がずれた（{p.type} {p.x}, {p.y}）"); return; }
                    if (p.phalanx && !p.shield) { Check(false, $"3 つの魔法の対局 {g}: 盾がないのにファランクス状態"); return; }
                }
            }
        }
        Check(used.Values.All(n => n > 0), $"3 つの魔法の対局: どれも使われた（{string.Join("・", used.Select(u => $"{u.Key} {u.Value}"))}・横への攻撃 {bashes}）");
        Log($"battle magic playouts: {games} 局・{string.Join("・", used.Select(u => $"{u.Key} {u.Value}"))}・横への攻撃 {bashes}");
    }

    static bool Check2(bool ok, string msg)
    {
        Check(ok, msg);
        return ok;
    }
}

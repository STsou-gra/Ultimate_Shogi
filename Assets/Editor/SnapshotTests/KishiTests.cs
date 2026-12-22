// 討伐任務の棋士戦（本将棋型のボス。GameModes.ShogiRaid・BossDefs.Kishi・Cpu/KishiSearch.cs）のテスト
//  ・モードの決まり：先手は取った駒が持ち駒にならない・錬成はレシピ（NORMAL の錬成駒）があるときだけ・手番の始めのエナジー +3・敵陣への打ち込みの禁止がない・魔法は討伐任務の分だけ
//  ・棋士の思考：1 手詰みを指す・王手を放置した王将を取る・選ぶ手はいつも合法手・二歩／打ち歩詰め／行き所のない駒を指さない・マスの効果を守る
//  ・本将棋の初期配置（先手は王将だけ）から棋士が指し続けて、王将だけで逃げる相手を詰ます
using System;
using System.Collections.Generic;
using System.Linq;

static partial class SnapshotSuite
{
    static void TestKishi()
    {
        TestKishiDefs();
        TestKishiModeRules();
        TestKishiMateInOne();
        TestKishiTakesKing();
        TestKishiRandomLegal(new System.Random(41), 150);
        TestKishiSelfPlay();
        TestKishiJitter();
        TestKishiLevels();
        TestKishiReinforce();
        WithoutShieldCooldown(TestKishiReadShield);     // 張り直しの読み・千日手は、すぐ張り直せるルールで確かめる
        WithoutShieldCooldown(TestKishiAttacksShield);
        WithoutShieldCooldown(TestKishiShieldThinkTime);
        TestKishiShieldThinkTime();
        TestKishiShieldCooldown();
        TestKishiShieldGuard();
    }

    // 盾と王手・詰み：盾の王将は王手ではない（詰みもない）。盾がなければ王手（エナジーに関係なく警告は出る）で、
    // 逃げ場がなくても使える魔法があれば詰みにせず手番を渡す。使える魔法がなければ今までどおり詰み
    static void TestKishiShieldGuard()
    {
        // TestKishiMateInOne と同じ形：棋士が 5八に金を打つと、先手の王将に逃げ場がない
        BoardSnapshot Mated(string mode, bool shielded, bool hasShieldMagic)
        {
            BoardSnapshot s = KishiEmpty(P2);
            s.mode = mode;
            SnapshotPiece king = Put(s, PieceType.King, P1, 0, 4);
            king.shield = shielded;
            Put(s, PieceType.King, P2, 8, 4);
            Put(s, PieceType.Pawn, P2, 2, 4);
            Put(s, PieceType.Rook, P2, 7, 7);
            s.players[1].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)] = 1;
            s.players[0].energy = 0;
            if (hasShieldMagic) s.players[0].skills.Add(new SnapshotSkill { id = "Shield", kind = MagicKind.Shield, cost = 3, endsTurn = true });
            BoardSimulator.Apply(s, MatchAction.Drop(PieceType.GoldGeneral, new UnityEngine.Vector2Int(1, 4)));
            return s;
        }

        // 盾のない王将：王手。NORMAL は手番の始めの +3 で盾（3）を張れるので、詰みにせず先手の手番
        BoardSnapshot a = Mated(GameModes.ShogiRaid.Id, false, true);
        Check(!a.gameOver && a.Current == P1 && SnapshotRules.IsInCheck(a, P1), "盾と詰み: 逃げ場がなくても盾を張れれば、王手のまま先手の手番");
        Check(BoardSimulator.CanGuardByMagic(a, P1) && !BoardSimulator.CanGuardByMagic(a, P2), "盾と詰み: 魔法で守れるのは棋士戦のプレイヤーだけ");
        Check(BoardSimulator.Apply(a, MatchAction.Magic("Shield", new[] { new UnityEngine.Vector2Int(0, 4) })), "盾と詰み: 王将に盾を張れる");
        Check(!SnapshotRules.IsInCheck(a, P1) && a.Current == P2, "盾と詰み: 盾を張った王将は王手ではない");
        // 棋士が金で王将を取ろうとしても盾が防ぐ（金は跳ね返る）。割れた盾は 3 ターン張り直せないので、逃げ場がなければ詰み
        Check(BoardSimulator.Apply(a, MatchAction.Move(new UnityEngine.Vector2Int(1, 4), new UnityEngine.Vector2Int(0, 4), false)), "盾と詰み: 棋士が王将を取りに来る");
        Check(a.At(0, 4) != null && a.At(0, 4).type == PieceType.King && !a.At(0, 4).shield, "盾と詰み: 盾が取りを防いで割れ、王将は残る");
        Check(a.gameOver && a.winner == (int)P2, "盾と詰み: 盾が割れて張り直せず、逃げ場もなければ詰み");

        // 盾を張ってある王将：エナジーも魔法もなくても王手ではなく、詰みにならない
        BoardSnapshot b = Mated(GameModes.ShogiRaid.Id, true, false);
        Check(!b.gameOver && b.Current == P1 && !SnapshotRules.IsInCheck(b, P1), "盾と詰み: 盾の王将は逃げ場がなくても王手・詰みではない");

        // HARD は +2 で盾（3）に足りない：使える魔法がないので今までどおり詰み
        BoardSnapshot c = Mated(GameModes.ShogiRaidHard.Id, false, true);
        Check(c.gameOver && c.winner == (int)P2, "盾と詰み: 使える魔法がなければ詰み");
        // 魔法を編成していなければ詰み
        BoardSnapshot d = Mated(GameModes.ShogiRaid.Id, false, false);
        Check(d.gameOver && d.winner == (int)P2, "盾と詰み: 魔法がなければ詰み");

        // 打ち歩詰め：盾の王将の前に歩を打っても王手ではないので、打ち歩詰めにならない
        BoardSnapshot u = KishiEmpty(P2);
        SnapshotPiece uk = Put(u, PieceType.King, P1, 0, 4);
        Put(u, PieceType.King, P2, 8, 8);
        Put(u, PieceType.GoldGeneral, P2, 2, 4);
        Put(u, PieceType.GoldGeneral, P2, 1, 2);
        Put(u, PieceType.GoldGeneral, P2, 1, 6);
        u.players[1].hand[BoardSnapshot.HandIndex(PieceType.Pawn)] = 1;
        Check(SnapshotRules.IsUchifuzume(u, P2, 1, 4), "盾と詰み: 盾がなければ打ち歩詰め");
        uk.shield = true;
        Check(!SnapshotRules.IsUchifuzume(u, P2, 1, 4), "盾と詰み: 盾の王将には打ち歩詰めにならない");
    }

    // 難易度（KishiLevels）：モードの定義・棋士戦の編成
    static void TestKishiLevels()
    {
        Check(GameModes.ShogiRaidOf(KishiLevels.Normal) == GameModes.ShogiRaid && GameModes.ShogiRaidOf(KishiLevels.Hard) == GameModes.ShogiRaidHard
              && GameModes.ShogiRaidOf(KishiLevels.ExHard) == GameModes.ShogiRaidExHard && GameModes.ShogiRaidOf(99) == GameModes.ShogiRaidExHard
              && GameModes.ShogiRaidOf(-1) == GameModes.ShogiRaid, "難易度: 難易度からモードを引ける（範囲の外は端）");
        Check(GameModes.ById("shogiRaid") == GameModes.ShogiRaid && GameModes.ById("shogiRaidHard") == GameModes.ShogiRaidHard
              && GameModes.ById("shogiRaidExHard") == GameModes.ShogiRaidExHard, "難易度: Id で引ける（NORMAL は今までの Id）");
        Check(GameModes.IsShogiRaidId("shogiRaid") && GameModes.IsShogiRaidId("shogiRaidExHard") && !GameModes.IsShogiRaidId("bossRaid")
              && !GameModes.IsShogiRaidId("versus") && !GameModes.IsShogiRaidId(null), "難易度: 棋士戦の Id か");
        Check(GameModes.ShogiRaid.TurnEnergy(P1) == 3 && GameModes.ShogiRaidHard.TurnEnergy(P1) == 2 && GameModes.ShogiRaidExHard.TurnEnergy(P1) == 1
              && GameModes.ShogiRaidExHard.TurnEnergy(P2) == MatchConfig.PointsPerTurn, "難易度: プレイヤーの手番のエナジーは NORMAL +3・HARD +2・EX-HARD +1");
        Check(GameModes.ShogiRaid.KishiReinforceEvery == 0 && GameModes.ShogiRaidHard.KishiReinforceEvery == 0
              && GameModes.ShogiRaidExHard.KishiReinforceEvery == 5, "難易度: 援軍は EX-HARD だけ（5 ターンごと）");
        Check(KishiLevels.Label(0) == "NORMAL" && KishiLevels.Label(1) == "HARD" && KishiLevels.Label(2) == "EX-HARD", "難易度: 名前");

        RaidFormation f = RaidRules.KishiFormation(new[] { PieceType.Gunpowder, PieceType.King, PieceType.Gunpowder, PieceType.Bird, PieceType.Kooni });
        Check(f.pieces.Count == 1 && f.pieces[0].type == PieceType.King && f.forgePicks.Count == 2
              && f.forgePicks[0] == PieceType.Gunpowder && f.forgePicks[1] == PieceType.Bird, $"棋士戦の編成: 錬成駒は選べる種類だけ・1 回ずつ（{string.Join(",", f.forgePicks)}）");
        Check(RaidRules.IsSoloKingFormation(RaidRules.KishiFormation(null)), "棋士戦の編成: 錬成駒なしは王将 1 枚だけ");
    }

    // EX-HARD の援軍：5 ターンごとに棋士は駒を 1 枚もらい、ふだんの手とは別に、王手にならないマスへ打つ
    static void TestKishiReinforce()
    {
        BoardSnapshot Start(string mode, int turn)
        {
            BoardSnapshot s = KishiEmpty(P1);
            s.mode = mode;
            s.turnNumber = turn;
            s.rngSeed = 12345;
            s.rngState = 12345;
            Put(s, PieceType.King, P1, 0, 4);
            Put(s, PieceType.King, P2, 8, 4);
            Put(s, PieceType.Pawn, P2, 6, 0);
            return s;
        }
        MatchAction kingStep = MatchAction.Move(new MatchSquare(0, 4), new MatchSquare(0, 3), false);

        BoardSnapshot s = Start(GameModes.ShogiRaidExHard.Id, 5);
        Check(BoardSimulator.Apply(s, kingStep) && s.Current == P2, "援軍: 先手が指して棋士の手番");
        Check(s.reinforce >= 0 && s.extraTurn, $"援軍: 第 5 ターンの棋士の手番の始めに援軍が来る（{s.reinforce}）");
        if (s.reinforce < 0) return;
        PieceType rt = (PieceType)s.reinforce;
        Check(System.Array.IndexOf(BoardSimulator.ReinforceTypes, rt) >= 0 && s.HandCount(P2, rt) == 1, $"援軍: ふつうの駒が 1 枚、持ち駒に入る（{rt}）");

        List<MatchAction> legal = BoardSimulator.LegalActions(s, P2);
        Check(legal.Count > 0 && legal.TrueForAll(a => a.type == MatchActionType.Drop && a.piece == rt), $"援軍: 打つまでは援軍の駒を打つ手だけ（{legal.Count} 手）");
        Check(legal.TrueForAll(a => !SnapshotRules.DropGivesCheck(s, P2, rt, a.to.x, a.to.y)), "援軍: 王手になるマスには打てない");
        Check(!BoardSimulator.CanApply(s, MatchAction.Move(new MatchSquare(8, 4), new MatchSquare(7, 4), false)), "援軍: 打つ前に駒は動かせない");

        // 同じ乱数なら同じ駒（GameSystem と同じ順に引く）
        BoardSnapshot again = Start(GameModes.ShogiRaidExHard.Id, 5);
        BoardSimulator.Apply(again, kingStep);
        Check(again.reinforce == s.reinforce && again.rngState == s.rngState, "援軍: 同じ乱数の状態なら同じ駒");

        // 棋士の探索は、援軍の駒を打つ手から選ぶ
        MatchAction pick = KishiSearch.Choose(s, new KishiSearch.Options { TimeLimitMs = 60000, MaxDepth = 2 }, legal);
        Check(pick != null && pick.type == MatchActionType.Drop && pick.piece == rt, $"援軍: 棋士は援軍の駒を打つ（{pick}）");

        MatchAction drop = pick ?? legal[0];
        Check(BoardSimulator.Apply(s, drop) && s.Current == P2 && s.reinforce == -1 && !s.extraTurn, "援軍: 打ったあとも棋士の手番が続く");
        Check(BoardSimulator.Apply(s, MatchAction.Move(new MatchSquare(8, 4), new MatchSquare(7, 4), false)) && s.Current == P1, "援軍: ふだんの 1 手のあとに先手の番");

        // 援軍の来ないターン・ほかの難易度
        BoardSnapshot t4 = Start(GameModes.ShogiRaidExHard.Id, 4);
        BoardSimulator.Apply(t4, kingStep);
        Check(t4.reinforce == -1 && !t4.extraTurn, "援軍: 第 4 ターンは来ない");
        BoardSnapshot hard = Start(GameModes.ShogiRaidHard.Id, 5);
        BoardSimulator.Apply(hard, kingStep);
        Check(hard.reinforce == -1 && !hard.extraTurn, "援軍: HARD には来ない");
        Check(BoardSimulator.TurnsUntilReinforce(GameModes.ShogiRaidExHard, 3) == 2 && BoardSimulator.TurnsUntilReinforce(GameModes.ShogiRaidExHard, 5) == 0
              && BoardSimulator.TurnsUntilReinforce(GameModes.ShogiRaid, 3) == -1, "援軍: 次の援軍までのターン数");

        // 王手になる打ち：先手の王将（5九 = (0, 4)）の前の金・筋の通った飛車
        BoardSnapshot c = Start(GameModes.ShogiRaidExHard.Id, 5);
        Check(SnapshotRules.DropGivesCheck(c, P2, PieceType.GoldGeneral, 1, 4) && !BoardSimulator.CanReinforceDropTo(c, PieceType.GoldGeneral, 1, 4), "援軍: 王将の前の金は王手なので打てない");
        Check(SnapshotRules.DropGivesCheck(c, P2, PieceType.Rook, 5, 4) && !SnapshotRules.DropGivesCheck(c, P2, PieceType.Rook, 5, 5), "援軍: 筋の通った飛車は王手・ずれていれば王手でない");
        Put(c, PieceType.Pawn, P2, 3, 4);
        Check(!SnapshotRules.DropGivesCheck(c, P2, PieceType.Rook, 5, 4), "援軍: 間に駒があれば飛車は王手でない");
    }

    // 王将の盾の張り直しの制限（GameModeDef.KingShieldCooldown）をなくして test を動かす
    static void WithoutShieldCooldown(Action test)
    {
        GameModeDef[] modes = { GameModes.ShogiRaid, GameModes.ShogiRaidHard, GameModes.ShogiRaidExHard };
        int[] before = modes.Select(m => m.KingShieldCooldown).ToArray();
        try
        {
            foreach (GameModeDef m in modes) m.KingShieldCooldown = 0;
            test();
        }
        finally
        {
            for (int i = 0; i < modes.Length; i++) modes[i].KingShieldCooldown = before[i];
        }
    }

    // 王将の盾が割れたら、そのあと 3 ターンは王将に張り直せない（棋士戦のどの難易度でも。盾は王将だけにかかるので、ほかの駒にも張れない）
    static void TestKishiShieldCooldown()
    {
        MatchAction Shield(int x, int y) => MatchAction.Magic("Shield", new[] { new UnityEngine.Vector2Int(x, y) });
        MatchAction Go(int x, int y, int tx, int ty) => MatchAction.Move(new MatchSquare(x, y), new MatchSquare(tx, ty), false);
        Check(GameModes.ShogiRaid.KingShieldCooldown == 3 && GameModes.ShogiRaidHard.KingShieldCooldown == 3 && GameModes.ShogiRaidExHard.KingShieldCooldown == 3
              && GameModes.Versus.KingShieldCooldown == 0 && GameModes.BossRaid.KingShieldCooldown == 0, "盾の制限: 棋士戦だけ 3 ターン");

        // 棋士の飛車が盾の王将を攻撃して、盾が割れる
        BoardSnapshot Broken(string mode, bool hasGold = true)
        {
            BoardSnapshot s = KishiEmpty(P2);
            s.mode = mode;
            Put(s, PieceType.King, P1, 0, 4).shield = true;
            if (hasGold) Put(s, PieceType.GoldGeneral, P1, 0, 0);
            Put(s, PieceType.King, P2, 8, 8);
            Put(s, PieceType.Rook, P2, 5, 4);
            s.players[0].energy = 30;
            s.players[0].skills.Add(new SnapshotSkill { id = "Shield", kind = MagicKind.Shield, cost = 3, endsTurn = true });
            Check(s.KingShieldWait(P1) == 0, $"盾の制限（{mode}）: 割れる前は制限なし");
            Check(BoardSimulator.Apply(s, Go(5, 4, 0, 4)), $"盾の制限（{mode}）: 盾の王将を攻撃できる");
            return s;
        }
        foreach (string mode in new[] { GameModes.ShogiRaid.Id, GameModes.ShogiRaidHard.Id, GameModes.ShogiRaidExHard.Id })
        {
            BoardSnapshot s = Broken(mode);
            int kx = 0, ky = 4;
            for (int left = 3; left >= 1; left--)
            {
                Check(s.Current == P1 && s.KingShieldWait(P1) == left && !BoardSimulator.CanApply(s, Shield(kx, ky)), $"盾の制限（{mode}）: 割れたあと、あと {left} ターンは王将に張れない（{s.KingShieldWait(P1)}）");
                Check(!BoardSimulator.CanApply(s, Shield(0, 0)), $"盾の制限（{mode}）: ほかの駒にも張れない（討伐任務の魔法は王将だけ）");
                BoardSnapshot copy = BoardSnapshot.FromJson(s.ToJson());
                Check(copy.KingShieldWait(P1) == left && s.Diff(copy, true).Count == 0, $"盾の制限（{mode}）: 局面の書き出しで残りターンが変わらない");
                int ny = left == 2 ? 2 : 3; // 飛車の筋から離れて 1 マスずつ動く
                Check(BoardSimulator.Apply(s, Go(kx, ky, kx, ny)), $"盾の制限（{mode}）: 王将を動かす");
                ky = ny;
                Check(BoardSimulator.Apply(s, Go(left % 2 == 1 ? 8 : 7, 8, left % 2 == 1 ? 7 : 8, 8)), $"盾の制限（{mode}）: 棋士の手番");
            }
            Check(s.KingShieldWait(P1) == 0 && BoardSimulator.CanApply(s, Shield(kx, ky)), $"盾の制限（{mode}）: 4 ターン目には張れる");
        }

        // ほかのモードは、割れてもすぐ張り直せる
        BoardSnapshot v = Broken(GameModes.Versus.Id);
        Check(v.KingShieldWait(P1) == 0 && BoardSimulator.CanApply(v, Shield(0, 4)), "盾の制限: 基本対戦は、割れてもすぐ張り直せる");

        // 詰み：エナジーがあっても、盾を張り直せない間は盾で逃れられない
        BoardSnapshot MateShape(bool shielded, int energy)
        {
            BoardSnapshot s = KishiEmpty(P2);
            s.mode = GameModes.ShogiRaidHard.Id;
            Put(s, PieceType.King, P1, 0, 4).shield = shielded;
            Put(s, PieceType.King, P2, 8, 4);
            Put(s, PieceType.Pawn, P2, 2, 4);
            Put(s, PieceType.GoldGeneral, P2, 1, 4);
            Put(s, PieceType.Rook, P2, 7, 7);
            s.players[0].energy = energy;
            s.players[0].skills.Add(new SnapshotSkill { id = "Shield", kind = MagicKind.Shield, cost = 3, endsTurn = true });
            return s;
        }
        BoardSnapshot m = MateShape(true, 30);
        BoardSimulator.Apply(m, Go(1, 4, 0, 4));
        Check(m.gameOver && m.winner == (int)P2, "盾の制限: 盾を割られて逃げ場がなければ、エナジーがあっても詰み");

        // 棋士の読み：エナジーがいくらあっても、盾を割れば張り直せないと読んで攻撃する
        KishiSearch k = new KishiSearch(MateShape(true, 30), new KishiSearch.Options { TimeLimitMs = 60000, MaxDepth = 3, ReadShield = true }, ShogiActions(MateShape(true, 30), P2));
        k.Run();
        Check(k.BestScore > 900000 && k.Result.type == MatchActionType.Move && k.Result.to == new MatchSquare(0, 4), $"盾の制限: 棋士は張り直せないことを読んで、盾を割りにくる（{k.BestScore}・{k.Result}）");
    }

    // 盾の張り直しを読む：1 手詰みの形でも、相手が盾を張り直せるなら詰みとは読まない。エナジーが足りなければ詰みと読む
    static void TestKishiReadShield()
    {
        int Score(string mode, int energy, bool readShield, out MatchAction best)
        {
            BoardSnapshot s = KishiEmpty(P2);
            s.mode = mode;
            Put(s, PieceType.King, P1, 0, 4);
            Put(s, PieceType.King, P2, 8, 4);
            Put(s, PieceType.Pawn, P2, 2, 4);
            Put(s, PieceType.Rook, P2, 7, 7);
            s.players[1].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)] = 1;
            s.players[0].energy = energy;
            s.players[0].skills.Add(new SnapshotSkill { id = "Shield", kind = MagicKind.Shield, cost = 3, endsTurn = true });
            KishiSearch k = new KishiSearch(s, new KishiSearch.Options { TimeLimitMs = 60000, MaxDepth = 4, ReadShield = readShield }, ShogiActions(s, P2));
            k.Run();
            best = k.Result;
            return k.BestScore;
        }
        const int MateLine = 900000;
        int normal = Score(GameModes.ShogiRaid.Id, 0, false, out MatchAction a);
        Check(normal > MateLine, $"盾読み: 読まなければ金打ちで詰みと読む（{normal}・{a}）");
        int endless = Score(GameModes.ShogiRaid.Id, 0, true, out MatchAction b);
        Check(endless < MateLine, $"盾読み: 手番の始めに +3 なら盾（3）を毎ターン張り直せるので、詰みとは読まない（{endless}・{b}）");
        int hard = Score(GameModes.ShogiRaidHard.Id, 0, true, out MatchAction h);
        Check(hard > MateLine, $"盾読み: HARD はエナジー +2 で盾（3）に足りないので、詰みと読む（{hard}・{h}）");
        int hard1 = Score(GameModes.ShogiRaidHard.Id, 1, true, out MatchAction h1);
        Check(hard1 > MateLine && hard1 < hard, $"盾読み: HARD でエナジー 1 なら 1 回は張り直せるので、遠い詰みと読む（{hard1} < {hard}・{h1}）");
        int ex = Score(GameModes.ShogiRaidExHard.Id, 0, true, out MatchAction c);
        Check(ex > MateLine, $"盾読み: EX-HARD はエナジーが +1 で足りないので、詰みと読む（{ex}・{c}）");
        int rich = Score(GameModes.ShogiRaidExHard.Id, 5, true, out MatchAction d);
        // エナジー 5：盾を 2 回張り直せるが、手番の +1 では続かないので、遠い詰み（すぐの詰みより低い評価値）と読む
        Check(rich > MateLine && rich < ex, $"盾読み: EX-HARD はエナジーが尽きるまでの張り直しを読んで、遠い詰みと読む（{rich} < {ex}・{d}）");
    }

    // 盾の王将への攻撃：盾を割って張り直されても、相手のエナジーが減っていれば千日手とは読まず、攻撃を続ける。
    // エナジーが減っていない・同じ局面が 2 回出たときは、今までどおり千日手として避ける
    static void TestKishiAttacksShield()
    {
        // 金が王手をかけていて、盾を割り続ければ詰む形（TestKishiReadShield の金打ちのあと。先手の王将は盾つき）
        BoardSnapshot Position(int energy, bool shielded = true)
        {
            BoardSnapshot s = KishiEmpty(P2);
            s.mode = GameModes.ShogiRaidHard.Id;
            Put(s, PieceType.King, P1, 0, 4).shield = shielded;
            Put(s, PieceType.King, P2, 8, 4);
            Put(s, PieceType.Pawn, P2, 2, 4);
            Put(s, PieceType.GoldGeneral, P2, 1, 4);
            Put(s, PieceType.Rook, P2, 7, 7);
            s.players[0].energy = energy;
            s.players[0].skills.Add(new SnapshotSkill { id = "Shield", kind = MagicKind.Shield, cost = 3, endsTurn = true });
            return s;
        }
        int Score(BoardSnapshot s, KishiSearch.PositionHistory history, KishiSearch.Table table, out MatchAction best)
        {
            KishiSearch k = new KishiSearch(s, new KishiSearch.Options { TimeLimitMs = 60000, MaxDepth = 4, ReadShield = true, History = history, Table = table }, ShogiActions(s, P2));
            k.Run();
            best = k.Result;
            return k.BestScore;
        }
        bool HitsKing(MatchAction a) => a != null && a.type == MatchActionType.Move && a.to == new MatchSquare(0, 4);
        const int MateLine = 900000;

        // エナジー 1：手番の +2 で 1 回だけ張り直せる（残り 0）。もう一度割れば張り直せずに詰む
        int once = Score(Position(1), null, null, out MatchAction a1);
        Check(once > MateLine && HitsKing(a1), $"盾への攻撃: 張り直しをはさんでも、盾を割って詰ます（{once}・{a1}）");

        // 前に同じ配置が出ていても、相手のエナジーが減っていれば攻撃する
        KishiSearch.PositionHistory richer = new KishiSearch.PositionHistory();
        richer.Add(Position(2));
        int again = Score(Position(1), richer, null, out MatchAction a2);
        Check(again > MateLine && HitsKing(a2), $"盾への攻撃: エナジーが減っていれば、同じ配置でも攻撃を続ける（{again}・{a2}）");

        // 張り直したあとの局面が、エナジーが減っていない・もう 2 回出ているなら、千日手として読む
        KishiSearch.PositionHistory same = new KishiSearch.PositionHistory();
        same.Add(Position(0));
        int repeated = Score(Position(1), same, null, out MatchAction a3);
        Check(repeated < once, $"盾への攻撃: エナジーが減っていなければ千日手として読む（{repeated} < {once}・{a3}）");
        KishiSearch.PositionHistory twice = new KishiSearch.PositionHistory();
        twice.Add(Position(5));
        twice.Add(Position(4));
        int third = Score(Position(1), twice, null, out MatchAction a4);
        Check(third < once, $"盾への攻撃: 同じ配置が 2 回出ていれば千日手として避ける（{third} < {once}・{a4}）");
        KishiSearch.PositionHistory bare = new KishiSearch.PositionHistory();
        bare.Add(Position(0, false));
        int other = Score(Position(1), bare, null, out MatchAction a5);
        Check(other == once && HitsKing(a5), $"盾への攻撃: 盾のない局面とは区別する（{other} = {once}・{a5}）");

        // 置換表を使い回しても、エナジーの違う局面の評価が混ざらない（ずっと張り直せる局面を先に読んでも、詰みを逃さない）
        KishiSearch.Table table = new KishiSearch.Table(16);
        int rich = Score(Position(30), null, table, out _);
        int shared = Score(Position(1), null, table, out MatchAction a6);
        Check(rich < MateLine && shared > MateLine && HitsKing(a6), $"盾への攻撃: 置換表でエナジーの違う局面を混ぜない（{rich}・{shared}・{a6}）");
    }

    // 考える時間：何枚もの駒が盾の王将を狙い、盾を割る → 張り直すが長く続く局面でも、時間の上限で考え終わる
    static void TestKishiShieldThinkTime()
    {
        BoardSnapshot s = KishiEmpty(P2);
        s.mode = GameModes.ShogiRaidExHard.Id;
        Put(s, PieceType.King, P1, 5, 4).shield = true;
        Put(s, PieceType.King, P2, 7, 5);
        foreach ((int x, int y) in new[] { (5, 0), (5, 1), (6, 2), (6, 3), (5, 5), (5, 6), (6, 7), (6, 8) }) Put(s, PieceType.Pawn, P2, x, y);
        Put(s, PieceType.Rook, P2, 7, 1);
        Put(s, PieceType.Bishop, P2, 4, 5, true);
        foreach ((int x, int y) in new[] { (7, 2), (8, 5), (2, 1) }) Put(s, PieceType.GoldGeneral, P2, x, y);
        foreach ((int x, int y) in new[] { (6, 1), (8, 6), (7, 3) }) Put(s, PieceType.SilverGeneral, P2, x, y);
        Put(s, PieceType.Knight, P2, 8, 7);
        foreach ((int x, int y) in new[] { (2, 0), (2, 6), (2, 5) }) Put(s, PieceType.Knight, P2, x, y, true);
        foreach ((int x, int y) in new[] { (8, 8), (8, 0) }) Put(s, PieceType.Lance, P2, x, y);
        Put(s, PieceType.Lance, P2, 1, 2, true);
        s.players[1].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)] = 1;
        s.reinforce = (int)PieceType.GoldGeneral; // 援軍の金を打つ手番（指せるのは打つ手だけ）
        s.extraTurn = true;
        s.players[0].energy = 15;
        s.players[0].skills.Add(new SnapshotSkill { id = "Shield", kind = MagicKind.Shield, cost = 4, endsTurn = true });
        List<MatchAction> legal = ShogiActions(s, P2);
        System.Threading.Tasks.Task<MatchAction> think = System.Threading.Tasks.Task.Run(() => KishiSearch.Choose(s, new KishiSearch.Options { TimeLimitMs = 300, ReadShield = true }, legal));
        bool done = think.Wait(10000);
        Check(done && legal.Exists(l => SameAction(l, think.Result)), "盾読み: 盾の攻防が長く続く局面でも、時間の上限（0.3 秒）で考え終わる（10 秒待った）");
    }

    // 揺らぎ（KishiSearch.Options.Jitter）：同じ種なら同じ将棋。先手が毎局同じ手を指しても、種が変われば棋士の手が変わる。詰みは揺らいでも逃さない
    static void TestKishiJitter()
    {
        // 先手（王将だけ）は決まった手を指し、棋士は種 seed・揺らぎ jitter で 20 手（両方の手）まで並べた棋譜
        string Line(uint seed, int jitter)
        {
            BoardSnapshot s = KishiInitial();
            List<string> moves = new List<string>();
            for (int ply = 0; ply < 20 && !s.gameOver; ply++)
            {
                PlayerType side = (PlayerType)s.current;
                List<MatchAction> legal = ShogiActions(s, side);
                if (legal.Count == 0) break;
                MatchAction a = side == P1 ? legal[(ply * 7) % legal.Count]
                    : KishiSearch.Choose(s, new KishiSearch.Options { TimeLimitMs = 60000, MaxDepth = 3, Jitter = jitter, Seed = seed }, legal);
                moves.Add(a.ToString());
                BoardSimulator.Apply(s, a);
            }
            return string.Join(" / ", moves);
        }
        Check(Line(1, 0) == Line(2, 0), "棋士の揺らぎ: 0 なら種によらず同じ将棋");
        Check(Line(7, 100) == Line(7, 100), "棋士の揺らぎ: 同じ種なら同じ将棋");
        HashSet<string> lines = new HashSet<string>();
        for (uint seed = 1; seed <= 6; seed++) lines.Add(Line(seed, 100));
        Check(lines.Count >= 2, $"棋士の揺らぎ: 先手が同じ手を指しても、種によって棋士の手が変わる（6 種で {lines.Count} 通り）");

        // 1 手詰みの局面（TestKishiMateInOne と同じ）：揺らいでも詰みの金打ちを指す
        for (uint seed = 1; seed <= 6; seed++)
        {
            BoardSnapshot m = KishiEmpty(P2);
            Put(m, PieceType.King, P1, 0, 4);
            Put(m, PieceType.King, P2, 8, 4);
            Put(m, PieceType.Pawn, P2, 2, 4);
            Put(m, PieceType.Rook, P2, 7, 7);
            m.players[1].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)] = 1;
            MatchAction a = KishiSearch.Choose(m, new KishiSearch.Options { TimeLimitMs = 800, Jitter = 100, Seed = seed }, ShogiActions(m, P2));
            Check(a != null && a.type == MatchActionType.Drop && a.piece == PieceType.GoldGeneral && a.to == new MatchSquare(1, 4), $"棋士の揺らぎ: 1 手詰みは逃さない（種 {seed}：{a}）");
        }
    }

    // 棋士戦の局面（本将棋の初期配置。先手は王将だけ）
    static BoardSnapshot KishiInitial()
    {
        BoardSnapshot s = Initial();
        s.pieces.RemoveAll(p => p.Owner == P1 && p.type != PieceType.King);
        BoardSnapshot c = BoardSnapshot.FromJson(s.ToJson()); // マスの添字を作り直す
        c.mode = GameModes.ShogiRaid.Id;
        c.recipes.Clear();
        c.players[0].energy = 0;
        return c;
    }

    static BoardSnapshot KishiEmpty(PlayerType current)
    {
        BoardSnapshot s = Empty(1, current);
        s.mode = GameModes.ShogiRaid.Id;
        s.skillsKnown = true; // 詰みを判定する（BoardSimulator.NextState）
        return s;
    }

    static List<MatchAction> ShogiActions(BoardSnapshot s, PlayerType p)
    {
        return BoardSimulator.LegalActions(s, p).FindAll(a => a.type == MatchActionType.Move || a.type == MatchActionType.Drop);
    }

    static MatchAction KishiChoose(BoardSnapshot s, double ms, KishiSearch.PositionHistory history = null, KishiSearch.Table table = null)
    {
        return KishiSearch.Choose(s, new KishiSearch.Options { TimeLimitMs = ms, History = history, Table = table }, ShogiActions(s, s.Current));
    }

    static bool SameAction(MatchAction a, MatchAction b)
    {
        return a != null && b != null && a.type == b.type && a.to == b.to && (a.type == MatchActionType.Drop ? a.piece == b.piece : a.from == b.from && a.promote == b.promote);
    }

    // ------------------------------------------------------------

    static void TestKishiDefs()
    {
        BossDef k = BossDefs.Kishi;
        Check(k.IsShogiBoss && k.Implemented && k.RulesetId == "honshogi" && BossDefs.Validate(k).Count == 0, "棋士: 本将棋型のボス・定義の検査に通る");
        Check(BossDefs.ById("kishi") == k && !BossDefs.Akaoni.IsShogiBoss && !BossDefs.Daishogun.IsShogiBoss, "棋士: Id で引ける・ほかのボスは本将棋型ではない");
        RaidFormation f = RaidRules.SoloKingFormation();
        Check(RaidRules.IsSoloKingFormation(f) && f.pieces[0].x == 0 && f.pieces[0].y == 4, "棋士戦の編成: 王将 1 枚（5九）だけ");
        Check(GameModes.ById("shogiRaid") == GameModes.ShogiRaid && !GameModes.ShogiRaid.BossSeat, "棋士戦: モードを Id で引ける・後手の席はボスではない");
    }

    static void TestKishiModeRules()
    {
        GameModeDef m = GameModes.ShogiRaid;
        Check(!m.CapturesGoToHand(P1) && m.CapturesGoToHand(P2), "棋士戦: 先手の取った駒は持ち駒にならない（後手はなる）");
        Check(m.TurnEnergy(P1) == 3 && m.TurnEnergy(P2) == MatchConfig.PointsPerTurn, "棋士戦: 手番の始めのエナジーは先手 +3・後手 +1");
        Check(m.RestrictsMagic && !m.HasDropLock && m.IsSoloKingSeat(P1) && !m.IsSoloKingSeat(P2), "棋士戦: 魔法は討伐任務の分・打ち込みの禁止なし・先手だけ王将 1 枚");
        Check(GameModes.Versus.CapturesGoToHand(P1) && GameModes.Versus.HasDropLock && GameModes.Versus.TurnEnergy(P1) == 1, "基本対戦は今までどおり");

        // 先手の王将が後手の歩を取っても持ち駒にならない
        BoardSnapshot s = KishiEmpty(P1);
        Put(s, PieceType.King, P1, 0, 4);
        Put(s, PieceType.King, P2, 8, 4);
        Put(s, PieceType.Pawn, P2, 1, 4);
        s.recipes.Add(new SnapshotRecipe { piece = PieceType.Pawn, cost = 1 });
        s.players[0].energy = 10;
        // 錬成はレシピ（NORMAL で設定が許したときの錬成駒）があればできる。棋士（後手）はしない
        Check(BoardSimulator.LegalActions(s, P1).Exists(a => a.type == MatchActionType.Forge), "棋士戦: 先手はレシピがあれば錬成できる");
        Check(m.CanForgeSeat(P1) && !m.CanForgeSeat(P2) && GameModes.Versus.CanForgeSeat(P2), "棋士戦: 棋士（後手）は錬成しない");
        int before = s.players[0].energy;
        Check(BoardSimulator.Apply(s, MatchAction.Move(new MatchSquare(0, 4), new MatchSquare(1, 4), false)), "棋士戦: 王将で歩を取れる");
        Check(s.HandCount(P1, PieceType.Pawn) == 0, "棋士戦: 取った歩は先手の持ち駒にならない");
        // 後手の手番の始めは +1、次の先手の手番の始めは +3
        int p2 = s.players[1].energy;
        Check(s.Current == P2 && p2 >= 1, "棋士戦: 後手の手番");
        BoardSimulator.Apply(s, MatchAction.Move(new MatchSquare(8, 4), new MatchSquare(7, 4), false));
        Check(s.Current == P1 && s.players[0].energy == before + 1 + 3, "棋士戦: 歩を取って +1・先手の手番の始めにエナジー +3");

        // 取った駒のエナジー：プレイヤーは駒の価値の全額（駒ごとに違う）。棋士・ほかのモードは半分。版 5 までの棋譜の再生も半分
        foreach (GameModeDef mode in new[] { GameModes.ShogiRaid, GameModes.ShogiRaidHard, GameModes.ShogiRaidExHard, GameModes.Versus })
        {
            foreach (PieceType t in new[] { PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral, PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook })
            {
                foreach (bool halves in new[] { false, true })
                {
                    BoardSnapshot c = KishiEmpty(P1);
                    c.mode = mode.Id;
                    c.oldCaptureEnergy = halves;
                    Put(c, PieceType.King, P1, 0, 4);
                    Put(c, PieceType.King, P2, 8, 8);
                    Put(c, t, P2, 1, 4);
                    c.players[0].energy = 10;
                    BoardSimulator.Apply(c, MatchAction.Move(new MatchSquare(0, 4), new MatchSquare(1, 4), false));
                    int want = mode.ShogiBoss && !halves ? PieceValues.Of(t) : PieceValues.Of(t) / 2;
                    Check(c.players[0].energy == 10 + want, $"取りのエナジー: {mode.Id}・{t}・{(halves ? "版 5 まで" : "今")} は +{want}（{c.players[0].energy - 10}）");
                }
            }
            Check(mode.CaptureEnergy(P2, PieceType.Rook) == 2, $"取りのエナジー: {mode.Id} の後手は半分");
        }
        Check(m.CaptureEnergyText(P1) == "歩 +1・香桂 +2・銀金 +3・角飛 +5", $"取りのエナジー: 説明の文（{m.CaptureEnergyText(P1)}）");

        // 後手は第 1 ターンでも敵陣に打てる（打ち込みの禁止がない）
        BoardSnapshot d = KishiEmpty(P2);
        Put(d, PieceType.King, P1, 0, 0);
        Put(d, PieceType.King, P2, 8, 8);
        Check(BoardSimulator.CanDropTo(d, P2, PieceType.GoldGeneral, 1, 4), "棋士戦: 第 1 ターンでも敵陣に打てる");
        d.mode = GameModes.Versus.Id;
        Check(!BoardSimulator.CanDropTo(d, P2, PieceType.GoldGeneral, 1, 4), "基本対戦: 第 1 ターンは敵陣に打てない");
    }

    // 1 手詰み：後手（棋士）の金を 5八に打てば詰み（5七の歩が守る）
    static void TestKishiMateInOne()
    {
        BoardSnapshot s = KishiEmpty(P2);
        Put(s, PieceType.King, P1, 0, 4);
        Put(s, PieceType.King, P2, 8, 4);
        Put(s, PieceType.Pawn, P2, 2, 4);
        Put(s, PieceType.Rook, P2, 7, 7);
        s.players[1].hand[BoardSnapshot.HandIndex(PieceType.GoldGeneral)] = 1;
        MatchAction a = KishiChoose(s, 800);
        Check(a != null && a.type == MatchActionType.Drop && a.piece == PieceType.GoldGeneral && a.to == new MatchSquare(1, 4), $"棋士: 1 手詰みの金打ちを指す（{a}）");
        if (a != null)
        {
            BoardSimulator.Apply(s, a);
            Check(s.gameOver && s.winner == (int)P2, "棋士: 詰ませて勝つ");
        }

        // 打ち歩詰めは指さない：歩しか持っていないとき、5八に歩を打つと詰みになる形でも打たない
        BoardSnapshot u = KishiEmpty(P2);
        Put(u, PieceType.King, P1, 0, 4);
        Put(u, PieceType.King, P2, 8, 8);
        Put(u, PieceType.GoldGeneral, P2, 2, 4);   // 5八の歩を守る
        Put(u, PieceType.GoldGeneral, P2, 1, 2);   // 4九・4八を押さえる
        Put(u, PieceType.GoldGeneral, P2, 1, 6);   // 6九・6八を押さえる
        u.players[1].hand[BoardSnapshot.HandIndex(PieceType.Pawn)] = 1;
        MatchAction b = KishiChoose(u, 500);
        Check(b != null && !(b.type == MatchActionType.Drop && b.piece == PieceType.Pawn && b.to == new MatchSquare(1, 4)), $"棋士: 打ち歩詰めは指さない（{b}）");
    }

    // 相手が王手を放置したら、王将を取る（盾があれば取れないので、ほかの手）
    static void TestKishiTakesKing()
    {
        BoardSnapshot s = KishiEmpty(P2);
        Put(s, PieceType.King, P1, 4, 4);
        Put(s, PieceType.King, P2, 8, 4);
        Put(s, PieceType.Rook, P2, 4, 0);
        MatchAction a = KishiChoose(s, 300);
        Check(a != null && a.type == MatchActionType.Move && a.from == new MatchSquare(4, 0) && a.to == new MatchSquare(4, 4), $"棋士: 放置された王将を取る（{a}）");

        // 先手の王将が隣に来た：守りのない駒は取られないようにする（金の前の銀が、王将に取られない）
        BoardSnapshot h = KishiEmpty(P2);
        Put(h, PieceType.King, P1, 5, 4);
        Put(h, PieceType.King, P2, 8, 0);
        Put(h, PieceType.Rook, P2, 6, 4);     // 王将の目の前の飛車（守りなし）
        MatchAction b = KishiChoose(h, 600);
        if (b != null) BoardSimulator.Apply(h, b);
        bool rookSafe = h.pieces.Exists(p => p.Owner == P2 && p.type == PieceType.Rook);
        if (rookSafe && !h.gameOver)
        {
            // 先手の王将が飛車を取れないか（取れる手があれば、飛車はただで取られる）
            SnapshotPiece rook = h.pieces.First(p => p.Owner == P2 && p.type == PieceType.Rook);
            bool hanging = ShogiActions(h, P1).Exists(x => x.type == MatchActionType.Move && x.to == new MatchSquare(rook.x, rook.y)
                && SnapshotRules.IsMoveSafe(h, h.At(x.from.x, x.from.y), rook.x, rook.y));
            Check(!hanging, $"棋士: 飛車をただで取られる形にしない（{b}）");
        }
        else Check(h.gameOver || rookSafe, $"棋士: 飛車が残っている（{b}）");
    }

    // ランダムな局面（壁・破壊・炎上・落とし穴・盾・翼・持ち駒）で、棋士の候補の手がどれも合法手で、選ぶ手も合法手か
    static void TestKishiRandomLegal(System.Random r, int count)
    {
        PieceType[] kinds = { PieceType.Pawn, PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral, PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook };
        int tested = 0, notLegal = 0;
        for (int n = 0; n < count; n++)
        {
            BoardSnapshot s = KishiEmpty(P2);
            s.turnNumber = 1 + r.Next(30);
            for (int i = 0; i < 81; i++)
            {
                double v = r.NextDouble();
                SnapshotCell c = s.cells[i];
                if (v < 0.04) c.state = CellState.Broken;
                else if (v < 0.08) { c.state = CellState.Burning; c.burnUntil = s.turnNumber + 3; }
                else if (v < 0.10) c.trap = 0;
                else if (v < 0.13) { c.state = CellState.Wall; c.wall = 0; }
            }
            PlaceRandom(s, r, PieceType.King, P1);
            PlaceRandom(s, r, PieceType.King, P2);
            int pieces = 6 + r.Next(18);
            for (int k = 0; k < pieces; k++) PlaceRandom(s, r, kinds[r.Next(kinds.Length)], P2);
            foreach (SnapshotPiece p in s.pieces) p.undead = false;
            if (s.KingCount(P1) != 1 || s.KingCount(P2) != 1) continue;
            for (int k = 0; k < 3; k++) s.players[1].hand[r.Next(7)] += r.Next(2);
            s = BoardSnapshot.FromJson(s.ToJson());
            List<MatchAction> legal = ShogiActions(s, P2);
            if (legal.Count == 0) continue;
            KishiSearch search = new KishiSearch(s, new KishiSearch.Options { TimeLimitMs = 60 }, legal);
            foreach (MatchAction c in search.Candidates)
            {
                if (!legal.Exists(l => SameAction(l, c))) notLegal++;
            }
            search.Run();
            MatchAction a = search.Result;
            tested++;
            Check(a != null && legal.Exists(l => SameAction(l, a)), $"棋士: ランダムな局面 {n} で合法手を選ぶ（{a}）");
            if (a == null) continue;
            BoardSnapshot after = s.Clone();
            Check(BoardSimulator.Apply(after, a), $"棋士: ランダムな局面 {n} で選んだ手を指せる（{a}）");
            // 炎上・落とし穴のマスへは、王将を取る手のほかは入らない
            if (a.type == MatchActionType.Move && s.IsHazardFor(s.At(a.from.x, a.from.y), a.to.x, a.to.y))
            {
                SnapshotPiece t = s.At(a.to.x, a.to.y);
                Check(t != null && t.type == PieceType.King, $"棋士: 炎上・落とし穴のマスに入らない（{a}・{s.At(a.from.x, a.from.y)?.type}・{s.Cell(a.to.x, a.to.y).Describe()}・合法手 {legal.Count}）");
            }
        }
        Check(notLegal == 0, $"棋士: 候補の手はどれも合法手（合法手でない候補 {notLegal}）");
        Log($"棋士: ランダムな局面 {tested} で合法手を選んだ");
    }

    // 本将棋の初期配置（先手は王将だけ）から、棋士（後手）と王将だけの先手（同じ思考で逃げる）が指し続ける：棋士が詰ますか王将を取る
    static void TestKishiSelfPlay()
    {
        BoardSnapshot s = KishiInitial();
        KishiSearch.PositionHistory seen = new KishiSearch.PositionHistory();
        KishiSearch.Table t2 = new KishiSearch.Table(16), t1 = new KishiSearch.Table(14);
        int plies = 0;
        bool allLegal = true;
        for (; plies < 240 && !s.gameOver; plies++)
        {
            PlayerType me = s.Current;
            List<MatchAction> legal = ShogiActions(s, me);
            if (legal.Count == 0) break;
            MatchAction a;
            if (me == P2)
            {
                KishiSearch.PositionHistory copy = seen.Clone();
                seen.Add(s);
                a = KishiSearch.Choose(s, new KishiSearch.Options { TimeLimitMs = 150, History = copy, Table = t2 }, legal);
            }
            else a = KishiSearch.Choose(s, new KishiSearch.Options { TimeLimitMs = 40, Table = t1 }, legal);
            if (a == null || !legal.Exists(l => SameAction(l, a)) || !BoardSimulator.Apply(s, a))
            {
                allLegal = false;
                break;
            }
        }
        Check(allLegal, $"棋士の自己対局: どの手も合法手（{plies} 手目）");
        Check(s.gameOver && s.winner == (int)P2, $"棋士の自己対局: 王将だけの相手を {plies} 手で倒す（終局 {s.gameOver}・勝ち {s.winner}）");
        Check(s.HandCount(P1, PieceType.Pawn) == 0, "棋士の自己対局: 先手は持ち駒を持たない");
        Log($"棋士の自己対局: {plies} 手で終局（勝ち {(s.winner == (int)P2 ? "棋士" : s.winner.ToString())}）");
    }
}

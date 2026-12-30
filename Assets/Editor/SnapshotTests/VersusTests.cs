// 通常対局（GameModes.Versus）のテスト。討伐任務がメインのモードで、通常対局はその決まりの派生（盤上のボスの代わりに、相手の王将を倒す）
//  ・討伐任務と同じところ：魔法は王将だけ・使える魔法の種類・超常魔法は最初から使える・錬成した駒は人が置く・王将の攻撃の間隔・味方の駒の間隔と枚数
//  ・通常対局だけのところ：両方の席が人（CPU）・取った駒は持ち駒になる・始めのうちは敵陣に打てない・錬成駒は席ごとに 8 種を選ぶ
//  ・合法手だけで指し続けても、盤が壊れない（本将棋型・合戦将棋型）
using System;
using System.Collections.Generic;
using System.Linq;

static partial class SnapshotSuite
{
    static void TestVersus()
    {
        TestVersusSameRulesAsRaid();
        TestVersusForgeRecipes();
        TestVersusMagicOnKing();
        TestVersusPlayouts(40, new System.Random(71));
        TestVersusKassenCpu();
    }

    static BoardSnapshot Versus(BoardSnapshot s)
    {
        s.mode = GameModes.Versus.Id;
        s.recipes.Clear();
        foreach (RaidForgeOption o in RaidRules.VersusForgeRecipes()) s.recipes.Add(new SnapshotRecipe { piece = o.Type, cost = o.Cost });
        return s;
    }

    static void TestVersusSameRulesAsRaid()
    {
        GameModeDef v = GameModes.Versus, r = GameModes.BossRaid, old = GameModes.VersusOld;
        Check(GameModes.ById("versus") == v && GameModes.ById("versusOld") == old, "通常対局: Id で引ける");
        Check(v.MagicTargetsKingOnly == r.MagicTargetsKingOnly && v.RestrictsMagic == r.RestrictsMagic && v.TranscendentUnlockedFromStart == r.TranscendentUnlockedFromStart
            && v.PlayerPlacesForgedPieces == r.PlayerPlacesForgedPieces && v.KingAttackCooldownSec == r.KingAttackCooldownSec
            && v.AllyPieceIntervalSec == r.AllyPieceIntervalSec && v.AllyPieceActiveMax == r.AllyPieceActiveMax, "通常対局: 魔法・錬成・王将・味方の駒の決まりは討伐任務と同じ");
        Check(!old.MagicTargetsKingOnly && !old.RestrictsMagic && !old.TranscendentUnlockedFromStart && !old.PlayerPlacesForgedPieces && old.KingAttackCooldownSec == 0f && old.AllyPieceIntervalSec == 0f,
            "通常対局: 以前の棋譜は、以前の決まりで再生する");
        Check(v.IsPlayerSeat(P1) && v.IsPlayerSeat(P2) && v.CapturesGoToHand(P1) && v.CapturesGoToHand(P2) && v.CanForgeSeat(P1) && v.CanForgeSeat(P2) && v.HasDropLock,
            "通常対局: 両方の席が同じ条件（持ち駒・錬成）で、始めのうちは敵陣に打てない");
        Check(v.TurnEnergy(P1) == v.TurnEnergy(P2), "通常対局: 手番の始めのエナジーは両者同じ");
    }

    static void TestVersusForgeRecipes()
    {
        List<RaidForgeOption> list = RaidRules.VersusForgeRecipes();
        Check(list.Count == 15 && list.Select(o => o.Type).Distinct().Count() == 15, $"通常対局の錬成: 15 種類（{list.Count}）");
        Check(list.All(o => o.Cost > 0 && o.Type != PieceType.King && !PieceRules.IsMinion(o.Type)), "通常対局の錬成: 王将・ボスの手下は作れず、どれもエナジーが要る");
        foreach (RaidForgeOption o in RaidRules.ForgeRecipes(new RaidFormation { pieces = RaidRules.AutoFormation(AKAONI) })) Check(list.Any(x => x.Type == o.Type && x.Cost == o.Cost), $"通常対局の錬成: {o.Type} のコストは討伐任務と同じ");
        Check(RaidRules.VersusDefaultForge.Length == RaidRules.ForgePickMax && RaidRules.VersusDefaultForge.Distinct().Count() == RaidRules.ForgePickMax
            && RaidRules.VersusDefaultForge.All(t => list.Any(o => o.Type == t)), "通常対局の錬成: はじめの 8 種");

        // 席ごとの錬成駒：先手だけが選んだ巨人は、後手には錬成できない。両方が選んだ歩は、どちらも錬成できる
        BoardSnapshot s = Versus(Known(Initial(), new[] { "Shield" }, new[] { "Shield" }));
        s.recipes.Clear();
        s.recipes.Add(new SnapshotRecipe { piece = PieceType.Pawn, cost = 2 });
        s.recipes.Add(new SnapshotRecipe { piece = PieceType.Giant, cost = 5, owner = (int)P1 });
        s.players[0].energy = s.players[1].energy = MatchConfig.EnergyMax;
        foreach (PlayerType p in new[] { P1, P2 })
        {
            s.current = (int)p;
            Check(BoardSimulator.CanApply(s, Own(MatchAction.Forge(PieceType.Pawn), p)), $"通常対局の錬成: 歩は{p}も錬成できる");
            Check(BoardSimulator.CanApply(s, Own(MatchAction.Forge(PieceType.Giant), p)) == (p == P1), $"通常対局の錬成: 巨人は先手だけ（{p}）");
            Check(BoardSimulator.LegalActions(s, p).Any(a => a.type == MatchActionType.Forge && a.piece == PieceType.Giant) == (p == P1), $"通常対局の錬成: 合法手の巨人も先手だけ（{p}）");
        }
    }

    static void TestVersusMagicOnKing()
    {
        string[] deck = { "Shield", "Sword", "SwapPiece", "Meteor", "TimeStop" };
        foreach (BoardSnapshot s in new[] { Versus(Kassen(1, deck, deck)), Versus(Known(Initial(), deck, deck)) })
        {
            string label = $"通常対局の魔法（{s.ruleset}）";
            s.players[0].energy = s.players[1].energy = MatchConfig.EnergyMax;
            foreach (PlayerType p in new[] { P1, P2 })
            {
                s.current = (int)p;
                SnapshotPiece king = s.pieces.First(x => x.type == PieceType.King && x.owner == (int)p);
                List<MatchAction> shield = BoardSimulator.LegalActions(s, p).FindAll(a => a.skill == "Shield");
                Check(shield.Count == 1 && shield[0].Target == new MatchSquare(king.x, king.y), $"{label}: {p} の盾は自分の王将だけ（{shield.Count}）");
                Check(!BoardSimulator.LegalActions(s, p).Exists(a => a.skill == "SwapPiece"), $"{label}: 討伐任務で使えない魔法は使えない");
            }
        }
    }

    // 本将棋型：合法手（魔法・打つ手も）から選んで指し続ける
    static void TestVersusPlayouts(int games, System.Random r)
    {
        string[] deck = { "Shield", "Sword", "Bomb", "Meteor", "TimeStop" };
        int plies = 0, magic = 0;
        for (int g = 0; g < games; g++)
        {
            BoardSnapshot s = Versus(Known(Initial(), deck, deck, (uint)g + 1));
            s.turnNumber = 1;
            for (int ply = 0; ply < 120 && !s.gameOver && !s.timeStopped; ply++)
            {
                s.players[s.current].energy = Math.Max(s.players[s.current].energy, 8);
                List<MatchAction> legal = BoardSimulator.LegalActions(s, s.Current).FindAll(a => BoardSimulator.CanSimulate(s, a.type));
                if (legal.Count == 0) break;
                List<MatchAction> cast = legal.FindAll(a => a.type == MatchActionType.Magic);
                MatchAction pick = cast.Count > 0 && r.NextDouble() < 0.1 ? cast[r.Next(cast.Count)] : legal[r.Next(legal.Count)];
                if (pick.type == MatchActionType.Magic) magic++;
                bool ok = BoardSimulator.Apply(s, pick, out string reason);
                Check(ok, $"通常対局 {g}/{ply}: 合法手 {pick} を指せない（{reason}）");
                if (!ok) break;
                plies++;
                Invariants(s, $"通常対局 {g}/{ply}");
            }
        }
        Check(magic > 0, "通常対局: 魔法を 1 回も使わなかった");
        Log($"versus playouts: {games} 局・{plies} 手・魔法 {magic} 回");
    }

    // 合戦将棋型：CPU の側（VersusCpuController）と同じく、王将・魔法の考えと、ほかの駒の考えに分けて指し続ける
    static void TestVersusKassenCpu()
    {
        string[] deck = { "Shield", "Sword", "Bomb", "Meteor", "TimeStop" };
        BoardSnapshot g = Versus(Kassen(6, deck, deck));
        int king = 0, pieces = 0;
        for (int i = 0; i < Sec * 60 && !g.gameOver; i++)
        {
            for (int o = 0; o < 2; o++)
            {
                if (g.clockTick % 30 != o * 15) continue;
                bool kingTurn = g.clockTick / 30 % 2 == 0;
                BoardSnapshot view = g.Clone();
                view.current = o;
                List<MatchAction> legal = BoardSimulator.LegalActions(view, view.Current).FindAll(x => IsPieceMove(view, x) != kingTurn);
                if (legal.Count == 0) continue;
                MatchAction a = CpuSearch.Choose(view, Opt(1, 60), legal);
                if (a == null) continue;
                Check(IsPieceMove(g, a) != kingTurn, $"通常対局の CPU: 受け持ちの手だけを選ぶ（{a}）");
                if (!(g.timeStopped ? BoardSimulator.ApplyForSearch(g, a) : BoardSimulator.Apply(g, a))) continue;
                if (kingTurn) king++;
                else pieces++;
            }
            BoardSimulator.Tick(g);
        }
        g.current = 0;
        Invariants(g, "通常対局の CPU 同士");
        Check(pieces > 0, "通常対局の CPU: 王将のほかの駒も動く");
        Log($"versus kassen cpu: 王将・魔法 {king} 回・ほかの駒 {pieces} 回・{(g.gameOver ? "終局" : "60 秒で打ち切り")}");
    }

    static bool IsPieceMove(BoardSnapshot s, MatchAction a)
    {
        SnapshotPiece p = a.from.IsOnBoard ? s.At(a.from.x, a.from.y) : null;
        return MatchPolicy.IsAllyActionUnderKingOnly(a, p != null ? p.type : (PieceType?)null);
    }
}

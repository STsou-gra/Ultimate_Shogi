using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// チュートリアルの内容：討伐任務の合戦将棋型（ボス選択の「チュートリアル」。相手は赤鬼王）。
// 王将の直接操作（移動・攻撃・よける）→ エナジーと魔法 → 錬成と味方の駒 → 勝ち方 → メニュー。
// ボスは、よける課題（BossActs）と仕上げの腕だめしのほかは動かない。
// 討伐任務の両方の型（赤鬼王・棋士）で使う部品もここに置く（棋士戦の課題は TutorialLessons.Kishi.cs）
public partial class TutorialLessons
{
    // 課題と自由練習の始めの編成。展示のおまかせの編成（ExhibitionConfig）と同じ魔法で覚えてもらう
    private static readonly string[] RaidMagic = { "Shield", "Sword", "Bomb", "Meteor", "TimeStop" };
    private static readonly string[] KishiMagic = { "Shield", "Sword", "Warp", "Cannon", "TimeStop" };
    public static string[] RaidDeck(bool shogi) => shogi ? KishiMagic : RaidMagic;

    // 錬成できる駒（右の一覧）。少なくして、一覧の下に課題パネルを置けるようにする
    private static readonly PieceType[] RaidForge = { PieceType.Sniper, PieceType.Gunpowder, PieceType.Bird, PieceType.Giant };

    // 対局を始めるときの編成：王将 1 枚と錬成駒（棋士戦は本番の NORMAL と同じ）
    public static RaidFormation RaidTutorialFormation(BossDef def)
    {
        return def.IsShogiBoss ? MatchSetup.KishiFormation(KishiLevels.Normal) : RaidRules.KishiFormation(RaidForge);
    }

    List<TutorialChapter> BuildRaid()
    {
        return new List<TutorialChapter> { RaidMoves(), RaidMagicChapter(), RaidForgeChapter(), RaidWin(), MenuChapter() };
    }

    // ------------------------------------------------------------
    //  部品
    // ------------------------------------------------------------

    string MenuCycle => A(game.KeysOf(Me).MenuCycleLabel);
    string KingKeys => A(game.KeysOf(Me).KingMoveLabel);
    string AttackKeys => A(game.KeysOf(Me).AttackLabel);
    string NameOf(string skillId) => FindSkill(skillId)?.skillName ?? skillId;

    GamePiece MyKing => game.TutorialPieces(Me).Find(p => p.type == PieceType.King);
    bool KingAt(int x, int y) => MyKing != null && MyKing.X == x && MyKing.Y == y;
    bool KingShielded => MyKing != null && MyKing.hasShield;
    int BossHp => game.Boss != null ? game.Boss.hp : 0;

    private RaidLoadoutView loadout;
    RaidLoadoutView Loadout
    {
        get
        {
            if (loadout == null) loadout = Object.FindAnyObjectByType<RaidLoadoutView>();
            return loadout;
        }
    }

    // 左右の一覧の行（枠で囲む）
    System.Func<RectTransform> MagicRow(string skillId) => () => Loadout != null ? Loadout.MagicRowOf(skillId) : null;
    System.Func<RectTransform> ForgeRow(PieceType type) => () => Loadout != null ? Loadout.ForgeRowOf(type) : null;

    // 王将の移動と、課題の魔法を許す（合戦将棋型は、どの課題でも王将を自由に動かせる）
    static bool Free(MatchAction a) => a.type == MatchActionType.Move || a.type == MatchActionType.Magic;

    // メニューから魔法 skillId を選ぶ手順
    string MagicHow(string skillId) => $"① {Key(SeatAction.MagicMenu)}：魔法メニュー\n② {MenuCycle}：{A($"「{NameOf(skillId)}」")}を選ぶ\n③ {Key(SeatAction.Ok)}：決定";

    // 魔法メニューを開く → 閉じる（取り消す）
    TutorialStep OpenMagicStep() => new TutorialStep
    {
        Text = () => $"{Key(SeatAction.MagicMenu)} を押して、{A("魔法メニュー")}を開こう。",
        Allow = game.IsRealtime ? Free : (System.Func<MatchAction, bool>)null, Repeats = true, WaitsTurn = false, DoneText = "開いた！",
        Done = () => game.FocusDirectMenu == DirectMenu.Magic, Hint = "魔法メニューを開いてみよう",
    };

    TutorialStep CloseMagicStep() => new TutorialStep
    {
        Text = () => $"{MenuCycle} で魔法を選べます。\n\n使うのをやめたいときは {Key(SeatAction.Cancel)}。\n{A("取り消して")}、メニューを閉じてみよう。",
        Allow = game.IsRealtime ? Free : (System.Func<MatchAction, bool>)null, Repeats = true, WaitsTurn = false, DoneText = "取り消せた！\nエナジーは減りません",
        Done = () => game.FocusDirectMenu == DirectMenu.None, Hint = "まだ使わずに、閉じてみよう",
    };

    // 錬成メニューを開いて、type の駒を置く
    TutorialStep ForgePlaceStep(PieceType type, System.Func<MatchAction, bool> where, string place, params Vector2Int[] cells) => new TutorialStep
    {
        Text = () => game.FocusDirectMenu == DirectMenu.ForgePlace
            ? $"{A("光っているマス")}に置けます。\n{place}\n\n{MoveOrKing} で選んで {Key(SeatAction.Ok)}。\n<size=85%>{Key(SeatAction.Cancel)}：駒の選び直し</size>"
            : $"{A($"「{PieceNames.Full(type)}」")}（コスト {ForgeCost(type)}）を作って置こう。\n\n① {Key(SeatAction.ForgeMenu)}：錬成メニュー\n② {MenuCycle}：「{PieceNames.Full(type)}」を選ぶ\n③ {Key(SeatAction.Ok)}：決定 → 置くマスへ",
        Forge = new[] { type }, Ui = ForgeRow(type), Cells = cells, Repeats = true,
        Allow = a => (game.IsRealtime && a.type == MatchActionType.Move) || (a.type == MatchActionType.Drop && where(a)),
        Done = () => OnBoard(Me, type), DoneText = "置けた！", Hint = place,
    };

    string MoveOrKing => game.IsRealtime ? KingKeys : MoveKeys;

    // 討伐任務で使える魔法の一覧（ほかのボスのおまかせの編成に入っている魔法も、ここで見せる）
    TutorialPage RaidSkillPage(string title, string lead, params SkillRank[] ranks) => Page(title, () =>
        lead + "\n\n<size=94%>" + string.Join("\n", ranks.SelectMany(r => SkillsOf(r, game.Policy.HasTurns, true)).Select(s =>
            $"{A(s.skillName)}（{s.cost}）　<size=88%>{RaidSkillText(s)}</size>")) + "</size>");

    // 討伐任務での魔法のひとこと説明（自分の駒にかける魔法は、王将にだけかかる。定義の説明文は基本対戦の書き方なので、ここで書き直す）
    string RaidSkillText(SkillDefinition s)
    {
        bool shogi = game.IsShogiBoss;
        int damage = shogi ? 0 : RaidRules.MagicBossDamage(s.Id);
        string hit = damage > 0 ? $"（ボスに {damage} ダメージ）" : "";
        switch (s.Id)
        {
            case "Shield": return "王将への攻撃を 1 回防ぐ";
            case "Sword": return "向きを決めて、となりの 3 マスを斬る" + hit;
            case "Wing": return "王将に翼。炎上・落とし穴や、飛竜戦の空の上も進める";
            case "Bomb": return "向きを決めて、2 マス先の 3×3 を爆発させる" + hit;
            case "Warp": return "王将が、自陣か中立の空いたマスへ瞬間移動";
            case "Wall": return "自陣か中立に壁を建てて、通れなくする";
            case "Bow": return "前か横の、はなれた敵を射抜く" + hit;
            case "Meteor": return "自陣か中立をねらって、3×3 に隕石を落とす" + hit;
            case "Cannon": return "縦 3 列を、奥まで消し飛ばす" + hit;
            case "UndeadParadise": return "倒された味方の駒が、アンデッドになって戦う";
            case "TimeStop": return shogi ? "時間を止めて、10 回まで続けて行動できる" : "時間を止めて、自分だけ動ける";
            case "BlackHole": return "5×5 の駒を吸いこむ穴をあける" + (shogi ? "" : "（ボスにもダメージを与え続ける）");
            case "Invincible": return "王将がしばらく無敵。動ける範囲も 2 倍";
            default: return Lead(s.description, 40);
        }
    }

    // ------------------------------------------------------------
    //  1. 王将の動かし方
    // ------------------------------------------------------------

    TutorialChapter RaidMoves()
    {
        TutorialChapter c = new TutorialChapter { Title = "1. 王将の動かし方", Summary = "動く・攻撃する・よける。戦いの基本はこの 3 つ。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Raid(0, 4).WithDeck(RaidMagic), Pages(
            Page("討伐任務（合戦将棋型）へようこそ", () =>
                $"巨大なボスを倒す、{A("リアルタイム")}の戦いです。{P("手番はありません")}。\n\n" +
                $"・あなたが動かすのは{A("王将")}。ほかの駒は{A("味方が自動で")}戦います。\n" +
                $"・王将の{A("攻撃")}と{A("魔法")}、{A("駒の錬成")}でボスの HP を 0 にしたら勝ち！\n" +
                $"・赤鬼王・大将軍・要塞・飛竜は、どれもこの操作で戦います。\n\n" +
                $"説明を読んでいる間は時間が止まるので、落ち着いて読もう。")),
            new TutorialStep
            {
                Text = () => $"{KingKeys} で王将を動かそう。\n{A("斜め")}にも動けて、倒し続けると続けて進みます。\n\n{A("黄色の枠")}のマスまで行ってみよう。",
                Cells = new[] { V(3, 6) }, Allow = Free, Repeats = true, Done = () => KingAt(3, 6), DoneText = "移動はばっちり！",
            }));

        int hp = 0;
        c.Scenes.Add(Scene(() => TutorialBoard.Raid(3, 4).Enemy(PieceType.Kooni, 4, 4, p => p.minion = true).WithDeck(RaidMagic), Pages(
            Page("攻撃する", () =>
                $"敵のいるマスへは、ただ進んでも入れません。\n\n" +
                $"{AttackKeys} を{A("押しながら")}、敵のほうへ進むと{A("攻撃")}です。\n\n" +
                $"・手下（小赤鬼など）は一撃で倒せて、エナジーが{A($" +{GameModes.BossRaid.MinionEnergy(PieceType.Kooni)}")}\n" +
                $"・ボスには 1 回で 1 ダメージ。{game.Policy.Mode.KingAttackCooldownSec:0.0} 秒ごとに続けて攻撃できる")),
            new TutorialStep
            {
                Text = () => $"目の前の{A("小赤鬼")}を倒そう。\n\n{AttackKeys} を押しながら {A("上")}へ進む。",
                Cells = new[] { V(4, 4) }, Allow = Free, Repeats = true, Done = () => !OnBoard(Foe, PieceType.Kooni),
                DoneText = $"倒した！\nエナジー +{GameModes.BossRaid.MinionEnergy(PieceType.Kooni)}",
            },
            new TutorialStep
            {
                Begin = () => hp = BossHp,
                Text = () => $"奥にいる大きな鬼が{A("赤鬼王")}。\n前まで進んで、同じ操作で {A("3 回")}攻撃しよう。\n\n与えたダメージ：{A($"{Mathf.Min(3, hp - BossHp)} / 3")}",
                Allow = Free, Repeats = true, Done = () => BossHp <= hp - 3, DoneText = "攻撃はばっちり！",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Raid(4, 4).WithDeck(RaidMagic).BossTelegraphs("smash", 6f, V(5, 4), V(4, 4), V(3, 4)), Pages(
            Page("攻撃をよける", () =>
                $"ボスは攻撃の前に、当たる範囲を{P("赤く")}見せます。{A("赤いマスの外")}へ逃げればよけられます。\n\n" +
                $"・王将の HP は {A(game.BossDefinition.KingMaxHits.ToString())}。当たると 1 減り、0 になると{P("負け")}\n" +
                $"・今の HP は、左上のボスのパネルに出ます\n\n" +
                $"赤鬼王が、王将のいるマスをねらっています。横へ逃げよう！")),
            new TutorialStep
            {
                BossActs = true,
                Text = () => $"{P("赤いマス")}に「ぶっ叩き」が来る！\n{KingKeys} で、{A("横へ逃げよう")}。",
                Allow = Free, Repeats = true,
                Done = () => game.Boss != null && game.Boss.ai.phase != BossAiState.Telegraph && game.Raid.kingHits == 0,
                Failed = () => game.Raid != null && game.Raid.kingHits > 0 ? "当たってしまった！　王将の HP が 1 減ります。\n赤いマスの外へ、もう一度！" : null,
                DoneText = "うまくよけた！",
            }));
        return c;
    }

    // ------------------------------------------------------------
    //  2. エナジーと魔法
    // ------------------------------------------------------------

    TutorialChapter RaidMagicChapter()
    {
        TutorialChapter c = new TutorialChapter { Title = "2. エナジーと魔法", Summary = "エナジーのため方と、通常・必殺・超常の 3 種類の魔法。取り消し方も。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Raid(2, 4).WithEnergy(10).WithDeck(RaidMagic), Pages(
            Page("エナジー", () =>
                $"魔法と錬成には{A("エナジー")}を使います。今の量は、画面の右に出ています。\n\n" +
                $"　① {A("時間がたつと増える（1 秒に 1）")}\n" +
                $"　② {A("手下を倒すと増える")}\n\n" +
                $"ためられるのは {MatchConfig.EnergyMax} まで。あふれる前に、どんどん使おう。"),
            Page("魔法は 3 種類", () =>
                $"左の一覧が、使える魔法です。右の数字がコスト（使うエナジー）。\n\n" +
                $"・{A("通常魔法")} … 守り・攻撃・移動。コストが安い\n" +
                $"・{A("必殺魔法")} … 広い範囲への大技\n" +
                $"・{A("超常魔法")} … とても強い切り札。{P("1 回の対局に 1 度だけ")}\n\n" +
                $"どのボスでも、使い方は同じです。")),
            OpenMagicStep(), CloseMagicStep(),
            new TutorialStep
            {
                Text = () => $"通常魔法{A("「盾」")}を使おう。\n\n{MagicHow("Shield")}",
                Magic = new[] { "Shield" }, Ui = MagicRow("Shield"), Allow = Free, Repeats = true, Done = () => KingShielded, DoneText = "盾を張った！\n攻撃を 1 回防ぎます", Hint = "「盾」を使ってみよう",
            }));

        int hp = 0;
        c.Scenes.Add(Scene(() => TutorialBoard.Raid(5, 4).WithEnergy(20).WithDeck(RaidMagic), null,
            new TutorialStep
            {
                Begin = () => hp = BossHp,
                Text = () => $"通常魔法{A("「剣」")}で、赤鬼王に {A(RaidRules.MagicBossDamage("Sword").ToString())} ダメージ！\n<size=90%>{MagicHow("Sword")}\n④ {A("上")}を向いて {Key(SeatAction.Ok)}</size>",
                Magic = new[] { "Sword" }, Ui = MagicRow("Sword"), Allow = Free, Repeats = true, Done = () => BossHp <= hp - RaidRules.MagicBossDamage("Sword"), DoneText = "大きなダメージ！", Hint = "「剣」を赤鬼王に当てよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Raid(1, 4).WithEnergy(25).WithDeck(RaidMagic), null,
            new TutorialStep
            {
                Begin = () => hp = BossHp,
                Text = () => $"必殺魔法{A("「隕石」")}を落とそう。\n<size=90%>{MagicHow("Meteor")}\n④ {A("枠のマス")}を中心にして {Key(SeatAction.Ok)}</size>\n<size=80%>3×3 に落ちます。少したつと落ちてくる。</size>",
                Magic = new[] { "Meteor" }, Ui = MagicRow("Meteor"), Cells = new[] { V(5, 3), V(5, 4), V(5, 5) }, Repeats = true,
                Allow = a => a.type == MatchActionType.Move || (a.type == MatchActionType.Magic && a.Target.x == 5 && a.Target.y >= 3 && a.Target.y <= 5),
                Done = () => BossHp <= hp - RaidRules.MagicBossDamage("Meteor"), DoneText = "命中！　落ちたマスは炎上します", Hint = "赤鬼王に当たる、枠のマスを選ぼう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Raid(4, 4).WithEnergy(40).WithDeck(RaidMagic), null,
            new TutorialStep
            {
                Text = () => $"超常魔法{A("「停止世界」")}で、時間を止めよう。\n\n{MagicHow("TimeStop")}",
                Magic = new[] { "TimeStop" }, Ui = MagicRow("TimeStop"), Allow = Free, Repeats = true, WaitsTurn = false, Done = () => game.IsTimeStopped, DoneText = "時間が止まった！", Hint = "「停止世界」を使ってみよう",
            },
            new TutorialStep
            {
                Text = () => $"動けるのは{A("あなただけ")}。今のうちに近づいて攻撃！\n\nダメージは、時間が{A("動き出したとき")}に、まとめて入ります。\n<size=85%>{Key(SeatAction.Release)} で早めに解除（待っていても動き出す）</size>",
                Magic = new[] { "Shield", "Sword" }, Allow = Free, Repeats = true, Done = () => !game.IsTimeStopped, DoneText = "時が動き出した！\n攻撃がまとめて当たります",
            }));
        c.Scenes.Add(Scene(null, Pages(
            RaidSkillPage("討伐任務で使える通常魔法", "ボスによって、使う魔法が変わります。（　）はコスト。", SkillRank.Normal),
            RaidSkillPage("必殺魔法と超常魔法", $"大技は、ボスが{A("止まっているとき")}がねらい目。", SkillRank.Ultimate, SkillRank.Transcendent))));
        return c;
    }

    // ------------------------------------------------------------
    //  3. 錬成と味方の駒
    // ------------------------------------------------------------

    TutorialChapter RaidForgeChapter()
    {
        TutorialChapter c = new TutorialChapter { Title = "3. 錬成と味方の駒", Summary = "エナジーで駒を作って置くと、味方になって自動で戦ってくれる。" };
        int hp = 0;
        c.Scenes.Add(Scene(() => TutorialBoard.Raid(0, 4).WithEnergy(20).WithDeck(RaidMagic), Pages(
            Page("駒を錬成する", () =>
                $"エナジーで駒を作って、盤に置くのが{A("「錬成」")}。右上の一覧が、作れる駒です。\n\n" +
                $"・置く場所は{A("あなたが")}選ぶ。置いた駒は{A("味方が自動で")}動かす\n" +
                $"・味方が倒されても、また錬成して増やせる\n" +
                $"・味方を{A("おとり")}や{A("壁")}にするのも作戦\n\n" +
                $"本番では、歩や金など、はじめに並んでいる駒も錬成できます。")),
            ForgePlaceStep(PieceType.Sniper, a => a.to.x <= 5, "好きなマスに置いてみよう。"),
            new TutorialStep
            {
                Begin = () => hp = BossHp, RealAllies = true,
                Text = () => $"置いた{A("狙撃手")}は、遠くからボスを撃ってくれます。\n\n少し待って、{A("味方の攻撃")}を見ていよう。",
                Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => BossHp < hp, DoneText = "味方が撃ってくれた！",
            }));
        c.Scenes.Add(Scene(null, Pages(Page("特別な錬成駒", () => ForgeLines()))));
        return c;
    }

    // 錬成できる特別な駒の一覧（この対局の錬成のレシピから）
    string ForgeLines() => string.Join("\n\n", game.ForgeRecipes.Where(r => r != null).Select(r => $"{A(r.label)}（{r.cost}）　{RaidForgeText(r)}"))
        + "\n\n<size=85%>（　）はコスト。くわしい説明は、錬成メニューで駒を選ぶと出ます。</size>";

    // 討伐任務での錬成駒のひとこと説明
    string RaidForgeText(ForgeRecipe r)
    {
        bool shogi = game.IsShogiBoss;
        string damage(int d) => shogi ? "" : $"（ボスに {d} ダメージ）";
        switch (r.pieceType)
        {
            case PieceType.Sniper: return "動けないが、どんなに遠くの敵も撃てる" + damage(RaidRules.SnipeBossDamage);
            case PieceType.Gunpowder: return "駒が重なると、まわり 3×3 が大爆発" + damage(RaidRules.ExplosionBossDamage);
            case PieceType.Bird: return "前の 3 マスへ動ける。炎上や落とし穴の上も平気";
            case PieceType.Giant: return $"3×3 マスの大きな駒。前へ突進する。{GiantRules.MaxHp} 回攻撃されるまで倒れない";
            case PieceType.BossAkaoni:
            case PieceType.BossDaishogun:
            case PieceType.BossMaou:
            case PieceType.BossHiryu: return $"ボスの力を持つ切り札。{GiantRules.MaxHpOf(r.pieceType)} 回攻撃されるまで倒れない" + damage(RaidRules.PieceBossDamage(r.pieceType, false));
            default: return Lead(r.description, 40);
        }
    }

    // ------------------------------------------------------------
    //  4. 勝ち方
    // ------------------------------------------------------------

    TutorialChapter RaidWin()
    {
        const int hp = 25;
        TutorialChapter c = new TutorialChapter { Title = "4. 勝ち方と腕だめし", Summary = "勝ち負けの決まりとコツ。最後に、弱めの赤鬼王と戦ってみる。" };
        c.Scenes.Add(Scene(() => TutorialBoard.Raid(2, 4).Mine(PieceType.Sniper, 0, 2).Mine(PieceType.GoldGeneral, 2, 3).Mine(PieceType.Rook, 1, 7).Mine(PieceType.Pawn, 3, 1).Mine(PieceType.Pawn, 3, 7)
                .WithEnergy(30).WithDeck(RaidMagic).WithBossHp(hp, hp), Pages(
            Page("勝ち負けとコツ", () =>
                $"{A("勝ち")}：ボスの HP を 0 にする\n" +
                $"{P("負け")}：王将の HP が 0 になる\n\n" +
                $"コツは 3 つ。\n" +
                $"　① {P("赤いマス")}が見えたら、攻撃をやめて逃げる\n" +
                $"　② よけたあとが{A("攻撃のチャンス")}。近づいて攻撃・剣\n" +
                $"　③ エナジーは{A("ためこまない")}。隕石と停止世界で一気に削る\n\n" +
                $"では腕だめし！　今度は赤鬼王も本気で攻撃してきます。\n<size=85%>（練習用に HP は {hp}。本番は {game.BossDefinition.Hp}）</size>")),
            new TutorialStep
            {
                BossActs = true, RealAllies = true, Magic = RaidMagic, Forge = RaidForge, Allow = a => a.type != MatchActionType.Snipe, Repeats = true,
                Text = () => $"{A("赤鬼王を倒そう！")}\n残り HP：{A(BossHp.ToString())}\n\n<size=90%>{AttackKeys}＋方向：攻撃\n{Key(SeatAction.MagicMenu)}：魔法　／　{Key(SeatAction.ForgeMenu)}：錬成\n{P("赤いマス")}からは逃げる！</size>",
                Done = () => game.TutorialDefeated == Foe, DoneText = "討伐成功！",
            }));
        return c;
    }
}

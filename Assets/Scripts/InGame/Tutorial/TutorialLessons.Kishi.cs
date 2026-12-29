using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// チュートリアルの内容：討伐任務の本将棋型（棋士戦。ボス選択の「チュートリアル」）。
// 味方は王将 1 枚だけ。カーソルで王将を動かし、魔法と錬成で棋士の王将をねらう。
// 棋士は、課題の間は台本の手（王将を取れるなら取る。なければパス）だけを指す。部品は TutorialLessons.Raid.cs
public partial class TutorialLessons
{
    List<TutorialChapter> BuildKishi()
    {
        List<TutorialChapter> list = new List<TutorialChapter> { KishiMoves(), KishiMagicChapter() };
        if (game.ForgeRecipes.Count > 0) list.Add(KishiForge()); // 展示の設定で、錬成を使わない棋士戦にもできる
        list.Add(KishiWin(list.Count + 1));
        list.Add(MenuChapter(list.Count + 1));
        return list;
    }

    // ------------------------------------------------------------
    //  1. 王将の動かし方
    // ------------------------------------------------------------

    TutorialChapter KishiMoves()
    {
        TutorialChapter c = new TutorialChapter { Title = "1. 王将の動かし方", Summary = "選ぶ・動かす・取る・逃げる。味方は王将 1 枚だけ。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(0, 4).WithDeck(KishiMagic), Pages(
            Page("棋士戦（本将棋型）へようこそ", () =>
                $"20 枚の駒を指す棋士に、{A("王将 1 枚")}で挑みます。\n{A("棋士の王将を取る（詰ませる）")}と勝ち。あなたの王将が取られる・詰むと負けです。\n\n" +
                $"・{P("交互に 1 手ずつ")}指します。あわてなくて大丈夫\n" +
                $"・あなたの武器は{A("魔法")}" + (game.ForgeRecipes.Count > 0 ? $"と{A("錬成駒")}" : "") + "\n" +
                $"・取った駒は{A("エナジー")}になる（持ち駒にはなりません）\n\n" +
                $"動けるマスは光るよ！")),
            new TutorialStep
            {
                Text = () => $"{MoveKeys} でカーソルを{A("王将")}に合わせて、{Key(SeatAction.Ok)} で選ぼう。",
                Guide = () => $"カーソルを{A("王将")}に合わせて {Key(SeatAction.Ok)}",
                Cells = new[] { V(0, 4) }, WaitsTurn = false, DoneText = "選べた！", Done = () => IsSelecting(PieceType.King), Hint = "まず王将を選ぼう",
            },
            new TutorialStep
            {
                Text = () => $"{A("光っているマス")}へ動けます。\n\nやめたいときは {Key(SeatAction.Cancel)}。\n今は{A("取り消して")}みよう。",
                Guide = () => $"{Key(SeatAction.Cancel)} で{A("取り消して")}みよう",
                WaitsTurn = false, DoneText = "取り消せた！", Done = () => game.SelectedPiece == null, Hint = "まだ動かさずに、取り消してみよう",
            },
            new TutorialStep
            {
                Text = () => $"もう一度王将を選んで、{A("光っているマス")}で {Key(SeatAction.Ok)}。\n1 マス動かそう。",
                Guide = () => IsSelecting(PieceType.King) ? $"{A("光っているマス")}を選んで {Key(SeatAction.Ok)}" : $"もう一度{A("王将")}を選ぼう",
                Allow = a => a.type == MatchActionType.Move, Done = () => director.Did(MatchActionType.Move) > 0, DoneText = "動いた！\n次は相手の番です",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(1, 4).Enemy(PieceType.SilverGeneral, 2, 4).WithDeck(KishiMagic), null,
            new TutorialStep
            {
                Text = () => $"相手の駒のいるマスへ動くと、{A("取れます")}。\n\n王将で、目の前の{A("銀")}を取ろう。",
                GuideAsGoal = true, Guide = () => $"王将で、目の前の{A("銀")}を取ろう",
                Cells = new[] { V(1, 4), V(2, 4) }, Allow = a => a.type == MatchActionType.Move && To(a, 2, 4), Done = () => !OnBoard(Foe, PieceType.SilverGeneral),
                DoneText = "取った！\nエナジーが増えました", Hint = "王将で銀を取ろう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(0, 4).Enemy(PieceType.Rook, 6, 4).WithDeck(KishiMagic), Pages(
            Page("王手をかけられたら", () =>
                $"次の手で王将が取られる状態が{A("「王手」")}。王将に赤い枠が出ます。\n\n" +
                $"王手を{P("放っておくこともできてしまう")}ので、注意！\n次の番に王将を取られたら負けです。\n\n" +
                $"・{A("逃げる")}　・王手している駒を{A("取る")}　・魔法の{A("盾")}で防ぐ")),
            new TutorialStep
            {
                Text = () => $"{A("飛車")}に王手されています！\n王将を{A("横へ")}逃がそう。",
                Cells = new[] { V(0, 4) }, Allow = a => From(a, 0, 4), Enemy = TakeMyKing, Done = () => director.Did(MatchActionType.Move) > 0 && !game.IsTutorialKingInCheck(Me), DoneText = "逃げられた！", Hint = "王将を逃がそう",
                MissAfter = 6f,
            }));
        return c;
    }

    // ------------------------------------------------------------
    //  2. エナジーと魔法
    // ------------------------------------------------------------

    // 魔法の章。本将棋型の通常対局（TutorialLessons.Honshogi.cs）も同じ課題を使う
    TutorialChapter KishiMagicChapter()
    {
        bool versus = game.IsVersus;
        string foe = versus ? "相手" : "棋士";
        TutorialChapter c = versus
            ? new TutorialChapter { Title = "3. 魔法", Summary = "通常・必殺・超常の 3 種類の魔法を使ってみる。取り消し方も。" }
            : new TutorialChapter { Title = "2. エナジーと魔法", Summary = "エナジーのため方と、通常・必殺・超常の 3 種類の魔法。取り消し方も。" };
        bool shielded = false;
        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(0, 4).Enemy(PieceType.Rook, 5, 4).WithEnergy(10).WithDeck(KishiMagic), versus ? Pages(MagicRanksPage()) : Pages(
            Page("エナジー", () =>
                $"魔法と錬成には{A("エナジー")}を使います。\n\n" +
                $"　① {A($"自分の番が来るたびに +{game.Policy.Mode.PlayerTurnEnergy}")}\n" +
                $"　② {A("駒を取ると、その価値のぶん増える")}\n" +
                $"　<size=85%>歩 +{PieceValues.Of(PieceType.Pawn)}・銀 +{PieceValues.Of(PieceType.SilverGeneral)}・金 +{PieceValues.Of(PieceType.GoldGeneral)}・角 +{PieceValues.Of(PieceType.Bishop)}・飛車 +{PieceValues.Of(PieceType.Rook)} など</size>\n\n" +
                $"ためられるのは {MatchConfig.EnergyMax} まで。"),
            Page("魔法は 3 種類", () =>
                $"左の一覧が、使える魔法です。右の数字がコスト（使うエナジー）。\n\n" +
                $"・{A("通常魔法")} … 守り・攻撃・移動。コストが安い\n" +
                $"・{A("必殺魔法")} … 広い範囲への大技\n" +
                $"・{A("超常魔法")} … とても強い切り札。{P("1 回の対局に 1 度だけ")}\n\n" +
                $"魔法を使うと{P("その番は終わり")}です（王将を動かす代わりに使います）。")),
            OpenMagicStep(), CloseMagicStep(),
            new TutorialStep
            {
                Begin = () => shielded = false,
                Text = () => $"飛車に王手されている！\n通常魔法{A("「盾」")}で守ろう。\n\n{MagicHow("Shield")}",
                Guide = MagicGuide("Shield", null, "盾で飛車の攻撃を受けよう"), Magic = new[] { "Shield" }, Ui = MagicRow("Shield"), Enemy = TakeMyKing, Repeats = true,
                Done = () =>
                {
                    shielded |= KingShielded;
                    return shielded && !KingShielded && MyKing != null;
                },
                DoneText = "盾が飛車の攻撃を防いだ！\n<size=80%>割れたあと、しばらくは張り直せません</size>", Hint = "「盾」で守ろう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(3, 4).Enemy(PieceType.SilverGeneral, 4, 3).Enemy(PieceType.GoldGeneral, 4, 4).Enemy(PieceType.Pawn, 4, 5).WithEnergy(10).WithDeck(KishiMagic), null,
            new TutorialStep
            {
                Text = () => $"通常魔法{A("「剣」")}で、前の 3 枚をまとめて斬ろう。\n<size=90%>{MagicHow("Sword")}\n④ {A("上")}を向いて {Key(SeatAction.Ok)}</size>",
                Guide = MagicGuide("Sword", () => $"{A("上")}を向いて {Key(SeatAction.Ok)}！"), Magic = new[] { "Sword" }, Ui = MagicRow("Sword"), Done = () => FoeCount <= 1, DoneText = "3 枚まとめて斬った！", Hint = "「剣」で前の 3 枚を斬ろう", MissAfter = 3f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(1, 4).Enemy(PieceType.Pawn, 5, 0).Enemy(PieceType.Pawn, 5, 1).Enemy(PieceType.Pawn, 5, 2).Enemy(PieceType.Bishop, 7, 1).Enemy(PieceType.Knight, 8, 1).Enemy(PieceType.SilverGeneral, 8, 2)
                .WithEnergy(25).WithDeck(KishiMagic), null,
            new TutorialStep
            {
                Text = () => $"必殺魔法{A("「破壊砲」")}で、縦 3 列を消し飛ばそう。\n<size=90%>{MagicHow("Cannon")}\n④ {A("枠の列")}を選んで {Key(SeatAction.Ok)}</size>\n<size=80%>王将のいる列には撃てません。</size>",
                Guide = MagicGuide("Cannon", () => $"カーソルを{A("黄色の枠")}の列へ動かして {Key(SeatAction.Ok)}！"), Magic = new[] { "Cannon" }, Ui = MagicRow("Cannon"), Cells = new[] { V(2, 1), V(3, 1), V(4, 1), V(5, 1) }, Done = () => FoeCount <= 1, DoneText = "敵陣に大穴があいた！", Hint = "「破壊砲」を撃とう", MissAfter = 5f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(5, 4).Enemy(PieceType.Rook, 7, 1).Enemy(PieceType.GoldGeneral, 7, 6).WithEnergy(40).WithDeck(KishiMagic), null,
            new TutorialStep
            {
                Text = () => $"超常魔法{A("「停止世界」")}で、{foe}の時間を止めよう。\n\n{MagicHow("TimeStop")}",
                Guide = MagicGuide("TimeStop"), Magic = new[] { "TimeStop" }, Ui = MagicRow("TimeStop"), Repeats = true, WaitsTurn = false, Done = () => game.IsTimeStopped, DoneText = "時間が止まった！", Hint = "「停止世界」を使ってみよう",
            },
            new TutorialStep
            {
                Text = () => CaughtKishiKing ? ReleaseHint() : $"止まっている間は、{A("何度も続けて")}動けます（10 回まで）。\n\nまっすぐ進んで、{A($"{foe}の王将を取ろう")}！",
                Guide = () => CaughtKishiKing ? ReleaseGuide() : $"まっすぐ進んで\n{A($"{foe}の王将")}を取ろう！",
                Cells = new[] { V(8, 4) }, Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => game.TutorialDefeated == Foe, DoneText = $"{foe}の王将を取った！",
                Failed = () => !game.IsTimeStopped && !game.TutorialDefeated.HasValue && game.IsTutorialSettled ? "時間が動き出してしまった！　もう一度やってみよう。" : null,
            }));
        c.Scenes.Add(Scene(null, Pages(
            RaidSkillPage("使える通常魔法", versus ? "（　）はコスト。編成で 3 つ選びます。" : "（　）はコスト。ボスによって、使う魔法が変わります。", SkillRank.Normal),
            RaidSkillPage("必殺魔法と超常魔法", versus ? "形勢をひっくり返す大技！　編成で 1 つずつ選びます。" : "形勢をひっくり返す大技！", SkillRank.Ultimate, SkillRank.Transcendent))));
        return c;
    }

    // ------------------------------------------------------------
    //  3. 錬成駒
    // ------------------------------------------------------------

    // 錬成の章。本将棋型の通常対局も同じ課題から始める
    TutorialChapter KishiForge()
    {
        bool versus = game.IsVersus;
        TutorialChapter c = new TutorialChapter { Title = versus ? "4. 錬成" : "3. 錬成駒", Summary = versus ? "エナジーで駒を作って置く。狙撃手・火薬・鳥・巨人。" : "エナジーで特別な駒を作って置く。王将 1 枚の心強い味方。" };
        PieceType type = game.ForgeRecipes.Any(r => r != null && r.pieceType == PieceType.Sniper) ? PieceType.Sniper : game.ForgeRecipes.First(r => r != null).pieceType;
        List<TutorialStep> steps = new List<TutorialStep> { ForgePlaceStep(type, a => a.to.x <= 2, "手前の 3 段のどこかに置こう。") };
        if (type == PieceType.Sniper)
        {
            steps.Add(new TutorialStep
            {
                Text = () => $"置いた駒も、あなたが動かします。\n① {A("狙撃手")}で {Key(SeatAction.Ok)}\n② {Key(SeatAction.Snipe)}：{A("「狙撃」")}\n③ {MoveKeys} で撃つ駒を選んで {Key(SeatAction.Ok)}\n<size=85%>どんなに遠くても撃てます（王将は撃てない）。</size>",
                GuideAsGoal = true, Guide = () => game.IsSelectingSnipeTarget ? $"{MoveKeys} で撃つ駒を選んで {Key(SeatAction.Ok)}"
                    : IsSelecting(PieceType.Sniper) ? $"{Key(SeatAction.Snipe)} で{A("「狙撃」")}！" : $"{A("狙撃手")}を {Key(SeatAction.Ok)} で選ぼう",
                Allow = a => a.type == MatchActionType.Snipe, Done = () => director.Did(MatchActionType.Snipe) > 0 && FoeCount <= 2, DoneText = "命中！", Hint = "狙撃手で狙撃してみよう", MissAfter = 4f,
            });
        }
        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(0, 4).Enemy(PieceType.Rook, 7, 1).Enemy(PieceType.GoldGeneral, 7, 6).WithEnergy(20).WithDeck(KishiMagic), Pages(
            Page("駒を錬成する", () =>
                $"エナジーで駒を作って、盤に置くのが{A("「錬成」")}。右上の一覧が、作れる駒です。\n\n" +
                $"・作るのと置くのを続けて行い、{P("1 手")}になる\n" +
                $"・置いた駒は、{(versus ? "ほかの駒" : "王将")}と同じように{A("自分で動かす")}\n" +
                (versus ? $"・{A("歩や金など、ふつうの将棋の駒")}も錬成できる" : $"・{A("王将の盾")}にしたり、遠くから攻めたりできる")),
            Page("特別な錬成駒", () => ForgeLines())), steps.ToArray()));
        return c;
    }

    // ------------------------------------------------------------
    //  勝ち方
    // ------------------------------------------------------------

    TutorialChapter KishiWin(int number)
    {
        TutorialChapter c = new TutorialChapter { Title = $"{number}. 勝ち方と腕だめし", Summary = "勝ち負けの決まりとコツ。最後に、棋士の王将をねらってみる。" };
        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(1, 4).Enemy(PieceType.GoldGeneral, 7, 3).Enemy(PieceType.GoldGeneral, 7, 5).Enemy(PieceType.Pawn, 6, 3).Enemy(PieceType.Pawn, 6, 4).Enemy(PieceType.Pawn, 6, 5).Enemy(PieceType.Bishop, 6, 7)
                .WithEnergy(45).WithDeck(KishiMagic), Pages(
            Page("勝ち負けとコツ", () =>
                $"{A("勝ち")}：棋士の王将を{A("取る")}、または{A("詰ませる")}（どう動いても助からない形にする）\n" +
                $"{P("負け")}：あなたの王将が取られる、または詰む\n\n" +
                $"　① 赤い枠（{P("王手")}）が出たら、まず逃げるか、盾で防ぐ\n" +
                $"　② 剣や破壊砲で駒を減らして、エナジーをかせぐ\n" +
                $"　③ {TimeStopCostText()} たまったら{A("停止世界")}！　一気に進んで王将を取り、{Key(SeatAction.Release)} で時間を動かす\n\n" +
                $"では腕だめし。魔法も錬成も、自由に使って勝とう。")),
            new TutorialStep
            {
                Begin = () => game.TutorialJudgesMate = true,
                Magic = KishiMagic, Forge = game.ForgeRecipes.Where(r => r != null).Select(r => r.pieceType).ToArray(), Allow = a => true, Repeats = true, Enemy = TakeMyKing,
                Text = () => CaughtKishiKing ? ReleaseHint() : $"{A("棋士の王将を取ろう！")}\nやり方は自由です。\n\n<size=90%>{Key(SeatAction.MagicMenu)}：魔法" + (game.ForgeRecipes.Count > 0 ? $"　／　{Key(SeatAction.ForgeMenu)}：錬成" : "") + $"\nヒント：{A("停止世界")}なら、続けて何度も動ける</size>",
                Guide = () => CaughtKishiKing ? ReleaseGuide() : AtFirst($"{A("棋士の王将を取ろう！")}\nやり方は自由です"),
                Done = () => game.TutorialDefeated == Foe, DoneText = "討伐成功！",
            }));
        return c;
    }

    // 停止世界の間に棋士の王将を取った（勝ちになるのは、時間が動き出してから）
    bool CaughtKishiKing => game.IsTimeStopped && !OnBoard(Foe, PieceType.King);
    string ReleaseHint() => $"{A("つかまえた！")}\n\n{Key(SeatAction.Release)} を押して時間を{A("動かす")}と、王将を取ったことになります。";

    string ReleaseGuide() => $"{Key(SeatAction.Release)} で時間を{A("動かそう")}！";

    string TimeStopCostText() => $"エナジーが {CostOf("TimeStop")}";
}

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// チュートリアルの内容：通常対局の本将棋型（手番制）。相手は、課題が決めた手を指すとき以外はパスする。
// 魔法と錬成の章は棋士戦と同じ操作なので、同じ課題を使う（TutorialLessons.Kishi.cs）
public partial class TutorialLessons
{
    List<TutorialChapter> BuildHonshogi()
    {
        return new List<TutorialChapter>
        {
            HonshogiMoves(), HonshogiEnergy(), KishiMagicChapter(), HonshogiForge(), HonshogiCapture(), MenuChapter(),
        };
    }

    // ------------------------------------------------------------
    //  1. 駒の動かし方
    // ------------------------------------------------------------

    TutorialChapter HonshogiMoves()
    {
        TutorialChapter c = new TutorialChapter { Title = "1. 駒の動かし方", Summary = "選ぶ・動かす・取り消す・成る・持ち駒を打つ。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 2, 4).CursorAt(2, 2), Pages(
            Page("ようこそ、本将棋型へ", () =>
                $"将棋をもとにした対戦ゲームです。{A("相手の王将を倒したら勝ち")}。\n\n" +
                $"・{A("手番制")}：自分と相手が、交代で 1 回ずつ行動します。\n" +
                $"・自分の番にできること … {A("駒を動かす")}・{A("持ち駒を打つ")}・{A("魔法")}・{A("錬成")}\n" +
                $"・手前（画面の下）があなたの駒、奥（上）が相手の駒です。\n\n" +
                $"将棋を知らなくても大丈夫。1 つずつ実際に試しながら覚えよう。\n" +
                $"このチュートリアルでは、相手はほとんど動きません。"),
            Page("カーソルで選んで動かす", () =>
                $"盤の上の{A("カーソル")}を動かして、駒とマスを選びます。\n\n" +
                $"　カーソルを動かす … {MoveKeys}{OrArrowKeys}\n" +
                $"　決定 … {Key(SeatAction.Ok)}\n" +
                $"　取り消す … {Key(SeatAction.Cancel)}\n\n" +
                $"「{A("駒を選ぶ → 行き先を選ぶ")}」の 2 回の決定で、駒が動きます。")),
            new TutorialStep
            {
                Text = () => $"{MoveKeys} でカーソルを{A("金")}（黄色の枠）に合わせて、{Key(SeatAction.Ok)} で選ぼう。",
                Guide = () => $"カーソルを{A("金")}に合わせて {Key(SeatAction.Ok)}",
                Cells = new[] { V(2, 4) }, WaitsTurn = false, DoneText = "選べた！",
                Done = () => IsSelecting(PieceType.GoldGeneral), Hint = "まず金を選ぼう",
            },
            new TutorialStep
            {
                Text = () => $"{A("光っているマス")}が、この駒の動けるところ。\n\nでも今は、{Key(SeatAction.Cancel)} で{A("取り消して")}みよう。\n<size=85%>違う駒を選んでしまっても、これでやり直せます。</size>",
                Guide = () => $"{Key(SeatAction.Cancel)} で{A("取り消して")}みよう",
                WaitsTurn = false, DoneText = "取り消せた！", Done = () => game.SelectedPiece == null, Hint = $"まだ動かさずに、取り消してみよう",
            },
            new TutorialStep
            {
                Text = () => $"もう一度{A("金")}を選んで、光っているマスのどれかに {Key(SeatAction.Ok)} で動かそう。",
                Guide = () => IsSelecting(PieceType.GoldGeneral) ? $"{A("光っているマス")}を選んで {Key(SeatAction.Ok)}" : $"もう一度{A("金")}を選ぼう",
                Cells = new[] { V(2, 4) }, Allow = a => a.type == MatchActionType.Move && a.from == new MatchSquare(2, 4),
                Done = () => director.Did(MatchActionType.Move) > 0, DoneText = "動かせた！\n1 回動かすと、相手の番になります", Hint = "金を動かしてみよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Rook, 1, 7).Mine(PieceType.Bishop, 1, 1).Mine(PieceType.Knight, 1, 3).Mine(PieceType.SilverGeneral, 1, 5)
                .Mine(PieceType.Pawn, 2, 3).Mine(PieceType.Lance, 0, 0).Mine(PieceType.GoldGeneral, 0, 6).CursorAt(1, 4), Pages(PieceMovesPage()),
            new TutorialStep
            {
                Text = () => $"いろいろな駒を選んで、{A("動けるマス")}を見てみよう。好きな駒を {A("3 回")}動かしたらクリア。\n\n動かした回数：{A($"{director.Did(MatchActionType.Move)} / 3")}\n<size=85%>桂馬は、前にいる歩を飛び越えられます。</size>",
                Guide = () => $"好きな駒を動かそう　あと {A(Mathf.Max(0, 3 - director.Did(MatchActionType.Move)).ToString())} 回",
                Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => director.Did(MatchActionType.Move) >= 3, DoneText = "動き方はばっちり！",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Pawn, 5, 2).CursorAt(5, 2), Pages(
            Page("成る（パワーアップ）", () =>
                $"駒は、{A("敵陣（奥の 3 段）")}に入ると{A("「成る」")}ことができます。裏返って、動ける範囲が広がります。\n\n" +
                $"・歩・香車・桂馬・銀 → {A("金と同じ動き")}\n" +
                $"・飛車 → {A("竜")}：飛車の動き ＋ 斜め 1 マス\n" +
                $"・角 → {A("馬")}：角の動き ＋ 縦横 1 マス\n" +
                $"・金と王将は成れません。\n\n" +
                $"敵陣に入るとき・敵陣の中で動くとき・敵陣から出るときに、「成る／成らない」を選べます。")),
            new TutorialStep
            {
                Text = () => $"{A("歩")}を 1 マス前へ進めて、{A("「成る」")}を選ぼう。\n\n<size=85%>選択肢は {MoveKeys} で切り替え、{Key(SeatAction.Ok)} で決定。</size>",
                Guide = () => game.IsWaitingForPromoteChoice ? $"{A("「はい」")}を選んで {Key(SeatAction.Ok)}" : $"{A("歩")}を 1 マス進めて{A("「成る」")}",
                Cells = new[] { V(5, 2), V(6, 2) }, Allow = a => a.type == MatchActionType.Move && a.promote, Done = () => At(6, 2) != null && At(6, 2).isPromoted,
                DoneText = "成った！\n歩が「と金」になりました", Hint = "今回は「成る」を選んでみよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Pawn, 4, 3).WithHand(PieceType.GoldGeneral).WithHand(PieceType.Pawn).CursorAt(4, 4), Pages(
            Page("持ち駒を打つ", () =>
                $"取った相手の駒は、{A("自分の「持ち駒」")}になります。動かす代わりに、空いているマスへ{A("打つ（置く）")}ことができます。\n\n" +
                $"　{Key(SeatAction.ForgeMenu)} で錬成メニューを開く → {MenuCycle} で駒を選んで {Key(SeatAction.Ok)} → マスを選んで {Key(SeatAction.Ok)}\n" +
                $"　持ち駒にある駒は、一覧に{A("「持駒×1」")}と出て、{A("エナジーなし")}で置けます。\n\n" +
                $"{P("打てないマス")}\n" +
                $"・{A("二歩")}：自分の歩（成っていないもの）がいる縦の列に、もう 1 枚の歩は打てない\n" +
                $"・もう動けなくなるマス（いちばん奥の段の歩・香車、奥の 2 段の桂馬）\n" +
                $"・歩を打って相手の王将を詰ませる手（打ち歩詰め）\n" +
                $"・本番の対局では、{P($"第 {MatchConfig.EnemyZoneDropLockTurns} ターンまでは敵陣に打てません")}")),
            new TutorialStep
            {
                Text = () => $"{Key(SeatAction.ForgeMenu)} でメニューを開き、持ち駒の{A("金")}か{A("歩")}を選んで {Key(SeatAction.Ok)}。\n光っているマスのどこかに打とう。\n\n<size=85%>やめるときは {Key(SeatAction.Cancel)}。</size>",
                Guide = HandGuide(PieceType.GoldGeneral, "好きなマス"),
                Allow = a => a.type == MatchActionType.Drop, Done = () => director.Did(MatchActionType.Drop) > 0, DoneText = "打てた！\n打つのも 1 回の行動です", Hint = "持ち駒を打ってみよう",
            }));

        return c;
    }

    // 吹き出しの文：持ち駒の type を打つまでの、次の 1 操作（place：置く場所の呼び名）
    System.Func<string> HandGuide(PieceType type, string place) => () => game.FocusDirectMenu == DirectMenu.ForgePlace
        ? $"{A(place)}を選んで {Key(SeatAction.Ok)}" : ForgeGuide(type)();

    // ------------------------------------------------------------
    //  2. エナジー
    // ------------------------------------------------------------

    TutorialChapter HonshogiEnergy()
    {
        TutorialChapter c = new TutorialChapter { Title = "2. エナジーのため方", Summary = "魔法スキルと錬成に使う「エナジー」が、いつ・どれだけ増えるか。" };
        int start = 0;
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 2, 4).WithEnergy(3).CursorAt(2, 4), Pages(
            Page("エナジーとは", () =>
                $"魔法スキルと駒の錬成に使うのが{A("エナジー")}です。今の量は、画面の右に出ています。\n\n" +
                $"増える方法は 2 つ。\n" +
                $"　① {A($"自分の番が来るたびに +{MatchConfig.PointsPerTurn}")}\n" +
                $"　② {A("駒を取る・取られる")}\n\n" +
                $"最大 {MatchConfig.EnergyMax} までためられます。まずは ① を確かめよう。")),
            new TutorialStep
            {
                Begin = () => start = Energy,
                Guide = () => director.Did(MatchActionType.Move) > 0 ? "次の自分の番を待とう" : "好きな駒を動かそう",
                Text = () => $"好きな駒を動かして、{A("次の自分の番")}を待とう。\n\n今のエナジー：{A(Energy.ToString())}",
                Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => director.Did(MatchActionType.Move) > 0 && Energy > start && game.IsTutorialPlayerTurn,
                DoneText = $"自分の番が来て +{MatchConfig.PointsPerTurn}！",
            }));

        int before = 0;
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Rook, 1, 2).Enemy(PieceType.Bishop, 6, 2).WithEnergy(3).CursorAt(1, 2), Pages(EnergyTablePage()),
            new TutorialStep
            {
                Begin = () => before = Energy,
                Text = () => $"{A("飛車")}をまっすぐ進めて、相手の{A("角")}（価値 {PieceValues.Of(PieceType.Bishop)}）を取ろう。\n相手の駒のいるマスへ動くと取れます。\n\n今のエナジー：{A(Energy.ToString())}",
                Guide = () => $"{A("飛車")}で相手の{A("角")}を取ろう",
                Cells = new[] { V(1, 2), V(6, 2) }, Allow = a => From(a, 1, 2) && To(a, 6, 2), Done = () => !OnBoard(Foe, PieceType.Bishop) && Energy > before,
                DoneText = $"取った！ +{PieceValues.CapturerGain(PieceType.Bishop)}\n取った角は、あなたの持ち駒になりました", Hint = "飛車で角を取ろう",
            }));
        return c;
    }

    // ------------------------------------------------------------
    //  4. 錬成駒
    // ------------------------------------------------------------

    TutorialChapter HonshogiForge()
    {
        TutorialChapter c = KishiForge(); // 狙撃手を置いて撃つ課題まで

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Lance, 1, 4).Enemy(PieceType.SilverGeneral, 5, 3).Enemy(PieceType.SilverGeneral, 5, 5).Enemy(PieceType.Pawn, 6, 4).Enemy(PieceType.GoldGeneral, 6, 5).WithEnergy(20).CursorAt(5, 4), null,
            ForgePlaceStep(PieceType.Gunpowder, a => To(a, 5, 4), "敵のまん中（黄色の枠）に置こう。", V(5, 4)),
            new TutorialStep
            {
                Text = () => $"{A("火薬")}は、{A("駒が重なると爆発")}して、まわり 3×3 の駒を敵も味方も消し飛ばします（王将は残る）。\n\n{A("香車")}を火薬のマスへ動かして、爆発させよう。",
                GuideAsGoal = true, Guide = () => $"{A("香車")}を{A("火薬")}に重ねて爆発させよう",
                Cells = new[] { V(1, 4), V(5, 4) }, Allow = a => From(a, 1, 4) && To(a, 5, 4), Done = () => FoeCount <= 1,
                DoneText = "ドカン！\n相手が踏んでも、狙撃しても爆発します", Hint = "香車を火薬に重ねよう", MissAfter = 4f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 0, 3).Enemy(PieceType.Pawn, 3, 7).WithEnergy(20).CursorAt(2, 7), null,
            ForgePlaceStep(PieceType.Bird, a => To(a, 2, 6) || To(a, 2, 7) || To(a, 2, 8), "相手の歩の手前（黄色の枠）に置こう。", V(2, 6), V(2, 7), V(2, 8)),
            new TutorialStep
            {
                Text = () => $"{A("鳥")}は前の 3 マス（左前・前・右前）に動けます。安く作れて、{A("炎上・落とし穴・壊れたマスの上でも平気")}です。\n\n鳥で相手の歩を取ろう。",
                GuideAsGoal = true, Guide = () => $"{A("鳥")}で相手の{A("歩")}を取ろう",
                Cells = new[] { V(3, 7) }, Allow = a => a.type == MatchActionType.Move && To(a, 3, 7), Done = () => FoeCount <= 1, DoneText = "取った！", Hint = "鳥で歩を取ろう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 0, 6).Enemy(PieceType.Pawn, 6, 1).Enemy(PieceType.SilverGeneral, 6, 2).Enemy(PieceType.Pawn, 6, 3).WithEnergy(20).CursorAt(2, 2), null,
            ForgePlaceStep(PieceType.Giant, a => To(a, 2, 2), "3×3 の大きな駒。黄色の枠を中央にして置こう。", V(2, 2)),
            new TutorialStep
            {
                Text = () => $"{A("巨人")}は、前へまっすぐ {A("1〜5 マス")}進み、ぶつかった横 3 マスの敵をまとめて取ります。{A($"{GiantRules.MaxHp} 回攻撃されるまで倒れません")}。\n\n巨人を選んで、敵のいるマス（黄色の枠）を指して突撃しよう。",
                GuideAsGoal = true, Guide = () => $"{A("巨人")}を{A("黄色の枠")}まで突撃させよう",
                Cells = new[] { V(6, 2) }, Allow = a => a.type == MatchActionType.Move && To(a, 6, 2), Done = () => FoeCount <= 1, DoneText = "3 枚まとめて取った！", Hint = "巨人を、敵にぶつかるマスまで進めよう", MissAfter = 4f,
            }));
        return c;
    }

    // ------------------------------------------------------------
    //  5. 敵の倒し方
    // ------------------------------------------------------------

    TutorialChapter HonshogiCapture()
    {
        TutorialChapter c = new TutorialChapter { Title = "5. 敵の倒し方と勝ち方", Summary = "取る・取った駒を使う・守られた敵・王手・詰み・王将の倒し方。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.SilverGeneral, 3, 3).Enemy(PieceType.GoldGeneral, 4, 4).CursorAt(3, 3), Pages(
            Page("敵を倒す 2 つの方法", () =>
                $"{A("① 取る")} … 相手の駒のいるマスへ動く・剣・弓矢・狙撃など\n" +
                $"　→ {A("自分の持ち駒になる")}。エナジーも入る。\n\n" +
                $"{A("② 消失させる")} … 火薬・ボム・隕石・炎上など\n" +
                $"　→ 盤から消えるだけ。持ち駒にもエナジーにもならない。\n\n" +
                $"取った駒は、成っていても{A("元の駒に戻って")}持ち駒になります。\n取って、打って、攻めをつなげるのが基本です。")),
            new TutorialStep
            {
                Text = () => $"{A("銀")}で、斜め前の{A("金")}を取ろう。",
                Cells = new[] { V(3, 3), V(4, 4) }, Allow = a => From(a, 3, 3) && To(a, 4, 4), Done = () => HandCount(PieceType.GoldGeneral) > 0, DoneText = "取った！", Hint = "銀で金を取ろう",
            },
            new TutorialStep
            {
                Text = () => $"取った{A("金")}を、すぐに使おう。\n{Key(SeatAction.ForgeMenu)} でメニューを開いて「金」を選び、好きなマスに打とう。",
                Guide = HandGuide(PieceType.GoldGeneral, "好きなマス"), Ui = ForgeRow(PieceType.GoldGeneral),
                Allow = a => a.type == MatchActionType.Drop, Done = () => OnBoard(Me, PieceType.GoldGeneral), DoneText = "取った駒が味方になった！", Hint = "取った金を打とう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Rook, 1, 4).Enemy(PieceType.GoldGeneral, 5, 4, p => p.shield = true).CursorAt(1, 4), Pages(
            Page("守られている敵", () =>
                $"1 回では取れない敵もいます。\n\n" +
                $"・{A("盾")}の駒 … 1 回目の攻撃をはじく（盾が割れる）。{A("もう一度")}攻撃すれば取れる\n" +
                $"・{A("巨人")} … {GiantRules.MaxHp} 回攻撃すると倒れる\n" +
                $"・{A("無敵")}の駒 … 取れない。効果が切れるまで近づかない\n\n" +
                $"盾は「取り」しか防げません。{P("爆発などの消失")}なら、盾ごと消せます。")),
            new TutorialStep
            {
                Text = () => $"盾をはった{A("金")}を、{A("飛車")}で攻撃しよう。まず 1 回目。",
                Cells = new[] { V(1, 4), V(5, 4) }, Allow = a => a.type == MatchActionType.Move && To(a, 5, 4), Done = () => director.Did(MatchActionType.Move) > 0 && At(5, 4) != null && !At(5, 4).hasShield,
                DoneText = "はじかれた！　でも盾は割れた", Hint = "飛車で金を攻撃しよう",
            },
            new TutorialStep
            {
                Text = () => $"盾はもうありません。{A("もう一度")}攻撃して取ろう。",
                Cells = new[] { V(5, 4) }, Allow = a => a.type == MatchActionType.Move && To(a, 5, 4), Done = () => FoeCount <= 1, DoneText = "取れた！", Hint = "もう一度、飛車で金を攻撃しよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.Rook, 6, 4).CursorAt(0, 4), Pages(
            Page("王手をかけられたら", () =>
                $"次の手で王将が取られる状態が{A("「王手」")}です。王手されると、王将に赤い枠が出ます。\n\n" +
                $"このゲームでは、王手を{P("無視して別の行動もできてしまいます")}。でも、次に王将を取られたら{P("負け")}です。\n\n" +
                $"守り方は 3 つ。\n" +
                $"　① 王将が{A("逃げる")}\n" +
                $"　② 王手している駒を{A("取る")}\n" +
                $"　③ 間に駒を置いて{A("さえぎる")}（魔法の盾や壁でも守れる）")),
            new TutorialStep
            {
                Text = () => $"相手の{A("飛車")}に王手されています！\n王将を選んで、{A("飛車の通り道から逃げよう")}。",
                Guide = () => $"{A("飛車の通り道")}から王将を逃がそう！",
                Cells = new[] { V(0, 4) }, Allow = a => From(a, 0, 4), Enemy = TakeMyKing, Done = () => director.Did(MatchActionType.Move) > 0 && !game.IsTutorialKingInCheck(Me), DoneText = "逃げられた！", Hint = "王将を逃がそう",
                MissAfter = 6f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Pawn, 6, 4).WithHand(PieceType.GoldGeneral).CursorAt(7, 4), Pages(
            Page("詰みにすれば勝ち", () =>
                $"王手をかけられていて、{A("どう動いても王将が助からない")}状態が{A("「詰み」")}です。詰みにした時点で勝ちになります。\n\n" +
                $"次の盤は「頭金」という基本の詰みの形です。\n" +
                $"相手の王将のすぐ前に{A("金")}を打つと、王将はどこへも逃げられず、金を取っても{A("後ろの歩")}に取り返されます。\n\n" +
                $"ほかに、同じ局面が 4 回くり返されると{A("千日手")}で引き分けになります（王手をかけ続けた側は負け）。")),
            new TutorialStep
            {
                Begin = () => game.TutorialJudgesMate = true,
                Text = () => $"持ち駒の{A("金")}を、相手の王将の{A("すぐ前")}（黄色の枠）に打って詰ませよう。",
                Guide = HandGuide(PieceType.GoldGeneral, "黄色の枠"), Ui = ForgeRow(PieceType.GoldGeneral),
                Cells = new[] { V(7, 4) }, Allow = a => a.type == MatchActionType.Drop && To(a, 7, 4), Done = () => game.TutorialDefeated == Foe, DoneText = "詰み！　あなたの勝ち！", Hint = "枠のマスに金を打とう", MissAfter = 5f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Bishop, 4, 0).Mine(PieceType.GoldGeneral, 1, 4).CursorAt(4, 0), Pages(
            Page("王将を直接取っても勝ち", () =>
                $"相手が王手に気づかなかったり、逃げなかったりしたら、{A("王将をそのまま取って")}も勝ちです。\n\n" +
                $"{P("王将に効かない攻撃")}もあります。\n" +
                $"・狙撃・弓矢は、王将を狙えない\n" +
                $"・爆発では、王将は倒れない\n" +
                $"・隕石・ボム・破壊砲は、王将を巻き込む場所には使えない\n\n" +
                $"だから最後は、駒を動かして王将を追いつめよう。")),
            new TutorialStep
            {
                Begin = () => game.TutorialJudgesMate = false,
                Text = () => $"相手の王将が、{A("角")}の通り道にいます。そのまま{A("王将を取ろう")}！",
                Guide = () => $"{A("角")}で相手の{A("王将")}を取ろう！",
                Cells = new[] { V(4, 0), V(8, 4) }, Allow = a => a.type == MatchActionType.Move && To(a, 8, 4), Done = () => game.TutorialDefeated == Foe, DoneText = "王将を倒した！　あなたの勝ち！", Hint = "角で王将を取ろう", MissAfter = 5f,
            }));
        return c;
    }

    // 相手の手：プレイヤーの王将を取れるなら取る（取れなければパス）
    static MatchAction TakeMyKing(GameSystem g)
    {
        return g.LegalActions(PlayerType.Player2).Find(a => a.type == MatchActionType.Move && g.Board.GetPieceAt(a.to.x, a.to.y) is GamePiece p
            && p.player == PlayerType.Player1 && p.type == PieceType.King);
    }
}

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// チュートリアルの内容：本将棋型（手番制）。相手は、課題が決めた手を指すとき以外はパスする
public partial class TutorialLessons
{
    List<TutorialChapter> BuildHonshogi()
    {
        return new List<TutorialChapter>
        {
            HonshogiMoves(), HonshogiEnergy(), HonshogiMagic(), HonshogiForge(), HonshogiCapture(), MenuChapter(),
        };
    }

    // ------------------------------------------------------------
    //  1. 駒の動かし方
    // ------------------------------------------------------------

    TutorialChapter HonshogiMoves()
    {
        TutorialChapter c = new TutorialChapter { Title = "1. 駒の動かし方", Summary = "選ぶ・動かす・取り消す・成る・持ち駒を打つ・必殺技。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 2, 4).CursorAt(2, 2), Pages(
            Page("ようこそ、本将棋型へ", () =>
                $"将棋をもとにした対戦ゲームです。{A("相手の王将を倒したら勝ち")}。\n\n" +
                $"・{A("手番制")}：自分と相手が、交代で 1 回ずつ行動します。\n" +
                $"・自分の番にできること … {A("駒を動かす")}・{A("持ち駒を打つ")}・{A("必殺技")}・{A("魔法スキル")} など\n" +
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
                Cells = new[] { V(2, 4) }, WaitsTurn = false, DoneText = "選べた！",
                Done = () => IsSelecting(PieceType.GoldGeneral), Hint = "まず金を選ぼう",
            },
            new TutorialStep
            {
                Text = () => $"{A("光っているマス")}が、この駒の動けるところ。\n\nでも今は、{Key(SeatAction.Cancel)} で{A("取り消して")}みよう。\n<size=85%>違う駒を選んでしまっても、これでやり直せます。</size>",
                WaitsTurn = false, DoneText = "取り消せた！", Done = () => game.SelectedPiece == null, Hint = $"まだ動かさずに、取り消してみよう",
            },
            new TutorialStep
            {
                Text = () => $"もう一度{A("金")}を選んで、光っているマスのどれかに {Key(SeatAction.Ok)} で動かそう。",
                Cells = new[] { V(2, 4) }, Allow = a => a.type == MatchActionType.Move && a.from == new MatchSquare(2, 4),
                Done = () => director.Did(MatchActionType.Move) > 0, DoneText = "動かせた！\n1 回動かすと、相手の番になります", Hint = "金を動かしてみよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Rook, 1, 7).Mine(PieceType.Bishop, 1, 1).Mine(PieceType.Knight, 1, 3).Mine(PieceType.SilverGeneral, 1, 5)
                .Mine(PieceType.Pawn, 2, 3).Mine(PieceType.Lance, 0, 0).Mine(PieceType.GoldGeneral, 0, 6).CursorAt(1, 4), Pages(PieceMovesPage()),
            new TutorialStep
            {
                Text = () => $"いろいろな駒を選んで、{A("動けるマス")}を見てみよう。好きな駒を {A("3 回")}動かしたらクリア。\n\n動かした回数：{A($"{director.Did(MatchActionType.Move)} / 3")}\n<size=85%>桂馬は、前にいる歩を飛び越えられます。</size>",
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
                Cells = new[] { V(5, 2), V(6, 2) }, Allow = a => a.type == MatchActionType.Move && a.promote, Done = () => At(6, 2) != null && At(6, 2).isPromoted,
                DoneText = "成った！\n歩が「と金」になりました", Hint = "今回は「成る」を選んでみよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Pawn, 4, 3).WithHand(PieceType.GoldGeneral).WithHand(PieceType.Pawn).CursorAt(4, 4), Pages(
            Page("持ち駒を打つ", () =>
                $"取った相手の駒は、{A("自分の「持ち駒」")}になります。動かす代わりに、空いているマスへ{A("打つ（置く）")}ことができます。\n\n" +
                $"　{Key(SeatAction.Hand)} で持ち駒を開く → 左右で駒を選んで {Key(SeatAction.Ok)} → マスを選んで {Key(SeatAction.Ok)}\n\n" +
                $"{P("打てないマス")}\n" +
                $"・{A("二歩")}：自分の歩（成っていないもの）がいる縦の列に、もう 1 枚の歩は打てない\n" +
                $"・もう動けなくなるマス（いちばん奥の段の歩・香車、奥の 2 段の桂馬）\n" +
                $"・歩を打って相手の王将を詰ませる手（打ち歩詰め）\n" +
                $"・本番の対局では、{P($"第 {MatchConfig.EnemyZoneDropLockTurns} ターンまでは敵陣に打てません")}")),
            new TutorialStep
            {
                Text = () => $"{Key(SeatAction.Hand)} で持ち駒を開き、駒を選んで {Key(SeatAction.Ok)}。\n光っているマスのどこかに打とう。\n\n<size=85%>やめるときは {Key(SeatAction.Cancel)}。</size>",
                Allow = a => a.type == MatchActionType.Drop, Done = () => director.Did(MatchActionType.Drop) > 0, DoneText = "打てた！\n打つのも 1 回の行動です", Hint = "持ち駒を打ってみよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Lance, 1, 2, p => p.moveCount = 2).Enemy(PieceType.Pawn, 4, 2).Enemy(PieceType.SilverGeneral, 5, 2).Enemy(PieceType.GoldGeneral, 7, 2)
                .CursorAt(1, 3), Pages(
            Page("必殺技", () =>
                $"駒は、{A("決まった回数だけ動く")}と「必殺技」を使えるようになります（使うと、また 0 回から）。\n\n<size=90%>" +
                string.Join("\n", SpecialMoveLines()) + "</size>\n\n" +
                $"使い方：駒を選んで {Key(SeatAction.Special)}（銀と王将には必殺技がありません）")),
            new TutorialStep
            {
                Text = () => $"この{A("香車")}は、もう必殺技を使えます。\n香車を選んで {Key(SeatAction.Special)} で{A("「貫通槍」")}を発動しよう。前の敵をまとめて取れます。",
                Cells = new[] { V(1, 2) }, Allow = a => a.type == MatchActionType.Special, Done = () => director.Did(MatchActionType.Special) > 0 && FoeCount <= 2,
                DoneText = "一気に取った！", Hint = "ふつうに動かさずに、必殺技を使ってみよう", MissAfter = 4f,
            }));
        return c;
    }

    static IEnumerable<string> SpecialMoveLines()
    {
        SpecialMoveBook book = Resources.Load<SpecialMoveBook>("SpecialMoveBook");
        if (book == null) yield break;
        foreach (SpecialMoveBook.Entry e in book.entries)
        {
            if (e.move != null) yield return $"・{PieceNames.Full(e.pieceType)}「{A(e.move.moveName)}」{e.move.requiredMoves} 回 … {Lead(e.move.description, 48)}";
        }
    }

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
                Cells = new[] { V(1, 2), V(6, 2) }, Allow = a => From(a, 1, 2) && To(a, 6, 2), Done = () => !OnBoard(Foe, PieceType.Bishop) && Energy > before,
                DoneText = $"取った！ +{PieceValues.CapturerGain(PieceType.Bishop)}\n取った角は、あなたの持ち駒になりました", Hint = "飛車で角を取ろう",
            }));
        return c;
    }

    // ------------------------------------------------------------
    //  3. 魔法スキル
    // ------------------------------------------------------------

    TutorialChapter HonshogiMagic()
    {
        TutorialChapter c = new TutorialChapter { Title = "3. 魔法スキル", Summary = "通常魔法 → 必殺魔法 → 超常魔法の順に使ってみる。取り消し方も。" };

        // 通常魔法：盾（選ぶ → 取り消す → 使う）
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 1, 3).Mine(PieceType.Rook, 1, 6).WithEnergy(20).CursorAt(1, 3), Pages(MagicRanksPage(),
            Page("魔法の使い方と、取り消し方", () =>
                $"1. 左の一覧から{A("魔法を選ぶ")}（{(PadInput.ShowPadLabels ? "RT＋ボタン" : "クリック")}）\n" +
                $"2. {A("対象を選ぶ")}：光っている駒やマスにカーソルを合わせて {Key(SeatAction.Ok)}\n" +
                $"3. 発動！　このとき初めてエナジーを払います\n\n" +
                $"{P("取り消したいとき")}\n" +
                $"対象を選んでいる途中で {Key(SeatAction.Cancel)}。{A("エナジーは減りません")}し、手番もそのままです。\n\n" +
                $"{P("手番を使う魔法・使わない魔法")}\n" +
                $"ほとんどの魔法は、使うと駒を動かす代わりになり、相手の番になります。中には、使ったあとに続けて動ける魔法もあります。")),
            SelectMagicStep(0), CancelMagicStep(),
            new TutorialStep
            {
                Text = () => $"今度は本当に使おう。もう一度{A("「盾」")}を選び、守りたい駒に {Key(SeatAction.Ok)}。\n\n<size=85%>盾の駒は、相手に取られそうになっても 1 回だけ防ぎます。</size>",
                Magic = new[] { "Shield" }, Ui = MagicButton(0), Done = () => game.TutorialPieces(Me).Exists(p => p.hasShield), DoneText = $"盾をはった！\nエナジー -{CostOf("Shield")}",
                Hint = "「盾」を使ってみよう",
            }));

        // 通常魔法：剣（向き）
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 3, 4).Enemy(PieceType.Pawn, 4, 3).Enemy(PieceType.SilverGeneral, 4, 4).Enemy(PieceType.Pawn, 4, 5).WithEnergy(20).CursorAt(3, 4), null,
            new TutorialStep
            {
                Text = () => $"次は{A("「剣」")}。選んだ駒の前の 3 マスを、まとめて斬る魔法です。\n\n① {MagicKey(1)}\n② {A("金")}を選ぶ\n③ {MoveKeys} で{A("向き")}を選び、{Key(SeatAction.Ok)} で発動\n<size=85%>③で {Key(SeatAction.Cancel)} を押すと、駒選びに戻ります。</size>",
                Magic = new[] { "Sword" }, Ui = MagicButton(1), Cells = new[] { V(4, 3), V(4, 4), V(4, 5) }, Done = () => FoeCount <= 1, DoneText = "3 枚まとめて取った！",
                Hint = "「剣」で前の 3 枚を斬ろう", MissAfter = 2.5f,
            }));

        // 通常魔法：手番を使わない魔法
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Rook, 1, 4).Enemy(PieceType.Pawn, 5, 4).Enemy(PieceType.GoldGeneral, 5, 7).WithEnergy(20).WithDeck("Shield", "Sword", "DoubleTurn", "Meteor", "Invincible").CursorAt(1, 4), Pages(
            Page("手番を使わない魔法", () =>
                $"{A("2回行動")}（コスト {CostOf("DoubleTurn")}）は、{P("手番を使わない魔法")}です。使っても自分の番のままで、そのあと{A("2 回続けて行動")}できます。\n\n" +
                $"ほかに、駒入替・爆発・王将複製も手番を使いません。\n" +
                $"組み合わせると、1 回の番でたくさんのことができます。")),
            new TutorialStep
            {
                Text = () => $"左の一覧の{A("「2回行動」")}を使おう。\n<size=85%>対象を選ばない魔法は、選ぶとすぐに発動します。{(PadInput.ShowPadLabels ? $"（{game.KeysOf(Me).SkillLabel(2)}）" : "")}</size>",
                Magic = new[] { "DoubleTurn" }, Ui = MagicButton(2), Done = () => director.Did(MatchActionType.Magic) > 0, DoneText = "まだあなたの番です", WaitsTurn = false, Hint = "先に「2回行動」を使おう",
            },
            new TutorialStep
            {
                Text = () => $"{A("飛車")}で歩を取り、続けて{A("金")}も取ろう。\n\n残りの行動：{A(Mathf.Max(0, 2 - director.Did(MatchActionType.Move)).ToString())}",
                Allow = a => a.type == MatchActionType.Move && a.from == new MatchSquare(director.Did(MatchActionType.Move) == 0 ? 1 : 5, 4) && To(a, 5, director.Did(MatchActionType.Move) == 0 ? 4 : 7),
                Cells = new[] { V(5, 4), V(5, 7) }, Repeats = true, Done = () => FoeCount <= 1, DoneText = "2 回続けて動けた！", Hint = "飛車で歩 → 金の順に取ろう",
            }));
        TutorialScene list = Scene(null, SkillListPages(SkillRank.Normal, 6, "通常魔法は、このほかにもたくさんあります。編成で 3 つ選べます。").ToList());
        c.Scenes.Add(list);

        AddUltimate(c);
        AddTranscendent(c, V(2, 6), "飛車", new TutorialStep
        {
            Text = () => $"無敵の{A("飛車")}を動かして、敵を{A("突き抜けて")}みよう。\n通り道にいる敵を、まとめて倒せます。",
            Cells = new[] { V(2, 6), V(7, 6) }, Allow = a => From(a, 2, 6) && a.to.x >= 6, Done = () => director.Did(MatchActionType.Move) > 0 && FoeCount <= 3, DoneText = "まとめて突破！", Hint = "飛車を、敵の向こうまで動かそう", MissAfter = 3f,
        });
        return c;
    }

    // 魔法を選ぶだけ・取り消すだけの課題（盾）
    TutorialStep SelectMagicStep(int slot) => new TutorialStep
    {
        Text = () => $"まずは{A("通常魔法「盾」")}。\n{MagicKey(slot)} で選ぼう。",
        Magic = new[] { TutorialBoard.DefaultDeck[slot] }, MagicSelectOnly = true, Ui = MagicButton(slot), WaitsTurn = false, DoneText = "対象を選ぶ状態になった",
        Done = () => game.IsSelectingSkillTarget, Hint = "まず「盾」を選ぼう",
    };

    TutorialStep CancelMagicStep()
    {
        return new TutorialStep
        {
            Text = () => $"使える駒が光っています。\nここで、{Key(SeatAction.Cancel)} を押して{A("取り消して")}みよう。\n\n<size=85%>エナジーが減らないことも確かめよう：{A(Energy.ToString())}</size>",
            Magic = new[] { "Shield" }, MagicSelectOnly = true, WaitsTurn = false, DoneText = "取り消せた！エナジーはそのまま",
            Done = () => !game.IsSelectingSkillTarget, Hint = "まだ使わずに、取り消してみよう",
        };
    }

    // 必殺魔法（隕石）。両方の戦闘型で共通
    void AddUltimate(TutorialChapter c)
    {
        bool delayed = game.IsRealtime;
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 1, 4).Enemy(PieceType.Pawn, 5, 3).Enemy(PieceType.Pawn, 5, 4).Enemy(PieceType.Pawn, 5, 5).Enemy(PieceType.SilverGeneral, 4, 3).Enemy(PieceType.GoldGeneral, 4, 5)
                .WithEnergy(20).CursorAt(3, 4), Pages(
            Page("必殺魔法", () =>
                $"4 つ目の枠は{A("必殺魔法")}。コストは高めですが、盤面をひっくり返す力があります。編成で 1 つ選びます。\n\n" +
                string.Join("\n", SkillsOf(SkillRank.Ultimate, game.Policy.HasTurns).Select(SkillLine)) + "\n\n" +
                $"{P("注意")}：隕石や破壊砲は{A("自分の駒も巻き込みます")}。魔法で「消失」させた駒は持ち駒にならず、エナジーももらえません。")),
            new TutorialStep
            {
                Text = () => $"{A("「隕石」")}で、固まっている 5 枚を消し飛ばそう。\n\n① {MagicKey(3)}\n② 落とす{A("中心のマス")}（3×3）を選んで {Key(SeatAction.Ok)}" + (delayed ? "\n<size=85%>少したってから落ちてきます。</size>" : "") + $"\n<size=85%>取り消しは、通常魔法と同じ {Key(SeatAction.Cancel)}。</size>",
                Magic = new[] { "Meteor" }, Ui = MagicButton(3), Cells = new[] { V(4, 4) }, Allow = a => a.Target.y == 4 && (a.Target.x == 4 || a.Target.x == 5), Done = () => FoeCount <= 1,
                DoneText = "大爆発！\n落ちたマスは、しばらく炎上します", Hint = "5 枚とも巻き込める、枠のマスを中心に選ぼう", MissAfter = delayed ? 8f : 4f,
            }));
    }

    // 超常魔法（無敵）。from の駒（name）にかけて、最後の課題 after を試す
    void AddTranscendent(TutorialChapter c, Vector2Int from, string name, TutorialStep after)
    {
        System.Func<TutorialBoard> board = () =>
        {
            TutorialBoard b = TutorialBoard.Kings().Enemy(PieceType.Pawn, 2, 1).WithEnergy(MatchConfig.EnergyMax).CursorAt(from.x, from.y);
            if (game.IsRealtime) b.Enemy(PieceType.GoldGeneral, 1, 4).Enemy(PieceType.SilverGeneral, 2, 4);
            else b.Mine(PieceType.Rook, from.x, from.y).Enemy(PieceType.Pawn, 4, 6).Enemy(PieceType.SilverGeneral, 5, 6).Enemy(PieceType.GoldGeneral, 6, 6);
            b.CheckUnlock = true;
            return b;
        };
        c.Scenes.Add(Scene(null, Pages(TranscendentPage())));
        c.Scenes.Add(Scene(board, null,
            new TutorialStep
            {
                Text = () => $"相手の駒が自陣に入り、駒の数も負けている……。\n{A("超常魔法が解放")}されます！",
                Done = () => game.IsTranscendentUnlocked(Me) && game.IsTutorialSettled, DoneText = "解放された！", WaitsTurn = false, Repeats = true,
            },
            new TutorialStep
            {
                Text = () => $"超常魔法{A("「無敵」")}を、{A(name)}にかけよう。\n\n① {MagicKey(4)}\n② {name}を選んで {Key(SeatAction.Ok)}\n\n<size=85%>取り消しは、ほかの魔法と同じ {Key(SeatAction.Cancel)}。</size>",
                Magic = new[] { "Invincible" }, Ui = MagicButton(4), Cells = new[] { from }, Allow = a => a.Target == new MatchSquare(from.x, from.y),
                Done = () => PieceRules.IsInvincible(At(from.x, from.y)), DoneText = "虹色に光る無敵状態！", Hint = $"「無敵」を{name}にかけよう", MissAfter = 4f,
            },
            after));
        c.Scenes.Add(Scene(null, SkillListPages(SkillRank.Transcendent, 6, "超常魔法は 6 種類。編成で 1 つ選びます。").ToList()));
    }

    // ------------------------------------------------------------
    //  4. 錬成駒
    // ------------------------------------------------------------

    TutorialChapter HonshogiForge()
    {
        TutorialChapter c = new TutorialChapter { Title = "4. 錬成駒", Summary = "エナジーで特別な駒を作り、盤に置いて使う。狙撃手・火薬・鳥・巨人。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 1, 4).Enemy(PieceType.Rook, 6, 1).Enemy(PieceType.Pawn, 5, 1).Enemy(PieceType.GoldGeneral, 7, 6).WithEnergy(20).CursorAt(1, 2), Pages(
            Page("錬成とは", () =>
                $"エナジーを使って{A("ふつうの将棋にはない駒")}を作るのが「錬成」です。画面の右上に、作れる駒が並びます。\n\n" +
                $"1. {A("作る")} … {ForgeKeysText}\n" +
                $"2. 作った駒は{A("持ち駒")}に入る\n" +
                $"3. {A("置く")} … ふつうの持ち駒と同じ。{Key(SeatAction.Hand)} → 駒を選んで {Key(SeatAction.Ok)} → マスを選んで {Key(SeatAction.Ok)}\n\n" +
                $"{P("錬成は手番を使いません")}。エナジーがあれば、同じ番に作って、すぐに置けます（置くのは 1 回の行動）。\n" +
                $"錬成は取り消せないので、作る前にコストを確かめよう。"), ForgeListPage()),
            ForgeStep(PieceType.Sniper), DropStep(PieceType.Sniper, a => a.to.x <= 2, "手前の空いたマスに置こう", "手前の 3 段に置いてみよう"),
            new TutorialStep
            {
                Text = () => $"置いた{A("狙撃手")}を選んで {Key(SeatAction.Snipe)} で{A("「狙撃」")}。\n撃つ駒を選んで {Key(SeatAction.Ok)}。\n\n<size=85%>どんなに遠くても、間に駒がいても撃てます（王将は撃てません）。取った駒は持ち駒になります。</size>",
                Allow = a => a.type == MatchActionType.Snipe, Done = () => director.Did(MatchActionType.Snipe) > 0 && FoeCount <= 3, DoneText = "命中！\n狙撃は 1 回の行動です", Hint = "狙撃手で狙撃してみよう", MissAfter = 4f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Lance, 1, 4).Enemy(PieceType.SilverGeneral, 5, 3).Enemy(PieceType.SilverGeneral, 5, 5).Enemy(PieceType.Pawn, 6, 4).Enemy(PieceType.GoldGeneral, 6, 5).WithEnergy(20).CursorAt(5, 4), null,
            ForgeStep(PieceType.Gunpowder), DropStep(PieceType.Gunpowder, a => To(a, 5, 4), "敵のまん中（黄色の枠）に置こう", "枠のマスに置こう", V(5, 4)),
            new TutorialStep
            {
                Text = () => $"{A("火薬")}は、{A("駒が重なると爆発")}して、まわり 3×3 の駒を敵も味方も消し飛ばします（王将は残る）。\n\n{A("香車")}を火薬のマスへ動かして、爆発させよう。",
                Cells = new[] { V(1, 4), V(5, 4) }, Allow = a => From(a, 1, 4) && To(a, 5, 4), Done = () => FoeCount <= 1,
                DoneText = "ドカン！\n相手が踏んでも、狙撃しても爆発します", Hint = "香車を火薬に重ねよう", MissAfter = 4f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 0, 3).Enemy(PieceType.Pawn, 3, 7).WithEnergy(20).CursorAt(2, 7), null,
            ForgeStep(PieceType.Bird), DropStep(PieceType.Bird, a => To(a, 2, 6) || To(a, 2, 7) || To(a, 2, 8), "相手の歩の手前（黄色の枠）に置こう", "枠のマスに置こう", V(2, 6), V(2, 7), V(2, 8)),
            new TutorialStep
            {
                Text = () => $"{A("鳥")}は前の 3 マス（左前・前・右前）に動けます。安く作れて、{A("炎上・落とし穴・壊れたマスの上でも平気")}です。\n\n鳥で相手の歩を取ろう。",
                Cells = new[] { V(3, 7) }, Allow = a => a.type == MatchActionType.Move && To(a, 3, 7), Done = () => FoeCount <= 1, DoneText = "取った！", Hint = "鳥で歩を取ろう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 0, 6).Enemy(PieceType.Pawn, 6, 1).Enemy(PieceType.SilverGeneral, 6, 2).Enemy(PieceType.Pawn, 6, 3).WithEnergy(20).CursorAt(2, 2), null,
            ForgeStep(PieceType.Giant), DropStep(PieceType.Giant, a => To(a, 2, 2), "3×3 の大きな駒なので、置くときは中央のマス（黄色の枠）を選ぶ", "枠のマスを中央にして置こう", V(2, 2)),
            new TutorialStep
            {
                Text = () => $"{A("巨人")}は、前へまっすぐ {A("1〜5 マス")}進み、ぶつかった横 3 マスの敵をまとめて取ります。{A($"{GiantRules.MaxHp} 回攻撃されるまで倒れません")}。\n\n巨人を選んで、敵のいるマス（黄色の枠）を指して突撃しよう。",
                Cells = new[] { V(6, 2) }, Allow = a => a.type == MatchActionType.Move && To(a, 6, 2), Done = () => FoeCount <= 1, DoneText = "3 枚まとめて取った！", Hint = "巨人を、敵にぶつかるマスまで進めよう", MissAfter = 4f,
            }));
        return c;
    }

    TutorialStep ForgeStep(PieceType type) => new TutorialStep
    {
        Text = () => $"{A($"「{PieceNames.Full(type)}」")}（コスト {ForgeCost(type)}）を錬成しよう。\n\n{ForgeKey(type)}\n\nエナジー：{A(Energy.ToString())}",
        Forge = new[] { type }, Ui = ForgeButton(type), Done = () => HandCount(type) > 0 || OnBoard(Me, type), DoneText = "持ち駒に入った！", WaitsTurn = false,
        Hint = $"先に「{PieceNames.Full(type)}」を錬成しよう",
    };

    TutorialStep DropStep(PieceType type, System.Func<MatchAction, bool> where, string text, string hint, params Vector2Int[] cells) => new TutorialStep
    {
        Text = () => $"{Key(SeatAction.Hand)} で持ち駒を開き、{A(PieceNames.Full(type))}を選んで {Key(SeatAction.Ok)}。\n\n{text}。",
        Cells = cells, Allow = a => a.type == MatchActionType.Drop && a.piece == type && where(a), Done = () => OnBoard(Me, type), DoneText = "置けた！", Hint = hint,
    };

    // ------------------------------------------------------------
    //  5. 敵の倒し方
    // ------------------------------------------------------------

    TutorialChapter HonshogiCapture()
    {
        TutorialChapter c = new TutorialChapter { Title = "5. 敵の倒し方と勝ち方", Summary = "取る・取った駒を使う・守られた敵・王手・詰み・王将の倒し方。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.SilverGeneral, 3, 3).Enemy(PieceType.GoldGeneral, 4, 4).CursorAt(3, 3), Pages(
            Page("敵を倒す 2 つの方法", () =>
                $"{A("① 取る")} … 相手の駒のいるマスへ動く・必殺技・剣・弓矢・狙撃など\n" +
                $"　→ {A("自分の持ち駒になる")}。エナジーも入る。\n\n" +
                $"{A("② 消失させる")} … 火薬・ボム・隕石・落とし穴・炎上など\n" +
                $"　→ 盤から消えるだけ。持ち駒にもエナジーにもならない。\n\n" +
                $"取った駒は、成っていても{A("元の駒に戻って")}持ち駒になります。\n取って、打って、攻めをつなげるのが基本です。")),
            new TutorialStep
            {
                Text = () => $"{A("銀")}で、斜め前の{A("金")}を取ろう。",
                Cells = new[] { V(3, 3), V(4, 4) }, Allow = a => From(a, 3, 3) && To(a, 4, 4), Done = () => HandCount(PieceType.GoldGeneral) > 0, DoneText = "取った！", Hint = "銀で金を取ろう",
            },
            new TutorialStep
            {
                Text = () => $"取った{A("金")}を、すぐに使おう。\n{Key(SeatAction.Hand)} で持ち駒を開いて、好きなマスに打とう。",
                Allow = a => a.type == MatchActionType.Drop, Done = () => OnBoard(Me, PieceType.GoldGeneral), DoneText = "取った駒が味方になった！", Hint = "取った金を打とう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Rook, 1, 4).Enemy(PieceType.GoldGeneral, 5, 4, p => p.shield = true).CursorAt(1, 4), Pages(
            Page("守られている敵", () =>
                $"1 回では取れない敵もいます。\n\n" +
                $"・{A("盾")}の駒 … 1 回目の攻撃をはじく（盾が割れる）。{A("もう一度")}攻撃すれば取れる\n" +
                $"・{A("カウンター")}の駒 … 攻撃を無効にして、反撃してくることがある\n" +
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

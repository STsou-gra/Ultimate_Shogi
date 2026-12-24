using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// チュートリアルの内容：合戦将棋型（リアルタイム）。プレイヤーが動かすのは王将だけで、ほかの駒は味方が動かす。
// 課題の間は、味方も相手も台本（TutorialAllyPlays・TutorialEnemyPlays）の手だけを指す
public partial class TutorialLessons
{
    List<TutorialChapter> BuildKassen()
    {
        return new List<TutorialChapter>
        {
            KassenMoves(), KassenEnergy(), KassenMagic(), KassenForge(), KassenCapture(), MenuChapter(),
        };
    }

    // ------------------------------------------------------------
    //  1. 駒の動かし方
    // ------------------------------------------------------------

    TutorialChapter KassenMoves()
    {
        TutorialChapter c = new TutorialChapter { Title = "1. 駒の動かし方", Summary = "手番のない戦い。王将の動かし方と、自分で動く味方の駒。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Pawn, 2, 2).Mine(PieceType.Pawn, 2, 6).CursorAt(1, 2), Pages(
            Page("ようこそ、合戦将棋型へ", () =>
                $"将棋の駒で戦う、{A("リアルタイム")}の対戦です。{A("相手の王将を倒したら勝ち")}。\n\n" +
                $"・{P("手番はありません")}。時間は止まらず、両軍が同時に動きます。\n" +
                $"・あなたが動かすのは{A("王将だけ")}。ほかの駒は{A("味方が自動で")}動かします。\n" +
                $"・あなたのもう 1 つの仕事は、{A("魔法スキル")}と{A("錬成")}で味方を助けること。\n\n" +
                $"手前（画面の下）があなたの軍、奥（上）が相手の軍です。\n" +
                $"説明を読んでいる間は時間が止まるので、落ち着いて読もう。"),
            Page("王将を選んで動かす", () =>
                $"盤の上の{A("カーソル")}を動かして、王将とマスを選びます。\n\n" +
                $"　カーソルを動かす … {MoveKeys}（または矢印キー）\n" +
                $"　決定 … {Key(SeatAction.Ok)}\n" +
                $"　取り消す … {Key(SeatAction.Cancel)}\n\n" +
                $"「{A("王将を選ぶ → 行き先を選ぶ")}」の 2 回の決定で動きます。王将は、まわり 8 マスへ 1 マスずつ動けます。")),
            new TutorialStep
            {
                Text = () => $"{MoveKeys} でカーソルを{A("王将")}（黄色の枠）に合わせて、{Key(SeatAction.Ok)} で選ぼう。",
                Cells = new[] { V(0, 4) }, WaitsTurn = false, DoneText = "選べた！", Done = () => IsSelecting(PieceType.King), Hint = "まず王将を選ぼう",
            },
            new TutorialStep
            {
                Text = () => $"{A("光っているマス")}が、動けるところ。\n\nでも今は、{Key(SeatAction.Cancel)} で{A("取り消して")}みよう。",
                WaitsTurn = false, DoneText = "取り消せた！", Done = () => game.SelectedPiece == null, Hint = "まだ動かさずに、取り消してみよう",
            },
            new TutorialStep
            {
                Text = () => $"今度は王将を {A("3 回")}動かそう。手番はないので、{A("続けて何度でも")}動けます。\n\n動かした回数：{A($"{director.Did(MatchActionType.Move)} / 3")}\n<size=85%>動いた直後の {MatchPolicy.TicksToSec(game.Policy.PieceCooldownTicks):0.#} 秒だけは、同じ駒を動かせません。</size>",
                Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => director.Did(MatchActionType.Move) >= 3, DoneText = "王将の操作はばっちり！",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Rook, 1, 7).Mine(PieceType.Pawn, 2, 4).Mine(PieceType.SilverGeneral, 1, 2).Enemy(PieceType.Pawn, 6, 7).CursorAt(0, 4), Pages(
            PieceMovesPage(),
            Page("味方の駒は、自分で考えて動く", () =>
                $"王将以外の駒は、{A("味方が自動で")}動かします。あなたが指示する必要はありません。味方がすること：\n\n" +
                $"・駒を動かす・相手の駒を取る\n" +
                $"・{A("成る")}（敵陣＝奥の 3 段に入ると、動ける範囲が広がる）\n" +
                $"・{A("持ち駒を打つ")}（取った駒を、空いたマスに置く）\n" +
                $"・{A("必殺技")}（何回か動いた駒が使える、強力な技）\n\n" +
                $"・本番では、始まってから {P($"{game.Policy.Ruleset.Durations.DropLockSec:0} 秒")}たつまで、敵陣に駒を打てません。\n\n" +
                $"動き方を知っておくと、味方がどこを攻めているかがわかります。")),
            new TutorialStep
            {
                Begin = () =>
                {
                    Ally(1.0f, g => MatchAction.Move(V(2, 4), V(3, 4), false));
                    Ally(2.6f, g => MatchAction.Move(V(1, 2), V(2, 3), false));
                    Ally(4.2f, g => MatchAction.Move(V(1, 7), V(6, 7), true));
                },
                Text = () => $"{A("味方の動きを見ていよう。")}\n歩 → 銀 → 飛車の順に動きます。飛車は相手の歩を取って成ります。\n\n<size=85%>その間も、王将は自由に動かせます。</size>",
                Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => FoeCount <= 1, DoneText = "味方が戦ってくれる！",
            }));
        return c;
    }

    void Ally(float delay, System.Func<GameSystem, MatchAction> choose) => game.TutorialAllyPlays(delay, choose);

    // ------------------------------------------------------------
    //  2. エナジー
    // ------------------------------------------------------------

    TutorialChapter KassenEnergy()
    {
        TutorialChapter c = new TutorialChapter { Title = "2. エナジーのため方", Summary = "魔法スキルと錬成に使う「エナジー」が、いつ・どれだけ増えるか。" };
        int start = 0;
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().WithEnergy(0).CursorAt(0, 4), Pages(
            Page("エナジーとは", () =>
                $"魔法スキルと駒の錬成に使うのが{A("エナジー")}です。今の量は、画面の右に出ています。\n\n" +
                $"増える方法は 2 つ。\n" +
                $"　① {A("時間がたつと自動で増える（1 秒に 1）")}\n" +
                $"　② {A("駒を取る・取られる")}（味方の駒が取っても、あなたに入る）\n\n" +
                $"最大 {MatchConfig.EnergyMax} までためられます。あふれるともったいないので、どんどん使おう。\nまずは ① を確かめよう。")),
            new TutorialStep
            {
                Begin = () => start = Energy,
                Text = () => $"時間がたつのを待って、エナジーを {A("5")} ためよう。\n\n今のエナジー：{A(Energy.ToString())}",
                Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => Energy >= start + 5, DoneText = "たまった！",
            }));
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.Bishop, 1, 4).CursorAt(0, 4), Pages(EnergyTablePage()),
            new TutorialStep
            {
                Text = () => $"{A("王将")}で、目の前の{A("角")}（価値 {PieceValues.Of(PieceType.Bishop)}）を取ろう。\n相手の駒のいるマスへ動くと取れます。",
                Cells = new[] { V(0, 4), V(1, 4) }, Allow = a => To(a, 1, 4), Done = () => !OnBoard(Foe, PieceType.Bishop),
                DoneText = $"取った！ +{PieceValues.CapturerGain(PieceType.Bishop)}\n角は持ち駒になり、味方が打ってくれます", Hint = "王将で角を取ろう",
            }));
        return c;
    }

    // ------------------------------------------------------------
    //  3. 魔法スキル
    // ------------------------------------------------------------

    TutorialChapter KassenMagic()
    {
        TutorialChapter c = new TutorialChapter { Title = "3. 魔法スキル", Summary = "通常魔法 → 必殺魔法 → 超常魔法の順に使ってみる。取り消し方も。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 1, 3).Mine(PieceType.Rook, 1, 6).WithEnergy(20).CursorAt(1, 3), Pages(MagicRanksPage(),
            Page("魔法の使い方と、取り消し方", () =>
                $"1. {A("魔法を選ぶ")} … 数字キー 1〜5、または左の一覧をクリック（パッドは RT＋ボタン）\n" +
                $"2. {A("対象を選ぶ")} … 光っている駒やマスにカーソルを合わせて {Key(SeatAction.Ok)}。{A("味方の駒にもかけられます")}\n" +
                $"3. 発動！　このとき初めてエナジーを払います\n\n" +
                $"{P("取り消したいとき")}\n" +
                $"対象を選んでいる途中で {Key(SeatAction.Cancel)}。{A("エナジーは減りません")}。\n\n" +
                $"{P("注意")}：選んでいる間も{A("時間は進みます")}。本番では、危なくなったらすぐに取り消して王将を逃がそう。")),
            SelectMagicStep(0), CancelMagicStep(),
            new TutorialStep
            {
                Text = () => $"今度は本当に使おう。もう一度{A("「盾」")}を選び、守りたい駒に {Key(SeatAction.Ok)}。\n\n<size=85%>盾の駒は、相手に取られそうになっても 1 回だけ防ぎます。</size>",
                Magic = new[] { "Shield" }, Ui = MagicButton(0), Done = () => game.TutorialPieces(Me).Exists(p => p.hasShield), DoneText = $"盾をはった！\nエナジー -{CostOf("Shield")}", Hint = "「盾」を使ってみよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 3, 4).Enemy(PieceType.Pawn, 4, 3).Enemy(PieceType.SilverGeneral, 4, 4).Enemy(PieceType.Pawn, 4, 5).WithEnergy(20).CursorAt(3, 4), null,
            new TutorialStep
            {
                Text = () => $"次は{A("「剣」")}。選んだ駒の前の 3 マスを、まとめて斬る魔法です。\n\n① {MagicKey(1)}\n② 味方の{A("金")}を選ぶ\n③ {MoveKeys} で{A("向き")}を選び、{Key(SeatAction.Ok)} で発動\n<size=85%>③で {Key(SeatAction.Cancel)} を押すと、駒選びに戻ります。</size>",
                Magic = new[] { "Sword" }, Ui = MagicButton(1), Cells = new[] { V(4, 3), V(4, 4), V(4, 5) }, Done = () => FoeCount <= 1, DoneText = "3 枚まとめて取った！", Hint = "「剣」で前の 3 枚を斬ろう",
            }));
        c.Scenes.Add(Scene(null, SkillListPages(SkillRank.Normal, 6, "通常魔法は、このほかにもたくさんあります。編成で 3 つ選べます。").ToList()));

        AddUltimate(c);
        AddTranscendent(c, V(0, 4), "王将", new TutorialStep
        {
            Text = () => $"無敵の{A("王将")}は、{A("2 マス先")}まで動けます。前の敵を{A("突き抜けて")}みよう。\n通り道にいる敵を、まとめて倒せます。\n\n<size=85%>無敵は 10 秒で切れます。</size>",
            Cells = new[] { V(0, 4), V(2, 4) }, Allow = a => To(a, 2, 4), Done = () => FoeCount <= 2, DoneText = "まとめて突破！", Hint = "王将を、2 マス前（枠のマス）へ動かそう",
        });
        return c;
    }

    // ------------------------------------------------------------
    //  4. 錬成駒
    // ------------------------------------------------------------

    TutorialChapter KassenForge()
    {
        TutorialChapter c = new TutorialChapter { Title = "4. 錬成駒", Summary = "エナジーで特別な駒を作ると、味方が盤に置いて使ってくれる。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 1, 4).Enemy(PieceType.Rook, 6, 1).Enemy(PieceType.Pawn, 5, 1).Enemy(PieceType.GoldGeneral, 7, 6).WithEnergy(20).CursorAt(0, 4), Pages(
            Page("錬成とは", () =>
                $"エナジーを使って{A("ふつうの将棋にはない駒")}を作るのが「錬成」です。画面の右上に、作れる駒が並びます。\n\n" +
                $"1. {A("作る")} … Z・X・C・V、または右上のボタン（パッドは LT＋十字キー → LT＋A）\n" +
                $"2. 作った駒は{A("持ち駒")}に入る\n" +
                $"3. {A("置く・使うのは味方")}。良さそうな場所を選んで、自動で置いて動かしてくれます\n\n" +
                $"あなたは「いつ・どの駒を作るか」を決めるだけ。\n" +
                $"錬成は取り消せないので、魔法に使うエナジーと相談しながら作ろう。"), ForgeListPage()),
            ForgeStep(PieceType.Sniper),
            Watch(() => Ally(1f, g => MatchAction.Drop(PieceType.Sniper, V(1, 1))), () => OnBoard(Me, PieceType.Sniper), "味方が、狙撃手を置きます。見ていよう。", "置いてくれた！"),
            Watch(() => Ally(1.2f, g => MatchAction.Snipe(V(1, 1), V(6, 1))), () => !OnBoard(Foe, PieceType.Rook),
                $"{A("狙撃手")}は動けませんが、{A("どんなに遠くの敵でも")}撃って取れます（王将は撃てない）。\n\n味方が狙撃するのを見ていよう。", "飛車に命中！")));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Lance, 1, 4).Enemy(PieceType.SilverGeneral, 5, 3).Enemy(PieceType.SilverGeneral, 5, 5).Enemy(PieceType.Pawn, 6, 4).Enemy(PieceType.GoldGeneral, 6, 5).WithEnergy(20).CursorAt(0, 4), null,
            ForgeStep(PieceType.Gunpowder),
            Watch(() =>
                {
                    Ally(1f, g => MatchAction.Drop(PieceType.Gunpowder, V(5, 4)));
                    Ally(4f, g => MatchAction.Move(V(1, 4), V(5, 4), false));
                }, () => FoeCount <= 1,
                $"{A("火薬")}は、{A("駒が重なると爆発")}して、まわり 3×3 の駒を敵も味方も消し飛ばします（王将は残る）。\n\n味方が敵の中に置いて、香車で爆発させます。見ていよう。", "ドカン！\n相手が踏んでも爆発します")));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 0, 3).Enemy(PieceType.Pawn, 3, 7).WithEnergy(20).CursorAt(0, 4), null,
            ForgeStep(PieceType.Bird),
            Watch(() =>
                {
                    Ally(1f, g => MatchAction.Drop(PieceType.Bird, V(2, 7)));
                    Ally(3f, g => MatchAction.Move(V(2, 7), V(3, 7), false));
                }, () => FoeCount <= 1,
                $"{A("鳥")}は前の 3 マス（左前・前・右前）に動けます。安く作れて、{A("炎上・落とし穴・壊れたマスの上でも平気")}です。\n\n味方が使うのを見ていよう。", "歩を取った！")));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.GoldGeneral, 0, 6).Enemy(PieceType.Pawn, 6, 1).Enemy(PieceType.SilverGeneral, 6, 2).Enemy(PieceType.Pawn, 6, 3).WithEnergy(20).CursorAt(0, 4), null,
            ForgeStep(PieceType.Giant),
            Watch(() =>
                {
                    Ally(1f, g => MatchAction.Drop(PieceType.Giant, V(2, 2)));
                    Ally(3.5f, g => MatchAction.Move(V(2, 2), V(6, 2), false));
                }, () => FoeCount <= 1,
                $"{A("巨人")}は 3×3 マスの大きな駒。前へまっすぐ {A("1〜5 マス")}進み、ぶつかった横 3 マスの敵をまとめて取ります。{A($"{GiantRules.MaxHp} 回攻撃されるまで倒れません")}。\n\n味方が使うのを見ていよう。", "3 枚まとめて取った！")));
        return c;
    }

    // 味方の台本を見ている課題（王将は動かせる）
    static TutorialStep Watch(System.Action begin, System.Func<bool> done, string text, string doneText) => new TutorialStep
    {
        Begin = begin, Text = () => text, Done = done, DoneText = doneText, Repeats = true, Hint = "味方が動くのを見ていよう",
    };

    // ------------------------------------------------------------
    //  5. 敵の倒し方
    // ------------------------------------------------------------

    TutorialChapter KassenCapture()
    {
        TutorialChapter c = new TutorialChapter { Title = "5. 敵の倒し方と勝ち方", Summary = "取る・守られた敵・王将の守り方・王将の倒し方。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.GoldGeneral, 1, 4, p => p.shield = true).CursorAt(0, 4), Pages(
            Page("敵を倒す 2 つの方法", () =>
                $"{A("① 取る")} … 相手の駒のいるマスへ動く・必殺技・剣・弓矢・狙撃など\n" +
                $"　→ {A("自分の持ち駒になる")}（味方が打つ）。エナジーも入る。\n\n" +
                $"{A("② 消失させる")} … 火薬・ボム・隕石・落とし穴・炎上など\n" +
                $"　→ 盤から消えるだけ。持ち駒にもエナジーにもならない。\n\n" +
                $"王将も、まわりの敵を取れます。{P("ただし、近づきすぎると取られます")}。"),
            Page("守られている敵", () =>
                $"1 回では取れない敵もいます。\n\n" +
                $"・{A("盾")}の駒 … 1 回目の攻撃をはじく（盾が割れる）。{A("もう一度")}攻撃すれば取れる\n" +
                $"・{A("カウンター")}の駒 … 攻撃を無効にして、反撃してくることがある\n" +
                $"・{A("巨人")} … {GiantRules.MaxHp} 回攻撃すると倒れる\n" +
                $"・{A("無敵")}の駒 … 取れない。効果が切れるまで近づかない\n\n" +
                $"盾は「取り」しか防げません。{P("爆発などの消失")}なら、盾ごと消せます。")),
            new TutorialStep
            {
                Text = () => $"目の前の{A("金")}には盾があります。\n王将で {A("2 回")}攻撃して倒そう。\n\n攻撃した回数：{A(director.Did(MatchActionType.Move).ToString())}",
                Cells = new[] { V(1, 4) }, Allow = a => To(a, 1, 4), Repeats = true, Done = () => FoeCount <= 1, DoneText = "盾を割って取った！", Hint = "王将で、目の前の金を攻撃しよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.Rook, 6, 4).CursorAt(0, 4), Pages(
            Page("自分の王将を守る", () =>
                $"あなたの王将が取られたら{P("負け")}です。\n\n" +
                $"・合戦将棋型には「王手」の知らせも「詰み」もありません。{A("自分の目で")}敵の通り道を見て、危なければすぐに逃げよう。\n" +
                $"・間に合わないときは、王将に{A("「盾」")}をかけておくと 1 回防げます。\n" +
                $"・王将は、味方の後ろにいるのが安全です。")),
            new TutorialStep
            {
                Begin = () => game.TutorialEnemyPlays(9f, TakeMyKing),
                Text = () => $"相手の{A("飛車")}が、王将をまっすぐ狙っています！\n{P("取られる前に")}、王将を{A("飛車の通り道から逃がそう")}。",
                Cells = new[] { V(0, 4) }, Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => !game.IsTutorialKingInCheck(Me), DoneText = "逃げられた！", Hint = "王将を逃がそう",
            }));

        c.Scenes.Add(Scene(() => new TutorialBoard().Mine(PieceType.King, 5, 4).Enemy(PieceType.King, 7, 3).Mine(PieceType.Rook, 1, 0).CursorAt(5, 4), Pages(
            Page("相手の王将を倒せば勝ち", () =>
                $"相手の{A("王将を取った瞬間に勝ち")}です。味方の駒が取っても、あなたの王将が取っても構いません。\n\n" +
                $"{P("王将に効かない攻撃")}もあります。\n" +
                $"・狙撃・弓矢は、王将を狙えない\n" +
                $"・爆発では、王将は倒れない\n" +
                $"・隕石・ボム・破壊砲は、王将を巻き込む場所には使えない\n\n" +
                $"魔法と錬成で相手の守りをくずし、最後は駒で王将を取ろう。")),
            new TutorialStep
            {
                Text = () => $"相手の{A("王将")}が近くにいます。\nあなたの王将で近づいて、{A("取ってしまおう")}！",
                Cells = new[] { V(7, 3) }, Allow = a => a.type == MatchActionType.Move, Repeats = true, Done = () => game.TutorialDefeated == Foe, DoneText = "王将を倒した！　あなたの勝ち！",
            }));
        return c;
    }
}

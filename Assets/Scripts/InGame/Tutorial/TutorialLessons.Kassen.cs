using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// チュートリアルの内容：通常対局の合戦将棋型（リアルタイム）。王将の直接操作・魔法・錬成は討伐任務と同じ（部品は TutorialLessons.Raid.cs）。
// プレイヤーが動かすのは王将だけで、ほかの駒は味方が動かす。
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
        TutorialChapter c = new TutorialChapter { Title = "1. 駒の動かし方", Summary = "手番のない戦い。王将の動き・攻撃と、自分で動く味方の駒。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Pawn, 2, 2).Mine(PieceType.Pawn, 2, 6), Pages(
            Page("ようこそ、合戦将棋型へ", () =>
                $"将棋の駒で戦う、{A("リアルタイム")}の対戦です。{A("相手の王将を倒したら勝ち")}。\n\n" +
                $"・{P("手番はありません")}。時間は止まらず、両軍が同時に動きます。\n" +
                $"・あなたが動かすのは{A("王将だけ")}。ほかの駒は{A("味方が自動で")}動かします。\n" +
                $"・あなたのもう 1 つの仕事は、{A("魔法")}と{A("錬成")}で味方を助けること。\n\n" +
                $"手前（画面の下）があなたの軍、奥（上）が相手の軍です。\n" +
                $"説明を読んでいる間は時間が止まるので、落ち着いて読もう。")),
            new TutorialStep
            {
                Text = () => $"{KingKeys} で\n王将を動かそう。{A("斜め")}にも動けます。\n\n{A("黄色の枠")}のマスまで行ってみよう。",
                Guide = () => $"{KingKeys} で\n{A("黄色の枠")}まで動こう",
                Cells = new[] { V(3, 5) }, Allow = Free, Repeats = true, Done = () => KingAt(3, 5), DoneText = "いい動き！",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(2, 4).Enemy(PieceType.SilverGeneral, 3, 4), Pages(
            Page("攻撃する", () =>
                $"敵のいるマスへは、ただ進んでも入れません。\n\n" +
                $"{AttackKeys} を{A("押しながら")}、敵のほうへ進むと{A("攻撃")}です。\n\n" +
                $"・攻撃した敵の駒は{A("取れて")}、あなたの持ち駒になる\n" +
                $"・攻撃は {game.Policy.Mode.KingAttackCooldownSec:0.0} 秒ごとに続けてできる")),
            new TutorialStep
            {
                Text = () => $"目の前の{A("銀")}を取ろう。\n\n{AttackKeys} を押しながら {A("上")}へ進む。",
                Guide = () => $"{AttackKeys} を{A("押しながら")} {A("上")}で攻撃！",
                Cells = new[] { V(3, 4) }, Allow = Free, Repeats = true, Done = () => !OnBoard(Foe, PieceType.SilverGeneral), DoneText = "取った！",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Rook, 1, 7).Mine(PieceType.Pawn, 2, 4).Mine(PieceType.SilverGeneral, 1, 2).Enemy(PieceType.Pawn, 6, 7), Pages(
            PieceMovesPage(),
            Page("味方の駒は、自分で考えて動く", () =>
                $"王将以外の駒は、{A("味方が自動で")}動かします。あなたが指示する必要はありません。味方がすること：\n\n" +
                $"・駒を動かす・相手の駒を取る\n" +
                $"・{A("成る")}（敵陣＝奥の 3 段に入ると、動ける範囲が広がる）\n" +
                $"・{A("持ち駒を打つ")}（取った駒を、空いたマスに置く。あなたが置くこともできる）\n\n" +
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
                Guide = () => A("味方の動きを見ていよう"),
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
        TutorialChapter c = new TutorialChapter { Title = "2. エナジーのため方", Summary = "魔法と錬成に使う「エナジー」が、いつ・どれだけ増えるか。" };
        int start = 0;
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().WithEnergy(0), Pages(
            Page("エナジーとは", () =>
                $"魔法と駒の錬成に使うのが{A("エナジー")}です。今の量は、画面の右に出ています。\n\n" +
                $"増える方法は 2 つ。\n" +
                $"　① {A("時間がたつと自動で増える（1 秒に 1）")}\n" +
                $"　② {A("駒を取る・取られる")}（味方の駒が取っても、あなたに入る）\n\n" +
                $"最大 {MatchConfig.EnergyMax} までためられます。あふれるともったいないので、どんどん使おう。\nまずは ① を確かめよう。")),
            new TutorialStep
            {
                Begin = () => start = Energy,
                Text = () => $"時間がたつのを待って、エナジーを {A("5")} ためよう。\n\n今のエナジー：{A(Energy.ToString())}",
                Guide = () => $"エナジーをためよう　{A($"{Mathf.Clamp(Energy - start, 0, 5)} / 5")}",
                Allow = Free, Repeats = true, Done = () => Energy >= start + 5, DoneText = "たまった！",
            }));
        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.Bishop, 1, 4), Pages(EnergyTablePage()),
            new TutorialStep
            {
                Text = () => $"{A("王将")}で、目の前の{A("角")}（価値 {PieceValues.Of(PieceType.Bishop)}）を取ろう。\n\n{AttackKeys} を押しながら {A("上")}へ進む。",
                Guide = () => $"{AttackKeys} を{A("押しながら")} {A("上")}で、{A("角")}を取ろう",
                Cells = new[] { V(1, 4) }, Allow = Free, Repeats = true, Done = () => !OnBoard(Foe, PieceType.Bishop),
                DoneText = $"取った！ +{PieceValues.CapturerGain(PieceType.Bishop)}\n角は、あなたの持ち駒になりました", Hint = "王将で角を取ろう",
            }));
        return c;
    }

    // ------------------------------------------------------------
    //  3. 魔法
    // ------------------------------------------------------------

    TutorialChapter KassenMagic()
    {
        TutorialChapter c = new TutorialChapter { Title = "3. 魔法", Summary = "通常・必殺・超常の 3 種類の魔法を使ってみる。取り消し方も。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().WithEnergy(10).WithDeck(RaidMagic), Pages(MagicRanksPage()),
            OpenMagicStep(), CloseMagicStep(),
            new TutorialStep
            {
                Text = () => $"通常魔法{A("「盾」")}を使おう。\n\n{MagicHow("Shield")}",
                Guide = MagicGuide("Shield"), Magic = new[] { "Shield" }, Ui = MagicRow("Shield"), Allow = Free, Repeats = true, Done = () => KingShielded, DoneText = "盾を張った！\n攻撃を 1 回防ぎます", Hint = "「盾」を使ってみよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(3, 4).Enemy(PieceType.Pawn, 4, 3).Enemy(PieceType.SilverGeneral, 4, 4).Enemy(PieceType.Pawn, 4, 5).WithEnergy(20).WithDeck(RaidMagic), null,
            new TutorialStep
            {
                Text = () => $"通常魔法{A("「剣」")}で、前の 3 枚をまとめて斬ろう。\n<size=90%>{MagicHow("Sword")}\n④ {A("上")}を向いて {Key(SeatAction.Ok)}</size>",
                Guide = MagicGuide("Sword", () => $"{A("上")}を向いて {Key(SeatAction.Ok)}！"), Magic = new[] { "Sword" }, Ui = MagicRow("Sword"), Allow = a => a.type == MatchActionType.Magic, Done = () => FoeCount <= 1, DoneText = "3 枚まとめて斬った！", Hint = "「剣」で前の 3 枚を斬ろう", MissAfter = 3f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.Pawn, 5, 3).Enemy(PieceType.Pawn, 5, 4).Enemy(PieceType.Pawn, 5, 5).Enemy(PieceType.SilverGeneral, 4, 3).Enemy(PieceType.GoldGeneral, 4, 5).WithEnergy(25).WithDeck(RaidMagic), null,
            new TutorialStep
            {
                Text = () => $"必殺魔法{A("「隕石」")}で、固まっている 5 枚を消し飛ばそう。\n<size=90%>{MagicHow("Meteor")}\n④ {A("枠のマス")}を中心にして {Key(SeatAction.Ok)}</size>\n<size=80%>3×3 に落ちます。少したつと落ちてくる。</size>",
                Guide = MagicGuide("Meteor", () => $"カーソルを{A("黄色の枠")}へ動かして {Key(SeatAction.Ok)}！", "もうすぐ落ちてくる……"), Magic = new[] { "Meteor" }, Ui = MagicRow("Meteor"), Cells = new[] { V(4, 4) },
                Allow = a => a.type == MatchActionType.Magic && a.Target.y == 4 && (a.Target.x == 4 || a.Target.x == 5), Done = () => FoeCount <= 1,
                DoneText = "大爆発！\n落ちたマスは、しばらく炎上します", Hint = "5 枚とも巻き込める、枠のマスを中心に選ぼう", MissAfter = 8f,
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kishi(5, 4).Enemy(PieceType.Rook, 7, 1).Enemy(PieceType.GoldGeneral, 7, 6).WithEnergy(40).WithDeck(RaidMagic), null,
            new TutorialStep
            {
                Text = () => $"超常魔法{A("「停止世界」")}で、時間を止めよう。\n\n{MagicHow("TimeStop")}",
                Guide = MagicGuide("TimeStop"), Magic = new[] { "TimeStop" }, Ui = MagicRow("TimeStop"), Allow = Free, Repeats = true, WaitsTurn = false, Done = () => game.IsTimeStopped, DoneText = "時間が止まった！", Hint = "「停止世界」を使ってみよう",
            },
            new TutorialStep
            {
                Text = () => CaughtKishiKing ? ReleaseHint() : $"動けるのは{A("あなただけ")}。\n\n今のうちに近づいて、{A("相手の王将を攻撃しよう")}！\n<size=85%>{AttackKeys} を押しながら進む</size>",
                Guide = () => CaughtKishiKing ? ReleaseGuide() : $"動けるのは{A("あなただけ")}！\n{AttackKeys}＋{A("上")}で{A("王将")}を攻撃！",
                Cells = new[] { V(8, 4) }, Allow = Free, Repeats = true, Done = () => game.TutorialDefeated == Foe, DoneText = "相手の王将を取った！",
                Failed = () => !game.IsTimeStopped && !game.TutorialDefeated.HasValue && game.IsTutorialSettled ? "時間が動き出してしまった！　もう一度やってみよう。" : null,
            }));
        c.Scenes.Add(Scene(null, Pages(
            RaidSkillPage("使える通常魔法", "（　）はコスト。編成できるのは、全部の魔法から 8 つまでです。", SkillRank.Normal),
            RaidSkillPage("必殺魔法と超常魔法", "形勢をひっくり返す大技！　超常魔法を編成できるのは 1 つまでです。", SkillRank.Ultimate, SkillRank.Transcendent))));
        return c;
    }

    // ------------------------------------------------------------
    //  4. 錬成
    // ------------------------------------------------------------

    TutorialChapter KassenForge()
    {
        TutorialChapter c = new TutorialChapter { Title = "4. 錬成", Summary = "エナジーで駒を作って置くと、味方が動かしてくれる。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.Rook, 6, 1).Enemy(PieceType.Pawn, 5, 1).Enemy(PieceType.GoldGeneral, 7, 6).WithEnergy(20).WithDeck(RaidMagic), Pages(
            Page("駒を錬成する", () =>
                $"エナジーで駒を作って、盤に置くのが{A("「錬成」")}。右上の一覧が、作れる駒です。\n\n" +
                $"・置く場所は{A("あなたが")}選ぶ。置いた駒は{A("味方が自動で")}動かす\n" +
                $"・{A("歩や金など、ふつうの将棋の駒")}も錬成できる\n" +
                $"・取った駒（持ち駒）は一覧に{A("「持駒×1」")}と出て、{A("エナジーなし")}で置ける\n\n" +
                $"魔法に使うエナジーと相談しながら作ろう。"),
            Page("特別な錬成駒", () => ForgeLines())),
            ForgePlaceStep(PieceType.Sniper, a => a.to.x <= 2, "手前の 3 段のどこかに置こう。"),
            Watch(() => Ally(1.2f, g => MatchAction.Snipe(SquareOf(PieceType.Sniper), V(6, 1))), () => !OnBoard(Foe, PieceType.Rook),
                $"{A("狙撃手")}は動けませんが、{A("どんなに遠くの敵でも")}撃って取れます（王将は撃てない）。\n\n味方が狙撃するのを見ていよう。", "飛車に命中！")));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Mine(PieceType.Lance, 1, 4).Enemy(PieceType.SilverGeneral, 5, 3).Enemy(PieceType.SilverGeneral, 5, 5).Enemy(PieceType.Pawn, 6, 4).Enemy(PieceType.GoldGeneral, 6, 5).WithEnergy(20).WithDeck(RaidMagic), null,
            ForgePlaceStep(PieceType.Gunpowder, a => To(a, 5, 4), "敵のまん中（黄色の枠）に置こう。", V(5, 4)),
            Watch(() => Ally(1.2f, g => MatchAction.Move(V(1, 4), V(5, 4), false)), () => FoeCount <= 1,
                $"{A("火薬")}は、{A("駒が重なると爆発")}して、まわり 3×3 の駒を敵も味方も消し飛ばします（王将は残る）。\n\n味方が香車で爆発させます。見ていよう。", "ドカン！\n相手が踏んでも爆発します")));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.Pawn, 6, 1).Enemy(PieceType.SilverGeneral, 6, 2).Enemy(PieceType.Pawn, 6, 3).WithEnergy(20).WithDeck(RaidMagic), null,
            ForgePlaceStep(PieceType.Giant, a => To(a, 2, 2), "3×3 の大きな駒。黄色の枠を中央にして置こう。", V(2, 2)),
            Watch(() => Ally(1.2f, g => MatchAction.Move(V(2, 2), V(6, 2), false)), () => FoeCount <= 1,
                $"{A("巨人")}は、前へまっすぐ {A("1〜5 マス")}進み、ぶつかった横 3 マスの敵をまとめて取ります。{A($"{GiantRules.MaxHp} 回攻撃されるまで倒れません")}。\n\n味方が使うのを見ていよう。", "3 枚まとめて取った！")));
        return c;
    }

    // 自分の type の駒のマス（課題で置いた駒）
    Vector2Int SquareOf(PieceType type)
    {
        GamePiece p = game.TutorialPieces(Me).Find(x => x.type == type);
        return p != null ? V(p.X, p.Y) : V(0, 0);
    }

    // 味方の台本を見ている課題（王将は動かせる）
    static TutorialStep Watch(System.Action begin, System.Func<bool> done, string text, string doneText) => new TutorialStep
    {
        Begin = begin, Text = () => text, Guide = () => A("味方が動くのを見ていよう"), Done = done, DoneText = doneText, Repeats = true, Hint = "味方が動くのを見ていよう",
    };

    // ------------------------------------------------------------
    //  5. 敵の倒し方
    // ------------------------------------------------------------

    TutorialChapter KassenCapture()
    {
        TutorialChapter c = new TutorialChapter { Title = "5. 敵の倒し方と勝ち方", Summary = "守られた敵・王将の守り方・王将の倒し方。" };

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.GoldGeneral, 1, 4, p => p.shield = true), Pages(
            Page("敵を倒す 2 つの方法", () =>
                $"{A("① 取る")} … 攻撃・剣・弓矢・狙撃など\n" +
                $"　→ {A("自分の持ち駒になる")}。エナジーも入る。\n\n" +
                $"{A("② 消失させる")} … 火薬・ボム・隕石・炎上など\n" +
                $"　→ 盤から消えるだけ。持ち駒にもエナジーにもならない。\n\n" +
                $"王将も、まわりの敵を取れます。{P("ただし、近づきすぎると取られます")}。"),
            Page("守られている敵", () =>
                $"1 回では取れない敵もいます。\n\n" +
                $"・{A("盾")}の駒 … 1 回目の攻撃をはじく（盾が割れる）。{A("もう一度")}攻撃すれば取れる\n" +
                $"・{A("巨人")} … {GiantRules.MaxHp} 回攻撃すると倒れる\n" +
                $"・{A("無敵")}の駒 … 取れない。効果が切れるまで近づかない\n\n" +
                $"盾は「取り」しか防げません。{P("爆発などの消失")}なら、盾ごと消せます。")),
            new TutorialStep
            {
                Text = () => $"目の前の{A("金")}には盾があります。\n{AttackKeys} を押しながら {A("上")}で、{A("2 回")}攻撃して倒そう。",
                Guide = () => $"{AttackKeys} を{A("押しながら")} {A("上")}で、{A("2 回")}攻撃！",
                Cells = new[] { V(1, 4) }, Allow = Free, Repeats = true, Done = () => FoeCount <= 1, DoneText = "盾を割って取った！", Hint = "王将で、目の前の金を攻撃しよう",
            }));

        c.Scenes.Add(Scene(() => TutorialBoard.Kings().Enemy(PieceType.Rook, 6, 4), Pages(
            Page("自分の王将を守る", () =>
                $"あなたの王将が取られたら{P("負け")}です。\n\n" +
                $"・合戦将棋型には「王手」の知らせも「詰み」もありません。{A("自分の目で")}敵の通り道を見て、危なければすぐに逃げよう。\n" +
                $"・間に合わないときは、{A("「盾」")}を張っておくと 1 回防げます。\n" +
                $"・王将は、味方の後ろにいるのが安全です。")),
            new TutorialStep
            {
                Begin = () => game.TutorialEnemyPlays(9f, TakeMyKing),
                Text = () => $"相手の{A("飛車")}が、王将をまっすぐ狙っています！\n{P("取られる前に")}、王将を{A("飛車の通り道から逃がそう")}。",
                Guide = () => $"{A("飛車の通り道")}から王将を逃がそう！",
                Cells = new[] { V(0, 4) }, Allow = Free, Repeats = true, Done = () => !game.IsTutorialKingInCheck(Me), DoneText = "逃げられた！", Hint = "王将を逃がそう",
            }));

        c.Scenes.Add(Scene(() => new TutorialBoard { TranscendentUnlocked = true }.Mine(PieceType.King, 5, 4).Enemy(PieceType.King, 7, 3).Mine(PieceType.Rook, 1, 0), Pages(
            Page("相手の王将を倒せば勝ち", () =>
                $"相手の{A("王将を取った瞬間に勝ち")}です。味方の駒が取っても、あなたの王将が取っても構いません。\n\n" +
                $"{P("王将に効かない攻撃")}もあります。\n" +
                $"・狙撃・弓矢は、王将を狙えない\n" +
                $"・爆発では、王将は倒れない\n" +
                $"・隕石・ボム・破壊砲は、王将を巻き込む場所には使えない\n\n" +
                $"魔法と錬成で相手の守りをくずし、最後は駒で王将を取ろう。")),
            new TutorialStep
            {
                Text = () => $"相手の{A("王将")}が近くにいます。\nあなたの王将で近づいて、{A("攻撃しよう")}！\n\n{AttackKeys} を押しながら進む。",
                Guide = () => $"相手の{A("王将")}に近づいて\n{AttackKeys} を{A("押しながら")}攻撃！",
                Cells = new[] { V(7, 3) }, Allow = Free, Repeats = true, Done = () => game.TutorialDefeated == Foe, DoneText = "王将を倒した！　あなたの勝ち！",
            }));
        return c;
    }
}

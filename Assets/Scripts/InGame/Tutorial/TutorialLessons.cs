using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

// チュートリアルの内容（説明の文・局面・課題）。教える順番：
//   駒の動かし方 → エナジー → 魔法スキル（通常 → 必殺 → 超常。取り消し方も） → 錬成駒 → 敵の倒し方 → メニュー（一時停止・ルール説明・モード選択）
// ここは両方の戦闘型で共通の部品とページ。課題は、本将棋型が TutorialLessons.Honshogi.cs、合戦将棋型が TutorialLessons.Kassen.cs。
// 討伐任務のチュートリアル（ボス選択から）の課題は、赤鬼王（合戦将棋型）が TutorialLessons.Raid.cs、棋士（本将棋型）が TutorialLessons.Kishi.cs。
// 数値（コスト・価値・上限など）は、できるだけ定義（SkillDatabase・ForgeRecipeBook・PieceValues・MatchConfig）から読む
public partial class TutorialLessons
{
    private const PlayerType Me = PlayerType.Player1;
    private const PlayerType Foe = PlayerType.Player2;

    private readonly GameSystem game;
    private readonly TutorialDirector director;

    public TutorialLessons(GameSystem game, TutorialDirector director)
    {
        this.game = game;
        this.director = director;
    }

    public List<TutorialChapter> Build() => game.IsRaidTutorial ? (game.IsShogiBoss ? BuildKishi() : BuildRaid()) : game.IsRealtime ? BuildKassen() : BuildHonshogi();

    // ------------------------------------------------------------
    //  文の部品
    // ------------------------------------------------------------

    static string A(string text) => $"<color={TutorialView.Accent}>{text}</color>";
    static string P(string text) => $"<color={TutorialView.Pink}>{text}</color>";

    // 操作のキーの名前（最後に触ったのがパッドなら、ボタンの名前）
    string Key(SeatAction a) => A(game.KeysOf(Me).LabelOf(a));
    string MoveKeys => A(game.KeysOf(Me).MoveLabel);

    public static string PauseKey => A(PadInput.ShowPadLabels ? PadInput.Name(PadInput.Button.Menu) : "Esc");
    static string PickKeys => A(PadInput.ShowPadLabels ? PadInput.DirName : "↑ ↓");          // メニューの中で選ぶ
    static string EnterKey => A(PadInput.ShowPadLabels ? "A" : "Enter");                      // メニューの中で決める
    static string PageKeys => A(PadInput.ShowPadLabels ? "LB・RB" : "← →");                   // ルール説明のページ
    static string CloseKey => A(PadInput.ShowPadLabels ? "B" : "Esc");                        // ルール説明を閉じる
    static string OrArrowKeys => PadInput.ShowPadLabels ? "" : "（または矢印キー）";
    static string PickMagicKeys => PadInput.ShowPadLabels ? "RT＋ボタン" : "数字キー 1〜5、または左の一覧をクリック";
    static string ForgeKeysText => PadInput.ShowPadLabels ? "LT＋十字キーで選んで LT＋A" : "Z・X・C・V、または右上のボタン";

    // 編成の枠 slot（0〜4）の魔法を選ぶ操作
    string MagicKey(int slot)
    {
        string key = game.KeysOf(Me).SkillLabel(slot);
        string name = FindSkill(TutorialBoard.DefaultDeck[slot])?.skillName;
        if (PadInput.ShowPadLabels) return $"{A(key)}（「{name}」）";
        return string.IsNullOrEmpty(key) ? $"左の一覧の{A($"「{name}」をクリック")}" : $"{A(key)}（または左の一覧の「{name}」をクリック）";
    }

    // 錬成の操作（レシピの並びの番号）
    string ForgeKey(PieceType type)
    {
        int index = RecipeIndex(type);
        string name = PieceNames.Full(type);
        return PadInput.ShowPadLabels
            ? $"{A("LT を押しながら十字キー")}で「{name}」を選び、{A("LT＋A")}"
            : $"{A(GameSystem.ForgeKeyLabel(index))}（または右上の「{name}」をクリック）";
    }

    static TutorialPage Page(string title, System.Func<string> body) => new TutorialPage(title, body);

    static TutorialScene Scene(System.Func<TutorialBoard> board, List<TutorialPage> pages, params TutorialStep[] steps)
    {
        return new TutorialScene { Board = board, Pages = pages ?? new List<TutorialPage>(), Steps = steps.ToList() };
    }

    static List<TutorialPage> Pages(params TutorialPage[] pages) => pages.ToList();

    static Vector2Int V(int x, int y) => new Vector2Int(x, y);

    // ------------------------------------------------------------
    //  定義を引く
    // ------------------------------------------------------------

    public static SkillDefinition FindSkill(string id)
    {
        SkillDatabase db = SkillDatabase.LoadDefault();
        return db != null ? db.allSkills.Find(s => s != null && s.Id == id) : null;
    }

    // ランク rank の、編成で選べる魔法（手番のない戦闘型では、2回行動を除く。raid なら、討伐任務で使えるものだけ）
    public static List<SkillDefinition> SkillsOf(SkillRank rank, bool hasTurns, bool raid = false)
    {
        SkillDatabase db = SkillDatabase.LoadDefault();
        return db == null ? new List<SkillDefinition>() : db.Selectable.FindAll(s => s.rank == rank && (hasTurns || !(s.effect is DoubleTurnEffect)) && (!raid || RaidRules.IsMagicUsable(s.Id)));
    }

    // 編成の数に関係なく、使える魔法の全部（first の魔法を先に、あとは通常・必殺・超常の順）。自由練習の編成
    public static List<string> AllMagic(IEnumerable<string> first, bool hasTurns, bool raid)
    {
        List<string> all = SkillRanks.All.SelectMany(r => SkillsOf(r, hasTurns, raid)).Select(s => s.Id).ToList();
        return first.Where(all.Contains).Concat(all).Distinct().ToList();
    }

    int CostOf(string skillId)
    {
        SkillDefinition s = FindSkill(skillId);
        return s != null ? s.cost : 0;
    }

    int RecipeIndex(PieceType type)
    {
        for (int i = 0; i < game.ForgeRecipes.Count; i++)
        {
            if (game.ForgeRecipes[i] != null && game.ForgeRecipes[i].pieceType == type) return i;
        }
        return 0;
    }

    int ForgeCost(PieceType type)
    {
        ForgeRecipe r = game.ForgeRecipes.FirstOrDefault(x => x != null && x.pieceType == type);
        return r != null ? r.cost : 0;
    }

    // 魔法・錬成のボタン（枠で囲む）
    System.Func<RectTransform> MagicButton(int slot) => () =>
    {
        UnityEngine.UI.Button b = game.SkillSlotButtons.ElementAtOrDefault(slot);
        return b != null ? (RectTransform)b.transform : null;
    };

    private ForgePanelView forgePanel;
    System.Func<RectTransform> ForgeButton(PieceType type) => () =>
    {
        if (forgePanel == null) forgePanel = Object.FindAnyObjectByType<ForgePanelView>();
        UnityEngine.UI.Button b = forgePanel != null ? forgePanel.ButtonOf(type) : null;
        return b != null ? (RectTransform)b.transform : null;
    };

    // ------------------------------------------------------------
    //  達成の条件に使う、今の局面
    // ------------------------------------------------------------

    int FoeCount => game.TutorialPieces(Foe).Count;
    int HandCount(PieceType type) => game.TutorialPlayer.Hand.TryGetValue(type, out int n) ? n : 0;
    int Energy => game.TutorialPlayer.Energy;
    bool OnBoard(PlayerType owner, PieceType type) => game.TutorialPieces(owner).Exists(p => p.type == type);
    GamePiece At(int x, int y) => game.Board.GetPieceAt(x, y);
    bool IsSelecting(PieceType type) => game.SelectedPiece != null && game.SelectedPiece.type == type;

    // a が、(x, y) の駒を動かす手か
    static bool From(MatchAction a, int x, int y) => a.type == MatchActionType.Move && a.from == new MatchSquare(x, y);
    static bool To(MatchAction a, int x, int y) => a.to == new MatchSquare(x, y);

    // ------------------------------------------------------------
    //  両方の戦闘型で同じページ
    // ------------------------------------------------------------

    static TutorialPage PieceMovesPage() => Page("駒ごとの動き方", () =>
        "<size=92%>" +
        $"{A("歩")}：前へ 1 マス　／　{A("香車")}：前へ何マスでも\n" +
        $"{A("桂馬")}：前へ 2・横へ 1 のマスへ跳ぶ（{P("間の駒を飛び越えられる")}）\n" +
        $"{A("銀")}：前の 3 方向と、斜め後ろ\n" +
        $"{A("金")}：前の 3 方向と、横・真後ろ（斜め後ろには行けない）\n" +
        $"{A("角")}：斜めに何マスでも　／　{A("飛車")}：縦横に何マスでも\n" +
        $"{A("王将")}：まわり 8 マスへ 1 マス\n\n" +
        $"香車・角・飛車は、駒を飛び越えられません。味方の駒のいるマスには入れません。\n" +
        $"駒を選ぶと動けるマスが光るので、{A("覚えていなくても大丈夫")}です。</size>");

    static TutorialPage EnergyTablePage() => Page("駒を取ったときのエナジー", () =>
    {
        PieceType[] types = { PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral, PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook, PieceType.King };
        StringBuilder sb = new StringBuilder("駒には「価値」があります。\n\n");
        foreach (IGrouping<int, PieceType> g in types.GroupBy(t => PieceValues.Of(t)))
        {
            sb.Append($"・{string.Join("・", g.Select(PieceNames.Full))} … 価値 {A(g.Key.ToString())}　<size=85%>（取った側 +{PieceValues.CapturerGain(g.First())}／取られた側 +{PieceValues.CapturedSideGain(g.First())}）</size>\n");
        }
        sb.Append($"\n取った側は価値の{A("半分")}（端数は切り捨て）、{P("取られた側は全額")}をもらいます。\n");
        sb.Append($"駒を失うと、そのぶん魔法や錬成で{A("逆転するチャンス")}が生まれるしくみです。\nためられるエナジーは最大 {A(MatchConfig.EnergyMax.ToString())} です。");
        return sb.ToString();
    });

    TutorialPage MagicRanksPage() => Page("魔法スキルとは", () =>
        $"{A("エナジーを払って使う特別な行動")}です。画面の左に、使える魔法が 5 つ並びます（名前とコスト）。\n\n" +
        $"・{A("通常魔法")}（3 つ）… 守り・攻め・移動など、小回りのきく魔法\n" +
        $"・{A("必殺魔法")}（1 つ）… 広い範囲を吹き飛ばす、強力な魔法\n" +
        $"・{A("超常魔法")}（1 つ）… {P("1 対局に 1 回だけ")}の切り札。条件を満たすまで使えない\n\n" +
        $"どの魔法を使うかは、対局の前の「編成」で自分で選びます。\n" +
        $"押せない魔法は、エナジーが足りないか、今は使えない魔法です。\n\n" +
        $"まずは通常魔法から順に試してみよう。");

    // ランク rank の魔法の一覧（1 ページに perPage 個）
    IEnumerable<TutorialPage> SkillListPages(SkillRank rank, int perPage, string lead)
    {
        List<SkillDefinition> skills = SkillsOf(rank, game.Policy.HasTurns);
        int count = Mathf.CeilToInt(skills.Count / (float)perPage);
        for (int i = 0; i < count; i++)
        {
            List<SkillDefinition> part = skills.Skip(i * perPage).Take(perPage).ToList();
            string head = i == 0 ? lead + "\n\n" : "";
            string number = count > 1 ? $"（{i + 1}/{count}）" : "";
            yield return Page($"{SkillRanks.Label(rank)}の一覧{number}", () => head + string.Join("\n", part.Select(SkillLine)));
        }
    }

    string SkillLine(SkillDefinition s)
    {
        string turn = !game.Policy.HasTurns ? "" : s.EndsTurn ? "・手番を使う" : "・" + P("手番を使わない");
        return $"{A(s.skillName)}　<size=80%>コスト {s.cost}{turn}</size>\n<size=82%>{Lead(s.description, 95)}</size>";
    }

    // 説明の最初の文だけ（長いときは切る）
    static string Lead(string description, int max)
    {
        if (string.IsNullOrEmpty(description)) return "";
        string t = description.Replace("\n", " ").Trim();
        int dot = t.IndexOf('。');
        if (dot >= 0) t = t.Substring(0, dot + 1);
        return t.Length > max ? t.Substring(0, max - 1) + "…" : t;
    }

    TutorialPage ForgeListPage() => Page("錬成できる 4 つの駒", () =>
        string.Join("\n\n", game.ForgeRecipes.Where(r => r != null && !PieceRules.IsBossPiece(r.pieceType)).Select(r => $"{A(r.label)}　<size=80%>コスト {r.cost}</size>\n<size=85%>{r.description}</size>")));

    TutorialPage TranscendentPage() => Page("超常魔法は、条件を満たすと解放", () =>
        $"超常魔法はコスト {A(CostOf("Invincible").ToString())} の切り札です。{P("1 対局に 1 回だけ")}、しかも次の{A("両方")}がそろうまで使えません。\n\n" +
        $"　① 相手の駒が、{A("自分の陣地（手前の 3 段）")}に入っている\n" +
        $"　② 盤上の駒の数が、{A("相手より少ない")}\n\n" +
        $"つまり「追い込まれたときの逆転の一手」です。一度解放されたら、そのあと条件が外れても使えます。\n" +
        $"条件の進み具合は、左の一覧の下に出ています。\n\n" +
        $"次の盤は、ちょうど両方の条件を満たした場面です。解放の瞬間を見てみよう。");

    // ------------------------------------------------------------
    //  メニュー（最後の章）
    // ------------------------------------------------------------

    // number は章の番号
    TutorialChapter MenuChapter(int number = 0)
    {
        bool raid = game.IsRaidTutorial;
        if (number <= 0) number = raid ? 5 : 6;
        RulesOverlayView rules = null;
        bool rulesOpen()
        {
            if (rules == null) rules = Object.FindAnyObjectByType<RulesOverlayView>();
            return rules != null && rules.IsOpen;
        }
        TutorialChapter c = new TutorialChapter { Title = $"{number}. メニューの使い方", Summary = "一時停止と、ルールの見直し方。" };
        c.Scenes.Add(Scene(() => (!raid ? TutorialBoard.Kings() : game.IsShogiBoss ? TutorialBoard.Kishi(0, 4).WithDeck(KishiMagic) : TutorialBoard.Raid(0, 4).WithDeck(RaidMagic)).WithEnergy(10), Pages(
            Page("困ったらメニュー", () =>
                $"{PauseKey} で、いつでも{A("一時停止")}できます。\n\n" +
                $"ルールや魔法の説明も、ここから見られます。\n\n" +
                $"開いてみよう！")),
            new TutorialStep
            {
                Text = () => $"{PauseKey} を押して、{A("一時停止")}しよう。",
                Done = () => game.IsUserPaused, DoneText = "止まった！", WaitsTurn = false, Hint = $"{PauseKey} で一時停止しよう",
            },
            new TutorialStep
            {
                Text = () => !game.IsUserPaused
                    ? $"もう一度 {PauseKey} を押して、{A("「ルール説明」")}を開こう。"
                    : $"{A("「ルール説明」")}を開こう。\n\n{PickKeys} で選んで {EnterKey}",
                Done = () => rulesOpen(), WaitsTurn = false, DoneText = "開けた！",
            },
            new TutorialStep
            {
                Text = () => rulesOpen()
                    ? $"{PageKeys} でページを切り替えられます。\n\n見たら {CloseKey} で閉じよう。"
                    : $"{A("「対局に戻る」")}を選んで再開しよう。",
                Done = () => !rulesOpen() && !game.IsUserPaused, DoneText = "これで迷っても大丈夫！",
            }));
        if (raid)
        {
            c.Scenes.Add(Scene(null, Pages(Page("チュートリアル完了！", () =>
                "準備完了！　いざ、ボス戦へ！\n\n" +
                (game.IsShogiBoss
                    ? $"・王手されたら、{A("逃げる")}か{A("盾")}\n・{A("剣・破壊砲")}で駒を減らして、エナジーをかせぐ\n・{A("停止世界")}で、棋士の王将を取りに行く\n\n"
                    : $"・{AttackKeys}＋方向で{A("攻撃")}、{P("赤いマス")}からは{A("逃げる")}\n・{Key(SeatAction.MagicMenu)} の{A("魔法")}と、{Key(SeatAction.ForgeMenu)} の{A("錬成")}をどんどん使う\n・ボスの HP を 0 にしたら勝ち\n\n") +
                $"忘れたときは、{PauseKey} の「ルール説明」を開こう。"))));
            return c;
        }
        c.Scenes.Add(Scene(null, Pages(Page("チュートリアル完了！", () =>
            $"おつかれさまでした！　これで、ひととおりのルールと操作がわかりました。\n\n" +
            $"・{A("動かす・打つ・取る")}で相手を追いつめる\n" +
            $"・{A("エナジー")}をためて、{A("魔法スキル")}と{A("錬成駒")}で流れを変える\n" +
            $"・相手の{A("王将")}を倒したら勝ち\n\n" +
            $"忘れたときは、{PauseKey} の「ルール説明」を開こう。\n\n" +
            $"最後は{A("自由練習")}。エナジー {MatchConfig.EnergyMax} で、好きなだけ試してみよう！"))));
        return c;
    }
}

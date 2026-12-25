using System.Collections.Generic;
using System.Text;

// ルール説明の中身（Prototype の src/scenes/RulesScene.js の pages）。
// MonoBehaviour に依存しないプレーンなクラスで、表示（RulesOverlayView）とは分けている。
//
// 錬成・必殺技・魔法の一覧は定義データ（ForgeRecipe・SpecialMoveBook・SkillDefinition）の
// 名前・コスト・説明から作るので、データを足すと説明にも自動で出る：
//  ・錬成 … ForgeRecipeBook にレシピを足す
//  ・必殺技 … SpecialMoveBook に技を足す
//  ・魔法 … SkillDatabase（編成の候補）に定義を足す。ランクごとに並ぶ
// 討伐任務のページ（RaidPage）は、ボスの定義（BossDefs・BossAttacks）とダメージ・コストの表（RaidRules）から作る（ボス・攻撃を足すと自動で出る）。
// 一部の魔法（壁・ファランクス・翼・カウンター・ワープ・ボム・停止世界・アンデッド・パラダイスと超常魔法の解放条件）は「魔法の補足」ページに詳しい決まりを載せる。
// その魔法が候補にないときは補足も出さない。デバッグ用の魔法（SkillDefinition.debugOnly。魔力の火花）は一覧にも補足にも出さない。
// 編成画面（DeckSelectController・SkillCardView・SkillDetailPopup）のカードと「詳細」も、
// MagicDescription・MagicTagText・MagicDetailLines を使ってここと同じ文を出す（Prototype の description・details）。
//
// 文面は DEVELOPMENT_PLAN の決定事項に合わせる（Prototype と違うところは Unity 側の決まりで書く）
public enum RulesLineKind
{
    Heading, // 「■ 基本ルール」
    Sub,     // 「【通常魔法】」などの小見出し
    Text,    // 本文
}

public class RulesLine
{
    public RulesLineKind Kind;
    public int Indent;      // 字下げ（全角文字の数）。折り返した行も同じだけ下げる
    public string Text;
    public string Badge;    // 本文の前に色を変えて出す短い印（「先手」「後手」など。なければ null）
    public UnityEngine.Color? Color; // 文字の色（小見出しのランクの色など。null なら既定の色）
}

public class RulesPage
{
    public string Title;
    public readonly List<RulesLine> Lines = new List<RulesLine>();

    public RulesPage(string title)
    {
        Title = title;
    }

    public RulesPage Heading(string text)
    {
        Lines.Add(new RulesLine { Kind = RulesLineKind.Heading, Text = text });
        return this;
    }

    public RulesPage Sub(string text, UnityEngine.Color? color = null, int indent = 1)
    {
        Lines.Add(new RulesLine { Kind = RulesLineKind.Sub, Indent = indent, Text = text, Color = color });
        return this;
    }

    // text が null なら何も足さない（候補にある魔法だけ説明を足すとき用）
    public RulesPage Text(string text, int indent = 1, string badge = null)
    {
        if (text == null) return this;
        Lines.Add(new RulesLine { Kind = RulesLineKind.Text, Indent = indent, Text = text, Badge = badge });
        return this;
    }

    // 書式なしの文字列（テスト・ログ用）
    public string ToPlainText()
    {
        StringBuilder sb = new StringBuilder();
        foreach (RulesLine line in Lines)
        {
            sb.Append(new string('　', line.Indent));
            if (line.Kind == RulesLineKind.Heading) sb.Append("■ ");
            if (!string.IsNullOrEmpty(line.Badge)) sb.Append('［').Append(line.Badge).Append("］");
            sb.Append(line.Text).Append('\n');
        }
        return sb.ToString();
    }
}

// ルール説明を作るのに使う定義データ。null・空の項目は「（まだありません）」になる
public class RulesSources
{
    public IReadOnlyList<ForgeRecipe> ForgeRecipes;
    public SpecialMoveBook Specials;
    public IReadOnlyList<SkillDefinition> Magics;          // 編成の候補（SkillDatabase.allSkills）
    public IReadOnlyCollection<SkillDefinition> Player1Deck; // この対局の編成（一覧に「先手」の印を付ける。なければ null）
    public IReadOnlyCollection<SkillDefinition> Player2Deck;
    public System.Func<int, string> ForgeKeyLabel;          // 錬成のキー（GameSystem.ForgeKeyLabel。なければ null）
    public PlayerType? CpuSide;                             // この対局で CPU が指す側（2人で対戦なら null）
    public int CpuLevel;                                    // その CPU の強さ
    public BattleRuleset Ruleset;                           // この対局の戦闘型（なければ null。「戦闘型」ページの印に使う）
    public BossDef Boss;                                    // この対局のボス（討伐任務でなければ null。「討伐任務」ページの印に使う）
    public IReadOnlyList<BattleRuleset> Rulesets;           // 戦闘型の一覧（なければ BattleRulesets.All）
}

public static class RulesBook
{
    // 操作の案内を Xbox のコントローラーのボタン名で書くか（ふだんはそう。PadInput.AlwaysPadLabels）
    static bool Pad => PadInput.ShowPadLabels;
    static string Ok => Pad ? "A" : "F";          // 決定
    static string Cancel => Pad ? "B" : "Space";  // 取り消し

    public static List<RulesPage> Build(RulesSources src)
    {
        if (src == null) src = new RulesSources();
        List<RulesPage> pages = new List<RulesPage>
        {
            BasicPage(),
            RulesetPage(src),
            EnergyPage(src),
            ForgeAndSpecialPage(src),
            MagicPage(src),
        };
        RulesPage extra = MagicDetailPage(src);
        if (extra != null) pages.Add(extra);
        pages.Add(RaidPage(src));
        pages.Add(Pad ? PadControlsPage(src) : ControlsPage(src));
        return pages;
    }

    // 討伐任務の手下を倒したときのエナジー：「小赤鬼 +2／軍歩兵 +1／…」
    static string MinionEnergyText()
    {
        List<string> parts = new List<string>();
        foreach (PieceType t in PieceNames.All)
        {
            int gain = GameModes.BossRaid.MinionEnergy(t);
            if (gain > 0) parts.Add($"{PieceNames.Full(t)} +{gain}");
        }
        return string.Join("／", parts);
    }

    // 本将棋型のボス（棋士。BossDefs.Kishi・GameModes.ShogiRaid）の節
    static void ShogiBossSection(RulesPage p, BossDef def, RulesSources src)
    {
        GameModeDef m = GameModes.ShogiRaid;
        // 錬成できるのは NORMAL だけ（ExhibitionConfig.kishiNormalForge）。この対局の棋士戦なら、錬成できる駒があるかで書き分ける
        bool here = src.Boss == def;
        bool forge = here && src.ForgeRecipes != null && src.ForgeRecipes.Count > 0;
        string forgeRule = forge ? "取った駒は持ち駒にならない（エナジーにはなる）が、錬成した駒は盤に置ける（置くと手番を使う）。戦う手段は王将の移動・魔法スキル・錬成。"
            : (here ? "錬成はできず、" : "錬成できるのは NORMAL だけで、") + "取った駒は持ち駒にならない（エナジーにはなる）。戦う手段は王将の移動と魔法スキル。";
        p.Text($"{Clean(def.Description)}", 1, src.Boss == def ? "この対局" : null)
         .Text("本将棋型（手番あり）。棋士（後手・盤の奥）は本将棋の初期配置の 20 枚で、本将棋のとおりに指す（魔法・錬成・必殺技は使わない。取った駒は持ち駒にして打つ）。", 2)
         .Text("プレイヤー（先手）の駒は王将 1 枚（5九）だけ。" + forgeRule, 2)
         .Text($"エナジー：先手の手番の始めに +{m.TurnEnergy(PlayerType.Player1)}。駒を取ると、駒の種類に応じて増える（{m.CaptureEnergyText(PlayerType.Player1)}）。超常魔法は最初から解放済み。", 2)
         .Text($"魔法「盾」：王将の盾が割られたら、そのあと {m.KingShieldCooldown} ターンは張り直せない。", 2)
         .Text("棋士は第 1 ターンから敵陣に持ち駒を打てる（打ち込みの禁止がない）。", 2)
         .Text("勝ち：棋士の王将を詰ませる・取る。負け：王将が詰む・取られる。千日手は引き分け。王手の放置もでき、放置した王将は取られる。", 2)
         .Text("魔法スキルのチュートリアルを兼ねる：対局の始めに魔法の使い方の説明が出て、王手をかけられたときなどにヒントが出る。", 2);
    }

    // 難易度ごとの違い（名前の変わるボスは名前も。要塞は最上階のボスの名前も）
    static void LevelSection(RulesPage p, BossDef def)
    {
        if (!def.HasLevels) return;
        bool renamed = BossDefs.LevelNames(def) != def.Name;
        for (int i = 0; i < def.LevelCount; i++)
        {
            BossDef d = BossDefs.OfLevel(def, i);
            string name = renamed ? (d.PieceName != d.Name ? $"{d.Name}（ボスは{d.PieceName}）・" : $"{d.Name}・") : "";
            p.Text($"{KishiLevels.Label(i)}：{name}{string.Join("・", BossDefs.LevelLines(def, i))}。", 2);
        }
    }

    // アドベンチャー形式のボス（要塞。BossDefs.Yousai・Match/FortressEngine.cs）の節
    static void FortressSection(RulesPage p, BossDef def, RulesSources src)
    {
        p.Text($"{Clean(def.Description)}", 1, src.Boss != null && src.Boss.GroupId == def.GroupId ? "この対局" : null);
        LevelSection(p, def);
        p.Text($"初期配置はなく、王将 1 枚（5九）で始まる。錬成駒は {def.ForgeSlots} 種まで選べ、歩・狙撃手はいつも錬成できる。魔法は剣・ワープが必須（第 4 階層で使う）。", 2)
         .Text("階層にないマスは奈落（入れない・置けない・ワープできない）。目標を果たして王将が出口に入ると次の階層へ。そのとき王将以外の駒は持ち駒に戻り、王将は 5九 から。", 2)
         .Text("持ち駒（倒した番兵の歩など）は錬成メニューから無料で置ける（どの階層でも）。錬成は第 3 階層から、魔法は第 4 階層で剣・ワープだけ、第 5 階層ですべて使える。", 2)
         .Text($"番兵：3 秒ごとに十字の方向へ 1 マス動き、隣のプレイヤーの駒を襲う（王将は HP -1）。一撃で倒せる。王将の HP は {def.KingMaxHits}。", 2);
        for (int f = 1; f < FortressRules.BossFloor; f++)
        {
            string text;
            switch (f)
            {
                case 1: text = $"4〜6筋の縦 9 マスの回廊。番兵が合わせて {FortressRules.Floor1Kills} 体（盤上は {FortressRules.Floor1MaxAlive} 体まで。倒すたびにランダムのマスに現れる）。倒すと歩が持ち駒に入る。{FortressRules.Floor1Kills} 体倒すと一段の 3 マスが出口になる。"; break;
                case 2: text = "回廊の左右に道（8筋・2筋の六段〜四段）があり、上（8四・2四）がスイッチ。道は回廊とつながっていないので、持ち駒の歩を道に置いて進ませる。2 つとも押すと出口が開く。"; break;
                case 3: text = "2二・8二に動かない番兵、2八・8八に空きマス。錬成が使える：狙撃手を錬成して置き、2 体とも狙撃すると出口が開く。"; break;
                default: text = "4七〜6九の 3×3 と 4一〜6一。4八〜6八の門の番兵は 3 体同時に倒さないと、すぐ現れ直す。魔法の剣でまとめて斬り、開いた門の先の 5一 へワープで飛ぶ。"; break;
            }
            p.Text($"{FortressRules.FloorTitle(f, def)}：{text}", 2);
        }
        p.Text($"{FortressRules.FloorTitle(FortressRules.BossFloor, def)}：9×9 の盤で{def.PieceName}（{def.W}×{def.H} マス・HP {def.Hp}）と戦う。すべての力が使える。{def.PieceName}を倒せば討伐成功。", 2);
        foreach (BossAttackEntry entry in def.Attacks)
        {
            BossAttackDef a = BossAttacks.ById(entry.Id);
            if (a == null) continue;
            p.Text($"{a.Name}（重み {entry.Weight}）：{Clean(a.Description)}（NORMAL の予告 {a.TelegraphSec:0.#} 秒）", 3);
        }
        SkySection(p, BossDefs.YousaiHard);
        MoonSection(p, BossDefs.YousaiExHard);
    }

    // 天空要塞（要塞の HARD。Match/SkyFortressEngine.cs）：階層の中身がほかの要塞と違う
    static void SkySection(RulesPage p, BossDef def)
    {
        string Shot(float interval, float sec, float locked) => $"{interval:0} 秒休み、{sec:0} 秒かけて駒を狙い撃つ（当たる {locked:0} 秒前に照準が止まる）";
        p.Text($"{def.NameWithLevel(def.Level)}だけの決まり（上の階層の説明は {def.Name}には当てはまらない）", 1)
         .Text("魔法と錬成は第 1 階層からすべて使える。編成には「翼」か「ワープ」のどちらかが必要（第 1 階層を抜けるのに使う）。空の敵には「翼」「弓矢」が役に立つ。", 2)
         .Text("床の外は空：翼状態の駒と鳥だけが入れる。駒・壁・落とし穴は置けない。どの階層も、目標を果たすと一番上の 5一 が出口になる。", 2)
         .Text($"{SkyRules.FloorTitle(1, def)}：床は中央の 3×3 だけで、王将はその真ん中から始まる。翼の天使駒が {SkyRules.Floor1Angels} 体、1 体ずつ間をあけて沸き、王将へ近づいて弓矢を放つ。{Shot(SkyRules.ShotIntervalSec, SkyRules.ShotSec, SkyRules.ShotLockSec)}。全滅させると一段（1一〜9一）が床になり、ワープか翼で渡る。", 2)
         .Text($"{SkyRules.FloorTitle(2, def)}：床は「田」の字。4 つの空の真ん中の 1 マスの床に狙撃手の天使駒が 1 体ずつ（{Shot(SkyRules.ShotIntervalSec, SkyRules.ShotSec, SkyRules.ShotLockSec)}）。同時に、剣で斬る戦士の天使駒が {SkyRules.Floor2Warriors} 体沸いて、床を歩いてくる。", 2)
         .Text($"{SkyRules.FloorTitle(3, def)}：床は「工」の字。翼の飛車と角行の天使駒が {SkyRules.HishaCells.Length} 体ずつ、光る線の上を飛んでくる。全滅させると、空の中から巨天使（3×3・HP {BossDefs.SkyGiant.Hp}）が沸いてくる。", 2)
         .Text($"{SkyRules.FloorTitle(4, def)}：両端の筋（9筋・1筋の二段〜八段）が空。番人（1 マス・HP {BossDefs.SkySentinel.Hp}）が待ち構えている。", 2)
         .Text($"{SkyRules.FloorTitle(FortressRules.BossFloor, def)}：9×9 の盤で{def.PieceName}（{def.W}×{def.H} マス・HP {def.Hp}）と戦う。", 2)
         .Text($"巨天使・番人・{def.PieceName}は、攻撃のあと {SkyRules.BossIntervalSec:0} 秒休み、{SkyRules.AttackSec:0} 秒の予告のあとに攻撃する（弓矢だけは {SkyRules.BowSec:0} 秒で、当たる {SkyRules.BowLockSec:0} 秒前に照準が止まる）。", 2);
        List<string> shown = new List<string>();
        foreach (BossDef d in new[] { BossDefs.SkyGiant, BossDefs.SkySentinel, def })
        {
            foreach (BossAttackEntry entry in d.Attacks)
            {
                BossAttackDef a = BossAttacks.ById(entry.Id);
                if (a == null || shown.Contains(a.Id)) continue;
                shown.Add(a.Id);
                List<string> users = new List<string>();
                foreach (BossDef u in new[] { BossDefs.SkyGiant, BossDefs.SkySentinel, def }) if (System.Array.Exists(u.Attacks, e => e.Id == a.Id)) users.Add(u.PieceName);
                p.Text($"{a.Name}（{string.Join("・", users)}）：{Clean(a.Description)}", 3);
            }
        }
    }

    // 月面要塞（要塞の EX-HARD。Match/MoonFortressEngine.cs）：階層の中身がほかの要塞と違う
    static void MoonSection(RulesPage p, BossDef def)
    {
        p.Text($"{def.NameWithLevel(def.Level)}だけの決まり（上の階層の説明は {def.Name}には当てはまらない）", 1)
         .Text("魔法と錬成は第 1 階層からすべて使える（必須の魔法もない）。どの階層も 9×9 の盤で戦う。", 2)
         .Text($"ビット：第 1 階層は 4 体、階層が進むごとに 1 体ずつ減る（第 4 階層は 1 体）。盤の外にいて攻撃できない。{MoonRules.BitIntervalSec:0} 秒ごとに錬成した駒（いなければ王将）を狙い撃つ。" +
               $"照準は当たる {MoonRules.BitLockSec:0} 秒前に止まるので、赤く固まってから離れればよい。出口が開くと止まる。", 2)
         .Text("回復アイテム：第 1〜4 階層の出口の右のマス。王将が取ると HP が全回復し、超常魔法をもう一度使える。", 2)
         .Text($"{MoonRules.FloorTitle(1, def)}：巨人型の守護プログラム（3×3・HP 3）が縦に動いて踏みつけ、ときどき 3×3 のボムを投げる。盤上は {MoonRules.Floor1MaxAlive} 体までで、倒すたびに上から補充される。{MoonRules.Floor1Kills} 体倒すと 5一 が出口になる。", 2)
         .Text($"{MoonRules.FloorTitle(2, def)}：中央の動力源（3×3・HP {BossDefs.MoonCore.Hp}）を壊すまで、剣・狙撃手・盾・槍の守護プログラムが沸き続ける（盤上は {MoonRules.SpawnMax} 体まで）。壊すと残骸が残り、守護プログラムは止まる（倒さなくてよい）。", 2)
         .Text($"{MoonRules.FloorTitle(3, def)}：3×3 の床が、中央の守護プログラム（3×3・HP {BossDefs.MoonGuardian.Hp}）のまわりを回り続ける。床の外は空洞で、入れない。細長いレーザーと突進で攻撃してくる。" +
               $"隕石は、範囲に床が入っていなければ {RaidRules.SkyfallDamageRate} 倍のダメージを与える。倒すと中央に床が現れ、その真ん中が出口になる。", 2)
         .Text($"{MoonRules.FloorTitle(4, def)}：中央から始まる。盤の端の竜王型 4 体と、四隅の竜馬型 4 体（どれも一撃で倒せる）をすべて倒すと、番人（1 マス・HP {BossDefs.MoonSentinel.Hp}）が現れる。番人を倒すと 5一 が出口になる。", 2);
        foreach (BossAttackEntry entry in BossDefs.MoonSentinel.Attacks)
        {
            BossAttackDef a = BossAttacks.ById(entry.Id);
            if (a != null) p.Text($"番人の{a.Name}：{Clean(a.Description)}", 3);
        }
        p.Text($"氷漬けのマスは {MoonRules.IceSec:0} 秒で溶ける（それまで入れない。中にいた駒も動けない）。電流のマスは {MoonRules.ShockSec:0} 秒残り、触れた駒は {MoonRules.ParalyzeSec:0} 秒しびれて動けない（電流が消えても、しびれは残る）。", 3)
         .Text($"{MoonRules.FloorTitle(FortressRules.BossFloor, def)}：{def.PieceName}（HP {def.Hp}）は、大魔王の攻撃に加えて次の行動をする。", 2);
        foreach (BossAttackEntry entry in def.Attacks)
        {
            BossAttackDef a = BossAttacks.ById(entry.Id);
            if (a != null && a.IsMoon) p.Text($"{a.Name}：{Clean(a.Description)}", 3);
        }
    }

    // ------------------------------------------------------------
    //  討伐任務（ボスバトル）。数値は定義（BossDefs・BossAttacks・RaidRules・MinionRules）から作る
    // ------------------------------------------------------------
    static RulesPage RaidPage(RulesSources src)
    {
        RulesPage p = new RulesPage("討伐任務");
        p.Heading("討伐任務（ボスバトル）")
         .Text("タイトル画面の「討伐任務」で遊ぶ。プレイヤー 1 人（先手・盤の手前）でボスに挑み、ボスの HP を 0 にすれば討伐成功（クリアタイムが出る。大将軍は兵の全滅も必要）。戦闘型は合戦将棋型（手番なし）。")
         .Text("流れ：ボス選択 → 編成（駒の配置）→ 錬成駒 → 魔法スキル → 対局 → 結果（「もう一度」「ボス選択へ」「棋譜を保存」「タイトルへ」）。")
         .Text("棋士だけは本将棋型（手番あり）の別の戦い方：編成・錬成駒はなく、ボス選択 → 魔法スキル → 対局（下の「棋士」を参照）。", 1)
         .Text("要塞はアドベンチャー形式：初期配置はなく、ボス選択 → 錬成駒 → 魔法スキル → 対局。王将 1 枚で 5 つの階層を進む（下の「要塞」を参照）。", 1)
         .Text("飛竜も初期配置はなく、王将 1 枚で始まる：ボス選択（難易度）→ 錬成駒 → 魔法スキル → 対局。", 1);

        p.Heading("編成");
        List<string> costs = new List<string>();
        foreach (PieceType t in RaidRules.BasicPalette) costs.Add($"{PieceNames.Short(t)} {RaidRules.TeamCost(t)}");
        foreach (PieceType t in RaidRules.OriginalPalette) costs.Add($"{PieceNames.Full(t)} {RaidRules.TeamCost(t)}");
        p.Text("チームコスト制：自陣（手前 3 段）に、コストの合計がボスごとの上限以下になるように駒を並べる。王将は必ず 1 枚。")
         .Text($"コスト … {string.Join("・", costs)}", 2)
         .Text("「おまかせ配置」は本将棋の初期配置から上限に入る駒を並べる。「クリア」で全部外す。前回の編成はボスごとに覚えている（ゲームを閉じるまで）。", 2);
        List<string> forge = new List<string>();
        foreach (PieceType t in RaidRules.ForgePickTypes)
        {
            RaidForgeOption? o = RaidRules.ForgeRecipeOf(t);
            if (o.HasValue) forge.Add($"{PieceNames.Full(t)} {o.Value.Cost}");
        }
        p.Text("錬成：初期配置に置いた駒の種類（王将を除く）は、対局中に錬成できる。それに加えて「錬成駒」を選べる（数はボスごと。初期配置に置いていない種類から）。")
         .Text($"錬成のコスト（エナジー）… {string.Join("・", forge)}", 2)
         .Text("魔法スキル：討伐任務で使えるものだけを編成できる（相手の駒・王将を前提にした魔法は使えない）。超常魔法は最初から解放済み。", 1)
         .Text("盾・剣・翼・ワープ・ボム・弓矢は王将だけにかかる（ほかの味方の駒にはかけられない）。ファランクスは王将にかけられないので、討伐任務では使えない。", 1);

        p.Heading("ボスとの戦い")
         .Text("ボスは盤のマスを占める（駒ではないので、取れない・押せない）。走り駒はボスで止まり、持ち駒はボスのマスに打てない。")
         .Text("持ち駒・錬成した駒は、開始直後から敵陣にも置ける（打ち込みの禁止がない）。")
         .Text("攻撃：駒をボスのマスへ動かすと攻撃になり、駒は元のマスへ戻る（移動として数える。攻撃したマスが敵陣なら成れる）。")
         .Text($"王将の攻撃（体当たり）：A を押しながら、ボスや敵の駒の方へ動かす。A を押していなければ敵のマスへは進まない。攻撃したあとは {GameModes.BossRaid.KingAttackCooldownSec:0.0} 秒動けない（ふつうの移動は {BattleRulesets.Kassen.PieceCooldownSec:0.0} 秒）。", 1)
         .Text($"駒のダメージ … 桂・銀・金 {RaidRules.PieceBossDamage(PieceType.GoldGeneral, false)}／角・飛・巨人 {RaidRules.PieceBossDamage(PieceType.Rook, false)}／ボスの駒 {RaidRules.PieceBossDamage(PieceType.BossAkaoni, false)}／そのほか {RaidRules.PieceBossDamage(PieceType.Pawn, false)}。成った駒は +1（{BossDefs.LevelNames(BossDefs.Akaoni)}には、王将とボスの駒以外の攻撃は {BossDefs.Akaoni.AllyPieceDamageCap} まで）", 2)
         .Text($"必殺技 {RaidRules.BossDamage(null, BossHit.OfSpecial(PieceType.Pawn))}・爆発 {RaidRules.BossDamage(null, BossHit.Explosion)}・狙撃 {RaidRules.BossDamage(null, BossHit.Snipe)}", 2)
         .Text($"魔法 … 剣 {RaidRules.MagicBossDamage("Sword")}・ボム {RaidRules.MagicBossDamage("Bomb")}・弓矢 {RaidRules.MagicBossDamage("Bow")}・隕石 {RaidRules.MagicBossDamage("Meteor")}・破壊砲 {RaidRules.MagicBossDamage("Cannon")}（1 回の技・魔法・爆発につき 1 回だけ当たる）・ブラックホール {RaidRules.MagicBossDamage(RaidRules.BlackHoleId)}（{MatchConfig.BlackHoleSec:0} 秒間、{MatchConfig.BlackHoleHitSec:0.0} 秒ごと）", 2)
         .Text($"敵の巨人型の駒（3×3 で HP が ♥ の守護プログラム・幻影のボスの駒）は、魔法では攻撃力の半分の HP が減る（切り捨て） … 剣 {RaidRules.GiantDamage(BossHit.OfMagic("Sword"))}・ボム {RaidRules.GiantDamage(BossHit.OfMagic("Bomb"))}・弓矢 {RaidRules.GiantDamage(BossHit.OfMagic("Bow"))}・隕石 {RaidRules.GiantDamage(BossHit.OfMagic("Meteor"))}・破壊砲 {RaidRules.GiantDamage(BossHit.OfMagic("Cannon"))}。それ以外の攻撃では 1 回につき 1", 2)
         .Text($"エナジー：1 秒ごとに +{BattleRulesets.Kassen.EnergyPerSec}（駒を動かす・必殺技を使うだけでは増えない）。")
         .Text($"手下を倒したときのエナジー … {MinionEnergyText()}（取る・狙撃・魔法・爆発など、どの倒し方でも）", 2)
         .Text("ボスの攻撃：範囲を予告の秒数だけ前から赤く光らせ、技の名前と残り秒数を出す。範囲は予告の始めに決まり、そのあと動かない（弓の照準だけは、固まるまで駒を追う）。")
         .Text("当たった駒 … 盾があれば盾が割れて残る／火薬は爆発する（ボスにも当たる）／巨人は HP -1／それ以外は撃破（盤から消え、駒の価値ぶんのエナジーを得る。持ち駒にはならない）", 2)
         .Text("王将には HP がある（ボスごと。ボスのパネルにバーで出る）。ボスの攻撃を受けるたびに 1 減り、0 でゲームオーバー（盾があれば盾が先に割れる）。王将が取られる・消失するのも負け。", 2)
         .Text($"停止世界：行動回数の上限がなく、{BattleRulesets.Kassen.Durations.TimeStopSec:0} 秒のあいだ何回でも行動できる。その間ボス・手下は止まり、ボスへのダメージは時間が動き出してから入る。")
         .Text("アンデッドはボスへ向かって進み、ボスを攻撃する。隕石は敵陣のマスも中心にできる。");

        foreach (BossDef def in BossDefs.All)
        {
            if (def == null) continue;
            if (!def.Implemented)
            {
                p.Heading($"{def.Name}（準備中）").Text("まだ選べない（ボス選択の画面にカードだけ出る）。");
                continue;
            }
            p.Heading(BossDefs.LevelNames(def));
            if (def.IsShogiBoss)
            {
                ShogiBossSection(p, def, src);
                continue;
            }
            if (def.IsFortress)
            {
                FortressSection(p, def, src);
                continue;
            }
            p.Text($"{Clean(def.Description)}", 1, src.Boss != null && src.Boss.GroupId == def.GroupId ? "この対局" : null)
             .Text((def.HasLevels ? $"{def.W}×{def.H} マス。見た目と、行動が終わってから次の攻撃を予告するまでの間隔・予告の長さなどは難易度で変わる（下の予告の秒数は NORMAL のもの）。" : $"{def.W}×{def.H} マス・HP {def.Hp}。前の行動が終わってから {def.CooldownSec:0} 秒で次の攻撃を予告する。") +
                   (def.KingOnlyStart ? "初期配置はなく、王将 1 枚（5九）で始まり、対局中に錬成した駒を自分で置く。" : $"チームコストの上限 {def.CostLimit}・") +
                   $"錬成駒 {def.ForgeSlots} 種まで。王将の HP は {def.KingMaxHits}。");
            LevelSection(p, def);
            if (def.HasSky)
            {
                p.Text("空：中立陣地と敵陣は空。翼状態でない駒は、味方の陣地（手前 3 段）の外へ移動できず、打つこともワープで飛ぶこともできない（押し出されて空に出ることもない）。" +
                       "鳥と、魔法「翼」を受けた王将は空を移動でき、鳥は空にも打てる。魔法・狙撃は空のボスにも届く。", 2)
                 .Text($"空は炎上しない（炎の息・隕石で炎上するのは地上のマスだけ）。隕石は、範囲に地上のマスが 1 つでもあればふつうに激突する。" +
                       $"範囲がすべて空なら激突せずに落ちていき、駒は消えず、飛んでいるボスに当たると {RaidRules.BossDamage(def, BossHit.OfMeteor(true))} ダメージ（{RaidRules.SkyfallDamageRate} 倍）を与えて {RaidRules.SkyfallStunSec:0} 秒間気絶させる（予告・攻撃の途中なら取り消し）。", 2);
            }
            foreach (BossAttackEntry entry in def.Attacks)
            {
                BossAttackDef a = BossAttacks.ById(entry.Id);
                if (a == null) continue;
                string tail = a.Invulnerable ? $"予告なしですぐ構える。{a.DurationSec:0} 秒間、青いバリアが出て「防いだ！」になる。攻撃した駒は跳ね返る"
                    : a.IsBreath ? $"予告 {a.TelegraphSec:0} 秒 → 難易度ごとの秒数だけ吐き続ける。同じ駒には {BossAttacks.BreathHitSec:0} 秒に 1 回当たる → 範囲が吐いた秒数だけ炎上マスになる"
                    : a.IsLasting ? $"予告 {a.TelegraphSec:0} 秒（範囲は出ず、ボスが赤く光る）→ {a.DurationSec:0} 秒間、{a.StepSec:0} 秒ごとに 1 マス動く（次の行き先を出す）→ {a.RestSec:0} 秒休む"
                    : a.Retarget ? $"予告 {a.TelegraphSec:0} 秒。照準は黄色の間は駒を追い、着弾の {a.LockSecBefore:0} 秒前に赤く固まる。追っていた駒が消えたら選び直す"
                    : a.Harmless ? $"予告 {a.TelegraphSec:0} 秒（青く光る。駒には当たらない）"
                    : $"予告 {a.TelegraphSec:0} 秒";
                string note = entry.NoRepeat ? "。2 回続けては使わない" : entry.NeedsPrey ? "。届くところに駒がいるときだけ使う" : "";
                p.Text($"{a.Name}（重み {entry.Weight}{note}）：{Clean(a.Description)}（{tail}）", 2);
            }
            if (def.HasFixedFacing) p.Text("動かず、向きはいつもプレイヤー側（王将が横にいても向きを変えない）。", 2);
            if (def.Enemies != null && def.Enemies.Length > 0)
            {
                // 陣（ボスの席の初期配置）：種類ごとの数
                List<string> army = new List<string>();
                foreach (PieceType t in new[] { PieceType.GunJu, PieceType.Bouheki, PieceType.GunFu, PieceType.Kooni })
                {
                    int n = System.Array.FindAll(def.Enemies, e => e.Type == t).Length;
                    if (n > 0) army.Add($"{PieceNames.Full(t)} {n}");
                }
                p.Text($"陣（対局の始めに並ぶボスの席の駒）… {string.Join("・", army)}。ボスの攻撃はボスの席の駒に当たらない。", 2);
                if (System.Array.Exists(def.Enemies, e => e.Type == PieceType.GunFu) || System.Array.Exists(def.Attacks, e => e.Id == BossAttacks.Deploy.Id))
                {
                    p.Text($"軍歩兵：{MinionRules.StepSec:0} 秒ごとに前（プレイヤー側）へ 1 マス進む（{MinionRules.WarnSec:0} 秒前から次のマスの矢印が出る）。前のマスの駒は攻撃を受け（ボスの攻撃と同じ扱い）、" +
                           "消えたら進む。ボスの席の駒・ボス・破壊マス・壁に塞がれたら進まず、いちばん手前の段で止まる。成らない。", 2);
                }
                if (System.Array.Exists(def.Enemies, e => e.Type == PieceType.GunJu))
                {
                    p.Text($"軍銃兵：動かない。{MinionRules.GunnerIntervalSec:0} 秒ごとに、プレイヤーの駒を 1 枚選んで照準で追い（撃つ {MinionRules.GunnerLockSecBefore:0} 秒前に赤く固まる）、" +
                           "照準のマスを撃つ（ボスの攻撃と同じ扱い。防壁や駒にさえぎられない）。1 回当てれば倒せる。", 2);
                }
                if (System.Array.Exists(def.Enemies, e => e.Type == PieceType.Bouheki))
                {
                    p.Text($"防壁：動かない障害物で HP {WallRules.MaxHp}（数字で表示）。何で攻撃しても {WallRules.DamagePerHit} 減り、0 で崩れる。入ろうとした駒は跳ね返り" +
                           "（移動回数・移動のエナジーは数える）、走り駒は止まる。", 2)
                     .Text("防壁が残っている間、同じ筋で防壁より奥にいる兵は、移動・跳躍の着地・狙撃・魔法・爆発・光線・押し出しのどれも受けない。その筋の防壁を崩せば攻撃できる。", 2);
                }
                p.Text("兵・防壁は取る・狙撃・魔法・爆発で倒せる（持ち駒にはならないが、エナジーになる）。", 2);
            }
            if (def.MinionsOutliveBoss)
            {
                List<string> need = new List<string>();
                foreach (PieceType t in def.ClearRequireNoMinions) need.Add(PieceNames.Full(t));
                p.Text($"勝ち：HP 0 に加えて、{string.Join("・", need)}を盤上から全滅させる（防壁は残っていてよい）。{def.Name}を倒すと攻撃は止まるが、残った兵は動き・撃ち続ける。", 2);
            }
            if (System.Array.Exists(def.Attacks, e => e.Id == BossAttacks.Summon.Id))
            {
                p.Text($"小赤鬼：{MinionRules.StepSec:0} 秒ごとに周り 8 マスのどれかへ 1 マス動く（{MinionRules.WarnSec:0} 秒前から行き先の矢印が出る）。隣にプレイヤーの駒がいれば襲い（ボスの攻撃と同じ扱い）、" +
                       $"いなければ王将へ近づく。普通の駒と同じように取れる（持ち駒にはならない）。盤上は {BossAttacks.SummonMax} 体まで。", 2);
            }
            if (System.Array.Exists(def.Attacks, e => e.Id == BossAttacks.Rampage.Id))
            {
                p.Text("暴れ回りで踏まれた駒はボスの攻撃を受ける。残った駒（盾・王将）は押し出される。", 2);
            }
        }

        SeatKeys k = SeatKeys.RaidSolo("討伐任務");
        p.Heading("操作")
         .Text($"プレイヤーが動かすのは王将だけ。ほかの自分の駒は味方の CPU が動かす。")
         .Text($"味方の駒：同時に動くのは {GameModes.BossRaid.AllyPieceActiveMax} 枚まで。それぞれ約 {GameModes.BossRaid.AllyPieceIntervalSec:0.#} 秒ごとに動き、動かないほうがよいときは待機して、休んでいる駒と交代する。ボスに近い駒が先に動く。錬成した駒は、置くとすぐ動く駒に加わる（代わりにボスから遠い駒が休む）。", 1)
         .Text(Pad ? "王将はカーソルを使わず直接動かす：左スティック・十字キーを倒している向きへ 1 マスずつ進む。斜めにも動ける。"
                   : "王将はカーソルを使わず直接動かす：左スティック・十字キー（キーボードは WASD・矢印キー）を倒している向きへ 1 マスずつ進む。斜めにも動ける。", 1)
         .Text(Pad ? "攻撃：A を押しながら敵の方へ倒すと体当たり。"
                   : $"攻撃：A（キーボードは {SeatKeys.Label(k.Attack, 0)}・{SeatKeys.Label(k.Attack, 1)}）を押しながら敵の方へ倒すと体当たり。", 1)
         .Text("錬成：Y で王将の上に錬成する駒を選ぶ帯が出る（王将は止まる）。帯はコストの安い順で、開いたときはいちばん安い駒が真ん中。LB で左（安い方）・RB で右（高い方）へ動かし、A で決定すると、盤全体から置くマスを選んで A で置く。B で戻る・もう一度 Y で閉じる。選んでいる駒の説明は右下に出る。", 1)
         .Text("魔法：X で王将の上に魔法を選ぶ帯が出る（王将は止まる）。並びと動かし方は錬成と同じ（コストの安い順・LB で左・RB で右）。A で決定。盾・剣・翼は決定するとすぐ王将にかかる。ワープ・ボム・弓矢は行き先（狙うマス・射る相手）を、壁・隕石・破壊砲・ブラックホールは使うマスを選んで A で発動。ほかの超常魔法は決定するとすぐ発動。B で戻る・もう一度 X で閉じる。選んでいる魔法の説明は左下に出る。", 1)
         .Text(Pad ? null : $"キーボードでは、錬成は {SeatKeys.Label(k.Hand, 0)}（{SeatKeys.Label(k.Forge, 0)}〜{SeatKeys.Label(k.Forge, k.Forge.Length - 1)} で直接その駒を選ぶ）、魔法は {SeatKeys.Label(k.Special, 0)}（数字キーで直接その魔法を使う）。メニューの中は {SeatKeys.Label(k.Left, 0)}・{SeatKeys.Label(k.Right, 0)} で選び、{SeatKeys.Label(k.Ok, 0)} で決定・{SeatKeys.Label(k.Cancel, 0)} で戻る。", 1)
         .Text("画面の左上にボスのパネル（HP・今の行動と残り秒数・王将の耐久・攻撃の一覧・大将軍は残りの兵の数）。")
         .Text("画面の左に魔法スキル、右に錬成駒の一覧（編成で選んだもの。アイコンとコスト、コストの安い順）。今使えるものは地が赤、使えないものは黒。右の列の錬成駒の一覧の下に操作方法、その下にプレイヤーのパネル（エナジー・今の状況）。")
         .Text("棋譜・局面：ボスと編成も記録する。棋譜を再生すると同じ戦いになる（行動ごとに盤面を照らし合わせる）。");
        return p;
    }

    // ------------------------------------------------------------
    //  基本ルール・勝ち負け・ターンと陣地
    // ------------------------------------------------------------
    static RulesPage BasicPage()
    {
        RulesPage p = new RulesPage("基本ルール");
        p.Heading("基本ルール")
         .Text("本将棋と同じ初期配置・動き。取った駒は持ち駒になり、空きマスに打てる（二歩・行き所のない駒・打ち歩詰めは禁止。二歩は成っていない歩だけを数える）。")
         .Text("敵陣（相手側の3段）に入る・敵陣の中で動く・敵陣から出るときに、成るか成らないかを選べる。行き所がなくなる駒は必ず成る。");

        p.Heading("勝ち負け")
         .Text("王手：王将が取られる状態になると「王手」と表示される。王手を放置する手も指せるが、次の手で王将を取られたら負け。")
         .Text("詰み：王手を外す手（移動・持ち駒を打つ・狙撃）が1つもなければ、その時点で負け。魔法・必殺技・錬成は詰みの判定に含めない。")
         .Text("王将が2枚以上あるとき（王将複製など）は、王手・詰みはない。王将がすべて盤上からいなくなったら負け（取られる・炎上や落とし穴で消失するなど）。")
         .Text("千日手：同じ局面が4回現れたら引き分け。ただし王手をかけ続けていた側は負け。");

        p.Heading("ターンと陣地")
         .Text("先手・後手が1回ずつ指して1ターン（画面に「第Nターン（第M手）」）。手番が替わるたびに盤が回り、手番の側が手前になる。")
         .Text("盤の手前3段＝自陣 ／ 中央3段＝中立 ／ 奥3段＝敵陣（色分けと境界線で表示）。")
         .Text($"第 {MatchConfig.EnemyZoneDropLockTurns} ターンまでは、敵陣に持ち駒を打てない。")
         .Text("（手番のない「合戦将棋型」の違いは「戦闘型」のページ）");
        return p;
    }

    // ------------------------------------------------------------
    //  戦闘型（本将棋型・合戦将棋型。BattleRulesets の定義から作る）
    // ------------------------------------------------------------
    static RulesPage RulesetPage(RulesSources src)
    {
        RulesPage p = new RulesPage("戦闘型");
        IReadOnlyList<BattleRuleset> all = src.Rulesets ?? BattleRulesets.All;
        p.Heading("戦闘型")
         .Text("「時間がどう進むか」の違い。編成画面の右上で選ぶ（オンライン対戦は本将棋型だけ）。");
        foreach (BattleRuleset r in all)
        {
            if (r == null) continue;
            string badge = src.Ruleset == r ? "この対局" : null;
            p.Text($"{r.Name}：{Clean(r.Description)}", 1, badge);
        }

        foreach (BattleRuleset r in all)
        {
            if (r == null || !r.Realtime) continue;
            RulesetDurations d = r.Durations ?? new RulesetDurations();
            p.Heading(r.Name);
            p.Text("手番がない。両者ともいつでも何度でも行動できる（移動・打つ・必殺技・狙撃・魔法・錬成）。")
             .Text(Pad ? "先手・後手がそれぞれのコントローラーで同時に操作する（ボタンは「操作」のページ）。"
                       : "1 台のキーボードを左右に分けて、先手・後手が同時に操作する（キーは「操作」のページ）。自分の駒・持ち駒・魔法のキーを使えば、その人の行動になる。");
            if (r.KingOnlyControl)
            {
                List<string> allyIntervals = new List<string>();
                if (r.CpuIntervalSec != null && r.CpuIntervalSec.Length > 0)
                {
                    int lv = CpuLevels.Clamp(r.AllyCpuLevel);
                    allyIntervals.Add($"2人で対戦は {CpuLevels.Label(lv)}（{r.CpuIntervalSec[System.Math.Min(lv, r.CpuIntervalSec.Length - 1)]:0.0} 秒ごと）");
                }
                allyIntervals.Add("CPU と対戦は相手の CPU と同じ強さ・間隔");
                p.Text("プレイヤーが動かせるのは王将だけ（王将の移動・必殺技・狙撃）。王将以外の駒の移動・狙撃と、持ち駒を打つのは、それぞれの席の味方の CPU が一定の間隔ごとに行う（" + string.Join("。", allyIntervals) + "）。", 1)
                 .Text("味方の CPU は必殺技を使わない。魔法・錬成・時間停止の解除は王将（プレイヤー）だけが使える（味方の CPU はエナジーを使わない）。", 1)
                 .Text($"停止世界：{d.TimeStopSec:0} 秒のあいだ、発動した側の王将だけが何回でも動ける（魔法・錬成も使える）。味方の CPU も止まる。", 1)
                 .Text($"討伐任務も同じく王将だけを動かす（ほかの駒は味方の CPU。討伐任務では同時に {GameModes.BossRaid.AllyPieceActiveMax} 枚までが、それぞれの間隔で動く）。錬成した駒は持ち駒にならず、プレイヤーがすぐ盤上のマスを選んで置く（停止世界の中でも置ける）。", 1);
            }
            p
             .Text($"エナジーは 1 秒ごとに +{r.EnergyPerSec}（取り・取られのエナジーは本将棋型と同じ）。動いた駒は {r.PieceCooldownSec:0.0} 秒だけ次の行動ができない。")
             .Text("必殺技・魔法の全画面のカットインは出ない（スキルごとの演出は出る）。演出の再生で対局の進行は止まらない。")
             .Text("勝ち負け：相手の王将をすべて取った（倒した）ら勝ち。詰み・千日手・王手の表示はなく、打ち歩詰めも禁止しない。")
             .Text("ターン数で決まる規則は秒に読み替える：")
             .Text($"敵陣への打ち込み禁止 … 開始から {d.DropLockSec:0} 秒（討伐任務にはない）", 2)
             .Text($"炎上 … 1 ターン = {d.BurnSecPerTurn:0} 秒（隕石は {10 * d.BurnSecPerTurn:0} 秒。マスの数字は残り秒）", 2)
             .Text($"隕石 … 発動から {d.MeteorImpactSec:0.0} 秒後に着弾し、その時点で範囲にいる駒・ボスに当たる（落下中に入ってきた王将は残る）", 2)
             .Text($"隕石の炎上は着弾のあとに始まる（発動から {d.MeteorIgniteSec:0.0} 秒後）。着弾してから炎上するまでに範囲へ入った駒は消えない", 2)
             .Text($"ボム・剣・弓矢・破壊砲・狙撃は、爆発・着弾した時点でそのマスにいる駒・ボスに当たる（発動から ボム {d.BombImpactSec:0.0} 秒・弓矢 {d.BowImpactSec:0.0} 秒・破壊砲 {d.CannonImpactSec:0.0} 秒・狙撃 {d.SnipeImpactSec:0.0} 秒ほど）", 2)
             .Text($"世界の終わり … {d.WorldEndIntervalSec:0} 秒ごとに {MatchConfig.WorldEndCells} マス", 2)
             .Text($"ファランクス・アンデッドの自動行動 … {d.AutoActSec:0} 秒ごと（先手 → 後手の順）", 2)
             .Text(r.KingOnlyControl
                 ? $"停止世界 … {d.TimeStopSec:0} 秒（回数の上限なし。その間、発動した側の王将だけが動け、相手は操作できず、対局の時間も止まる）"
                 : $"停止世界 … {MatchConfig.TimeStopMoves} 回行動か {d.TimeStopSec:0} 秒の早いほう（その間、相手は操作できず、対局の時間も止まる）", 2)
             .Text($"超常魔法の解放 … 行動のあとと {d.UnlockCheckSec:0} 秒ごとに判定", 2)
             .Text("「2回行動」は使えない（手番がない）。")
             .Text(Pad ? "画面の上に経過時間。「一時停止」（Menu）で止められ、「対局に戻る」「ルール説明」「モード選択に戻る」（対局を終了する）から選ぶ。ルール説明を開いている間・ウィンドウが非アクティブの間も止まる。"
                       : "画面の上に経過時間。「一時停止」（Esc）で止められ、「対局に戻る」「ルール説明」「モード選択に戻る」（対局を終了する）から選ぶ。ルール説明を開いている間・ウィンドウが非アクティブの間も止まる。");
            if (r.CpuIntervalSec != null && r.CpuIntervalSec.Length > 0)
            {
                List<string> intervals = new List<string>();
                for (int lv = 0; lv < r.CpuIntervalSec.Length; lv++) intervals.Add($"Lv{lv} {r.CpuIntervalSec[lv]:0.0} 秒");
                p.Text($"CPU と対戦：CPU は一定の間隔ごとに 1 回動く（{string.Join("／", intervals)}）。考えている間も時間は進み、決めた手はそのときの盤面で実行できなければ捨てる。{(Pad ? "あなたはコントローラーで自分の席を操作する" : "あなたはキーボード全体で自分の席を操作する")}（「操作」のページ）。");
            }
            p.Text("棋譜：行動ごとに、行動した側と時刻（tick）も記録する。再生では同じ時刻に同じ順で行動を入れ、行動ごとに盤面を棋譜と照らし合わせる。")
             .Text("局面の書き出し・読み込み：対局の時間・駒の連打の間隔・炎上の残り・停止世界の経過も書き出す（読み込めるのは同じ戦闘型の対局だけ）。");
        }
        return p;
    }

    // ------------------------------------------------------------
    //  エナジー・取りと消失・マスの状態
    // ------------------------------------------------------------
    static RulesPage EnergyPage(RulesSources src)
    {
        RulesPage p = new RulesPage("エナジー・マス");

        List<string> values = new List<string>();
        foreach (PieceType type in PieceNames.All)
        {
            int v = PieceValues.Of(type);
            if (v > 0) values.Add($"{PieceNames.Full(type)} {v}");
        }
        PieceType ex = PieceType.Rook;
        string example = $"例：{PieceNames.Full(ex)}を取られた側 +{PieceValues.CapturedSideGain(ex)} ／ 取った側 +{PieceValues.CapturerGain(ex)}";

        int energyMax = MatchConfig.EnergyMax; // 0 = 上限なし（定数のまま比べると「到達できないコード」の警告が出るので変数に入れる）
        p.Heading("エナジー")
         .Text($"自分の手番の開始時に +{MatchConfig.PointsPerTurn}。駒が取られると、取られた側が駒の価値の全額、取った側がその半分（切り捨て）を得る（棋士戦のプレイヤーは、取った側でも全額）。")
         .Text($"駒の価値：{string.Join(" ／ ", values)}（{example}）")
         .Text(energyMax > 0
             ? $"エナジーは駒錬成と魔法スキルに使う（最大 {energyMax}）。"
             : "エナジーは駒錬成と魔法スキルに使う。");

        p.Heading("取りと消失")
         .Text("取り（通常の移動・必殺技・狙撃・剣・弓矢・ファランクスなど）：上のエナジー配分あり。取った駒は持ち駒になる。")
         .Text("消失（火薬の爆発・爆発・ボム・隕石・破壊砲・炎上・落とし穴・マス破壊など）：エナジーなし。持ち駒にもならない。")
         .Text("王将は爆発（火薬・魔法の「爆発」）では倒せない（範囲にいても残る）。無敵の駒は、取りも消失も受けない。")
         .Text("盾：盾状態の駒（水色の六角形のバリア）は、相手の取りを1回だけ防ぐ（盾は割れる）。消失は防げない。")
         .Text("通常の移動で盾の駒を取ろうとした駒は、元のマスへ跳ね返る（手番は使う）。必殺技の突進は盾の駒の手前で止まる。", 2);
        SkillDefinition counterSkill = FindEffect<CounterEffect>(src);
        if (counterSkill != null)
        {
            p.Text($"{counterSkill.skillName}：カウンター状態の駒（回る赤橙の輪）は、相手の取りを1回だけ無効にし、攻撃した駒を元のマスへ戻して反撃する（盾より先に効く。消失は防げない。「魔法の補足」を参照）。");
        }

        p.Heading("マスの状態")
         .Text("破壊：穴が開いたマス。移動も通過もできず、持ち駒も打てない。壊れた瞬間にそこにいた駒は消失する。対局終了まで戻らない。")
         .Text("炎上：入った駒は消失する（打った駒も）。すでにいる駒は無事。右上の数字＝残りターン。時間がたつと元に戻る。")
         .Text("討伐任務の王将は、炎上マスに入っても消失せず HP が 1 減る（盾では防げない。盾は割れずに残る）。炎上マスの中を動く間・炎上マスから出るときは減らない。", 2)
         .Text("落とし穴：暗い渦（縁の色＝仕掛けた側）。敵味方問わず、入った駒は消失し、穴も消える。持ち駒は打てない。");
        bool hasWall = FindEffect<WallEffect>(src) != null;
        if (hasWall)
        {
            p.Text($"壁：石積みの壁（縁の色＝建てた側）。敵味方問わず、通り抜け・打ち込みができず、光線もさえぎる。右下の数字は残りの耐久（建てたときは {MatchConfig.WallHp}）。")
             .Text($"どちらの側の攻撃でも 1 回につき耐久が 1 減り、{MatchConfig.WallHp} 回で崩れて通常のマスに戻る。動かした駒は、壁に当たると元のマスに残る。", 2)
             .Text("桂の跳躍は飛び越せ、狙撃はさえぎらない。マスが破壊されると壁ごと崩れ、ブラックホールには飲み込まれる。", 2);
        }
        p.Text(hasWall
            ? "走り駒（香車・角行・飛車）は炎上・落とし穴のマスで止まり、破壊マス・壁の手前で止まる。"
            : "走り駒（香車・角行・飛車）は炎上・落とし穴のマスで止まり、破壊マスの手前で止まる。")
         .Text(hasWall
            ? "翼状態の駒（鳥・魔法「翼」）はマスの効果を受けない（壁は通れない。「魔法の補足」の「翼状態」を参照）。"
            : "翼状態の駒（鳥・魔法「翼」）はマスの効果を受けない（「魔法の補足」の「翼状態」を参照）。");
        return p;
    }

    // ------------------------------------------------------------
    //  駒錬成・狙撃・必殺技
    // ------------------------------------------------------------
    static RulesPage ForgeAndSpecialPage(RulesSources src)
    {
        RulesPage p = new RulesPage("錬成・必殺技");

        p.Heading(MatchConfig.ForgeEndsTurn
            ? "駒錬成（画面右上の「駒錬成」パネル。手番を使う）"
            : "駒錬成（画面右上の「駒錬成」パネル。手番は使わない）");
        bool hasSniper = false;
        bool hasGiant = false;
        bool hasBossPiece = false;
        int count = 0;
        if (src.ForgeRecipes != null)
        {
            for (int i = 0; i < src.ForgeRecipes.Count; i++)
            {
                ForgeRecipe r = src.ForgeRecipes[i];
                if (r == null) continue;
                string name = string.IsNullOrEmpty(r.label) ? PieceNames.Full(r.pieceType) : r.label;
                string key = src.ForgeKeyLabel != null ? src.ForgeKeyLabel(i) : "";
                string keyText = string.IsNullOrEmpty(key) ? "" : $"・{key} キー";
                p.Text($"・{name}（{r.cost}エナジー{keyText}）：{Clean(r.description)}", 2);
                if (r.pieceType == PieceType.Sniper) hasSniper = true;
                if (r.pieceType == PieceType.Giant) hasGiant = true;
                if (PieceRules.IsBossPiece(r.pieceType)) hasBossPiece = true;
                count++;
            }
        }
        if (count == 0) p.Text("（錬成できる駒はまだありません）", 2);
        else p.Text("エナジーを払って駒を作り、持ち駒に加える。打つときは通常の持ち駒と同じルール（序盤は敵陣に打てない、など）。");

        if (hasSniper)
        {
            p.Heading("狙撃（狙撃手）")
             .Text(Pad ? "自分の手番に自分の狙撃手を選び、「狙撃」（RB）→ 撃つ相手の駒を選んで A。手番を使う。"
                       : "自分の手番に自分の狙撃手を選び、「狙撃」（G キー）→ 撃つ相手の駒を選んで F。手番を使う。")
             .Text("王将以外の相手の駒なら、盤上のどこでも撃てる（射程無制限・間に駒があっても撃てる）。")
             .Text("撃った駒は「取り」になる（エナジー配分・持ち駒化あり。盾で防がれる）。火薬を撃つとその場で爆発する。")
             .Text("狙撃手は動かず、成らない。取られた狙撃手は相手の持ち駒になる。");
        }

        if (hasGiant)
        {
            // Prototype の RulesScene.js の「■ 巨人」と README の巨人の項目
            p.Heading("巨人")
             .Text("3×3 マスを占める。打つときは中央のマスを選ぶ（9 マスとも空いた通常のマス。前へ 1 マスも動けない位置・序盤の敵陣にかかる位置には打てない）。")
             .Text("前へまっすぐ 1〜5 マスだけ動ける。動かすときは、前の光るマス（先頭の 1 列の中央）を選ぶ。成らない。")
             .Text("1 マス進むごとに、新しく入る先頭の横 3 マスが全部入れるマスでなければその手前で止まり、先頭の 3 マスに駒・炎上・落とし穴があればそこで止まる。")
             .Text("先頭の 3 マスの相手の駒はまとめて取る（盾・巨人に防がれたら元の位置へ跳ね返る）。火薬は爆発する。")
             .Text($"HP {GiantRules.MaxHp}（駒の下の ♥）。攻撃（取り・爆発・隕石・狙撃など）を受けるたびに 1 減り、{GiantRules.MaxHp} 回目で倒れる。2 回目までは攻撃した駒が元のマスへ跳ね返る。")
             .Text("3 回目の攻撃が「取り」なら取られて相手の持ち駒になり、消失（爆発・隕石など）なら消える。爆発・隕石・破壊砲・剣などは、何マス重なっても 1 回の効果につき 1 回の攻撃。")
             .Text("盾・ファランクス・カウンターは付けられず、自分の魔法（剣・ボムなど）の起点にも選べない。金剛衝では押せない（1 回の攻撃になる）。")
             .Text("落とし穴・炎上のマスに入ると 1 回の攻撃を受ける（落とし穴は閉じる）。破壊砲・世界の終わりで生き残った巨人のマスは壊れない。天変地異では巨人のマスは動かない。")
             .Text("停止世界の間は動けず、巨人への攻撃は時間が動き出してから当たる（攻撃した駒はその場で跳ね返る）。先頭の 1 列に相手の王将が入る位置まで進めるなら王手。");
        }

        if (hasBossPiece)
        {
            p.Heading("ボスの駒（赤鬼王・大将軍・大魔王・飛竜）")
             .Text($"討伐任務のボスを錬成駒にした切り札。コストが高い代わりに、巨人よりもずっと強い。3×3 マスを占め、HP {GiantRules.BossPieceHp}（{GiantRules.BossPieceHp} 回目の攻撃で倒れる）。成らない。")
             .Text("動かすときは、光るマス（動く向きの先頭のマス）を選ぶ。新しく入るマスの相手の駒はまとめて取る。盾・巨人などに防がれたら元の位置へ跳ね返る。")
             .Text($"・赤鬼王 … 8 方向へ 1〜{GiantRules.Spec(PieceType.BossAkaoni).MaxSteps} マス。動いたあとの「回転薙ぎ払い」で、まわり 16 マスを攻撃する。", 2)
             .Text($"・大将軍 … 前後左右へ 1〜{GiantRules.Spec(PieceType.BossDaishogun).MaxSteps} マス。動いたあとの「大剣斬り」で、前方の横 5 × 奥行き 2 マスを攻撃する。", 2)
             .Text($"・大魔王 … 8 方向へ 1〜{GiantRules.Spec(PieceType.BossMaou).MaxSteps} マスの突進。動いたあとの「斬り払い」で、前方の横 3 マスを攻撃する。", 2)
             .Text("・飛竜 … 8 方向へ何マスでも突進する。", 2)
             .Text("突進 … 途中の駒では止まらず、通ったマスの相手の駒を全部取る。自分の駒と火薬は飛び越える（自分の駒の上には止まれない）。壁・破壊されたマスは越えられない。途中に駒があると、その先の王将には届かない（間に駒を置けば王手を防げる）。")
             .Text("動いたあとの攻撃 … 範囲の相手の駒を 1 回ずつ攻撃する（取った駒は持ち駒になる。盾・カウンター・無敵は効く）。王将と火薬には当たらない。跳ね返ったときは出ない。")
             .Text($"討伐任務 … ボスへの攻撃は 1 回 {RaidRules.PieceBossDamage(PieceType.BossAkaoni, false)} ダメージ（動いたあとの攻撃がボスに重なったときも同じ）。初期配置には置けない。")
             .Text("そのほか（打ち方・落とし穴と炎上・停止世界・魔法の起点にできないことなど）は巨人と同じ。ただし、横や後ろへも動けるので、相手側の端にも打てる。");
        }

        p.Heading("必殺技")
         .Text("駒ごとに移動回数を数える（通常の移動だけ。打つ・魔法で動かすのは数えない）。必要な回数に達すると駒にオーラが出る。")
         .Text(Pad ? "オーラの出ている自分の駒を選び、「必殺技」（Y）で発動。手番を使う。使うと移動回数は 0 に戻る。"
                   : "オーラの出ている自分の駒を選び、「必殺技」（E キー）で発動。手番を使う。使うと移動回数は 0 に戻る。")
         .Text("駒を選ぶと、移動回数とあと何回で使えるかが画面に出る。成った駒も同じ技を使える。");
        int specials = 0;
        if (src.Specials != null && src.Specials.entries != null)
        {
            foreach (SpecialMoveBook.Entry e in src.Specials.entries)
            {
                if (e == null || e.move == null) continue;
                p.Text($"・{PieceNames.Short(e.pieceType)}「{e.move.moveName}」（{e.move.requiredMoves}回移動）：{Clean(e.move.description)}", 2);
                specials++;
            }
        }
        if (specials == 0) p.Text("（必殺技はまだありません）", 2);
        p.Text("共通：味方の駒・破壊マス・壁の手前で止まる。炎上・落とし穴に入ると消失し、火薬に当たると爆発する。敵陣に入る・出ると自動で成る。取った駒は持ち駒になり、王将も取れる（取ったら勝ち）。");
        return p;
    }

    // ------------------------------------------------------------
    //  魔法スキル（編成・発動・一覧）
    // ------------------------------------------------------------
    static RulesPage MagicPage(RulesSources src)
    {
        RulesPage p = new RulesPage("魔法スキル");

        List<string> picks = new List<string>();
        foreach (SkillRank rank in SkillRanks.All) picks.Add($"{SkillRanks.Label(rank)} ×{SkillRanks.Pick(rank)}");

        p.Heading("編成（対局前）")
         .Text($"対局を始める前に、それぞれ魔法を選ぶ：{string.Join(" ／ ", picks)}。")
         .Text("候補が選ぶ数以下のランクは全部が自動で入る。候補がないランクの枠は「候補なし」。")
         .Text($"候補のカードには説明の書き出しだけが載る。カードの「詳細」（{(Pad ? "Y" : "キーボードは I")}）で、説明の全文と補足（このページと「魔法の補足」と同じ文）を見られる。");

        p.Heading("発動")
         .Text(Pad ? "自分の手番に、RT を押しながら A・B・X・Y・RB（編成の枠の 1〜5 番目。画面の魔法ボタンの順）。発動するとエナジーを払う。"
                   : "自分の手番に、画面の魔法ボタン（名前とコスト）を押す。発動するとエナジーを払う。")
         .Text($"対象を選ぶ魔法は、光っているマスにカーソルを合わせて {Ok}。{Cancel} で取り消せる（取り消したらエナジーは減らない）。")
         .Text($"範囲を選ぶ魔法は、カーソル位置の範囲が塗られる。赤い範囲は選べない。向きのある魔法は {(Pad ? "LB" : "R キー")}で向きを変える。")
         .Text($"剣・ボムは、駒を選んだあとに発動する向きを{(Pad ? "十字キー・左スティック" : "カーソルのキー")}で選ぶ（最初は前）。{Ok} で発動する（赤い範囲は発動できない）。")
         .Text("剣：上下左右は1×3マス、斜めは角を囲む3マス（右前なら 前・右前・右）を斬る。", 2)
         .Text($"ボム：その向きの2マス先へ投げ、そこを中心に3×3が爆発する。{(Pad ? "LB・RB" : "R キー")}で狙うマスを1マスずつずらせる。", 2)
         .Text(HasDestinationMagic(src) ? $"2段階で選ぶ魔法（ワープ・弓矢）は、対象の駒で {Ok} → 光っている行き先（弓矢は射る相手）で {Ok}。行き先を選んでいるときに同じ駒で {Ok} を押すと駒を選び直せる（ほかの光る駒で {Ok} でも選び直せる）。" : null)
         .Text("「手番を使う」魔法は、駒を動かす・打つ代わりになる。「手番を使わない」魔法は、使ったあとも続けて指せる。")
         .Text("エナジーが足りない・効果の対象がないときは押せない。");
        if (HasRank(src, SkillRank.Transcendent))
        {
            p.Text("超常魔法は解放条件があり、1対局に1回だけ使える（「魔法の補足」のページを参照）。");
        }

        p.Heading("魔法スキル一覧");
        if (HasDeck(src)) p.Text("［先手］［後手］＝この対局で編成している魔法。");
        foreach (SkillRank rank in SkillRanks.All)
        {
            p.Sub($"【{SkillRanks.Label(rank)}】", SkillRanks.ColorOf(rank));
            int n = 0;
            if (src.Magics != null)
            {
                foreach (SkillDefinition s in src.Magics)
                {
                    if (s == null || !s.Selectable || s.rank != rank) continue;
                    p.Text($"・{s.skillName}（{s.cost}エナジー・{MagicTurnLabel(s)}）：{MagicDescription(s)}", 2, DeckBadge(src, s));
                    n++;
                }
            }
            if (n == 0) p.Text("（まだありません）", 2);
        }
        return p;
    }

    // ------------------------------------------------------------
    //  魔法の補足（候補にある魔法の分だけ）
    // ------------------------------------------------------------
    static RulesPage MagicDetailPage(RulesSources src)
    {
        RulesPage p = new RulesPage("魔法の補足");

        SkillDefinition wall = FindEffect<WallEffect>(src);
        if (wall != null) WallDetail(p.Heading($"{wall.skillName}（通常魔法）"), wall);

        SkillDefinition phalanx = FindEffect<PhalanxEffect>(src);
        if (phalanx != null) PhalanxDetail(p.Heading($"{phalanx.skillName}（必殺魔法）"));

        // 翼状態（魔法「翼」・錬成駒「鳥」）。どちらかがこの対局で使えるときだけ載せる
        SkillDefinition wing = FindEffect<WingEffect>(src);
        bool bird = HasRecipe(src, PieceType.Bird);
        if (wing != null || bird)
        {
            string who = wing != null && bird ? $"{wing.skillName}（通常魔法）・鳥（錬成駒）" : wing != null ? $"{wing.skillName}（通常魔法）" : "鳥（錬成駒）";
            WingDetail(p.Heading($"翼状態（{who}）"), wing, bird);
        }

        SkillDefinition counter = FindEffect<CounterEffect>(src);
        if (counter != null) CounterDetail(p.Heading($"{counter.skillName}（通常魔法）"));

        SkillDefinition warp = FindEffect<WarpEffect>(src);
        if (warp != null) WarpDetail(p.Heading($"{warp.skillName}（通常魔法）"));

        SkillDefinition bomb = FindEffect<BombEffect>(src);
        if (bomb != null) BombDetail(p.Heading($"{bomb.skillName}（通常魔法）"));

        SkillDefinition bow = FindEffect<BowEffect>(src);
        if (bow != null) BowDetail(p.Heading($"{bow.skillName}（通常魔法）"));

        if (HasRank(src, SkillRank.Transcendent)) UnlockDetail(p.Heading("超常魔法の解放条件"));

        SkillDefinition timeStop = FindEffect<TimeStopEffect>(src);
        if (timeStop != null) TimeStopDetail(p.Heading($"{timeStop.skillName}（時間停止）"));

        SkillDefinition blackHole = FindEffect<BlackHoleEffect>(src);
        if (blackHole != null) BlackHoleDetail(p.Heading($"{blackHole.skillName}（超常魔法）"));

        SkillDefinition invincible = FindEffect<InvincibleEffect>(src);
        if (invincible != null) InvincibleDetail(p.Heading($"{invincible.skillName}（超常魔法）"));

        SkillDefinition undead = FindEffect<UndeadParadiseEffect>(src);
        if (undead != null) UndeadDetail(p.Heading($"{undead.skillName}（アンデッド）"));

        return p.Lines.Count > 0 ? p : null;
    }

    // ------------------------------------------------------------
    //  魔法 1 つ分の説明（ルール説明と編成画面のカード・「詳細」で同じ文を使う）
    // ------------------------------------------------------------

    // 説明文（定義データの description を 1 行にしたもの。Prototype の description）
    public static string MagicDescription(SkillDefinition s)
    {
        return s != null ? Clean(s.description) : "";
    }

    public static string MagicTurnLabel(SkillDefinition s)
    {
        return s != null && s.EndsTurn ? "手番を使う" : "手番を使わない";
    }

    // 錬成する駒 1 つ分の説明（討伐任務の錬成駒の説明欄）。通常の駒は動き方、オリジナル駒（火薬・狙撃手・鳥・巨人）はレシピの説明
    public static string PieceDescription(PieceType type, ForgeRecipe recipe)
    {
        switch (type)
        {
            case PieceType.Pawn: return "前に 1 マス進む。";
            case PieceType.Lance: return "前へまっすぐ、何マスでも進める（駒は飛び越えない）。";
            case PieceType.Knight: return "2 マス前の左右どちらかへ跳ぶ（間の駒を飛び越える）。";
            case PieceType.SilverGeneral: return "前・斜め前・斜め後ろの 5 方向へ 1 マス。";
            case PieceType.GoldGeneral: return "前・斜め前・横・後ろの 6 方向へ 1 マス（斜め後ろには動けない）。";
            case PieceType.Bishop: return "斜めに何マスでも進める（駒は飛び越えない）。";
            case PieceType.Rook: return "縦・横に何マスでも進める（駒は飛び越えない）。";
        }
        return recipe != null ? Clean(recipe.description) : "";
    }

    // 「詳細」の上に出す印：ランク・手番（超常魔法は「1対局1回」も）
    public static string MagicTagText(SkillDefinition s)
    {
        if (s == null) return "";
        string tag = $"{SkillRanks.Label(s.rank)}・{MagicTurnLabel(s)}";
        return s.rank == SkillRank.Transcendent ? tag + "・1対局1回" : tag;
    }

    // 補足（「魔法の補足」ページのその魔法の節の本文。見出しは除く。Prototype の details）。補足のない魔法は空。
    // 超常魔法は解放条件の節も付ける。翼は、src に鳥の錬成があれば鳥の文も付ける（ルール説明と同じ）
    public static List<RulesLine> MagicDetailLines(SkillDefinition s, RulesSources src)
    {
        if (src == null) src = new RulesSources();
        RulesPage p = new RulesPage("");
        if (s != null && s.effect != null)
        {
            if (s.effect is WallEffect) WallDetail(p, s);
            else if (s.effect is PhalanxEffect) PhalanxDetail(p);
            else if (s.effect is WingEffect) WingDetail(p, s, HasRecipe(src, PieceType.Bird));
            else if (s.effect is CounterEffect) CounterDetail(p);
            else if (s.effect is WarpEffect) WarpDetail(p);
            else if (s.effect is BombEffect) BombDetail(p);
            else if (s.effect is BowEffect) BowDetail(p);
            if (s.rank == SkillRank.Transcendent) UnlockDetail(p);
            if (s.effect is TimeStopEffect) TimeStopDetail(p);
            else if (s.effect is BlackHoleEffect) BlackHoleDetail(p);
            else if (s.effect is InvincibleEffect) InvincibleDetail(p);
            else if (s.effect is UndeadParadiseEffect) UndeadDetail(p);
        }
        else if (s != null && s.rank == SkillRank.Transcendent)
        {
            UnlockDetail(p);
        }
        List<RulesLine> lines = new List<RulesLine>();
        foreach (RulesLine line in p.Lines)
        {
            if (line.Kind != RulesLineKind.Heading) lines.Add(line);
        }
        return lines;
    }

    static void WallDetail(RulesPage p, SkillDefinition wall)
    {
        p.Text("自陣か中立の空きマス（駒がなく、破壊・炎上・落とし穴・壁でないマス）に壁を建てる。縁の色＝建てた側。")
         .Text("壁のマスは敵味方問わず、入れず、通り抜けられず、持ち駒も打てない：")
         .Text("光線（光芒四射・龍王旋風）は壁に当たって止まる。押し出された駒（金剛衝）は壁にぶつかって止まる（耐久は減らない）。", 2)
         .Text("ファランクスの前進・アンデッドの自動行動も壁を通れない。桂の跳躍（通常の移動・天馬跳躍）は飛び越せる。狙撃はさえぎらない。", 2)
         .Text($"壁は敵味方問わず {MatchConfig.WallHp} 回攻撃されると崩れて、通常のマスに戻る（自分の壁も攻撃できる）。1 回の攻撃で減る耐久は 1（巨人の移動だけは一撃で崩す）：")
         .Text("移動 … 動ける先に壁があれば選べる。壁を攻撃して、駒は元のマスに残る（1 手として数える。王手を防ぐ手にはならない）。突撃・貫通槍は壁の手前まで進み、天馬跳躍は元のマスに残る。巨人は先頭の 3 マスの壁を、残りの耐久に関係なく全部一撃で崩す。", 2)
         .Text("そのほか … 金剛衝の周囲8マス・光線・狙撃・剣・ボム・弓矢・隕石・爆発・ファランクスの槍・討伐任務のボスと兵の攻撃。範囲にある壁は 1 マスにつき 1 回攻撃を受ける。", 2)
         .Text("炎上では壊れない。マスが破壊される（破壊砲・世界の終わり）と壁ごと崩れ、ブラックホールには飲み込まれる。天変地異ではマスと一緒に動く（耐久もそのまま）。");
    }

    static void PhalanxDetail(RulesPage p)
    {
        p.Text("盾状態の自分の駒（王将以外）を1つ選んでファランクス状態にする。盾はそのまま残り、駒は前方へ金色の槍を構える。")
         .Text("ファランクスの駒は、持ち主の手番の行動が終わったあと、手番が替わる前に自動で動く：")
         .Text("① 1マス前進する。前が盤外・破壊マス・壁・駒で塞がっていれば前進しない。炎上・落とし穴なら消失し、火薬なら爆発する。敵陣に入る・出ると成る。", 2)
         .Text("② 生き残っていれば（前進できなくても）、前方1×3マス（左前・前・右前）の相手の駒を取る（盾で防がれる。相手の火薬は爆発する）。", 2)
         .Text("複数いるときは、盤の奥（相手の陣地側）にいる駒から順に動く。2回行動で手番が続くときは動かない。")
         .Text("盾が割れてもファランクス状態は続く。取られて持ち駒になると解除される。");
    }

    static void WingDetail(RulesPage p, SkillDefinition wing, bool bird)
    {
        if (wing != null) p.Text($"{wing.skillName}：翼状態ではない自分の駒（火薬・鳥以外。王将も可）を1つ選んで翼状態にする（両脇に白い翼）。");
        if (bird) p.Text("鳥：常に翼状態（左右に白い翼）。前の1×3マス（左前・前・右前）にしか動けず、成らない。");
        p.Text("翼状態の駒はマスの効果を受けない：")
         .Text("破壊マスにも入れる（押し出し・ファランクスの前進も）。炎上・落とし穴のマスに入っても消失しない（落とし穴は閉じずに残る）。", 2)
         .Text("走り駒・突進（突撃・貫通槍）は、破壊・炎上・落とし穴のマスと火薬の上を通り抜ける。通った火薬は爆発しない（火薬のマスに止まれば爆発）。", 2)
         .Text("破壊マスの上の翼の駒は、翼のない駒では取れない（狙撃・魔法・光線・槍は届く）。", 2)
         .Text("爆発・隕石・破壊砲など、駒に直接当たる効果は受ける（消失する）。");
        if (wing != null) p.Text($"{wing.skillName}の駒は、いるマスが壊れても（世界の終わりなど）消失しない。取られて持ち駒になると翼状態は解除される。");
        if (bird) p.Text("鳥は火薬のマスに入っても爆発させず、火薬を取る（味方の火薬のマスには入れない）。破壊マス・落とし穴にも打てる。いるマスが壊れると消失する。取られたら相手の持ち駒になる。");
    }

    static void CounterDetail(RulesPage p)
    {
        p.Text("カウンター状態ではない自分の駒（王将も可。アンデッドは不可）を1つ選んでカウンター状態にする（駒を囲んで回る赤橙の輪）。")
         .Text("相手の「取り」を1回だけ無効にし、攻撃した駒を元のマスへ戻す：")
         .Text("移動・必殺技（突進・光線・押し出しの場外）・狙撃・剣・弓矢・ファランクスの槍など。突進技はカウンターの駒の手前で止まる（盾と同じ）。", 2)
         .Text("戻った駒がカウンター状態だった駒の前方1×3マス（左前・前・右前）にいれば、そのマスへ動いて取る（反撃）：")
         .Text("反撃も「取り」なので盾で防がれる（相手がカウンター状態なら、さらに反撃が返ってくる）。移動回数には数えないが、敵陣に入る・出ると成る。", 2)
         .Text("爆発・ボム・隕石・破壊砲などの消失には効かない。停止世界の中での取りも無効にできない（時間が動き出すとそのまま取られる）。")
         .Text("無効にするとカウンター状態は解ける。盾状態でもあれば先にカウンターが効き、盾は残る。取られて持ち駒になると解除される。");
    }

    static void WarpDetail(RulesPage p)
    {
        p.Text("自分の駒（王将も可。アンデッドは不可）→ 行き先のマス、の順に選んで瞬間移動させる。")
         .Text("行き先は、駒がいない通常のマス（破壊・炎上・落とし穴のマスは不可）で、自陣か中立。自分の駒が1つでも敵陣にいれば、敵陣のマスも選べる。")
         .Text("移動ではないので、取り・成り・必殺技の移動回数にはならない。行き所のない駒になるマス（成っていない歩・香の一番奥、桂の奥2段）には飛ばせない。")
         .Text("停止世界の時間停止中も使える（消失・爆発の予定ができた駒は選べない）。");
    }

    static void BombDetail(RulesPage p)
    {
        p.Text("自分の駒を1つ選び、次に投げる向きを選んで、その向きの2マス先へ爆弾を投げる。落ちたマスを中心に3×3が爆発する。向きは8方向（最初は前）で、その間のマスも狙える。")
         .Text("盤外にはみ出した分は何も起こらない。破壊マスも狙える。", 2)
         .Text("範囲の駒は敵味方問わず消失する（取りではないので盾では防げない。火薬は誘爆せずにそのまま消える）。")
         .Text("3×3にどちらかの王将が入るマスは狙えない。盤の外へも投げられない（狙えるマスがない駒は選べない）。")
         .Text("向きを選んでいる間は、爆発の範囲が塗られる（赤なら投げられない）。", 2);
    }

    static void BowDetail(RulesPage p)
    {
        p.Text("自分の駒を1つ選び、次にその駒から見える範囲にいる相手の駒を1つ選んで射抜く。")
         .Text("見える範囲は、その駒の横（同じ段）と前方すべて。距離は問わない。後ろ・斜め後ろの駒は狙えない。", 2)
         .Text("矢はまっすぐ飛ぶ。軌道の途中に駒（味方も）や壁があると、いちばん手前のものに当たり、狙った相手には届かない。途中に王将がいる相手は狙えない。相手にカーソルを合わせると、当たるところまでの軌道が塗られる。", 2)
         .Text("射抜いた相手の駒は取りになる（持ち駒になり、エナジーも得る）。盾・カウンターでは防がれ、火薬はその場で爆発する。味方に当たると、その駒は消失する。王将は射れない。")
         .Text($"討伐任務では王将が射る（駒を選ばず、射る相手だけを選ぶ）。ボスも射れる（{RaidRules.MagicBossDamage("Bow")} ダメージ）。防壁に守られた敵は射れない。");
    }

    static void UnlockDetail(RulesPage p)
    {
        p.Text("最初は使えない。次の2つが同時に成り立つと解放される（一度解放されたら、条件が崩れても解放のまま）。")
         .Text("① 相手の駒が1つ以上、自陣（自分側の3段）にいる　② 盤上の駒の数（火薬を除く）が、自分より相手のほうが多い", 2)
         .Text("達成状況（侵入 ○／×、駒数）は超常魔法のボタンの下に出る。1対局に1回だけ使える（使うと「使用済み」）。");
    }

    static void BlackHoleDetail(RulesPage p)
    {
        int size = MatchConfig.BlackHoleRadius * 2 + 1, core = MatchConfig.BlackHoleCoreRadius * 2 + 1;
        p.Text($"選んだマスを中心に {core}×{core} のブラックホールが現れ、{size}×{size} にある駒を、敵味方問わず飲み込む（盤外にはみ出してもよい）。対局が終わるまで残り、あとから入った駒も飲み込む（王将は残る）。")
         .Text("飲み込まれた駒は消失する。盾・巨人の HP・防壁とその守りでは防げず、火薬は爆発しない。炎上・落とし穴・壁も吸い込まれて、通常のマスに戻る（破壊されたマスは戻らない）。", 2)
         .Text($"どちらかの王将が {size}×{size} に入る位置は選べない。", 2)
         .Text($"討伐任務では {MatchConfig.BlackHoleSec:0} 秒たつと消える。残っている間は、入ってきた手下も飲み込む：")
         .Text($"{size}×{size} に触れているボスは、{MatchConfig.BlackHoleHitSec:0.0} 秒ごとに {RaidRules.MagicBossDamage(RaidRules.BlackHoleId)} ダメージを受ける（守備の間は受けない）。", 2)
         .Text("一度触れたボスは、進撃・突進・跳躍などで動いても、消えるまで中心へ引き寄せられる。ボスの攻撃は予告した範囲にそのまま当たる。", 2);
    }

    static void InvincibleDetail(RulesPage p)
    {
        p.Text($"自分の駒（王将も可。火薬・アンデッド・巨人は不可。討伐任務では王将だけ）を1つ選んで、発動したターンを含めて {InvincibleRules.Turns} ターン（合戦将棋型・討伐任務は {InvincibleRules.Turns * BattleRulesets.Kassen.Durations.BurnSecPerTurn:0} 秒）の間、無敵にする（虹色に輝く光）。取られないので、切れるまで盤に残る。")
         .Text("攻撃を受けない：取り・爆発・隕石・破壊砲・炎上・落とし穴・マスの破壊・ボスの攻撃は、どれも効かない。押し出されず、盾・カウンターも減らない。")
         .Text("攻撃したのが駒（移動・必殺技・狙撃・剣・弓矢・槍など）なら、その駒に返り、攻撃した駒が取られる（その駒の盾・カウンターは効く）。王将で攻撃すると、その王将が取られる。無敵どうしなら何も起こらない。", 2)
         .Text("討伐任務では、手下の攻撃は手下に返る。ボス本体には返らない。", 2)
         .Text("移動範囲が2倍になる：ふつうの動きに加えて、同じ動きを同じ向きに2回続けた先にも行ける。")
         .Text("動くと、通ったマスにも攻撃が当たる：相手の駒は全部取り、火薬は爆発させて通り抜ける。走り駒も、相手の駒を貫いて進む（桂馬は跳び越え、1回目に着地するマスにだけ当たる）。", 2)
         .Text("自分の駒・ボス・破壊されたマスと、盾・カウンター・無敵の駒や HP の残る巨人は通り抜けられない。移動先で防がれたら、元のマスへ跳ね返る。", 2)
         .Text("壁・防壁は一撃で壊して、そのまま進む。炎上・落とし穴は、通ると消える。ブラックホールは、範囲に入るだけで消し飛ばす（無敵の駒の上には開けない）。");
    }

    static void TimeStopDetail(RulesPage p)
    {
        int moves = MatchConfig.TimeStopMoves;
        p.Text($"画面の色が反転して時間が止まり、{moves} 回まで続けて行動できる（同じ駒を何回動かしてもよい）。")
         .Text("行動＝移動・持ち駒を打つ・魔法・必殺技・狙撃（各1回。錬成は数えない）。2回行動は使えない。相手の駒は動かない。")
         .Text($"残り回数は画面の上に出る。「解除」ボタン（{(Pad ? "View" : "Q キー")}）で、回数が残っていても終われる。")
         .Text("行動の効果はその場では起こらず「予定」になる（マスの角などに印が付く）：")
         .Text("取り → 相手の駒は灰色になって残る。以降はないものとして扱う（その上を通ったり止まったりできる）。", 2)
         .Text("火薬に重なる・撃つ → 爆発の予定。炎上・落とし穴に入る → 消失の予定。その駒はもう動かせない。", 2)
         .Text("成り・隕石や破壊砲で消える駒・マスの変化（落とし穴・壁の設置・破壊・炎上）も予定になる。", 2)
         .Text("時間停止中はエナジーが増えない（魔法の消費はその場で減る）。ファランクス・アンデッドなどの自動行動も止まる。")
         .Text("回数を使い切るか「解除」を押すと時間が動き出し、予定を起きた順にまとめて処理する（取りのエナジー・盾も、このとき有効になる）。")
         .Text($"合戦将棋型（基本対戦）：回数の上限はなく {BattleRulesets.Kassen.Durations.TimeStopSec:0} 秒だけ止まる。その間は発動した側の王将だけが動ける（魔法・錬成も使える。味方の CPU も止まる）。");
    }

    static void UndeadDetail(RulesPage p)
    {
        p.Text("復活するのは、倒された自分の初期配置の駒（王将以外。取られた駒も消失した駒も）。自陣の空きマスが足りない分は復活しない。")
         .Text("紫がかった半透明の駒で、緑の鬼火をまとう。持ち主は操作できず、必殺技も使えない。自分の魔法の対象にも選べない。")
         .Text("持ち主の手番の1手が終わるたび（手番が替わる前）に、全員が自動で1手ずつ動く（相手の王将に近い駒から順に）。")
         .Text("相手の王将を取れる手が最優先。なければ相手の王将に一番近づく手（同じなら相手の駒を取る手）。炎上・落とし穴のマスには入らない。", 2)
         .Text("相手の攻撃は通常どおり受ける。倒されると「成仏」して消える（持ち駒にならず、エナジーも入らない）。");
    }

    // ------------------------------------------------------------
    //  操作（Xbox のコントローラー。ふだんはこちら。PadInput.AlwaysPadLabels）
    // ------------------------------------------------------------
    static RulesPage PadControlsPage(RulesSources src)
    {
        RulesPage p = new RulesPage("操作");
        p.Heading("タイトル・メニューの画面")
         .Text("十字キー・左スティックで選んで A で決定、B で戻る。左右に並んだ項目は LB・RB でも選べる。")
         .Text("タイトル画面：「通常対局」（対戦モードの画面へ）／「討伐任務」（ボスバトル。ボス選択の画面へ。「討伐任務」のページ）を選ぶ。", 2)
         .Text("タイトル画面の下のボタン：「ルール」（この説明）・「棋譜を読み込んで再生」（棋譜のファイルを選んで、最初から再生する）・「クレジット」（使っているフォント・アイコン・ライブラリとそのライセンス。Y でも開く）。十字キーの下で移って A で押す", 2)
         .Text("対戦モード・ボス選択の画面の「◀ タイトルに戻る」（B。十字キーの下で選んで A でも）で、タイトル画面へ戻る。", 2)
         .Text("Menu でルール説明（この画面）を開く。対局中は、Menu で一時停止して「ルール説明」を選ぶ。", 2);
        p.Heading("対戦モード")
         .Text("タイトル画面の「通常対局」で選ぶ：「2人で対戦」（1 台の画面で交代に操作）／「CPU と対戦」（自分が先手か後手か・CPU の強さを選ぶ）");
        for (int lv = CpuLevels.Min; lv <= CpuLevels.Max; lv++) p.Text($"{CpuLevels.Label(lv)}：{CpuLevels.Note(lv)}", 2);
        p.Text("CPU と対戦では、魔法スキルの編成は自分の分だけ（CPU は自分で選ぶ）。盤は回らず、いつも自分が手前。CPU の手番は操作できない（考えている間も画面は動く）");
        if (src.CpuSide.HasValue)
        {
            string me = src.CpuSide.Value == PlayerType.Player1 ? "後手" : "先手";
            p.Text($"この対局：あなたは{me}、CPU は {CpuLevels.Label(src.CpuLevel)}", 1, "CPU");
        }

        p.Heading("盤の操作")
         .Text("カーソル移動：十字キー・左スティック（倒し続けると続けて動く）")
         .Text("決定：A　　取り消し：B")
         .Text("駒を動かす：動かす駒で A → 光っているマスで A")
         .Text("持ち駒を打つ：X → 十字キーで駒を選んで A → 打つマスで A")
         .Text("成る・成らない：十字キーで選んで A")
         .Text("一時停止：Menu。どの戦闘型でも対局中に止められる（オンライン対戦を除く）");

        p.Heading("錬成・必殺技・魔法")
         .Text("駒錬成：LT を押しながら十字キーで駒を選び（錬成のボタンに [LT+A] と出る）、LT を押しながら A")
         .Text("必殺技：オーラの出ている駒を選んで Y")
         .Text("狙撃：狙撃手を選んで RB → 撃つ駒で A")
         .Text("魔法：RT を押しながら A・B・X・Y・RB（編成の枠の 1〜5 番目）→ 対象・範囲を A で決定（LB：向きを変える ／ B：やめる）")
         .Text("時間停止の解除：View")
         .Text("（LT・RT を押している間は、ほかのボタンと十字キーはふだんの操作にならない）", 2);

        p.Heading("合戦将棋型の操作（先手・後手が同時に操作する）")
         .Text("2 人で対戦：1 つ目につないだコントローラーが先手、2 つ目が後手。ボタンの割り当てはどちらも上と同じ。CPU と対戦・討伐任務はどのコントローラーでもよい")
         .Text("基本対戦の合戦将棋型では、選べる駒は王将だけ（王将以外の駒・持ち駒は味方の CPU が動かす。味方の CPU は必殺技を使わない）。魔法・錬成は王将（プレイヤー）だけが使える。")
         .Text("一時停止：Menu（画面の上の「一時停止」ボタン）。十字キーの上下で「対局に戻る」「ルール説明」「モード選択に戻る」（対局を終了する）を選んで A。B・Menu でも対局に戻る（ルール説明を開いている間も止まる）。");

        p.Heading("討伐任務の操作")
         .Text("王将の移動：左スティック・十字キー（斜めも。倒し続けると続けて動く）。「対局開始！」が出ている間も動ける（攻撃・錬成・魔法は消えてから）")
         .Text("錬成：Y で錬成する駒を選ぶ帯 → LB・RB で選んで A → 置くマスで A（B で戻る）")
         .Text("魔法：X で魔法を選ぶ帯 → LB・RB で選んで A → マスを選ぶ魔法はマスで A（B で戻る）")
         .Text("時間停止の解除：View");

        p.Heading("棋譜")
         .Text("棋譜メニュー：左下の「棋譜」ボタン（B で閉じる）。この対局の棋譜の保存（.json）・棋譜を読み込んで再生（等速・4倍速）・今の局面の書き出しと読み込み")
         .Text("棋譜の再生中は操作できない（画面の上に進み具合。「再生を止める」でその局面から続けて指せる）。最後まで再生しても、その局面から続けて指せる")
         .Text("結果画面の「棋譜を保存」でも保存できる");

        p.Heading("この画面")
         .Text("開く・閉じる：Menu（「ルール」ボタン）。B でも閉じる")
         .Text("ページの切り替え：LB・RB ／ 十字キーの左右　　スクロール：十字キーの上下 ／ 右スティック")
         .Text("ブラウザ版は、ページを開いたあとコントローラーのボタンを一度押すと使えるようになる", 2);
        return p;
    }

    // ------------------------------------------------------------
    //  操作（キーボード・マウス）
    // ------------------------------------------------------------
    static RulesPage ControlsPage(RulesSources src)
    {
        RulesPage p = new RulesPage("操作");
        p.Heading("タイトル画面")
         .Text("遊ぶモードを選ぶ：「通常対局」（対戦モードの画面へ）／「討伐任務」（ボスバトル。ボス選択の画面へ。「討伐任務」のページ）。← → で選んで Enter（Space）で決定、マウスでも選べる。")
         .Text("下のボタン：「ルール」（この説明。Tab キーでも開く）・「棋譜を読み込んで再生」（棋譜のファイルを選んで、最初から再生する）・「クレジット」（使っているフォント・アイコン・ライブラリとそのライセンス。C キーでも開く）", 2)
         .Text("対戦モード・ボス選択の画面の「◀ タイトルに戻る」（Esc）で、タイトル画面へ戻る。", 2);
        p.Heading("対戦モード")
         .Text("タイトル画面の「通常対局」で選ぶ：「2人で対戦」（1 台の画面で交代に操作）／「CPU と対戦」（自分が先手か後手か・CPU の強さを選ぶ）");
        for (int lv = CpuLevels.Min; lv <= CpuLevels.Max; lv++) p.Text($"{CpuLevels.Label(lv)}：{CpuLevels.Note(lv)}", 2);
        p.Text("CPU と対戦では、魔法スキルの編成は自分の分だけ（CPU は自分で選ぶ）。盤は回らず、いつも自分が手前。CPU の手番は操作できない（考えている間も画面は動く）");
        if (src.CpuSide.HasValue)
        {
            string me = src.CpuSide.Value == PlayerType.Player1 ? "後手" : "先手";
            p.Text($"この対局：あなたは{me}、CPU は {CpuLevels.Label(src.CpuLevel)}", 1, "CPU");
        }

        p.Heading("盤の操作")
         .Text("カーソル移動：W A S D ／ 矢印キー")
         .Text("決定：F　　取り消し：Space")
         .Text("駒を動かす：動かす駒で F → 光っているマスで F")
         .Text("持ち駒を打つ：H → 左右で駒を選んで F → 打つマスで F")
         .Text("成る・成らない：左右で選んで F（J キーで「成らない」）")
         .Text("一時停止：Esc（「一時停止」ボタン）。どの戦闘型でも対局中に止められる（オンライン対戦を除く）");

        List<string> forgeKeys = new List<string>();
        if (src.ForgeRecipes != null && src.ForgeKeyLabel != null)
        {
            for (int i = 0; i < src.ForgeRecipes.Count; i++)
            {
                ForgeRecipe r = src.ForgeRecipes[i];
                string key = src.ForgeKeyLabel(i);
                if (r == null || string.IsNullOrEmpty(key)) continue;
                string name = string.IsNullOrEmpty(r.label) ? PieceNames.Full(r.pieceType) : r.label;
                forgeKeys.Add($"{key}＝{name}");
            }
        }

        p.Heading("錬成・必殺技・魔法")
         .Text(forgeKeys.Count > 0
             ? $"駒錬成：画面右上のボタン（{string.Join("・", forgeKeys)}）"
             : "駒錬成：画面右上のボタン")
         .Text("必殺技：オーラの出ている駒を選んで E（「必殺技」ボタン）")
         .Text("狙撃：狙撃手を選んで G（「狙撃」ボタン）→ 撃つ駒で F")
         .Text("魔法：画面の魔法ボタンをクリック → 対象・範囲を F で決定（R：向きを変える ／ Space：やめる）")
         .Text("時間停止の解除：Q（「解除」ボタン）");

        p.Heading("棋譜")
         .Text("棋譜メニュー：K（左下の「棋譜」ボタン）。この対局の棋譜の保存（.json）・棋譜を読み込んで再生（等速・4倍速）・今の局面の書き出しと読み込み")
         .Text("棋譜の再生中は操作できない（画面の上に進み具合。「再生を止める」でその局面から続けて指せる）。最後まで再生しても、その局面から続けて指せる")
         .Text("結果画面の「棋譜を保存」でも保存できる")
         .Text("合戦将棋型の棋譜も保存・再生できる（時刻つき。早送りは時間の進み方が 4 倍）。局面は同じ戦闘型の対局で読み込める");
        p.Heading("合戦将棋型の操作（先手・後手が同時に操作する）");
        foreach (SeatKeys k in new[] { SeatKeys.KassenSente, SeatKeys.KassenGote })
        {
            p.Sub(k.Name)
             .Text($"カーソル {SeatKeys.Labels(k.Up, k.Left, k.Down, k.Right)}　決定 {SeatKeys.Label(k.Ok)}　取消 {SeatKeys.Label(k.Cancel)}　持ち駒 {SeatKeys.Label(k.Hand)}", 2)
             .Text($"必殺技 {SeatKeys.Label(k.Special)}　狙撃 {SeatKeys.Label(k.Snipe)}　範囲の向き {SeatKeys.Label(k.Orient)}　時間停止の解除 {SeatKeys.Label(k.Release)}", 2)
             .Text($"魔法 {SeatKeys.Label(k.Skills, 0)}〜{SeatKeys.Label(k.Skills, k.Skills.Length - 1)}（編成の枠の順）　錬成 {SeatKeys.Labels(new[] { k.Forge[0] })}・{SeatKeys.Label(k.Forge, 1)}", 2);
        }
        SeatKeys solo = SeatKeys.KassenSolo("CPU と対戦（あなたの席）");
        string All(UnityEngine.InputSystem.Key[] keys)
        {
            List<string> names = new List<string>();
            foreach (UnityEngine.InputSystem.Key key in keys)
            {
                string n = SeatKeys.KeyName(key);
                if (!names.Contains(n)) names.Add(n);
            }
            return string.Join("・", names);
        }
        p.Sub(solo.Name)
         .Text($"キーボード全体を使う：カーソル {SeatKeys.Labels(solo.Up, solo.Left, solo.Down, solo.Right)}　決定 {All(solo.Ok)}　取消 {All(solo.Cancel)}　持ち駒 {SeatKeys.Label(solo.Hand)}", 2)
         .Text($"必殺技 {SeatKeys.Label(solo.Special)}　狙撃 {SeatKeys.Label(solo.Snipe)}　範囲の向き {SeatKeys.Label(solo.Orient)}　時間停止の解除 {SeatKeys.Label(solo.Release)}　魔法 {SeatKeys.Label(solo.Skills, 0)}〜{SeatKeys.Label(solo.Skills, solo.Skills.Length - 1)}　錬成 {All(solo.Forge)}", 2);
        p.Text("基本対戦の合戦将棋型では、選べる駒は王将だけ（王将以外の駒・持ち駒は味方の CPU が動かす。味方の CPU は必殺技を使わない）。必殺技・狙撃のキーも王将の分だけ。魔法・錬成は王将（プレイヤー）だけが使える。")
         .Text("成る・成らない：カーソルのキーで選んで決定。画面のボタン（魔法・錬成・必殺技・狙撃）は、最後にキーを押した側（「操作中」）の分。")
         .Text("一時停止：Esc（画面の上の「一時停止」ボタン）。↑ ↓ で「対局に戻る」「ルール説明」「モード選択に戻る」（対局を終了する）を選んで Enter。Esc でも対局に戻る。");

        p.Heading("ゲームパッド（Xbox のコントローラーなど）")
         .Text("キーボードと同時に使える。最後に触ったのがパッドなら、画面のキーの案内もパッドのボタンの名前になる")
         .Text("カーソル：十字キー・左スティック（倒し続けると続けて動く）　決定：A　取消：B", 2)
         .Text("持ち駒：X　必殺技：Y　狙撃：RB　範囲の向き：LB　時間停止の解除：View", 2)
         .Text("魔法：RT を押しながら A・B・X・Y・RB（編成の枠の 1〜5 番目）", 2)
         .Text("錬成：LT を押しながら十字キーでレシピを選び（錬成ボタンに [LT+A] と出る）、LT を押しながら A", 2)
         .Text("成る・成らない：十字キーで選んで A", 2)
         .Text("一時停止：Menu（対局中。ルール説明はそのメニューから開く）", 2)
         .Text("ルール説明：Menu で開く・閉じる（B でも閉じる。LB・RB でページ、十字キー・右スティックでスクロール）", 2)
         .Text("合戦将棋型の 2 人対戦：1 つ目につないだパッドが先手、2 つ目が後手（キーボードの左右の割り当てとも同時に使える）。CPU と対戦・討伐任務はどのパッドでもよい", 2)
         .Text("タイトル・モード選択などの画面：十字キーで選んで A、B で戻る", 2)
         .Text("ブラウザ版は、ページを開いたあとパッドのボタンを一度押すと使えるようになる", 2);

        p.Heading("この画面")
         .Text("開く・閉じる：Tab（「ルール」ボタン）。閉じる：Esc・Space・枠の外をクリックでも閉じる")
         .Text("ページの切り替え：上のタブ ／ ← →・A D　　スクロール：マウスホイール ／ ↑ ↓・W S");
        return p;
    }

    // ------------------------------------------------------------
    //  補助
    // ------------------------------------------------------------
    static bool HasRank(RulesSources src, SkillRank rank)
    {
        if (src.Magics == null) return false;
        foreach (SkillDefinition s in src.Magics)
        {
            if (s != null && s.Selectable && s.rank == rank) return true;
        }
        return false;
    }

    static bool HasRecipe(RulesSources src, PieceType type)
    {
        if (src.ForgeRecipes == null) return false;
        foreach (ForgeRecipe r in src.ForgeRecipes)
        {
            if (r != null && r.pieceType == type) return true;
        }
        return false;
    }

    // 行き先をカーソルで選ぶ魔法（SkillEffect.UsesDestination。ワープ・弓矢。向きで選ぶボムは除く）が候補にあるか
    static bool HasDestinationMagic(RulesSources src)
    {
        if (src.Magics == null) return false;
        foreach (SkillDefinition s in src.Magics)
        {
            if (s != null && s.Selectable && s.effect != null && s.effect.UsesDestination && !s.effect.AimsDirection) return true;
        }
        return false;
    }

    static SkillDefinition FindEffect<T>(RulesSources src) where T : SkillEffect
    {
        if (src.Magics == null) return null;
        foreach (SkillDefinition s in src.Magics)
        {
            if (s != null && s.Selectable && s.effect is T) return s;
        }
        return null;
    }

    static bool HasDeck(RulesSources src)
    {
        return (src.Player1Deck != null && src.Player1Deck.Count > 0) || (src.Player2Deck != null && src.Player2Deck.Count > 0);
    }

    static string DeckBadge(RulesSources src, SkillDefinition s)
    {
        bool p1 = src.Player1Deck != null && Contains(src.Player1Deck, s);
        bool p2 = src.Player2Deck != null && Contains(src.Player2Deck, s);
        if (p1 && p2) return "先手・後手";
        if (p1) return "先手";
        if (p2) return "後手";
        return null;
    }

    static bool Contains(IReadOnlyCollection<SkillDefinition> deck, SkillDefinition s)
    {
        foreach (SkillDefinition d in deck)
        {
            if (d == s) return true;
        }
        return false;
    }

    // 定義データの説明文を 1 行にそろえる（アセットの改行は詰める）
    static string Clean(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        return text.Replace("\r", "").Replace("\n", "").Trim();
    }
}

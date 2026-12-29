using System.Collections.Generic;

// 展示の「討伐任務だけ」（ExhibitionConfig.RaidOnly）のときのルール説明。遊びながら見返す、短い早見表。
//  ・ページは「遊び方」「ボス」「魔法」「錬成」「操作」。1 行で読み切れる長さにする（細かい決まりや、画面を見れば分かることは書かない）
//  ・対局中は、その対局に関係のあるもの（戦っているボス・編成した魔法・錬成できる駒）を先に、または、それだけを出す
//  ・全部の決まりを書いたルール説明は RulesBook（通常対局もあるときはそちら）
// 数値は定義（BossDefs・RaidRules・GameModes など）から取る
public static class RaidRulesBook
{
    public static List<RulesPage> Build(RulesSources src)
    {
        if (src == null) src = new RulesSources();
        return new List<RulesPage> { PlayPage(src), BossPage(src), MagicPage(src), ForgePage(src), ControlsPage(src) };
    }

    static bool IsShogi(RulesSources src) => src.Boss != null && src.Boss.IsShogiBoss;

    // ------------------------------------------------------------
    //  遊び方
    // ------------------------------------------------------------
    static RulesPage PlayPage(RulesSources src)
    {
        RulesPage p = new RulesPage("遊び方");
        if (IsShogi(src))
        {
            ShogiRules(p, src);
            return p;
        }
        p.Heading("勝ち負け")
         .Text("ボスの HP を 0 にする", 1, "勝ち")
         .Text("王将の HP が 0 になる", 1, "負け")
         .Text("はやく倒すほど、高いランク（S・A・B・C）");
        p.Heading("戦い方")
         .Text("赤いマスに攻撃が来る。外へ逃げろ！")
         .Text("よけたあとが、攻撃のチャンス")
         .Text("動かすのは王将だけ。ほかの駒は、味方が自動で戦う");
        p.Heading("エナジー")
         .Text("魔法と錬成に使う")
         .Text($"{(BattleRulesets.Kassen.EnergyPerSec == 1 ? "1 秒に 1" : $"1 秒に {BattleRulesets.Kassen.EnergyPerSec}")} たまる。手下を倒すと、もっと増える")
         .Text("一覧の赤いものが、今使える");
        if (src.Boss == null) ShogiRules(p, src); // 対局の外では、棋士戦の決まりも続けて見せる
        return p;
    }

    static void ShogiRules(RulesPage p, RulesSources src)
    {
        bool here = IsShogi(src);
        p.Heading(here ? "勝ち負け" : $"{BossDefs.Kishi.Name}戦だけの決まり")
         .Text("棋士の王将を取る・詰ませる", 1, "勝ち")
         .Text($"あなたの王将が取られる・詰む・同じ局面が {RepetitionTracker.RepeatLimit} 回出る", 1, "負け")
         .Text("少ないターンで勝つほど、高いランク（S・A・B・C）");
        if (here) p.Heading("戦い方");
        p.Text("1 手ずつ交互に指す。魔法を使うのも 1 手")
         .Text($"エナジーは自分の番ごとに{(here && src.Mode != null ? $" +{src.Mode.TurnEnergy(PlayerType.Player1)}" : "たまる")}。駒を取ると、もっと増える")
         .Text("王手されたら、王将を逃がすか、魔法で守る");
        if (here) p.Text("一覧の赤い魔法が、今使える");
    }

    // ------------------------------------------------------------
    //  ボス
    // ------------------------------------------------------------
    static RulesPage BossPage(RulesSources src)
    {
        RulesPage p = new RulesPage("ボス");
        List<BossDef> bosses = new List<BossDef>();
        foreach (ExhibitionRaidBoss b in ExhibitionConfig.Current.RaidBosses) bosses.Add(b.Def);
        string now = src.Boss != null ? src.Boss.GroupId : null;
        BossDef current = bosses.Find(b => b.GroupId == now);
        if (current != null) // 戦っているボスを先頭に
        {
            bosses.Remove(current);
            bosses.Insert(0, current);
        }
        foreach (BossDef def in bosses)
        {
            p.Heading(def == current ? $"{src.Boss.Name}（いま戦っているボス）" : def.Name);
            BossTips(p, def);
        }
        return p;
    }

    // ボスごとの、戦い方のヒント
    static void BossTips(RulesPage p, BossDef def)
    {
        if (def.GroupId == BossDefs.Akaoni.GroupId)
        {
            p.Text("金棒が来る前に、赤いマスから離れる")
             .Text($"「{BossAttacks.NameOf("rampage")}」の間は逃げ切ろう。終わるとしばらく止まる")
             .Text("小さい鬼は、踏まれる前に倒す。エナジーにもなる");
        }
        else if (def.GroupId == BossDefs.Daishogun.GroupId)
        {
            p.Text("大将軍と、兵も全滅させたら勝ち")
             .Text("防壁のうしろの兵には、攻撃が届かない")
             .Text($"「{BossAttacks.NameOf("guard")}」の間は、大将軍にダメージが入らない");
        }
        else if (def.IsShogiBoss)
        {
            p.Text("将棋の達人。取った駒も打ってくる")
             .Text("停止世界で、王将まで一気に攻めこもう")
             .Text($"{GameModes.ShogiRaidExHard.KishiReinforceEvery} ターンごとに持ち駒が増える", 1, KishiLevels.Label(KishiLevels.ExHard));
        }
        else if (def.IsFortress)
        {
            p.Text($"{FortressRules.BossFloor} つの階層をのぼって、最上階のボスを倒す。やることは画面の上に出る")
             .Text($"錬成は第 {FortressRules.ForgeFloor} 階層、魔法は第 {FortressRules.MagicFloor} 階層から使える", 1, KishiLevels.Label(KishiLevels.Normal))
             .Text("床の外は空。翼で渡って、弓矢で撃ち落とす", 1, KishiLevels.Label(KishiLevels.Hard))
             .Text("盤の外のビットに注意。出口の右に回復アイテムがある", 1, KishiLevels.Label(KishiLevels.ExHard));
        }
        else if (def.HasSky)
        {
            p.Text("真ん中より奥は空。入れるのは、鳥と、翼をつけた王将だけ")
             .Text("突進で降りてきたところをねらう")
             .Text($"空で隕石を当てると、ダメージ {RaidRules.SkyfallDamageRate} 倍で気絶する");
        }
    }

    // ------------------------------------------------------------
    //  魔法・錬成
    // ------------------------------------------------------------
    static RulesPage MagicPage(RulesSources src)
    {
        RulesPage p = new RulesPage("魔法");
        bool shogi = IsShogi(src);
        // 対局中は編成した魔法だけ。対局の外では、展示のボスの編成に入っている魔法
        IEnumerable<SkillDefinition> list = src.Player1Deck != null && src.Player1Deck.Count > 0 ? src.Player1Deck : UsedMagics(src);
        p.Heading("（　）は使うエナジー");
        foreach (SkillRank rank in new[] { SkillRank.Normal, SkillRank.Ultimate, SkillRank.Transcendent })
        {
            bool first = true;
            foreach (SkillDefinition s in list)
            {
                if (s == null || s.debugOnly || s.rank != rank) continue;
                if (first) p.Sub(SkillRanks.Label(rank) + (rank == SkillRank.Transcendent ? "　1 対局に 1 回だけ" : ""), SkillRanks.ColorOf(rank));
                first = false;
                p.Text($"{s.skillName}（{s.cost}）　{RulesBook.RaidMagicText(s, shogi) ?? s.description}", 2);
            }
        }
        return p;
    }

    static List<SkillDefinition> UsedMagics(RulesSources src)
    {
        HashSet<SkillDefinition> used = new HashSet<SkillDefinition>();
        foreach (ExhibitionRaidBoss b in ExhibitionConfig.Current.RaidBosses)
        {
            foreach (LoadoutPreset preset in new[] { b.loadout, b.hardLoadout })
            {
                if (preset != null) used.UnionWith(preset.skills);
            }
        }
        List<SkillDefinition> list = new List<SkillDefinition>();
        if (src.Magics == null) return list;
        foreach (SkillDefinition s in src.Magics) if (used.Contains(s)) list.Add(s); // 並びは魔法の一覧の順
        return list;
    }

    static RulesPage ForgePage(RulesSources src)
    {
        RulesPage p = new RulesPage("錬成");
        bool shogi = IsShogi(src);
        if (shogi && (src.ForgeRecipes == null || src.ForgeRecipes.Count == 0))
        {
            p.Heading("この対局では使えない").Text("王将と魔法で戦おう");
            return p;
        }
        p.Heading("エナジーで駒を作って、盤に置く")
         .Text(shogi ? "置いた駒は、王将と同じように自分で動かす。置くのも 1 手" : "置いた駒は、味方が自動で動かす");
        p.Heading("作れる駒（　）は使うエナジー");
        if (src.Boss != null && src.ForgeRecipes != null)
        {
            foreach (ForgeRecipe r in src.ForgeRecipes) if (r != null) p.Text($"{PieceNames.Full(r.pieceType)}（{r.cost}）　{PieceText(r.pieceType, shogi)}");
            return p;
        }
        foreach (PieceType t in new[] { PieceType.Gunpowder, PieceType.Sniper, PieceType.Bird, PieceType.Giant })
        {
            RaidForgeOption? o = RaidRules.ForgeRecipeOf(t);
            if (o.HasValue) p.Text($"{PieceNames.Full(t)}（{o.Value.Cost}）　{PieceText(t, false)}");
        }
        p.Text("ほかに、はじめに並んでいる駒も作れる");
        return p;
    }

    // 錬成駒のひとこと説明（チュートリアルの一覧と、このルール説明）。shogi：棋士戦（ボスの HP がないので、ダメージは出さない）
    public static string PieceText(PieceType type, bool shogi)
    {
        string hit(int d) => shogi ? "" : $"（ボスに {d} ダメージ）";
        switch (type)
        {
            case PieceType.Sniper: return "動けないが、どんなに遠くの敵も撃てる" + hit(RaidRules.SnipeBossDamage);
            case PieceType.Gunpowder: return "駒が重なると、まわり 3×3 が大爆発" + hit(RaidRules.ExplosionBossDamage);
            case PieceType.Bird: return "前の 3 マスへ動ける。炎上や落とし穴、空の上も平気";
            case PieceType.Giant: return $"3×3 マスの大きな駒。前へ突進する。{GiantRules.MaxHp} 回攻撃されるまで倒れない";
            case PieceType.BossAkaoni:
            case PieceType.BossDaishogun:
            case PieceType.BossMaou:
            case PieceType.BossHiryu: return $"ボスの力を持つ切り札。{GiantRules.MaxHpOf(type)} 回攻撃されるまで倒れない" + hit(RaidRules.PieceBossDamage(type, false));
            case PieceType.Pawn: return "前へ 1 マス";
            case PieceType.Lance: return "前へ、まっすぐどこまでも";
            case PieceType.Knight: return "2 マス前の左右へ跳ぶ";
            case PieceType.SilverGeneral: return "前と、ななめへ 1 マス";
            case PieceType.GoldGeneral: return "前・ななめ前・横・うしろへ 1 マス";
            case PieceType.Bishop: return "ななめに、どこまでも";
            case PieceType.Rook: return "縦横に、どこまでも";
            default: return "";
        }
    }

    // ------------------------------------------------------------
    //  操作（キーの名前は席の割り当てから。コントローラーとキーボードの出し分けは PadInput.ShowPadLabels）
    // ------------------------------------------------------------
    static RulesPage ControlsPage(RulesSources src)
    {
        RulesPage p = new RulesPage("操作");
        if (!IsShogi(src))
        {
            SeatKeys k = SeatKeys.RaidSolo("");
            p.Heading(src.Boss == null ? "ボス戦" : "対局")
             .Text(k.KingMoveLabel, 1, "動く")
             .Text($"{k.AttackLabel} を押しながら、敵の方へ", 1, "攻撃")
             .Text(MenuHow(k, SeatAction.MagicMenu), 1, "魔法")
             .Text($"{MenuHow(k, SeatAction.ForgeMenu)} → 置くマスで {k.LabelOf(SeatAction.Ok)}", 1, "錬成");
            Common(p, k);
        }
        if (src.Boss == null || IsShogi(src))
        {
            SeatKeys k = SeatKeys.ShogiRaid;
            string ok = k.LabelOf(SeatAction.Ok);
            p.Heading(src.Boss == null ? $"{BossDefs.Kishi.Name}戦" : "対局")
             .Text($"王将で {ok} → 光っているマスで {ok}", 1, "動く・取る")
             .Text(MenuHow(k, SeatAction.MagicMenu), 1, "魔法");
            if (src.Boss == null || (src.ForgeRecipes != null && src.ForgeRecipes.Count > 0))
                p.Text($"{MenuHow(k, SeatAction.ForgeMenu)} → 置くマスで {ok}", 1, "錬成");
            if (src.Boss != null) Common(p, k);
        }
        return p;
    }

    static string MenuHow(SeatKeys k, SeatAction menu) => $"{k.LabelOf(menu)} → {k.MenuCycleLabel} で選んで {k.LabelOf(SeatAction.Ok)}";

    static void Common(RulesPage p, SeatKeys k)
    {
        p.Text(k.LabelOf(SeatAction.Cancel), 1, "取り消し")
         .Text(k.LabelOf(SeatAction.Release), 1, "停止世界を早めに終わる")
         .Text(PadInput.ShowPadLabels ? PadInput.Name(PadInput.Button.Menu) : "Esc", 1, "一時停止");
    }
}

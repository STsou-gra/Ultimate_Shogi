using System.Collections.Generic;
using UnityEngine;

// 魔法スキルの編成画面（DeckSelectController・LoadoutDetailView・SkillDetailPopup）と出撃準備（RaidPrep）の決まりの確認（MatchSnapshotChecks の続き。EditMode テストに並ぶ）。
// Prototype のコミット 80dd2f9（src/scenes/LoadoutScene.js・src/ui/SkillCard.js・src/defs/magic/index.js・tests/core/actions.test.js）に合わせたもの
public static partial class MatchSnapshotChecks
{
    // 魔力の火花はデバッグ用：定義は SkillDatabase に残る（棋譜の再生で Id から引ける）が、編成の候補・CPU の編成・ルール説明には出ない
    public static void CheckDebugMagicIsNotSelectable()
    {
        SkillDatabase db = SkillDatabase.LoadDefault();
        True(db != null, "Resources/SkillDatabase がない");
        SkillDefinition spark = null;
        foreach (SkillDefinition s in db.allSkills)
        {
            if (s != null && s.Id == "TestSpark") spark = s;
        }
        True(spark != null, "魔力の火花（TestSpark_Definition）が SkillDatabase から消えている（昔の棋譜を再生できなくなる）");
        True(spark.debugOnly && !spark.Selectable, "魔力の火花がデバッグ用（debugOnly）になっていない");
        True(!db.Selectable.Contains(spark), "魔力の火花が編成の候補（SkillDatabase.Selectable）に入っている");

        for (uint seed = 1; seed <= 200; seed++)
        {
            foreach (SkillDefinition s in CpuLoadout.Choose(db.allSkills, seed))
            {
                True(s != spark, $"CPU の編成に魔力の火花が入った（seed {seed}）");
                True(s == null || RaidRules.IsMagicUsable(s.Id), $"CPU の編成に、使えない魔法「{(s != null ? s.skillName : "")}」が入った（seed {seed}）");
            }
        }

        string rules = RulesText(new RulesSources { Magics = db.allSkills });
        True(!rules.Contains(spark.skillName), "ルール説明に魔力の火花が載っている");
        True(rules.Contains("盾"), "ルール説明に盾がない（魔法の一覧が空になっている）");
    }

    // 説明欄・「くわしい説明」の説明と補足は、ルール説明と同じ文
    public static void CheckSkillDetailMatchesRulesBook()
    {
        SkillDatabase db = SkillDatabase.LoadDefault();
        True(db != null, "Resources/SkillDatabase がない");
        RulesSources src = new RulesSources { Magics = db.allSkills };
        ForgeRecipeBook book = ForgeRecipeBook.LoadDefault();
        if (book != null) src.ForgeRecipes = book.recipes;
        string rules = RulesText(src);

        int withDetails = 0;
        foreach (SkillDefinition s in db.Selectable)
        {
            // 使えない魔法（どのモードでも編成に出ない）は、ルール説明にも出さない
            if (!RaidRules.IsMagicUsable(s.Id))
            {
                True(!rules.Contains(RulesBook.MagicDescription(s)), $"使えない魔法「{s.skillName}」がルール説明に出ている");
                continue;
            }
            string desc = RulesBook.MagicDescription(s);
            True(desc.Length > 0, $"{s.skillName} の説明文が空");
            True(rules.Contains(desc), $"{s.skillName} の説明文がルール説明の一覧と違う");
            True(RulesBook.MagicTagText(s).StartsWith(SkillRanks.Label(s.rank)), $"{s.skillName} の詳細の印にランクがない");

            List<RulesLine> lines = RulesBook.MagicDetailLines(s, src);
            if (lines.Count > 0) withDetails++;
            foreach (RulesLine line in lines)
            {
                True(line.Kind != RulesLineKind.Heading, $"{s.skillName} の補足に見出しが入っている");
                True(rules.Contains(line.Text), $"{s.skillName} の補足「{line.Text}」がルール説明の「魔法の補足」にない");
            }
            string formatted = SkillDetailPopup.FormatDetails(lines);
            foreach (RulesLine line in lines) True(formatted.Contains(line.Text), $"{s.skillName} の補足が詳細のポップアップの文に入っていない");
        }
        True(withDetails > 0, "補足のある魔法が 1 つもない（MagicDetailLines が空を返している）");
    }

    // 出撃準備のおすすめの編成：どのボス・どの難易度でも、直さずにそのまま出撃できる
    public static void CheckRaidPrepRecommendedIsReady()
    {
        int count = 0;
        foreach (BossDef root in BossDefs.All)
        {
            if (root == null || !root.Implemented) continue;
            for (int level = 0; level < root.LevelCount; level++)
            {
                BossDef def = BossDefs.OfLevel(root, level);
                string name = root.NameWithLevel(level);
                SkillDefinition[] magic = RaidPrep.RecommendedMagic(def);
                string problem = RaidPrep.MagicProblem(def, magic);
                True(problem == null, $"「{name}」のおすすめの魔法で出撃できない（{problem}）");
                List<RaidEditTarget> targets = RaidPrep.EditTargets(def);
                True(targets.Contains(RaidEditTarget.Magic), $"「{name}」で魔法スキルを直せない");
                if (!def.IsShogiBoss)
                {
                    RaidFormation f = RaidPrep.RecommendedFormation(def);
                    True(RaidRules.IsValid(f, def), $"「{name}」のおすすめの編成が正しくない：{string.Join("／", RaidRules.Validate(f, def, out _))}");
                    True(RaidPrep.IsRecommended(def, f, magic), $"「{name}」のおすすめの編成が、おすすめと見なされない");
                    True(targets.Contains(RaidEditTarget.Placement) == !def.NoPlacement, $"「{name}」の初期配置を直せるかが違う");
                }
                count++;
            }
        }
        True(count > 0, "出撃できるボスがいない");
    }

    // 要塞の必須の魔法が欠けると、出撃できない理由が出る
    public static void CheckRaidPrepMagicProblem()
    {
        BossDef fort = BossDefs.ById("yousai"), sky = BossDefs.YousaiHard;
        True(RaidPrep.RequiredMagic(fort).Length > 0 && RaidPrep.AnyOfMagic(sky).Length > 0, "要塞・天空要塞に必要な魔法が決まっていない");
        SkillDefinition[] magic = RaidPrep.RecommendedMagic(fort);
        foreach (string id in RaidPrep.RequiredMagic(fort))
        {
            SkillDefinition[] without = (SkillDefinition[])magic.Clone();
            int i = System.Array.FindIndex(without, s => s != null && s.Id == id);
            without[i] = SkillDatabase.LoadDefault().Selectable.Find(s => s.rank == without[i].rank && RaidRules.IsMagicUsable(s.Id) && !System.Array.Exists(magic, m => m != null && m.Id == s.Id));
            True(RaidPrep.MagicProblem(fort, without) != null, $"要塞に「{id}」なしで出撃できてしまう");
        }
        // 空き枠があってもよい。全部空・超常魔法 2 つは出撃できない
        List<SkillDefinition> usable = SkillDatabase.LoadDefault().Selectable.FindAll(s => RaidRules.IsMagicUsable(s.Id));
        SkillDefinition[] few = usable.FindAll(s => System.Array.IndexOf(RaidPrep.RequiredMagic(fort), s.Id) >= 0).ToArray();
        System.Array.Resize(ref few, SkillRanks.SlotCount);
        True(RaidPrep.MagicProblem(fort, few) == null, "空き枠があると出撃できない（必須の魔法はある）");
        True(RaidPrep.MagicProblem(fort, new SkillDefinition[SkillRanks.SlotCount]) != null && RaidPrep.MagicProblem(fort, null) != null, "魔法が 0 個でも出撃できてしまう");
        few[2] = usable.FindAll(s => s.rank == SkillRank.Transcendent)[0];
        few[3] = usable.FindAll(s => s.rank == SkillRank.Transcendent)[1];
        True(RaidPrep.MagicProblem(fort, few) != null, "超常魔法を 2 つ入れて出撃できてしまう");
    }

    static string RulesText(RulesSources src)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        foreach (RulesPage page in RulesBook.Build(src)) sb.Append(page.ToPlainText());
        return sb.ToString();
    }
}

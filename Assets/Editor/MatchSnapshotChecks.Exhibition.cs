using System.Collections.Generic;
using UnityEngine;

// 展示（試遊）の設定の確認：Resources/Exhibition/ExhibitionConfig が読めて、おすすめ編成・CPU の対戦相手の参照が切れていないこと。
// MatchSnapshotChecks の続き（EditMode テストとメニュー「UltimateShogi/局面の書き出しを確かめる」から呼ばれる）
public static partial class MatchSnapshotChecks
{
    // 展示の設定：アセットがあり、オフライン専用で、おすすめ編成はどれも魔法が揃っていて（デバッグ用の魔法を含まない）、
    // 既定の編成・既定の相手が一覧に入っている。相手の編成も揃っていて、戦闘型の Id が正しい
    public static void CheckExhibitionConfig()
    {
        ExhibitionConfig config = Resources.Load<ExhibitionConfig>(ExhibitionConfig.ResourcePath);
        True(config != null, $"展示の設定（Resources/{ExhibitionConfig.ResourcePath}）が読めない");
        True(config.offlineOnly, "展示の設定がオフライン専用になっていない");

        List<LoadoutPreset> presets = config.Presets;
        True(presets.Count > 0, "おすすめ編成が 1 つもない");
        True(config.DefaultPreset != null && presets.Contains(config.DefaultPreset), "既定のおすすめ編成が一覧にない");
        SkillDatabase db = SkillDatabase.LoadDefault();
        foreach (LoadoutPreset p in presets)
        {
            string problem;
            True(p.IsComplete(out problem), $"おすすめ編成「{p.Label}」の魔法が揃っていない（{problem}）");
            foreach (SkillDefinition s in p.skills)
            {
                True(s != null, $"おすすめ編成「{p.Label}」に参照の切れた魔法がある");
                True(s.Selectable, $"おすすめ編成「{p.Label}」にデバッグ用の魔法（{s.skillName}）が入っている");
                True(db != null && db.allSkills.Contains(s), $"おすすめ編成「{p.Label}」の魔法（{s.skillName}）が SkillDatabase にない");
            }
            True(System.Array.TrueForAll(p.ToSlots(), s => s != null), $"おすすめ編成「{p.Label}」のデッキに空き枠がある");
        }

        True(config.DefaultOpponent != null, "既定の CPU の対戦相手（defaultOpponent）がない");
        True(!config.quickStart || ExhibitionSetup.QuickBoss != null, "「すぐに遊ぶ」のボス（raidBosses の 1 行目）がない");
        True(ExhibitionSetup.DefaultDeck() != null, "既定のおすすめ編成が揃っていない");
        foreach (CpuOpponentDef o in config.opponents)
        {
            True(o != null, "CPU の対戦相手の一覧に参照の切れたものがある");
            True(o.level >= CpuLevels.Min && o.level <= CpuLevels.Max, $"対戦相手「{o.Label}」の強さが範囲外");
            True(string.IsNullOrEmpty(o.rulesetId) || BattleRulesets.ById(o.rulesetId) != null, $"対戦相手「{o.Label}」の戦闘型の Id（{o.rulesetId}）が正しくない");
            if (o.loadout != null)
            {
                string problem;
                True(o.loadout.IsComplete(out problem), $"対戦相手「{o.Label}」の編成が揃っていない（{problem}）");
            }
            True(config.OpponentById(o.Id) == o, $"対戦相手「{o.Label}」を Id で引けない");
        }

        CheckExhibitionRaid(config, db);

        // どのモードも、駒ごとの必殺技を使わないので、ルール説明にも出さない
        Equal(false, ExhibitionConfig.PieceSpecials, "駒ごとの必殺技を使うかの設定");
        string rules = RulesText(new RulesSources { Magics = db.allSkills, Specials = SpecialMoveBook.LoadDefault() });
        Equal(ExhibitionConfig.PieceSpecials, rules.Contains("必殺技"), "ルール説明に必殺技のことが出るか");
    }

    // 討伐任務だけ（raidOnly）：並べるボスがいて、どのボスも Id が正しく、魔法の編成が揃っていて討伐任務で使える魔法だけ、
    // 錬成駒が初期配置（おまかせ配置）と重ならずに数の上限に入っていて、自動で作る編成が正しい
    static void CheckExhibitionRaid(ExhibitionConfig config, SkillDatabase db)
    {
        if (config.raidOnly) True(config.RaidBosses.Count > 0, "討伐任務だけ（raidOnly）なのに、並べられるボス（raidBosses）がない");
        foreach (ExhibitionRaidBoss b in config.raidBosses)
        {
            True(b != null && b.Def != null, $"討伐任務のボスの Id（{(b != null ? b.bossId : "null")}）が正しくない");
            BossDef def = b.Def;
            True(def.Implemented, $"討伐任務のボス「{def.Name}」はまだ選べない");
            True(b.loadout != null, $"討伐任務のボス「{def.Name}」に魔法の編成がない");
            string problem;
            True(b.loadout.IsComplete(out problem), $"討伐任務のボス「{def.Name}」の魔法が揃っていない（{problem}）");
            foreach (SkillDefinition s in b.loadout.ToSlots())
            {
                True(RaidRules.IsMagicUsable(s.Id), $"討伐任務のボス「{def.Name}」の魔法「{s.skillName}」は{RaidRules.MagicBlockedText}");
                True(s.Selectable, $"討伐任務のボス「{def.Name}」の魔法にデバッグ用の魔法（{s.skillName}）が入っている");
                True(db != null && db.allSkills.Contains(s), $"討伐任務のボス「{def.Name}」の魔法（{s.skillName}）が SkillDatabase にない");
            }
            if (def.IsFortress && !def.IsMoon)
            {
                // 要塞：第 4 階層を抜けるのに剣・ワープが要る（ふつうの編成の画面では外せない魔法）
                foreach (string id in FortressRules.Floor4Magic)
                {
                    True(System.Array.Exists(b.loadout.ToSlots(), s => s != null && s.Id == id), $"討伐任務のボス「{def.Name}」の魔法に {id} がない（第 4 階層を抜けられない）");
                }
            }
            if (b.hardLoadout != null) CheckHardLoadout(b, def, db);
            if (def.IsFortress)
            {
                // 天空要塞（要塞の HARD）：第 1 階層の空を渡るのに、翼かワープが要る
                True(System.Array.Exists(b.LoadoutOf(BossDefs.YousaiHard).ToSlots(), s => s != null && System.Array.IndexOf(SkyRules.CrossMagic, s.Id) >= 0),
                    $"討伐任務の「{BossDefs.YousaiHard.Name}」の魔法に、翼もワープもない（第 1 階層を抜けられない）");
            }
            True(b.forgePicks.Count <= def.ForgeSlots, $"討伐任務のボス「{def.Name}」の錬成駒が {def.ForgeSlots} 種を超えている");
            if (def.IsShogiBoss)
            {
                CheckKishiFormations(config, def); // 棋士戦の編成は、ボスごとの錬成駒の数（ForgeSlots）ではなく難易度と設定で決まる
                continue;
            }
            RaidFormation f = ExhibitionSetup.RaidFormationOf(b, def);
            True(RaidRules.IsValid(f, def), $"討伐任務のボス「{def.Name}」の自動の編成が正しくない：{string.Join("／", RaidRules.Validate(f, def, out _))}");
            True(f.forgePicks.Count == b.forgePicks.Count, $"討伐任務のボス「{def.Name}」の錬成駒のうち、使えないものがある（{string.Join("・", b.forgePicks)}）");
        }
    }

    // 難易度 HARD だけの魔法：HARD のあるボスで、全部揃っていて、討伐任務で使える魔法だけ
    static void CheckHardLoadout(ExhibitionRaidBoss b, BossDef def, SkillDatabase db)
    {
        string name = $"討伐任務のボス「{def.Name}」の HARD の魔法";
        True(def.HasLevels, $"{name}があるのに、難易度がない");
        True(b.hardLoadout.IsComplete(out string problem), $"{name}が揃っていない（{problem}）");
        foreach (SkillDefinition s in b.hardLoadout.ToSlots())
        {
            True(RaidRules.IsMagicUsable(s.Id) && s.Selectable && db != null && db.allSkills.Contains(s), $"{name}「{s.skillName}」は使えない");
        }
    }

    // 棋士戦の編成：どの難易度も王将 1 枚（5九）だけ。錬成駒は NORMAL だけで、設定（kishiNormalForge・KishiForgePicks）のとおりに全部入る
    static void CheckKishiFormations(ExhibitionConfig config, BossDef def)
    {
        for (int level = KishiLevels.Normal; level < KishiLevels.Count; level++)
        {
            string name = $"「{def.Name}」（{KishiLevels.Label(level)}）";
            RaidFormation f = MatchSetup.KishiFormation(level);
            True(RaidRules.IsSoloKingFormation(new RaidFormation { pieces = f.pieces }), $"{name}の初期配置が王将 1 枚だけになっていない");
            bool forge = level == KishiLevels.Normal && config.kishiNormalForge;
            Equal(forge ? string.Join("・", config.KishiForgePicks) : "", string.Join("・", f.forgePicks), $"{name}の錬成駒（設定に、使えない駒や同じ駒が入っていないか）");
        }
    }
}

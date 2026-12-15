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

        True(config.DefaultOpponent != null, "クイックスタートの相手（defaultOpponent）がない");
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
    }
}

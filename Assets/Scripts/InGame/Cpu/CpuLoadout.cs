using System.Collections.Generic;
using UnityEngine;

// CPU の魔法スキルの編成（Prototype の CpuController.chooseLoadout）：おすすめ編成と同じ形（SkillRanks.Suggested：通常 5・必殺 2・超常 1）で、候補からランダムに選ぶ。
// デバッグ用の魔法（SkillDefinition.debugOnly。魔力の火花）は候補に入れない（人の編成画面と同じ）
// 候補は、人と同じく RaidRules.IsMagicUsable の魔法だけ（通常対局も討伐任務と同じ魔法を使う）
// 編成画面（DeckSelectController）が CPU の分をこれで決める（人の分の枠だけを画面に出す）
public static class CpuLoadout
{
    // 魔法の枠（ランクの順）。候補が足りない分は、うしろの枠が null になる
    public static SkillDefinition[] Choose(IEnumerable<SkillDefinition> all, uint seed)
    {
        GameRng rng = new GameRng(seed);
        List<SkillDefinition> slots = new List<SkillDefinition>();
        foreach (SkillRank rank in SkillRanks.All)
        {
            List<SkillDefinition> candidates = new List<SkillDefinition>();
            if (all != null)
            {
                foreach (SkillDefinition s in all)
                {
                    if (s != null && s.Selectable && s.rank == rank && RaidRules.IsMagicUsable(s.Id) && !candidates.Contains(s)) candidates.Add(s);
                }
            }
            List<SkillDefinition> picked = rng.Shuffle(candidates);
            for (int i = 0; i < SkillRanks.Suggested(rank) && i < picked.Count; i++) slots.Add(picked[i]);
        }
        while (slots.Count < SkillRanks.SlotCount) slots.Add(null);
        return slots.ToArray();
    }

    // CPU の錬成駒（通常対局）。魔法と同じ形（軽い駒 5・重い駒 2・切り札 1）でランダムに選ぶ
    public static List<PieceType> ChooseForge(uint seed)
    {
        GameRng rng = new GameRng(seed);
        List<PieceType> picks = new List<PieceType>();
        foreach (SkillRank rank in SkillRanks.All)
        {
            List<PieceType> candidates = new List<PieceType>();
            foreach (PieceType t in RaidRules.ForgePickTypes) if (RaidRules.ForgeRankOf(t) == rank) candidates.Add(t);
            List<PieceType> picked = rng.Shuffle(candidates);
            for (int i = 0; i < SkillRanks.Suggested(rank) && i < picked.Count; i++) picks.Add(picked[i]);
        }
        return picks;
    }

    public static string Describe(SkillDefinition[] slots)
    {
        List<string> names = new List<string>();
        foreach (SkillDefinition s in slots)
        {
            if (s != null) names.Add(s.skillName);
        }
        return string.Join("・", names);
    }
}

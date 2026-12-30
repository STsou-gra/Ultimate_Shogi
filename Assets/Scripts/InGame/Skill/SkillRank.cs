using UnityEngine;

// 魔法スキルのランク（Prototype の src/defs/magic/tiers.js の MAGIC_TIERS）
//  通常（normal）/ 必殺（ultimate）/ 超常（transcendent）
// 対局前の編成で、どのランクからでも合わせて SlotCount 個まで選ぶ（超常は 1 つまで。1 対局に 1 回しか使えないため）。ランクごとの枠はない。
// 強い魔法はエナジーのコストで釣り合うので、ランクは色分けと並び順（enum の順）・おすすめ編成の形（Suggested）に使う
public enum SkillRank { Normal, Ultimate, Transcendent }

public static class SkillRanks
{
    public static readonly SkillRank[] All = { SkillRank.Normal, SkillRank.Ultimate, SkillRank.Transcendent };

    // 編成の枠の数（対局中のリングの 8 方向と同じ）
    public const int SlotCount = 8;

    // そのランクから選べる数
    public static int Max(SkillRank rank) => rank == SkillRank.Transcendent ? 1 : SlotCount;

    // おすすめ編成・CPU の編成の形：通常 5・必殺 2・超常 1（合わせて SlotCount）
    public static int Suggested(SkillRank rank) => rank == SkillRank.Normal ? 5 : rank == SkillRank.Ultimate ? 2 : 1;

    public static string Label(SkillRank rank)
    {
        switch (rank)
        {
            case SkillRank.Ultimate: return "必殺魔法";
            case SkillRank.Transcendent: return "超常魔法";
            default: return "通常魔法";
        }
    }

    // 枠の色（Prototype の MAGIC_TIERS の css）
    public static Color ColorOf(SkillRank rank)
    {
        switch (rank)
        {
            case SkillRank.Ultimate: return Hex(0xffd54a);
            case SkillRank.Transcendent: return Hex(0xea80fc);
            default: return Hex(0xb3e5fc);
        }
    }

    static Color Hex(int rgb)
    {
        return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}

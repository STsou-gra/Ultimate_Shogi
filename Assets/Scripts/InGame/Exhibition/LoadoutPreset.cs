using System.Collections.Generic;
using UnityEngine;

// おすすめの魔法スキル編成（展示のクイックスタート・編成画面の「おすすめ編成」ボタン・CPU の編成に使う）。
// アセットを足すだけで、編成画面のおすすめに並び、対戦相手（CpuOpponentDef）の編成にも指定できる（ExhibitionConfig.presets に入れる）。
//  ・skills：ランクごとに SkillRanks.Pick 個（通常 3・必殺 1・超常 1）。並び順は問わない（デッキの枠にはランクの順に入れる）
//  ・選べない魔法（デバッグ用）・足りないランクがあれば、編成画面ではそのランクだけ人が選ぶ（IsComplete が false）
// ScriptableObject はクラス名とファイル名が同じでないとアセットからスクリプトを引けないので、このファイルに分けている
[CreateAssetMenu(menuName = "UltimateShogi/Exhibition/Loadout Preset")]
public class LoadoutPreset : ScriptableObject
{
    [Tooltip("ボタン・案内に出す名前（例：はじめて向け）")]
    public string displayName;

    [Tooltip("ひとこと（どう戦う編成か）")]
    [TextArea] public string tagline;

    [Tooltip("ボタンの色")]
    public Color color = new Color(0xff / 255f, 0xd4 / 255f, 0x00 / 255f);

    [Tooltip("魔法（通常 3・必殺 1・超常 1。並び順は問わない）")]
    public List<SkillDefinition> skills = new List<SkillDefinition>();

    // 棋譜・MatchSetup で指す名前（アセット名）
    public string Id => name;

    public string Label => string.IsNullOrEmpty(displayName) ? name : displayName;

    // ランク rank の魔法の Id（選べるものだけ。並びは skills の順）
    public List<string> IdsOf(SkillRank rank)
    {
        List<string> ids = new List<string>();
        foreach (SkillDefinition s in skills)
        {
            if (s != null && s.Selectable && s.rank == rank && !ids.Contains(s.Id)) ids.Add(s.Id);
        }
        return ids;
    }

    // デッキの枠の順（0〜2 = 通常、3 = 必殺、4 = 超常）に並べる。足りない枠は null
    public SkillDefinition[] ToSlots()
    {
        SkillDefinition[] slots = new SkillDefinition[SkillRanks.SlotCount];
        foreach (SkillRank rank in SkillRanks.All)
        {
            int first = SkillRanks.FirstSlot(rank);
            int n = 0;
            foreach (SkillDefinition s in skills)
            {
                if (s == null || !s.Selectable || s.rank != rank) continue;
                if (n >= SkillRanks.Pick(rank)) break;
                if (System.Array.IndexOf(slots, s) >= 0) continue;
                slots[first + n] = s;
                n++;
            }
        }
        return slots;
    }

    public SkillDeck CreateDeck()
    {
        SkillDeck deck = CreateInstance<SkillDeck>();
        deck.skills = new List<SkillDefinition>(ToSlots());
        return deck;
    }

    // 全部の枠が埋まるか（problem：足りないランク）
    public bool IsComplete(out string problem)
    {
        List<string> missing = new List<string>();
        foreach (SkillRank rank in SkillRanks.All)
        {
            int have = IdsOf(rank).Count;
            if (have < SkillRanks.Pick(rank)) missing.Add($"{SkillRanks.Label(rank)} {have}/{SkillRanks.Pick(rank)}");
        }
        problem = missing.Count > 0 ? string.Join("・", missing) : null;
        return missing.Count == 0;
    }

    // 「盾・剣・2回行動 / ファランクス / 停止世界」
    public string Describe()
    {
        List<string> names = new List<string>();
        foreach (SkillDefinition s in ToSlots()) if (s != null) names.Add(s.skillName);
        return string.Join("・", names);
    }
}

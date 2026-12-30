using System.Collections.Generic;
using UnityEngine;

// おすすめの魔法スキル編成（展示のクイックスタート・編成画面の「おすすめ編成」ボタン・CPU の編成に使う）。
// アセットを足すだけで、編成画面のおすすめに並び、対戦相手（CpuOpponentDef）の編成にも指定できる（ExhibitionConfig.presets に入れる）。
//  ・skills：SkillRanks.SlotCount 個まで（超常魔法は 1 つまで）。並び順は問わない（デッキの枠にはランクの順に入れる）
//  ・選べない魔法（デバッグ用）・決まりを超えた分は入れない（IsComplete が false）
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

    [Tooltip("魔法（8 つまで。超常は 1 つまで。おすすめの形は 通常 5・必殺 2・超常 1。並び順は問わない）")]
    public List<SkillDefinition> skills = new List<SkillDefinition>();

    // 棋譜・MatchSetup で指す名前（アセット名）
    public string Id => name;

    public string Label => string.IsNullOrEmpty(displayName) ? name : displayName;

    // デッキの枠に、ランクの順（同じランクは skills の順）に前から並べる。余った枠は null
    public SkillDefinition[] ToSlots()
    {
        List<SkillDefinition> list = new List<SkillDefinition>();
        foreach (SkillRank rank in SkillRanks.All)
        {
            int n = 0;
            foreach (SkillDefinition s in skills)
            {
                if (s == null || !s.Selectable || s.rank != rank || list.Contains(s)) continue;
                if (n >= SkillRanks.Max(rank) || list.Count >= SkillRanks.SlotCount) break;
                list.Add(s);
                n++;
            }
        }
        while (list.Count < SkillRanks.SlotCount) list.Add(null);
        return list.ToArray();
    }

    // 書いてある魔法が、全部そのままデッキに入るか（problem：入らない理由）
    public bool IsComplete(out string problem)
    {
        SkillDefinition[] slots = ToSlots();
        problem = System.Array.TrueForAll(slots, s => s == null) ? "魔法が入っていない" : null;
        foreach (SkillDefinition s in skills)
        {
            if (s == null || System.Array.IndexOf(slots, s) < 0) problem = $"{(s != null ? s.skillName : "空の欄")}が入らない";
        }
        return problem == null;
    }

    // 「盾・剣・2回行動 / ファランクス / 停止世界」
    public string Describe()
    {
        List<string> names = new List<string>();
        foreach (SkillDefinition s in ToSlots()) if (s != null) names.Add(s.skillName);
        return string.Join("・", names);
    }
}

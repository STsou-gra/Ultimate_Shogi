using System.Collections.Generic;
using UnityEngine;

// 1 人分の編成（Prototype の loadout）：魔法スキルと、通常対局の錬成駒。
// 魔法は SkillRanks.SlotCount 個まで（超常魔法は 1 つまで）。空き枠は null
[CreateAssetMenu(menuName = "UltimateShogi/Skill Deck")]
public class SkillDeck : ScriptableObject
{
    public List<SkillDefinition> skills = new List<SkillDefinition>(SkillRanks.SlotCount);

    // 通常対局の錬成駒（RaidRules.ForgePickMax 種まで）。hasForgePicks が false なら選んでいない＝全部の種類を錬成できる（版 21 までの棋譜・チュートリアル）。
    // 討伐任務の錬成駒は、駒の編成（RaidFormation.forgePicks）にある
    public bool hasForgePicks;
    public List<PieceType> forgePicks = new List<PieceType>();

    public void SetForge(IEnumerable<PieceType> picks)
    {
        hasForgePicks = picks != null;
        forgePicks = picks != null ? new List<PieceType>(picks) : new List<PieceType>();
    }

    public bool CanForge(PieceType type) => !hasForgePicks || forgePicks.Contains(type);
}

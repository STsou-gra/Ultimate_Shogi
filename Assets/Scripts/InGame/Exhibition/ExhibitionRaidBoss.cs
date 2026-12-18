using System.Collections.Generic;
using UnityEngine;

// 展示の「討伐任務だけ」で並べるボス 1 体と、そのボスで使うおすすめの編成（ExhibitionConfig.raidBosses の 1 行）。
//  ・駒の初期配置はいつもおまかせ配置（RaidRules.AutoFormation。コストの上限 50 なら本将棋の初期配置）
//  ・loadout：魔法（通常 3・必殺 1・超常 1）。討伐任務で使える魔法（RaidRules.IsMagicUsable）だけ。揃っていなければランダム
//  ・forgePicks：錬成駒（ボスの ForgeSlots 種まで。初期配置にある駒の種類は選んでも外す）
// ExhibitionSetup.StartRaid が、これでボス選択の画面から対局へ直行する
[System.Serializable]
public class ExhibitionRaidBoss
{
    [Tooltip("ボスの Id（BossDefs：akaoni・daishogun・kishi・yousai）")]
    public string bossId;

    [Tooltip("魔法（通常 3・必殺 1・超常 1。討伐任務で使える魔法だけ。揃っていなければランダム）")]
    public LoadoutPreset loadout;

    [Tooltip("錬成駒（ボスの錬成駒の数まで。初期配置はおまかせ配置なので、火薬・狙撃手・鳥・巨人から選ぶ）")]
    public List<PieceType> forgePicks = new List<PieceType>();

    public BossDef Def => BossDefs.ById(bossId);
}

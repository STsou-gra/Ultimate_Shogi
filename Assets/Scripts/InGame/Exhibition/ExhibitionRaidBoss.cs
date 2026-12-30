using System.Collections.Generic;
using UnityEngine;

// 展示の「討伐任務だけ」で並べるボス 1 体と、そのボスで使うおすすめの編成（ExhibitionConfig.raidBosses の 1 行）。
//  ・駒の初期配置はいつもおまかせ配置（RaidRules.AutoFormation。コストの上限 50 なら本将棋の初期配置）
//  ・loadout：魔法（通常 3・必殺 1・超常 1）。討伐任務で使える魔法（RaidRules.IsMagicUsable）だけ。揃っていなければランダム
//  ・hardLoadout：難易度 HARD だけ別の魔法にするとき（天空要塞は、空を渡る翼と、空の敵を射る弓矢）。空なら loadout と同じ
//  ・forgePicks：錬成駒（RaidRules.ForgePickMax 種まで。足りなければ初期配置の駒の種類で埋める）
// ExhibitionSetup.StartRaid が、これでボス選択の画面から対局へ直行する
[System.Serializable]
public class ExhibitionRaidBoss
{
    [Tooltip("ボスの Id（BossDefs：akaoni・daishogun・kishi・yousai）")]
    public string bossId;

    [Tooltip("魔法（通常 3・必殺 1・超常 1。討伐任務で使える魔法だけ。揃っていなければランダム）")]
    public LoadoutPreset loadout;

    [Tooltip("難易度 HARD のときの魔法（空なら上と同じ。天空要塞には「翼」か「ワープ」が要る）")]
    public LoadoutPreset hardLoadout;

    [Tooltip("錬成駒（ボスの錬成駒の数まで。初期配置はおまかせ配置なので、火薬・狙撃手・鳥・巨人から選ぶ）")]
    public List<PieceType> forgePicks = new List<PieceType>();

    public BossDef Def => BossDefs.ById(bossId);

    // 難易度を選んだあとの定義 def で使う魔法
    public LoadoutPreset LoadoutOf(BossDef def) => hardLoadout != null && def != null && def.Level == KishiLevels.Hard ? hardLoadout : loadout;
}

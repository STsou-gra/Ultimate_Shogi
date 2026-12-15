using UnityEngine;

// CPU の対戦相手の定義（展示のクイックスタートの相手。あとから「新ボス」のような専用の編成・強さの CPU を足すときもアセットを足すだけ）。
// ExhibitionConfig.opponents に入れると使える（defaultOpponent がクイックスタートの相手）。
//  ・level：探索の強さ（CpuLevels。Lv0 ランダム・Lv1 ふつう・Lv2 つよい）
//  ・thinkTimeLimitMs・minThinkSeconds：考える時間（0 以下なら CpuPlayer の既定）
//  ・loadout：CPU の魔法スキル編成（null なら CpuLoadout がランダムに選ぶ。今までの CPU と同じ）
//  ・humanSide・rulesetId：人が指す側・戦闘型（rulesetId が空・不明なら本将棋型）
// CPU の考え方（CpuSearch・CpuEvaluate）は変えない。ここで変えられるのは、探索に渡す設定と編成だけ
[CreateAssetMenu(menuName = "UltimateShogi/Exhibition/CPU Opponent")]
public class CpuOpponentDef : ScriptableObject
{
    [Tooltip("画面に出す名前（例：CPU・ふつう）")]
    public string displayName;

    [Tooltip("ひとこと")]
    [TextArea] public string description;

    [Tooltip("強さ（CpuLevels：0 ランダム・1 ふつう・2 つよい）")]
    [Range(CpuLevels.Min, CpuLevels.Max)] public int level = 1;

    [Tooltip("考える時間の上限（ミリ秒）。0 以下なら既定（1500）")]
    public double thinkTimeLimitMs = 0;

    [Tooltip("1 手に最低限かける秒数。負なら既定（0.6）")]
    public float minThinkSeconds = -1f;

    [Tooltip("CPU の魔法スキル編成（空ならランダム）")]
    public LoadoutPreset loadout;

    [Tooltip("人が指す側（Player1 = 先手）")]
    public PlayerType humanSide = PlayerType.Player1;

    [Tooltip("戦闘型の Id（honshogi = 本将棋型 / kassen = 合戦将棋型）。空なら本将棋型")]
    public string rulesetId = "honshogi";

    public string Id => name;

    public string Label => string.IsNullOrEmpty(displayName) ? $"CPU（{CpuLevels.Label(level)}）" : displayName;

    public BattleRuleset Ruleset => BattleRulesets.ById(rulesetId) ?? BattleRulesets.Honshogi;

    // CpuPlayer に考える時間の設定を入れる（既定のままの項目は触らない）
    public void ApplyTo(CpuPlayer cpu)
    {
        if (cpu == null) return;
        if (thinkTimeLimitMs > 0) cpu.TimeLimitMs = thinkTimeLimitMs;
        if (minThinkSeconds >= 0f) cpu.MinThinkSeconds = minThinkSeconds;
    }
}

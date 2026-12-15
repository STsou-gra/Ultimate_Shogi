using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// 展示（試遊）用の対局の始め方。データは ExhibitionConfig（おすすめ編成・CPU の対戦相手）から読み、ここには書かない。
//  ・StartQuickMatch：おすすめ編成（defaultPreset）で、既定の相手（defaultOpponent）とすぐ対局する（タイトル画面の「▶ すぐに遊ぶ」）
//  ・CpuSlots：CPU の魔法スキル編成（相手の定義に編成があればそれ、なければ今までどおりランダム）
public static class ExhibitionSetup
{
    // CPU の魔法（枠の順）。相手の定義（MatchSetup.CpuOpponent）の編成が揃っていればそれ、なければ CpuLoadout がランダムに選ぶ
    public static SkillDefinition[] CpuSlots(IEnumerable<SkillDefinition> all)
    {
        CpuOpponentDef opponent = MatchSetup.CpuOpponent;
        if (opponent != null && opponent.loadout != null)
        {
            string problem;
            if (opponent.loadout.IsComplete(out problem)) return opponent.loadout.ToSlots();
            Debug.LogWarning($"対戦相手「{opponent.Label}」の編成「{opponent.loadout.Label}」が揃っていない（{problem}）ので、CPU の魔法はランダムに選びます。");
        }
        return CpuLoadout.Choose(all, GameRng.NewSeed());
    }

    // おすすめ編成で CPU とすぐ対局する（編成の画面を通らない）。始められなければ理由（始めたら null）
    public static string StartQuickMatch()
    {
        ExhibitionConfig config = ExhibitionConfig.Current;
        CpuOpponentDef opponent = config.DefaultOpponent;
        LoadoutPreset preset = config.DefaultPreset;

        MatchSetup.SetVsCpuOpponent(opponent);
        MatchSetup.Seed = null;
        TitleView.LastMode = "versus";

        SkillDatabase database = SkillDatabase.LoadDefault();
        IEnumerable<SkillDefinition> all = database != null ? database.allSkills : null;

        // 人の編成：おすすめ編成（揃っていなければランダム。展示の進行は止めない）
        SkillDefinition[] human;
        string problem = null;
        if (preset != null && preset.IsComplete(out problem)) human = preset.ToSlots();
        else
        {
            Debug.LogWarning(preset == null
                ? "おすすめ編成（ExhibitionConfig.defaultPreset）がないので、人の魔法はランダムに選びます。"
                : $"おすすめ編成「{preset.Label}」が揃っていない（{problem}）ので、人の魔法はランダムに選びます。");
            human = CpuLoadout.Choose(all, GameRng.NewSeed());
        }
        SkillDefinition[] cpu = CpuSlots(all);

        PlayerType humanSide = MatchSetup.HumanSide;
        DeckTransferManager.Player1SelectedDeck = DeckOf(humanSide == PlayerType.Player1 ? human : cpu);
        DeckTransferManager.Player2SelectedDeck = DeckOf(humanSide == PlayerType.Player1 ? cpu : human);
        Debug.Log($"クイックスタート：{(opponent != null ? opponent.Label : "CPU")}（{MatchSetup.Ruleset.Name}）・あなたの編成 {CpuLoadout.Describe(human)}・CPU の編成 {CpuLoadout.Describe(cpu)}");

        GameResult.Winner = null;
        GameResult.IsDraw = false;
        GameResult.Raid = null;
        SceneManager.LoadScene(SceneNames.Match);
        return null;
    }

    static SkillDeck DeckOf(SkillDefinition[] slots)
    {
        SkillDeck deck = ScriptableObject.CreateInstance<SkillDeck>();
        deck.skills = new List<SkillDefinition>(slots);
        return deck;
    }
}

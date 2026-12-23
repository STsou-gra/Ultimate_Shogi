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

    // ------------------------------------------------------------
    //  討伐任務だけ（ExhibitionConfig.raidOnly）
    // ------------------------------------------------------------

    // ボス選択の画面でボスを選んだら、駒の配置・錬成駒・魔法を自動で決めてすぐ対局する（駒の編成・魔法の編成・最終確認の画面を通らない）。
    // 設定に足りないところがあっても、展示の進行は止めない（錬成駒なし・魔法はランダムにして始める）
    // chosen：難易度を選んだあとの定義（飛竜。null なら entry のボスのまま。棋士の難易度は MatchSetup.KishiLevel）
    public static void StartRaid(ExhibitionRaidBoss entry, BossDef chosen = null)
    {
        BossDef def = chosen ?? (entry != null ? entry.Def : null);
        if (def == null)
        {
            Debug.LogWarning($"討伐任務のボス「{(entry != null ? entry.bossId : "")}」が見つかりません。");
            return;
        }

        RaidFormation formation = RaidFormationOf(entry, def);
        MatchSetup.SetBossRaid(def.Id, formation);
        MatchSetup.RaidReturnToReview = false;
        MatchSetup.RaidEdit = RaidEditTarget.None;
        MatchSetup.Seed = null;
        TitleView.LastMode = "raid";
        if (def.IsShogiBoss) KishiTutorialView.ShowIntroNext = true; // 棋士戦：対局の始めに魔法スキルの説明を出す

        SkillDefinition[] magic = RaidMagicOf(entry, def);
        DeckTransferManager.Player1SelectedDeck = DeckOf(magic);
        DeckTransferManager.Player2SelectedDeck = DeckOf(new SkillDefinition[SkillRanks.SlotCount]); // 後手の席はボス（魔法を持たない）
        Debug.Log($"討伐任務（展示）：{def.NameWithLevel(MatchSetup.LevelOf(def))}・初期配置 {MatchSetup.Formation.pieces.Count} 枚（コスト {RaidRules.FormationCost(MatchSetup.Formation.pieces)} / {def.CostLimit}）・" +
                  $"錬成駒 {string.Join("・", MatchSetup.Formation.forgePicks.ConvertAll(PieceNames.Full))}・魔法 {CpuLoadout.Describe(magic)}");

        GameResult.Winner = null;
        GameResult.IsDraw = false;
        GameResult.Raid = null;
        SceneManager.LoadScene(SceneNames.Match);
    }

    // 駒の編成：おまかせ配置 ＋ 設定の錬成駒（初期配置にある種類・選べない種類・数の上限を超えた分は外す）
    public static RaidFormation RaidFormationOf(ExhibitionRaidBoss entry, BossDef def)
    {
        if (def.IsShogiBoss) return MatchSetup.KishiFormation(MatchSetup.KishiLevel); // 棋士戦：王将 1 枚（NORMAL は設定で錬成駒も）
        RaidFormation f = new RaidFormation { pieces = RaidRules.AutoFormation(def) };
        if (entry.forgePicks != null)
        {
            foreach (PieceType t in RaidRules.PrunedForgePicks(f.pieces, entry.forgePicks, def))
            {
                if (f.forgePicks.Count >= def.ForgeSlots) break;
                if (f.forgePicks.Contains(t)) continue;
                f.forgePicks.Add(t);
                if (!RaidRules.IsValid(f, def)) f.forgePicks.Remove(t); // 要塞のいつも錬成できる駒など
            }
        }
        List<string> errors = RaidRules.Validate(f, def, out _);
        if (errors.Count > 0)
        {
            Debug.LogWarning($"討伐任務（展示）の {def.Name} の編成に問題があるので、錬成駒なしで始めます：{string.Join("／", errors)}");
            f.forgePicks.Clear();
        }
        return f;
    }

    // 魔法：設定の編成（討伐任務で使える魔法で揃っていれば）。揃っていなければ、討伐任務で使える魔法からランダム
    public static SkillDefinition[] RaidMagicOf(ExhibitionRaidBoss entry, BossDef def)
    {
        LoadoutPreset preset = entry.loadout;
        string problem = null;
        if (preset != null && preset.IsComplete(out problem))
        {
            SkillDefinition[] slots = preset.ToSlots();
            SkillDefinition blocked = System.Array.Find(slots, s => s != null && !RaidRules.IsMagicUsable(s.Id));
            if (blocked == null) return slots;
            problem = $"「{blocked.skillName}」は{RaidRules.MagicBlockedText}";
        }
        Debug.LogWarning(preset == null
            ? $"討伐任務（展示）の {def.Name} に魔法の編成がないので、魔法はランダムに選びます。"
            : $"討伐任務（展示）の {def.Name} の魔法の編成「{preset.Label}」が使えない（{problem}）ので、魔法はランダムに選びます。");
        SkillDatabase database = SkillDatabase.LoadDefault();
        List<SkillDefinition> usable = new List<SkillDefinition>();
        if (database != null)
        {
            foreach (SkillDefinition s in database.allSkills)
            {
                if (s != null && s.Selectable && RaidRules.IsMagicUsable(s.Id)) usable.Add(s);
            }
        }
        return CpuLoadout.Choose(usable, GameRng.NewSeed());
    }

    static SkillDeck DeckOf(SkillDefinition[] slots)
    {
        SkillDeck deck = ScriptableObject.CreateInstance<SkillDeck>();
        deck.skills = new List<SkillDefinition>(slots);
        return deck;
    }
}

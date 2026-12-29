using System.Collections.Generic;
using UnityEngine;

// 展示（試遊）用の対局の始め方。データは ExhibitionConfig（おすすめ編成・CPU の対戦相手）から読み、ここには書かない。
//  ・StartQuickRaid：討伐任務のはじめのボス（raidBosses の 1 行目）と、おまかせの編成ですぐ対局する（タイトル画面の「▶ すぐに遊ぶ」）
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

    // 「すぐに遊ぶ」の相手：討伐任務のはじめのボス（いなければ null）
    public static ExhibitionRaidBoss QuickBoss
    {
        get
        {
            List<ExhibitionRaidBoss> bosses = ExhibitionConfig.Current.RaidBosses;
            return bosses.Count > 0 ? bosses[0] : null;
        }
    }

    // メインの討伐任務をすぐ始める（ボス選択・編成の画面を通らない）
    public static void StartQuickRaid()
    {
        MatchSetup.LastBossId = QuickBoss.bossId;
        StartRaid(QuickBoss);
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
        SceneTransition.Load(SceneNames.Match);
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
        LoadoutPreset preset = entry.LoadoutOf(def);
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
        return CpuLoadout.Choose(database != null ? database.allSkills : null, GameRng.NewSeed());
    }

    // おすすめ編成（既定）の編成。揃っていなければ null
    public static SkillDeck DefaultDeck()
    {
        LoadoutPreset preset = ExhibitionConfig.Current.DefaultPreset;
        return preset != null && preset.IsComplete(out _) ? DeckOf(preset.ToSlots()) : null;
    }

    static SkillDeck DeckOf(SkillDefinition[] slots)
    {
        SkillDeck deck = ScriptableObject.CreateInstance<SkillDeck>();
        deck.skills = new List<SkillDefinition>(slots);
        return deck;
    }
}

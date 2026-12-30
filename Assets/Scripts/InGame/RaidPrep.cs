using System.Collections.Generic;
using System.Linq;

// 討伐任務の出撃準備（RaidReviewView）の中身を決める：ボスを選んだら、編成がすべて入った状態にする。
//  ・はじめてのボスは「おすすめの編成」：初期配置はおまかせ配置、錬成駒と魔法は ExhibitionConfig の raidBosses（ボスごとの設定）
//  ・この起動の間に編成したことのあるボスは、前回の編成（MatchSetup.LastFormation・LastMagic）
//  ・「おすすめに戻す」（Reset）でいつでもおすすめに戻せる
// どの画面で直せるか（EditTargets）・魔法がそのボスで足りているか（MagicProblem）も、ここで決める
public static class RaidPrep
{
    // ボス def の出撃準備を始める：MatchSetup（ボス・編成）と DeckTransferManager（魔法）に入れる
    public static void Begin(BossDef def)
    {
        RaidFormation last = MatchSetup.LastFormation(def.Id);
        SkillDefinition[] magic = MatchSetup.LastMagic(def.Id);
        MatchSetup.RaidEdit = RaidEditTarget.None;
        MatchSetup.SetBossRaid(def.Id, last != null && IsUsable(last, def) ? last : RecommendedFormation(def));
        SetMagic(def, MagicProblem(def, magic) == null ? magic : RecommendedMagic(def));
    }

    // 編成の画面を直接開いたとき（エディターでシーンを再生したときなど）も、ボスと編成が入った状態にする。入れたボスを返す
    public static BossDef Ensure()
    {
        BossDef def = MatchSetup.IsBossRaid ? MatchSetup.Boss : null;
        if (def != null && MatchSetup.Formation != null && MagicProblem(def, CurrentMagic) == null) return def;
        def = def ?? BossDefs.ById(MatchSetup.LastBossId);
        if (def == null || !def.Implemented) def = BossDefs.All.FirstOrDefault(b => b != null && b.Implemented);
        if (def != null) Begin(def);
        return def;
    }

    public static void Reset(BossDef def)
    {
        MatchSetup.SetBossRaid(def.Id, RecommendedFormation(def));
        SetMagic(def, RecommendedMagic(def));
    }

    // 魔法（枠の順）を対局へ渡すところに入れて、このボスの前回の魔法として覚える
    public static void SetMagic(BossDef def, SkillDefinition[] slots)
    {
        DeckTransferManager.Player1SelectedDeck = ExhibitionSetup.DeckOf(slots);
        DeckTransferManager.Player2SelectedDeck = ExhibitionSetup.DeckOf(new SkillDefinition[SkillRanks.SlotCount]); // 後手の席はボス（魔法を持たない）
        MatchSetup.RememberMagic(def.Id, slots);
    }

    // 今の魔法（枠の順。入っていなければ null）
    public static SkillDefinition[] CurrentMagic
    {
        get
        {
            SkillDeck deck = DeckTransferManager.Player1SelectedDeck;
            return deck != null && deck.skills != null ? deck.skills.ToArray() : null;
        }
    }

    // 棋士戦の編成は難易度で決まる（MatchSetup.SetBossRaid が入れる）ので、検査しない
    static bool IsUsable(RaidFormation f, BossDef def) => def.IsShogiBoss || RaidRules.IsValid(def.NoPlacement ? RaidRules.KingStartFormation(f, def) : f, def);

    // ------------------------------------------------------------
    //  おすすめの編成
    // ------------------------------------------------------------

    static ExhibitionRaidBoss EntryOf(BossDef def) => ExhibitionConfig.Current.RaidBoss(def.GroupId) ?? new ExhibitionRaidBoss { bossId = def.GroupId };

    public static RaidFormation RecommendedFormation(BossDef def) => ExhibitionSetup.RaidFormationOf(EntryOf(def), def);

    // ボスの設定の魔法 → 設定がない・足りないときは既定のおすすめ編成 → それも使えなければ、使える魔法からランダム
    public static SkillDefinition[] RecommendedMagic(BossDef def)
    {
        ExhibitionRaidBoss entry = EntryOf(def);
        foreach (LoadoutPreset preset in new[] { entry.LoadoutOf(def), ExhibitionConfig.Current.DefaultPreset })
        {
            if (preset != null && MagicProblem(def, preset.ToSlots()) == null) return preset.ToSlots();
        }
        return ExhibitionSetup.RaidMagicOf(entry, def);
    }

    // 初期配置がおまかせ配置のとおりか
    public static bool IsAutoPlacement(BossDef def, List<RaidPlacement> pieces) => Same(RaidRules.AutoFormation(def).Select(KeyOf), pieces.Select(KeyOf));

    // 編成がおすすめのとおりか（駒の並び・錬成駒・魔法。選んだ順は問わない）
    public static bool IsRecommended(BossDef def, RaidFormation setup, SkillDefinition[] magic)
    {
        if (setup == null || magic == null) return false;
        RaidFormation f = RecommendedFormation(def);
        return Same(f.pieces.Select(KeyOf), setup.pieces.Select(KeyOf))
            && Same(f.forgePicks.Select(t => t.ToString()), setup.forgePicks.Select(t => t.ToString()))
            && Same(RecommendedMagic(def).Select(IdOf), magic.Select(IdOf));
    }

    static string KeyOf(RaidPlacement p) => $"{p.type}@{p.x},{p.y}";
    static string IdOf(SkillDefinition s) => s != null ? s.Id : "";
    static bool Same(IEnumerable<string> a, IEnumerable<string> b) => a.OrderBy(s => s).SequenceEqual(b.OrderBy(s => s));

    // ------------------------------------------------------------
    //  ボスごとの決まり
    // ------------------------------------------------------------

    // このボスで直せるもの（手順のタブ・「変更」のボタン）。棋士戦は魔法だけ、要塞・飛竜は初期配置を選べない
    public static List<RaidEditTarget> EditTargets(BossDef def)
    {
        List<RaidEditTarget> list = new List<RaidEditTarget>();
        if (!def.IsShogiBoss && !def.NoPlacement) list.Add(RaidEditTarget.Placement);
        if (!def.IsShogiBoss) list.Add(RaidEditTarget.Forge);
        list.Add(RaidEditTarget.Magic);
        return list;
    }

    public static string Label(RaidEditTarget t) => t == RaidEditTarget.Placement ? "初期配置" : t == RaidEditTarget.Forge ? "錬成駒" : t == RaidEditTarget.Magic ? "魔法スキル" : "出撃準備";

    // 必ず入れる通常魔法（要塞：第 4 階層を抜けるのに使う剣・ワープ。月面要塞・天空要塞は階層の中身が違うので自由）
    public static string[] RequiredMagic(BossDef def) => def != null && def.IsFortress && !def.IsMoon ? FortressRules.Floor4Magic : new string[0];

    // どれか 1 つは入れる魔法（天空要塞：第 1 階層の空を渡る翼・ワープ）
    public static string[] AnyOfMagic(BossDef def) => def != null && def.IsSkyFort ? SkyRules.CrossMagic : new string[0];

    // 魔法の枠 slots で、このボスに出撃できない理由（出撃できるなら null）
    public static string MagicProblem(BossDef def, SkillDefinition[] slots)
    {
        if (slots == null || System.Array.TrueForAll(slots, s => s == null)) return "魔法を 1 つ以上選ぶ";
        if (slots.Length > SkillRanks.SlotCount) return $"魔法は {SkillRanks.SlotCount} つまでです";
        int once = 0;
        foreach (SkillDefinition s in slots)
        {
            if (s == null) continue; // 空き枠があってもよい
            if (!s.Selectable || !RaidRules.IsMagicUsable(s.Id)) return $"「{s.skillName}」は使えません";
            if (s.rank == SkillRank.Transcendent && ++once > SkillRanks.Max(s.rank)) return $"{SkillRanks.Label(s.rank)}は 1 つまでです";
        }
        foreach (string id in RequiredMagic(def)) if (!System.Array.Exists(slots, s => s != null && s.Id == id)) return "必要な魔法が入っていません";
        string[] any = AnyOfMagic(def);
        if (any.Length > 0 && !System.Array.Exists(slots, s => s != null && System.Array.IndexOf(any, s.Id) >= 0)) return "「翼」か「ワープ」が必要です";
        return null;
    }
}

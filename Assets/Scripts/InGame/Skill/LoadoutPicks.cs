using System.Collections.Generic;

// 魔法スキルの編成画面の選び方（Prototype の src/scenes/LoadoutScene.js の sections と toggle）。画面（DeckSelectController）から切り離した決まりだけ。
// ランク 1 つ分の「候補の一覧」と「選んでいる魔法」を持ち、カードを押したときの選ぶ／外すを決める：
//  ・候補が選ぶ数以下（Locked）なら、全部を選んだ状態で固定（押しても変わらない）
//  ・選んでいる魔法を押すと外す
//  ・1 つ選ぶランク（必殺・超常）は、ほかの魔法を押すと選び直し
//  ・2 つ以上選ぶランク（通常）は、選ぶ数に足りなければ足す。足りていれば選べない（画面はカードを揺らす）
// 魔法は SkillDefinition.Id（文字列）で持つ（Unity の外の単体テストでも動かせるように）
public enum LoadoutToggle
{
    Picked,    // 選んだ
    Unpicked,  // 外した
    Replaced,  // 1 つ選ぶランクで選び直した
    Full,      // もう選べない（選ぶ数に達している）
    Locked,    // 自動で選ばれていて変えられない
    Unknown,   // 候補にない魔法
}

public class LoadoutSection
{
    public readonly int Pick;                 // このランクで選ぶ数（SkillRanks.Pick）
    public readonly List<string> Ids;         // 候補（画面に並ぶ順）
    readonly List<string> picks;              // 選んでいる魔法（押した順）

    // prev：前の対局でこのランクに選んでいた魔法（候補にないものは捨て、選ぶ数まで）
    public LoadoutSection(int pick, IEnumerable<string> ids, IEnumerable<string> prev = null)
    {
        Pick = pick;
        Ids = new List<string>();
        foreach (string id in ids) if (id != null && !Ids.Contains(id)) Ids.Add(id);
        picks = new List<string>();
        if (Locked)
        {
            picks.AddRange(Ids);
            return;
        }
        if (prev == null) return;
        foreach (string id in prev)
        {
            if (picks.Count >= Pick) break;
            if (Ids.Contains(id) && !picks.Contains(id)) picks.Add(id);
        }
    }

    public bool Locked => Ids.Count <= Pick;
    public int Need => Ids.Count < Pick ? Ids.Count : Pick;
    public int Count => picks.Count;
    public bool Done => picks.Count == Need;
    public bool IsPicked(string id) => picks.Contains(id);

    // 選んでいる魔法（候補の並び順。デッキの枠にはこの順で入れる。Prototype の picked と同じ）
    public List<string> Ordered()
    {
        List<string> res = new List<string>();
        foreach (string id in Ids) if (picks.Contains(id)) res.Add(id);
        return res;
    }

    public LoadoutToggle Toggle(string id)
    {
        if (!Ids.Contains(id)) return LoadoutToggle.Unknown;
        if (Locked) return LoadoutToggle.Locked;
        if (picks.Remove(id)) return LoadoutToggle.Unpicked;
        if (Need == 1 && picks.Count > 0)
        {
            picks.Clear();
            picks.Add(id);
            return LoadoutToggle.Replaced;
        }
        if (picks.Count >= Need) return LoadoutToggle.Full;
        picks.Add(id);
        return LoadoutToggle.Picked;
    }

    // ランクの見出しの横の文（Prototype の counter）
    public string CounterText()
    {
        return Locked ? $"候補が{Ids.Count}つのため、自動で選択" : $"{Need}つ選ぶ（選択中 {picks.Count} / {Need}）";
    }
}

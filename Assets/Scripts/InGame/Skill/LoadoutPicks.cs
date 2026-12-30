using System.Collections.Generic;

// 魔法スキルの編成画面の選び方。画面（DeckSelectController）から切り離した決まりだけ。
// 「候補の一覧」と「選んでいる魔法」を持ち、カードを押したときの選ぶ／外すを決める：
//  ・どの魔法でも合わせて Max 個まで。足りなくてもよい（空き枠のまま始められる）
//  ・選んでいる魔法を押すと外す
//  ・1 つまでの魔法（onlyOne。超常魔法）は、ほかの超常魔法を押すと選び直し
//  ・Max 個選んでいれば、もう選べない（画面はカードを揺らす）
//  ・必ず入れる魔法（required。要塞の剣・ワープ）は、はじめから選んだ状態で外せない（押すと Locked）
// 魔法は SkillDefinition.Id（文字列）で持つ（Unity の外の単体テストでも動かせるように）
public enum LoadoutToggle
{
    Picked,    // 選んだ
    Unpicked,  // 外した
    Replaced,  // 1 つまでの魔法で選び直した
    Full,      // もう選べない（選べる数に達している）
    Locked,    // 必ず入れる魔法なので外せない
    Unknown,   // 候補にない魔法
}

public class LoadoutPicks
{
    public readonly int Max;                  // 選べる数（SkillRanks.SlotCount）
    public readonly List<string> Ids;         // 候補（画面に並ぶ順）
    readonly List<string> picks = new List<string>();
    readonly List<string> required = new List<string>(); // 必ず入れる魔法（候補にあるもの）
    readonly List<string> onlyOne = new List<string>();  // この中からは 1 つまで

    // prev：前に選んでいた魔法（候補にないもの・決まりに合わないものは捨てる）
    public LoadoutPicks(int max, IEnumerable<string> ids, IEnumerable<string> prev = null, IEnumerable<string> required = null, IEnumerable<string> onlyOne = null)
    {
        Max = max;
        Ids = new List<string>();
        foreach (string id in ids) if (id != null && !Ids.Contains(id)) Ids.Add(id);
        if (onlyOne != null) this.onlyOne.AddRange(onlyOne);
        if (required != null)
        {
            foreach (string id in required)
            {
                if (CanAdd(id)) picks.Add(id);
                if (picks.Contains(id) && !this.required.Contains(id)) this.required.Add(id);
            }
        }
        if (prev == null) return;
        foreach (string id in prev) if (CanAdd(id)) picks.Add(id);
    }

    bool CanAdd(string id) => Ids.Contains(id) && !picks.Contains(id) && picks.Count < Max && RivalOf(id) == null;

    // id を選ぶと入れ替わる魔法（1 つまでの魔法で、もう選んでいるもの。なければ null）
    string RivalOf(string id) => onlyOne.Contains(id) ? picks.Find(p => p != id && onlyOne.Contains(p)) : null;

    public int Count => picks.Count;
    public bool IsFull => picks.Count >= Max;
    public bool IsPicked(string id) => picks.Contains(id);
    public bool IsRequired(string id) => required.Contains(id);

    // 選んでいる魔法（候補の並び順。デッキの枠にはこの順で入れる）
    public List<string> Ordered() => Ids.FindAll(picks.Contains);

    public LoadoutToggle Toggle(string id)
    {
        if (!Ids.Contains(id)) return LoadoutToggle.Unknown;
        if (required.Contains(id)) return LoadoutToggle.Locked;
        if (picks.Remove(id)) return LoadoutToggle.Unpicked;
        string rival = RivalOf(id);
        if (rival != null)
        {
            if (required.Contains(rival)) return LoadoutToggle.Full;
            picks[picks.IndexOf(rival)] = id;
            return LoadoutToggle.Replaced;
        }
        if (IsFull) return LoadoutToggle.Full;
        picks.Add(id);
        return LoadoutToggle.Picked;
    }
}

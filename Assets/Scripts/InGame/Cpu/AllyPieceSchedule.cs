using System.Collections.Generic;

// 討伐任務の味方の駒が、1 枚ずつ自分の間隔で動くための予定表（AllyPiecePacer。GameSystem.Realtime.cs）。
//  ・同時に動くのは limit 枚まで（MatchPolicy.AllyPieceActiveMax）。枠に入った駒だけが「次に考える tick」を持ち、ほかの駒は枠が空くまで休む
//  ・枠に入ったら、始めの 1 回は間隔の 1/4 〜 1 倍のあいだでずらす（同時に動かないように。乱数は使わない）。動いたら、その駒だけ間隔を数え直す
//  ・枠を空ける：いなくなった駒・待機した（できる手のない）駒（Rest。休んでいる駒がいるときだけ）
//  ・枠に入る順：前に枠にいたのがいちばん前の駒（まだ入っていない駒が先）→ ボスに近い駒
//  ・あとから増えた駒（錬成した駒）は、枠が空いていなくてもすぐ入る：ボスからいちばん遠い駒（同じなら先に入った駒）が代わりに休む。
//    まだ 1 回も番の来ていない錬成した駒は追い出さない
//  ・同時に時間が来た駒は、前から待っている順に 1 枚ずつ
// GameObject に依存しない（Unity の外のテストでも動かす）。駒は参照で見分ける
public sealed class AllyPieceSchedule
{
    const double Golden = 0.6180339887498949; // この割合ずつずらすと、何枚目まで足しても偏らない

    sealed class Entry
    {
        public bool Active;      // 枠に入っている
        public bool Fresh;       // あとから増えた駒で、まだ 1 回も番が来ていない
        public int Due = -1;     // 次に考える tick（枠に入っているとき。-1 ならまだ決めていない）
        public int Order;        // 枠に入った順
        public int RestedAt = -1; // 枠を出た tick（まだ入ったことがなければ -1）
    }

    readonly Dictionary<object, Entry> entries = new Dictionary<object, Entry>();
    readonly HashSet<object> present = new HashSet<object>();
    readonly List<object> gone = new List<object>();
    int entered; // 今までに枠に入った回数（始めの 1 回のずらし方・入った順に使う）
    int activeCount;

    public int Count => entries.Count;
    public int ActiveCount => activeCount;
    public bool IsActive(object piece) => entries.TryGetValue(piece, out Entry e) && e.Active;

    // 今いる駒に合わせる：いなくなった駒を外し、増えた駒を足して、空いた枠を埋める。
    // limit は同時に動く枚数（0 以下なら制限なし）。distance は駒からボスまでの距離
    public void Sync(IReadOnlyList<object> pieces, int now, int interval, int limit, System.Func<object, int> distance)
    {
        bool first = entries.Count == 0;
        present.Clear();
        for (int i = 0; i < pieces.Count; i++) present.Add(pieces[i]);
        gone.Clear();
        foreach (object p in entries.Keys)
        {
            if (!present.Contains(p)) gone.Add(p);
        }
        foreach (object p in gone)
        {
            if (entries[p].Active) activeCount--;
            entries.Remove(p);
        }
        for (int i = 0; i < pieces.Count; i++)
        {
            if (!entries.ContainsKey(pieces[i])) entries[pieces[i]] = new Entry { Fresh = !first };
        }

        int max = limit > 0 ? limit : int.MaxValue;
        // 錬成した駒：枠が空いていなければ、代わりに休む駒を決めて入れる
        for (int i = 0; i < pieces.Count; i++)
        {
            Entry e = entries[pieces[i]];
            if (!e.Fresh || e.Active) continue;
            if (activeCount >= max)
            {
                Entry leave = Farthest(pieces, distance);
                if (leave == null) break; // 枠の駒はどれも、番を待っている錬成した駒
                Leave(leave, now);
            }
            Enter(e);
        }
        while (activeCount < max)
        {
            Entry next = NextToEnter(pieces, distance);
            if (next == null) break;
            Enter(next);
        }
        for (int i = 0; i < pieces.Count; i++)
        {
            Entry e = entries[pieces[i]];
            if (e.Active && e.Due < 0) e.Due = now + FirstDelay(e.Order, interval);
        }
    }

    void Enter(Entry e)
    {
        e.Active = true;
        e.Due = -1;
        e.Order = entered++;
        activeCount++;
    }

    void Leave(Entry e, int now)
    {
        e.Active = false;
        e.Fresh = false;
        e.RestedAt = now;
        activeCount--;
    }

    // 枠の中で、ボスからいちばん遠い駒（同じなら先に入った駒。番を待っている錬成した駒は除く。いなければ null）
    Entry Farthest(IReadOnlyList<object> pieces, System.Func<object, int> distance)
    {
        Entry best = null;
        int bestDistance = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            Entry e = entries[pieces[i]];
            if (!e.Active || e.Fresh) continue;
            int d = distance != null ? distance(pieces[i]) : 0;
            if (best != null && (d < bestDistance || (d == bestDistance && e.Order > best.Order))) continue;
            best = e;
            bestDistance = d;
        }
        return best;
    }

    // 休んでいる駒のうち、次に枠に入る駒（いなければ null）
    Entry NextToEnter(IReadOnlyList<object> pieces, System.Func<object, int> distance)
    {
        Entry best = null;
        int bestDistance = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            Entry e = entries[pieces[i]];
            if (e.Active) continue;
            int d = distance != null ? distance(pieces[i]) : 0;
            if (best != null && (e.RestedAt > best.RestedAt || (e.RestedAt == best.RestedAt && d >= bestDistance))) continue;
            best = e;
            bestDistance = d;
        }
        return best;
    }

    // index 番目に枠に入った駒が、始めの 1 回を考えるまでの tick
    public static int FirstDelay(int index, int interval)
    {
        double f = index * Golden;
        f -= System.Math.Floor(f);
        return System.Math.Max(1, (int)System.Math.Round(interval * (0.25 + 0.75 * f)));
    }

    // 枠の駒で時間の来たもののうち、いちばん前から待っている駒（いなければ null）。pieces は Sync に渡したもの（同じ時刻なら前のほう）
    public object Next(IReadOnlyList<object> pieces, int now)
    {
        object best = null;
        int bestDue = 0;
        for (int i = 0; i < pieces.Count; i++)
        {
            if (!entries.TryGetValue(pieces[i], out Entry e) || !e.Active || e.Due < 0 || e.Due > now) continue;
            if (best != null && e.Due >= bestDue) continue;
            best = pieces[i];
            bestDue = e.Due;
        }
        return best;
    }

    // 枠の駒 piece が次に考えるのを tick にする（番が来たので、錬成したばかりの駒ではなくなる）
    public void SetNext(object piece, int tick)
    {
        if (!entries.TryGetValue(piece, out Entry e) || !e.Active) return;
        e.Due = tick;
        e.Fresh = false;
    }

    // piece が待機した：休んでいる駒がいれば枠を譲る。いなければ枠に残り、次は tick に考える
    public void Rest(object piece, int now, int tick)
    {
        if (!entries.TryGetValue(piece, out Entry e) || !e.Active) return;
        if (entries.Count > activeCount) Leave(e, now);
        else SetNext(piece, tick);
    }

    // 枠の駒はそのままで、間隔を数え直す（停止世界の間・付け直したとき）
    public void Restart()
    {
        foreach (Entry e in entries.Values) e.Due = -1;
    }
}

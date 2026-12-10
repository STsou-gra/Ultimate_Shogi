using System.Collections.Generic;

// 討伐任務の「駒の編成と配置」の操作（Prototype の src/scenes/FormationScene.js の api）。画面（FormationView）から切り離した決まりだけ。
//
// 操作は「選ぶ」と「置く」を分ける（最初は何も選んでいない）。モードは 通常／まとめて置く／まとめて外す／範囲選択 の 4 つで、同時には 1 つだけ。
// モードのボタンを押すとそのモードになり、もう一度押すと通常に戻る。モードを変えると駒・マス・範囲の選択と注意（Notice）を消す。
//  通常：
//   (A) 駒のボタンを押す（選択中）→ 空きマスを押す：置いて、駒の選択を解除する（1 枚だけ置く）。同じ駒のボタンをもう一度押すと選択解除。
//       駒のあるマスを押しても置き換えない（そのマスを選んだ状態になる）
//   (B) 何も選んでいないときにマスを押す（マスが光る）→ 駒のボタンを押す：そのマスに置く（駒があれば置き換え）。置いたらマスの選択は解除。
//       駒のあるマスを選んで「外す」で外す。同じマスをもう一度押すと選択解除
//  まとめて置く：(A) で駒の選択が残り、空きマスを押すたびに続けて置ける（駒のあるマスには置かない）。(B) で置いたあとも駒の選択が残る
//  まとめて外す：駒のあるマスを押すたびに、その駒を外す（確認なし）。空きマスを押しても何もしない。駒のボタンでは置けない
//  範囲選択：盤の上をドラッグして長方形の範囲を選ぶ（タップは 1×1）。駒のボタン → 範囲のマスに置く（駒のあるマスは置き換え。王将は置けない）／
//       「外す」→ 範囲の駒を全部外す。置いた・外したら範囲は解除する（モードは範囲選択のまま）
//  「おまかせ配置」「クリア」はモードと関係なく使える。コストが上限を超えても置ける（検査は RaidRules.Validate。画面が赤字で出して先へ進めなくする）
//
// 座標は Unity の盤と同じ：x = 段（0 = 九段。自陣は x = 0〜2）、y = 筋（0 = ９筋。画面の左）。Prototype の x（筋）・y（段）とは逆
public enum FormationMode { Normal, PlaceMany, RemoveMany, Range }

public struct FormationSquare
{
    public int x, y;
    public FormationSquare(int x, int y) { this.x = x; this.y = y; }
}

// 範囲（x1 ≤ x2・y1 ≤ y2）
public struct FormationRange
{
    public int x1, y1, x2, y2;
    public FormationRange(int ax, int ay, int bx, int by)
    {
        x1 = ax < bx ? ax : bx; x2 = ax < bx ? bx : ax;
        y1 = ay < by ? ay : by; y2 = ay < by ? by : ay;
    }
    public bool Contains(int x, int y) => x >= x1 && x <= x2 && y >= y1 && y <= y2;
    public int CellCount => (x2 - x1 + 1) * (y2 - y1 + 1);
    public bool IsSingle => x1 == x2 && y1 == y2;
    public bool SameAs(FormationRange o) => x1 == o.x1 && x2 == o.x2 && y1 == o.y1 && y2 == o.y2;
}

public class FormationEditor
{
    public const int CampRows = BoardZones.CampDepth; // 自陣の段数（x = 0〜2）
    public const int Files = 9;

    public List<RaidPlacement> Formation { get; private set; }
    public FormationMode Mode { get; private set; } = FormationMode.Normal;
    public PieceType? Selected { get; private set; }
    public FormationSquare? SelectedCell { get; private set; }
    public FormationRange? Range { get; private set; }
    public string Notice { get; private set; } = "";

    public FormationEditor(List<RaidPlacement> formation)
    {
        Formation = formation ?? new List<RaidPlacement>();
    }

    public static string ModeLabel(FormationMode mode)
    {
        switch (mode)
        {
            case FormationMode.PlaceMany: return "まとめて置く";
            case FormationMode.RemoveMany: return "まとめて外す";
            case FormationMode.Range: return "範囲選択";
            default: return "通常";
        }
    }

    // マスの名前（「７九」のように。先手から見た筋と段）
    public static string SquareName(int x, int y)
    {
        const string files = "１２３４５６７８９";
        const string ranks = "一二三四五六七八九";
        int file = 9 - y, rank = 9 - x;
        if (file < 1 || file > 9 || rank < 1 || rank > 9) return $"({x},{y})";
        return $"{files[file - 1]}{ranks[rank - 1]}";
    }

    // 範囲の名前（左上〜右下。1 マスならそのマス）
    public static string RangeName(FormationRange r)
    {
        return r.IsSingle ? SquareName(r.x1, r.y1) : $"{SquareName(r.x2, r.y1)}〜{SquareName(r.x1, r.y2)}";
    }

    static bool InCamp(int x, int y) => x >= 0 && x < CampRows && y >= 0 && y < Files;

    public RaidPlacement At(int x, int y) => Formation.Find(f => f.x == x && f.y == y);
    public int CountOf(PieceType type) => Formation.FindAll(f => f.type == type).Count;
    public int CountIn(FormationRange r) => Formation.FindAll(f => r.Contains(f.x, f.y)).Count;

    // 「外す」を押せるか（範囲に駒がある・選んでいるマスに駒がある）
    public bool CanRemove => Range.HasValue ? CountIn(Range.Value) > 0
        : SelectedCell.HasValue && At(SelectedCell.Value.x, SelectedCell.Value.y) != null;

    // 駒のボタンを押せるか（範囲選択の間は王将を置けない）
    public bool CanSelect(PieceType type) => !(Mode == FormationMode.Range && type == RaidRules.KingType);

    // ------------------------------------------------------------
    //  操作
    // ------------------------------------------------------------

    void ClearSelection()
    {
        Selected = null;
        SelectedCell = null;
        Range = null;
        Notice = "";
    }

    // モードを変える（同時には 1 つだけ）。駒・マス・範囲の選択と注意を消す
    public void SetMode(FormationMode mode)
    {
        Mode = mode;
        ClearSelection();
    }

    // モードのボタン：押したモードにする。そのモードのときに押すと通常に戻る
    public void ToggleMode(FormationMode mode)
    {
        SetMode(Mode == mode ? FormationMode.Normal : mode);
    }

    // 選択をすべて解除（モードはそのまま）
    public void Deselect() => ClearSelection();

    // (x,y) に type を置く（駒があれば置き換え。王将は 1 枚だけなので、置き直すと前の王将は外す）
    void Place(PieceType type, int x, int y)
    {
        Formation.RemoveAll(f => (f.x == x && f.y == y) || (type == RaidRules.KingType && f.type == RaidRules.KingType));
        Formation.Add(new RaidPlacement(type, x, y));
    }

    // 駒のボタンを押す
    //  通常・まとめて置く：マスを選んでいれば、そのマスに置いてマスの選択を解除（(B)。まとめて置くなら駒の選択は残す）。
    //                     そうでなければ、その駒を選ぶ（選択中の駒をもう一度押すと選択解除）
    //  範囲選択：選んでいる範囲のマスに置く（駒のあるマスは置き換え）。王将は置けない。置いたら範囲は解除
    //  まとめて外す：何もしない（注意を出す）
    public void Select(PieceType type)
    {
        Notice = "";
        if (Mode == FormationMode.RemoveMany)
        {
            string l = ModeLabel(FormationMode.RemoveMany);
            Notice = $"「{l}」の間は駒を置けません（もう一度「{l}」を押すと通常に戻ります）。";
        }
        else if (Mode == FormationMode.Range)
        {
            if (type == RaidRules.KingType) Notice = $"{PieceNames.Full(type)}は 1 枚だけなので、範囲には置けません（通常の操作で置いてください）。";
            else if (!Range.HasValue) Notice = "先に盤の上をドラッグして、置く範囲を選んでください。";
            else
            {
                FormationRange r = Range.Value;
                for (int x = r.x1; x <= r.x2; x++)
                {
                    for (int y = r.y1; y <= r.y2; y++) Place(type, x, y);
                }
                Notice = $"{RangeName(r)} の {r.CellCount} マスに{PieceNames.Full(type)}を置きました。";
                Range = null;
            }
        }
        else if (SelectedCell.HasValue)
        {
            FormationSquare q = SelectedCell.Value;
            RaidPlacement cur = At(q.x, q.y);
            if (cur == null || cur.type != type) Place(type, q.x, q.y);
            SelectedCell = null;
            if (Mode == FormationMode.PlaceMany) Selected = type;
        }
        else Selected = Selected.HasValue && Selected.Value == type ? (PieceType?)null : type;
    }

    // マス (x,y)（自陣）を押す
    //  通常：駒を選んでいれば、空きマスに置いて駒の選択を解除。駒のあるマスには置き換えず、そのマスを選ぶ。
    //        駒を選んでいなければ、そのマスを選ぶ（選んでいるマスをもう一度押すと選択解除）
    //  まとめて置く：駒を選んでいれば、空きマスに置く（駒の選択は残る。駒のあるマスには置かない）。駒を選んでいなければ通常と同じ
    //  まとめて外す：駒のあるマスなら、その駒を外す（確認なし）。空きマスなら何もしない
    //  範囲選択：そのマスだけ（1×1）の範囲を選ぶ（SelectRange と同じ）
    public void TapCell(int x, int y)
    {
        if (!InCamp(x, y)) return;
        Notice = "";
        if (Mode == FormationMode.Range)
        {
            SelectRange(x, y, x, y);
            return;
        }
        RaidPlacement cur = At(x, y);
        if (Mode == FormationMode.RemoveMany)
        {
            if (cur != null) Formation.Remove(cur);
        }
        else if (Selected.HasValue && cur == null)
        {
            Place(Selected.Value, x, y);
            if (Mode == FormationMode.Normal) Selected = null;
        }
        else if (Selected.HasValue && Mode == FormationMode.PlaceMany)
        {
            Notice = $"{SquareName(x, y)} には{PieceNames.Full(cur.type)}があるので置きませんでした。";
        }
        else if (Selected.HasValue)
        {
            Notice = $"{SquareName(x, y)} には{PieceNames.Full(cur.type)}があるので置き換えませんでした（{PieceNames.Full(Selected.Value)}の選択は解除）。";
            Selected = null;
            SelectedCell = new FormationSquare(x, y);
        }
        else if (SelectedCell.HasValue && SelectedCell.Value.x == x && SelectedCell.Value.y == y) SelectedCell = null;
        else SelectedCell = new FormationSquare(x, y);
    }

    // 範囲選択のモードで、(x1,y1)〜(x2,y2) の長方形を選ぶ（盤のドラッグ。順は問わない）。
    // 選んでいる 1×1 の範囲と同じマスをもう一度選ぶと選択解除。範囲選択のモードでなければ何もしない。選べたか
    public bool SelectRange(int x1, int y1, int x2, int y2)
    {
        if (Mode != FormationMode.Range) return false;
        Notice = "";
        FormationRange r = new FormationRange(x1, y1, x2, y2);
        if (!InCamp(r.x1, r.y1) || !InCamp(r.x2, r.y2)) return false;
        bool same = Range.HasValue && Range.Value.SameAs(r);
        Range = same && r.IsSingle ? (FormationRange?)null : r;
        return true;
    }

    // 「外す」：範囲を選んでいれば、範囲にある駒を全部外す（範囲は解除）。そうでなければ、選んでいるマスの駒を外す。外せたか
    public bool Remove()
    {
        Notice = "";
        if (Range.HasValue)
        {
            FormationRange r = Range.Value;
            int n = CountIn(r);
            if (n == 0)
            {
                Notice = $"{RangeName(r)} には駒がありません。";
                return false;
            }
            Formation.RemoveAll(f => r.Contains(f.x, f.y));
            Notice = $"{RangeName(r)} の駒を {n} 枚外しました。";
            Range = null;
            return true;
        }
        if (!SelectedCell.HasValue) return false;
        FormationSquare q = SelectedCell.Value;
        if (At(q.x, q.y) == null) return false;
        Formation.RemoveAll(f => f.x == q.x && f.y == q.y);
        SelectedCell = null;
        return true;
    }

    // おまかせ配置・クリア（モードと駒の選択はそのまま。マスと範囲の選択は解除）
    public void Replace(List<RaidPlacement> formation, string notice)
    {
        Formation = formation ?? new List<RaidPlacement>();
        SelectedCell = null;
        Range = null;
        Notice = notice ?? "";
    }

    // ------------------------------------------------------------
    //  操作のガイドの文（Prototype の opGuide：モードと選択の状態ごとに、次に何をすればいいか）
    // ------------------------------------------------------------

    public string GuideText()
    {
        string head = string.IsNullOrEmpty(Notice) ? "" : Notice + "\n";
        string label = ModeLabel(Mode);
        string back = Mode == FormationMode.Normal ? "" : $"もう一度「{label}」を押すと通常に戻ります。";
        string tag = Mode == FormationMode.Normal ? "" : $"【{label}】";
        if (Mode == FormationMode.RemoveMany) return $"{head}{tag}▶外したい駒のマスを押すたびに、その駒を外します（確認なし）。{back}";
        if (Mode == FormationMode.Range)
        {
            if (!Range.HasValue) return $"{head}{tag}▶盤の上をドラッグして範囲を選んでください（1 マスだけなら押すだけ）。{back}";
            FormationRange r = Range.Value;
            return $"{head}{tag}選択中：{RangeName(r)}（{r.CellCount} マス・駒 {CountIn(r)} 枚）▶駒のボタンで範囲に置く（駒のあるマスは置き換え。王将は置けない）／「外す」で範囲の駒を全部外す。選び直すときは、もう一度ドラッグ。";
        }
        if (Selected.HasValue)
        {
            PieceType t = Selected.Value;
            string nm = PieceNames.Full(t);
            string king = t == RaidRules.KingType ? "王将は 1 枚だけ：置き直すと前の王将は外れます。" : "";
            return Mode == FormationMode.PlaceMany
                ? $"{head}{tag}選択中：{nm}（コスト {RaidRules.TeamCost(t)}）▶空きマスを押すたびに置きます。もう一度「{nm}」を押すと選択解除。{king}{back}"
                : $"{head}選択中：{nm}（コスト {RaidRules.TeamCost(t)}）▶置きたい空きマスを押してください（置くと選択を解除。続けて置くなら「{ModeLabel(FormationMode.PlaceMany)}」）。もう一度「{nm}」を押すと選択解除。{king}";
        }
        if (SelectedCell.HasValue)
        {
            FormationSquare q = SelectedCell.Value;
            RaidPlacement cur = At(q.x, q.y);
            string sq = SquareName(q.x, q.y);
            return cur != null
                ? $"{head}{tag}選択中：{sq} の{PieceNames.Full(cur.type)} ▶「外す」で外す ／ 駒のボタンで置き換え。もう一度マスを押すと選択解除。"
                : $"{head}{tag}選択中：{sq} のマス ▶置く駒のボタンを押してください。もう一度マスを押すと選択解除。";
        }
        if (Mode == FormationMode.PlaceMany) return $"{head}{tag}▶置く駒のボタンを押してから、空きマスを続けて押してください。{back}";
        return $"{head}▶駒のボタンを選んでから置きたいマスを押すか、先にマスを押してから置く駒を選んでください。置いた駒を外すときは、そのマスを押して「外す」。";
    }
}

// 編成の画面の操作の決まり（画面から切り離したもの）の単体テスト
//  ・LoadoutPicks（魔法スキルの編成。Prototype の src/scenes/LoadoutScene.js の toggle）
//  ・FormationEditor（討伐任務の駒の配置。Prototype の src/scenes/FormationScene.js の api。tests/e2e/boss-raid.cjs の編成の操作の場面）
//  ・LoadoutDiagram（説明欄のマスの図）
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestEditorUi()
    {
        TestLoadoutPicks();
        TestFormationEditor();
        TestLoadoutDiagram();
        TestRingMenu();
    }

    // 錬成・魔法のリング（RingMenu.cs）：方向と並び・押したまま／開いたまま
    static void TestRingMenu()
    {
        Vector2Int up = new Vector2Int(0, 1), right = new Vector2Int(1, 0), down = new Vector2Int(0, -1), left = new Vector2Int(-1, 0), zero = Vector2Int.zero;
        Vector2Int[] clock = { up, up + right, right, down + right, down, down + left, left, up + left };
        for (int i = 0; i < 8; i++)
        {
            Check(RingMenu.SlotOfDir(clock[i]) == i && RingMenu.IndexAt(clock[i], 8, 0, -1) == i, $"リング：{i} 番目は時計回りの {i} 番目の方向");
            Vector2 d = RingMenu.DirOfSlot(i);
            Check(Mathf.RoundToInt(d.x) == clock[i].x && Mathf.RoundToInt(d.y) == clock[i].y, $"リング：カード {i} の場所が方向と同じ");
        }
        Check(RingMenu.IndexAt(right, 15, 1, -1) == 10 && RingMenu.IndexAt(up + left, 15, 1, -1) == -1, "リング：2 ページ目は 9 番目から。ない場所は選べない");
        Check(RingMenu.IndexAt(right, 4, 0, -1) == 1 && RingMenu.IndexAt(left, 3, 0, -1) == -1, "リング：4 つ以下は上下左右");
        Check(RingMenu.IndexAt(up + right, 4, 0, 1) == 1 && RingMenu.IndexAt(up + right, 4, 0, -1) == 0, "リング：4 つ以下で斜めに倒したら、選んでいるほう、なければ上下");

        // 押したまま：開いたときの向きは無視し、倒した方向を選び続け、離すと決定
        RingMenu r = new RingMenu();
        r.Open(true, SeatAction.MagicRing, false, up, 0f, 1);
        Check(!r.Steer(up, 0f, out _) && !r.SteeredDir, "リング：開いたときに倒していた方向は選ばない");
        Check(r.Steer(up + right, 0.02f, out Vector2Int c) && c == up + right, "リング：別の方向に倒すと選ぶ");
        Check(!r.Steer(right, 0.04f, out _) && !r.Steer(zero, 0.06f, out _), "リング：斜めを離す途中の上下左右は選ばない");
        Check(!r.Released(true, 0.06f, 2) && r.Holding && r.Released(false, 0.08f, 3) && !r.Holding, "リング：離すと決定");
        r.Open(true, SeatAction.MagicRing, false, zero, 0f, 1);
        r.Steer(up + right, 0f, out _);
        Check(!r.Steer(right, 0.01f, out _) && r.Steer(right, 0.2f, out c) && c == right, "リング：斜めから上下左右も、倒し続ければ変わる");
        Check(r.Released(false, 0.21f, 2), "リング：LB・RB は、短く押しても開いたままにならない");

        // 短く押すと開いたまま（X・Y・E・H）
        r.Open(true, SeatAction.ForgeMenu, true, zero, 0f, 1);
        Check(!r.Released(false, 0.1f, 2) && !r.Holding && !r.Released(false, 5f, 3), "リング：短く押すと開いたまま");
        r.Open(true, SeatAction.ForgeMenu, true, zero, 0f, 1);
        r.Steer(down, 0.05f, out _);
        Check(r.Released(false, 0.1f, 2), "リング：短くても、選んでいれば離して決定");
        r.Open(true, SeatAction.ForgeMenu, true, zero, 0f, 1);
        Check(!r.Released(true, 0.4f, 2) && r.Released(false, 0.5f, 3), "リング：長く押したら、離すと閉じる");
        r.Open(true, SeatAction.ForgeRing, false, zero, 0f, 1);
        r.Steer(down, 0.05f, out _);
        Check(!r.Released(false, 3f, 90) && !r.Holding, "リング：一時停止などのあとは、勝手に決定せず開いたまま");
    }

    static void TestLoadoutPicks()
    {
        string[] once = { "TimeStop", "BlackHole" };
        string[] all = { "Shield", "Pitfall", "Wall", "Sword", "Bomb", "Wing", "Phalanx", "TimeStop", "BlackHole" };
        LoadoutPicks n = new LoadoutPicks(4, all, null, null, once);
        Check(n.Count == 0 && !n.IsFull, "魔法：最初は何も選んでいない");
        Check(n.Toggle("Wall") == LoadoutToggle.Picked && n.Toggle("Shield") == LoadoutToggle.Picked, "魔法：選べる");
        Check(n.Toggle("Wall") == LoadoutToggle.Unpicked && !n.IsPicked("Wall"), "魔法：選んでいる魔法を押すと外す");
        Check(n.Toggle("TimeStop") == LoadoutToggle.Picked && n.Toggle("BlackHole") == LoadoutToggle.Replaced && n.IsPicked("BlackHole") && !n.IsPicked("TimeStop") && n.Count == 2, "超常魔法は 1 つまで：別の超常魔法を押すと選び直し");
        n.Toggle("Phalanx");
        n.Toggle("Bomb");
        Check(n.IsFull && n.Toggle("Wing") == LoadoutToggle.Full && !n.IsPicked("Wing") && n.Count == 4, "魔法：いっぱいなら、もう選べない");
        Check(n.Toggle("TimeStop") == LoadoutToggle.Replaced && n.Count == 4, "超常魔法の選び直しは、いっぱいでもできる");
        Check(string.Join(",", n.Ordered()) == "Shield,Bomb,Phalanx,TimeStop", $"選んだ魔法は候補の並び順（{string.Join(",", n.Ordered())}）");
        Check(n.Toggle("Nope") == LoadoutToggle.Unknown, "候補にない魔法は選べない");

        LoadoutPicks prev = new LoadoutPicks(4, all, new[] { "BlackHole", "Gone", "Wall", "Wall", "TimeStop", "Bomb", "Shield", "Sword" }, null, once);
        Check(string.Join(",", prev.Ordered()) == "Shield,Wall,Bomb,BlackHole", $"前の対局の編成：候補にないもの・重なり・2 つ目の超常魔法を捨て、選べる数まで（{string.Join(",", prev.Ordered())}）");
        Check(new LoadoutPicks(4, new string[0]).Count == 0, "候補がなくても動く");

        // 必ず入れる魔法（要塞の剣・ワープ）
        LoadoutPicks req = new LoadoutPicks(3, all, new[] { "Shield", "Bomb", "Wall" }, new[] { "Sword", "Wing", "Gone" }, once);
        Check(req.IsRequired("Sword") && req.IsRequired("Wing") && !req.IsRequired("Shield") && req.Count == 3 && req.IsPicked("Shield"),
              $"必ず入れる魔法：はじめから選ばれ、残りの枠に前の編成が入る（{string.Join(",", req.Ordered())}）");
        Check(req.Toggle("Sword") == LoadoutToggle.Locked && req.IsPicked("Sword"), "必ず入れる魔法：外せない");
        Check(req.Toggle("Shield") == LoadoutToggle.Unpicked && req.Toggle("Pitfall") == LoadoutToggle.Picked && req.IsFull, "必ず入れる魔法：残りの枠は選び直せる");
    }

    static List<RaidPlacement> Pl(params (PieceType t, int x, int y)[] ps) => ps.Select(p => new RaidPlacement(p.t, p.x, p.y)).ToList();
    static string Fm(FormationEditor e) => string.Join(" ", e.Formation.Select(f => $"{f.type}@{f.x},{f.y}").OrderBy(s => s));

    static void TestFormationEditor()
    {
        PieceType K = PieceType.King, F = PieceType.Pawn, G = PieceType.GoldGeneral, P = PieceType.Gunpowder;
        Check(FormationEditor.SquareName(0, 2) == "７九" && FormationEditor.SquareName(2, 8) == "１七", "マスの名前（x = 段・y = 筋）");

        // ---- 1枚ずつ (A)：駒を選ぶ → 空きマスで 1 枚置いて選択解除
        FormationEditor e = new FormationEditor(Pl((K, 0, 4)));
        e.Select(F);
        Check(e.Selected == F, "1枚ずつ：駒のボタンで選ぶ");
        e.TapCell(2, 0);
        Check(e.At(2, 0)?.type == F && e.Selected == null, "1枚ずつ：空きマスに置くと駒の選択を解除");
        e.Select(F);
        e.Select(F);
        Check(e.Selected == null, "1枚ずつ：同じ駒をもう一度押すと選択解除");
        e.Select(G);
        e.TapCell(0, 4);
        Check(e.At(0, 4)?.type == K && e.Selected == null && e.SelectedCell.HasValue && e.SelectedCell.Value.x == 0 && e.SelectedCell.Value.y == 4,
            "1枚ずつ：駒のあるマスには置き換えず、そのマスを選ぶ");
        Check(e.Notice.Contains("置き換えませんでした"), $"1枚ずつ：置き換えなかった注意（{e.Notice}）");

        // ---- 1枚ずつ (B)：マスを選ぶ → 駒のボタンで置く（置き換えも）・「外す」
        e.TapCell(1, 1);
        Check(e.SelectedCell.HasValue && e.SelectedCell.Value.x == 1 && e.Notice == "", "1枚ずつ：別のマスを押すと選び直し（注意は消える）");
        e.TapCell(1, 1);
        Check(!e.SelectedCell.HasValue, "1枚ずつ：選んでいるマスをもう一度押すと選択解除");
        e.TapCell(1, 1);
        e.Select(G);
        Check(e.At(1, 1)?.type == G && !e.SelectedCell.HasValue && e.Selected == null, "1枚ずつ (B)：マス → 駒で置いて、マスの選択を解除");
        e.TapCell(1, 1);
        e.Select(F);
        Check(e.At(1, 1)?.type == F, "1枚ずつ (B)：駒のあるマスを選んで駒を押すと置き換え");
        Check(!e.CanRemove, "マスを選んでいないと「外す」は押せない");
        e.TapCell(1, 1);
        Check(e.CanRemove && e.Remove() && e.At(1, 1) == null, "1枚ずつ：駒のあるマスを選んで「外す」");
        e.TapCell(1, 2);
        Check(!e.CanRemove && !e.Remove(), "空きマスを選んでいるときは「外す」できない");
        e.Deselect();

        // ---- 王将は 1 枚だけ
        e.Select(K);
        e.TapCell(0, 0);
        Check(e.CountOf(K) == 1 && e.At(0, 0)?.type == K && e.At(0, 4) == null, "王将を置き直すと前の王将は外れる");

        // ---- 続けて置く
        e.ToggleMode(FormationMode.PlaceMany);
        Check(e.Mode == FormationMode.PlaceMany, "続けて置くのモードになる");
        e.Select(F);
        e.TapCell(2, 3);
        e.TapCell(2, 4);
        Check(e.Selected == F && e.At(2, 3)?.type == F && e.At(2, 4)?.type == F, "続けて置く：選択が残り、続けて置ける");
        e.TapCell(0, 0);
        Check(e.At(0, 0)?.type == K && e.Notice.Contains("置きませんでした"), "続けて置く：駒のあるマスには置かない");
        e.Deselect();
        e.TapCell(1, 5);
        e.Select(G);
        Check(e.At(1, 5)?.type == G && e.Selected == G, "続けて置く (B)：置いたあとも駒の選択が残る");
        e.ToggleMode(FormationMode.PlaceMany);
        Check(e.Mode == FormationMode.Normal && e.Selected == null, "もう一度押すと「1枚ずつ」に戻り、選択は消える");

        // ---- 続けて外す
        e.ToggleMode(FormationMode.RemoveMany);
        int before = e.Formation.Count;
        e.TapCell(2, 3);
        e.TapCell(2, 3);
        e.TapCell(1, 8);
        Check(e.At(2, 3) == null && e.Formation.Count == before - 1, "続けて外す：駒のあるマスを押すたびに外す（空きマスは何もしない）");
        e.Select(F);
        Check(e.Selected == null && e.Notice.Contains("駒を置けません"), "続けて外す：駒のボタンでは置けない");

        // ---- 範囲で選ぶ
        e.ToggleMode(FormationMode.Range);
        Check(!e.CanSelect(K) && e.CanSelect(F), "範囲で選ぶの間は王将のボタンを押せない");
        e.Select(F);
        Check(e.Notice.Contains("範囲を選んで"), "範囲で選ぶ：範囲を選ぶ前に駒を押すと注意");
        Check(e.SelectRange(2, 8, 1, 6), "範囲で選ぶ：ドラッグで選ぶ（順は問わない）");
        Check(e.Range.Value.x1 == 1 && e.Range.Value.x2 == 2 && e.Range.Value.y1 == 6 && e.Range.Value.y2 == 8 && e.Range.Value.CellCount == 6, "範囲は小さい方から");
        Check(FormationEditor.RangeName(e.Range.Value) == "３七〜１八", $"範囲の名前（{FormationEditor.RangeName(e.Range.Value)}）");
        e.Select(P);
        Check(e.CountOf(P) == 6 && !e.Range.HasValue && e.Notice.Contains("6 マス"), "範囲で選ぶ：駒のボタンで範囲に置き、範囲は解除");
        e.SelectRange(1, 7, 2, 7);
        Check(e.CanRemove && e.Remove() && e.CountOf(P) == 4 && e.Notice.Contains("2 枚外しました"), "範囲で選ぶ：「外す」で範囲の駒を全部外す");
        e.SelectRange(0, 4, 0, 4);
        e.SelectRange(0, 4, 0, 4);
        Check(!e.Range.HasValue, "同じ 1 マスをもう一度選ぶと解除");
        e.TapCell(1, 1);
        Check(e.Range.HasValue && e.Range.Value.IsSingle, "範囲で選ぶ：マスを押すと 1×1 の範囲");
        Check(!e.SelectRange(0, 0, 3, 0) && e.Range.HasValue && e.Range.Value.IsSingle, "自陣の外にかかる範囲は選べない");
        Check(e.GuideText().StartsWith("1 マスを選択中"), $"範囲で選ぶのガイド（{e.GuideText()}）");
        e.Select(K);
        Check(e.CountOf(K) == 1 && e.Notice.Contains("範囲には置けません"), "範囲で選ぶ：王将は置けない");

        // ---- おまかせ配置・クリア・ガイド
        e.SetMode(FormationMode.Normal);
        e.Select(F);
        e.Replace(new List<RaidPlacement>(), "すべての駒を外しました。");
        Check(e.Formation.Count == 0 && e.Selected == F && e.Notice != "", "クリア：駒の選択はそのまま");
        Check(e.GuideText() == "すべての駒を外しました。", $"ガイドは 1 行：注意があれば注意（{e.GuideText()}）");
        e.TapCell(2, 0);
        Check(e.At(2, 0)?.type == F && e.Notice == "", "全部外したあと：選択中の駒を置ける（注意は消える）");
        e.Select(F);
        Check(e.GuideText() == "歩：置くマスを押す", $"駒を選んでいるときのガイド（{e.GuideText()}）");

        // ---- カーソルのマスの駒を外す（X・Delete）
        Check(!e.RemoveAt(1, 1) && e.Selected == F, "カーソルのマスが空なら何もしない");
        Check(e.RemoveAt(2, 0) && e.Formation.Count == 0 && e.Selected == F, "カーソルのマスの駒を外す（駒の選択はそのまま）");
        e.Deselect();
        e.TapCell(1, 3);
        e.Select(G);
        e.TapCell(1, 3);
        Check(e.SelectedCell.HasValue && e.RemoveAt(1, 3) && !e.SelectedCell.HasValue, "選んでいるマスの駒を外すと、マスの選択も解除");
        FormationEditor fresh = new FormationEditor(null);
        Check(fresh.GuideText() == "下の駒を選んで、置くマスを押す", "何も選んでいないときのガイド");
        Check(Fm(new FormationEditor(Pl((F, 2, 0)))) == "Pawn@2,0", "編成の文字列（テストの補助）");
    }

    // 図の中の種類ごとの数（駒のマス・動けるマス・補足のマス）
    static string Dg(LoadoutDiagram d)
    {
        int[] n = new int[4];
        foreach (DiagramCell c in d.Cells) n[(int)c]++;
        return $"{d.Rows}x{d.Cols} {n[(int)DiagramCell.Body]}/{n[(int)DiagramCell.Main]}/{n[(int)DiagramCell.Sub]}";
    }

    static void TestLoadoutDiagram()
    {
        // 駒：駒のマス／動けるマス／補足のマス
        (PieceType type, string want)[] pieces =
        {
            (PieceType.King, "5x5 1/8/0"), (PieceType.Pawn, "5x5 1/1/0"), (PieceType.GoldGeneral, "5x5 1/6/0"), (PieceType.SilverGeneral, "5x5 1/5/0"),
            (PieceType.Knight, "5x5 1/2/0"), (PieceType.Lance, "7x7 1/3/0"), (PieceType.Rook, "7x7 1/12/0"), (PieceType.Bishop, "7x7 1/12/0"),
            (PieceType.Gunpowder, "5x5 1/8/0"), (PieceType.Sniper, "7x7 1/0/48"), (PieceType.Bird, "5x5 1/3/0"),
        };
        foreach ((PieceType type, string want) in pieces) Check(Dg(LoadoutDiagram.OfPiece(type)) == want, $"図：{PieceNames.Full(type)}（{Dg(LoadoutDiagram.OfPiece(type))}）");

        LoadoutDiagram pawn = LoadoutDiagram.OfPiece(PieceType.Pawn);
        Check(pawn.Cells[1, 2] == DiagramCell.Main && pawn.MarkRow == 2 && pawn.MarkCol == 2, "図：上が前（歩は 1 つ上のマスへ）");
        LoadoutDiagram giant = LoadoutDiagram.OfPiece(PieceType.Giant);
        Check(giant.Cells[giant.Rows - 1, 0] == DiagramCell.None && giant.Cells[0, 0] == DiagramCell.None && Dg(giant).Contains(" 9/"), $"図：巨人は 3×3 で、前だけに進む（{Dg(giant)}）");
        foreach (PieceType t in RaidRules.ForgePickTypes) Check(LoadoutDiagram.OfPiece(t).MarkRow >= 0, $"図：錬成駒の {PieceNames.Full(t)} が作れる");

        // 魔法
        (string id, string want)[] magics =
        {
            ("Sword", "5x5 1/3/5"), ("Meteor", "9x9 0/9/45"), ("Cannon", "9x9 0/27/0"), ("Pitfall", "9x9 0/1/80"),
            ("Wall", "9x9 0/1/53"), ("Warp", "9x9 1/1/52"), ("UndeadParadise", "9x9 0/27/0"), ("BlackHole", "7x7 0/9/16"),
        };
        foreach ((string id, string want) in magics) Check(Dg(LoadoutDiagram.OfMagic(id)) == want, $"図：{id}（{Dg(LoadoutDiagram.OfMagic(id))}）");
        LoadoutDiagram sword = LoadoutDiagram.OfMagic("Sword");
        Check(sword.Cells[1, 1] == DiagramCell.Main && sword.Cells[1, 2] == DiagramCell.Main && sword.Cells[1, 3] == DiagramCell.Main, "図：剣は前の 3 マス");
        foreach (string id in new[] { "Shield", "Wing", "Counter", "TimeStop" }) Check(LoadoutDiagram.OfMagic(id) == null, $"図：範囲のない {id} には出さない");
    }
}

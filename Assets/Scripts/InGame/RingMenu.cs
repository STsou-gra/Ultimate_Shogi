using System.Collections.Generic;
using UnityEngine;

// 錬成・魔法のリングメニューの入力の状態（席ごとに 1 つ。InputSeat.Ring）。使うのは GameSystem.Ring.cs、見た目は RingMenuView。
//
//  ・中身は 8 つの方向に固定で並べる（上から時計回りに、コストの安い順）。9 つ目からは次のページ。4 つ以下のメニューは上下左右だけを使う
//  ・開き方は 2 通り：
//      押したまま（Holding）… 開いたボタンを離すと、選んでいるものに決定（何も選んでいなければ閉じる）。パッドの LB・RB
//      開いたまま            … A で決定。パッドの X・Y、キーボードの E・H を短く押したとき（長く押せば「押したまま」と同じ）
//  ・最後に倒した方向を選び続ける（スティックが中央に戻っても選んだまま）
//  ・開いたときに倒していた方向（王将を動かしていた向き）は、変わるまで選ばない
public class RingMenu
{
    public const int Slots = 8;
    public const int FourWayMax = 4;    // これ以下の数なら上下左右だけ
    public const float TapSec = 0.3f;   // これより短く押して離したら「開いたまま」にする（TapKeepsOpen のボタン）
    const float DiagonalHoldSec = 0.1f; // 斜めから上下左右に変わったとき、反映を待つ秒数（斜めを離すときに、片方だけ先に戻っても選び直さない）

    public int Page;
    public bool Holding { get; private set; }
    public SeatAction Button { get; private set; } // 開いたボタン（Holding のとき、離すのを待っている）
    public bool SteeredDir { get; private set; }   // 開いてから方向を選んだか（閉じたあと、倒したままの方向で王将・カーソルを動かさないため）

    private bool tapKeepsOpen;
    private float openedAt;
    private int lastFrame;
    private Vector2Int heldDir;
    private bool ignoreHeld;      // 開いたときに倒していた方向のまま
    private Vector2Int pendingDir;
    private bool hasPending;
    private float pendingAt;

    // 開く。button を押したまま選ぶなら hold、短く押したら開いたままにするなら tapStays
    public void Open(bool hold, SeatAction button, bool tapStays, Vector2Int dirNow, float now, int frame)
    {
        Page = 0;
        Holding = hold;
        Button = button;
        tapKeepsOpen = tapStays;
        openedAt = now;
        lastFrame = frame;
        SteeredDir = false;
        hasPending = false;
        heldDir = dirNow;
        ignoreHeld = dirNow != Vector2Int.zero;
    }

    public void ClearSteered() => SteeredDir = false;

    // 毎フレーム：倒している方向 dir を読む。選ぶ方向が決まったら true（chosen）
    public bool Steer(Vector2Int dir, float now, out Vector2Int chosen)
    {
        chosen = Vector2Int.zero;
        if (ignoreHeld)
        {
            if (dir == heldDir) return false;
            ignoreHeld = false;
            heldDir = Vector2Int.zero;
        }
        if (dir != heldDir)
        {
            Vector2Int prev = heldDir;
            heldDir = dir;
            hasPending = dir != Vector2Int.zero;
            pendingDir = dir;
            bool fromDiagonal = prev.x != 0 && prev.y != 0 && (dir == new Vector2Int(prev.x, 0) || dir == new Vector2Int(0, prev.y));
            pendingAt = now + (fromDiagonal ? DiagonalHoldSec : 0f);
        }
        if (!hasPending || now < pendingAt) return false;
        hasPending = false;
        SteeredDir = true;
        chosen = pendingDir;
        return true;
    }

    // 開いたボタンを離したか。決定（または閉じる）なら true、短く押しただけで「開いたまま」に変わったときや、まだ押しているときは false。
    // 一時停止などで読めない間が空いたとき（frame が飛んだとき）も、勝手に決定しないように「開いたまま」にする
    public bool Released(bool buttonHeld, float now, int frame)
    {
        bool gap = frame - lastFrame > 1;
        lastFrame = frame;
        if (!Holding) return false;
        if (gap)
        {
            Holding = false;
            return false;
        }
        if (buttonHeld) return false;
        Holding = false;
        return !(tapKeepsOpen && !SteeredDir && now - openedAt < TapSec);
    }

    // ------------------------------------------------------------
    //  並びと方向
    // ------------------------------------------------------------

    // count 個のメニューの、index 番目の場所（0 = 上から時計回りに 7 = 左上）。4 つ以下は上・右・下・左
    public static int SlotOf(int index, int count) => count <= FourWayMax ? index * 2 : index % Slots;

    public static int PageOf(int index) => index < 0 ? 0 : index / Slots;

    // count 個のメニューの page ページで、方向 dir にあるものの番号（なければ -1）。
    // 上下左右だけのメニューで斜めに倒したら、current がその斜めの隣ならそのまま、違えば上下を優先する
    public static int IndexAt(Vector2Int dir, int count, int page, int current)
    {
        if (dir == Vector2Int.zero) return -1;
        int index;
        if (count <= FourWayMax)
        {
            if (dir.x != 0 && dir.y != 0)
            {
                int side = SlotOfDir(new Vector2Int(dir.x, 0)) / 2;
                dir = current == side ? new Vector2Int(dir.x, 0) : new Vector2Int(0, dir.y);
            }
            index = SlotOfDir(dir) / 2;
        }
        else index = page * Slots + SlotOfDir(dir);
        return index < count ? index : -1;
    }

    // 方向（右 +x・上 +y）→ 場所の番号
    public static int SlotOfDir(Vector2Int dir)
    {
        if (dir.y > 0) return dir.x == 0 ? 0 : dir.x > 0 ? 1 : 7;
        if (dir.y < 0) return dir.x == 0 ? 4 : dir.x > 0 ? 3 : 5;
        return dir.x > 0 ? 2 : 6;
    }

    // 場所の番号 → 中心からの向き（長さ 1。右 +x・上 +y）
    public static Vector2 DirOfSlot(int slot)
    {
        float a = slot * Mathf.PI / 4f;
        return new Vector2(Mathf.Sin(a), Mathf.Cos(a));
    }
}

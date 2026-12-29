using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

// ゲームパッド（Xbox のコントローラーなど）の入力をまとめて読む。
//
//  ・ボタンは Xbox の名前で呼ぶ（A・B・X・Y・LB・RB・LT・RT・View・Menu）。PlayStation などのパッドも同じ位置のボタンになる
//    （A = 下・B = 右・X = 左・Y = 上）
//  ・十字キーと左スティックは同じ「方向」として読む。倒した瞬間に 1 回、倒し続けると少し待ってから一定の間隔で繰り返す
//    （盤の 9×9 をカーソルで動きやすくする）
//  ・パッドの番号（slot）：0 = 1 つ目につないだパッド、1 = 2 つ目 …。-1 はどのパッドでもよい
//    （合戦将棋型の 2 人対戦は、先手が 0・後手が 1。1 人で遊ぶ画面は -1）
//  ・画面の操作の案内を Xbox のコントローラー用にするか、キーボード用にするかは AlwaysPadLabels で決める（下の「案内の切り替え」）
//
// 毎フレームの頭で状態を更新する（PadInputUpdater。シーンをまたいで 1 つだけ置く）
public static class PadInput
{
    public enum Button { A, B, X, Y, LB, RB, LT, RT, View, Menu }
    public enum Dir { Up, Down, Left, Right }

    const float StickThreshold = 0.5f;  // スティックをこれ以上倒したら方向に入れたことにする
    const float RepeatDelay = 0.35f;    // 倒し続けたとき、繰り返し始めるまでの秒数
    const float RepeatInterval = 0.09f; // 繰り返しの間隔（秒）

    // パッドごとの方向の状態
    class DirState
    {
        public int Held = -1;       // 今入れている方向（-1 = なし）
        public int Fired = -1;      // このフレームに出た方向（-1 = なし）
        public float NextRepeat;    // 次に繰り返す時刻
    }

    static readonly Dictionary<int, DirState> dirStates = new Dictionary<int, DirState>();
    static int updatedFrame = -1;

    // ★案内の切り替え（ゲーム全体。ここだけ変えればよい）
    //   true  … いつも Xbox のコントローラー用の案内にする（Mac・コントローラーで遊んでもらうとき）
    //   false … キーボード用の案内にする。最後に触ったのがコントローラーなら、コントローラー用に変わる（Web 版）
    // 案内の文を新しく足すときは、KeyHintText か ShowPadLabels で両方の文を用意すること
    public static readonly bool AlwaysPadLabels = true;

    // 画面のキーの案内をパッドのボタンの名前にするか（AlwaysPadLabels。そうでなければ、最後に触ったのがパッド。パッドが外れたら戻す）
    public static bool ShowPadLabels => AlwaysPadLabels || lastUsedPad;
    static bool lastUsedPad;

    // 席 slot の案内をパッドのボタンの名前にするか。席ごとのパッドを使うとき（合戦将棋型の 2人で対戦）は、その席のパッドがつながっているときだけ。つながっていない席はキーボードで遊ぶ
    public static bool ShowPadLabelsFor(int slot) => ShowPadLabels && (slot < 0 || Has(slot));

    // このフレームにパッドのボタンか方向を入れたか（PadInputUpdater が UI の選択を外すのに使う）
    public static bool UsedThisFrame { get; private set; }

    // つないでいるパッドの数
    public static int Count => Gamepad.all.Count;

    // slot のパッドがつながっているか（-1 はどれか 1 つでも）
    public static bool Has(int slot) => slot < 0 ? Gamepad.all.Count > 0 : slot < Gamepad.all.Count;

    // slot 番目のパッド（なければ null）
    static Gamepad PadAt(int slot)
    {
        var all = Gamepad.all;
        return slot >= 0 && slot < all.Count ? all[slot] : null;
    }

    // ------------------------------------------------------------
    //  毎フレームの更新
    // ------------------------------------------------------------

    // このフレームの状態を作る（PadInputUpdater が毎フレームの頭で呼ぶ。読む側から先に呼ばれてもよい）
    public static void Refresh()
    {
        if (updatedFrame == Time.frameCount) return;
        updatedFrame = Time.frameCount;

        bool padUsed = false;
        float now = Time.unscaledTime;
        var all = Gamepad.all;
        for (int i = 0; i < all.Count; i++)
        {
            Gamepad pad = all[i];
            if (!dirStates.TryGetValue(pad.deviceId, out DirState st))
            {
                st = new DirState();
                dirStates[pad.deviceId] = st;
            }
            int dir = ReadDir(pad);
            st.Fired = -1;
            if (dir != st.Held)
            {
                st.Held = dir;
                if (dir >= 0)
                {
                    st.Fired = dir;
                    st.NextRepeat = now + RepeatDelay;
                }
            }
            else if (dir >= 0 && now >= st.NextRepeat)
            {
                st.Fired = dir;
                st.NextRepeat = now + RepeatInterval;
            }
            if (st.Fired >= 0 || AnyButtonPressed(pad)) padUsed = true;
        }

        UsedThisFrame = padUsed;
        if (padUsed) lastUsedPad = true;
        else if (lastUsedPad && (all.Count == 0 || KeyboardOrMouseUsed())) lastUsedPad = false;
    }

    // 十字キー・左スティックの方向（上下左右のうち強いほう。入れていなければ -1）
    static int ReadDir(Gamepad pad)
    {
        if (pad.dpad.up.isPressed) return (int)Dir.Up;
        if (pad.dpad.down.isPressed) return (int)Dir.Down;
        if (pad.dpad.left.isPressed) return (int)Dir.Left;
        if (pad.dpad.right.isPressed) return (int)Dir.Right;
        Vector2 v = pad.leftStick.ReadValue();
        if (Mathf.Abs(v.y) >= Mathf.Abs(v.x))
        {
            if (v.y >= StickThreshold) return (int)Dir.Up;
            if (v.y <= -StickThreshold) return (int)Dir.Down;
        }
        else
        {
            if (v.x >= StickThreshold) return (int)Dir.Right;
            if (v.x <= -StickThreshold) return (int)Dir.Left;
        }
        return -1;
    }

    static bool AnyButtonPressed(Gamepad pad)
    {
        for (int b = 0; b <= (int)Button.Menu; b++)
        {
            ButtonControl c = Control(pad, (Button)b);
            if (c != null && c.wasPressedThisFrame) return true;
        }
        return false;
    }

    static bool KeyboardOrMouseUsed()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.anyKey.wasPressedThisFrame) return true;
        Mouse m = Mouse.current;
        return m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame);
    }

    static ButtonControl Control(Gamepad pad, Button b)
    {
        switch (b)
        {
            case Button.A: return pad.buttonSouth;
            case Button.B: return pad.buttonEast;
            case Button.X: return pad.buttonWest;
            case Button.Y: return pad.buttonNorth;
            case Button.LB: return pad.leftShoulder;
            case Button.RB: return pad.rightShoulder;
            case Button.LT: return pad.leftTrigger;
            case Button.RT: return pad.rightTrigger;
            case Button.View: return pad.selectButton;
            case Button.Menu: return pad.startButton;
        }
        return null;
    }

    // ------------------------------------------------------------
    //  読む
    // ------------------------------------------------------------

    // ボタン b がこのフレームに押されたか（slot = -1 はどのパッドでも）
    public static bool Pressed(Button b, int slot = -1)
    {
        Refresh();
        if (slot >= 0)
        {
            Gamepad pad = PadAt(slot);
            return pad != null && Control(pad, b).wasPressedThisFrame;
        }
        var all = Gamepad.all;
        for (int i = 0; i < all.Count; i++)
        {
            if (Control(all[i], b).wasPressedThisFrame) return true;
        }
        return false;
    }

    // ボタン b を押しているか（slot = -1 はどのパッドでも）
    public static bool Held(Button b, int slot = -1)
    {
        if (slot >= 0)
        {
            Gamepad pad = PadAt(slot);
            return pad != null && Control(pad, b).isPressed;
        }
        var all = Gamepad.all;
        for (int i = 0; i < all.Count; i++)
        {
            if (Control(all[i], b).isPressed) return true;
        }
        return false;
    }

    // 方向 d がこのフレームに入った（または繰り返した）か（slot = -1 はどのパッドでも）
    public static bool Pressed(Dir d, int slot = -1)
    {
        Refresh();
        if (slot >= 0)
        {
            Gamepad pad = PadAt(slot);
            return pad != null && dirStates.TryGetValue(pad.deviceId, out DirState st) && st.Fired == (int)d;
        }
        var all = Gamepad.all;
        for (int i = 0; i < all.Count; i++)
        {
            if (dirStates.TryGetValue(all[i].deviceId, out DirState st) && st.Fired == (int)d) return true;
        }
        return false;
    }

    // 方向のどれかがこのフレームに入ったか
    public static bool AnyDir(int slot = -1)
    {
        return Pressed(Dir.Up, slot) || Pressed(Dir.Down, slot) || Pressed(Dir.Left, slot) || Pressed(Dir.Right, slot);
    }

    // ボタンのどれかがこのフレームに押されたか
    public static bool AnyButton(int slot = -1)
    {
        for (int b = 0; b <= (int)Button.Menu; b++)
        {
            if (Pressed((Button)b, slot)) return true;
        }
        return false;
    }

    // 右スティックの上下（スクロール用。-1〜1）
    public static float RightStickY(int slot = -1)
    {
        if (slot >= 0)
        {
            Gamepad pad = PadAt(slot);
            return pad != null ? DeadZone(pad.rightStick.ReadValue().y) : 0f;
        }
        float y = 0f;
        var all = Gamepad.all;
        for (int i = 0; i < all.Count; i++)
        {
            float v = DeadZone(all[i].rightStick.ReadValue().y);
            if (Mathf.Abs(v) > Mathf.Abs(y)) y = v;
        }
        return y;
    }

    // 十字キー・左スティックの上下を押し続けているか（スクロール用。上 +1・下 -1）
    public static float HeldVertical(int slot = -1)
    {
        Refresh();
        if (slot >= 0)
        {
            Gamepad pad = PadAt(slot);
            return pad != null && dirStates.TryGetValue(pad.deviceId, out DirState st) ? VerticalOf(st.Held) : 0f;
        }
        var all = Gamepad.all;
        for (int i = 0; i < all.Count; i++)
        {
            if (dirStates.TryGetValue(all[i].deviceId, out DirState st) && st.Held >= 0)
            {
                float v = VerticalOf(st.Held);
                if (v != 0f) return v;
            }
        }
        return 0f;
    }

    static float VerticalOf(int dir) => dir == (int)Dir.Up ? 1f : dir == (int)Dir.Down ? -1f : 0f;

    // 十字キー・左スティックを今倒している方向（斜めを含む 8 方向。x = 右 +1・左 -1、y = 上 +1・下 -1。倒していなければ (0, 0)）。
    // 繰り返しはしない（押し続けている間ずっと返す）。討伐任務の王将の直接操作・カーソルに使う。
    // 十字キーは押しているボタンをそのまま合わせ、スティックは 45° ごとの 8 つの向きに丸める（slot = -1 はどれか 1 つのパッド）
    public static Vector2Int HeldDir8(int slot = -1)
    {
        if (slot >= 0) return Dir8Of(PadAt(slot));
        var all = Gamepad.all;
        for (int i = 0; i < all.Count; i++)
        {
            Vector2Int d = Dir8Of(all[i]);
            if (d != Vector2Int.zero) return d;
        }
        return Vector2Int.zero;
    }

    static Vector2Int Dir8Of(Gamepad pad)
    {
        if (pad == null) return Vector2Int.zero;
        int x = (pad.dpad.right.isPressed ? 1 : 0) - (pad.dpad.left.isPressed ? 1 : 0);
        int y = (pad.dpad.up.isPressed ? 1 : 0) - (pad.dpad.down.isPressed ? 1 : 0);
        if (x != 0 || y != 0) return new Vector2Int(x, y);
        Vector2 v = pad.leftStick.ReadValue();
        if (v.sqrMagnitude < StickThreshold * StickThreshold) return Vector2Int.zero;
        // 45° ごとの向き（0 = 右、1 = 右上、2 = 上 …）
        int sector = Mathf.RoundToInt(Mathf.Atan2(v.y, v.x) / (Mathf.PI / 4f));
        sector = ((sector % 8) + 8) % 8;
        return Dir8Table[sector];
    }

    static readonly Vector2Int[] Dir8Table =
    {
        new Vector2Int(1, 0), new Vector2Int(1, 1), new Vector2Int(0, 1), new Vector2Int(-1, 1),
        new Vector2Int(-1, 0), new Vector2Int(-1, -1), new Vector2Int(0, -1), new Vector2Int(1, -1),
    };

    static float DeadZone(float v) => Mathf.Abs(v) < 0.25f ? 0f : v;

    // ------------------------------------------------------------
    //  メニュー画面の共通の操作（キーボードの代わり。キーボードの判定とは別に足して使う）
    //  決定 A・戻る B（Menu はルール説明を開く。対局中は一時停止。RulesOverlayView）
    // ------------------------------------------------------------
    public static bool MenuUp => Pressed(Dir.Up);
    public static bool MenuDown => Pressed(Dir.Down);
    public static bool MenuLeft => Pressed(Dir.Left) || Pressed(Button.LB);
    public static bool MenuRight => Pressed(Dir.Right) || Pressed(Button.RB);
    public static bool MenuOk => Pressed(Button.A);
    public static bool MenuBack => Pressed(Button.B);

    // ------------------------------------------------------------
    //  表示名
    // ------------------------------------------------------------
    public static string Name(Button b)
    {
        switch (b)
        {
            case Button.View: return "View";
            case Button.Menu: return "Menu";
            default: return b.ToString();
        }
    }

    public const string DirName = "十字キー";
}

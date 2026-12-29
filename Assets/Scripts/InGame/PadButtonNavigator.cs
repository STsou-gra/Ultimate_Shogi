using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// マウスで押す作りの画面（結果画面・討伐任務の駒の編成など）を、パッドで操作できるようにする部品。
//  ・十字キー・左スティックで、画面に出ていて押せるボタンを選ぶ（押した向きでいちばん近いボタンへ移る）
//  ・A で選んでいるボタンを押す
//  ・選んでいるボタンは少し大きくして見せる（UseFrame なら、大きくせずにボタンを囲む白い枠を出す。盤のマスのように隙間なく並ぶボタン用）
//  ・UseKeyboard なら、キーボードの矢印・W A S D で選び、Enter・F で押す（編成の画面）
//  ・FollowPointer で登録したボタンは、マウスを乗せても選ぶ（カーソルを 1 つにする）。OnFocusChanged で、選んでいるボタンに合わせて説明などを変える
//  ・最初に十字キーか A を押したときに、FirstFocus のボタン（なければいちばん上の、同じ高さなら左のボタン）を選ぶ
// EventSystem の選択は使わない（UI の入力モジュールの「決定」と二重に押されないように）。
// 置き方：画面のスクリプトの Start（Awake）で gameObject.AddComponent<PadButtonNavigator>()（KifuGameOverPanel・FormationView）
public class PadButtonNavigator : MonoBehaviour
{
    const float FocusScale = 1.08f;
    const float FrameWidth = 5f;   // 枠の太さ
    const float FrameGap = 3f;     // ボタンの外側にあける幅

    // 囲む枠にするか（false はボタンを大きくする）
    public bool UseFrame;

    // 最初に選ぶボタン（null を返したら、いちばん上のボタン）
    public Func<Button> FirstFocus;

    // A で押す前に呼ぶ。true を返したら、ボタンの onClick は呼ばない（画面の側でパッド用の動きをするとき）
    public Func<Button, bool> OnPress;

    // キーボードでも動かすか
    public bool UseKeyboard;

    // true を返している間は何もしない（ポップアップを開いている間など）
    public Func<bool> Blocked;

    // 選んでいるボタンが変わったとき（null もある）
    public Action<Button> OnFocusChanged;

    // 囲む枠の色（ボタンごとに変えるときは FrameColorOf）と、枠の内側の辺がボタンの端からどれだけ外か（負なら内側にかかる）
    public Color FrameColor = Color.white;
    public Func<Button, Color> FrameColorOf;
    public float FrameGapWidth = FrameGap;

    // 今選んでいるボタン（まだ選んでいなければ null）
    public Button Focused => focused;

    private Button focused;
    private Vector3 focusedBaseScale = Vector3.one;
    private RectTransform frame;
    private Image[] frameEdges;
    private readonly List<Button> buttons = new List<Button>();

    void Update()
    {
        if (focused != null && !Usable(focused)) SetFocus(null); // 選んでいたボタンが消えた・押せなくなった
        PulseFrame();
        if (RulesOverlayView.IsBlockingInput || (Blocked != null && Blocked())) return;
        Keyboard k = UseKeyboard ? Keyboard.current : null;
        bool up = PadInput.Pressed(PadInput.Dir.Up) || Down(k, Key.UpArrow, Key.W), down = PadInput.Pressed(PadInput.Dir.Down) || Down(k, Key.DownArrow, Key.S);
        bool left = PadInput.Pressed(PadInput.Dir.Left) || Down(k, Key.LeftArrow, Key.A), right = PadInput.Pressed(PadInput.Dir.Right) || Down(k, Key.RightArrow, Key.D);
        bool ok = PadInput.Pressed(PadInput.Button.A) || Down(k, Key.Enter, Key.F) || Down(k, Key.NumpadEnter, Key.NumpadEnter);
        if (!up && !down && !left && !right && !ok) return;

        CollectButtons();
        if (focused == null)
        {
            // まだ選んでいない：最初の入力ではボタンを選ぶだけ（押さない）
            Button first = FirstFocus != null ? FirstFocus() : null;
            SetFocus(Usable(first) ? first : FirstButton());
            return;
        }

        if (ok)
        {
            Button b = focused;
            if (OnPress != null && OnPress(b)) return;
            b.onClick.Invoke();
            return;
        }
        Vector2 dir = up ? Vector2.up : down ? Vector2.down : left ? Vector2.left : Vector2.right;
        Button next = Nearest(focused, dir);
        if (next != null) SetFocus(next);
    }

    static bool Down(Keyboard k, Key a, Key b) => k != null && (k[a].wasPressedThisFrame || k[b].wasPressedThisFrame);

    // 画面の側がカーソルを決めたときの、マウスの位置。ここから動くまでは、マウスの下のボタンを選ばない
    // （画面が開いたときに、置いたままのマウスにカーソルを取られないように）
    Vector2 restPointer;

    static Vector2 PointerPosition => Pointer.current != null ? Pointer.current.position.ReadValue() : Vector2.zero;

    // マウスを乗せたときに選ぶボタンにする（押せないボタンは選ばない）
    public void FollowPointer(Button b)
    {
        if (b == null) return;
        EventTrigger trigger = b.gameObject.GetComponent<EventTrigger>();
        if (trigger == null) trigger = b.gameObject.AddComponent<EventTrigger>();
        EventTrigger.Entry entry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        entry.callback.AddListener(_ =>
        {
            if (PointerPosition == restPointer) return;
            if (enabled && Usable(b) && (Blocked == null || !Blocked())) SetFocus(b);
        });
        trigger.triggers.Add(entry);
    }

    // 画面の側から選ぶボタンを決める（ページを切り替えたときなど。null で選ぶのをやめる）
    public void Focus(Button b)
    {
        restPointer = PointerPosition;
        SetFocus(Usable(b) ? b : null);
    }

    void OnDisable()
    {
        SetFocus(null);
    }

    void OnDestroy()
    {
        if (frame != null) Destroy(frame.gameObject);
    }

    static bool Usable(Button b)
    {
        return b != null && b.isActiveAndEnabled && b.interactable && b.gameObject.activeInHierarchy;
    }

    void CollectButtons()
    {
        buttons.Clear();
        foreach (Button b in FindObjectsByType<Button>(FindObjectsSortMode.None))
        {
            if (Usable(b)) buttons.Add(b);
        }
    }

    static Vector2 ScreenPos(Button b)
    {
        RectTransform rt = b.transform as RectTransform;
        if (rt == null) return b.transform.position;
        Vector3[] corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        Vector3 center = (corners[0] + corners[2]) * 0.5f;
        Canvas canvas = b.GetComponentInParent<Canvas>();
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return RectTransformUtility.WorldToScreenPoint(cam, center);
    }

    // いちばん上の（同じ高さなら左の）ボタン
    Button FirstButton()
    {
        Button best = null;
        Vector2 bestPos = Vector2.zero;
        foreach (Button b in buttons)
        {
            Vector2 p = ScreenPos(b);
            if (best == null || p.y > bestPos.y + 1f || (Mathf.Abs(p.y - bestPos.y) <= 1f && p.x < bestPos.x))
            {
                best = b;
                bestPos = p;
            }
        }
        return best;
    }

    // from から dir の向きにあるボタンのうち、いちばん近いもの（向きから外れているものほど遠いとみなす）
    Button Nearest(Button from, Vector2 dir)
    {
        Vector2 origin = ScreenPos(from);
        Button best = null;
        float bestScore = float.MaxValue;
        foreach (Button b in buttons)
        {
            if (b == from) continue;
            Vector2 d = ScreenPos(b) - origin;
            float along = Vector2.Dot(d, dir);
            if (along <= 1f) continue;
            float across = Mathf.Abs(dir.x != 0f ? d.y : d.x);
            float score = along + across * 2f;
            if (score < bestScore)
            {
                bestScore = score;
                best = b;
            }
        }
        return best;
    }

    void SetFocus(Button b)
    {
        if (focused == b) return;
        if (focused != null && !UseFrame) focused.transform.localScale = focusedBaseScale;
        focused = b;
        if (focused != null && !UseFrame)
        {
            focusedBaseScale = focused.transform.localScale;
            focused.transform.localScale = focusedBaseScale * FocusScale;
        }
        if (UseFrame) PlaceFrame();
        OnFocusChanged?.Invoke(focused);
    }

    // ------------------------------------------------------------
    //  囲む枠（UseFrame）
    // ------------------------------------------------------------

    // 選んでいるボタンの子にして、ボタンの外側を囲む（ボタンと一緒に動く・隠れる）
    void PlaceFrame()
    {
        if (focused == null)
        {
            if (frame != null) frame.gameObject.SetActive(false);
            return;
        }
        if (frame == null) BuildFrame();
        frame.SetParent(focused.transform, false);
        frame.SetAsLastSibling();
        frame.anchorMin = Vector2.zero;
        frame.anchorMax = Vector2.one;
        float outside = FrameGapWidth + FrameWidth;
        frame.offsetMin = new Vector2(-outside, -outside);
        frame.offsetMax = new Vector2(outside, outside);
        frame.localScale = Vector3.one;
        frame.gameObject.SetActive(true);
    }

    void BuildFrame()
    {
        GameObject obj = new GameObject("PadFocusFrame", typeof(RectTransform), typeof(LayoutElement));
        obj.GetComponent<LayoutElement>().ignoreLayout = true; // ボタンにレイアウトの部品があっても並べられない
        frame = (RectTransform)obj.transform;
        frameEdges = new Image[4];
        // 上・下・左・右の辺
        Vector2[] min = { new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(1f, 0f) };
        Vector2[] max = { new Vector2(1f, 1f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
        for (int i = 0; i < 4; i++)
        {
            GameObject edge = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            RectTransform rt = (RectTransform)edge.transform;
            rt.SetParent(frame, false);
            rt.anchorMin = min[i];
            rt.anchorMax = max[i];
            bool horizontal = i < 2;
            rt.pivot = new Vector2(i == 3 ? 1f : 0f, i == 0 ? 1f : 0f);
            rt.sizeDelta = horizontal ? new Vector2(0f, FrameWidth) : new Vector2(FrameWidth, 0f);
            rt.anchoredPosition = Vector2.zero;
            Image img = edge.GetComponent<Image>();
            img.raycastTarget = false; // マウスのクリックを邪魔しない
            img.color = Color.white;
            frameEdges[i] = img;
        }
    }

    // 枠をゆっくり明滅させる（ほかの黄色・赤の強調と見分けやすいように白）
    void PulseFrame()
    {
        if (frameEdges == null || frame == null || !frame.gameObject.activeSelf) return;
        float a = 0.65f + 0.35f * Mathf.PingPong(Time.unscaledTime / 0.45f, 1f);
        Color c = FrameColorOf != null && focused != null ? FrameColorOf(focused) : FrameColor;
        foreach (Image img in frameEdges) img.color = RuntimeUi.WithAlpha(c, a);
    }
}

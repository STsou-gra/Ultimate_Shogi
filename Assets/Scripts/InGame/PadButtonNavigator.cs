using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// マウスで押す作りの画面（結果画面など）を、パッドで操作できるようにする部品。
//  ・十字キー・左スティックで、画面に出ていて押せるボタンを選ぶ（押した向きでいちばん近いボタンへ移る）
//  ・A で選んでいるボタンを押す
//  ・選んでいるボタンは少し大きくして見せる。最初に十字キーか A を押したときに、いちばん上（同じ高さなら左）のボタンを選ぶ
// EventSystem の選択は使わない（UI の入力モジュールの「決定」と二重に押されないように）。
// 置き方：画面のスクリプトの Start で gameObject.AddComponent<PadButtonNavigator>()（KifuGameOverPanel）
public class PadButtonNavigator : MonoBehaviour
{
    const float FocusScale = 1.08f;

    private Button focused;
    private Vector3 focusedBaseScale = Vector3.one;
    private readonly List<Button> buttons = new List<Button>();

    void Update()
    {
        if (RulesOverlayView.IsBlockingInput) return;
        bool up = PadInput.Pressed(PadInput.Dir.Up), down = PadInput.Pressed(PadInput.Dir.Down);
        bool left = PadInput.Pressed(PadInput.Dir.Left), right = PadInput.Pressed(PadInput.Dir.Right);
        bool ok = PadInput.Pressed(PadInput.Button.A);
        if (!up && !down && !left && !right && !ok)
        {
            if (focused != null && !Usable(focused)) SetFocus(null); // 選んでいたボタンが消えた・押せなくなった
            return;
        }

        CollectButtons();
        if (focused == null || !Usable(focused))
        {
            // まだ選んでいない：最初の入力ではボタンを選ぶだけ（押さない）
            SetFocus(FirstButton());
            return;
        }

        if (ok)
        {
            Button b = focused;
            b.onClick.Invoke();
            return;
        }
        Vector2 dir = up ? Vector2.up : down ? Vector2.down : left ? Vector2.left : Vector2.right;
        Button next = Nearest(focused, dir);
        if (next != null) SetFocus(next);
    }

    void OnDisable()
    {
        SetFocus(null);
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
        if (focused != null) focused.transform.localScale = focusedBaseScale;
        focused = b;
        if (focused != null)
        {
            focusedBaseScale = focused.transform.localScale;
            focused.transform.localScale = focusedBaseScale * FocusScale;
        }
    }
}

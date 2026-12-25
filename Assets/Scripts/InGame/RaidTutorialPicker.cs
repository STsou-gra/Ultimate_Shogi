using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 討伐任務のチュートリアルの、型（合戦将棋型・本将棋型）を選ぶ小さな画面。
// ボス選択の画面（BossSelectView）の「チュートリアル」で重ねて出す。実行時に作る（シーンに部品は置かない）。
// 操作：マウス、またはキーボード（← → で選ぶ・Enter で決定・Esc で戻る）、パッド（十字キー・スティックで選んで A、B で戻る）
public class RaidTutorialPicker : MonoBehaviour
{
    // 選べる型 1 つ
    public class Choice
    {
        public BossDef Boss;    // チュートリアルで戦うボス（赤鬼王・棋士）
        public string Title;    // 型の名前
        public string Bosses;   // この型で戦うボスの名前
        public string Text;     // 説明
    }

    IReadOnlyList<Choice> choices;
    Action<BossDef> onPick;
    Action onCancel;
    readonly List<Button> buttons = new List<Button>();
    int focus;
    int openedFrame;
    bool done;

    // 型を選ぶ画面を出す。決めたら onPick(戦うボス)、戻ったら onCancel
    public static RaidTutorialPicker Open(IReadOnlyList<Choice> choices, int focus, Action<BossDef> onPick, Action onCancel)
    {
        RuntimeUi.EnsureEventSystem();
        Canvas canvas = RuntimeUi.CreateCanvas("RaidTutorialPicker", null, 50);
        RaidTutorialPicker p = canvas.gameObject.AddComponent<RaidTutorialPicker>();
        p.choices = choices;
        p.focus = Mathf.Clamp(focus, 0, choices.Count - 1);
        p.onPick = onPick;
        p.onCancel = onCancel;
        p.Build(canvas.transform);
        return p;
    }

    void Build(Transform root)
    {
        openedFrame = Time.frameCount;
        TMP_FontAsset font = RuntimeUi.LoadFont();
        TMP_FontAsset display = RuntimeUi.LoadDisplayFont();

        Image dim = RuntimeUi.CreatePanel("Dim", root, RuntimeUi.DimColor, false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);

        Image box = RuntimeUi.CreatePanel("Box", root, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1320f, 720f));

        TextMeshProUGUI title = RuntimeUi.CreateText("Title", box.transform, "チュートリアル：どちらを練習する？", 52f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.Center, display);
        RuntimeUi.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 40f), new Vector2(1240f, 80f));

        const float w = 580f, gap = 40f;
        for (int i = 0; i < choices.Count; i++)
        {
            Choice c = choices[i];
            int index = i;
            Button b = RuntimeUi.CreateButton($"Choice_{i}", box.transform, RuntimeUi.GrayButton, c.Title, 64f, display, out TextMeshProUGUI label);
            RuntimeUi.Place(label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 28f), new Vector2(w - 40f, 90f));
            // 説明と戦うボスは、読みやすい書体で型の名前の下に
            TextMeshProUGUI text = RuntimeUi.CreateText("Text", b.transform, $"{c.Text}\n<size=74%>戦うボス：{c.Bosses}</size>", 35f, Color.white, TextAlignmentOptions.Center, font);
            text.lineSpacing = 14f;
            text.raycastTarget = false;
            RuntimeUi.Place(text.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 125f), new Vector2(w - 20f, 215f));
            RectTransform rt = (RectTransform)b.transform;
            RuntimeUi.Place(rt, new Vector2(0.5f, 1f), new Vector2(0f, 160f), new Vector2(w, 360f));
            rt.anchoredPosition = new Vector2((i - (choices.Count - 1) / 2f) * (w + gap), rt.anchoredPosition.y); // Place は中央の基準では横のずらしを入れない
            b.onClick.AddListener(() => Pick(index));
            HoverFocus(b, index);
            buttons.Add(b);
        }

        Button back = RuntimeUi.CreateButton("Back", box.transform, RuntimeUi.GrayButton, "◀ ボス選択に戻る", 28f, font, out _);
        RuntimeUi.Place((RectTransform)back.transform, new Vector2(0.5f, 0f), new Vector2(0f, 88f), new Vector2(360f, 64f));
        back.onClick.AddListener(Cancel);

        string keys = PadInput.ShowPadLabelsFor(-1) ? "十字キーで選んで A で決定 ／ B で戻る" : "← → で選んで Enter で決定 ／ Esc で戻る（マウスでも選べます）";
        TextMeshProUGUI help = RuntimeUi.CreateText("Help", box.transform, keys, 26f, RuntimeUi.WithAlpha(Color.white, 0.7f), TextAlignmentOptions.Center, font);
        RuntimeUi.Place(help.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(1200f, 40f));
        Refresh();
    }

    // マウスを乗せたら、その型を選んでいる状態にする
    void HoverFocus(Button b, int index)
    {
        UnityEngine.EventSystems.EventTrigger t = b.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        UnityEngine.EventSystems.EventTrigger.Entry e = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
        e.callback.AddListener(_ =>
        {
            focus = index;
            Refresh();
        });
        t.triggers.Add(e);
    }

    void Refresh()
    {
        for (int i = 0; i < buttons.Count; i++) RuntimeUi.PaintChoice(buttons[i], i == focus, i == focus);
    }

    void Update()
    {
        if (done || Time.frameCount == openedFrame) return; // 開いたキー（Enter・A）を決定として読まない
        Keyboard k = Keyboard.current;
        int n = choices.Count;
        bool left = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuLeft || PadInput.MenuUp;
        bool right = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuRight || PadInput.MenuDown;
        if (left) { focus = (focus + n - 1) % n; Refresh(); }
        if (right) { focus = (focus + 1) % n; Refresh(); }
        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame)) || PadInput.MenuOk) Pick(focus);
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack) Cancel();
    }

    void Pick(int index)
    {
        if (done) return;
        done = true;
        RuntimeUi.ClearUiSelection();
        Destroy(gameObject);
        onPick?.Invoke(choices[index].Boss);
    }

    void Cancel()
    {
        if (done) return;
        done = true;
        RuntimeUi.ClearUiSelection();
        Destroy(gameObject);
        onCancel?.Invoke();
    }
}

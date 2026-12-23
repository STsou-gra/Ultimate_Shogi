using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// ボスの難易度を選ぶ小さな画面（NORMAL・HARD・EX-HARD。KishiLevels）。
// ボス選択の画面（BossSelectView）でボスを選んだあとに重ねて出す。説明は BossDefs.LevelLines。
// 難易度で名前の変わるボス（赤鬼王・要塞）は、選んでいる難易度の名前を見出しに出す。
// 実行時に作る（シーンに部品は置かない）。前に選んだ難易度（MatchSetup.LevelOf）から始め、決めたら覚える（MatchSetup.SetLevel）。
// 操作：マウス、またはキーボード（← → ↑ ↓・A D W S で選ぶ・Enter で決定・Esc で戻る）、パッド（十字キー・スティックで選んで A、B で戻る）
public class KishiLevelPicker : MonoBehaviour
{
    static readonly Color[] LevelColors = { RuntimeUi.Hex(0x2e7d32), RuntimeUi.Hex(0xe65100), RuntimeUi.Hex(0x6a1b9a) };

    BossDef boss;
    Action<int> onPick;
    Action onCancel;
    Button[] buttons;
    TextMeshProUGUI title;
    TextMeshProUGUI detail;
    Image art;   // 選んでいる難易度のボスの絵（盤上の絵のない棋士は null）
    int focus;
    int openedFrame;
    bool done;

    // 難易度を選ぶ画面を出す。決めたら onPick(難易度)、戻ったら onCancel
    public static KishiLevelPicker Open(BossDef boss, Action<int> onPick, Action onCancel)
    {
        RuntimeUi.EnsureEventSystem();
        Canvas canvas = RuntimeUi.CreateCanvas("KishiLevelPicker", null, 50);
        KishiLevelPicker p = canvas.gameObject.AddComponent<KishiLevelPicker>();
        p.boss = boss;
        p.onPick = onPick;
        p.onCancel = onCancel;
        p.Build(canvas.transform);
        return p;
    }

    void Build(Transform root)
    {
        openedFrame = Time.frameCount;
        focus = MatchSetup.LevelOf(boss);
        TMP_FontAsset font = RuntimeUi.LoadFont();

        Image dim = RuntimeUi.CreatePanel("Dim", root, RuntimeUi.DimColor, false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);

        Image box = RuntimeUi.CreatePanel("Box", root, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1320f, 700f));

        title = RuntimeUi.CreateText("Title", box.transform, "", 56f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.Center, RuntimeUi.LoadDisplayFont());
        RuntimeUi.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 40f), new Vector2(1200f, 80f));

        buttons = new Button[KishiLevels.Count];
        float w = 360f, gap = 40f;
        for (int i = 0; i < KishiLevels.Count; i++)
        {
            int level = i;
            Button b = RuntimeUi.CreateButton($"Level_{i}", box.transform, RuntimeUi.GrayButton, KishiLevels.Label(i), 60f, font, out _);
            RectTransform rt = (RectTransform)b.transform;
            RuntimeUi.Place(rt, new Vector2(0.5f, 1f), new Vector2(0f, 160f), new Vector2(w, 130f));
            rt.anchoredPosition = new Vector2((i - 1) * (w + gap), rt.anchoredPosition.y); // Place は中央の基準では横のずらしを入れないので、ここで横に並べる
            b.onClick.AddListener(() => Pick(level));
            HoverFocus(b, level);
            buttons[i] = b;
        }

        detail = RuntimeUi.CreateText("Detail", box.transform, "", 34f, Color.white, TextAlignmentOptions.Top, font);
        RuntimeUi.Place(detail.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 330f), new Vector2(1160f, 230f));

        if (!boss.IsShogiBoss)
        {
            art = RuntimeUi.CreatePanel("Art", box.transform, Color.white, false);
            art.preserveAspect = true;
            art.raycastTarget = false;
            RuntimeUi.Place(art.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 320f), new Vector2(240f, 260f));
            art.rectTransform.anchoredPosition = new Vector2(-490f, art.rectTransform.anchoredPosition.y);
            // 説明は絵の右に寄せる
            detail.rectTransform.sizeDelta = new Vector2(940f, detail.rectTransform.sizeDelta.y);
            detail.rectTransform.anchoredPosition = new Vector2(120f, detail.rectTransform.anchoredPosition.y);
        }

        string keys = PadInput.ShowPadLabelsFor(-1) ? "十字キーで選んで A で決定 ／ B で戻る" : "← → で選んで Enter で決定 ／ Esc で戻る（マウスでも選べます）";
        TextMeshProUGUI help = RuntimeUi.CreateText("Help", box.transform, keys, 26f, RuntimeUi.WithAlpha(Color.white, 0.7f), TextAlignmentOptions.Center, font);
        RuntimeUi.Place(help.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(1200f, 40f));
        Refresh();
    }

    // マウスを乗せたら、その難易度の説明を出す
    void HoverFocus(Button b, int level)
    {
        UnityEngine.EventSystems.EventTrigger t = b.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
        UnityEngine.EventSystems.EventTrigger.Entry e = new UnityEngine.EventSystems.EventTrigger.Entry { eventID = UnityEngine.EventSystems.EventTriggerType.PointerEnter };
        e.callback.AddListener(_ =>
        {
            focus = level;
            Refresh();
        });
        t.triggers.Add(e);
    }

    void Refresh()
    {
        for (int i = 0; i < buttons.Length; i++) RuntimeUi.PaintChoice(buttons[i], i == focus, i == focus);
        BossDef def = BossDefs.OfLevel(boss, focus);
        title.text = $"{def.Name}戦の難易度を選ぶ";
        if (art != null) art.sprite = MagicSprites.BossSprite(def.Id);
        string head = $"<color=#{ColorUtility.ToHtmlStringRGB(LevelColors[focus])}>■</color> {KishiLevels.Label(focus)}";
        detail.text = head + "\n" + string.Join("\n", BossDefs.LevelLines(boss, focus));
    }

    void Update()
    {
        if (done || Time.frameCount == openedFrame) return; // 開いたキー（Enter・A）を決定として読まない
        Keyboard k = Keyboard.current;
        int n = KishiLevels.Count;
        bool left = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuLeft || PadInput.MenuUp;
        bool right = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuRight || PadInput.MenuDown;
        if (left) { focus = (focus + n - 1) % n; Refresh(); }
        if (right) { focus = (focus + 1) % n; Refresh(); }
        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame)) || PadInput.MenuOk) Pick(focus);
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack) Cancel();
    }

    void Pick(int level)
    {
        if (done) return;
        done = true;
        MatchSetup.SetLevel(boss, level);
        RuntimeUi.ClearUiSelection();
        Destroy(gameObject);
        onPick?.Invoke(KishiLevels.Clamp(level));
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

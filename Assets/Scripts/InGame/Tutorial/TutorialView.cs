using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// チュートリアルの画面。見せるのと、押されたことを伝えるだけ（進め方は TutorialDirector）。
//  ・説明ページ … 画面中央。→・F・Enter（パッド A）で次へ、← で前へ。開いている間、対局は止まる
//  ・選択メニュー … 章の選択・魔法の入れ替え。↑↓ で選んで F・Enter（A）で決定
//  ・吹き出し … 動かしている駒のそば。次にすること 1 つだけ。課題の始めは、画面中央に大きく出す（TutorialGuideView）
//  ・課題パネル … 右下（「基本操作方法」の上）。くわしい手順と、[T] やり直す などのボタン
//  ・「OK！」… 課題を達成したとき、画面中央に出す（TutorialOkFx）
//  ・印 … 盤のマスの枠（MarkCells）と、押すボタンの枠（MarkUi）
// シーンに部品を置かず、実行時に作る（KishiTutorialView と同じ）
public class TutorialView : MonoBehaviour
{
    public const string Accent = "#ffd54a";
    public const string Pink = "#ff80ab";
    public const string Green = "#69f0ae";

    private const int CanvasOrder = 520;     // 一時停止のメニュー（本将棋型 510・合戦将棋型 56）より手前、ルール説明（1000）より奥
    private const int CellMarkOrder = 13;    // 駒（10〜11）と RuleHintView の枠（12）より手前
    private const float NoteSeconds = 4f;

    // メニューの 1 行
    public class MenuItem
    {
        public string Label;
        public System.Action Choose;            // 決定・クリック
        public System.Action<int> Step;         // ← → （-1・+1。魔法の入れ替え。なければ null）
    }

    // 課題パネルのボタン。キーの名前は、キーボードかパッドの、最後に触ったほうを出す（なければ出さない）
    public class PanelButton
    {
        public string Label;
        public string Key = "";
        public string PadKey = "";
        public System.Action Press;
    }

    private GameSystem gameSystem;
    private Canvas canvas;
    private RectTransform canvasRect;

    // 説明ページ
    private GameObject modal;
    private TextMeshProUGUI modalBadge, modalTitle, modalBody, modalPage, modalFoot, modalNextLabel;
    private Button modalPrev, modalNext;
    private IReadOnlyList<TutorialPage> pages;
    private int pageIndex;
    private string pageBadge = "";
    private string pageLastLabel = "";

    // 選択メニュー
    private GameObject menu;
    private TextMeshProUGUI menuTitle, menuNote, menuFoot;
    private RectTransform menuList;
    private readonly List<Button> menuButtons = new List<Button>();
    private readonly List<TextMeshProUGUI> menuLabels = new List<TextMeshProUGUI>();
    private IReadOnlyList<MenuItem> menuItems;
    private System.Func<int, string> menuNoteOf;
    private int menuFocus;

    // 課題パネル
    private GameObject panel;
    private Image panelBand;
    private TextMeshProUGUI panelHead, panelBody, panelNote;
    private readonly List<Button> panelButtons = new List<Button>();
    private readonly List<TextMeshProUGUI> panelButtonLabels = new List<TextMeshProUGUI>();
    private bool panelWanted;
    private float noteUntil;

    // 印
    private readonly List<SpriteRenderer> cellMarks = new List<SpriteRenderer>();
    private RectTransform uiMark;
    private readonly List<Image> uiMarkSides = new List<Image>();
    private System.Func<RectTransform> uiMarkTarget;
    private static Sprite frameSprite;

    private int openedFrame = -10;
    private float pagesReadyAt;                    // 説明を開いた直後は、この時刻まで決定を読まない（攻撃の連打で、説明を読み飛ばさないように）
    private const float PagesReadyDelay = 0.5f;
    private int closedFrame = -10;

    public bool IsPageOpen => pages != null;
    public bool IsMenuOpen => menuItems != null;

    // 説明・メニューを開いているか（閉じた直後のフレームも含む。決定のキーを対局の操作として読まないように）
    public bool IsModalOpen => IsPageOpen || IsMenuOpen || Time.frameCount <= closedFrame + 1;

    // 一時停止・ルール説明・棋譜メニューを開いている間は、説明を引っ込めてキーも読まない
    bool IsCovered => gameSystem.IsPausedForTutorial || RulesOverlayView.IsBlockingInput || KifuMenuView.IsBlockingInput || SceneTransition.IsLeaving;

    public void Bind(GameSystem system)
    {
        gameSystem = system;
        RuntimeUi.EnsureEventSystem();
        canvas = RuntimeUi.CreateCanvas("TutorialCanvas", null, CanvasOrder);
        canvasRect = (RectTransform)canvas.transform;
        BuildPanel();
        BuildUiMark();
        guide = gameObject.AddComponent<TutorialGuideView>();
        guide.Bind(system, canvas);
        BuildModal();
        BuildMenu();
        okFx = gameObject.AddComponent<TutorialOkFx>();
    }

    // 課題を達成したときの「OK！」
    private TutorialOkFx okFx;
    public bool IsOkPlaying => okFx.IsPlaying;
    public void PlayOk() => okFx.Play();

    // 駒のそばの吹き出し
    private TutorialGuideView guide;
    public bool IsIntroPlaying => guide.IsIntroPlaying;
    public void PlayIntro() => guide.PlayIntro();

    void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
        ClearCellMarks();
    }

    // ------------------------------------------------------------
    //  説明ページ
    // ------------------------------------------------------------

    // list の最後のページで「次へ」（lastLabel）を押すと閉じる
    public void OpenPages(string badge, IReadOnlyList<TutorialPage> list, string lastLabel)
    {
        if (list == null || list.Count == 0) return;
        pageBadge = badge;
        pageLastLabel = lastLabel;
        pages = list;
        openedFrame = Time.frameCount;
        pagesReadyAt = Time.unscaledTime + PagesReadyDelay;
        ShowPage(0);
    }

    void ShowPage(int index)
    {
        if (pages == null || index < 0) return;
        if (index >= pages.Count)
        {
            pages = null;
            closedFrame = Time.frameCount;
            return;
        }
        pageIndex = index;
        modalBadge.text = pageBadge;
        modalTitle.text = pages[index].Title;
        modalBody.text = pages[index].Body();
        modalPage.text = pages.Count > 1 ? $"{index + 1} / {pages.Count}" : "";
        modalPrev.gameObject.SetActive(index > 0);
        modalNextLabel.text = index == pages.Count - 1 ? pageLastLabel : "次へ ▶";
        modalFoot.text = PadInput.ShowPadLabels ? "A：次へ　十字キー左：前へ" : "→：次へ　←：前へ";
    }

    void BuildModal()
    {
        TMP_FontAsset font = RuntimeUi.LoadFont();
        TMP_FontAsset display = RuntimeUi.LoadDisplayFont();
        Image dim = RuntimeUi.CreatePanel("Pages", canvas.transform, RuntimeUi.DimColor, false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);
        modal = dim.gameObject;

        Image box = RuntimeUi.CreatePanel("Box", modal.transform, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1440f, 880f));

        modalBadge = RuntimeUi.CreateText("Badge", box.transform, "", 26f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.Left, font);
        RuntimeUi.Place(modalBadge.rectTransform, new Vector2(0f, 1f), new Vector2(48f, 30f), new Vector2(1100f, 40f));
        modalTitle = RuntimeUi.CreateText("Title", box.transform, "", 50f, Color.white, TextAlignmentOptions.Left, display);
        modalTitle.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(modalTitle.rectTransform, new Vector2(0f, 1f), new Vector2(48f, 76f), new Vector2(1200f, 70f));
        modalPage = RuntimeUi.CreateText("Page", box.transform, "", 28f, RuntimeUi.WithAlpha(Color.white, 0.7f), TextAlignmentOptions.Right, font);
        RuntimeUi.Place(modalPage.rectTransform, new Vector2(1f, 1f), new Vector2(48f, 88f), new Vector2(200f, 40f));

        modalBody = RuntimeUi.CreateText("Body", box.transform, "", 32f, Color.white, TextAlignmentOptions.TopLeft, font);
        modalBody.fontStyle = FontStyles.Normal;
        modalBody.lineSpacing = 8f;
        modalBody.enableAutoSizing = true;
        modalBody.fontSizeMin = 18f;
        modalBody.fontSizeMax = 32f;
        RuntimeUi.Stretch(modalBody.rectTransform, new Vector2(48f, 150f), new Vector2(-48f, -170f));

        modalPrev = RuntimeUi.CreateButton("Prev", box.transform, RuntimeUi.GrayButton, "◀ 前へ", 32f, display, out _);
        RuntimeUi.Place((RectTransform)modalPrev.transform, new Vector2(0f, 0f), new Vector2(48f, 56f), new Vector2(240f, 72f));
        modalPrev.onClick.AddListener(() => { ShowPage(pageIndex - 1); RuntimeUi.ClearUiSelection(); });
        modalNext = RuntimeUi.CreateButton("Next", box.transform, RuntimeUi.ArcadeRed, "次へ ▶", 32f, display, out modalNextLabel);
        RuntimeUi.Place((RectTransform)modalNext.transform, new Vector2(1f, 0f), new Vector2(48f, 56f), new Vector2(380f, 72f));
        modalNext.onClick.AddListener(() => { ShowPage(pageIndex + 1); RuntimeUi.ClearUiSelection(); });

        modalFoot = RuntimeUi.CreateText("Foot", box.transform, "", 22f, RuntimeUi.WithAlpha(Color.white, 0.6f), TextAlignmentOptions.Center, font);
        modalFoot.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(modalFoot.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(900f, 34f));
        modal.SetActive(false);
    }

    // ------------------------------------------------------------
    //  選択メニュー
    // ------------------------------------------------------------

    private System.Action menuCancel; // パッドの B・Backspace（null なら閉じられないメニュー）

    // noteOf(選んでいる行) は、下に出す説明。onCancel は戻るボタン（閉じるのは呼び出し側）
    public void OpenMenu(string title, IReadOnlyList<MenuItem> items, int focus, System.Func<int, string> noteOf, System.Action onCancel = null)
    {
        menuCancel = onCancel;
        TMP_FontAsset display = RuntimeUi.LoadDisplayFont();
        menuTitle.text = title;
        menuItems = items;
        menuNoteOf = noteOf;
        openedFrame = Time.frameCount;
        while (menuButtons.Count < items.Count)
        {
            int index = menuButtons.Count;
            Button b = RuntimeUi.CreateButton("Item" + index, menuList, RuntimeUi.GrayButton, "", 30f, display, out TextMeshProUGUI label);
            b.onClick.AddListener(() =>
            {
                RuntimeUi.ClearUiSelection();
                if (menuItems == null) return;
                FocusMenu(index);
                menuItems[index].Choose?.Invoke();
            });
            menuButtons.Add(b);
            menuLabels.Add(label);
        }
        float height = Mathf.Min(78f, 560f / items.Count - 12f);
        for (int i = 0; i < menuButtons.Count; i++)
        {
            bool used = i < items.Count;
            menuButtons[i].gameObject.SetActive(used);
            if (!used) continue;
            RuntimeUi.Place((RectTransform)menuButtons[i].transform, new Vector2(0.5f, 1f), new Vector2(0f, i * (height + 12f)), new Vector2(980f, height));
        }
        FocusMenu(Mathf.Clamp(focus, 0, items.Count - 1));
    }

    public void CloseMenu()
    {
        if (menuItems == null) return;
        menuItems = null;
        closedFrame = Time.frameCount;
    }

    // 行の文を書き直す（魔法の入れ替えで、枠の中身が変わったとき）
    public void RefreshMenu()
    {
        if (menuItems == null) return;
        for (int i = 0; i < menuItems.Count; i++)
        {
            menuLabels[i].text = menuItems[i].Label;
            RuntimeUi.PaintChoice(menuButtons[i], i == menuFocus, i == menuFocus);
        }
        menuNote.text = menuNoteOf != null ? menuNoteOf(menuFocus) : "";
        bool steps = menuItems[menuFocus].Step != null;
        menuFoot.text = PadInput.ShowPadLabels
            ? "十字キー：選ぶ" + (steps ? "・入れ替える" : "") + "　　A：決定" + (menuCancel != null ? "　　B：戻る" : "")
            : "↑ ↓：選ぶ" + (steps ? "　　← →：入れ替える" : "") + "　　Enter：決定" + (menuCancel != null ? "　　Backspace：戻る" : "");
    }

    void FocusMenu(int index)
    {
        menuFocus = index;
        RefreshMenu();
    }

    void BuildMenu()
    {
        TMP_FontAsset font = RuntimeUi.LoadFont();
        TMP_FontAsset display = RuntimeUi.LoadDisplayFont();
        Image dim = RuntimeUi.CreatePanel("Menu", canvas.transform, RuntimeUi.DimColor, false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);
        menu = dim.gameObject;
        Image box = RuntimeUi.CreatePanel("Box", menu.transform, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1160f, 960f));

        menuTitle = RuntimeUi.CreateText("Title", box.transform, "", 44f, Color.white, TextAlignmentOptions.Center, display);
        menuTitle.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(menuTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, 34f), new Vector2(1080f, 64f));

        GameObject list = new GameObject("List", typeof(RectTransform));
        list.transform.SetParent(box.transform, false);
        menuList = (RectTransform)list.transform;
        RuntimeUi.Place(menuList, new Vector2(0.5f, 1f), new Vector2(0f, 130f), new Vector2(1000f, 580f));

        menuNote = RuntimeUi.CreateText("Note", box.transform, "", 26f, Color.white, TextAlignmentOptions.Top, font);
        menuNote.fontStyle = FontStyles.Normal;
        menuNote.enableAutoSizing = true;
        menuNote.fontSizeMin = 18f;
        menuNote.fontSizeMax = 26f;
        RuntimeUi.Place(menuNote.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 62f), new Vector2(1040f, 160f));
        menuFoot = RuntimeUi.CreateText("Foot", box.transform, "", 22f, RuntimeUi.WithAlpha(Color.white, 0.6f), TextAlignmentOptions.Center, font);
        menuFoot.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(menuFoot.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 18f), new Vector2(1040f, 34f));
        menu.SetActive(false);
    }

    // ------------------------------------------------------------
    //  課題パネル
    // ------------------------------------------------------------

    // guideText：駒のそばの吹き出しの文（null・空なら出さない。自由練習など）
    public void ShowTask(string head, string body, bool done, string guideText = null)
    {
        panelWanted = true;
        guideWanted = guideText ?? "";
        guideDone = done;
        panelBand.color = done ? RuntimeUi.Hex(0x1b7f4b) : RuntimeUi.ArcadeRed;
        panelHead.text = head;
        panelBody.text = body;
    }

    public void HideTask()
    {
        panelWanted = false;
        guideWanted = "";
        panelNote.text = "";
    }

    private string guideWanted = "";
    private bool guideDone;

    // 吹き出し：違う行動をしたときの案内（ShowNote）が出ている間は、その文を上に足して、枠を赤くする
    void UpdateGuide(bool visible, bool ok)
    {
        bool noted = panelNote.text != "" && guideWanted != "";
        guide.Show(noted ? $"<size=80%><color={Pink}>{panelNote.text}</color></size>\n{guideWanted}" : guideWanted,
            guideDone ? RuntimeUi.Hex(0x69f0ae) : noted ? RuntimeUi.ArcadeRed : RuntimeUi.ArcadeYellow);
        guide.Tick(visible, ok);
    }

    // 課題パネルの下と吹き出しに、少しの間だけ出す案内（違う行動をしたとき）
    public void ShowNote(string text)
    {
        panelNote.text = text;
        noteUntil = Time.unscaledTime + NoteSeconds;
    }

    public void ClearNote() => panelNote.text = "";

    // パネルのボタン（最大 4 つ。キーは TutorialDirector が読む）
    public void SetPanelButtons(IReadOnlyList<PanelButton> buttons)
    {
        shownButtons = buttons;
        for (int i = 0; i < panelButtons.Count; i++)
        {
            bool used = i < buttons.Count;
            panelButtons[i].gameObject.SetActive(used);
            panelButtons[i].onClick.RemoveAllListeners();
            if (!used) continue;
            System.Action press = buttons[i].Press;
            panelButtons[i].onClick.AddListener(() => { RuntimeUi.ClearUiSelection(); press(); });
        }
        RefreshButtonLabels();
    }

    private IReadOnlyList<PanelButton> shownButtons;
    private bool labelsPad;

    void RefreshButtonLabels()
    {
        labelsPad = PadInput.ShowPadLabels;
        for (int i = 0; shownButtons != null && i < shownButtons.Count; i++)
        {
            string key = labelsPad ? shownButtons[i].PadKey : shownButtons[i].Key;
            panelButtonLabels[i].text = string.IsNullOrEmpty(key) ? shownButtons[i].Label : $"{shownButtons[i].Label} [{key}]";
        }
    }

    // 右下は錬成駒の説明欄・右の列の下はエナジーの欄なので、操作方法の欄の場所（錬成の一覧のすぐ下）に課題パネルを置く
    private RaidLoadoutView loadout;

    void PlacePanel()
    {
        if (loadout == null) loadout = FindAnyObjectByType<RaidLoadoutView>();
        if (loadout == null || !loadout.TryGetGuideArea(out float top, out float bottom)) return;
        RectTransform rt = (RectTransform)panel.transform;
        Vector2 size = new Vector2(440f, bottom - top);
        if (rt.sizeDelta == size && rt.anchorMin.y == 1f) return;
        RuntimeUi.Place(rt, new Vector2(1f, 1f), new Vector2(16f, top), size);
    }

    void BuildPanel()
    {
        TMP_FontAsset font = RuntimeUi.LoadFont();
        TMP_FontAsset display = RuntimeUi.LoadDisplayFont();
        Image box = RuntimeUi.CreatePanel("Task", canvas.transform, RuntimeUi.WithAlpha(RuntimeUi.ArcadeInk, 1f), true);
        RuntimeUi.Place(box.rectTransform, new Vector2(1f, 0f), new Vector2(16f, 16f), new Vector2(440f, 440f));
        panel = box.gameObject;

        panelBand = RuntimeUi.CreatePanel("Band", panel.transform, RuntimeUi.ArcadeRed, false);
        RuntimeUi.Place(panelBand.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(440f, 50f));
        panelHead = RuntimeUi.CreateText("Head", panelBand.transform, "", 24f, Color.white, TextAlignmentOptions.Left, display);
        panelHead.fontStyle = FontStyles.Normal;
        panelHead.enableAutoSizing = true;
        panelHead.fontSizeMin = 14f;
        panelHead.fontSizeMax = 24f;
        panelHead.textWrappingMode = TextWrappingModes.NoWrap;
        RuntimeUi.Stretch(panelHead.rectTransform, new Vector2(16f, 0f), new Vector2(-12f, 0f));

        panelBody = RuntimeUi.CreateText("Body", panel.transform, "", 26f, Color.white, TextAlignmentOptions.TopLeft, font);
        panelBody.fontStyle = FontStyles.Normal;
        panelBody.lineSpacing = 4f;
        panelBody.enableAutoSizing = true;
        panelBody.fontSizeMin = 16f;
        panelBody.fontSizeMax = 26f;
        RuntimeUi.Stretch(panelBody.rectTransform, new Vector2(16f, 168f), new Vector2(-14f, -60f));

        panelNote = RuntimeUi.CreateText("Note", panel.transform, "", 21f, RuntimeUi.Hex(0xff80ab), TextAlignmentOptions.Left, font);
        panelNote.enableAutoSizing = true;
        panelNote.fontSizeMin = 14f;
        panelNote.fontSizeMax = 21f;
        RuntimeUi.Place(panelNote.rectTransform, new Vector2(0f, 0f), new Vector2(16f, 112f), new Vector2(410f, 52f));

        for (int i = 0; i < 4; i++)
        {
            Button b = RuntimeUi.CreateButton("Button" + i, panel.transform, RuntimeUi.GrayButton, "", 20f, display, out TextMeshProUGUI label);
            RuntimeUi.Place((RectTransform)b.transform, new Vector2(0f, 0f), new Vector2(14f + (i % 2) * 210f, i < 2 ? 62f : 12f), new Vector2(200f, 42f));
            panelButtons.Add(b);
            panelButtonLabels.Add(label);
        }
        panel.SetActive(false);
    }

    // ------------------------------------------------------------
    //  印（盤のマス・ボタン）
    // ------------------------------------------------------------

    public void MarkCells(IEnumerable<Vector2Int> cells)
    {
        ClearCellMarks();
        if (cells == null || gameSystem.Board == null) return;
        guide.SetCells(new List<Vector2Int>(cells));
        if (frameSprite == null) frameSprite = CreateFrameSprite(64, 7);
        foreach (Vector2Int c in cells)
        {
            GameObject obj = new GameObject("TutorialMark");
            obj.transform.SetParent(gameSystem.Board.transform, false);
            Vector2 l = GameHelper.CalcPanelLocation(c.x, c.y);
            obj.transform.localPosition = new Vector3(l.x, l.y, -0.08f);
            SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
            sr.sprite = frameSprite;
            sr.sortingOrder = CellMarkOrder;
            cellMarks.Add(sr);
        }
    }

    public void ClearCellMarks()
    {
        foreach (SpriteRenderer sr in cellMarks)
        {
            if (sr != null) Destroy(sr.gameObject);
        }
        cellMarks.Clear();
        if (guide != null) guide.SetCells(null);
    }

    // target が返す部品を枠で囲む（null なら消す。部品が作り直されても追えるように、毎フレーム聞く）
    public void MarkUi(System.Func<RectTransform> target) => uiMarkTarget = target;

    void BuildUiMark()
    {
        GameObject obj = new GameObject("UiMark", typeof(RectTransform));
        obj.transform.SetParent(canvas.transform, false);
        uiMark = (RectTransform)obj.transform;
        for (int i = 0; i < 4; i++)
        {
            Image side = RuntimeUi.CreatePanel("Side" + i, uiMark, RuntimeUi.ArcadeYellow, false);
            side.raycastTarget = false;
            RectTransform rt = side.rectTransform;
            bool horizontal = i < 2;
            float at = i % 2;
            rt.anchorMin = horizontal ? new Vector2(0f, at) : new Vector2(at, 0f);
            rt.anchorMax = horizontal ? new Vector2(1f, at) : new Vector2(at, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = horizontal ? new Vector2(7f, 7f) : new Vector2(7f, 7f);
            rt.anchoredPosition = Vector2.zero;
            uiMarkSides.Add(side);
        }
        obj.SetActive(false);
    }

    void UpdateMarks(bool visible)
    {
        float wave = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
        foreach (SpriteRenderer sr in cellMarks)
        {
            if (sr == null) continue;
            sr.enabled = visible;
            sr.color = RuntimeUi.WithAlpha(RuntimeUi.ArcadeYellow, 0.55f + 0.45f * wave);
            sr.transform.localScale = Vector3.one * (1.02f + 0.1f * wave);
        }

        RectTransform target = visible && uiMarkTarget != null ? uiMarkTarget() : null;
        bool show = target != null && target.gameObject.activeInHierarchy;
        if (uiMark.gameObject.activeSelf != show) uiMark.gameObject.SetActive(show);
        if (!show) return;
        Canvas of = target.GetComponentInParent<Canvas>();
        Camera cam = of != null && of.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? of.rootCanvas.worldCamera : null;
        Vector3[] corners = new Vector3[4];
        target.GetWorldCorners(corners);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, RectTransformUtility.WorldToScreenPoint(cam, corners[0]), null, out Vector2 min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, RectTransformUtility.WorldToScreenPoint(cam, corners[2]), null, out Vector2 max);
        uiMark.anchorMin = uiMark.anchorMax = uiMark.pivot = new Vector2(0.5f, 0.5f);
        uiMark.sizeDelta = max - min + Vector2.one * (6f + 8f * wave);
        uiMark.anchoredPosition = (min + max) * 0.5f;
        foreach (Image side in uiMarkSides) side.color = RuntimeUi.WithAlpha(RuntimeUi.ArcadeYellow, 0.6f + 0.4f * wave);
    }

    // 中の空いた枠（1 辺 size px・太さ width px。1 マスの大きさになるように pixelsPerUnit = size）
    static Sprite CreateFrameSprite(int size, int width)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool edge = x < width || y < width || x >= size - width || y >= size - width;
                px[y * size + x] = new Color32(255, 255, 255, (byte)(edge ? 255 : 0));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
    }

    // ------------------------------------------------------------
    //  毎フレーム：表示の出し入れと、説明・メニューのキー
    // ------------------------------------------------------------

    void Update()
    {
        if (canvas == null) return;
        bool covered = IsCovered;
        SetActive(modal, IsPageOpen && !covered);
        SetActive(menu, IsMenuOpen && !covered);
        PlacePanel();
        if (labelsPad != PadInput.ShowPadLabels) RefreshButtonLabels();
        SetActive(panel, panelWanted && !IsPageOpen && !IsMenuOpen && !KifuMenuView.IsOpenAny);
        UpdateMarks(!IsPageOpen && !IsMenuOpen && !covered);
        if (panelNote.text != "" && Time.unscaledTime > noteUntil) panelNote.text = "";
        Keyboard k = Keyboard.current;
        bool ok = (k != null && (k.fKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || PadInput.MenuOk;
        // 一時停止の間も出す（メニューの章の案内）。ただし課題の始めの大きな表示は、止めている間は進めない
        UpdateGuide(panel.activeSelf && !(covered && IsIntroPlaying) && !RulesOverlayView.IsBlockingInput, ok);
        if (covered || Time.frameCount <= openedFrame + 1) return;
        bool left = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft;
        bool right = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight;
        if (IsPageOpen)
        {
            if (Time.unscaledTime < pagesReadyAt) return;
            if (ok || right) ShowPage(pageIndex + 1);
            else if (left) ShowPage(pageIndex - 1);
            return;
        }
        if (!IsMenuOpen) return;
        bool up = (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp;
        bool down = (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown;
        int n = menuItems.Count;
        if (up) FocusMenu((menuFocus + n - 1) % n);
        else if (down) FocusMenu((menuFocus + 1) % n);
        else if (left || right) menuItems[menuFocus].Step?.Invoke(left ? -1 : 1);
        else if (ok) menuItems[menuFocus].Choose?.Invoke();
        else if (PadInput.MenuBack || (k != null && k.backspaceKey.wasPressedThisFrame)) menuCancel?.Invoke();
    }

    static void SetActive(GameObject obj, bool on)
    {
        if (obj.activeSelf != on) obj.SetActive(on);
    }
}

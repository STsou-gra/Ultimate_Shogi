using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using DG.Tweening;
using TMPro;

// クレジット・ライセンスのオーバーレイ（タイトル画面の「クレジット」ボタン・パッドの Y・キーボードの C で開く。TitleView が作る）。
// 中身は Resources/Credits/ThirdPartyNotices.txt（ビルドのときに THIRD_PARTY_NOTICES.txt としてビルドの横にも置く。Assets/Editor/CreditsBuildStep.cs）。
// 文章の「== 題 ==」の行でページ（上のタブ）を分け、# で始まる行は出さない（ParsePages）。
//  ・← → / LB・RB でページを切り替え。↑ ↓ / 十字キーの上下・右スティック・ホイールでスクロール
//  ・閉じる：B・Y・Esc・C・「閉じる」ボタン・枠の外をクリック
//  ・開いている間（と閉じた直後の 1 フレーム）は、タイトル・ルール説明の操作を受け付けない（IsBlockingInput）
// 部品はすべて実行時に作る（シーン・プレハブを持たない）
public class CreditsOverlayView : MonoBehaviour
{
    public const string ResourcePath = "Credits/ThirdPartyNotices";

    const float KeyScrollSpeed = 900f; // ↑ ↓ キーでのスクロールの速さ（ピクセル/秒）

    public class Page
    {
        public string Title;
        public string Body;
    }

    static CreditsOverlayView active;

    // 開いている間と、閉じた直後の 1 フレーム（閉じたキーがタイトルの決定・取消として読まれないように）
    public static bool IsBlockingInput => active != null && (active.isOpen || Time.frameCount <= active.closedFrame + 1);

    Canvas canvas;
    CanvasGroup group;
    readonly List<Button> tabs = new List<Button>();
    ScrollRect scroll;
    TextMeshProUGUI body;
    List<Page> pages = new List<Page>();
    int pageIndex;
    bool isOpen;
    int openedFrame = -10;
    int closedFrame = -10;

    public bool IsOpen => isOpen;

    // 作る（はじめは閉じている）
    public static CreditsOverlayView Create()
    {
        GameObject obj = new GameObject("CreditsOverlay");
        CreditsOverlayView view = obj.AddComponent<CreditsOverlayView>();
        view.Build();
        return view;
    }

    void Awake() => active = this;

    void OnDestroy()
    {
        if (active == this) active = null;
    }

    // ------------------------------------------------------------
    //  文章
    // ------------------------------------------------------------

    // 文章をページに分ける（「== 題 ==」で始まる。最初の題より前の行と、# で始まる行は捨てる）
    public static List<Page> ParsePages(string text)
    {
        List<Page> list = new List<Page>();
        if (string.IsNullOrEmpty(text)) return list;
        Page page = null;
        StringBuilder sb = new StringBuilder();
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (line.StartsWith("#")) continue;
            if (line.StartsWith("==") && line.EndsWith("==") && line.Length > 4)
            {
                if (page != null) { page.Body = sb.ToString().Trim('\n'); list.Add(page); }
                page = new Page { Title = line.Trim('=', ' ') };
                sb.Clear();
                continue;
            }
            if (page != null) sb.Append(line).Append('\n');
        }
        if (page != null) { page.Body = sb.ToString().Trim('\n'); list.Add(page); }
        return list;
    }

    // # の行を除いた文章（ビルドの横に置く THIRD_PARTY_NOTICES.txt。ページの題は「== 題 ==」のまま残す）
    public static string StripComments(string text)
    {
        StringBuilder sb = new StringBuilder();
        foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (raw.StartsWith("#")) continue;
            sb.Append(raw).Append('\n');
        }
        return sb.ToString().TrimStart('\n');
    }

    static List<Page> LoadPages()
    {
        TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
        if (asset == null)
        {
            Debug.LogWarning($"クレジットの文章（Resources/{ResourcePath}）が見つかりません");
            return new List<Page> { new Page { Title = "クレジット", Body = "（文章が見つかりません）" } };
        }
        return ParsePages(asset.text);
    }

    // ------------------------------------------------------------
    //  開く・閉じる・ページ
    // ------------------------------------------------------------

    public void Open()
    {
        if (isOpen) return;
        isOpen = true;
        openedFrame = Time.frameCount;
        pages = LoadPages();
        BuildTabs();
        canvas.gameObject.SetActive(true);
        ShowPage(Mathf.Clamp(pageIndex, 0, Mathf.Max(0, pages.Count - 1)));
        group.DOKill();
        group.alpha = 0f;
        group.DOFade(1f, 0.2f).SetUpdate(true).SetLink(canvas.gameObject);
        RuntimeUi.ClearUiSelection();
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        closedFrame = Time.frameCount;
        group.DOKill();
        group.DOFade(0f, 0.15f).SetUpdate(true).SetLink(canvas.gameObject)
            .OnComplete(() => { if (!isOpen) canvas.gameObject.SetActive(false); });
        RuntimeUi.ClearUiSelection();
    }

    void ShowPage(int index)
    {
        if (pages.Count == 0) return;
        pageIndex = (index % pages.Count + pages.Count) % pages.Count;
        body.text = "<noparse>" + pages[pageIndex].Body + "</noparse>";
        for (int i = 0; i < tabs.Count; i++) RuntimeUi.PaintChoice(tabs[i], i == pageIndex, false);
        scroll.StopMovement();
        scroll.content.anchoredPosition = Vector2.zero; // 先頭から
    }

    void Update()
    {
        if (!isOpen || Time.frameCount == openedFrame) return; // 開いたキーで、すぐ閉じないように
        Keyboard k = Keyboard.current;
        if ((k != null && (k.escapeKey.wasPressedThisFrame || k.cKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame))
            || PadInput.Pressed(PadInput.Button.B) || PadInput.Pressed(PadInput.Button.Y))
        {
            Close();
            return;
        }
        bool prev = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft;
        bool next = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight;
        if (prev) ShowPage(pageIndex - 1);
        else if (next) ShowPage(pageIndex + 1);

        float dir = 0f;
        if (k != null && (k.upArrowKey.isPressed || k.wKey.isPressed)) dir += 1f;
        if (k != null && (k.downArrowKey.isPressed || k.sKey.isPressed)) dir -= 1f;
        if (dir == 0f) dir = PadInput.HeldVertical();
        if (dir == 0f) dir = PadInput.RightStickY();
        if (dir != 0f) ScrollBy(dir * KeyScrollSpeed * Time.unscaledDeltaTime);
    }

    void ScrollBy(float pixels)
    {
        float overflow = scroll.content.rect.height - scroll.viewport.rect.height;
        if (overflow <= 0f) return;
        scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + pixels / overflow);
    }

    // ------------------------------------------------------------
    //  部品
    // ------------------------------------------------------------

    void Build()
    {
        canvas = RuntimeUi.CreateCanvas("CreditsCanvas", transform, 600);
        group = canvas.gameObject.AddComponent<CanvasGroup>();
        Transform root = canvas.transform;

        // 暗幕（クリックで閉じる）
        Image dim = RuntimeUi.CreatePanel("Dim", root, RuntimeUi.DimColor, false);
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);
        Button dimButton = dim.gameObject.AddComponent<Button>();
        dimButton.transition = Selectable.Transition.None;
        dimButton.onClick.AddListener(Close);

        Image box = RuntimeUi.CreatePanel("Box", root, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1560f, 920f));
        Transform b = box.transform;

        TextMeshProUGUI title = RuntimeUi.CreateText("Title", b, "クレジット・ライセンス", 44f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.Left, RuntimeUi.LoadDisplayFont());
        title.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(48f, 30f), new Vector2(900f, 64f));

        TextMeshProUGUI closeLabel;
        Button close = RuntimeUi.CreateButton("Close", b, RuntimeUi.ArcadeOff, CloseLabel(), 26f, RuntimeUi.LoadDisplayFont(), out closeLabel);
        RuntimeUi.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(48f, 34f), new Vector2(260f, 60f));
        close.onClick.AddListener(Close);

        // 本文（スクロール）
        GameObject scrollObj = new GameObject("Scroll", typeof(RectTransform));
        scrollObj.transform.SetParent(b, false);
        RectTransform scrollRect = (RectTransform)scrollObj.transform;
        RuntimeUi.Stretch(scrollRect, new Vector2(48f, 84f), new Vector2(-48f, -196f));
        scroll = scrollObj.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 60f;

        Image viewport = RuntimeUi.CreatePanel("Viewport", scrollObj.transform, RuntimeUi.WithAlpha(Color.black, 0.35f), false);
        RuntimeUi.Stretch(viewport.rectTransform, Vector2.zero, new Vector2(-24f, 0f));
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll.viewport = viewport.rectTransform;

        body = RuntimeUi.CreateText("Body", viewport.transform, "", 24f, Hex(0xf5f5f5), TextAlignmentOptions.TopLeft, RuntimeUi.LoadFont());
        body.fontStyle = FontStyles.Normal;
        body.margin = new Vector4(28f, 22f, 28f, 28f);
        RectTransform content = body.rectTransform;
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        ContentSizeFitter fitter = body.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content;

        // スクロールバー（右の端）
        Image track = RuntimeUi.CreatePanel("Scrollbar", scrollObj.transform, RuntimeUi.ArcadeOff, false);
        RectTransform trackRect = track.rectTransform;
        trackRect.anchorMin = new Vector2(1f, 0f);
        trackRect.anchorMax = new Vector2(1f, 1f);
        trackRect.pivot = new Vector2(1f, 0.5f);
        trackRect.sizeDelta = new Vector2(14f, 0f);
        trackRect.anchoredPosition = Vector2.zero;
        Image handle = RuntimeUi.CreatePanel("Handle", track.transform, RuntimeUi.ArcadeYellow, false);
        RuntimeUi.Stretch(handle.rectTransform, Vector2.zero, Vector2.zero);
        Scrollbar bar = track.gameObject.AddComponent<Scrollbar>();
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.direction = Scrollbar.Direction.BottomToTop;
        Navigation nav = bar.navigation;
        nav.mode = Navigation.Mode.None;
        bar.navigation = nav;
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

        TextMeshProUGUI foot = RuntimeUi.CreateText("Foot", b, FootLine(), 22f, RuntimeUi.WithAlpha(Color.white, 0.8f), TextAlignmentOptions.Center, RuntimeUi.LoadFont());
        foot.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(foot.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(1460f, 40f));

        canvas.gameObject.SetActive(false);
    }

    // ページの数だけタブを作る（題が変わったときのため、開くたびに作り直す）
    void BuildTabs()
    {
        foreach (Button t in tabs) if (t != null) Destroy(t.gameObject);
        tabs.Clear();
        Transform box = canvas.transform.Find("Box");
        float x = 48f;
        for (int i = 0; i < pages.Count; i++)
        {
            int index = i;
            float width = Mathf.Clamp(80f + pages[i].Title.Length * 26f, 200f, 460f);
            TextMeshProUGUI label;
            Button tab = RuntimeUi.CreateButton("Tab" + i, box, RuntimeUi.ArcadeOff, pages[i].Title, 26f, RuntimeUi.LoadDisplayFont(), out label);
            RuntimeUi.Place((RectTransform)tab.transform, new Vector2(0f, 1f), new Vector2(x, 112f), new Vector2(width, 60f));
            tab.onClick.AddListener(() => { ShowPage(index); RuntimeUi.ClearUiSelection(); });
            tabs.Add(tab);
            x += width + 20f;
        }
    }

    static string CloseLabel() => PadInput.ShowPadLabels ? "閉じる  [B]" : "閉じる  [Esc]";

    static string FootLine()
    {
        return PadInput.ShowPadLabels
            ? $"LB・RB・{PadInput.DirName}の左右でページを切り替え ／ {PadInput.DirName}の上下・右スティックでスクロール ／ B・Y で閉じる"
            : "タブ・← → でページを切り替え ／ ホイール・↑ ↓ でスクロール ／ Esc・C・枠の外をクリックで閉じる";
    }

    static Color Hex(uint rgb) => RuntimeUi.Hex(rgb);
}

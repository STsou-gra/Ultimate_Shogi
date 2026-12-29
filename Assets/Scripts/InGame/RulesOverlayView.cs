using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using DG.Tweening;
using TMPro;

// ルール説明のオーバーレイ（Prototype の src/scenes/RulesScene.js の showRules）。
//
//  ・画面の左下に「ルール [Tab]」ボタン。押す（Tab キー）と、対局の上にルール説明を重ねて開く。
//    パッドは Menu。ただし対局中の Menu は一時停止で、そのメニュー（PauseMenuView）の「ルール説明」から開く
//  ・上のタブでページを切り替え（← → / A D でも可）。長いページはスクロール（ホイール / ↑ ↓ / W S）
//  ・閉じる：Tab・Esc・Space・「閉じる」ボタン・枠の外をクリック
//  ・開いている間は対局の操作（カーソル・決定・取消・各キー）を受け付けない（IsBlockingInput）
//
// 中身は RulesBook（プレーンなクラス）が定義データから作る。開くたびに作り直すので、
// 錬成のレシピ・必殺技・魔法（Resources/SkillDatabase）を足すと自動で説明にも出る。
//
// 部品（ボタン・枠・タブ・本文）はプレハブ Assets/Prefabs/RulesOverlay.prefab に置いてあり、
// 対局（Board）とタイトル（GameTitle）のシーンに置く。ここでは文字の差し替えと表示の切り替えだけを行う。
// タブは決まった数（tabs）を置いておき、ページの数だけ表示する
public class RulesOverlayView : MonoBehaviour
{
    [System.Serializable]
    private class TabSlot
    {
        public Button button;
        public Image image;
        public TextMeshProUGUI label;
    }

    [Header("References (未指定なら自動で探す・読む)")]
    [SerializeField] private GameSystem gameSystem;       // タイトルの画面にはない（そのときは定義データだけから作る）
    [SerializeField] private SkillDatabase skillDatabase; // 未指定なら Resources/SkillDatabase

    [Header("Keys")]
    [SerializeField] private Key toggleKey = Key.Tab;
    [SerializeField] private float keyScrollSpeed = 900f; // ↑ ↓ キーでのスクロールの速さ（ピクセル/秒）

    [Header("Parts")]
    [SerializeField] private Button openButton;
    public RectTransform ButtonRect => (RectTransform)openButton.transform; // 画面の左下のボタン（RaidLoadoutView が場所を詰めるのに使う）
    [SerializeField] private TextMeshProUGUI openLabel;
    [SerializeField] private Canvas overlayCanvas;
    [SerializeField] private CanvasGroup overlayGroup;
    [SerializeField] private Button dimButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private TextMeshProUGUI closeLabel;
    [SerializeField] private TabSlot[] tabs;
    [SerializeField] private ScrollRect scroll;
    [SerializeField] private TextMeshProUGUI body;
    [SerializeField] private TextMeshProUGUI footText;

    // 開いている間（と閉じた直後の 1 フレーム）は、対局の操作を止める。
    // 閉じたキー（Space など）が、同じフレーム・次のフレームで対局の取消として読まれないようにする
    private static RulesOverlayView active;
    public static bool IsBlockingInput
    {
        get
        {
            if (active == null) return false;
            return active.isOpen || Time.frameCount <= active.closedFrame + 1;
        }
    }

    private static readonly Color TabColor = RuntimeUi.ArcadeOff;
    private static readonly Color TabSelectedColor = RuntimeUi.ArcadeRed;
    private const string HeadingColor = "#ffd54a";
    private const string BadgeColor = "#ff80ab";
    private const string BodyColor = "#f5f5f5";

    private List<RulesPage> pages = new List<RulesPage>();
    private int pageIndex;
    private bool isOpen;
    private int openedFrame = -10;
    private int closedFrame = -10;

    public bool IsOpen => isOpen;

    void Awake()
    {
        active = this;
    }

    void Start()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        if (skillDatabase == null) skillDatabase = SkillDatabase.LoadDefault();
        if (skillDatabase == null) Debug.LogWarning("魔法の一覧（Resources/SkillDatabase）が見つからないので、ルール説明の魔法の一覧は空になります");

        EnsureEventSystem();
        RefreshLabels();
        openButton.onClick.AddListener(Toggle);
        dimButton.onClick.AddListener(Close);
        closeButton.onClick.AddListener(Close);
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            tabs[i].button.onClick.AddListener(() => { ShowPage(index); ClearUiSelection(); });
        }
        overlayCanvas.gameObject.SetActive(false);
    }

    // Menu が一時停止になる対局中か（オンライン対戦と、対局のほかの画面の Menu はルール説明を開く）
    bool MenuPauses => gameSystem != null && gameSystem.CanPause;

    bool labelPad, labelPauses; // 今の案内を作ったときの値

    // 操作の案内（最後に触ったのがパッドなら、パッドのボタン名）
    void RefreshLabels()
    {
        labelPad = PadInput.ShowPadLabels;
        labelPauses = MenuPauses;
        if (labelPad)
        {
            string menu = PadInput.Name(PadInput.Button.Menu);
            openLabel.text = labelPauses ? "ルール" : $"ルール  [{menu}]";
            closeLabel.text = $"閉じる  [{menu}]";
            footText.text = $"LB・RB：ページ　　{PadInput.DirName}の上下：スクロール　　B：閉じる";
        }
        else
        {
            openLabel.text = $"ルール  [{toggleKey}]";
            closeLabel.text = $"閉じる  [{toggleKey}]";
            footText.text = $"← →：ページ　　↑ ↓：スクロール　　Esc：閉じる";
        }
    }

    void OnDestroy()
    {
        if (active == this) active = null;
    }

    // パッド：Menu で開く（対局中は一時停止）・閉じる、B でも閉じる、LB・RB・十字キーの左右でページ、十字キーの上下・右スティックでスクロール
    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (overlayCanvas == null) return;
        if (labelPad != PadInput.ShowPadLabels || labelPauses != MenuPauses) RefreshLabels();
        bool padToggle = PadInput.Pressed(PadInput.Button.Menu);

        if (!isOpen)
        {
            // 対局中：パッドの Menu は一時停止・再開（キーボードの Esc と同じ）。棋譜メニューを開いている間は何もしない。
            // 棋士戦の始めの説明（KishiTutorialView）を開いている間は、その上にルール説明を開く
            if (padToggle && MenuPauses && gameSystem.IsInTurn && !KishiTutorialView.IsBlockingInput)
            {
                if (!KifuMenuView.IsBlockingInput) gameSystem.TogglePause();
                return;
            }
            bool open = (keyboard != null && keyboard[toggleKey].wasPressedThisFrame) || padToggle;
            if (open && !KifuMenuView.IsOpenAny && !CreditsOverlayView.IsBlockingInput) Open(); // 棋譜メニュー・クレジットを開いている間は開かない
            return;
        }
        if (Time.frameCount == openedFrame) return; // 開いたキー（タイトルの「ルール」を選んで Space など）で、すぐ閉じないように

        if ((keyboard != null && (keyboard[toggleKey].wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame))
            || padToggle || PadInput.Pressed(PadInput.Button.B))
        {
            Close();
            return;
        }
        bool prev = (keyboard != null && (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.aKey.wasPressedThisFrame)) || PadInput.MenuLeft;
        bool next = (keyboard != null && (keyboard.rightArrowKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)) || PadInput.MenuRight;
        if (prev) ShowPage(pageIndex - 1);
        else if (next) ShowPage(pageIndex + 1);

        float dir = 0f;
        if (keyboard != null && (keyboard.upArrowKey.isPressed || keyboard.wKey.isPressed)) dir += 1f;
        if (keyboard != null && (keyboard.downArrowKey.isPressed || keyboard.sKey.isPressed)) dir -= 1f;
        if (dir == 0f) dir = PadInput.HeldVertical();
        if (dir == 0f) dir = PadInput.RightStickY();
        if (dir != 0f) ScrollBy(dir * keyScrollSpeed * Time.unscaledDeltaTime);
    }

    // ------------------------------------------------------------
    //  開く・閉じる・ページ
    // ------------------------------------------------------------
    public void Toggle()
    {
        if (isOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (isOpen || overlayCanvas == null) return;
        isOpen = true;
        openedFrame = Time.frameCount;

        // 開くたびに定義データから作り直す（この対局の編成の印も付ける）
        overlayCanvas.gameObject.SetActive(true);
        pages = ExhibitionConfig.RaidOnly ? RaidRulesBook.Build(CollectSources()) : RulesBook.Build(CollectSources()); // 討伐任務だけの展示は、短い早見表
        ShowTabs();
        ShowPage(Mathf.Clamp(pageIndex, 0, pages.Count - 1));

        overlayGroup.DOKill();
        overlayGroup.alpha = 0f;
        overlayGroup.DOFade(1f, 0.2f).SetUpdate(true).SetLink(overlayCanvas.gameObject);
        ClearUiSelection();
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        closedFrame = Time.frameCount;
        overlayGroup.DOKill();
        overlayGroup.DOFade(0f, 0.15f).SetUpdate(true).SetLink(overlayCanvas.gameObject)
            .OnComplete(() => { if (!isOpen) overlayCanvas.gameObject.SetActive(false); });
        ClearUiSelection();
    }

    void ShowPage(int index)
    {
        if (pages.Count == 0) return;
        pageIndex = (index % pages.Count + pages.Count) % pages.Count;
        body.text = ToRichText(pages[pageIndex]);
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i].image.color = i == pageIndex ? TabSelectedColor : TabColor;
        }
        // ページの先頭から（本文は上端を基準に置いているので、位置 0 が先頭）
        scroll.StopMovement();
        scroll.content.anchoredPosition = Vector2.zero;
    }

    // ページの数だけタブを出して題を入れる（置いてあるタブより多いページは出せない）
    void ShowTabs()
    {
        if (pages.Count > tabs.Length)
        {
            Debug.LogWarning($"ルール説明のページ（{pages.Count}）が置いてあるタブ（{tabs.Length}）より多いので、{tabs.Length} ページまでにします。プレハブ RulesOverlay にタブを足してください");
            pages.RemoveRange(tabs.Length, pages.Count - tabs.Length);
        }
        for (int i = 0; i < tabs.Length; i++)
        {
            bool used = i < pages.Count;
            tabs[i].button.gameObject.SetActive(used);
            if (used) tabs[i].label.text = pages[i].Title;
        }
    }

    void ScrollBy(float pixels)
    {
        RectTransform content = scroll.content;
        RectTransform viewport = scroll.viewport;
        float overflow = content.rect.height - viewport.rect.height;
        if (overflow <= 0f) return;
        scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + pixels / overflow);
    }

    RulesSources CollectSources()
    {
        RulesSources src = new RulesSources
        {
            ForgeKeyLabel = PadInput.ShowPadLabels ? null : (System.Func<int, string>)GameSystem.ForgeKeyLabel, // コントローラーの案内では、錬成のキー（Z など）は出さない
        };
        if (gameSystem != null)
        {
            src.ForgeRecipes = gameSystem.ForgeRecipes;
            src.Specials = gameSystem.SpecialMoves;
            src.Player1Deck = DeckSkills(gameSystem.GetSkillDeck(PlayerType.Player1));
            src.Player2Deck = DeckSkills(gameSystem.GetSkillDeck(PlayerType.Player2));
            if (gameSystem.Cpu != null)
            {
                src.CpuSide = gameSystem.Cpu.Side;
                src.CpuLevel = gameSystem.Cpu.Level;
            }
            src.Ruleset = gameSystem.Match != null ? gameSystem.Match.Ruleset : null;
            src.Mode = gameSystem.Match != null ? gameSystem.Policy.Mode : null;
            // 討伐任務：この対局のボスと、プレイヤーの席の錬成のキー（Z〜;）
            src.Boss = gameSystem.BossDefinition ?? gameSystem.ShogiBossDefinition;
            if (!PadInput.ShowPadLabels) src.ForgeKeyLabel = i => SeatKeys.Label(gameSystem.KeysOf(PlayerType.Player1).Forge, i);
        }
        else
        {
            ForgeRecipeBook book = ForgeRecipeBook.LoadDefault();
            if (book != null) src.ForgeRecipes = book.recipes;
            src.Specials = SpecialMoveBook.LoadDefault();
        }
        if (skillDatabase != null) src.Magics = skillDatabase.allSkills;
        return src;
    }

    static List<SkillDefinition> DeckSkills(SkillDeck deck)
    {
        List<SkillDefinition> list = new List<SkillDefinition>();
        if (deck == null || deck.skills == null) return list;
        foreach (SkillDefinition s in deck.skills)
        {
            if (s != null) list.Add(s);
        }
        return list;
    }

    // RulesPage を TextMeshPro のリッチテキストにする。
    // 字下げは <indent>（折り返した行も同じだけ下がる）。データの文は <noparse> で囲み、< などをそのまま出す
    string ToRichText(RulesPage page)
    {
        StringBuilder sb = new StringBuilder();
        bool first = true;
        foreach (RulesLine line in page.Lines)
        {
            if (line.Kind == RulesLineKind.Heading)
            {
                if (!first) sb.Append("<size=45%> </size>\n"); // 見出しの前を少し空ける
                sb.Append($"<size=112%><color={HeadingColor}>■ <noparse>{line.Text}</noparse></color></size>\n");
            }
            else
            {
                if (line.Indent > 0) sb.Append($"<indent={line.Indent}em>");
                if (!string.IsNullOrEmpty(line.Badge)) sb.Append($"<color={BadgeColor}>［{line.Badge}］</color>");
                string color = line.Color.HasValue ? "#" + ColorUtility.ToHtmlStringRGB(line.Color.Value) : BodyColor;
                sb.Append($"<color={color}><noparse>{line.Text}</noparse></color>");
                if (line.Indent > 0) sb.Append("</indent>");
                sb.Append('\n');
            }
            first = false;
        }
        return sb.ToString().TrimEnd('\n');
    }

        // ボタンを押したあと、EventSystem の選択を外す（Space・Enter でボタンがもう一度押されないように）
    static void ClearUiSelection()
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    // クリックを受けるための EventSystem（シーンになければ作る）
    static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        GameObject obj = new GameObject("EventSystem");
        obj.AddComponent<EventSystem>();
        obj.AddComponent<InputSystemUIInputModule>();
    }

    static Color Hex(uint rgb)
    {
        return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}

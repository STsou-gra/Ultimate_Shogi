using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using TMPro;

// 討伐任務の HUD の左右の列（王将の直接操作。GameSystem.DirectKing.cs）。
//  ・左の列：ボスのパネル（BossView）の下に「魔法スキル」の一覧、その下（左下）に魔法の説明欄
//  ・右の列：「駒錬成」の一覧、その下に操作方法の欄（一覧の高さに合わせて置き直す）、プレイヤーのパネル（RealtimeHudView が raidSeatSlot へ置き直す）、
//    右下に錬成駒の説明欄
//  一覧の 1 行が、編成した魔法・錬成できる駒 1 つ（アイコン・名前・キーボードのキー・コスト）。
//  今使える（エナジーが足りる・効果の対象がある など）行は地が赤、使えない行は黒。並びはコストの安い順（メニュー・選ぶ帯と同じ）。
//  メニューで選んでいる行は黄色の枠。行をクリックしても使える（魔法：スキルボタンと同じ・錬成：置くマスの選択へ）
//  説明欄は、そのメニュー（魔法：X・錬成：Y）を開いている間だけ出す（選んでいるものの名前・コスト・説明・今使えるか）。
//  一覧・説明欄・ボスとプレイヤーのパネルは、列の中で上から順に重ならない位置に置いてある
//  討伐任務の間は、ふつうの対局の部品（スキルボタン・錬成パネル・操作の説明など。hiddenInRaid）を隠す。討伐任務でなければ何も出さない
// 部品は Board シーンの RaidHud（RaidHudCanvas）に置いてある。行は最大の数（魔法 5・錬成 11）だけ置いてあり、使う数だけ出す。
// RaidHudCanvas はシーンでは非表示にしてある（エディターでふつうの対局の部品と重ならないように）。討伐任務の始めに出す
//
// 棋士戦（本将棋型の討伐任務）も同じ一覧・説明欄・メニューの操作を使う（ほかのボスと同じ見た目と操作）。違うところ：
//  ・盤上のボスがいない（ボスのパネルもない）ので、魔法の一覧と説明欄を左の列の上へ詰める
//  ・錬成できないとき（HARD 以上・設定で切ったとき）は、錬成の一覧に「棋士戦では錬成できません」の行だけを出す
//  ・合戦将棋型の HUD（RealtimeHudView）がないので、プレイヤーのパネル（エナジー・手番・案内文）を RaidSeatSlot にここで作る。
//    案内文（HandUIManager）は画面の真ん中には出さず、このパネルに出す
public class RaidLoadoutView : MonoBehaviour
{
    // 行・選ぶ帯の地の色（使える：赤・使えない：黒）と、選んでいるものの枠の色
    public static readonly Color UsableColor = RuntimeUi.ArcadeRed;
    public static readonly Color UnusableColor = RuntimeUi.Hex(0x0e0e12);
    public static readonly Color PickColor = RuntimeUi.ArcadeYellow;
    static readonly Color FrameColor = new Color(1f, 1f, 1f, 0.22f);
    static readonly Color UsableCostColor = RuntimeUi.ArcadeYellow;
    static readonly Color UnusableCostColor = RuntimeUi.Hex(0x8a8a96);
    static readonly Color ForgeBarColor = RuntimeUi.Hex(0xff9100);
    const string OkColor = "#FFE14D";
    const string NgColor = "#FF8A80";

    [Header("References（未指定ならシーンから探す）")]
    [SerializeField] private GameSystem gameSystem;
    [SerializeField] private GameBoard gameBoard;

    // 一覧の 1 行の部品
    [System.Serializable]
    internal class Row
    {
        public Button button;
        public Image background;
        public Outline frame;
        public Image icon;
        public TextMeshProUGUI glyph;  // 絵のない魔法：名前の 1 文字目（黄色の四角の上）
        public TextMeshProUGUI label;  // 名前（＋ 小さくキー・ランク）
        public TextMeshProUGUI cost;
    }

    // 説明欄の部品
    [System.Serializable]
    private class InfoBox
    {
        public GameObject root;
        public Image bar;              // 上の帯（魔法の色・錬成の色）
        public TextMeshProUGUI title;  // 名前
        public TextMeshProUGUI cost;   // コスト
        public TextMeshProUGUI body;   // 説明（長ければ小さくして欄に収める）
        public TextMeshProUGUI state;  // 今使えるか（使えなければ理由）
    }

    [Header("シーンの部品（RaidHudCanvas）")]
    [SerializeField] private Canvas canvas;
    [SerializeField] private Row[] magicRows;   // 左の列の上から（コストの安い順に使う）
    [SerializeField] private InfoBox magicInfo; // 左下
    [SerializeField] private Row[] forgeRows;   // 右の列の上から
    [SerializeField] private InfoBox forgeInfo; // 右下

    [Header("操作方法の欄（右の列。錬成の一覧のすぐ下から guideBottom まで）")]
    [SerializeField] private RectTransform forgeList; // 錬成の一覧（行の数で高さが変わる）
    [SerializeField] private RectTransform guide;
    [SerializeField] private TextMeshProUGUI guideText;
    [SerializeField] private float guideGap = 14f;     // 一覧の下（影の分を含む）との間
    [SerializeField] private float guideBottom = 626f; // 欄の下端（Canvas の上からの距離。この下にプレイヤーのパネル）

    [Header("討伐任務の間は隠す（ふつうの対局の部品：錬成パネル・操作の説明・ポイント・スキルの見出し）")]
    [SerializeField] private GameObject[] hiddenInRaid;

    // 今使っている行：ふだんはシーンの行。チュートリアルの自由練習（全魔法・全錬成駒）では、同じ場所に並べた小さいマス（LoadoutCells）
    private Row[] magicNow;
    private Row[] forgeNow;
    private LoadoutCells magicCells;
    private LoadoutCells forgeCells;

    private bool begun;
    private bool shogi;              // 棋士戦（GameSystem.IsShogiBoss）
    private InfoBox shogiSeat;       // 棋士戦のプレイヤーのパネル（説明欄の複製。Bar・Title・Cost・Body・State）
    private EnergyGaugeView shogiGauge; // 棋士戦のプレイヤーのエナジー（名前のすぐ下）
    private string shownSeatStatus;
    private string shownSeatState;
    private readonly List<int> magicOrder = new List<int>(); // 行 i に出す魔法の枠の番号
    private readonly List<int> forgeOrder = new List<int>(); // 行 i に出すレシピの番号
    private SkillDeck shownDeck;
    private int shownDeckHash;
    private IReadOnlyList<ForgeRecipe> shownRecipes;
    private int shownRecipeCount;

    // 前回の表示（変わったときだけ書き直す）
    private int[] magicUsable; // -1 = まだ書いていない・0 = 使えない・1 = 使える
    private int[] forgeUsable;
    private string[] magicKeys;
    private string[] forgeKeys;
    private int shownMagicPick = -2;
    private int shownForgePick = -2;
    private float nextRefresh;
    private SeatKeys guideKeys;
    private bool guidePad;
    private SkillDefinition infoSkill;
    private string infoSkillState;
    private ForgeRecipe infoRecipe;
    private string infoRecipeState;

    void Start()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        if (gameBoard == null) gameBoard = FindAnyObjectByType<GameBoard>();
        canvas.gameObject.SetActive(false);
        magicNow = magicRows;
        forgeNow = forgeRows;
        for (int i = 0; i < magicNow.Length; i++)
        {
            int row = i;
            magicNow[i].button.onClick.AddListener(() => OnMagicRowClicked(row));
        }
        for (int i = 0; i < forgeNow.Length; i++)
        {
            int row = i;
            forgeNow[i].button.onClick.AddListener(() => OnForgeRowClicked(row));
        }
        magicUsable = new int[magicNow.Length];
        forgeUsable = new int[forgeNow.Length];
        magicKeys = new string[magicNow.Length];
        forgeKeys = new string[forgeNow.Length];
    }

    void OnDestroy()
    {
        if (gameSystem != null)
        {
            gameSystem.Forged -= OnForged;
            gameSystem.StateImported -= OnStateImported;
        }
    }

    // 討伐任務の対局が始まった（対局の準備のあと、最初の Update）：ふつうの部品を隠して一覧を出す
    void Begin()
    {
        begun = true;
        shogi = gameSystem.IsShogiBoss;
        gameSystem.HidesSkillSlots = true;
        gameSystem.UpdateActivePlayerSkillUI();
        foreach (GameObject obj in hiddenInRaid)
        {
            if (obj != null) obj.SetActive(false);
        }
        canvas.gameObject.SetActive(true);
        if (shogi) ArrangeForShogi();
        if (gameSystem.IsTutorial && guide != null) guide.gameObject.SetActive(false); // チュートリアル：操作方法の欄の場所に、課題パネルを出す（TutorialView）
        magicInfo.root.SetActive(false);
        forgeInfo.root.SetActive(false);
        gameSystem.Forged += OnForged;
        gameSystem.StateImported += OnStateImported;
        Rebuild();
    }

    void OnStateImported()
    {
        if (begun) Rebuild(); // 局面を読み込んだ：錬成できる駒・編成が変わっていれば並べ直す
    }

    void Update()
    {
        if (gameSystem == null) return;
        if (!begun)
        {
            if (!gameSystem.IsRaid && !gameSystem.IsShogiBoss) return;
            Begin();
        }

        // 編成・錬成できる駒が変わった（棋譜の再生の準備など）：並べ直す
        SkillDeck deck = gameSystem.GetSkillDeck(PlayerType.Player1);
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        if (deck != shownDeck || DeckHash(deck) != shownDeckHash || recipes != shownRecipes || recipes.Count != shownRecipeCount) Rebuild();

        // メニューで選んでいる行の枠（メニューの操作にすぐ合わせる）
        int magicPick = gameSystem.FocusSkillMenuIndex;
        int forgePick = gameSystem.FocusForgeMenuIndex;
        if (magicPick != shownMagicPick)
        {
            shownMagicPick = magicPick;
            for (int r = 0; r < magicOrder.Count; r++) PaintFrame(magicNow[r], magicOrder[r] == magicPick);
        }
        if (forgePick != shownForgePick)
        {
            shownForgePick = forgePick;
            for (int r = 0; r < forgeOrder.Count; r++) PaintFrame(forgeNow[r], forgeOrder[r] == forgePick);
        }

        // 使えるか（地の色）・キーの表示は 0.1 秒ごと（魔法の効果の対象を調べるので毎フレームは調べない）
        bool refresh = Time.unscaledTime >= nextRefresh;
        if (refresh)
        {
            nextRefresh = Time.unscaledTime + 0.1f;
            RefreshRows(deck, recipes);
        }
        if (shogi) RefreshShogiSeat();

        // 説明欄：魔法メニュー（X）を開いている間は左下、錬成メニュー（Y）を開いている間は右下
        DirectMenu menu = gameSystem.FocusDirectMenu;
        SkillDefinition skill = menu == DirectMenu.Magic && magicPick >= 0 ? deck.skills[magicPick] : null;
        ForgeRecipe recipe = (menu == DirectMenu.Forge || menu == DirectMenu.ForgePlace) && forgePick >= 0 ? recipes[forgePick] : null;
        ShowMagicInfo(skill, refresh);
        ShowForgeInfo(recipe, refresh);
    }

    // ------------------------------------------------------------
    //  一覧
    // ------------------------------------------------------------

    // 行を並べ直す（コストの安い順）。行の中身（名前・アイコン・コスト）はここで書き、色・枠は次の Update で書く
    void Rebuild()
    {
        SkillDeck deck = gameSystem.GetSkillDeck(PlayerType.Player1);
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        shownDeck = deck;
        shownDeckHash = DeckHash(deck);
        shownRecipes = recipes;
        shownRecipeCount = recipes.Count;
        UseCells(gameSystem.TutorialAllUsable);

        gameSystem.GetSkillMenuOrder(PlayerType.Player1, magicOrder);
        if (magicOrder.Count > magicNow.Length)
        {
            Debug.LogWarning($"魔法の一覧の行が足りません（魔法 {magicOrder.Count}・行 {magicNow.Length}）。Board シーンの RaidHud に行を足してください");
            magicOrder.RemoveRange(magicNow.Length, magicOrder.Count - magicNow.Length);
        }
        for (int r = 0; r < magicNow.Length; r++)
        {
            Row row = magicNow[r];
            bool used = r < magicOrder.Count;
            row.button.gameObject.SetActive(used);
            magicUsable[r] = -1;
            magicKeys[r] = null;
            if (!used) continue;
            SkillDefinition skill = deck.skills[magicOrder[r]];
            SetSkillIcon(row.icon, row.glyph, skill);
            row.cost.text = RowCost(skill.cost);
        }

        gameSystem.GetForgeMenuOrder(forgeOrder);
        if (forgeOrder.Count > forgeNow.Length)
        {
            Debug.LogWarning($"錬成の一覧の行が足りません（駒 {forgeOrder.Count} 種・行 {forgeNow.Length}）。Board シーンの RaidHud に行を足してください");
            forgeOrder.RemoveRange(forgeNow.Length, forgeOrder.Count - forgeNow.Length);
        }
        for (int r = 0; r < forgeNow.Length; r++)
        {
            Row row = forgeNow[r];
            bool used = r < forgeOrder.Count;
            row.button.gameObject.SetActive(used);
            forgeUsable[r] = -1;
            forgeKeys[r] = null;
            if (!used) continue;
            ForgeRecipe recipe = recipes[forgeOrder[r]];
            SetPieceIcon(row.icon, row.glyph, recipe, gameBoard);
            row.cost.text = RowCost(recipe.cost);
        }
        if (shogi && forgeOrder.Count == 0 && forgeNow.Length > 0) ShowNoForgeRow(forgeNow[0]);

        PlaceGuide();
        shownMagicPick = -2; // 枠は次の Update で付け直す
        shownForgePick = -2;
        nextRefresh = 0f;
        guideKeys = null;
        infoSkill = null;
        infoRecipe = null;
        infoSkillState = null;
        infoRecipeState = null;
    }

    // チュートリアルの自由練習：全部の魔法（13 種）・錬成駒（11 種）を、いつもの一覧と同じ場所・同じ高さに並べる
    // （一覧の下の説明欄・課題パネルの場所が変わらないように、行を増やさずに 2 列・3 列の小さいマスにする）
    void UseCells(bool cells)
    {
        if (cells && magicCells == null && magicRows.Length > 0 && forgeRows.Length > 0)
        {
            magicCells = LoadoutCells.InList(magicRows[0], 14, 2, 5f, MagicCellsHeight, OnMagicRowClicked);
            forgeCells = LoadoutCells.InList(forgeRows[0], 12, 3, 3f, ForgeCellsHeight, OnForgeRowClicked);
        }
        cells = cells && magicCells != null;
        if (magicCells != null) magicCells.Root.gameObject.SetActive(cells);
        if (forgeCells != null) forgeCells.Root.gameObject.SetActive(cells);
        if (cells)
        {
            foreach (Row row in magicRows) row.button.gameObject.SetActive(false);
            foreach (Row row in forgeRows) row.button.gameObject.SetActive(false);
        }
        magicNow = cells ? magicCells.Rows : magicRows;
        forgeNow = cells ? forgeCells.Rows : forgeRows;
        if (magicUsable.Length != magicNow.Length)
        {
            magicUsable = new int[magicNow.Length];
            magicKeys = new string[magicNow.Length];
        }
        if (forgeUsable.Length != forgeNow.Length)
        {
            forgeUsable = new int[forgeNow.Length];
            forgeKeys = new string[forgeNow.Length];
        }
    }

    const float MagicCellsHeight = 294f; // 魔法 5 行分（54 × 5 ＋ 間 6 × 4）
    const float ForgeCellsHeight = 153f; // 錬成 4 行分（36 × 4 ＋ 間 3 × 3。討伐任務のチュートリアルの課題と同じ）

    bool UsesCells => magicCells != null && magicNow == magicCells.Rows;

    // コストの文字（小さいマスは数字だけ）
    string RowCost(int cost) => UsesCells ? cost.ToString() : CostText(cost);

    // 魔法の一覧の行（通常対戦の自由練習の一覧 PracticeMagicList が、同じ見た目のマスを作るのに使う）
    internal Row MagicRowTemplate => magicRows.Length > 0 ? magicRows[0] : null;

    // ------------------------------------------------------------
    //  棋士戦（本将棋型の討伐任務）
    // ------------------------------------------------------------

    const float ColumnTop = 16f; // 列の上の余白（錬成の一覧と同じ）
    const float ColumnGap = 14f; // 列の中の部品の間

    // 棋士戦の並び：魔法の一覧と説明欄を左の列の上へ詰め（ボスのパネルがない）、プレイヤーのパネルを RaidSeatSlot に作る
    void ArrangeForShogi()
    {
        RectTransform magicList = magicNow.Length > 0 ? magicNow[0].button.transform.parent as RectTransform : null;
        if (magicList != null)
        {
            SetTop(magicList, ColumnTop);
            SetTop((RectTransform)magicInfo.root.transform, ColumnTop + magicList.rect.height + ColumnGap);
        }

        // 案内文は画面の真ん中ではなく、プレイヤーのパネルに出す（ほかのボスと同じ）
        if (HandUIManager.Instance != null) HandUIManager.Instance.SetStatusVisible(false);

        Transform slot = canvas.transform.Find("RaidSeatSlot");
        if (slot == null)
        {
            Debug.LogWarning("RaidHud に RaidSeatSlot がないので、棋士戦のプレイヤーのパネルを出せません");
            return;
        }
        GameObject panel = Instantiate(magicInfo.root, slot, false);
        panel.name = "ShogiSeatPanel";
        RectTransform rt = (RectTransform)panel.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        panel.SetActive(true);
        shogiSeat = new InfoBox
        {
            root = panel,
            bar = FindPart<Image>(panel, "Bar"),
            title = FindPart<TextMeshProUGUI>(panel, "Title"),
            cost = FindPart<TextMeshProUGUI>(panel, "Cost"),
            body = FindPart<TextMeshProUGUI>(panel, "Body"),
            state = FindPart<TextMeshProUGUI>(panel, "State"),
        };
        if (shogiSeat.bar != null) shogiSeat.bar.color = RuntimeUi.Hex(0x2f7bff); // 先手の色（陣営オーラと同じ青）
        if (shogiSeat.title != null) shogiSeat.title.text = "☗ プレイヤー<size=70%><color=#C8C8D2>（王将 1 枚）</color></size>";
        if (shogiSeat.body != null)
        {
            shogiSeat.body.enableAutoSizing = true; // 長い案内文は縮めて欄に収める
            shogiSeat.body.fontSizeMin = 12f;
            shogiSeat.body.fontSizeMax = 17f;
        }
        AddShogiGauge();
    }

    // 棋士戦のプレイヤーのパネル：名前のすぐ下にエナジーのゲージを置き、案内文の欄の上の端をその分下げる（コストの欄は使わない）
    void AddShogiGauge()
    {
        if (shogiSeat.cost != null) shogiSeat.cost.gameObject.SetActive(false);
        shogiGauge = EnergyGaugeView.Create("EnergyGauge", shogiSeat.root.transform, PlayerType.Player1, "エナジー", 19f, shogiSeat.title != null ? shogiSeat.title.font : null);
        RectTransform rt = shogiGauge.Rect;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(-28f, 26f);
        rt.anchoredPosition = new Vector2(0f, -44f);
        if (shogiSeat.body != null) shogiSeat.body.rectTransform.offsetMax = new Vector2(shogiSeat.body.rectTransform.offsetMax.x, -76f);
    }

    static T FindPart<T>(GameObject root, string name) where T : Component
    {
        Transform t = root.transform.Find(name);
        return t != null ? t.GetComponent<T>() : null;
    }

    // 上の辺を、列の上から top の位置にする（上端に揃えた部品）
    static void SetTop(RectTransform rt, float top)
    {
        float y = -top - (1f - rt.pivot.y) * rt.rect.height;
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
    }

    // 錬成の一覧の、錬成できないことを知らせる行（押せない・地は黒）
    static void ShowNoForgeRow(Row row)
    {
        row.button.gameObject.SetActive(true);
        row.button.interactable = false;
        if (row.icon != null) row.icon.gameObject.SetActive(false);
        if (row.glyph != null) row.glyph.gameObject.SetActive(false);
        row.label.text = "<size=85%>棋士戦では錬成できません</size>";
        row.cost.text = "";
        PaintBase(row, false);
    }

    // 棋士戦のプレイヤーのパネル：エナジー・手番・案内文（変わったときだけ書き直す）
    void RefreshShogiSeat()
    {
        if (shogiSeat == null || gameSystem.Match == null) return;
        shogiGauge.Show(gameSystem.Match.Energy.Get(PlayerType.Player1), gameSystem.Match.Energy.Max);
        string status = HandUIManager.Instance != null ? HandUIManager.Instance.StatusText : "";
        if (status != shownSeatStatus && shogiSeat.body != null)
        {
            shownSeatStatus = status;
            shogiSeat.body.text = status;
        }
        string state = !gameSystem.IsInTurn ? ""
            : gameSystem.ActiveSide == PlayerType.Player1 ? $"<color={OkColor}>● あなたの手番</color>"
            : $"<color=#C8C8D2>○ {(gameSystem.ShogiBossDefinition != null ? gameSystem.ShogiBossDefinition.Name : "棋士")}の手番</color>";
        if (state != shownSeatState && shogiSeat.state != null)
        {
            shownSeatState = state;
            shogiSeat.state.text = state;
        }
    }

    // ------------------------------------------------------------
    //  操作方法の欄
    // ------------------------------------------------------------

    // 錬成の一覧のすぐ下から guideBottom までに置く（一覧の行の数で高さが変わるので、並べ直すたびに置き直す）
    void PlaceGuide()
    {
        if (forgeList == null || guide == null) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(forgeList);
        float top = -forgeList.anchoredPosition.y + forgeList.rect.height + guideGap;
        guide.anchoredPosition = new Vector2(guide.anchoredPosition.x, -top);
        guide.sizeDelta = new Vector2(guide.sizeDelta.x, Mathf.Max(80f, guideBottom - top));
    }

    // ------------------------------------------------------------
    //  チュートリアル（TutorialView から）
    // ------------------------------------------------------------

    // 操作方法の欄の場所（Canvas の上からの距離。上端 top・下端 bottom）。チュートリアルの課題パネルをここに出す（欄は隠す）。まだ並べていなければ false
    public bool TryGetGuideArea(out float top, out float bottom)
    {
        top = guide != null ? -guide.anchoredPosition.y : 0f;
        bottom = guideBottom;
        return begun && guide != null;
    }

    // 一覧の、魔法 skillId・錬成駒 type の行（枠で囲んで示す。なければ null）
    public RectTransform MagicRowOf(string skillId)
    {
        for (int r = 0; begun && shownDeck != null && r < magicOrder.Count; r++)
        {
            SkillDefinition s = shownDeck.skills[magicOrder[r]];
            if (s != null && s.Id == skillId) return (RectTransform)magicNow[r].button.transform;
        }
        return null;
    }

    public RectTransform ForgeRowOf(PieceType type)
    {
        for (int r = 0; begun && shownRecipes != null && r < forgeOrder.Count; r++)
        {
            ForgeRecipe recipe = shownRecipes[forgeOrder[r]];
            if (recipe != null && recipe.pieceType == type) return (RectTransform)forgeNow[r].button.transform;
        }
        return null;
    }

    // 操作の説明（キーボード・パッドの、最後に触った方のキー名。変わったときだけ書き直す）
    void WriteGuide(SeatKeys k)
    {
        if (guideText == null || k == null) return;
        bool pad = k.ShowsPad;
        if (k == guideKeys && pad == guidePad) return;
        guideKeys = k;
        guidePad = pad;
        string prev = pad ? k.LabelOf(SeatAction.MenuPrev) : k.LabelOf(SeatAction.Left);
        string next = pad ? k.LabelOf(SeatAction.MenuNext) : k.LabelOf(SeatAction.Right);
        if (shogi)
        {
            // 棋士戦：王将はカーソルで選んで動かす（手番制）。錬成は使えるとき（NORMAL の設定）だけ案内する
            bool forge = gameSystem.ForgeRecipes.Count > 0;
            guideText.text =
                $"王将の移動　{Key(k.MoveLabel)} でカーソル → 王将で {Key(k.LabelOf(SeatAction.Ok))} → 光っているマスで {Key(k.LabelOf(SeatAction.Ok))}\n" +
                (forge ? $"錬成を選ぶ　{Key(k.LabelOf(SeatAction.ForgeMenu))}　　魔法を選ぶ　{Key(k.LabelOf(SeatAction.MagicMenu))}\n"
                       : $"魔法を選ぶ　{Key(k.LabelOf(SeatAction.MagicMenu))}<size=85%><color=#B0B0BC>（錬成はない）</color></size>\n") +
                $"<size=90%>メニュー：{Key(prev)}・{Key(next)} 選ぶ／{Key(k.LabelOf(SeatAction.Ok))} 決定／{Key(k.LabelOf(SeatAction.Cancel))} 戻る</size>\n" +
                $"取り消し　{Key(k.LabelOf(SeatAction.Cancel))}";
            return;
        }
        guideText.text =
            $"王将の移動　{Key(k.KingMoveLabel)}<size=85%>（斜めも）</size>\n" +
            $"体当たり　{Key(k.AttackLabel)} を押しながら敵の方へ\n" +
            $"錬成を選ぶ　{Key(k.LabelOf(SeatAction.ForgeMenu))}　　魔法を選ぶ　{Key(k.LabelOf(SeatAction.MagicMenu))}\n" +
            $"<size=90%>メニュー：{Key(prev)}・{Key(next)} 選ぶ／{Key(k.LabelOf(SeatAction.Ok))} 決定／{Key(k.LabelOf(SeatAction.Cancel))} 戻る</size>\n" +
            $"時間停止の解除　{Key(k.LabelOf(SeatAction.Release))}" +
            (pad ? "" : "\n<size=85%><color=#B0B0BC>一覧の [ ] のキーで、その錬成・魔法を直接選べる</color></size>");
    }

    static string Key(string label) => $"<color=#FFD400>{label}</color>";

    // 地の色（使える：赤・使えない：黒）と、キーの表示
    void RefreshRows(SkillDeck deck, IReadOnlyList<ForgeRecipe> recipes)
    {
        SeatKeys keys = gameSystem.KeysOf(PlayerType.Player1);
        WriteGuide(keys);
        for (int r = 0; r < magicOrder.Count; r++)
        {
            int slot = magicOrder[r];
            SkillDefinition skill = deck.skills[slot];
            int usable = gameSystem.IsSkillUsable(skill) ? 1 : 0;
            if (usable != magicUsable[r])
            {
                magicUsable[r] = usable;
                PaintBase(magicNow[r], usable == 1);
            }
            string key = keys != null ? keys.SkillLabel(slot) : "";
            string note = StatusNote(skill);
            string sub = key.Length > 0 ? $"[{key}]" + note : note;
            if (sub != magicKeys[r])
            {
                magicKeys[r] = sub;
                if (UsesCells) magicNow[r].label.text = LoadoutCells.Label(skill.skillName, key);
                else magicNow[r].label.text = sub.Length > 0 ? $"{skill.skillName}\n<size=62%><color=#C8C8D2>{sub}</color></size>" : skill.skillName;
            }
        }
        for (int r = 0; r < forgeOrder.Count; r++)
        {
            int index = forgeOrder[r];
            ForgeRecipe recipe = recipes[index];
            int usable = gameSystem.IsForgeUsable(recipe) ? 1 : 0;
            if (usable != forgeUsable[r])
            {
                forgeUsable[r] = usable;
                PaintBase(forgeNow[r], usable == 1);
            }
            string key = gameSystem.ForgeHotkeyLabel(index);
            if (key != forgeKeys[r])
            {
                forgeKeys[r] = key;
                if (UsesCells) forgeNow[r].label.text = key.Length > 0 ? $"{PieceNames.Short(recipe.pieceType)}\n<size=60%><color=#C8C8D2>[{key}]</color></size>" : PieceNames.Short(recipe.pieceType);
                else forgeNow[r].label.text = key.Length > 0 ? $"{recipe.label} <size=62%><color=#C8C8D2>[{key}]</color></size>" : recipe.label;
            }
        }
    }

    // 魔法の状態（盾：王将に張り直せるまでのターン数／超常魔法：使用済み・未解放。それ以外は ""）
    string StatusNote(SkillDefinition skill)
    {
        if (skill.effect is ShieldEffect)
        {
            int wait = gameSystem.KingShieldWait(PlayerType.Player1);
            return wait > 0 ? $"（王将はあと {wait} ターン）" : "";
        }
        if (skill.rank != SkillRank.Transcendent) return "";
        if (gameSystem.IsTranscendentUsed(PlayerType.Player1)) return "（使用済み）";
        return gameSystem.IsTranscendentUnlocked(PlayerType.Player1) ? "" : "（未解放）";
    }

    internal static void PaintBase(Row row, bool usable)
    {
        row.background.color = usable ? UsableColor : UnusableColor;
        row.cost.color = usable ? UsableCostColor : UnusableCostColor;
        row.label.alpha = usable ? 1f : 0.6f;
        if (row.icon != null) row.icon.color = WithAlpha(row.icon.color, usable ? 1f : 0.55f);
    }

    static void PaintFrame(Row row, bool picked)
    {
        // Outline は値を書くたびに頂点を作り直すので、変わったときだけ呼ぶ（呼び出し側で比べている）
        row.frame.effectColor = picked ? PickColor : FrameColor;
        row.frame.effectDistance = picked ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
    }

    void OnMagicRowClicked(int row)
    {
        RuntimeUi.ClearUiSelection();
        if (row < magicOrder.Count) gameSystem.OnSkillSlotClicked(magicOrder[row]);
    }

    void OnForgeRowClicked(int row)
    {
        RuntimeUi.ClearUiSelection();
        if (row < forgeOrder.Count) gameSystem.Forge(gameSystem.ForgeRecipes[forgeOrder[row]]);
    }

    // 錬成した：その行が弾む
    void OnForged(PlayerType owner, ForgeRecipe recipe)
    {
        for (int r = 0; r < forgeOrder.Count; r++)
        {
            if (gameSystem.ForgeRecipes[forgeOrder[r]] != recipe) continue;
            RectTransform rt = (RectTransform)forgeNow[r].button.transform;
            rt.DOKill(true);
            rt.localScale = Vector3.one;
            rt.DOPunchScale(Vector3.one * 0.1f, 0.35f, 8, 0.6f).SetLink(rt.gameObject);
        }
    }

    static int DeckHash(SkillDeck deck)
    {
        if (deck == null || deck.skills == null) return 0;
        int h = 17;
        foreach (SkillDefinition s in deck.skills) h = h * 31 + (s != null ? s.GetInstanceID() : 0);
        return h;
    }

    // ------------------------------------------------------------
    //  説明欄
    // ------------------------------------------------------------

    void ShowMagicInfo(SkillDefinition skill, bool refresh)
    {
        bool show = skill != null;
        if (magicInfo.root.activeSelf != show) magicInfo.root.SetActive(show);
        if (!show)
        {
            infoSkill = null;
            return;
        }
        bool changed = skill != infoSkill;
        if (changed)
        {
            infoSkill = skill;
            magicInfo.bar.color = skill.color;
            magicInfo.title.text = $"<size=70%><color=#{ColorUtility.ToHtmlStringRGB(SkillRanks.ColorOf(skill.rank))}>{SkillRanks.Label(skill.rank)}</color></size>  {skill.skillName}";
            magicInfo.cost.text = CostText(skill.cost);
            bool picks = skill.effect != null && skill.effect.TargetCount > 0;
            string how = gameSystem.AutoTargetsKing(skill)
                ? (skill.effect.AimsDirection ? "決定後、向きを選ぶ"
                    : skill.effect.UsesDestination ? $"決定後、{skill.effect.DestinationName}を選ぶ" : "決定するとすぐ発動")
                : picks ? "決定後、マスを選ぶ" : "決定するとすぐ発動";
            magicInfo.body.text = $"{RulesBook.RaidMagicText(skill, shogi) ?? RulesBook.MagicDescription(skill)}\n<color=#B0B0BC><size=90%>{how}</size></color>";
        }
        if (changed || refresh)
        {
            string reason = gameSystem.SkillBlockReasonOf(skill);
            string state = reason == null ? $"<color={OkColor}>○ 今使える</color>" : $"<color={NgColor}>× {reason}</color>";
            if (state != infoSkillState)
            {
                infoSkillState = state;
                magicInfo.state.text = state;
            }
        }
    }

    void ShowForgeInfo(ForgeRecipe recipe, bool refresh)
    {
        bool show = recipe != null;
        if (forgeInfo.root.activeSelf != show) forgeInfo.root.SetActive(show);
        if (!show)
        {
            infoRecipe = null;
            return;
        }
        bool changed = recipe != infoRecipe;
        if (changed)
        {
            infoRecipe = recipe;
            forgeInfo.bar.color = ForgeBarColor;
            forgeInfo.title.text = $"<size=70%><color=#FFB74D>錬成駒</color></size>  {PieceNames.Full(recipe.pieceType)}";
            forgeInfo.cost.text = CostText(recipe.cost);
            // 狙撃手は狙撃、火薬は爆発のダメージ（どちらも動いて攻撃しない）。棋士戦はボスの HP がないので出さない
            int damage = recipe.pieceType == PieceType.Sniper ? RaidRules.SnipeBossDamage
                : recipe.pieceType == PieceType.Gunpowder ? RaidRules.ExplosionBossDamage
                : RaidRules.PieceBossDamage(recipe.pieceType, false);
            forgeInfo.body.text = RulesBook.PieceDescription(recipe.pieceType, recipe) +
                                  (shogi ? "" : $"\n<color=#B0B0BC><size=90%>ボスに {damage} ダメージ</size></color>");
        }
        if (changed || refresh)
        {
            string reason = gameSystem.ForgeBlockReasonOf(recipe);
            string state = reason == null ? $"<color={OkColor}>○ 今錬成できる</color>" : $"<color={NgColor}>× {reason}</color>";
            if (state != infoRecipeState)
            {
                infoRecipeState = state;
                forgeInfo.state.text = state;
            }
        }
    }

    // ------------------------------------------------------------
    //  見た目の部品（選ぶ帯 DirectMenuPickerView と共通）
    // ------------------------------------------------------------

    public static string CostText(int cost) => $"{cost}<size=60%> エナジー</size>";

    // 魔法のアイコン：絵があれば絵、なければ黄色の四角に名前の 1 文字目（スキルボタンと同じ）
    public static void SetSkillIcon(Image icon, TextMeshProUGUI glyph, SkillDefinition skill)
    {
        bool hasArt = skill.icon != null;
        icon.sprite = skill.icon;
        icon.preserveAspect = true;
        icon.color = hasArt ? Color.white : RuntimeUi.ArcadeYellow;
        if (glyph != null)
        {
            glyph.gameObject.SetActive(!hasArt);
            glyph.text = !hasArt && !string.IsNullOrEmpty(skill.skillName) ? skill.skillName.Substring(0, 1) : "";
        }
    }

    // 錬成駒のアイコン：レシピの絵（オリジナル駒）、なければ盤の駒の絵（通常の駒）
    public static void SetPieceIcon(Image icon, TextMeshProUGUI glyph, ForgeRecipe recipe, GameBoard board)
    {
        Sprite art = recipe.icon != null ? recipe.icon : board != null ? board.PieceIcon(recipe.pieceType) : null;
        icon.sprite = art;
        icon.preserveAspect = true;
        icon.color = art != null ? Color.white : RuntimeUi.ArcadeYellow;
        if (glyph != null)
        {
            glyph.gameObject.SetActive(art == null);
            glyph.text = art == null ? PieceNames.Short(recipe.pieceType).Substring(0, 1) : "";
        }
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }
}

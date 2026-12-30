using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using TMPro;

// 対局画面の左右の列（どのモードも同じ。討伐任務の画面がもとで、通常対局はその派生。操作は GameSystem.DirectKing.cs）。
//  ・盤の上の帯に相手・下の帯に自分の、HP とエナジー（HudBar。討伐任務は BossView・RealtimeHudView、ほかは MatchSeatPanel が出す）
//  ・左の列：経過時間（RealtimeHudView）の下に「魔法スキル」の一覧、その下にボスの補足（BossView。あるときだけ）、左下に魔法の説明欄
//  ・右の列：「駒錬成」の一覧、その下に操作方法の欄（一覧の高さに合わせて置き直す）、プレイヤーのパネル（RealtimeHudView が raidSeatSlot へ置き直す）、
//    右下に錬成駒の説明欄
//  一覧の 1 行が、編成した魔法・錬成できる駒 1 つ（アイコン・名前・キーボードのキー・コスト）。
//  今使える（エナジーが足りる・効果の対象がある など）行は地が赤、使えない行は黒。並びはコストの安い順（メニュー・リングと同じ）。
//  メニューで選んでいる行は黄色の枠。行をクリックしても使える（魔法：スキルボタンと同じ・錬成：置くマスの選択へ）
//  説明欄は、そのリング（魔法：LB・錬成：RB）で選んでいる間だけ出す（選んでいるものの名前・コスト・説明・今使えるか）。
//  一覧・説明欄・プレイヤーのパネルは、列の中で上から順に重ならない位置に置いてある
//  以前の対局の部品（スキルボタン・錬成パネル・操作の説明など。hiddenInRaid）は、どのモードでも隠す
// 部品は Board シーンの RaidHud（RaidHudCanvas）に置いてある。行は最大の数（魔法 5・錬成 11）だけ置いてあり、使う数だけ出す。魔法が 6 つ以上なら、同じ場所に小さいマス（LoadoutCells）で 2 列に並べる。
// RaidHudCanvas はシーンでは非表示にしてある（エディターで以前の部品と重ならないように）。対局の始めに出す
//
// 通常対局も同じ並び。違うところ：
//  ・左の列の魔法の一覧の上に相手のパネル、プレイヤーのパネルの場所に自分のパネルを出す（MatchSeatPanel。名前・持ち駒など）
//  ・錬成は、編成で選んだ駒のあとに、持ち駒にあるほかの駒も並ぶ（全部で 15 種まで）ので、行の代わりに小さいマス（LoadoutCells）で並べる。持ち駒は枚数を出す（エナジーなしで置ける）
//  ・本将棋型の 2人で対戦は、手番が替わるたびに、手番の人の側から見た表示に替わる
//  ・合戦将棋型の 2人で対戦（GameSystem.SplitsHud）は、左の列に先手・右の列に後手の、パネル・魔法・錬成・操作方法を出す
//    （この部品を複製して、1 つずつ受け持つ。説明欄は操作方法の欄に重ねて出す）
//
// 棋士戦（本将棋型の討伐任務）も同じ一覧・説明欄・メニューの操作を使う（ほかのボスと同じ見た目と操作）。違うところ：
//  ・経過時間の欄がないので、魔法の一覧と説明欄を左の列の上へ詰める
//  ・錬成できないとき（HARD 以上・設定で切ったとき）は、錬成の一覧に「棋士戦では錬成できません」の行だけを出す
//  ・合戦将棋型の HUD（RealtimeHudView）がないので、プレイヤーのパネル（MatchSeatPanel）を RaidSeatSlot にここで作る。
//    案内文（HandUIManager）は画面の真ん中には出さず、このパネルに出す
public class RaidLoadoutView : MonoBehaviour
{
    // 行・リングの地の色（使える：赤・使えない：黒）と、選んでいるものの枠の色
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

    [Header("対局の間は隠す（以前の対局の部品：錬成パネル・操作の説明・ポイント・スキルの見出し）")]
    [SerializeField] private GameObject[] hiddenInRaid;

    // 今使っている行：ふだんはシーンの行。数が多いとき（通常対局の錬成・自由練習の全魔法と全錬成駒）は、同じ場所に並べた小さいマス（LoadoutCells）
    private Row[] magicNow;
    private Row[] forgeNow;
    private LoadoutCells magicCells;
    private LoadoutCells forgeCells;

    private bool begun;
    private bool shogi;              // 棋士戦（GameSystem.IsShogiBoss）
    private bool versus;             // 通常対局（GameSystem.IsVersus）
    private bool split;              // 合戦将棋型の 2人で対戦：この部品は fixedSide の分だけを、1 つの列に出す
    private PlayerType? fixedSide;
    private PlayerType shownSide;
    private MatchSeatPanel seatPanel; // 自分のパネル（通常対局・棋士戦。盤上のボスと戦う討伐任務は RealtimeHudView が出す）
    private MatchSeatPanel foePanel;  // 相手のパネル（通常対局。左の列の魔法の一覧の上）

    // この一覧に出している側（リング RingMenuView も同じ側のメニューを出す）
    public PlayerType Side => fixedSide ?? gameSystem.HudSide;
    private readonly List<int> magicOrder = new List<int>(); // 行 i に出す魔法の枠の番号
    private readonly List<int> forgeOrder = new List<int>(); // 行 i に出すレシピの番号
    private SkillDeck shownDeck;
    private int shownDeckHash;
    private IReadOnlyList<ForgeRecipe> shownRecipes;
    private int shownRecipeCount;
    private int shownForgeMask; // 錬成の一覧に出している駒（通常対局は、持ち駒によって増える）

    // 前回の表示（変わったときだけ書き直す）
    private int[] magicUsable; // -1 = まだ書いていない・0 = 使えない・1 = 使える
    private int[] forgeUsable;
    private string[] magicKeys;
    private string[] forgeKeys;
    private int[] forgeHands;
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
        forgeHands = new int[forgeNow.Length];
    }

    void OnDestroy()
    {
        if (gameSystem != null)
        {
            gameSystem.Forged -= OnForged;
            gameSystem.StateImported -= OnStateImported;
        }
    }

    // 対局が始まった（対局の準備のあと、最初の Update）：以前の部品を隠して一覧を出す
    void Begin()
    {
        begun = true;
        shogi = gameSystem.IsShogiBoss;
        versus = gameSystem.IsVersus;
        split = gameSystem.SplitsHud;
        if (split && !fixedSide.HasValue)
        {
            // 後手の分を複製する（始める前の、シーンのままの形で）
            fixedSide = PlayerType.Player1;
            GameObject copy = Instantiate(gameObject, transform.parent);
            copy.name = gameObject.name + " (後手)";
            copy.GetComponent<RaidLoadoutView>().fixedSide = PlayerType.Player2;
        }
        gameSystem.HidesSkillSlots = true;
        gameSystem.UpdateActivePlayerSkillUI();
        foreach (GameObject obj in hiddenInRaid)
        {
            if (obj != null) obj.SetActive(false);
        }
        canvas.gameObject.SetActive(true);
        if (split) ArrangeInColumn(Side == PlayerType.Player2);
        else if (shogi) ArrangeForShogi();
        else if (!versus) SetTop(MagicList, BelowClock); // 盤上のボスと戦う討伐任務
        if (shogi || versus) AddSeatPanels();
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
            if (gameSystem.Match == null) return; // 対局の準備がまだ
            Begin();
        }

        // 出す側（本将棋型の 2人で対戦の手番）・編成・錬成できる駒が変わった（棋譜の再生の準備など）：並べ直す
        SkillDeck deck = gameSystem.GetSkillDeck(Side);
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        if (Side != shownSide || deck != shownDeck || DeckHash(deck) != shownDeckHash || recipes != shownRecipes || recipes.Count != shownRecipeCount || ForgeMask(recipes) != shownForgeMask) Rebuild();

        // メニューで選んでいる行の枠（メニューの操作にすぐ合わせる）
        int magicPick = gameSystem.SkillMenuIndexOf(Side);
        int forgePick = gameSystem.ForgeMenuIndexOf(Side);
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
            if (foePanel != null) foePanel.Refresh(BoardZones.Opponent(Side));
        }
        if (seatPanel != null) seatPanel.Refresh(Side);

        // 説明欄：魔法のリングで選んでいる間は左下、錬成のリングで選んでいる間は右下
        DirectMenu menu = gameSystem.DirectMenuOf(Side);
        SkillDefinition skill = menu == DirectMenu.Magic && magicPick >= 0 ? deck.skills[magicPick] : null;
        ForgeRecipe recipe = (menu == DirectMenu.Forge || menu == DirectMenu.ForgePlace) && forgePick >= 0 ? recipes[forgePick] : null;
        ShowMagicInfo(skill, refresh);
        ShowForgeInfo(recipe, refresh);
        if (split && guide.gameObject.activeSelf == (skill != null || recipe != null)) guide.gameObject.SetActive(skill == null && recipe == null); // 説明欄は操作方法の欄に重ねて出す
    }

    // ------------------------------------------------------------
    //  一覧
    // ------------------------------------------------------------

    // 行を並べ直す（コストの安い順）。行の中身（名前・アイコン・コスト）はここで書き、色・枠は次の Update で書く
    void Rebuild()
    {
        shownSide = Side;
        SkillDeck deck = gameSystem.GetSkillDeck(Side);
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        shownDeck = deck;
        shownDeckHash = DeckHash(deck);
        shownRecipes = recipes;
        shownRecipeCount = recipes.Count;
        shownForgeMask = ForgeMask(recipes);
        gameSystem.GetSkillMenuOrder(Side, magicOrder);
        gameSystem.GetForgeMenuOrder(Side, forgeOrder);
        forgeOrder.RemoveAll(i => !gameSystem.IsForgeShown(Side, recipes[i]));
        UseCells(split || magicOrder.Count > magicRows.Length, gameSystem.TutorialAllUsable || versus || forgeOrder.Count > forgeRows.Length);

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
            row.cost.text = RowCost(skill.cost, MagicInCells);
        }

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
            row.cost.text = RowCost(recipe.cost, ForgeInCells);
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

    // 錬成の一覧に出す駒の組（変わったら並べ直す）
    int ForgeMask(IReadOnlyList<ForgeRecipe> recipes)
    {
        int mask = 0;
        for (int i = 0; i < recipes.Count; i++)
        {
            if (gameSystem.IsForgeShown(Side, recipes[i])) mask |= 1 << i;
        }
        return mask;
    }

    // 小さいマスで並べる一覧を選ぶ（magic：魔法・forge：錬成）。マスの数・高さは、今の並び（magicOrder・forgeOrder）に合わせる
    //  ・魔法：2 列。編成の 8 つも、自由練習の全部の魔法も、5 行の一覧と同じ高さに収める（一覧の下の説明欄の場所が変わらないように）
    //  ・錬成：3 列。通常対局は、持ち駒で種類が増えると段が増える
    void UseCells(bool magic, bool forge)
    {
        if (magic)
        {
            int lines = Mathf.Max(split ? 3 : 4, Mathf.CeilToInt(magicOrder.Count / 2f));
            if (magicCells != null && magicCells.Rows.Length != lines * 2) Remove(ref magicCells);
            if (magicCells == null) magicCells = LoadoutCells.InList(magicRows[0], lines * 2, 2, 5f, split ? lines * 46f + (lines - 1) * 5f : MagicCellsHeight, OnMagicRowClicked);
        }
        if (forge)
        {
            int lines = Mathf.Max(3, Mathf.CeilToInt(forgeOrder.Count / 3f));
            float line = gameSystem.IsTutorial ? 34f : 42f;
            if (forgeCells != null && forgeCells.Rows.Length != lines * 3) Remove(ref forgeCells);
            if (forgeCells == null) forgeCells = LoadoutCells.InList(forgeRows[0], lines * 3, 3, 3f, lines * line + (lines - 1) * 3f, OnForgeRowClicked);
        }
        if (magicCells != null) magicCells.Root.gameObject.SetActive(magic);
        if (forgeCells != null) forgeCells.Root.gameObject.SetActive(forge);
        if (magic) foreach (Row row in magicRows) row.button.gameObject.SetActive(false);
        if (forge) foreach (Row row in forgeRows) row.button.gameObject.SetActive(false);
        magicNow = magic ? magicCells.Rows : magicRows;
        forgeNow = forge ? forgeCells.Rows : forgeRows;
        if (magicUsable.Length != magicNow.Length)
        {
            magicUsable = new int[magicNow.Length];
            magicKeys = new string[magicNow.Length];
        }
        if (forgeUsable.Length != forgeNow.Length)
        {
            forgeUsable = new int[forgeNow.Length];
            forgeKeys = new string[forgeNow.Length];
            forgeHands = new int[forgeNow.Length];
        }
    }

    static void Remove(ref LoadoutCells cells)
    {
        cells.Root.gameObject.SetActive(false); // 消えるのはフレームの終わりなので、並べ直しに入らないように先に隠す
        Destroy(cells.Root.gameObject);
        cells = null;
    }

    const float MagicCellsHeight = 294f; // 魔法 5 行分（54 × 5 ＋ 間 6 × 4）

    bool MagicInCells => magicCells != null && magicNow == magicCells.Rows;
    bool ForgeInCells => forgeCells != null && forgeNow == forgeCells.Rows;

    // コストの文字（小さいマスは数字だけ）
    static string RowCost(int cost, bool cells) => cells ? cost.ToString() : CostText(cost);

    // ------------------------------------------------------------
    //  棋士戦・通常対局の並び
    // ------------------------------------------------------------

    const float ColumnTop = 16f; // 列の上の余白（錬成の一覧と同じ）
    const float ColumnGap = 14f; // 列の中の部品の間

    const float BelowClock = ColumnTop + RealtimeHudView.ClockHeight + ColumnGap; // 左の列の、経過時間の欄のすぐ下

    RectTransform MagicList => (RectTransform)magicRows[0].button.transform.parent;

    // 棋士戦の並び：魔法の一覧と説明欄を左の列の上へ詰める（経過時間の欄がない）
    void ArrangeForShogi()
    {
        SetTop(MagicList, ColumnTop);
        SetTop((RectTransform)magicInfo.root.transform, ColumnTop + MagicList.rect.height + ColumnGap);
    }

    // 合戦将棋型の 2人で対戦の並び：1 つの列に、上から パネル・魔法・錬成・操作方法（メニューを開いている間は説明欄）。
    // 高さの決まる魔法・錬成の一覧と、その下の欄は PlaceColumn が並べる
    void ArrangeInColumn(bool right)
    {
        foreach (RectTransform rt in new[] { (RectTransform)canvas.transform.Find("RaidSeatSlot"), MagicList, forgeList, guide,
                     (RectTransform)magicInfo.root.transform, (RectTransform)forgeInfo.root.transform })
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(right ? 1f : 0f, 1f);
            rt.anchoredPosition = new Vector2(right ? -ColumnTop : ColumnTop, -ColumnTop);
        }
        guideBottom = 1080f - ColumnTop;
        if (!right) ArrangeCornerButtons();
    }

    // 合戦将棋型の 2人で対戦：一覧の高さに合わせて、列の部品を上から順に置く
    void PlaceColumn()
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(MagicList);
        LayoutRebuilder.ForceRebuildLayoutImmediate(forgeList);
        float top = ColumnTop;
        foreach (RectTransform rt in new[] { (RectTransform)canvas.transform.Find("RaidSeatSlot"), MagicList, forgeList })
        {
            SetTop(rt, top);
            top += rt.rect.height + ColumnGap;
        }
        foreach (RectTransform rt in new[] { guide, (RectTransform)magicInfo.root.transform, (RectTransform)forgeInfo.root.transform })
        {
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, 220f);
            SetTop(rt, top);
        }
    }

    // 自分のパネル（RaidSeatSlot）と、通常対局の相手のパネル（左の列の魔法の一覧の上）を作る
    void AddSeatPanels()
    {
        // 案内文は画面の真ん中ではなく、プレイヤーのパネルに出す（ほかのボスと同じ）
        if (HandUIManager.Instance != null) HandUIManager.Instance.SetStatusVisible(false);

        Transform slot = canvas.transform.Find("RaidSeatSlot");
        if (slot == null)
        {
            Debug.LogWarning("RaidHud に RaidSeatSlot がないので、プレイヤーのパネルを出せません");
            return;
        }
        if (versus && !split && !gameSystem.IsTutorial)
        {
            // 通常対局は、持ち駒と案内文が入るように、操作方法の欄を詰めてパネルを高くする
            RectTransform seat = (RectTransform)slot;
            float extra = guideBottom - VersusGuideBottom;
            guideBottom = VersusGuideBottom;
            seat.anchoredPosition += new Vector2(0f, extra * seat.pivot.y);
            seat.sizeDelta += new Vector2(0f, extra);
        }
        seatPanel = new MatchSeatPanel(gameSystem, magicInfo.root, slot, canvas.transform, false, split && Side == PlayerType.Player2);
        if (!versus || split) return;
        GameObject foe = new GameObject("FoeSeatSlot", typeof(RectTransform));
        foe.layer = slot.gameObject.layer;
        RectTransform rt = (RectTransform)foe.transform;
        rt.SetParent(canvas.transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        float top = gameSystem.IsRealtime ? BelowClock : ColumnTop; // 合戦将棋型は、上に経過時間の欄がある
        rt.anchoredPosition = new Vector2(ColumnTop, -top);
        rt.sizeDelta = new Vector2(358f, FoeSlotBottom - top);
        foePanel = new MatchSeatPanel(gameSystem, magicInfo.root, rt, canvas.transform, true, true);
    }

    const float VersusGuideBottom = 518f; // 通常対局の、操作方法の欄の下端
    const float FoeSlotBottom = 320f;     // 通常対局の、相手のパネルの下端（この下に魔法の一覧）
    // 左下の「棋譜」「ルール」を横に並べて、左の列の説明欄に重ならないようにする
    static void ArrangeCornerButtons()
    {
        KifuMenuView kifu = FindAnyObjectByType<KifuMenuView>();
        RulesOverlayView rules = FindAnyObjectByType<RulesOverlayView>();
        if (kifu == null || rules == null) return;
        RectTransform a = rules.ButtonRect, b = kifu.ButtonRect;
        a.sizeDelta = b.sizeDelta = new Vector2(166f, a.sizeDelta.y);
        b.anchoredPosition = a.anchoredPosition + new Vector2(182f, 0f);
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
        row.label.text = "<size=85%>棋士戦では使えない</size>";
        row.cost.text = "";
        PaintBase(row, false);
    }

    // ------------------------------------------------------------
    //  操作方法の欄
    // ------------------------------------------------------------

    // 錬成の一覧のすぐ下から guideBottom までに置く（一覧の行の数で高さが変わるので、並べ直すたびに置き直す）
    void PlaceGuide()
    {
        if (split)
        {
            PlaceColumn();
            return;
        }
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
        string ring = $"{Key(k.RingLabel(false))} 魔法";
        if (!gameSystem.IsRealtime)
        {
            // 本将棋型：駒（棋士戦は王将だけ）はカーソルで選んで動かす。錬成は使えるとき（棋士戦は NORMAL の設定）だけ案内する
            bool forge = gameSystem.ForgeRecipes.Count > 0;
            string piece = shogi ? "王将" : "駒";
            if (forge) ring += $"　　{Key(k.RingLabel(true))} {ForgeWord}";
            guideText.text =
                $"{piece}の移動　{Key(k.MoveLabel)} でカーソル → {piece}で {Key(k.LabelOf(SeatAction.Ok))} → 光っているマスで {Key(k.LabelOf(SeatAction.Ok))}\n" +
                $"{ring}\n<size=90%>{RingHow(k)}</size>\n" +
                $"取り消し　{Key(k.LabelOf(SeatAction.Cancel))}";
            return;
        }
        ring += $"　　{Key(k.RingLabel(true))} {ForgeWord}";
        guideText.text =
            $"移動　{Key(k.KingMoveLabel)}<size=85%>（斜めも）</size>\n" +
            $"攻撃　{Key(k.AttackLabel)} を押しながら敵の方へ\n" +
            $"{ring}\n<size=90%>{RingHow(k)}</size>\n" +
            $"停止世界を解除　{Key(k.LabelOf(SeatAction.Release))}" +
            (pad ? "" : "\n<size=85%><color=#B0B0BC>一覧の [ ] のキーでも選べる</color></size>");
    }

    // リングの使い方（「押したまま左スティックで選び、離して決定」）
    static string RingHow(SeatKeys k) => $"押したまま {Key(k.RingPickLabel)} で選び、離して決定";

    // 錬成のリングの呼び名（通常対局は、持ち駒も錬成のリングから置く）
    string ForgeWord => versus ? "錬成・持ち駒" : "錬成";

    static string Key(string label) => $"<color=#FFD400>{label}</color>";

    // 地の色（使える：赤・使えない：黒）と、キーの表示
    void RefreshRows(SkillDeck deck, IReadOnlyList<ForgeRecipe> recipes)
    {
        SeatKeys keys = gameSystem.KeysOf(Side);
        WriteGuide(keys);
        for (int r = 0; r < magicOrder.Count; r++)
        {
            int slot = magicOrder[r];
            SkillDefinition skill = deck.skills[slot];
            int usable = gameSystem.IsSkillUsable(Side, skill) ? 1 : 0;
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
                if (MagicInCells) magicNow[r].label.text = LoadoutCells.Label(skill.skillName, key);
                else magicNow[r].label.text = sub.Length > 0 ? $"{skill.skillName}\n<size=62%><color=#C8C8D2>{sub}</color></size>" : skill.skillName;
            }
        }
        for (int r = 0; r < forgeOrder.Count; r++)
        {
            int index = forgeOrder[r];
            ForgeRecipe recipe = recipes[index];
            int usable = gameSystem.IsForgeUsable(Side, recipe) ? 1 : 0;
            if (usable != forgeUsable[r])
            {
                forgeUsable[r] = usable;
                PaintBase(forgeNow[r], usable == 1);
            }
            string key = gameSystem.ForgeHotkeyLabel(Side, index);
            int hand = versus ? gameSystem.PlaceableHandOf(Side, recipe) : 0; // 持ち駒の枚数（エナジーなしで置ける）
            if (key != forgeKeys[r] || hand != forgeHands[r])
            {
                forgeKeys[r] = key;
                forgeHands[r] = hand;
                if (ForgeInCells)
                {
                    string sub = (key.Length > 0 ? $"<color=#C8C8D2>[{key}]</color>" : "") + (hand > 0 ? $"<color={OkColor}>持駒×{hand}</color>" : "");
                    forgeNow[r].label.text = sub.Length > 0 ? $"{PieceNames.Short(recipe.pieceType)}\n<size=60%>{sub}</size>" : PieceNames.Short(recipe.pieceType);
                    forgeNow[r].cost.text = hand > 0 ? "0" : recipe.cost.ToString();
                }
                else forgeNow[r].label.text = key.Length > 0 ? $"{recipe.label} <size=62%><color=#C8C8D2>[{key}]</color></size>" : recipe.label;
            }
        }
    }

    // 魔法の状態（盾：王将に張り直せるまでのターン数／超常魔法：使用済み・未解放。それ以外は ""）
    string StatusNote(SkillDefinition skill)
    {
        if (skill.effect is ShieldEffect)
        {
            int wait = gameSystem.KingShieldWait(Side);
            return wait > 0 ? $"（王将はあと {wait} ターン）" : "";
        }
        if (skill.rank != SkillRank.Transcendent) return "";
        if (gameSystem.IsTranscendentUsed(Side)) return "（使用済み）";
        return gameSystem.IsTranscendentUnlocked(Side) ? "" : "（未解放）";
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
        if (row < magicOrder.Count) gameSystem.ClickSkillRow(Side, magicOrder[row]);
    }

    void OnForgeRowClicked(int row)
    {
        RuntimeUi.ClearUiSelection();
        if (row < forgeOrder.Count) gameSystem.ClickForgeRow(Side, gameSystem.ForgeRecipes[forgeOrder[row]]);
    }

    // 錬成した：その行が弾む
    void OnForged(PlayerType owner, ForgeRecipe recipe)
    {
        if (owner != Side) return;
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
            magicInfo.body.text = $"{RulesBook.RaidMagicText(skill, !gameSystem.IsRealtime, versus) ?? RulesBook.MagicDescription(skill)}\n<color=#B0B0BC><size=90%>{how}</size></color>";
        }
        if (changed || refresh)
        {
            string reason = gameSystem.SkillBlockReasonOf(Side, skill);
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
            // 狙撃手は狙撃、火薬は爆発のダメージ（どちらも動いて攻撃しない）。棋士戦・通常対局はボスの HP がないので出さない
            int damage = recipe.pieceType == PieceType.Sniper ? RaidRules.SnipeBossDamage
                : recipe.pieceType == PieceType.Gunpowder ? RaidRules.ExplosionBossDamage
                : RaidRules.PieceBossDamage(recipe.pieceType, false);
            forgeInfo.body.text = RulesBook.PieceDescription(recipe.pieceType, recipe) +
                                  (shogi || versus ? "" : $"\n<color=#B0B0BC><size=90%>ボスに {damage} ダメージ</size></color>");
        }
        if (changed || refresh)
        {
            int hand = versus ? gameSystem.PlaceableHandOf(Side, recipe) : 0;
            forgeInfo.cost.text = hand > 0 ? HandText(hand) : CostText(recipe.cost);
            string reason = gameSystem.ForgeBlockReasonOf(Side, recipe);
            string state = hand > 0 ? $"<color={OkColor}>○ 持ち駒から、エナジーなしで置ける</color>" : reason == null ? $"<color={OkColor}>○ 今錬成できる</color>" : $"<color={NgColor}>× {reason}</color>";
            if (state != infoRecipeState)
            {
                infoRecipeState = state;
                forgeInfo.state.text = state;
            }
        }
    }

    // ------------------------------------------------------------
    //  見た目の部品（リング RingMenuView と共通）
    // ------------------------------------------------------------

    public static string HandText(int hand) => $"持駒<size=80%>×{hand}</size>";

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

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using TMPro;

// 王将の近くに出す錬成・魔法のリング（どのモードでも。操作は GameSystem.Ring.cs、方向と並びは RingMenu.cs）。
//  ・だれのリングを出すかは、同じ部品の一覧（RaidLoadoutView.Side）と同じ。合戦将棋型の 2人で対戦は、先手・後手のリングが 1 つずつ（RaidLoadoutView が複製する）
//  ・8 枚のカードを、上から時計回りに固定の場所へ並べる（コストの安い順。4 つ以下なら上下左右）。場所は対局の間変わらない
//  ・カード 1 枚：アイコン・名前・コスト。今使えるものは地が赤、使えないものは黒（左右の一覧 RaidLoadoutView と同じ色）。選んでいるものは黄色の枠で少し大きく
//  ・真ん中に、選んでいるものの名前とコスト（使えないときは理由）
//  ・王将の上（入らなければ下）に出す。左右の列（一覧・説明欄）にかからないように、横は盤の側の範囲に収める
//  ・置くマス・対象のマスを選んでいる間は出さない（説明欄は出たまま）
// 部品は Board シーンの RaidHud（RaidHudCanvas）に置いてある
public class RingMenuView : MonoBehaviour
{
    [Header("References（未指定ならシーンから探す）")]
    [SerializeField] private GameSystem gameSystem;
    [SerializeField] private GameBoard gameBoard;
    [SerializeField] private Camera boardCamera; // 盤を映すカメラ（未指定なら Camera.main）

    // カード 1 枚の部品
    [System.Serializable]
    private class Card
    {
        public RectTransform rect;
        public CanvasGroup group;
        public Image background;
        public Outline frame;
        public Image icon;
        public TextMeshProUGUI glyph; // 絵のないもの：名前の 1 文字目
        public TextMeshProUGUI label;
        public TextMeshProUGUI cost;
    }

    [Header("シーンの部品（RaidHudCanvas）")]
    [SerializeField] private RectTransform panel;       // リング全体（Canvas の中央を基準に、pivot は下端の中央）
    [SerializeField] private Card[] cards;              // 8 枚：上から時計回り（場所は RingMenu.DirOfSlot と同じ順）
    [SerializeField] private TextMeshProUGUI title;     // 真ん中の上：「魔法　1 / 2」
    [SerializeField] private TextMeshProUGUI pickName;  // 真ん中：選んでいるものの名前
    [SerializeField] private TextMeshProUGUI pickState; // 真ん中の下：コスト・使えない理由
    [SerializeField] private TextMeshProUGUI hint;      // 下端の操作の案内

    [Header("Layout（Canvas の基準解像度 1920×1080 でのピクセル）")]
    [SerializeField] private float sideColumnWidth = 390f; // 画面の左右の列の幅（リングはその内側に収める）
    [SerializeField] private float kingGap = 6f;           // 王将のマスとの間
    [SerializeField] private float pickScale = 1.12f;      // 選んでいるカードの大きさ

    static readonly Color FrameColor = new Color(1f, 1f, 1f, 0.3f);

    // 出しているリング（出していなければ null。チュートリアルの吹き出しが、重ならないようによける）
    public RectTransform OpenBand => panel != null && panel.gameObject.activeInHierarchy ? panel : null;

    private readonly List<int> order = new List<int>();        // 並び（錬成：ForgeRecipes の番号・魔法：編成の枠の番号）
    private readonly int[] shownItem = new int[RingMenu.Slots]; // 場所ごとに出している番号（-1 = 出さない）
    private readonly int[] shownUsable = new int[RingMenu.Slots]; // -1 = まだ書いていない・0 = 使えない・1 = 使える
    private DirectMenu shownMenu = DirectMenu.None;
    private int shownPage;
    private int shownPick;
    private bool shownHolding;
    private string shownState;
    private float nextRefresh;
    private RectTransform canvasRect;
    private RaidLoadoutView loadout;
    private PlayerType side; // このフレームに出しているリングの持ち主

    void Start()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        if (gameBoard == null) gameBoard = FindAnyObjectByType<GameBoard>();
        loadout = GetComponent<RaidLoadoutView>();
        Canvas c = panel.GetComponentInParent<Canvas>(true); // RaidHudCanvas はシーンでは非表示（対局の始めに出る）
        canvasRect = c != null ? (RectTransform)c.rootCanvas.transform : null;
        panel.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (gameSystem == null || canvasRect == null) return;
        side = loadout != null ? loadout.Side : gameSystem.HudSide;
        GamePiece king = gameSystem.MenuKingOf(side);
        RingMenu ring = gameSystem.RingOf(side);
        bool show = king != null && ring != null && gameSystem.IsPickerOpenFor(side);
        if (panel.gameObject.activeSelf != show)
        {
            panel.gameObject.SetActive(show);
            panel.DOKill(true);
            if (show)
            {
                // 開いた：少し小さいところから広げる
                panel.localScale = Vector3.one * 0.85f;
                panel.DOScale(1f, 0.1f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(panel.gameObject);
            }
        }
        if (!show)
        {
            shownMenu = DirectMenu.None;
            return;
        }

        DirectMenu menu = gameSystem.DirectMenuOf(side);
        bool forge = menu == DirectMenu.Forge;
        int pick = forge ? gameSystem.ForgeMenuIndexOf(side) : gameSystem.SkillMenuIndexOf(side);
        bool changed = menu != shownMenu || ring.Page != shownPage;
        bool refresh = Time.unscaledTime >= nextRefresh; // 使えるかは 0.1 秒ごと（魔法の効果の対象を調べるので毎フレームは調べない）
        if (changed || refresh)
        {
            nextRefresh = Time.unscaledTime + 0.1f;
            Fill(forge, ring.Page, changed);
            RefreshUsable(forge);
        }
        if (changed || refresh || pick != shownPick || ring.Holding != shownHolding)
        {
            if (changed || pick != shownPick) ShowPick(pick, changed);
            WriteTexts(forge, ring, pick);
        }
        shownMenu = menu;
        shownPage = ring.Page;
        shownPick = pick;
        shownHolding = ring.Holding;

        Place(king);
    }

    // カードの中身（アイコン・名前・コスト）を、並びの場所に入れる
    void Fill(bool forge, int page, bool all)
    {
        gameSystem.GetRingOrder(side, forge, order);
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        SkillDeck deck = gameSystem.GetSkillDeck(side);
        for (int slot = 0; slot < cards.Length; slot++)
        {
            int item = ItemAt(slot, page);
            if (item >= 0 && !gameSystem.IsRingItemShown(side, forge, item)) item = -1;
            if (!all && item == shownItem[slot] && !forge) continue; // 錬成は、持ち駒の枚数が変わるので毎回書く
            Card card = cards[slot];
            if (all || item != shownItem[slot]) shownUsable[slot] = -1;
            bool fresh = shownUsable[slot] < 0;
            shownItem[slot] = item;
            if (card.rect.gameObject.activeSelf != item >= 0) card.rect.gameObject.SetActive(item >= 0);
            if (item < 0) continue;
            if (forge)
            {
                ForgeRecipe r = recipes[item];
                if (fresh)
                {
                    RaidLoadoutView.SetPieceIcon(card.icon, card.glyph, r, gameBoard);
                    card.label.text = PieceNames.Full(r.pieceType);
                }
                int hand = gameSystem.PlaceableHandOf(side, r);
                card.cost.text = hand > 0 ? RaidLoadoutView.HandText(hand) : r.cost.ToString();
            }
            else
            {
                SkillDefinition s = deck.skills[item];
                RaidLoadoutView.SetSkillIcon(card.icon, card.glyph, s);
                card.label.text = s.skillName;
                card.cost.text = s.cost.ToString();
            }
        }
    }

    // 場所 slot に出す番号（なければ -1）
    int ItemAt(int slot, int page)
    {
        int index;
        if (order.Count <= RingMenu.FourWayMax) index = slot % 2 == 0 ? slot / 2 : -1;
        else index = page * RingMenu.Slots + slot;
        return index >= 0 && index < order.Count ? order[index] : -1;
    }

    // 地の色（使える：赤・使えない：黒）
    void RefreshUsable(bool forge)
    {
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        SkillDeck deck = gameSystem.GetSkillDeck(side);
        for (int slot = 0; slot < cards.Length; slot++)
        {
            int item = shownItem[slot];
            if (item < 0) continue;
            bool ok = forge ? gameSystem.IsForgeUsable(side, recipes[item]) : gameSystem.IsSkillUsable(side, deck.skills[item]);
            int usable = ok ? 1 : 0;
            if (usable == shownUsable[slot]) continue;
            shownUsable[slot] = usable;
            Card card = cards[slot];
            card.background.color = ok ? RaidLoadoutView.UsableColor : RaidLoadoutView.UnusableColor;
            card.cost.color = ok ? RuntimeUi.ArcadeYellow : RuntimeUi.Hex(0x8a8a96);
            card.label.alpha = ok ? 1f : 0.65f;
            Color ic = card.icon.color;
            ic.a = ok ? 1f : 0.5f;
            card.icon.color = ic;
        }
    }

    // 選んでいるカード：黄色の枠・少し大きく・いちばん手前
    void ShowPick(int pick, bool instant)
    {
        for (int slot = 0; slot < cards.Length; slot++)
        {
            Card card = cards[slot];
            bool picked = pick >= 0 && shownItem[slot] == pick;
            card.frame.effectColor = picked ? RaidLoadoutView.PickColor : FrameColor;
            card.frame.effectDistance = picked ? new Vector2(5f, -5f) : new Vector2(2f, -2f);
            if (picked) card.rect.SetAsLastSibling();
            float scale = picked ? pickScale : 1f;
            card.rect.DOKill();
            if (instant) card.rect.localScale = Vector3.one * scale;
            else if (!Mathf.Approximately(card.rect.localScale.x, scale)) card.rect.DOScale(scale, 0.08f).SetUpdate(true).SetLink(card.rect.gameObject);
        }
    }

    // 真ん中（見出し・選んでいるもの）と、下の操作の案内
    void WriteTexts(bool forge, RingMenu ring, int pick)
    {
        SeatKeys k = gameSystem.KeysOf(side);
        if (k == null) return;
        int pages = gameSystem.RingPagesOf(side, forge);
        string name = "", state = "";
        bool confirm = false;
        if (pick >= 0)
        {
            string reason;
            int cost, held = 0;
            if (forge)
            {
                ForgeRecipe r = gameSystem.ForgeRecipes[pick];
                name = PieceNames.Full(r.pieceType);
                cost = r.cost;
                held = gameSystem.PlaceableHandOf(side, r);
                reason = gameSystem.ForgeBlockReasonOf(side, r);
            }
            else
            {
                SkillDefinition s = gameSystem.GetSkillDeck(side).skills[pick];
                name = s.skillName;
                cost = s.cost;
                reason = gameSystem.SkillBlockReasonOf(side, s);
                confirm = gameSystem.NeedsRingConfirm(s);
            }
            state = reason != null ? $"<color=#FF8A80>× {reason}</color>" : held > 0 ? RaidLoadoutView.HandText(held) : RaidLoadoutView.CostText(cost);
        }
        else name = $"<size=75%><color=#C8C8D2>{k.RingPickLabel}\nで選ぶ</color></size>";

        bool hand = forge && gameSystem.IsHandPage(side, ring.Page);
        string page = pages > 1 ? $"　{ring.Page + 1} / {pages}" : "";
        string ok = k.LabelOf(SeatAction.Ok);
        string decide = ring.Holding && !confirm ? $"{k.LabelOf(ring.Button)} を離す：決定" : confirm ? $"<color=#FFE14D>{ok}：発動（1 対局に 1 回）</color>" : $"{ok}：決定";
        string turn = pages <= 1 ? "" : $"　{PageKey(k, ring)}：{(forge && !hand && gameSystem.IsHandPage(side, (ring.Page + 1) % pages) ? "持ち駒" : "次のページ")}";
        string help = $"{decide}　{k.LabelOf(SeatAction.Cancel)}：閉じる{turn}";
        string all = $"{forge}{hand}{page}|{name}|{state}|{help}";
        if (all == shownState) return;
        shownState = all;
        title.text = (hand ? "持ち駒" : forge ? "錬成" : "魔法") + page;
        pickName.text = name;
        pickState.text = state;
        hint.text = help;
    }

    // ページを切り替えるボタン（LB を押したまま開いているときは RB、RB なら LB）
    public static string PageKey(SeatKeys k, RingMenu ring)
    {
        if (!k.ShowsPad) return k.LabelOf(SeatAction.Orient);
        if (ring.Holding && ring.Button == SeatAction.MagicRing) return k.LabelOf(SeatAction.ForgeRing);
        if (ring.Holding && ring.Button == SeatAction.ForgeRing) return k.LabelOf(SeatAction.MagicRing);
        return k.MenuCycleLabel;
    }

    // 王将のマスの上（入らなければ下）に置く。横は左右の列にかからない範囲に収める
    void Place(GamePiece king)
    {
        Camera cam = boardCamera != null ? boardCamera : Camera.main;
        if (cam == null) return;
        float half = 0.5f * (gameBoard != null ? Mathf.Abs(gameBoard.transform.lossyScale.y) : 1f); // 1 マス = 盤の 1
        Vector3 at = king.transform.position;
        if (!ToCanvas(cam, at + Vector3.up * half, out Vector2 top) || !ToCanvas(cam, at - Vector3.up * half, out Vector2 bottom)) return;
        if (top.y < bottom.y) (top, bottom) = (bottom, top); // 本将棋型の後手の手番：盤が回っているので、画面の上下が逆

        Rect area = canvasRect.rect;
        Vector2 size = panel.rect.size;
        float y = top.y + kingGap;
        if (y + size.y > area.yMax - 8f) y = bottom.y - kingGap - size.y; // 上に入らない（王将が盤の奥にいる）：下に出す
        y = Mathf.Clamp(y, area.yMin + 8f, Mathf.Max(area.yMin + 8f, area.yMax - 8f - size.y));

        float minX = area.xMin + sideColumnWidth + 6f + size.x / 2f;
        float maxX = area.xMax - sideColumnWidth - 6f - size.x / 2f;
        float x = minX <= maxX ? Mathf.Clamp(top.x, minX, maxX) : (area.xMin + area.xMax) / 2f;

        Vector2 pos = new Vector2(x, y);
        if ((panel.anchoredPosition - pos).sqrMagnitude > 0.01f) panel.anchoredPosition = pos;
    }

    bool ToCanvas(Camera cam, Vector3 world, out Vector2 local)
    {
        Vector3 screen = cam.WorldToScreenPoint(world);
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out local);
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using TMPro;

// 王将の上に出す選ぶ帯（どのモードでも。GameSystem.DirectKing.cs の錬成メニュー（Y）・魔法メニュー（X））。
//  ・だれのメニューを出すかは、同じ部品の一覧（RaidLoadoutView.Side）と同じ。合戦将棋型の 2人で対戦は、先手・後手の帯が 1 本ずつ（RaidLoadoutView が複製する）
//  ・選んでいる駒・魔法を真ん中に大きく、左右に 2 つずつ並べる（コストの安い順。左ほど安く、右ほど高い）。端より先は出さない
//  ・LB で左、RB で右へ 1 つ動く（帯が滑る）。開いたときは、いちばん安いものが真ん中
//  ・カード 1 枚：アイコン・名前・コスト。今使えるものは地が赤、使えないものは黒（左右の一覧 RaidLoadoutView と同じ色）。真ん中は黄色の枠
//  ・王将の上（入らなければ下）に出す。左右の列（一覧・説明欄）にかからないように、横は盤の側の範囲に収める
//  ・置くマス・対象のマスを選んでいる間は出さない（説明欄は出たまま）
// 部品は Board シーンの RaidHud（RaidHudCanvas）に置いてある
public class DirectMenuPickerView : MonoBehaviour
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
    [SerializeField] private RectTransform panel;     // 帯全体（Canvas の中央を基準に、pivot は下端の中央）
    [SerializeField] private RectTransform strip;     // カードを並べた帯（選ぶたびに滑らせる）
    [SerializeField] private Card[] cards;            // 5 枚：左端 → 右端（真ん中が cards[2]）
    [SerializeField] private TextMeshProUGUI title;   // 「錬成する駒を選ぶ　3 / 9」
    [SerializeField] private TextMeshProUGUI prevKey; // 「◀ LB」
    [SerializeField] private TextMeshProUGUI nextKey; // 「RB ▶」
    [SerializeField] private TextMeshProUGUI hint;    // 「A：決定　B：閉じる」

    [Header("Layout（Canvas の基準解像度 1920×1080 でのピクセル）")]
    [SerializeField] private float sideColumnWidth = 390f; // 画面の左右の列の幅（帯はその内側に収める）
    [SerializeField] private float kingGap = 6f;           // 王将のマスとの間
    [SerializeField] private float stripStep = 108f;       // 真ん中のカードと隣のカードの間（滑らせる量）
    [SerializeField] private float slideSec = 0.12f;

    const int Center = 2;

    // 出している帯（出していなければ null。チュートリアルの吹き出しが、重ならないようによける）
    public RectTransform OpenBand => panel != null && panel.gameObject.activeInHierarchy ? panel : null;

    private readonly List<int> order = new List<int>(); // コストの安い順の番号（錬成：ForgeRecipes の番号・魔法：編成の枠の番号）
    private readonly int[] shownItem = new int[5];       // カードに出している番号（-1 = 出さない）
    private readonly int[] shownUsable = new int[5];     // -1 = まだ書いていない・0 = 使えない・1 = 使える
    private DirectMenu shownMenu = DirectMenu.None;
    private int shownPick = -2;
    private int shownPos = -1;
    private SeatKeys shownKeys;
    private bool shownPad;
    private float nextRefresh;
    private RectTransform canvasRect;
    private Tween slide;
    private RaidLoadoutView loadout;
    private PlayerType side; // このフレームに出しているメニューの持ち主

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
        bool show = king != null && gameSystem.IsPickerOpenFor(side);
        if (panel.gameObject.activeSelf != show)
        {
            panel.gameObject.SetActive(show);
            if (show)
            {
                // 開いた：少し小さいところから広げる
                panel.DOKill(true);
                panel.localScale = Vector3.one * 0.85f;
                panel.DOScale(1f, 0.12f).SetEase(Ease.OutBack).SetUpdate(true).SetLink(panel.gameObject);
            }
        }
        if (!show)
        {
            shownMenu = DirectMenu.None;
            return;
        }

        DirectMenu menu = gameSystem.DirectMenuOf(side);
        bool forge = menu == DirectMenu.Forge;
        if (forge) gameSystem.GetForgeMenuOrder(order);
        else gameSystem.GetSkillMenuOrder(side, order);
        int pick = forge ? gameSystem.ForgeMenuIndexOf(side) : gameSystem.SkillMenuIndexOf(side);
        int pos = order.IndexOf(pick);

        bool menuChanged = menu != shownMenu;
        if (menuChanged || pick != shownPick)
        {
            // 同じメニューの中で 1 つ動いた：帯を前の位置から滑らせる（RB で右のものが真ん中へ来る＝帯は左へ流れる）
            if (!menuChanged && shownPos >= 0 && pos >= 0 && pos != shownPos) Slide(pos > shownPos ? 1 : -1);
            else ResetSlide();
            shownMenu = menu;
            shownPick = pick;
            shownPos = pos;
            Fill(forge, pos);
            nextRefresh = 0f;
            WriteTexts(forge, pos, true);
        }

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.1f;
            RefreshUsable(forge);
            WriteTexts(forge, pos, false);
        }

        Place(king);
    }

    // カードの中身（アイコン・名前・コスト）。真ん中に pos 番目、左右に 2 つずつ
    void Fill(bool forge, int pos)
    {
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        SkillDeck deck = gameSystem.GetSkillDeck(side);
        for (int k = 0; k < cards.Length; k++)
        {
            int at = pos + k - Center;
            bool has = pos >= 0 && at >= 0 && at < order.Count;
            Card card = cards[k];
            if (card.rect.gameObject.activeSelf != has) card.rect.gameObject.SetActive(has);
            shownItem[k] = has ? order[at] : -1;
            shownUsable[k] = -1;
            if (!has) continue;
            if (forge)
            {
                ForgeRecipe r = recipes[order[at]];
                RaidLoadoutView.SetPieceIcon(card.icon, card.glyph, r, gameBoard);
                card.label.text = r.label;
                int hand = gameSystem.PlaceableHandOf(side, r);
                card.cost.text = hand > 0 ? RaidLoadoutView.HandText(hand) : RaidLoadoutView.CostText(r.cost);
            }
            else
            {
                SkillDefinition s = deck.skills[order[at]];
                RaidLoadoutView.SetSkillIcon(card.icon, card.glyph, s);
                card.label.text = s.skillName;
                card.cost.text = RaidLoadoutView.CostText(s.cost);
            }
        }
    }

    // 地の色（使える：赤・使えない：黒）
    void RefreshUsable(bool forge)
    {
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        SkillDeck deck = gameSystem.GetSkillDeck(side);
        for (int k = 0; k < cards.Length; k++)
        {
            int item = shownItem[k];
            if (item < 0) continue;
            bool ok = forge ? gameSystem.IsForgeUsable(side, recipes[item]) : gameSystem.IsSkillUsable(side, deck.skills[item]);
            int usable = ok ? 1 : 0;
            if (usable == shownUsable[k]) continue;
            shownUsable[k] = usable;
            Card card = cards[k];
            card.background.color = ok ? RaidLoadoutView.UsableColor : RaidLoadoutView.UnusableColor;
            card.cost.color = ok ? RuntimeUi.ArcadeYellow : RuntimeUi.Hex(0x8a8a96);
            card.label.alpha = ok ? 1f : 0.65f;
            Color ic = card.icon.color;
            ic.a = ok ? 1f : 0.55f;
            card.icon.color = ic;
        }
    }

    // 見出し（何番目か）・左右のキー（端では薄くする）・下の操作の案内（キーが変わったときも書き直す）
    void WriteTexts(bool forge, int pos, bool force)
    {
        SeatKeys k = gameSystem.KeysOf(side);
        if (k == null) return;
        bool pad = k.ShowsPad;
        if (!force && k == shownKeys && pad == shownPad) return;
        shownKeys = k;
        shownPad = pad;
        string what = forge ? "錬成する駒を選ぶ" : "魔法スキルを選ぶ";
        title.text = pos >= 0 ? $"{what}　<size=75%><color=#C8C8D2>{pos + 1} / {order.Count}</color></size>" : what;
        string prev = pad ? k.LabelOf(SeatAction.MenuPrev) : k.LabelOf(SeatAction.Left);
        string next = pad ? k.LabelOf(SeatAction.MenuNext) : k.LabelOf(SeatAction.Right);
        prevKey.text = $"◀\n<size=70%>{prev}</size>";
        nextKey.text = $"▶\n<size=70%>{next}</size>";
        prevKey.alpha = pos > 0 ? 1f : 0.25f;
        nextKey.alpha = pos >= 0 && pos < order.Count - 1 ? 1f : 0.25f;
        string close = $"{k.LabelOf(forge ? SeatAction.ForgeMenu : SeatAction.MagicMenu)}・{k.LabelOf(SeatAction.Cancel)}";
        hint.text = forge
            ? $"{k.LabelOf(SeatAction.Ok)}：決定（置くマスを選ぶ）　{close}：閉じる"
            : $"{k.LabelOf(SeatAction.Ok)}：決定　{close}：閉じる";
    }

    void Slide(int dir)
    {
        ResetSlide();
        strip.anchoredPosition = new Vector2(stripStep * dir, 0f);
        slide = strip.DOAnchorPosX(0f, slideSec).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(strip.gameObject);
    }

    void ResetSlide()
    {
        if (slide != null && slide.IsActive()) slide.Kill();
        slide = null;
        strip.anchoredPosition = Vector2.zero;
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

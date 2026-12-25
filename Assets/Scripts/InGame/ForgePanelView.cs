using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using TMPro;

// 駒錬成のボタンと「狙撃」ボタン（Prototype の src/ui/PlayerPanel.js の forgeButtons と、狙撃手を選んだときのボタン）
//
//  ・錬成ボタン … レシピ（ForgeRecipeBook）ごとに 1 つ。手番のプレイヤーのエナジーが足りるときだけ押せる。
//                 押すと GameSystem.Forge（キーボードなら Z・X・C・V。レシピの順）。錬成すると「火薬 錬成！」と出てボタンが弾む
//  ・狙撃ボタン … 自分の手番に狙撃手を選んでいるときだけ出る（GameSystem.BeginSnipe。キーボードなら G）。
//                 狙撃の対象を選んでいる間は「狙撃をやめる」になる
//  ・必殺技ボタン … 自分の手番に、オーラの出ている（必殺技を使える）自分の駒を選んでいるときだけ出る
//                 （GameSystem.BeginSpecial。キーボードなら E）。効果の対象がないときは押せない。
//                 対象を選ぶ技（天馬跳躍）の対象を選んでいる間は「必殺技をやめる」になる
//
// 討伐任務は錬成できる駒が多い（初期配置に置いた駒の種類 ＋ 錬成駒。シーンのボタンの 11 種を超えたら、ボタンを複製して足す）ので、6 種以上ならボタンを低く・文字を小さくして並べる
// （キーは Z・X・C・V・B・N・M・,・.・/・;。SeatKeys.RaidSolo）。局面を読み込んで錬成できる駒が変わったら作り直す
//
// スキルボタンのパネル（5 枠）は埋まっているので、画面の右上にパネルを置いて並べる。
// 部品は Board シーンに置いてある（スキルボタンのある Canvas の ForgePanel。錬成ボタンは最大の 11 種ぶん置いてあり、レシピの数だけ出す）
// GameSystem.Start（対局の準備）のあとに Start を呼ぶ（錬成できる駒・対局の状態を読むので）
[DefaultExecutionOrder(100)]
public class ForgePanelView : MonoBehaviour
{
    [Header("References (未指定ならシーンから探す)")]
    [SerializeField] private GameSystem gameSystem;
    [SerializeField] private Canvas canvas;      // 「錬成！」の文字を出す Canvas（スキルボタンのある Canvas）
    [SerializeField] private TMP_FontAsset font; // 「錬成！」の文字のフォント

    [Header("Layout (Canvas の基準解像度 1920×1080 でのピクセル)")]
    [SerializeField] private float panelWidth = 320f;
    [SerializeField] private float buttonHeight = 84f;

    // 錬成ボタン 1 つ分の部品
    [System.Serializable]
    private class ForgeSlot
    {
        public Button button;
        public LayoutElement layout;
        public Image icon;
        public TextMeshProUGUI label;
        public TextMeshProUGUI cost;
    }

    [Header("シーンの部品")]
    [SerializeField] private RectTransform panel;
    [SerializeField] private VerticalLayoutGroup layout;
    [SerializeField] private ForgeSlot[] slots;          // 上から順に（レシピの数だけ出す）
    [SerializeField] private GameObject noRecipe;        // 「（錬成できる駒がありません）」
    [SerializeField] private Button snipeButton;
    [SerializeField] private Image snipeImage;
    [SerializeField] private TextMeshProUGUI snipeLabel;
    [SerializeField] private Button specialButton;
    [SerializeField] private Image specialImage;
    [SerializeField] private TextMeshProUGUI specialLabel;

    private static readonly Color PanelLineColor = Hex(0xff9100);
    private static readonly Color SnipeButtonColor = RuntimeUi.ArcadeRed;
    private static readonly Color CancelButtonColor = RuntimeUi.ArcadeOff;

    private class ForgeButton
    {
        public ForgeRecipe recipe;
        public Button button;
        public RectTransform rect;
        public TextMeshProUGUI label;
        public TextMeshProUGUI cost;
        public Image icon;
        public int index;
        public string shownKey;
        public int shownUsable = -1; // 押せるか（-1 = まだ書いていない）
        public Outline pickOutline;  // 錬成メニューで選んでいる印（王将の直接操作。GameSystem.FocusForgeMenuIndex）
    }

    private static readonly Color PickOutlineColor = new Color(1f, 0.88f, 0.3f, 1f);

    private readonly List<ForgeButton> forgeButtons = new List<ForgeButton>();
    private bool ready;

    // 狙撃・必殺技ボタンに今出している文言の元になった値（変わったときだけ文字列を作り直す。毎フレームの GC を避ける）
    //  狙撃   … aiming（対象選択中か）・キー名
    //  必殺技 … choosing（対象選択中か）・usable（使えるか）・技（色）・技名・キー名
    private bool snipeShown;
    private bool shownAiming;
    private string shownSnipeKey;
    private bool specialShown;
    private bool shownChoosing;
    private bool shownUsable;
    private SpecialMove shownMove;
    private string shownMoveName;
    private string shownSpecialKey;

    void Start()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        if (gameSystem == null || panel == null) return;

        for (int i = 0; i < slots.Length; i++) ListenSlot(i);
        snipeButton.onClick.AddListener(OnSnipeClicked);
        specialButton.onClick.AddListener(OnSpecialClicked);
        Setup();
        ready = true;
        gameSystem.Forged += OnForged;
        gameSystem.StateImported += OnStateImported;
    }

    void ListenSlot(int index)
    {
        slots[index].button.onClick.AddListener(() =>
        {
            if (index < forgeButtons.Count) gameSystem.Forge(forgeButtons[index].recipe);
        });
    }

    // シーンに置いてあるボタンでは足りないとき：最後のボタンを複製して count 個にする
    void EnsureSlots(int count)
    {
        while (slots.Length > 0 && slots.Length < count)
        {
            ForgeSlot source = slots[slots.Length - 1];
            Transform from = source.button.transform;
            Transform to = Instantiate(from.gameObject, from.parent).transform;
            to.name = "Forge_" + slots.Length;
            to.SetSiblingIndex(from.GetSiblingIndex() + 1);
            System.Array.Resize(ref slots, slots.Length + 1);
            slots[slots.Length - 1] = new ForgeSlot
            {
                button = to.GetComponent<Button>(),
                layout = Same(source.layout, from, to),
                icon = Same(source.icon, from, to),
                label = Same(source.label, from, to),
                cost = Same(source.cost, from, to),
            };
            ListenSlot(slots.Length - 1);
        }
    }

    // from の下の部品 part と同じ位置にある、複製 to の部品
    static T Same<T>(T part, Transform from, Transform to) where T : Component
    {
        T[] all = from.GetComponentsInChildren<T>(true);
        int i = System.Array.IndexOf(all, part);
        return i >= 0 ? to.GetComponentsInChildren<T>(true)[i] : null;
    }

    void OnDestroy()
    {
        if (gameSystem != null)
        {
            gameSystem.Forged -= OnForged;
            gameSystem.StateImported -= OnStateImported;
        }
    }

    // 局面を読み込んだ：錬成できる駒が変わっていたら（討伐任務の編成が違う局面）並べ直す
    void OnStateImported()
    {
        if (!ready) return;
        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        bool same = recipes.Count == forgeButtons.Count;
        for (int i = 0; same && i < recipes.Count; i++) same = forgeButtons[i].recipe == recipes[i];
        if (same) return;
        Setup();
    }

    void Update()
    {
        if (gameSystem == null || !ready) return;

        // 王将の直接操作（討伐任務）：錬成メニューで選んでいるレシピ（なければ -1）。そのボタンを黄色の枠で囲む（パッドの Y → LB・RB）
        int menuPick = gameSystem.FocusForgeMenuIndex;
        for (int i = 0; i < forgeButtons.Count; i++)
        {
            ForgeButton fb = forgeButtons[i];
            bool picked = fb.index == menuPick;
            if (picked && fb.pickOutline == null) fb.pickOutline = PickOutlineOf(fb.button);
            if (fb.pickOutline != null && fb.pickOutline.enabled != picked) fb.pickOutline.enabled = picked;
            bool usable = gameSystem.CanForge(fb.recipe);
            fb.button.interactable = usable;
            // 押せないときは文字と画像を薄くする（地の色はボタンの Disabled の色）
            if (fb.shownUsable != (usable ? 1 : 0))
            {
                fb.shownUsable = usable ? 1 : 0;
                float alpha = usable ? 1f : 0.45f;
                if (fb.label != null) fb.label.alpha = alpha;
                if (fb.cost != null) fb.cost.alpha = alpha;
                if (fb.icon != null) fb.icon.color = new Color(1f, 1f, 1f, alpha);
            }
            // 錬成のキーの表示（合戦将棋型は操作中の席のキー：先手 Z・X ／ 後手 N・M。パッドは選んでいるレシピに LT+A）
            string key = gameSystem.FocusForgeKeyLabel(fb.index);
            if (fb.label != null && key != fb.shownKey)
            {
                fb.shownKey = key;
                fb.label.text = ForgeLabel(fb.recipe, key);
            }
        }

        bool aiming = gameSystem.IsSelectingSnipeTarget;
        bool show = aiming || gameSystem.CanBeginSnipe;
        if (snipeButton.gameObject.activeSelf != show) snipeButton.gameObject.SetActive(show);
        if (show)
        {
            SeatKeys keys = gameSystem.KeysOf(gameSystem.FocusSide); // 合戦将棋型は操作中の席のキー
            string key = keys.LabelOf(aiming ? SeatAction.Cancel : SeatAction.Snipe);
            if (!snipeShown || aiming != shownAiming || key != shownSnipeKey)
            {
                snipeShown = true;
                shownAiming = aiming;
                shownSnipeKey = key;
                snipeLabel.text = aiming ? $"狙撃をやめる  [{key}]" : $"狙撃  [{key}]";
                snipeImage.color = aiming ? CancelButtonColor : SnipeButtonColor;
            }
        }

        bool choosing = gameSystem.IsSelectingSpecialTarget;
        bool showSpecial = choosing || gameSystem.CanBeginSpecial;
        if (specialButton.gameObject.activeSelf != showSpecial) specialButton.gameObject.SetActive(showSpecial);
        if (showSpecial)
        {
            SpecialMove move = gameSystem.SelectedSpecial;
            string moveName = move != null ? move.moveName : "";
            bool usable = choosing || gameSystem.CanUseSelectedSpecial;
            specialButton.interactable = usable;
            SeatKeys keys = gameSystem.KeysOf(gameSystem.FocusSide);
            string key = keys.LabelOf(choosing ? SeatAction.Cancel : SeatAction.Special);
            if (!specialShown || choosing != shownChoosing || usable != shownUsable || move != shownMove
                || moveName != shownMoveName || key != shownSpecialKey)
            {
                specialShown = true;
                shownChoosing = choosing;
                shownUsable = usable;
                shownMove = move;
                shownMoveName = moveName;
                shownSpecialKey = key;
                specialLabel.text = choosing ? $"必殺技をやめる  [{key}]"
                    : usable ? $"必殺技「{moveName}」  [{key}]" : $"「{moveName}」 対象なし";
                specialImage.color = choosing ? CancelButtonColor : SpecialButtonColor(move);
            }
        }
    }

    // ボタンに付ける「選んでいる」印の枠（ボタンごとに 1 つ。並べ直しても使い回す）
    private readonly Dictionary<Button, Outline> pickOutlines = new Dictionary<Button, Outline>();

    Outline PickOutlineOf(Button button)
    {
        if (pickOutlines.TryGetValue(button, out Outline outline) && outline != null) return outline;
        outline = button.gameObject.AddComponent<Outline>();
        outline.effectColor = PickOutlineColor;
        outline.effectDistance = new Vector2(5f, -5f);
        outline.enabled = false;
        pickOutlines[button] = outline;
        return outline;
    }

    // 必殺技ボタンの色（技の色を少し暗くして、白い文字を読みやすくする）
    static Color SpecialButtonColor(SpecialMove move)
    {
        Color c = move != null ? move.color : PanelLineColor;
        return Color.Lerp(c, Color.black, 0.45f);
    }

    // ------------------------------------------------------------
    //  ボタンを押したとき・錬成したとき
    // ------------------------------------------------------------
    // type を錬成するボタン（チュートリアルが枠で囲んで示す。なければ null）
    public Button ButtonOf(PieceType type)
    {
        ForgeButton fb = forgeButtons.Find(b => b.recipe != null && b.recipe.pieceType == type);
        return fb != null ? fb.button : null;
    }

    void OnSnipeClicked()
    {
        if (gameSystem.IsSelectingSnipeTarget) gameSystem.CancelSnipe();
        else gameSystem.BeginSnipe();
    }

    void OnSpecialClicked()
    {
        if (gameSystem.IsSelectingSpecialTarget) gameSystem.CancelTargetSelection();
        else gameSystem.BeginSpecial();
    }

    void OnForged(PlayerType owner, ForgeRecipe recipe)
    {
        ForgeButton fb = forgeButtons.Find(b => b.recipe == recipe);
        if (fb == null) return;

        // ボタンが弾み、上に「○○ 錬成！」
        fb.rect.DOKill(true);
        fb.rect.localScale = Vector3.one;
        fb.rect.DOPunchScale(Vector3.one * 0.12f, 0.35f, 8, 0.6f).SetLink(fb.rect.gameObject);
        PopLabel($"{recipe.label} 錬成！", fb.rect);

        PieceFx fx = FindAnyObjectByType<PieceFx>();
        if (fx != null) fx.Shake(4f, 0.2f);
    }

    // ボタンの上に出て、上へ流れて消える文字
    void PopLabel(string text, RectTransform anchor)
    {
        GameObject obj = new GameObject("ForgePop", typeof(RectTransform));
        RectTransform rt = obj.GetComponent<RectTransform>();
        rt.SetParent(canvas.transform, false);
        rt.position = anchor.position;
        rt.sizeDelta = new Vector2(panelWidth, 50f);
        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = 34f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.enableVertexGradient = true;
        tmp.colorGradient = new VertexGradient(Color.white, Color.white, Hex(0xff9100), Hex(0xff9100));
        tmp.outlineWidth = 0.2f;
        tmp.outlineColor = Hex(0x2a0a00);
        tmp.raycastTarget = false;

        rt.localScale = Vector3.one * 0.3f;
        Vector2 start = rt.anchoredPosition;
        Sequence seq = DOTween.Sequence().SetLink(obj);
        seq.Insert(0f, rt.DOScale(1.2f, 0.16f).SetEase(Ease.OutBack, 3f));
        seq.Insert(0.16f, rt.DOScale(1f, 0.12f));
        seq.Insert(0.1f, rt.DOAnchorPos(start + new Vector2(0f, 50f), 0.9f).SetEase(Ease.OutQuad));
        seq.Insert(0.7f, DOVirtual.Float(1f, 0f, 0.3f, a => tmp.alpha = a));
        seq.OnComplete(() => Destroy(obj));
    }

    // ------------------------------------------------------------
    //  レシピに合わせて錬成ボタンを出す
    // ------------------------------------------------------------
    void Setup()
    {
        snipeShown = false;   // 並べ直すので、次の Update で文言を必ず書く
        specialShown = false;
        forgeButtons.Clear();
        foreach (Outline o in pickOutlines.Values)
        {
            if (o != null) o.enabled = false; // 選んでいる印は次の Update で付け直す
        }

        IReadOnlyList<ForgeRecipe> recipes = gameSystem.ForgeRecipes;
        bool compact = recipes.Count > 5; // 討伐任務：駒の種類が多い
        // 通常対局はパネルのすぐ下にエナジーのゲージがあるので、かからない高さに収める（討伐任務はゲージが別の場所）
        float spacing = !compact ? 10f : gameSystem.IsRaid && recipes.Count <= 11 ? 6f : 4f;
        float rowHeight = !compact ? buttonHeight
            : gameSystem.IsRaid ? Mathf.Clamp(600f / recipes.Count, 40f, buttonHeight)
            : Mathf.Clamp((RowsHeightAboveGauge + spacing) / recipes.Count - spacing, 30f, buttonHeight);
        float rowFontSize = compact ? 21f : 26f;
        oneLine = rowHeight < 50f;
        layout.spacing = spacing;
        EnsureSlots(recipes.Count);

        int shown = 0;
        for (int i = 0; i < recipes.Count; i++)
        {
            ForgeRecipe recipe = recipes[i];
            if (recipe == null) continue;
            if (shown >= slots.Length)
            {
                Debug.LogWarning($"錬成ボタンが足りません（レシピ {recipes.Count} 種・ボタン {slots.Length} 個）。Board シーンの ForgePanel にボタンを足してください");
                break;
            }
            ForgeSlot slot = slots[shown++];
            string key = GameSystem.ForgeKeyLabel(i);
            ShowSlot(slot, recipe, key, rowHeight, rowFontSize);
            forgeButtons.Add(new ForgeButton { recipe = recipe, button = slot.button, rect = (RectTransform)slot.button.transform, label = slot.label, cost = slot.cost, icon = slot.icon, index = i, shownKey = key });
        }
        for (int i = shown; i < slots.Length; i++) slots[i].button.gameObject.SetActive(false);
        noRecipe.SetActive(forgeButtons.Count == 0);
    }

    void ShowSlot(ForgeSlot slot, ForgeRecipe recipe, string key, float rowHeight, float fontSize)
    {
        slot.button.gameObject.SetActive(true);
        slot.layout.minHeight = rowHeight;
        slot.layout.preferredHeight = rowHeight;

        // 左：駒の画像
        float iconSize = rowHeight - (oneLine ? 4f : rowHeight < buttonHeight ? 8f : 16f);
        slot.icon.gameObject.SetActive(recipe.icon != null);
        slot.icon.sprite = recipe.icon;
        slot.icon.rectTransform.sizeDelta = new Vector2(iconSize, iconSize);

        // 中央：「火薬を錬成 [Z]」／右：コスト
        float left = recipe.icon != null ? iconSize + 18f : 14f;
        slot.label.text = ForgeLabel(recipe, key);
        slot.label.fontSize = fontSize;
        slot.label.fontSizeMax = fontSize; // 長い名前は自動で縮める（Board シーンで Auto Size にしてある）
        slot.label.rectTransform.offsetMin = new Vector2(left, 0f);
        slot.cost.text = RaidLoadoutView.CostText(recipe.cost);
        slot.cost.fontSize = fontSize;
        // 2 桁のコストは幅を取るので、名前の欄をその分だけ狭める
        slot.label.rectTransform.offsetMax = new Vector2(-Mathf.Max(LabelRight, slot.cost.preferredWidth + 18f), slot.label.rectTransform.offsetMax.y);
    }

    private const float RowsHeightAboveGauge = 385f; // 通常対局で、錬成ボタンを並べられる高さ（ゲージの上まで）
    private const float LabelRight = 84f;            // 名前の欄の右の余白（1 桁のコストの分）
    private bool oneLine;                            // 行が低いので、名前とキーを 1 行に並べる

    // 「火薬を錬成」の下の行に小さくキー（[Z]）。欄の幅が狭いので、名前の途中で折り返さないように行を分ける。行が低いときは「火薬 [Z]」の 1 行
    string ForgeLabel(ForgeRecipe recipe, string key)
    {
        if (oneLine) return string.IsNullOrEmpty(key) ? recipe.label : $"{recipe.label} <size=75%>[{key}]</size>";
        return string.IsNullOrEmpty(key) ? $"{recipe.label}を錬成" : $"{recipe.label}を錬成\n<size=75%>[{key}]</size>";
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    static Color Hex(uint rgb)
    {
        return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}

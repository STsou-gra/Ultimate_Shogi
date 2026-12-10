using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

// 魔法スキルの編成画面（Prototype の src/scenes/LoadoutScene.js）。対局の前に、1 人ずつ魔法を選ぶ。
//  ・1 人分が 1 つのステップ：2人で対戦は「STEP 1 / 2」先手 →「STEP 2 / 2」後手。CPU と対戦は人の分だけ（CPU の分は CpuLoadout が選ぶ）。
//    討伐任務はプレイヤー（先手）の分だけで「STEP 3 / 3」（ボス選択・駒の編成の次）
//  ・ランク（通常 3 つ・必殺 1 つ・超常 1 つ）ごとに見出しと、そのランクの魔法を全部カード（SkillCardView）で並べる。
//    カードを押すと選ぶ／外す（LoadoutPicks。1 つ選ぶランクは選び直し。選ぶ数に達していれば揺れて選べない）。
//    候補が選ぶ数以下のランクは全部を選んだ状態で固定（「自動で選択」）。候補がないランクは出さない
//  ・見出しの横に「3つ選ぶ（選択中 1 / 3）」。全部のランクが揃うと「決定」を押せる（後手の編成へ／対局開始）。
//    後手のステップには「◀ 先手の編成に戻る」、討伐任務には「◀ 駒の編成に戻る」（Formation シーンへ）
//  ・前の対局で選んだ魔法（DeckTransferManager）があれば、それを選んだ状態で開く（Prototype の prev）
//  ・カード：ランク・名前・説明の書き出し・コスト・「詳細」（説明の全文と補足を SkillDetailPopup で出す。ルール説明と同じ文）
//  ・キーボード：← → ↑ ↓（W A S D）でカードを選ぶ（金色の枠）・Enter（F）で選ぶ／外す・I で「詳細」・Esc で詳細を閉じる（後手なら先手へ戻る）。
//    一番下の段から ↓ で「決定」「戻る」のボタンに移り、Enter で押す
//  ・デバッグ用の魔法（SkillDefinition.debugOnly。魔力の火花）は候補に出さない（Prototype の RETIRED_SKILLS）
//  ・討伐任務の候補は討伐任務で使える魔法だけ（RaidRules.IsMagicUsable）。戦闘型はボスの定義のもの（合戦将棋型）なので、戦闘型の選択は出さない
// 選んだ魔法は枠の順（通常 3・必殺・超常。ランクの中は候補の並び順）に SkillDeck に入れて、DeckTransferManager で対局（GameSystem）に渡す。
// 部品（見出し・ランクの見出し・カードを並べるスクロール・ボタン）は OrganizationScene に置いてあり、カードの並べ方だけここで決める
public class DeckSelectController : MonoBehaviour
{
    [Header("Skill Database Reference")]
    [SerializeField] private SkillDatabase database;

    [Header("見出し（シーンに置いた部品）")]
    [SerializeField] private TextMeshProUGUI titleText;   // 「☗ 先手　魔法スキル編成」
    [SerializeField] private TextMeshProUGUI stepText;    // 「STEP 1 / 2」
    [SerializeField] private TextMeshProUGUI guideText;   // 何をいくつ選ぶか

    [Header("カードを並べる場所")]
    [SerializeField] private ScrollRect board;                 // 縦にスクロール（カードが入りきらない画面の大きさのとき）
    [SerializeField] private RectTransform boardContent;       // ランクの見出しとカードを入れる（ScrollRect の Content）
    [SerializeField] private TextMeshProUGUI[] rankHeaders;    // ランクの見出し（SkillRanks.All の順に 3 つ）
    [SerializeField] private GameObject skillButtonPrefab;     // カードのプレハブ（SkillOptionButton。SkillCardView 付き）

    [Header("Key Hint（操作の案内）")]
    [SerializeField] private TextMeshProUGUI keyHint;

    [Header("Battle Ruleset（右上の戦闘型の選択。討伐任務では隠れる）")]
    [SerializeField] private BattleRulesetPicker rulesetPicker;

    [Header("下のボタン")]
    [SerializeField] private Button playButton;                // 「決定 ▶ 後手の編成へ」／「決定 ▶ 対局開始」。全部のランクが揃うまで押せない
    [SerializeField] private TextMeshProUGUI playLabel;
    [SerializeField] private Button backButton;                // 「◀ 先手の編成に戻る」（後手のステップ）／「◀ 駒の編成に戻る」（討伐任務）
    [SerializeField] private TextMeshProUGUI backLabel;

    [Header("Scene Manager Reference")]
    [SerializeField] private GameSceneManager sceneManager;

    const float CardMaxWidth = SkillCardView.Width;   // 250
    const float CardMinWidth = 200f;                   // これより細くなるなら折り返す
    const float CardHeight = SkillCardView.Height;     // 160
    const float CardGap = 14f;
    const float HeaderHeight = 40f;
    const float SectionGap = 22f;
    const float BoardPadding = 12f;

    // 1 人分のステップ
    class Seat
    {
        public PlayerType player;
        public List<LoadoutSection> sections = new List<LoadoutSection>();
    }

    readonly List<Seat> seats = new List<Seat>();
    int step;

    // 今のステップのカード（ランクごと）と、キーボードの位置
    readonly Dictionary<SkillRank, List<SkillDefinition>> candidates = new Dictionary<SkillRank, List<SkillDefinition>>();
    readonly List<SkillCardView> cards = new List<SkillCardView>();
    readonly List<SkillRank> cardRank = new List<SkillRank>();
    readonly List<int> cardRow = new List<int>();          // 画面の上から何段目か（ランクをまたいで通し）
    int focusIndex = -1;                                    // 0〜cards.Count-1：カード。FocusPlay・FocusBack：下のボタン
    const int FocusPlay = -2, FocusBack = -3;
    int openedFrame;
    bool leaving;
    RulesSources detailSources;

    void Start()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        foreach (SkillRank rank in SkillRanks.All) candidates[rank] = Candidates(rank);
        BuildSeats();
        if (rulesetPicker != null) rulesetPicker.SetCovered(false);
        if (playButton != null) playButton.onClick.AddListener(Next);
        if (backButton != null) backButton.onClick.AddListener(Back);
        ShowStep(0);
    }

    // ------------------------------------------------------------
    //  候補とステップ
    // ------------------------------------------------------------

    List<SkillDefinition> Candidates(SkillRank rank)
    {
        List<SkillDefinition> result = new List<SkillDefinition>();
        if (database == null) return result;
        foreach (SkillDefinition skill in database.allSkills)
        {
            if (skill == null || !skill.Selectable || skill.rank != rank || result.Contains(skill)) continue;
            if (MatchSetup.IsBossRaid && !RaidRules.IsMagicUsable(skill.Id)) continue; // 討伐任務で使える魔法だけ
            result.Add(skill);
        }
        return result;
    }

    // 人が選ぶ席を順に並べる。CPU の分はここで CpuLoadout が選ぶ
    void BuildSeats()
    {
        foreach (PlayerType p in new[] { PlayerType.Player1, PlayerType.Player2 })
        {
            if (MatchSetup.IsBossRaid && p != PlayerType.Player1) continue; // 討伐任務：後手の席はボス（魔法を持たない）
            if (MatchSetup.IsCpu(p)) continue;
            Seat seat = new Seat { player = p };
            SkillDeck prev = p == PlayerType.Player1 ? DeckTransferManager.Player1SelectedDeck : DeckTransferManager.Player2SelectedDeck;
            foreach (SkillRank rank in SkillRanks.All)
            {
                List<string> ids = candidates[rank].ConvertAll(s => s.Id);
                List<string> before = new List<string>();
                if (prev != null && prev.skills != null)
                {
                    foreach (SkillDefinition s in prev.skills) if (s != null && s.rank == rank) before.Add(s.Id);
                }
                seat.sections.Add(new LoadoutSection(SkillRanks.Pick(rank), ids, before));
            }
            seats.Add(seat);
        }
    }

    Seat Current => step >= 0 && step < seats.Count ? seats[step] : null;
    bool IsLastStep => step >= seats.Count - 1;

    LoadoutSection SectionOf(Seat seat, SkillRank rank) => seat.sections[System.Array.IndexOf(SkillRanks.All, rank)];

    SkillDefinition SkillById(SkillRank rank, string id) => candidates[rank].Find(s => s.Id == id);

    // 席の選んだ魔法を、デッキの枠の順（SkillRanks の枠）に並べる。候補が足りないランクの枠は null
    SkillDefinition[] SlotsOf(Seat seat)
    {
        SkillDefinition[] slots = new SkillDefinition[SkillRanks.SlotCount];
        foreach (SkillRank rank in SkillRanks.All)
        {
            List<string> ids = SectionOf(seat, rank).Ordered();
            int first = SkillRanks.FirstSlot(rank);
            for (int i = 0; i < SkillRanks.Pick(rank) && i < ids.Count; i++) slots[first + i] = SkillById(rank, ids[i]);
        }
        return slots;
    }

    bool IsReady(Seat seat) => seat.sections.TrueForAll(s => s.Done);

    void ShowStep(int index)
    {
        step = Mathf.Clamp(index, 0, Mathf.Max(0, seats.Count - 1));
        SkillDetailPopup.CloseCurrent();
        Seat seat = Current;
        if (seat == null)
        {
            // 人の席がない（ありえないが、そのときは CPU 同士の編成で始める）
            if (stepText != null) stepText.text = "";
            Refresh();
            return;
        }
        string side = MatchSetup.SideLabel(seat.player);
        if (titleText != null)
        {
            titleText.text = MatchSetup.IsBossRaid
                ? $"討伐任務：{(MatchSetup.Boss != null ? MatchSetup.Boss.Name : "ボス")}　魔法スキル"
                : $"{(seat.player == PlayerType.Player1 ? "☗" : "☖")} {side}　魔法スキル編成";
        }
        if (stepText != null) stepText.text = MatchSetup.IsBossRaid ? "STEP 3 / 3" : $"STEP {step + 1} / {seats.Count}";
        if (guideText != null) guideText.text = GuideFor(seat);
        BuildCards(seat);
        focusIndex = cards.Count > 0 ? 0 : FocusPlay;
        if (board != null) board.verticalNormalizedPosition = 1f;
        Refresh();
    }

    string GuideFor(Seat seat)
    {
        List<string> parts = new List<string>();
        bool allLocked = true;
        foreach (SkillRank rank in SkillRanks.All)
        {
            LoadoutSection sec = SectionOf(seat, rank);
            if (sec.Ids.Count == 0) continue;
            parts.Add($"{SkillRanks.Label(rank)}を{sec.Need}つ");
            allLocked &= sec.Locked;
        }
        string text = allLocked
            ? "候補が少ないため、すべて自動で選択されています。内容を確認して「決定」を押してください。"
            : $"{string.Join("・", parts)}選んでください。対局中、エナジーを消費して発動できます。";
        if (MatchSetup.IsVsCpu) text += $"\n<size=85%>{MatchSetup.SideLabel(MatchSetup.CpuSide)}の魔法は CPU が自分で選びます。</size>";
        if (MatchSetup.IsBossRaid) text += "\n<size=85%>討伐任務で使える魔法だけが並びます（超常魔法は最初から解放済み）。</size>";
        return text;
    }

    // ------------------------------------------------------------
    //  カードを並べる
    // ------------------------------------------------------------

    void BuildCards(Seat seat)
    {
        foreach (SkillCardView c in cards) if (c != null) Destroy(c.gameObject);
        cards.Clear();
        cardRank.Clear();
        cardRow.Clear();
        if (boardContent == null || skillButtonPrefab == null)
        {
            Debug.LogError("編成画面の部品（カードを並べる Content・カードのプレハブ）が設定されていません。");
            return;
        }
        Canvas.ForceUpdateCanvases();
        float width = boardContent.rect.width > 0f ? boardContent.rect.width : 1800f;
        float inner = width - BoardPadding * 2f;
        float y = BoardPadding;
        int row = 0;
        for (int r = 0; r < SkillRanks.All.Length; r++)
        {
            SkillRank rank = SkillRanks.All[r];
            List<SkillDefinition> list = candidates[rank];
            TextMeshProUGUI header = rankHeaders != null && r < rankHeaders.Length ? rankHeaders[r] : null;
            if (header != null) header.gameObject.SetActive(list.Count > 0);
            if (list.Count == 0) continue;

            if (header != null)
            {
                RectTransform hr = header.rectTransform;
                hr.anchorMin = hr.anchorMax = new Vector2(0f, 1f);
                hr.pivot = new Vector2(0f, 1f);
                hr.anchoredPosition = new Vector2(BoardPadding, -y);
                hr.sizeDelta = new Vector2(inner, HeaderHeight);
            }
            y += HeaderHeight + 4f;

            // 1 列に並べる。細くなりすぎるなら折り返す（カードは 200〜250）
            int n = list.Count;
            int cols = n;
            float cw = (inner - CardGap * (n - 1)) / n;
            if (cw < CardMinWidth)
            {
                cols = Mathf.Max(1, Mathf.FloorToInt((inner + CardGap) / (CardMinWidth + CardGap)));
                cw = (inner - CardGap * (cols - 1)) / cols;
            }
            cw = Mathf.Min(cw, CardMaxWidth);
            for (int i = 0; i < n; i++)
            {
                SkillDefinition skill = list[i];
                GameObject obj = Instantiate(skillButtonPrefab, boardContent);
                SkillCardView card = SkillCardView.Decorate(obj, skill, OpenDetail, OnCardHover);
                if (card == null) { Destroy(obj); continue; }
                card.SetSize(cw, CardHeight);
                RectTransform rt = (RectTransform)obj.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                int col = i % cols, line = i / cols;
                rt.anchoredPosition = new Vector2(BoardPadding + col * (cw + CardGap), -(y + line * (CardHeight + CardGap)));
                SkillRank cardRankValue = rank;
                if (card.Button != null) card.Button.onClick.AddListener(() => ToggleCard(card));
                cards.Add(card);
                cardRank.Add(cardRankValue);
                cardRow.Add(row + line);
            }
            int lines = (n + cols - 1) / cols;
            row += lines;
            y += lines * CardHeight + (lines - 1) * CardGap + SectionGap;
        }
        boardContent.sizeDelta = new Vector2(boardContent.sizeDelta.x, y + BoardPadding - SectionGap);
    }

    // ------------------------------------------------------------
    //  操作
    // ------------------------------------------------------------

    void ToggleCard(SkillCardView card)
    {
        RuntimeUi.ClearUiSelection();
        Seat seat = Current;
        int index = cards.IndexOf(card);
        if (seat == null || index < 0 || leaving) return;
        focusIndex = index;
        LoadoutToggle result = SectionOf(seat, cardRank[index]).Toggle(card.Skill.Id);
        if (result == LoadoutToggle.Full || result == LoadoutToggle.Locked) card.Shake();
        Refresh();
    }

    // 「決定」：次の人の編成へ／対局開始
    void Next()
    {
        if (leaving) return;
        RuntimeUi.ClearUiSelection();
        Seat seat = Current;
        if (seat != null && !IsReady(seat))
        {
            Debug.LogWarning("魔法の編成が終わっていません");
            return;
        }
        if (!IsLastStep)
        {
            ShowStep(step + 1);
            return;
        }
        StartMatch();
    }

    // 「戻る」：後手のステップなら先手へ。討伐任務なら駒の編成へ
    void Back()
    {
        if (leaving) return;
        RuntimeUi.ClearUiSelection();
        if (step > 0)
        {
            ShowStep(step - 1);
            return;
        }
        if (MatchSetup.IsBossRaid)
        {
            leaving = true;
            SceneManager.LoadScene(SceneNames.Formation);
        }
    }

    bool CanGoBack => step > 0 || MatchSetup.IsBossRaid;

    void StartMatch()
    {
        SkillDefinition[] p1 = new SkillDefinition[SkillRanks.SlotCount];
        SkillDefinition[] p2 = new SkillDefinition[SkillRanks.SlotCount];
        foreach (Seat seat in seats)
        {
            if (!IsReady(seat)) return;
            System.Array.Copy(SlotsOf(seat), seat.player == PlayerType.Player1 ? p1 : p2, SkillRanks.SlotCount);
        }
        // CPU と対戦：CPU の分の魔法を選ぶ（Prototype と同じく CPU が自分で選ぶ）
        foreach (PlayerType p in new[] { PlayerType.Player1, PlayerType.Player2 })
        {
            if (!MatchSetup.IsCpu(p)) continue;
            SkillDefinition[] picked = CpuLoadout.Choose(database != null ? database.allSkills : null, GameRng.NewSeed());
            System.Array.Copy(picked, p == PlayerType.Player1 ? p1 : p2, SkillRanks.SlotCount);
            Debug.Log($"CPU（{(p == PlayerType.Player1 ? "先手" : "後手")}）の編成：{CpuLoadout.Describe(picked)}");
        }

        SkillDeck deck1 = ScriptableObject.CreateInstance<SkillDeck>();
        deck1.skills = new List<SkillDefinition>(p1);
        SkillDeck deck2 = ScriptableObject.CreateInstance<SkillDeck>();
        deck2.skills = new List<SkillDefinition>(p2);
        DeckTransferManager.Player1SelectedDeck = deck1;
        DeckTransferManager.Player2SelectedDeck = deck2;

        leaving = true;
        if (sceneManager != null) sceneManager.StartMatch();
        else SceneManager.LoadScene(SceneNames.Match);
    }

    // ゲーム開始ボタン（古いシーンの OnClick から呼ばれても動くように残す）
    public void OnPlayButtonClicked() => Next();

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    void Refresh()
    {
        Seat seat = Current;
        for (int r = 0; r < SkillRanks.All.Length; r++)
        {
            TextMeshProUGUI header = rankHeaders != null && r < rankHeaders.Length ? rankHeaders[r] : null;
            if (header == null || seat == null) continue;
            SkillRank rank = SkillRanks.All[r];
            LoadoutSection sec = SectionOf(seat, rank);
            string color = ColorUtility.ToHtmlStringRGB(SkillRanks.ColorOf(rank));
            string countColor = sec.Done ? "#69F0AE" : "#FFFFFF";
            header.text = $"<color=#{color}>◆ {SkillRanks.Label(rank)}</color>　<size=75%><color={countColor}>{sec.CounterText()}</color></size>";
        }
        for (int i = 0; i < cards.Count; i++)
        {
            LoadoutSection sec = SectionOf(seat, cardRank[i]);
            cards[i].SetState(sec.IsPicked(cards[i].Skill.Id), sec.Locked);
            cards[i].SetFocused(i == focusIndex);
        }
        bool ready = seat == null || IsReady(seat);
        if (playButton != null) playButton.interactable = ready;
        if (playLabel != null) playLabel.text = IsLastStep ? "決定 ▶ 対局開始" : "決定 ▶ 後手の編成へ";
        if (backButton != null) backButton.gameObject.SetActive(CanGoBack);
        if (backLabel != null) backLabel.text = step > 0 ? "◀ 先手の編成に戻る" : "◀ 駒の編成に戻る";
        PaintFocus(playButton, focusIndex == FocusPlay);
        PaintFocus(backButton, focusIndex == FocusBack);
        if (keyHint != null)
        {
            keyHint.text = "クリックで選ぶ／外す・「詳細」で説明　｜　← → ↑ ↓：選ぶ　Enter：選ぶ／外す・ボタンを押す　I：詳細" + (CanGoBack ? "　Esc：戻る" : "");
        }
    }

    // キーボードで選んでいる下のボタンに、太い黄色の枠を付ける
    static void PaintFocus(Button b, bool focused)
    {
        if (b == null) return;
        Outline line = b.GetComponent<Outline>();
        if (line == null) return;
        line.effectColor = focused ? RuntimeUi.ArcadeYellow : RuntimeUi.WithAlpha(Color.white, 0.7f);
        line.effectDistance = focused ? new Vector2(6f, -6f) : new Vector2(3f, -3f);
    }

    // ------------------------------------------------------------
    //  「詳細」・キーボード
    // ------------------------------------------------------------

    void OnCardHover(SkillCardView card)
    {
        if (SkillDetailPopup.IsOpen) return;
        int index = cards.IndexOf(card);
        if (index < 0 || index == focusIndex) return;
        focusIndex = index;
        Refresh();
    }

    void OpenDetail(SkillCardView card)
    {
        if (card == null || card.Skill == null) return;
        int index = cards.IndexOf(card);
        if (index >= 0 && index != focusIndex)
        {
            focusIndex = index;
            Refresh();
        }
        SkillDetailPopup.Open(card.Skill, (RectTransform)card.transform, DetailSources());
    }

    RulesSources DetailSources()
    {
        if (detailSources != null) return detailSources;
        detailSources = new RulesSources();
        if (database != null) detailSources.Magics = database.Selectable;
        ForgeRecipeBook book = ForgeRecipeBook.LoadDefault();
        if (book != null) detailSources.ForgeRecipes = book.recipes;
        return detailSources;
    }

    // 上下の段のうち、今のカードに一番近いカード（なければ -1）
    int NearestInRow(int targetRow)
    {
        if (focusIndex < 0 || focusIndex >= cards.Count) return -1;
        float x = ((RectTransform)cards[focusIndex].transform).anchoredPosition.x;
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < cards.Count; i++)
        {
            if (cardRow[i] != targetRow) continue;
            float d = Mathf.Abs(((RectTransform)cards[i].transform).anchoredPosition.x - x);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    void MoveFocus(int dx, int dy)
    {
        int lastRow = cards.Count > 0 ? cardRow[cards.Count - 1] : -1;
        if (focusIndex == FocusPlay || focusIndex == FocusBack)
        {
            if (dx != 0 && CanGoBack) focusIndex = focusIndex == FocusPlay ? FocusBack : FocusPlay;
            else if (dy < 0 && cards.Count > 0)
            {
                // 一番下の段の、ボタンに近い方の端へ
                int first = cardRow.IndexOf(lastRow);
                focusIndex = focusIndex == FocusBack ? first : cards.Count - 1;
            }
        }
        else if (dx != 0)
        {
            focusIndex = Mathf.Clamp(focusIndex + dx, 0, cards.Count - 1);
        }
        else if (dy != 0)
        {
            int row = cardRow[focusIndex] + dy;
            if (row > lastRow) focusIndex = FocusPlay;
            else
            {
                int next = NearestInRow(row);
                if (next >= 0) focusIndex = next;
            }
        }
        ScrollToFocus();
        Refresh();
    }

    // キーボードで選んだカードが見えるように縦にスクロールする
    void ScrollToFocus()
    {
        if (board == null || boardContent == null || focusIndex < 0 || focusIndex >= cards.Count) return;
        RectTransform viewport = board.viewport != null ? board.viewport : (RectTransform)board.transform;
        float contentH = boardContent.rect.height, viewH = viewport.rect.height;
        if (contentH <= viewH) return;
        RectTransform rt = (RectTransform)cards[focusIndex].transform;
        float top = -rt.anchoredPosition.y - HeaderHeight - BoardPadding, bottom = -rt.anchoredPosition.y + CardHeight + BoardPadding;
        float scroll = (1f - board.verticalNormalizedPosition) * (contentH - viewH);
        if (top < scroll) scroll = top;
        else if (bottom > scroll + viewH) scroll = bottom - viewH;
        board.verticalNormalizedPosition = 1f - Mathf.Clamp01(scroll / (contentH - viewH));
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (k == null || leaving || Time.frameCount == openedFrame) return;
        bool esc = k.escapeKey.wasPressedThisFrame;
        bool info = k.iKey.wasPressedThisFrame;
        bool enter = k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame;

        // 「詳細」を開いている間は、Esc（と I・Enter）で閉じるだけ
        if (SkillDetailPopup.IsOpen)
        {
            if (esc || info || enter) SkillDetailPopup.CloseCurrent();
            return;
        }
        if (RulesOverlayView.IsBlockingInput) return;

        if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) MoveFocus(-1, 0);
        else if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) MoveFocus(1, 0);
        else if (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame) MoveFocus(0, -1);
        else if (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame) MoveFocus(0, 1);

        SkillCardView focused = focusIndex >= 0 && focusIndex < cards.Count ? cards[focusIndex] : null;
        if (info && focused != null) OpenDetail(focused);
        else if (enter)
        {
            if (focused != null) ToggleCard(focused);
            else if (focusIndex == FocusPlay && playButton != null && playButton.interactable) Next();
            else if (focusIndex == FocusBack && CanGoBack) Back();
        }
        else if (esc && CanGoBack) Back();
    }

    void OnDisable()
    {
        SkillDetailPopup.CloseCurrent();
    }
}

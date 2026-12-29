using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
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
//    一番下の段から ↓ で「決定」「戻る」のボタンに、一番上の段から ↑ で「おすすめ」・右上の「戦闘型」のボタンに移り、Enter で押す（パッドの十字キー・A も同じ）
//  ・デバッグ用の魔法（SkillDefinition.debugOnly。魔力の火花）は候補に出さない（Prototype の RETIRED_SKILLS）
//  ・候補は討伐任務で使える魔法だけ（RaidRules.IsMagicUsable。通常対局も同じ）。討伐任務の戦闘型はボスの定義のもの（合戦将棋型）なので、戦闘型の選択は出さない
// 討伐任務では「決定」で最終確認（RaidReviewView）を出し、そこで「出撃」を押すと対局を始める。最終確認の「変更」で
// 初期配置・錬成駒（Formation シーンへ）・魔法スキル（この画面）を選び直せ、選び直して「決定」を押すと最終確認へ戻る。
// 魔法スキルを直しに来たときの「戻る」は「変更せずに最終確認へ」（最終確認を出したときの選択に戻す）。
// 最終確認を出す・Formation シーンへ行くときは、選んだ魔法を DeckTransferManager に入れておく（戻ってきたときにそれを選んだ状態で開く）
// 選んだ魔法は枠の順（通常 3・必殺・超常。ランクの中は候補の並び順＝エナジーの少ない順）に SkillDeck に入れて、DeckTransferManager で対局（GameSystem）に渡す。
// 部品は OrganizationScene のヒエラルキーに置いてある：見出し・ボタンと、スクロール（LoadoutBoard）の Content の中のランクの欄（Section_Normal など）。
// 欄は 見出し（Header）とカードの列（Cards。GridLayoutGroup）で、Content の VerticalLayoutGroup が上から並べる。カードの大きさ・間隔はシーンの GridLayoutGroup で決める。
// カードの列には SkillOptionButton のプレハブを置いてあり（エディターで見た目を確かめる用）、実行時はそれに候補の魔法を入れる。足りなければプレハブから足し、余りは隠す
public class DeckSelectController : MonoBehaviour
{
    // ランク 1 つ分の欄（シーンに置いた部品）
    [Serializable]
    private class RankSection
    {
        public GameObject root;            // 欄ごと（候補がないランクは隠す）
        public TextMeshProUGUI header;     // 「◆ 通常魔法　3つ選ぶ（選択中 1 / 3）」
        public RectTransform cardList;     // カードを並べる（GridLayoutGroup）
    }

    [Header("Skill Database Reference")]
    [SerializeField] private SkillDatabase database;

    [Header("見出し（シーンに置いた部品）")]
    [SerializeField] private TextMeshProUGUI titleText;   // 「☗ 先手　魔法スキル編成」
    [SerializeField] private TextMeshProUGUI stepText;    // 「STEP 1 / 2」
    [SerializeField] private TextMeshProUGUI guideText;   // 何をいくつ選ぶか

    [Header("カードを並べる場所")]
    [SerializeField] private ScrollRect board;                 // 縦にスクロール（カードが入りきらない画面の大きさのとき）
    [SerializeField] private RectTransform boardContent;       // ランクの欄を入れる（ScrollRect の Content）
    [SerializeField] private RankSection[] rankSections;       // ランクの欄（SkillRanks.All の順に 3 つ）
    [SerializeField] private GameObject skillButtonPrefab;     // カードが足りないときに足すプレハブ（SkillOptionButton。SkillCardView 付き）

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

    [Header("討伐任務の最終確認")]
    [SerializeField] private RaidReviewView raidReview;        // 最終確認の画面
    [SerializeField] private GameObject selectRoot;            // 魔法の編成の画面の部品（最終確認を出している間は隠す）

    const float ScrollMargin = 56f; // キーボードで選んだカードへスクロールするとき、上に残す幅（ランクの見出しが見えるように）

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
    int focusIndex = -1;                                    // 0〜cards.Count-1：カード。FocusPlay・FocusBack：下のボタン。FocusPreset - i・FocusRuleset - i：上のボタン（左から i 番目）
    const int FocusPlay = -2, FocusBack = -3;
    const int FocusPreset = -100, FocusRuleset = -200;
    int PresetFocus => focusIndex <= FocusPreset && focusIndex > FocusRuleset ? FocusPreset - focusIndex : -1;    // 選んでいるおすすめ編成（なければ -1）
    int RulesetFocus => focusIndex <= FocusRuleset ? FocusRuleset - focusIndex : -1;                              // 選んでいる戦闘型（なければ -1）
    int openedFrame;
    bool leaving;
    bool editingFromReview;                                 // 討伐任務の最終確認から、魔法スキルを直しに来ている
    bool hintForPad;                                        // 操作の案内をパッド用にしているか

    // おすすめ編成（展示。ExhibitionConfig.presets）：カードの欄の上に並べるボタン。押すとその編成を選んだ状態にする
    readonly List<LoadoutPreset> presets = new List<LoadoutPreset>();
    readonly List<Button> presetButtons = new List<Button>();
    TextMeshProUGUI presetNote;
    RulesSources detailSources;

    void Start()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        foreach (SkillRank rank in SkillRanks.All) candidates[rank] = Candidates(rank);
        BuildCards();
        CollectPresets();
        BuildPresetRow();
        BuildSeats();
        if (rulesetPicker != null) rulesetPicker.SetCovered(false);
        if (playButton != null) playButton.onClick.AddListener(Next);
        if (backButton != null) backButton.onClick.AddListener(Back);
        ShowStep(0);
        // 討伐任務：駒の編成の画面で初期配置・錬成駒を直して（またはやめて）戻ってきたら、最終確認をそのまま出す
        bool toReview = MatchSetup.RaidReturnToReview;
        MatchSetup.RaidReturnToReview = false;
        if (toReview && UsesReview && Current != null && IsReady(Current)) OpenReview();
    }

    // ------------------------------------------------------------
    //  候補とステップ
    // ------------------------------------------------------------

    // ランクの候補。使うエナジーの少ない順（同じなら SkillDatabase の順）
    List<SkillDefinition> Candidates(SkillRank rank)
    {
        List<SkillDefinition> result = new List<SkillDefinition>();
        if (database == null) return result;
        foreach (SkillDefinition skill in database.allSkills)
        {
            if (skill == null || !skill.Selectable || skill.rank != rank || result.Contains(skill)) continue;
            if (!RaidRules.IsMagicUsable(skill.Id)) continue; // 討伐任務で使える魔法だけ（通常対局も同じ）
            // 同じエナジーの魔法のうしろに入れる
            int at = result.FindIndex(s => s.cost > skill.cost);
            result.Insert(at < 0 ? result.Count : at, skill);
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
            // 前の対局の編成がなければ、おすすめ編成（ExhibitionConfig.defaultPreset）を選んだ状態で開く（初見でもそのまま「決定」で始められる）
            LoadoutPreset preset = prev == null && UsesPresets ? ExhibitionConfig.Current.DefaultPreset : null;
            foreach (SkillRank rank in SkillRanks.All)
            {
                List<string> ids = candidates[rank].ConvertAll(s => s.Id);
                List<string> before = new List<string>();
                if (prev != null && prev.skills != null)
                {
                    foreach (SkillDefinition s in prev.skills) if (s != null && s.rank == rank) before.Add(s.Id);
                }
                else if (preset != null) before = preset.IdsOf(rank);
                seat.sections.Add(new LoadoutSection(SkillRanks.Pick(rank), ids, before, RequiredOf(rank)));
            }
            seats.Add(seat);
        }
    }

    // 必ず入れる魔法（要塞：第 4 階層を抜けるのに使う剣・ワープ。FortressRules.Floor4Magic。月面要塞は階層の中身が違うので自由に選べる。
    // 天空要塞は、第 1 階層の空を渡るのに翼かワープが要る：どちらでもよいので、ここでは決めずに「決定」で確かめる。MissingSkyMagic）
    static IEnumerable<string> RequiredOf(SkillRank rank)
    {
        return MatchSetup.IsFortress && !MatchSetup.Boss.IsMoon && rank == SkillRank.Normal ? FortressRules.Floor4Magic : null;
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

    bool IsReady(Seat seat) => seat.sections.TrueForAll(s => s.Done) && !MissingSkyMagic(seat);

    // 天空要塞で、空を渡る魔法（翼・ワープ）が 1 つも入っていないか（第 1 階層から先へ進めなくなる）
    static bool MissingSkyMagic(Seat seat)
    {
        if (!MatchSetup.IsFortress || !MatchSetup.Boss.IsSkyFort) return false;
        return !seat.sections.Exists(s => s.Ordered().Exists(id => System.Array.IndexOf(SkyRules.CrossMagic, id) >= 0));
    }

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
                ? $"討伐任務：{(MatchSetup.Boss != null ? MatchSetup.Boss.NameWithLevel(MatchSetup.LevelOf(MatchSetup.Boss)) : "ボス")}　魔法スキル"
                : $"{(seat.player == PlayerType.Player1 ? "☗" : "☖")} {side}　魔法スキル編成";
        }
        if (stepText != null) stepText.text = MatchSetup.IsShogiBoss ? "STEP 1 / 1" : MatchSetup.IsBossRaid ? "STEP 3 / 3" : $"STEP {step + 1} / {seats.Count}";
        if (guideText != null) guideText.text = GuideFor(seat);
        // 揃った状態（おすすめ編成・前の対局の編成）で開いたら「決定」にカーソルを置く（Enter 1 回で進める）
        focusIndex = cards.Count > 0 && !(UsesPresets && IsReady(seat)) ? 0 : FocusPlay;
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
        if (!MatchSetup.IsBossRaid) text += "\n<size=85%>盾・剣などは王将だけにかかります（超常魔法は最初から解放済み）。</size>";
        if (MatchSetup.IsVsCpu)
        {
            // 対戦相手（CpuOpponentDef）に編成があれば、その編成で戦う（ExhibitionSetup.CpuSlots）
            CpuOpponentDef opponent = MatchSetup.CpuOpponent;
            string problem;
            text += opponent != null && opponent.loadout != null && opponent.loadout.IsComplete(out problem)
                ? $"\n<size=85%>相手は「{opponent.Label}」（{MatchSetup.SideLabel(MatchSetup.CpuSide)}）。魔法は「{opponent.loadout.Label}」の編成で戦います。</size>"
                : $"\n<size=85%>{MatchSetup.SideLabel(MatchSetup.CpuSide)}の魔法は CPU が自分で選びます。</size>";
        }
        if (MatchSetup.IsFortress && MatchSetup.Boss.IsSkyFort) text += $"\n<size=85%>{MatchSetup.Boss.Name}：第 1 階層を抜けるのに、<color=#FFD54A>「翼」か「ワープ」のどちらか</color>が必要です。空を舞う天使駒には「翼」と「弓矢」が役に立ちます。魔法と錬成は、第 1 階層からすべて使えます。</size>";
        else if (MatchSetup.IsFortress && MatchSetup.Boss.IsMoon) text += $"\n<size=85%>{MatchSetup.Boss.Name}：魔法と錬成は、第 1 階層からすべて使えます。超常魔法は 1 回だけですが、各階層の回復アイテムを取ると、もう一度使えるようになります。</size>";
        else if (MatchSetup.IsFortress) text += $"\n<size=85%>{MatchSetup.Boss.Name}：剣とワープは第 4 階層を抜けるのに必要なので、はじめから選ばれています（外せません）。魔法は第 4 階層から（剣・ワープだけ）、第 5 階層ですべて使えます。</size>";
        else if (MatchSetup.IsShogiBoss) text += MatchSetup.Formation != null && MatchSetup.Formation.forgePicks.Count > 0
            ? $"\n<size=85%>棋士戦（{KishiLevels.Label(MatchSetup.KishiLevel)}）：あなたの駒は王将 1 枚だけ。魔法と錬成（特殊な駒）で戦います（守りのワープ・壁・盾、攻めの剣・ボム・隕石など）。超常魔法は最初から解放済み。</size>"
            : $"\n<size=85%>棋士戦（{KishiLevels.Label(MatchSetup.KishiLevel)}）：あなたの駒は王将 1 枚だけ。錬成もできないので、魔法が唯一の武器です（守りのワープ・壁・盾、攻めの剣・ボム・隕石など）。超常魔法は最初から解放済み。</size>";
        else if (MatchSetup.IsBossRaid) text += "\n<size=85%>討伐任務で使える魔法だけが並びます。盾・剣などは王将だけにかかります（超常魔法は最初から解放済み）。</size>"
            + (MatchSetup.Boss != null && MatchSetup.Boss.HasSky ? "\n<size=85%>中立陣地と敵陣は空です。王将が飛竜に近づくには「翼」が必要です。</size>" : "");
        return text;
    }

    // ------------------------------------------------------------
    //  カードを並べる
    // ------------------------------------------------------------

    // ランクの欄のカードに候補の魔法を入れる（候補はどの席でも同じなので最初に 1 回だけ）。位置と大きさはシーンのレイアウトの部品が決める
    void BuildCards()
    {
        cards.Clear();
        cardRank.Clear();
        if (rankSections == null || rankSections.Length < SkillRanks.All.Length)
        {
            Debug.LogError("編成画面のランクの欄（rankSections）が OrganizationScene に設定されていません。");
            return;
        }
        for (int r = 0; r < SkillRanks.All.Length; r++)
        {
            SkillRank rank = SkillRanks.All[r];
            List<SkillDefinition> list = candidates[rank];
            RankSection section = rankSections[r];
            if (section.root != null) section.root.SetActive(list.Count > 0);
            if (section.cardList == null) continue;

            // 欄に置いてあるカードを順に使い、足りなければプレハブから足す。余ったカードは隠す
            List<SkillCardView> placed = new List<SkillCardView>();
            foreach (Transform child in section.cardList)
            {
                SkillCardView view = child.GetComponent<SkillCardView>();
                if (view != null) placed.Add(view);
            }
            for (int i = 0; i < list.Count; i++)
            {
                GameObject obj;
                if (i < placed.Count) obj = placed[i].gameObject;
                else if (skillButtonPrefab != null) obj = Instantiate(skillButtonPrefab, section.cardList);
                else
                {
                    Debug.LogError("編成画面のカードが足りず、足すプレハブ（skillButtonPrefab）も設定されていません。");
                    break;
                }
                obj.SetActive(true);
                obj.name = $"Card_{list[i].Id}";
                SkillCardView card = SkillCardView.Decorate(obj, list[i], OpenDetail, OnCardHover);
                if (card == null) { obj.SetActive(false); continue; }
                if (card.Button != null) card.Button.onClick.AddListener(() => ToggleCard(card));
                cards.Add(card);
                cardRank.Add(rank);
            }
            for (int i = list.Count; i < placed.Count; i++) placed[i].gameObject.SetActive(false);
        }
        if (boardContent != null) LayoutRebuilder.ForceRebuildLayoutImmediate(boardContent);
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
        if (UsesReview)
        {
            OpenReview();
            return;
        }
        StartMatch();
    }

    // 「戻る」：後手のステップなら先手へ。討伐任務なら駒の編成へ（最終確認から直しに来たときは、変えずに最終確認へ）
    void Back()
    {
        if (leaving) return;
        RuntimeUi.ClearUiSelection();
        if (editingFromReview)
        {
            // 最終確認を出したときの選択（DeckTransferManager に入れてある）に戻す
            seats.Clear();
            BuildSeats();
            ShowStep(0);
            OpenReview();
            return;
        }
        if (step > 0)
        {
            ShowStep(step - 1);
            return;
        }
        if (MatchSetup.IsBossRaid)
        {
            // 棋士戦は駒の編成がない：ボス選択へ戻る
            leaving = true;
            SceneTransition.Load(MatchSetup.IsShogiBoss ? SceneNames.BossSelect : SceneNames.Formation);
        }
    }

    bool CanGoBack => step > 0 || MatchSetup.IsBossRaid;

    // 討伐任務で、最終確認を出すか
    bool UsesReview => MatchSetup.IsBossRaid && raidReview != null;

    // ------------------------------------------------------------
    //  討伐任務の最終確認
    // ------------------------------------------------------------

    void OpenReview()
    {
        Seat seat = Current;
        if (seat == null || !IsReady(seat)) return;
        SaveDecks();
        editingFromReview = false;
        SkillDetailPopup.CloseCurrent();
        if (selectRoot != null) selectRoot.SetActive(false);
        raidReview.Open(MatchSetup.Boss, MatchSetup.Formation, SlotsOf(seat), OnReviewChoice);
    }

    void OnReviewChoice(RaidReviewView.Choice choice)
    {
        if (leaving) return;
        switch (choice)
        {
            case RaidReviewView.Choice.Start:
                StartMatch();
                break;
            case RaidReviewView.Choice.EditMagic:
                // この画面で選び直す。「決定」でまた最終確認へ
                raidReview.Close();
                if (selectRoot != null) selectRoot.SetActive(true);
                editingFromReview = true;
                openedFrame = Time.frameCount; // 最終確認で押したキーで、カードを選ばないように
                ShowStep(0);
                break;
            case RaidReviewView.Choice.EditPlacement:
            case RaidReviewView.Choice.EditForge:
                if (MatchSetup.IsShogiBoss) break; // 棋士戦：初期配置（王将 1 枚）と錬成駒は選べない
                // 駒の編成の画面で選び直す。「決定」でまた最終確認へ（MatchSetup.RaidReturnToReview）
                MatchSetup.RaidEdit = choice == RaidReviewView.Choice.EditPlacement ? RaidEditTarget.Placement : RaidEditTarget.Forge;
                leaving = true;
                SceneTransition.Load(SceneNames.Formation);
                break;
        }
    }

    // 選んだ魔法を DeckTransferManager に入れる（CPU の分は CpuLoadout が選ぶ）。全部の席が揃っていなければ false
    bool SaveDecks()
    {
        SkillDefinition[] p1 = new SkillDefinition[SkillRanks.SlotCount];
        SkillDefinition[] p2 = new SkillDefinition[SkillRanks.SlotCount];
        foreach (Seat seat in seats)
        {
            if (!IsReady(seat)) return false;
            System.Array.Copy(SlotsOf(seat), seat.player == PlayerType.Player1 ? p1 : p2, SkillRanks.SlotCount);
        }
        // CPU と対戦：CPU の分の魔法を選ぶ（Prototype と同じく CPU が自分で選ぶ）
        foreach (PlayerType p in new[] { PlayerType.Player1, PlayerType.Player2 })
        {
            if (!MatchSetup.IsCpu(p)) continue;
            // 対戦相手の定義（展示の ExhibitionConfig）に編成があればそれ、なければランダム
            SkillDefinition[] picked = ExhibitionSetup.CpuSlots(database != null ? database.allSkills : null);
            System.Array.Copy(picked, p == PlayerType.Player1 ? p1 : p2, SkillRanks.SlotCount);
            Debug.Log($"CPU（{(p == PlayerType.Player1 ? "先手" : "後手")}）の編成：{CpuLoadout.Describe(picked)}");
        }

        SkillDeck deck1 = ScriptableObject.CreateInstance<SkillDeck>();
        deck1.skills = new List<SkillDefinition>(p1);
        SkillDeck deck2 = ScriptableObject.CreateInstance<SkillDeck>();
        deck2.skills = new List<SkillDefinition>(p2);
        DeckTransferManager.Player1SelectedDeck = deck1;
        DeckTransferManager.Player2SelectedDeck = deck2;
        return true;
    }

    void StartMatch()
    {
        if (!SaveDecks()) return;
        leaving = true;
        if (sceneManager != null) sceneManager.StartMatch();
        else SceneTransition.Load(SceneNames.Match);
    }

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    void Refresh()
    {
        Seat seat = Current;
        for (int r = 0; r < SkillRanks.All.Length; r++)
        {
            TextMeshProUGUI header = rankSections != null && r < rankSections.Length ? rankSections[r].header : null;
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
            string id = cards[i].Skill.Id;
            cards[i].SetState(sec.IsPicked(id), sec.IsLocked(id), sec.IsRequired(id) ? "必須" : null);
            cards[i].SetFocused(i == focusIndex);
        }
        bool ready = seat == null || IsReady(seat);
        if (playButton != null) playButton.interactable = ready;
        if (playLabel != null) playLabel.text = seat != null && MissingSkyMagic(seat) && seat.sections.TrueForAll(s => s.Done) ? "「翼」か「ワープ」が必要です" : !IsLastStep ? "決定 ▶ 後手の編成へ" : UsesReview ? "決定 ▶ 最終確認へ" : "決定 ▶ 対局開始";
        if (backButton != null) backButton.gameObject.SetActive(CanGoBack);
        if (backLabel != null) backLabel.text = editingFromReview ? "◀ 変更せずに最終確認へ" : step > 0 ? "◀ 先手の編成に戻る" : MatchSetup.IsShogiBoss ? "◀ ボス選択へ" : "◀ 駒の編成に戻る";
        PaintFocus(playButton, focusIndex == FocusPlay);
        PaintFocus(backButton, focusIndex == FocusBack);
        if (rulesetPicker != null) rulesetPicker.SetFocused(FocusedRulesetButton());
        RefreshPresets();
        RefreshKeyHint();
    }

    // ------------------------------------------------------------
    //  おすすめ編成（展示。ExhibitionConfig）
    // ------------------------------------------------------------

    // 討伐任務は使える魔法が限られるので出さない
    bool UsesPresets => !MatchSetup.IsBossRaid && presets.Count > 0;

    void CollectPresets()
    {
        presets.Clear();
        if (MatchSetup.IsBossRaid) return;
        foreach (LoadoutPreset p in ExhibitionConfig.Current.Presets)
        {
            string problem;
            if (p.IsComplete(out problem)) presets.Add(p);
            else Debug.LogWarning($"おすすめ編成「{p.Label}」は魔法が揃っていない（{problem}）ので、編成画面に出しません。");
        }
    }

    // カードの欄の上（スクロールの Content の先頭）に、おすすめ編成のボタンを 1 行で横に並べる（見出し・ボタン・説明）。
    // Content の VerticalLayoutGroup が欄と一緒に並べるので、シーンの部品とは重ならない
    void BuildPresetRow()
    {
        if (!UsesPresets || boardContent == null) return;
        TMP_FontAsset font = RuntimeUi.LoadFont();
        GameObject row = new GameObject("Section_Presets", typeof(RectTransform));
        row.transform.SetParent(boardContent, false);
        row.transform.SetAsFirstSibling();
        LayoutElement le = row.AddComponent<LayoutElement>();
        le.minHeight = le.preferredHeight = 64f;
        le.flexibleWidth = 1f;
        HorizontalLayoutGroup h = row.AddComponent<HorizontalLayoutGroup>();
        h.spacing = 12f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true; h.childControlHeight = true;
        h.childForceExpandWidth = false; h.childForceExpandHeight = true;

        TextMeshProUGUI header = RuntimeUi.CreateText("Header", row.transform,
            "<color=#FFD400>★ おすすめ</color>\n<size=70%>押すだけでそろう</size>", 28f, Color.white, TextAlignmentOptions.Left, font);
        header.gameObject.AddComponent<LayoutElement>().preferredWidth = 190f;
        for (int i = 0; i < presets.Count; i++)
        {
            LoadoutPreset preset = presets[i];
            TextMeshProUGUI label;
            Button b = RuntimeUi.CreateButton($"Preset_{preset.Id}", row.transform, RuntimeUi.ArcadeOff, $"{i + 1}. {preset.Label}", 26f, font, out label);
            b.gameObject.AddComponent<LayoutElement>().preferredWidth = 300f;
            b.onClick.AddListener(() => ApplyPreset(preset));
            presetButtons.Add(b);
        }
        presetNote = RuntimeUi.CreateText("Note", row.transform, "", 20f, new Color(1f, 1f, 1f, 0.9f), TextAlignmentOptions.Left, font);
        presetNote.enableAutoSizing = true;
        presetNote.fontSizeMin = 14f;
        presetNote.fontSizeMax = 20f;
        LayoutElement noteLe = presetNote.gameObject.AddComponent<LayoutElement>();
        noteLe.flexibleWidth = 1f;
        noteLe.minWidth = 200f;
        LayoutRebuilder.ForceRebuildLayoutImmediate(boardContent);
    }

    // 今の席の魔法を、おすすめ編成のとおりに選び直す
    void ApplyPreset(LoadoutPreset preset)
    {
        RuntimeUi.ClearUiSelection();
        Seat seat = Current;
        if (seat == null || preset == null || leaving) return;
        for (int r = 0; r < SkillRanks.All.Length; r++)
        {
            SkillRank rank = SkillRanks.All[r];
            seat.sections[r] = new LoadoutSection(SkillRanks.Pick(rank), candidates[rank].ConvertAll(sk => sk.Id), preset.IdsOf(rank), RequiredOf(rank));
        }
        if (IsReady(seat)) focusIndex = FocusPlay; // そのまま Enter で「決定」
        Refresh();
    }

    // 今の席の選択と同じおすすめ編成（なければ null）
    LoadoutPreset MatchingPreset(Seat seat)
    {
        if (seat == null) return null;
        foreach (LoadoutPreset p in presets)
        {
            bool same = true;
            foreach (SkillRank rank in SkillRanks.All)
            {
                List<string> want = p.IdsOf(rank);
                List<string> have = SectionOf(seat, rank).Ordered();
                if (want.Count != have.Count || !want.TrueForAll(have.Contains)) { same = false; break; }
            }
            if (same) return p;
        }
        return null;
    }

    void RefreshPresets()
    {
        if (presetButtons.Count == 0) return;
        LoadoutPreset matching = MatchingPreset(Current);
        for (int i = 0; i < presetButtons.Count; i++) RuntimeUi.PaintChoice(presetButtons[i], presets[i] == matching, i == PresetFocus);
        if (presetNote != null)
        {
            presetNote.text = matching != null
                ? $"<color=#69F0AE>選択中：{matching.Label}</color>\n{matching.tagline}"
                : "自分で選んだ編成です\n（おすすめのボタンで選び直せます）";
        }
    }

    // 操作の案内：最後に触ったのがパッドならパッドのボタンで出す
    void RefreshKeyHint()
    {
        if (keyHint == null) return;
        hintForPad = PadInput.ShowPadLabels;
        keyHint.text = hintForPad
            ? "十字キー：選ぶ　A：選ぶ／外す・ボタンを押す　Y：詳細" + (CanGoBack ? "　B：戻る" : "") + (UsesPresets ? "　X：おすすめ編成" : "") + "　（↓の先：決定" + (MatchSetup.IsBossRaid ? "" : UsesPresets ? "・↑の先：おすすめ／戦闘型" : "・↑の先：戦闘型") + "）"
            : "クリックで選ぶ／外す・「詳細」で説明　｜　← → ↑ ↓：選ぶ　Enter：選ぶ／外す・ボタンを押す　I：詳細" + (CanGoBack ? "　Esc：戻る" : "")
              + (UsesPresets ? $"　1〜{presets.Count}：おすすめ編成" : "");
    }

    // target が from から見て左（-1）か右（+1）か
    static int SideOf(Button target, Button from)
    {
        if (target == null || from == null) return 0;
        return target.transform.position.x < from.transform.position.x ? -1 : 1;
    }

    // キーボード・パッドで選んでいる下のボタンに、太い白い枠を付けて少し大きくする。
    // （ボタンが黄色なので、黄色の枠では見えない。選んでいないボタンの枠は目立たない色にする）
    static void PaintFocus(Button b, bool focused)
    {
        if (b == null) return;
        b.transform.localScale = focused ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;
        Outline line = b.GetComponent<Outline>();
        if (line == null) return;
        line.effectColor = focused ? Color.white : RuntimeUi.WithAlpha(RuntimeUi.ArcadeInk, 0.8f);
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

    // カードの上端・下端・中央の横の位置（Content の中の座標。並びはシーンのレイアウトの部品が決めるので、実際の位置から読む）
    Vector3 CardTop(int index) => CardCorner(index, 1);
    Vector3 CardBottom(int index) => CardCorner(index, 0);

    Vector3 CardCorner(int index, int corner)
    {
        Vector3[] c = new Vector3[4];
        ((RectTransform)cards[index].transform).GetWorldCorners(c); // 0：左下・1：左上・2：右上・3：右下
        Vector3 p = corner == 1 ? (c[1] + c[2]) * 0.5f : (c[0] + c[3]) * 0.5f;
        return boardContent != null ? boardContent.InverseTransformPoint(p) : p;
    }

    // カードの段（画面の上から何段目か。ランクをまたいで通し）。同じ高さのカードを 1 段とする
    List<int> CardRows()
    {
        List<int> rows = new List<int>(cards.Count);
        int row = -1;
        float lastTop = float.MaxValue;
        for (int i = 0; i < cards.Count; i++)
        {
            float top = CardTop(i).y;
            if (Mathf.Abs(top - lastTop) > 1f) { row++; lastTop = top; }
            rows.Add(row);
        }
        return rows;
    }

    // 段 targetRow のうち、今のカードに一番近いカード（なければ -1）
    int NearestInRow(List<int> rows, int targetRow)
    {
        if (focusIndex < 0 || focusIndex >= cards.Count) return -1;
        float x = CardTop(focusIndex).x;
        int best = -1;
        float bestDist = float.MaxValue;
        for (int i = 0; i < cards.Count; i++)
        {
            if (rows[i] != targetRow) continue;
            float d = Mathf.Abs(CardTop(i).x - x);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    // 右上の「戦闘型」のボタン（討伐任務では空）
    List<Button> RulesetButtons() => rulesetPicker != null ? rulesetPicker.Buttons() : new List<Button>();

    Button FocusedRulesetButton()
    {
        int i = RulesetFocus;
        if (i < 0) return null;
        List<Button> list = RulesetButtons();
        return i < list.Count ? list[i] : null;
    }

    // from から上の段へ：おすすめ編成（includePresets のとき）→ 右上の戦闘型。どちらもなければ動かない
    void FocusAbove(Transform from, bool includePresets)
    {
        int i = includePresets ? RuntimeUi.NearestByX(presetButtons, from) : -1;
        if (i >= 0) { focusIndex = FocusPreset - i; return; }
        i = RuntimeUi.NearestByX(RulesetButtons(), from);
        if (i >= 0) focusIndex = FocusRuleset - i;
    }

    // from から下へ：カードの一番上の段の、横の位置がいちばん近いカード
    void FocusTopCard(Transform from)
    {
        if (cards.Count == 0) { focusIndex = FocusPlay; return; }
        List<int> rows = CardRows();
        List<Button> top = new List<Button>();
        for (int i = 0; i < cards.Count && rows[i] == 0; i++) top.Add(cards[i].Button);
        focusIndex = Mathf.Max(0, RuntimeUi.NearestByX(top, from));
    }

    // 上のボタン（おすすめ編成・戦闘型）を選んでいるときの移動
    void MoveTopFocus(int dx, int dy)
    {
        int preset = PresetFocus;
        if (preset >= 0)
        {
            Transform from = presetButtons[Mathf.Min(preset, presetButtons.Count - 1)].transform;
            if (dx != 0) focusIndex = FocusPreset - Mathf.Clamp(preset + dx, 0, presetButtons.Count - 1);
            else if (dy < 0) FocusAbove(from, false);
            else FocusTopCard(from);
            return;
        }
        List<Button> rulesets = RulesetButtons();
        Button now = FocusedRulesetButton();
        if (now == null) { focusIndex = cards.Count > 0 ? 0 : FocusPlay; return; } // 選んでいたボタンが隠れた
        if (dx != 0) focusIndex = FocusRuleset - Mathf.Clamp(RulesetFocus + dx, 0, rulesets.Count - 1);
        else if (dy > 0)
        {
            int i = RuntimeUi.NearestByX(presetButtons, now.transform);
            if (i >= 0) focusIndex = FocusPreset - i;
            else FocusTopCard(now.transform);
        }
    }

    void MoveFocus(int dx, int dy)
    {
        if (PresetFocus >= 0 || RulesetFocus >= 0)
        {
            MoveTopFocus(dx, dy);
            ScrollToFocus();
            Refresh();
            return;
        }
        List<int> rows = CardRows();
        int lastRow = cards.Count > 0 ? rows[cards.Count - 1] : -1;
        if (focusIndex == FocusPlay || focusIndex == FocusBack)
        {
            // 左右は画面の並びのとおり（「戻る」が左・「決定」が右）。端からさらに外へは動かない
            // （前は ← でも → でも反対のボタンへ移ったので、「決定」で → を押すと「戻る」になっていた）
            if (dx != 0)
            {
                if (CanGoBack && focusIndex == FocusPlay && dx == SideOf(backButton, playButton)) focusIndex = FocusBack;
                else if (focusIndex == FocusBack && dx == SideOf(playButton, backButton)) focusIndex = FocusPlay;
            }
            else if (dy < 0 && cards.Count > 0)
            {
                // 一番下の段の、ボタンに近い方の端へ
                int first = rows.IndexOf(lastRow);
                focusIndex = focusIndex == FocusBack ? first : cards.Count - 1;
            }
        }
        else if (dx != 0)
        {
            focusIndex = Mathf.Clamp(focusIndex + dx, 0, cards.Count - 1);
        }
        else if (dy != 0)
        {
            int row = rows[focusIndex] + dy;
            if (row > lastRow) focusIndex = FocusPlay;
            else if (row < 0) FocusAbove(cards[focusIndex].transform, true);
            else
            {
                int next = NearestInRow(rows, row);
                if (next >= 0) focusIndex = next;
            }
        }
        ScrollToFocus();
        Refresh();
    }

    // キーボードで選んだカードが見えるように縦にスクロールする
    void ScrollToFocus()
    {
        if (board != null && PresetFocus >= 0) board.verticalNormalizedPosition = 1f; // おすすめ編成は一番上にある
        if (board == null || boardContent == null || focusIndex < 0 || focusIndex >= cards.Count) return;
        RectTransform viewport = board.viewport != null ? board.viewport : (RectTransform)board.transform;
        float contentH = boardContent.rect.height, viewH = viewport.rect.height;
        if (contentH <= viewH) return;
        // Content の上端からの距離
        float contentTop = boardContent.rect.yMax;
        float top = contentTop - CardTop(focusIndex).y - ScrollMargin;
        float bottom = contentTop - CardBottom(focusIndex).y + ScrollMargin * 0.25f;
        float scroll = (1f - board.verticalNormalizedPosition) * (contentH - viewH);
        if (top < scroll) scroll = top;
        else if (bottom > scroll + viewH) scroll = bottom - viewH;
        board.verticalNormalizedPosition = 1f - Mathf.Clamp01(scroll / (contentH - viewH));
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (leaving || Time.frameCount == openedFrame) return;
        if (raidReview != null && raidReview.IsOpen) return; // 最終確認を出している間は、最終確認（RaidReviewView）が操作を受ける
        if (hintForPad != PadInput.ShowPadLabels) RefreshKeyHint();
        // パッド：十字キー・左スティックで選んで A、Y で詳細、B で戻る
        bool esc = (k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack;
        bool info = (k != null && k.iKey.wasPressedThisFrame) || PadInput.Pressed(PadInput.Button.Y);
        bool enter = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame)) || PadInput.MenuOk;

        // 「詳細」を開いている間は、Esc（と I・Enter）で閉じるだけ
        if (SkillDetailPopup.IsOpen)
        {
            if (esc || info || enter) SkillDetailPopup.CloseCurrent();
            return;
        }
        if (RulesOverlayView.IsBlockingInput) return;

        // おすすめ編成：数字キーで選ぶ・パッドの X で次のおすすめへ
        if (UsesPresets)
        {
            for (int i = 0; i < presets.Count && i < 9; i++)
            {
                if (k != null && (k[Key.Digit1 + i].wasPressedThisFrame || k[Key.Numpad1 + i].wasPressedThisFrame)) { ApplyPreset(presets[i]); return; }
            }
            if (PadInput.Pressed(PadInput.Button.X))
            {
                int now = presets.IndexOf(MatchingPreset(Current));
                ApplyPreset(presets[(now + 1) % presets.Count]);
                return;
            }
        }

        if ((k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.Pressed(PadInput.Dir.Left)) MoveFocus(-1, 0);
        else if ((k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.Pressed(PadInput.Dir.Right)) MoveFocus(1, 0);
        else if ((k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp) MoveFocus(0, -1);
        else if ((k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown) MoveFocus(0, 1);

        SkillCardView focused = focusIndex >= 0 && focusIndex < cards.Count ? cards[focusIndex] : null;
        if (info && focused != null) OpenDetail(focused);
        else if (enter)
        {
            if (focused != null) ToggleCard(focused);
            else if (focusIndex == FocusPlay && playButton != null && playButton.interactable) Next();
            else if (focusIndex == FocusBack && CanGoBack) Back();
            else if (PresetFocus >= 0 && PresetFocus < presets.Count) ApplyPreset(presets[PresetFocus]);
            else if (FocusedRulesetButton() != null) FocusedRulesetButton().onClick.Invoke();
        }
        else if (esc && CanGoBack) Back();
    }

    void OnDisable()
    {
        SkillDetailPopup.CloseCurrent();
    }
}

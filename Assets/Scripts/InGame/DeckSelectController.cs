using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 魔法スキルの編成画面（OrganizationScene）。使える魔法を全部カード（SkillCardView）でランクごとに並べ、合わせて SkillRanks.SlotCount 個まで選ぶ
// （ランクごとの枠はない。超常魔法だけ 1 つまで。空き枠があってもよい）。
//
// 討伐任務（メイン）：このシーンは出撃準備（RaidReviewView）から始まる。編成はおすすめがすべて入っているので（RaidPrep）、そのまま出撃できる。
//  「魔法スキルを変更」を押したとき（または駒の編成の画面のタブから来たとき。MatchSetup.RaidEdit = Magic）だけ、この編成の画面を出す。
//  「決定」で出撃準備へ、「やめて戻る」は変えずに出撃準備へ。上の手順のタブ（パッドは LB・RB）で、初期配置・錬成駒（Formation シーン）へも移れる。
// 通常対局：同じ画面を 1 人ずつ使う（2人で対戦は先手 → 後手。CPU の分は CpuLoadout が選ぶ）。魔法スキルの次に、錬成駒を選ぶ（ForgePickPage）。
//  討伐任務で初期配置の欄がある所に、戦闘型の選択（BattleRulesetPicker。パッドは LB・RB）が出る。
//  見出しの右に「おすすめ編成」（ExhibitionConfig.presets）が並び、押すとその魔法を選んだ状態になる（数字キー・パッドの X でも）
//
//  ・カードを押すと選ぶ／外す（LoadoutPicks。超常魔法は選び直し。いっぱいなら揺れて選べない）。要塞で必ず要る魔法は「必須」（RaidPrep.RequiredMagic）
//  ・カーソルは 1 つ（PadButtonNavigator の黄色い枠。十字キー・矢印キー・マウス）。カーソルの魔法を右の説明欄（LoadoutDetailView）に出す。
//    補足のある魔法は、Y（I キー・「くわしい説明」）で補足まで全部（SkillDetailPopup。ルール説明と同じ文）
//  ・下の LoadoutTray に今の編成。進めないとき（魔法が 0 個・必ず要る魔法がない）は「決定」が灰色で、理由を出す
//  ・候補は討伐任務で使える魔法だけ（RaidRules.IsMagicUsable。通常対局も同じ）。デバッグ用の魔法（SkillDefinition.debugOnly）は出さない
// 選んだ魔法は画面に並ぶ順（通常 → 必殺 → 超常。ランクの中はエナジーの少ない順）に SkillDeck に入れて、DeckTransferManager で対局（GameSystem）に渡す。
// 部品は OrganizationScene のヒエラルキーに置いてある。カードはランクの欄（Section_Normal など）の Cards に SkillOptionButton のプレハブを
// 置いてあり、実行時に候補の魔法を入れる（足りなければプレハブから足し、余りは隠す）。候補が増えたら、入りきるようにカードの高さを縮める
public class DeckSelectController : MonoBehaviour
{
    // ランク 1 つ分の欄（シーンに置いた部品）
    [Serializable]
    private class RankSection
    {
        public GameObject root;            // 欄ごと（候補がないランクは隠す）
        public TextMeshProUGUI header;     // 「通常魔法」「超常魔法　1 つまで」
        public GridLayoutGroup cardGrid;   // カードを並べる
    }

    // おすすめ編成のボタン（通常対局）
    [Serializable]
    private class PresetButton
    {
        public Button button;
        public Image image;
        public TextMeshProUGUI label;
    }

    [Header("Skill Database Reference")]
    [SerializeField] private SkillDatabase database;

    [Header("共通の部品（Assets/Prefabs/Loadout のプレハブ）")]
    [SerializeField] private GameObject selectRoot;            // 編成の画面の部品（出撃準備を出している間は隠す）
    [SerializeField] private LoadoutHeader header;
    [SerializeField] private LoadoutDetailView detail;
    [SerializeField] private LoadoutTray tray;
    [SerializeField] private TextMeshProUGUI keyHint;

    [Header("カード")]
    [SerializeField] private GameObject magicPage;
    [SerializeField] private TextMeshProUGUI magicTitle;       // 「魔法スキル　6 / 8」
    [SerializeField] private RectTransform board;              // ランクの欄を並べる場所（VerticalLayoutGroup）
    [SerializeField] private RankSection[] rankSections;       // ランクの欄（SkillRanks.All の順に 3 つ）
    [SerializeField] private GameObject skillButtonPrefab;     // カードが足りないときに足すプレハブ（SkillOptionButton）
    [SerializeField] private TextMeshProUGUI bossNote;         // 見出しの右：このボスで魔法を選ぶときの注意（討伐任務）

    [Header("通常対局だけの部品")]
    [SerializeField] private GameObject presetRow;             // 見出しの右：おすすめ編成
    [SerializeField] private PresetButton[] presetButtons;
    [SerializeField] private BattleRulesetPicker rulesetPicker;
    [SerializeField] private ForgePickPage forgePage;          // 錬成駒を選ぶページ（討伐任務は Formation シーンで選ぶ）

    [Header("Scene Manager Reference")]
    [SerializeField] private GameSceneManager sceneManager;

    [Header("討伐任務の出撃準備")]
    [SerializeField] private RaidReviewView raidReview;

    const float MaxCardHeight = 104f;

    // 1 人分の編成
    class Seat
    {
        public PlayerType player;
        public LoadoutPicks magic;
        public List<PieceType> forge; // 通常対局の錬成駒
    }

    readonly List<Seat> seats = new List<Seat>();
    int step;                                               // 通常対局は 1 人につき 2 つ（魔法スキル → 錬成駒）

    readonly Dictionary<SkillRank, List<SkillDefinition>> candidates = new Dictionary<SkillRank, List<SkillDefinition>>();
    readonly List<SkillCardView> cards = new List<SkillCardView>();
    readonly List<LoadoutPreset> presets = new List<LoadoutPreset>(); // presetButtons と同じ順
    BossDef def;                                            // 討伐任務のボス（通常対局は null）
    PadButtonNavigator pad;
    int openedFrame;
    bool leaving;
    bool? hintForPad;                                       // 操作の案内をパッド用にしているか（null = まだ出していない）
    SkillDefinition shownSkill;                             // 説明欄に出している魔法（おすすめ編成を出しているときは null）
    LoadoutPreset shownPreset;
    PieceType shownPiece;                                   // 錬成駒のページで説明欄に出している駒
    RulesSources detailSources;

    bool IsRaid => def != null;

    void Start()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        def = MatchSetup.IsBossRaid ? RaidPrep.Ensure() : null;
        RaidEditTarget edit = MatchSetup.RaidEdit;
        MatchSetup.RaidEdit = RaidEditTarget.None;

        pad = gameObject.AddComponent<PadButtonNavigator>();
        pad.UseFrame = true;
        pad.UseKeyboard = true;
        pad.FrameGapWidth = -3f;
        pad.FrameColorOf = b => b == tray.NextButton ? Color.white : RuntimeUi.ArcadeYellow;
        pad.FirstFocus = FirstFocus;
        pad.Blocked = () => leaving || Time.frameCount == openedFrame || SkillDetailPopup.IsOpen;
        pad.OnFocusChanged = _ => Refresh();

        foreach (SkillRank rank in SkillRanks.All) candidates[rank] = Candidates(rank);
        BuildCards();
        BuildPresets();
        forgePage.Setup(Listen, () => { Current.forge = forgePage.Picks; Refresh(); });
        Listen(tray.BackButton, Back);
        Listen(tray.NextButton, Next);
        Listen(detail.MoreButton, OpenPopup);
        bossNote.gameObject.SetActive(IsRaid);
        rulesetPicker.gameObject.SetActive(!IsRaid);

        if (IsRaid && edit != RaidEditTarget.Magic) OpenReview();
        else OpenSelect();
    }

    void Listen(Button b, Action action)
    {
        b.onClick.AddListener(() => { RuntimeUi.ClearUiSelection(); if (!leaving) action(); });
        pad.FollowPointer(b);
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

    // 人が選ぶ席を順に並べる（討伐任務はプレイヤーの分だけ）。はじめは前に選んだ魔法、なければおすすめ編成
    void BuildSeats()
    {
        seats.Clear();
        foreach (PlayerType p in new[] { PlayerType.Player1, PlayerType.Player2 })
        {
            if (MatchSetup.IsBossRaid && p != PlayerType.Player1) continue; // 討伐任務：後手の席はボス（魔法を持たない）
            if (MatchSetup.IsCpu(p)) continue;
            SkillDeck prev = p == PlayerType.Player1 ? DeckTransferManager.Player1SelectedDeck : DeckTransferManager.Player2SelectedDeck;
            bool hasPrev = prev != null && prev.skills != null && prev.skills.Exists(s => s != null);
            LoadoutPreset preset = IsRaid ? null : ExhibitionConfig.Current.DefaultPreset;
            seats.Add(new Seat
            {
                player = p,
                magic = NewPicks(hasPrev ? prev.skills : preset != null ? preset.skills : null),
                forge = RaidRules.ForgePicksOf(null, hasPrev && prev.hasForgePicks ? prev.forgePicks : new List<PieceType>(RaidRules.VersusDefaultForge)),
            });
        }
    }

    // 魔法の選び方。候補は画面に並ぶ順。必ず入れる魔法は RaidPrep.RequiredMagic、超常魔法は 1 つまで
    LoadoutPicks NewPicks(IEnumerable<SkillDefinition> picked)
    {
        List<string> ids = new List<string>(), prev = new List<string>();
        foreach (SkillRank rank in SkillRanks.All) ids.AddRange(candidates[rank].ConvertAll(s => s.Id));
        if (picked != null) foreach (SkillDefinition s in picked) if (s != null) prev.Add(s.Id);
        return new LoadoutPicks(SkillRanks.SlotCount, ids, prev, RaidPrep.RequiredMagic(def), candidates[SkillRank.Transcendent].ConvertAll(s => s.Id));
    }

    int StepsPerSeat => IsRaid ? 1 : 2;
    int StepCount => seats.Count * StepsPerSeat;
    Seat Current => step >= 0 && step < StepCount ? seats[step / StepsPerSeat] : null;
    bool OnForge => step % StepsPerSeat == 1; // 通常対局の錬成駒のページ
    bool IsLastStep => step >= StepCount - 1;

    // 席の選んだ魔法を、デッキの枠に前から並べる。空きは null
    SkillDefinition[] SlotsOf(Seat seat)
    {
        SkillDefinition[] slots = new SkillDefinition[SkillRanks.SlotCount];
        List<string> ids = seat.magic.Ordered();
        for (int i = 0; i < ids.Count && i < slots.Length; i++) slots[i] = cards.Find(c => c.Skill.Id == ids[i]).Skill;
        return slots;
    }

    // 進めない理由（進めるなら null）
    string Problem(Seat seat) => OnForge ? null : RaidPrep.MagicProblem(def, SlotsOf(seat));

    // ------------------------------------------------------------
    //  カード・おすすめ編成を並べる
    // ------------------------------------------------------------

    // ランクの欄のカードに候補の魔法を入れる（候補はどの席でも同じなので最初に 1 回だけ）
    void BuildCards()
    {
        for (int r = 0; r < SkillRanks.All.Length; r++)
        {
            List<SkillDefinition> list = candidates[SkillRanks.All[r]];
            RankSection section = rankSections[r];
            section.root.SetActive(list.Count > 0);
            List<SkillCardView> placed = new List<SkillCardView>(section.cardGrid.GetComponentsInChildren<SkillCardView>(true));
            while (placed.Count < list.Count) placed.Add(Instantiate(skillButtonPrefab, section.cardGrid.transform).GetComponent<SkillCardView>());
            for (int i = 0; i < placed.Count; i++)
            {
                SkillCardView card = placed[i];
                card.gameObject.SetActive(i < list.Count);
                if (i >= list.Count) continue;
                card.name = $"Card_{list[i].Id}";
                card.Bind(list[i]);
                Listen(card.Button, () => ToggleCard(card));
                cards.Add(card);
            }
        }
    }

    // 全部の欄が入りきるカードの高さにする（スクロールはしない）
    void FitCards()
    {
        int rows = 0;
        float used = 0f;
        VerticalLayoutGroup column = board.GetComponent<VerticalLayoutGroup>();
        for (int r = 0; r < rankSections.Length; r++)
        {
            int n = candidates[SkillRanks.All[r]].Count;
            if (n == 0) continue;
            GridLayoutGroup grid = rankSections[r].cardGrid;
            int lines = Mathf.CeilToInt(n / (float)grid.constraintCount);
            if (rows > 0) used += column.spacing;
            rows += lines;
            used += (lines - 1) * grid.spacing.y + rankSections[r].header.rectTransform.rect.height + rankSections[r].root.GetComponent<VerticalLayoutGroup>().spacing;
        }
        if (rows == 0) return;
        float height = Mathf.Min(MaxCardHeight, Mathf.Floor((board.rect.height - used) / rows));
        foreach (RankSection s in rankSections) s.cardGrid.cellSize = new Vector2(s.cardGrid.cellSize.x, height);
        LayoutRebuilder.ForceRebuildLayoutImmediate(board);
    }

    // 討伐任務は使える魔法・要る魔法がボスで違うので、おすすめは出撃準備の「おすすめに戻す」で選ぶ
    void BuildPresets()
    {
        presetRow.SetActive(!IsRaid);
        if (IsRaid) return;
        foreach (LoadoutPreset p in ExhibitionConfig.Current.Presets)
        {
            if (p.IsComplete(out string problem)) presets.Add(p);
            else Debug.LogWarning($"おすすめ編成「{p.Label}」は魔法が揃っていない（{problem}）ので、編成画面に出しません。");
        }
        if (presets.Count > presetButtons.Length) Debug.LogWarning("おすすめ編成のボタンが足りません（OrganizationScene の Presets に足してください）");
        for (int i = 0; i < presetButtons.Length; i++)
        {
            presetButtons[i].button.gameObject.SetActive(i < presets.Count);
            if (i >= presets.Count) continue;
            LoadoutPreset preset = presets[i];
            presetButtons[i].label.text = preset.Label;
            Listen(presetButtons[i].button, () => ApplyPreset(preset));
        }
    }

    // ------------------------------------------------------------
    //  画面を開く・閉じる
    // ------------------------------------------------------------

    void OpenSelect()
    {
        openedFrame = Time.frameCount; // 出撃準備で押したキーで、カードを選ばないように
        raidReview.Close();
        selectRoot.SetActive(true);
        pad.enabled = true;
        hintForPad = null;
        BuildSeats();
        Canvas.ForceUpdateCanvases();
        FitCards();
        ShowStep(0);
    }

    void OpenReview()
    {
        SkillDetailPopup.CloseCurrent();
        pad.enabled = false;
        selectRoot.SetActive(false);
        raidReview.Open(def, Edit, StartMatch);
    }

    // 出撃準備の「変更」・手順のタブ：target を直す画面へ
    void Edit(RaidEditTarget target)
    {
        if (leaving) return;
        if (target == RaidEditTarget.None) OpenReview();
        else if (target == RaidEditTarget.Magic) OpenSelect();
        else
        {
            leaving = true;
            MatchSetup.RaidEdit = target;
            SceneTransition.Load(SceneNames.Formation);
        }
    }

    // 手順のタブ：今の魔法を決めてから移る。足りないうちは移らない
    void GoTab(RaidEditTarget target)
    {
        if (Problem(Current) != null)
        {
            LoadoutArt.Shake(tray.NextButton);
            return;
        }
        RaidPrep.SetMagic(def, SlotsOf(Current));
        Edit(target);
    }

    void ShowStep(int index)
    {
        step = Mathf.Clamp(index, 0, Mathf.Max(0, StepCount - 1));
        SkillDetailPopup.CloseCurrent();
        shownSkill = null;
        shownPreset = null;
        magicPage.SetActive(!OnForge);
        forgePage.gameObject.SetActive(OnForge);
        if (OnForge)
        {
            forgePage.Open(null, Current.forge);
            shownPiece = RaidRules.ForgePickTypes[0];
        }
        hintForPad = null;
        if (IsRaid)
        {
            header.ShowBoss(def);
            header.ShowRaidEditSteps(def, RaidEditTarget.Magic, GoTab);
            tray.SetCurrent(RaidEditTarget.Magic);
            bossNote.text = BossNote();
        }
        else ShowVersusHeader();
        pad.Focus(null);
        pad.Focus(FirstFocus());
        Refresh();
    }

    void ShowVersusHeader()
    {
        PlayerType player = Current.player;
        string side = player == PlayerType.Player1 ? "先手" : "後手";
        CpuOpponentDef opponent = MatchSetup.CpuOpponent;
        string rival = opponent != null ? opponent.Label : $"CPU（{CpuLevels.Label(MatchSetup.CpuLevel)}）";
        header.ShowVersus(MatchSetup.IsVsCpu ? $"あなた（{side}）" : side, MatchSetup.IsVsCpu ? $"相手：{rival}" : "2人で対戦");
        tray.ShowVersus(OnForge ? RaidEditTarget.Forge : RaidEditTarget.Magic);

        LoadoutHeader.Step[] steps = new LoadoutHeader.Step[StepCount + 1];
        for (int i = 0; i < StepCount; i++)
        {
            int to = i;
            string label = StepLabel(i);
            steps[i] = i == step ? new LoadoutHeader.Step(label, LoadoutHeader.StepState.Current)
                : i < step ? new LoadoutHeader.Step(label, LoadoutHeader.StepState.Done, () => ShowStep(to))
                : new LoadoutHeader.Step(label, LoadoutHeader.StepState.Ahead);
        }
        steps[StepCount] = new LoadoutHeader.Step("対局", LoadoutHeader.StepState.Ahead);
        header.SetSteps(steps);
    }

    // 通常対局の手順の名前：「魔法スキル」「錬成駒」。2人で対戦は「先手の魔法」「後手の錬成」
    string StepLabel(int index)
    {
        bool forge = index % StepsPerSeat == 1;
        if (seats.Count == 1) return forge ? "錬成駒" : "魔法スキル";
        return (seats[index / StepsPerSeat].player == PlayerType.Player1 ? "先手の" : "後手の") + (forge ? "錬成" : "魔法");
    }

    // このボスで魔法を選ぶときに知っておくこと（見出しの右に 1 行）
    string BossNote()
    {
        if (def.IsSkyFort) return "第 1 階層の空を渡るのに、<color=#FFD400>「翼」か「ワープ」</color>が要る";
        if (def.IsMoon) return "超常魔法は、各階層の回復アイテムで、もう一度使える";
        if (def.IsFortress) return "<color=#FFD400>「剣」と「ワープ」</color>は、第 4 階層を抜けるのに要る";
        if (def.IsShogiBoss) return MatchSetup.Formation.forgePicks.Count > 0 ? "駒は王将 1 枚だけ。魔法と錬成で戦う" : "駒は王将 1 枚だけ。魔法だけで戦う";
        if (def.HasSky) return $"空の上の{def.Name}に近づくには、<color=#FFD400>「翼」</color>が要る";
        return "盾・剣などは、王将だけにかかる";
    }

    // はじめのカーソル：枠が埋まっていれば「決定」（通常対局のおすすめ編成）、そうでなければ最初のカード。討伐任務は直しに来ているのでカード
    Button FirstFocus()
    {
        if (!IsRaid && Current != null && (OnForge ? Current.forge.Count >= RaidRules.ForgePickMax : Current.magic.IsFull)) return tray.NextButton;
        if (OnForge) return forgePage.FirstButton;
        return cards.Count > 0 ? cards[0].Button : tray.BackButton;
    }

    // ------------------------------------------------------------
    //  操作
    // ------------------------------------------------------------

    void ToggleCard(SkillCardView card)
    {
        LoadoutToggle result = Current.magic.Toggle(card.Skill.Id);
        if (result == LoadoutToggle.Full || result == LoadoutToggle.Locked) LoadoutArt.Shake(card);
        Refresh();
    }

    // 「決定」：出撃準備へ／錬成駒・次の人の編成へ／対局開始
    void Next()
    {
        if (Problem(Current) != null) return;
        if (IsRaid) GoTab(RaidEditTarget.None);
        else if (!IsLastStep) ShowStep(step + 1);
        else StartMatch();
    }

    // 「戻る」：討伐任務は変えずに出撃準備へ。通常対局は前の人の編成・前の画面へ
    void Back()
    {
        if (IsRaid) Edit(RaidEditTarget.None);
        else if (step > 0) ShowStep(step - 1);
        else
        {
            leaving = true;
            SceneTransition.Load(MatchSetup.IsVsCpu ? SceneNames.CpuSetup : SceneNames.ModeSelect);
        }
    }

    // 対局を始める。討伐任務の編成・魔法は RaidPrep がもう入れてある
    void StartMatch()
    {
        if (leaving) return;
        if (!IsRaid) SaveDecks();
        leaving = true;
        sceneManager.StartMatch();
    }

    // 通常対局：選んだ魔法を DeckTransferManager に入れる。CPU の分は、対戦相手の定義の編成か、なければランダム（ExhibitionSetup.CpuSlots）
    void SaveDecks()
    {
        SkillDeck DeckFor(PlayerType p)
        {
            Seat seat = seats.Find(s => s.player == p);
            if (seat != null) return ExhibitionSetup.DeckOf(SlotsOf(seat), seat.forge);
            SkillDefinition[] picked = ExhibitionSetup.CpuSlots(database != null ? database.allSkills : null);
            List<PieceType> forge = CpuLoadout.ChooseForge(GameRng.NewSeed());
            Debug.Log($"CPU（{(p == PlayerType.Player1 ? "先手" : "後手")}）の編成：{CpuLoadout.Describe(picked)}／錬成駒 {string.Join("・", forge.ConvertAll(PieceNames.Full))}");
            return ExhibitionSetup.DeckOf(picked, forge);
        }
        DeckTransferManager.Player1SelectedDeck = DeckFor(PlayerType.Player1);
        DeckTransferManager.Player2SelectedDeck = DeckFor(PlayerType.Player2);
    }

    // 今の席の魔法を、おすすめ編成のとおりに選び直す。カーソルは「決定」へ（そのまま押して進める）
    void ApplyPreset(LoadoutPreset preset)
    {
        Current.magic = NewPicks(preset.skills);
        shownPreset = preset;
        shownSkill = null;
        Refresh();
        if (Problem(Current) == null) pad.Focus(tray.NextButton);
    }

    // 今の席の選択と同じおすすめ編成（なければ null）
    LoadoutPreset MatchingPreset()
    {
        List<string> have = Current.magic.Ordered();
        return presets.Find(p => p.skills.Count == have.Count && p.skills.TrueForAll(s => s != null && have.Contains(s.Id)));
    }

    // 「くわしい説明」：補足のある魔法だけ（説明の全文は、右の説明欄にもう出ている）
    void OpenPopup()
    {
        SkillCardView card = cards.Find(c => c.Skill == shownSkill);
        if (card != null && HasMore(shownSkill)) SkillDetailPopup.Open(shownSkill, (RectTransform)card.transform, DetailSources());
    }

    bool HasMore(SkillDefinition skill) => RulesBook.MagicDetailLines(skill, DetailSources()).Count > 0;

    RulesSources DetailSources()
    {
        if (detailSources != null) return detailSources;
        detailSources = new RulesSources();
        if (database != null) detailSources.Magics = database.Selectable;
        ForgeRecipeBook book = ForgeRecipeBook.LoadDefault();
        if (book != null) detailSources.ForgeRecipes = book.recipes;
        return detailSources;
    }

    void Update()
    {
        if (leaving || !selectRoot.activeSelf || Time.frameCount == openedFrame) return;
        RefreshKeyHint();
        if (RulesOverlayView.IsBlockingInput) return;
        Keyboard k = Keyboard.current;
        bool esc = (k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack;
        bool info = (k != null && k.iKey.wasPressedThisFrame) || PadInput.Pressed(PadInput.Button.Y);

        // 「くわしい説明」を開いている間は、閉じるだけ
        if (SkillDetailPopup.IsOpen)
        {
            bool enter = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame)) || PadInput.MenuOk;
            if (esc || info || enter)
            {
                openedFrame = Time.frameCount; // 閉じた A で、カードを選ばないように
                SkillDetailPopup.CloseCurrent();
            }
            return;
        }
        if (info && !OnForge) OpenPopup();
        else if (esc) Back();
        else if (IsRaid && PadInput.Pressed(PadInput.Button.LB)) header.PressNeighbor(-1);
        else if (IsRaid && PadInput.Pressed(PadInput.Button.RB)) header.PressNeighbor(1);
        else if (presets.Count > 0 && !OnForge)
        {
            for (int i = 0; i < presets.Count && i < 9; i++)
            {
                if (k == null || (!k[Key.Digit1 + i].wasPressedThisFrame && !k[Key.Numpad1 + i].wasPressedThisFrame)) continue;
                ApplyPreset(presets[i]);
                return;
            }
            if (PadInput.Pressed(PadInput.Button.X)) ApplyPreset(presets[(presets.IndexOf(MatchingPreset()) + 1) % presets.Count]);
        }
    }

    void OnDisable()
    {
        SkillDetailPopup.CloseCurrent();
    }

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    void Refresh()
    {
        Seat seat = Current;
        if (seat == null || !selectRoot.activeSelf) return;
        tray.SetBack(IsRaid ? "◀ やめて戻る" : step > 0 ? $"◀ {StepLabel(step - 1)}" : MatchSetup.IsVsCpu ? "◀ CPU の設定" : "◀ 対戦モード");
        tray.SetNext(IsRaid ? "決定 ▶" : IsLastStep ? "対局開始 ▶" : $"{StepLabel(step + 1)}へ ▶", Problem(seat));
        if (OnForge)
        {
            shownPiece = forgePage.TypeOf(pad.Focused) ?? shownPiece;
            forgePage.ShowDetail(detail, shownPiece, false);
            tray.SetForge(null, seat.forge);
            return;
        }
        magicTitle.text = $"魔法スキル　<size=80%><color={(seat.magic.IsFull ? "#69F0AE>✓ " : "#FFD400>")}{seat.magic.Count} / {seat.magic.Max}</color></size>";
        for (int r = 0; r < SkillRanks.All.Length; r++)
        {
            SkillRank rank = SkillRanks.All[r];
            string color = ColorUtility.ToHtmlStringRGB(SkillRanks.ColorOf(rank));
            rankSections[r].header.text = $"<color=#{color}>{SkillRanks.Label(rank)}</color>"
                + (SkillRanks.Max(rank) < SkillRanks.SlotCount ? $"　<size=80%><color=#B9B9C4>{SkillRanks.Max(rank)} つまで（1 対局に 1 回だけ使える）</color></size>" : "");
        }
        foreach (SkillCardView card in cards) card.SetState(seat.magic.IsPicked(card.Skill.Id), seat.magic.IsRequired(card.Skill.Id) ? "必須" : null);

        // 説明欄：カーソルのある魔法・おすすめ編成 → 前のまま → 最初の魔法
        SkillCardView focusedCard = cards.Find(c => c.Button == pad.Focused);
        int focusedPreset = Array.FindIndex(presetButtons, b => b.button == pad.Focused);
        if (focusedCard != null) { shownSkill = focusedCard.Skill; shownPreset = null; }
        else if (focusedPreset >= 0 && focusedPreset < presets.Count) { shownPreset = presets[focusedPreset]; shownSkill = null; }
        else if (shownSkill == null && shownPreset == null)
        {
            shownPreset = IsRaid ? null : MatchingPreset();
            if (shownPreset == null && cards.Count > 0) shownSkill = cards[0].Skill;
        }
        ShowDetail();

        LoadoutPreset matching = presets.Count > 0 ? MatchingPreset() : null;
        for (int i = 0; i < presets.Count && i < presetButtons.Length; i++)
            presetButtons[i].image.color = presets[i] == matching ? LoadoutArt.Picked : LoadoutArt.Tile;

        if (IsRaid)
        {
            tray.SetPlacement(def, MatchSetup.Formation.pieces);
            tray.SetForge(def, MatchSetup.Formation.forgePicks);
        }
        tray.SetMagic(SlotsOf(seat));
    }

    void ShowDetail()
    {
        if (shownSkill != null)
        {
            bool shogi = IsRaid ? def.IsShogiBoss : !MatchSetup.Ruleset.Realtime;
            detail.ShowMagic(shownSkill, shogi, !IsRaid, HasMore(shownSkill));
            return;
        }
        if (shownPreset == null) return;
        List<string> lines = new List<string>();
        foreach (SkillDefinition s in shownPreset.ToSlots())
            if (s != null) lines.Add($"<color=#{ColorUtility.ToHtmlStringRGB(SkillRanks.ColorOf(s.rank))}>{s.skillName}</color>　<color=#B9B9C4>{RulesBook.RaidMagicText(s, !MatchSetup.Ruleset.Realtime, true) ?? s.description}</color>");
        detail.ShowText(shownPreset.Label, new[] { "おすすめ編成" }, shownPreset.tagline, string.Join("\n", lines));
    }

    // 操作の案内：最後に触ったのがパッドならパッドのボタンで出す
    void RefreshKeyHint()
    {
        bool forPad = PadInput.ShowPadLabels;
        if (hintForPad == forPad) return;
        hintForPad = forPad;
        List<(string, string)> items = new List<(string, string)>
        {
            (forPad ? "十字キー" : "矢印キー", "選ぶ"), (forPad ? "A" : "Enter", "選ぶ／外す"),
        };
        if (!OnForge) items.Add((forPad ? "Y" : "I", "くわしい説明"));
        if (presets.Count > 0 && !OnForge) items.Add((forPad ? "X" : $"1〜{presets.Count}", "おすすめ編成"));
        if (forPad) items.Add(("LB・RB", IsRaid ? "ほかの編成" : "戦闘型"));
        items.Add((forPad ? "B" : "Esc", "戻る"));
        keyHint.text = LoadoutArt.Hint(items.ToArray());
    }
}

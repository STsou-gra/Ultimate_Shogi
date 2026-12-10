using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

// 討伐任務の編成の画面（Prototype の src/scenes/FormationScene.js）：
//  ① 駒の編成と配置 … チームコスト制。自陣（手前 3 段）に駒を並べる。コストは RaidRules.TeamCost（歩 1・香 3・桂 3・銀 4・金 4・角 6・飛 6・王 0。
//                        オリジナル駒は 火薬 3・狙撃手 8・鳥 2）、上限はボスの CostLimit（赤鬼王は 50）。王将は必ず 1 枚。
//                        「おまかせ配置」（本将棋の初期配置から、上限に入るものだけ）・「クリア」。コストが上限を超えても置ける（赤字と理由を出し、先へ進めなくする）
//  ② 錬成駒           … 対局中に錬成できる駒を、初期配置に置いていない駒の種類からボスの ForgeSlots 種まで選ぶ
//                        （火薬・狙撃手・鳥・巨人と、通常の駒。初期配置に置いた駒の種類は選ばなくても錬成できる）
// 決めると MatchSetup.SetBossRaid でボスと編成を入れ（前回の編成としてボスごとに覚える）、魔法スキルの編成の画面（OrganizationScene）へ進む。
// 検査は RaidRules.Validate（対局・棋譜・テストと同じ）。Formation シーンに置く。ボス選択の画面（BossSelectView）でボスを選ぶと、このシーンへ移る
// （ボスは MatchSetup.LastBossId）。盤のマス・駒のボタン・錬成駒のカードなどの部品はシーンのヒエラルキーに置いてあり、このクラスは参照して動かすだけ。
//
// ① の操作：駒のボタンを押して選ぶ（もう一度押すと選択をやめる）→ 自陣のマスを押して置く（選んだままなので、続けて置ける。王将は 1 枚だけなので、
//   置くと前の王将は外れる）。駒のあるマスを押すと、同じ駒を選んでいれば外し、違う駒を選んでいれば置き換える。何も選んでいないときは外す。
//   キーボード：Enter で次へ・Esc で戻る
public class FormationView : MonoBehaviour
{
    static readonly Color CellOwn = new Color(0.16f, 0.26f, 0.42f, 1f);
    static readonly Color CellOther = new Color(0.12f, 0.12f, 0.15f, 1f);
    static readonly Color CellBoss = new Color(0.45f, 0.1f, 0.12f, 1f);
    static readonly Color PieceColor = new Color(0.96f, 0.87f, 0.62f, 1f);
    static readonly Color ButtonOff = RuntimeUi.GrayButton;
    static readonly Color ButtonOn = RuntimeUi.Hex(0x8e24aa);

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI stepText;
    [SerializeField] private TextMeshProUGUI guideText;
    [SerializeField] private TextMeshProUGUI opText;
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private TextMeshProUGUI errorText;
    [SerializeField] private FormationCell[] cells;              // 盤の 81 マス
    [SerializeField] private TextMeshProUGUI bossLabel;          // ボスの位置（ボスの大きさ・位置に合わせて動かす）

    [Header("① 駒の編成と配置")]
    [SerializeField] private GameObject placePage;
    [SerializeField] private FormationPieceButton[] paletteButtons;
    [SerializeField] private Button autoButton;
    [SerializeField] private Button clearButton;

    [Header("② 錬成駒")]
    [SerializeField] private GameObject forgePage;
    [SerializeField] private FormationPieceButton[] forgeCards;
    [SerializeField] private TextMeshProUGUI forgeSummary;

    [Header("下のボタン")]
    [SerializeField] private Button backButton;
    [SerializeField] private TextMeshProUGUI backLabel;
    [SerializeField] private Button nextButton;
    [SerializeField] private TextMeshProUGUI nextLabel;

    BossDef def;
    List<RaidPlacement> formation = new List<RaidPlacement>();
    List<PieceType> picks = new List<PieceType>();
    PieceType? selected;
    int page = 1;
    string notice = "";
    int openedFrame;
    bool leaving;
    readonly Dictionary<int, FormationCell> cellAt = new Dictionary<int, FormationCell>();

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        // ボス選択で選んだボス（なければ最初の遊べるボス）
        def = BossDefs.ById(MatchSetup.LastBossId);
        if (def == null || !def.Implemented)
        {
            def = null;
            foreach (BossDef b in BossDefs.All) if (b != null && b.Implemented) { def = b; break; }
        }
        if (def == null)
        {
            Debug.LogError("遊べるボスがないので、ボス選択の画面へ戻ります");
            SceneManager.LoadScene(SceneNames.BossSelect);
            enabled = false;
            return;
        }

        // 前回のそのボスの編成があれば、それを並べた状態で開く。なければおまかせ配置
        RaidFormation prev = MatchSetup.LastFormation(def.Id);
        if (prev != null)
        {
            formation = prev.pieces;
            picks = RaidRules.PrunedForgePicks(formation, prev.forgePicks);
        }
        else formation = RaidRules.AutoFormation(def);

        foreach (FormationCell cell in cells)
        {
            cellAt[GameHelper.CalcPanelNum(cell.X, cell.Y)] = cell;
            if (cell.Button == null) continue;
            int cx = cell.X, cy = cell.Y;
            cell.Button.onClick.AddListener(() => ClickCell(cx, cy));
        }
        foreach (FormationPieceButton b in paletteButtons)
        {
            PieceType type = b.Type;
            b.Button.onClick.AddListener(() => SelectPiece(type));
            b.Label.text = $"<size=170%>{PieceNames.Short(type)}</size>\n<size=80%>コスト {RaidRules.TeamCost(type)}</size>";
        }
        foreach (FormationPieceButton b in forgeCards)
        {
            PieceType type = b.Type;
            b.Button.onClick.AddListener(() => ToggleForge(type));
        }
        autoButton.onClick.AddListener(AutoPlace);
        clearButton.onClick.AddListener(Clear);
        backButton.onClick.AddListener(Back);
        nextButton.onClick.AddListener(Next);
        PlaceBossLabel();
        Refresh();
    }

    // ボスの位置の文を、ボスのいるマスの上に重ねる
    void PlaceBossLabel()
    {
        if (bossLabel == null) return;
        bossLabel.text = $"{def.Name}\n<size=60%>HP {def.Hp}</size>";
        if (!cellAt.TryGetValue(GameHelper.CalcPanelNum(def.StartX, def.StartY), out FormationCell a)) return;
        if (!cellAt.TryGetValue(GameHelper.CalcPanelNum(def.StartX + def.H - 1, def.StartY + def.W - 1), out FormationCell c)) return;
        // マスの間隔（隣のマスとの距離）
        float pitch = a.Rect.sizeDelta.x;
        if (cellAt.TryGetValue(GameHelper.CalcPanelNum(def.StartX, def.StartY + 1), out FormationCell next))
        {
            pitch = Mathf.Abs(next.Rect.anchoredPosition.x - a.Rect.anchoredPosition.x);
        }
        RectTransform rt = bossLabel.rectTransform;
        rt.anchoredPosition = (a.Rect.anchoredPosition + c.Rect.anchoredPosition) * 0.5f;
        rt.sizeDelta = new Vector2(def.W * pitch, def.H * pitch);
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (k == null || def == null || leaving || Time.frameCount == openedFrame) return;
        if (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) Next();
        if (k.escapeKey.wasPressedThisFrame) Back();
    }

    RaidFormation CurrentSetup => new RaidFormation { pieces = formation, forgePicks = picks };

    // ① の検査（錬成駒の分を除く）
    List<string> PlacementErrors(out int cost)
    {
        return RaidRules.Validate(new RaidFormation { pieces = formation }, def, out cost);
    }

    // ------------------------------------------------------------
    //  操作
    // ------------------------------------------------------------

    RaidPlacement At(int x, int y) => formation.Find(f => f.x == x && f.y == y);

    void SelectPiece(PieceType type)
    {
        selected = selected.HasValue && selected.Value == type ? (PieceType?)null : type;
        notice = "";
        Refresh();
    }

    void ClickCell(int x, int y)
    {
        if (page != 1) return;
        notice = "";
        RaidPlacement here = At(x, y);
        if (!selected.HasValue)
        {
            if (here != null) formation.Remove(here);
            else notice = "先に、右の駒のボタンを押して置く駒を選んでください。";
        }
        else if (here != null && here.type == selected.Value)
        {
            formation.Remove(here);
        }
        else
        {
            PieceType type = selected.Value;
            if (here != null) formation.Remove(here);
            if (type == RaidRules.KingType)
            {
                // 王将は 1 枚だけ：前の王将を外して、ここへ置く
                formation.RemoveAll(f => f.type == RaidRules.KingType);
                selected = null;
            }
            formation.Add(new RaidPlacement(type, x, y));
        }
        picks = RaidRules.PrunedForgePicks(formation, picks);
        Refresh();
    }

    void AutoPlace()
    {
        formation = RaidRules.AutoFormation(def);
        picks = RaidRules.PrunedForgePicks(formation, picks);
        selected = null;
        notice = "おまかせ配置にしました（本将棋の初期配置から、コストの上限に入る駒）。";
        Refresh();
    }

    void Clear()
    {
        formation = new List<RaidPlacement>();
        selected = null;
        notice = "すべての駒を外しました。";
        Refresh();
    }

    void ToggleForge(PieceType type)
    {
        if (page != 2) return;
        notice = "";
        if (RaidRules.AutoForgeTypes(formation).Contains(type))
        {
            notice = $"{PieceNames.Full(type)}は初期配置にあるので、選ばなくても錬成できます。";
        }
        else if (picks.Contains(type)) picks.Remove(type);
        else if (picks.Count >= def.ForgeSlots)
        {
            notice = $"錬成駒は {def.ForgeSlots} 種までです。入れ替えるときは、選んでいる駒を先に外してください。";
        }
        else picks.Add(type);
        Refresh();
    }

    void Next()
    {
        if (leaving) return;
        RuntimeUi.ClearUiSelection();
        if (page == 1)
        {
            if (PlacementErrors(out _).Count > 0)
            {
                notice = "編成に問題があります（下の × を直してください）。";
                Refresh();
                return;
            }
            page = 2;
            selected = null;
            notice = "";
            Refresh();
            return;
        }
        RaidFormation setup = CurrentSetup;
        List<string> errors = RaidRules.Validate(setup, def, out _);
        if (errors.Count > 0)
        {
            notice = errors[0];
            Refresh();
            return;
        }
        MatchSetup.SetBossRaid(def.Id, setup);
        leaving = true;
        SceneManager.LoadScene(SceneNames.Organization);
    }

    void Back()
    {
        if (leaving) return;
        RuntimeUi.ClearUiSelection();
        if (page == 2)
        {
            page = 1;
            notice = "";
            Refresh();
            return;
        }
        // 途中の編成も覚えておく（正しい編成のときだけ。ボス選択から戻ってきたときに続きから）
        if (RaidRules.IsValid(CurrentSetup, def)) MatchSetup.RememberFormation(def.Id, CurrentSetup);
        leaving = true;
        SceneManager.LoadScene(SceneNames.BossSelect);
    }

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    void Refresh()
    {
        titleText.text = page == 1 ? $"討伐任務：{def.Name}　駒の編成と配置" : $"討伐任務：{def.Name}　錬成駒";
        stepText.text = page == 1 ? "STEP 2 / 3" : "STEP 2 / 3（錬成駒）";
        guideText.text = page == 1
            ? $"自陣（手前 3 段）に駒を並べます。チームコストの合計が {def.CostLimit} 以下になるように。王将は必ず 1 枚。王将はボスの攻撃に {def.KingMaxHits - 1} 回まで耐えます。"
            : $"対局中に錬成（エナジーを払って持ち駒を作る）できる駒を、{def.ForgeSlots} 種まで選びます。初期配置に置いた駒の種類は、選ばなくても錬成できます。";
        placePage.SetActive(page == 1);
        forgePage.SetActive(page == 2);

        // 盤
        foreach (FormationCell cell in cells)
        {
            int x = cell.X, y = cell.Y;
            bool own = BoardZones.IsOwnZone(PlayerType.Player1, x);
            bool boss = x >= def.StartX && x < def.StartX + def.H && y >= def.StartY && y < def.StartY + def.W;
            RaidPlacement f = own ? At(x, y) : null;
            cell.Image.color = boss ? CellBoss : own ? (f != null ? Color.Lerp(CellOwn, Color.white, 0.12f) : CellOwn) : CellOther;
            cell.Label.text = f != null ? PieceNames.Short(f.type) : "";
            cell.Label.color = f != null && f.type == RaidRules.KingType ? RuntimeUi.Hex(0xffd54a) : PieceColor;
        }

        // 駒のボタン
        foreach (FormationPieceButton b in paletteButtons)
        {
            b.Image.color = selected.HasValue && selected.Value == b.Type ? ButtonOn : ButtonOff;
        }

        int cost;
        List<string> errors = PlacementErrors(out cost);
        bool over = cost > def.CostLimit;
        costText.text = $"チームコスト <color={(over ? "#FF5252" : "#FFFFFF")}>{cost}</color> / {def.CostLimit}　　駒 {formation.Count} 枚";
        StringBuilder sb = new StringBuilder();
        foreach (string e in errors) sb.Append("× ").Append(e).Append('\n');
        errorText.text = sb.ToString().TrimEnd();

        if (page == 1)
        {
            opText.text = !string.IsNullOrEmpty(notice) ? notice
                : selected.HasValue
                    ? $"選択中：{PieceNames.Full(selected.Value)}（コスト {RaidRules.TeamCost(selected.Value)}）▶ 自陣のマスを押して置く（続けて置ける。同じ駒のマスを押すと外す）"
                    : "駒のボタンを押して選び、自陣（青いマス）を押して置く。何も選ばずに駒のあるマスを押すと外す。";
        }
        else
        {
            HashSet<PieceType> auto = RaidRules.AutoForgeTypes(formation);
            foreach (FormationPieceButton card in forgeCards)
            {
                RaidForgeOption? recipe = RaidRules.ForgeRecipeOf(card.Type);
                if (!recipe.HasValue) continue;
                RaidForgeOption o = recipe.Value;
                bool isAuto = auto.Contains(card.Type);
                bool on = picks.Contains(card.Type);
                card.Image.color = isAuto ? new Color(0.14f, 0.2f, 0.16f, 1f) : on ? ButtonOn : ButtonOff;
                card.Outline.effectColor = on ? RuntimeUi.Hex(0xffd54a) : new Color(0f, 0f, 0f, 0.5f);
                card.Outline.effectDistance = on ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
                string status = isAuto ? "<color=#A5D6A7>初期配置にある：自動で錬成可</color>" : on ? "<color=#FFD54A>★ 選択中</color>" : "押して選ぶ";
                card.Label.text = $"<size=130%>{PieceNames.Full(card.Type)}</size>\n錬成 {o.Cost} エナジー\n<size=80%>{status}</size>";
            }
            List<string> names = new List<string>();
            foreach (RaidForgeOption o in RaidRules.ForgeRecipes(CurrentSetup)) names.Add($"{PieceNames.Short(o.Type)}({o.Cost})");
            forgeSummary.text = $"錬成枠 {picks.Count} / {def.ForgeSlots}\n対局中に錬成できる駒：{(names.Count > 0 ? string.Join("・", names) : "なし")}";
            opText.text = !string.IsNullOrEmpty(notice) ? notice
                : picks.Count < def.ForgeSlots ? $"あと {def.ForgeSlots - picks.Count} 種選べます（選ばなくても進めます）。"
                : "錬成駒を選び終えました。「魔法スキルへ」で進みます。";
        }

        backLabel.text = page == 1 ? "◀ ボス選択へ" : "◀ 配置に戻る";
        nextLabel.text = page == 1 ? "錬成駒へ ▶" : "魔法スキルへ ▶";
        nextButton.interactable = errors.Count == 0;
        RuntimeUi.ClearUiSelection();
    }
}

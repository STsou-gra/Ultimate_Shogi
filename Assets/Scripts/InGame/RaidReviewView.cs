using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 討伐任務の出撃準備の画面。ボスを選ぶと、まずこの画面が出る（OrganizationScene。DeckSelectController が開く）。
//  ・編成（初期配置・錬成駒・魔法スキル）はおすすめ（変えたことのあるボスは前回の編成）がすべて入っているので、そのまま「出撃」できる（RaidPrep）
//  ・3 つのパネルに今の編成を絵で見せ、変えたい所だけ「変更」で直す画面を開く。直して「決定」を押すと、ここへ戻る。
//    ボスで決まっていて選べないもの（棋士戦の駒、要塞・飛竜の初期配置）は「変更」を押せない
//  ・「おすすめに戻す」で、おすすめの編成に戻す（おすすめのままなら押せない）
//  ・カーソルは PadButtonNavigator（十字キー・矢印キー・マウス）。はじめは「出撃」。B（Esc）でボス選択へ
// 部品は OrganizationScene の RaidReview（RaidReviewCanvas）に置いてある。RaidReviewCanvas はシーンでは非表示にしてある（編成画面の部品と重ならないように）
public class RaidReviewView : MonoBehaviour
{
    // 駒 1 枚・魔法 1 つ分の欄
    [Serializable]
    private class Item
    {
        public GameObject root;
        public Image icon;
        public TextMeshProUGUI glyph;      // 魔法だけ
        public TextMeshProUGUI nameText;
        public TextMeshProUGUI costText;
        public Outline line;               // 枠（ランクの色）
    }

    // 「変更」のボタン
    [Serializable]
    private class EditButton
    {
        public RaidEditTarget target;
        public Button button;
        public Outline line;
        public TextMeshProUGUI label;
    }

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private GameObject canvasRoot;          // RaidReviewCanvas（開いている間だけ出す）
    [SerializeField] private LoadoutHeader header;
    [SerializeField] private TextMeshProUGUI titleText;      // 「おすすめ編成で、このまま出撃できます」
    [SerializeField] private TextMeshProUGUI keyHint;

    [Header("初期配置")]
    [SerializeField] private FormationCell[] cells;           // 自陣 3 段 × 9 筋
    [SerializeField] private TextMeshProUGUI placementCount;
    [SerializeField] private GameObject costRoot;            // コストの数字とバー（初期配置を選べるボスだけ）
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private RectTransform costFill;
    [SerializeField] private TextMeshProUGUI placementNote;

    [Header("錬成駒")]
    [SerializeField] private TextMeshProUGUI forgeCount;
    [SerializeField] private GridLayoutGroup pickGrid;
    [SerializeField] private Item[] pickItems;               // 選んだ錬成駒
    [SerializeField] private TextMeshProUGUI forgeEmpty;     // 錬成駒がないとき

    [Header("魔法スキル")]
    [SerializeField] private TextMeshProUGUI magicCount;
    [SerializeField] private Item[] magicItems;              // SkillRanks.SlotCount（空き枠は「空き」）

    [Header("ボタン")]
    [SerializeField] private EditButton[] editButtons;       // 「○○を変更」
    [SerializeField] private Button backButton;              // 「◀ ボス選択」
    [SerializeField] private Button resetButton;             // 「おすすめに戻す」
    [SerializeField] private Button startButton;             // 「出撃 ▶」

    static readonly Vector2 PickSize = new Vector2(263f, 190f), SmallPickSize = new Vector2(263f, 108f); // 3 種以上なら低く（4 段）

    BossDef def;
    Action<RaidEditTarget> onEdit;
    Action onStart;
    PadButtonNavigator pad;
    int openedFrame;
    bool? hintForPad;
    bool leaving;

    bool IsOpen => canvasRoot.activeSelf;

    void Awake()
    {
        pad = gameObject.AddComponent<PadButtonNavigator>();
        pad.enabled = false;
        pad.UseFrame = true;
        pad.UseKeyboard = true;
        pad.FrameGapWidth = 0f;
        pad.FrameColorOf = b => b == startButton ? Color.white : RuntimeUi.ArcadeYellow;
        pad.FirstFocus = () => startButton;
        pad.Blocked = () => leaving || Time.frameCount == openedFrame;
        foreach (EditButton e in editButtons)
        {
            RaidEditTarget target = e.target;
            Listen(e.button, () => onEdit(target));
        }
        Listen(backButton, Back);
        Listen(resetButton, () =>
        {
            RaidPrep.Reset(def);
            Fill();
            pad.Focus(startButton);
        });
        Listen(startButton, () =>
        {
            leaving = true;
            onStart();
        });
        canvasRoot.SetActive(false);
    }

    void Listen(Button b, Action action)
    {
        b.onClick.AddListener(() => { RuntimeUi.ClearUiSelection(); if (IsOpen && !leaving) action(); });
        pad.FollowPointer(b);
    }

    // 出撃準備を出す。中身は MatchSetup.Formation と RaidPrep.CurrentMagic。edit：「変更」、start：「出撃」
    public void Open(BossDef def, Action<RaidEditTarget> edit, Action start)
    {
        this.def = def;
        onEdit = edit;
        onStart = start;
        openedFrame = Time.frameCount;
        hintForPad = null;
        canvasRoot.SetActive(true);
        header.ShowBoss(def);
        header.SetSteps(new LoadoutHeader.Step("ボス", LoadoutHeader.StepState.Done, Back), new LoadoutHeader.Step("出撃準備", LoadoutHeader.StepState.Current));
        Fill();
        pad.enabled = true;
        pad.Focus(startButton);
    }

    public void Close()
    {
        pad.enabled = false;
        canvasRoot.SetActive(false);
    }

    void Back()
    {
        leaving = true;
        SceneTransition.Load(SceneNames.BossSelect);
    }

    void Update()
    {
        if (!IsOpen || leaving) return;
        bool forPad = PadInput.ShowPadLabels;
        if (hintForPad != forPad)
        {
            hintForPad = forPad;
            keyHint.text = forPad ? LoadoutArt.Hint(("十字キー", "選ぶ"), ("A", "決定"), ("B", "ボス選択に戻る"))
                : LoadoutArt.Hint(("矢印キー", "選ぶ"), ("Enter", "決定"), ("Esc", "ボス選択に戻る"));
        }
        if (Time.frameCount == openedFrame || RulesOverlayView.IsBlockingInput) return;
        Keyboard k = Keyboard.current;
        if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack) Back();
    }

    // ------------------------------------------------------------
    //  中身
    // ------------------------------------------------------------

    void Fill()
    {
        RaidFormation setup = MatchSetup.Formation;
        SkillDefinition[] magic = RaidPrep.CurrentMagic;
        bool recommended = RaidPrep.IsRecommended(def, setup, magic);
        titleText.text = recommended ? "おすすめ編成で、このまま出撃できます" : "この編成で出撃できます";
        LoadoutArt.SetUsable(resetButton, !recommended);

        List<RaidEditTarget> targets = RaidPrep.EditTargets(def);
        foreach (EditButton e in editButtons)
        {
            bool can = targets.Contains(e.target);
            LoadoutArt.SetUsable(e.button, can);
            e.label.text = can ? $"{RaidPrep.Label(e.target)}を変更" : "このボスでは変えられない";
            LoadoutArt.SetLine(e.line, can ? Color.white : LoadoutArt.OffLine, 3f);
        }
        FillPlacement(setup, targets.Contains(RaidEditTarget.Placement));
        FillForge(setup);
        for (int i = 0; i < magicItems.Length; i++)
        {
            Item item = magicItems[i];
            SkillDefinition s = i < magic.Length ? magic[i] : null;
            item.nameText.text = s != null ? s.skillName : "空き";
            item.nameText.color = s != null ? Color.white : LoadoutArt.Quiet;
            item.costText.text = s != null ? LoadoutArt.Cost(s.cost, LoadoutArt.Energy) : "";
            item.icon.gameObject.SetActive(s != null);
            item.glyph.gameObject.SetActive(s != null);
            LoadoutArt.SetLine(item.line, s != null ? SkillRanks.ColorOf(s.rank) : LoadoutArt.OffLine, 2f);
            if (s != null) LoadoutArt.SetMagic(item.icon, item.glyph, s);
        }
        int count = Array.FindAll(magic, s => s != null).Length;
        magicCount.text = $"{count} / {SkillRanks.SlotCount}";
        magicCount.color = count >= SkillRanks.SlotCount ? LoadoutArt.Good : RuntimeUi.ArcadeYellow;
    }

    void FillPlacement(RaidFormation setup, bool choosable)
    {
        foreach (FormationCell cell in cells)
        {
            RaidPlacement p = setup.pieces.Find(q => q.x == cell.X && q.y == cell.Y);
            cell.Show(p != null ? p.type : (PieceType?)null);
        }
        placementCount.text = $"{setup.pieces.Count} 枚";
        costRoot.SetActive(choosable);
        if (choosable)
        {
            int cost = RaidRules.FormationCost(setup.pieces);
            costText.text = $"{cost}<size=56%><color=#B9B9C4> / {def.CostLimit}</color></size>";
            costFill.anchorMax = new Vector2(Mathf.Clamp01(cost / (float)Mathf.Max(1, def.CostLimit)), 1f);
        }
        placementNote.text = choosable ? (RaidPrep.IsAutoPlacement(def, setup.pieces) ? "おまかせ配置" : "自分で並べた配置") + $"\n<color=#B9B9C4>王将が攻撃を {def.KingMaxHits} 回受けると負け</color>"
            : def.IsShogiBoss ? "あなたの駒は、王将 1 枚だけ。\n棋士は、本将棋の 20 枚で指してくる。"
            : def.IsMoon ? $"王将 1 枚で、全 {FortressRules.BossFloor} 階層を進む。\n魔法と錬成は、第 1 階層から使える。"
            : def.IsFortress ? $"王将 1 枚で、全 {FortressRules.BossFloor} 階層を進む。\n錬成は第 {FortressRules.ForgeFloor} 階層から、魔法は第 {FortressRules.MagicFloor} 階層から使える。"
            : "王将 1 枚で始まる。\nほかの駒は、対局中に錬成して置く。";
    }

    void FillForge(RaidFormation setup)
    {
        List<PieceType> picks = RaidRules.ForgeOptions(setup.forgePicks).ConvertAll(o => o.Type);
        forgeCount.text = def.IsShogiBoss ? "" : $"{picks.Count} / {RaidRules.ForgePickMax}";
        forgeCount.color = picks.Count >= RaidRules.ForgePickMax ? LoadoutArt.Good : RuntimeUi.ArcadeYellow;
        pickGrid.cellSize = picks.Count > 2 ? SmallPickSize : PickSize;
        ShowPieces(pickItems, picks);
        forgeEmpty.gameObject.SetActive(picks.Count == 0);
        forgeEmpty.text = def.IsShogiBoss ? "この難易度では、錬成できない" : "錬成駒を選んでいない";
    }

    static void ShowPieces(Item[] items, List<PieceType> types)
    {
        for (int i = 0; i < items.Length; i++)
        {
            items[i].root.SetActive(i < types.Count);
            if (i >= types.Count) continue;
            RaidForgeOption? recipe = RaidRules.ForgeRecipeOf(types[i]);
            int cost = recipe.HasValue ? recipe.Value.Cost : 0;
            LoadoutArt.SetPiece(items[i].icon, types[i]);
            items[i].nameText.text = PieceNames.Full(types[i]);
            items[i].costText.text = LoadoutArt.Cost(cost, LoadoutArt.Energy);
            LoadoutArt.SetLine(items[i].line, SkillRanks.ColorOf(RaidRules.ForgeRankOf(types[i])), 2f);
        }
    }
}

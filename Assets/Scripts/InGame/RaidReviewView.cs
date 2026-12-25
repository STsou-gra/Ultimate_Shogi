using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 討伐任務の最終確認の画面。魔法スキルの編成（DeckSelectController）で「決定」を押すと出る。
//  ・① 初期配置（自陣 3 段の小さな盤・チームコスト・駒の枚数）／② 錬成駒（選んだ錬成駒と、初期配置にあるので自動で錬成できる駒）／
//    ③ 魔法スキル（ランクごと）を並べ、それぞれの下に「変更」のボタンを置く
//  ・「変更」を押すとその選択の画面へ戻る。そこで選び直して「決定」を押すと、間の画面をとばしてこの画面に戻る
//    （初期配置・錬成駒は Formation シーンへ移る。MatchSetup.RaidEdit で何を直すかを渡し、MatchSetup.RaidReturnToReview で戻ってくる）
//  ・「出撃 ▶ 対局開始」で対局を始める
//  ・キーボード：← → ↑ ↓ で選ぶ・Enter で押す・Esc で魔法スキルに戻る。パッド：十字キー・左スティックで選ぶ・A で押す・B で魔法スキルに戻る
// 部品は OrganizationScene の RaidReview（RaidReviewCanvas）に置いてある。RaidReviewCanvas はシーンでは非表示にしてある（編成画面の部品と重ならないように）
public class RaidReviewView : MonoBehaviour
{
    public enum Choice { EditPlacement, EditForge, EditMagic, Start }

    static readonly Color CellOwn = new Color(0.16f, 0.26f, 0.42f, 1f);
    static readonly Color CellFilled = Color.Lerp(new Color(0.16f, 0.26f, 0.42f, 1f), Color.white, 0.12f);
    static readonly Color PieceColor = new Color(0.96f, 0.87f, 0.62f, 1f);

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private GameObject canvasRoot;          // RaidReviewCanvas（開いている間だけ出す）
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI stepText;
    [SerializeField] private TextMeshProUGUI guideText;

    [Header("① 初期配置")]
    [SerializeField] private FormationCell[] cells;           // 自陣 3 段 × 9 筋
    [SerializeField] private TextMeshProUGUI placementText;  // チームコスト・駒の枚数

    [Header("② 錬成駒・③ 魔法スキル")]
    [SerializeField] private TextMeshProUGUI forgeText;
    [SerializeField] private TextMeshProUGUI magicText;

    [Header("ボタン")]
    [SerializeField] private Button editPlacementButton;     // 「◀ 初期配置を変更」
    [SerializeField] private Button editForgeButton;         // 「◀ 錬成駒を変更」
    [SerializeField] private Button editMagicButton;         // 「◀ 魔法スキルを変更」
    [SerializeField] private Button startButton;             // 「出撃 ▶ 対局開始」

    [Header("操作の案内（キーボード／パッドで出し分ける）")]
    [SerializeField] private TextMeshProUGUI keyHint;

    Action<Choice> onChoose;
    Button[] editButtons;
    Button focused;
    Button lastEdit;            // 「出撃」から ↑ で戻る「変更」のボタン
    int openedFrame;
    bool? hintForPad;
    bool shogi;                 // 棋士戦（BossDef.IsShogiBoss）の最終確認
    bool kingOnly;              // 王将 1 枚で始まる盤上のボス（BossDef.KingOnlyStart。飛竜）の最終確認（要塞と同じく、初期配置は選べない）
    bool fortress;              // 要塞（BossDef.IsFortress）の最終確認（初期配置は選べない。錬成駒と魔法は選べる）
    bool freeFortress;          // そのうち、魔法と錬成を第 1 階層からすべて使える要塞（BossDef.IsMoon。月面要塞・天空要塞）

    public bool IsOpen => canvasRoot != null && canvasRoot.activeSelf;

    void Awake()
    {
        editButtons = new[] { editPlacementButton, editForgeButton, editMagicButton };
        editPlacementButton.onClick.AddListener(() => Choose(Choice.EditPlacement));
        editForgeButton.onClick.AddListener(() => Choose(Choice.EditForge));
        editMagicButton.onClick.AddListener(() => Choose(Choice.EditMagic));
        startButton.onClick.AddListener(() => Choose(Choice.Start));
        if (canvasRoot != null) canvasRoot.SetActive(false);
    }

    // 最終確認を出す。slots は魔法の枠の順（SkillRanks の枠。空きは null）
    public void Open(BossDef def, RaidFormation setup, SkillDefinition[] slots, Action<Choice> choose)
    {
        onChoose = choose;
        openedFrame = Time.frameCount;
        hintForPad = null;
        if (canvasRoot != null) canvasRoot.SetActive(true);
        // 棋士戦：初期配置（王将 1 枚）と錬成駒は選べないので、「変更」は魔法スキルだけ
        shogi = def != null && def.IsShogiBoss;
        fortress = def != null && def.IsFortress;
        freeFortress = fortress && def.IsMoon;
        kingOnly = def != null && def.KingOnlyStart;
        editPlacementButton.interactable = !shogi && !fortress && !kingOnly;
        editForgeButton.interactable = !shogi;
        foreach (Button e in new[] { editPlacementButton, editForgeButton, editMagicButton }) PaintFocus(e, false);
        editButtons = shogi ? new[] { editMagicButton } : fortress || kingOnly ? new[] { editForgeButton, editMagicButton } : new[] { editPlacementButton, editForgeButton, editMagicButton };
        Fill(def, setup, slots);
        lastEdit = editMagicButton;
        SetFocus(startButton);
        RefreshKeyHint();
    }

    public void Close()
    {
        if (canvasRoot != null) canvasRoot.SetActive(false);
        onChoose = null;
    }

    void Choose(Choice choice)
    {
        RuntimeUi.ClearUiSelection();
        if (!IsOpen || onChoose == null) return;
        onChoose(choice);
    }

    // ------------------------------------------------------------
    //  中身
    // ------------------------------------------------------------

    void Fill(BossDef def, RaidFormation setup, SkillDefinition[] slots)
    {
        string boss = def != null ? def.NameWithLevel(MatchSetup.LevelOf(def)) : "ボス";
        if (titleText != null) titleText.text = $"討伐任務：{boss}　最終確認";
        if (stepText != null) stepText.text = "最終確認";
        if (guideText != null) guideText.text = shogi
            ? $"棋士戦（{KishiLevels.Label(MatchSetup.KishiLevel)}）：あなたの駒は王将 1 枚だけ。{(setup != null && setup.forgePicks.Count > 0 ? "魔法スキルと錬成" : "錬成はなく、魔法スキル")}で戦います。内容を確認して「出撃」を押してください（魔法は「変更」で選び直せます）。"
            : freeFortress
            ? $"{def.Name}：王将 1 枚で回廊を進みます。魔法と錬成は、第 1 階層からすべて使えます。最上階の第 {FortressRules.BossFloor} 階層で{def.PieceName}が待っています。内容を確認して「出撃」を押してください。"
            : fortress
            ? $"{def.Name}：王将 1 枚で回廊を進みます。錬成は第 {FortressRules.ForgeFloor} 階層から、魔法（剣・ワープ）は第 {FortressRules.MagicFloor} 階層から、すべての力は{def.PieceName}の待つ第 {FortressRules.BossFloor} 階層から使えます。内容を確認して「出撃」を押してください。"
            : kingOnly
            ? "王将 1 枚で挑み、錬成した駒を自分で置いて戦います。内容を確認して「出撃」を押してください（錬成駒と魔法は「変更」で選び直せます）。"
            : "選んだ内容を確認して「出撃」を押してください。直したいものは「変更」で選び直せます（選び直して「決定」を押すと、この画面に戻ります）。";

        List<RaidPlacement> pieces = setup != null ? setup.pieces : new List<RaidPlacement>();
        FillBoard(pieces);
        FillPlacementText(def, pieces);
        FillForgeText(def, setup);
        FillMagicText(slots);
    }

    void FillBoard(List<RaidPlacement> pieces)
    {
        if (cells == null) return;
        foreach (FormationCell cell in cells)
        {
            if (cell == null) continue;
            RaidPlacement f = pieces.Find(p => p.x == cell.X && p.y == cell.Y);
            cell.Image.color = f != null ? CellFilled : CellOwn;
            cell.Label.text = f != null ? PieceNames.Short(f.type) : "";
            cell.Label.color = f != null && f.type == RaidRules.KingType ? RuntimeUi.Hex(0xffd54a) : PieceColor;
        }
    }

    void FillPlacementText(BossDef def, List<RaidPlacement> pieces)
    {
        if (placementText == null) return;
        if (shogi)
        {
            placementText.text = "王将 1 枚（5九）だけ\n<size=85%><color=#BDBDBD>棋士は本将棋の初期配置の 20 枚</color></size>";
            return;
        }
        if (fortress)
        {
            placementText.text = $"王将 1 枚（5九）だけ\n<size=85%><color=#BDBDBD>全 {FortressRules.BossFloor} 階層の回廊。最上階で{def.PieceName}（HP {def.Hp}）が待つ</color></size>";
            return;
        }
        if (kingOnly)
        {
            placementText.text = "王将 1 枚（5九）だけ\n<size=85%><color=#BDBDBD>ほかの駒は対局中に錬成して置く</color></size>";
            return;
        }
        int cost = RaidRules.FormationCost(pieces);
        int limit = def != null ? def.CostLimit : 0;
        // 種類ごとの枚数（王将・本将棋の駒・オリジナル駒の順）
        List<PieceType> order = new List<PieceType> { RaidRules.KingType };
        foreach (PieceType t in RaidRules.BasicPalette) if (!order.Contains(t)) order.Add(t);
        foreach (PieceType t in RaidRules.OriginalPalette) if (!order.Contains(t)) order.Add(t);
        foreach (RaidPlacement p in pieces) if (!order.Contains(p.type)) order.Add(p.type);
        List<string> counts = new List<string>();
        foreach (PieceType t in order)
        {
            int n = pieces.FindAll(p => p.type == t).Count;
            if (n > 0) counts.Add($"{PieceNames.Full(t)}×{n}");
        }
        string costColor = cost > limit ? "#FF5252" : "#FFFFFF";
        placementText.text = $"チームコスト <color={costColor}>{cost}</color> / {limit}　　駒 {pieces.Count} 枚\n<size=85%><color=#BDBDBD>{string.Join("・", counts)}</color></size>";
    }

    void FillForgeText(BossDef def, RaidFormation setup)
    {
        if (forgeText == null) return;
        if (shogi)
        {
            List<PieceType> shogiPicks = setup != null ? setup.forgePicks : new List<PieceType>();
            string forgeLine = shogiPicks.Count > 0
                ? "　" + string.Join("・", shogiPicks.ConvertAll(t => PieceNames.Full(t))) + "\n<color=#9E9E9E>　（NORMAL だけ）</color>"
                : "<color=#9E9E9E>　この難易度では錬成できません</color>";
            forgeText.text = "<color=#FFD54A>◆ 錬成</color>\n" + forgeLine + "\n\n" +
                             "<color=#69F0AE>◆ 取った駒</color>\n<color=#9E9E9E>　持ち駒にはならない（エナジーにはなる）</color>";
            return;
        }
        StringBuilder sb = new StringBuilder();
        int slots = def != null ? def.ForgeSlots : 0;
        List<PieceType> picks = setup != null ? setup.forgePicks : new List<PieceType>();
        sb.Append($"<color=#FFD54A>◆ 選んだ錬成駒</color>　<size=80%>枠 {picks.Count} / {slots}</size>\n");
        if (picks.Count == 0) sb.Append("<color=#9E9E9E>　なし</color>\n");
        foreach (PieceType t in RaidRules.InForgePickOrder(picks))
        {
            RaidForgeOption? r = RaidRules.ForgeRecipeOf(t);
            sb.Append($"　{PieceNames.Full(t)}{(r.HasValue ? $"<color=#FFD54A>（{r.Value.Cost} エナジー）</color>" : "")}\n");
        }
        if (!kingOnly) AppendAutoForge(sb, def, setup, picks); // 王将だけで始まるボスには、自動で錬成できる駒がない
        forgeText.text = sb.ToString();
    }

    void AppendAutoForge(StringBuilder sb, BossDef def, RaidFormation setup, List<PieceType> picks)
    {
        sb.Append(fortress ? $"\n<color=#69F0AE>◆ 最初から錬成できる駒</color>　<size=80%>錬成は第 {(freeFortress ? 1 : FortressRules.ForgeFloor)} 階層から</size>\n"
                           : "\n<color=#69F0AE>◆ 自動で錬成できる駒</color>　<size=80%>初期配置にある種類</size>\n");
        List<string> auto = new List<string>();
        List<PieceType> usable = RaidRules.ForgeRecipes(setup, def).ConvertAll(o => o.Type);
        foreach (PieceType t in RaidRules.InForgePickOrder(usable))
        {
            if (picks.Contains(t)) continue;
            auto.Add($"{PieceNames.Full(t)}<color=#FFD54A>（{RaidRules.ForgeRecipeOf(t).Value.Cost}）</color>");
        }
        sb.Append(auto.Count > 0 ? "　" + string.Join("・", auto) : "<color=#9E9E9E>　なし</color>");
    }

    void FillMagicText(SkillDefinition[] slots)
    {
        if (magicText == null) return;
        StringBuilder sb = new StringBuilder();
        foreach (SkillRank rank in SkillRanks.All)
        {
            string color = ColorUtility.ToHtmlStringRGB(SkillRanks.ColorOf(rank));
            sb.Append($"<color=#{color}>◆ {SkillRanks.Label(rank)}</color>\n");
            int first = SkillRanks.FirstSlot(rank);
            int shown = 0;
            for (int i = 0; i < SkillRanks.Pick(rank); i++)
            {
                SkillDefinition s = slots != null && first + i < slots.Length ? slots[first + i] : null;
                if (s == null) continue;
                sb.Append($"　{s.skillName}<color=#FFD54A>（{s.cost} エナジー）</color>\n");
                shown++;
            }
            if (shown == 0) sb.Append("<color=#9E9E9E>　なし</color>\n");
            sb.Append('\n');
        }
        magicText.text = sb.ToString().TrimEnd();
    }

    // ------------------------------------------------------------
    //  キーボード・パッド
    // ------------------------------------------------------------

    void Update()
    {
        if (!IsOpen) return;
        if (hintForPad != PadInput.ShowPadLabels) RefreshKeyHint();
        if (Time.frameCount == openedFrame || RulesOverlayView.IsBlockingInput) return;
        Keyboard k = Keyboard.current;
        bool left = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.Pressed(PadInput.Dir.Left);
        bool right = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.Pressed(PadInput.Dir.Right);
        bool up = (k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp;
        bool down = (k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown;
        bool ok = (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame)) || PadInput.MenuOk;
        bool back = (k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack;

        if (ok)
        {
            if (focused != null && focused.interactable) focused.onClick.Invoke();
            return;
        }
        if (back)
        {
            Choose(Choice.EditMagic);
            return;
        }
        int edit = Array.IndexOf(editButtons, focused);
        if (focused == startButton)
        {
            if (up || left) SetFocus(lastEdit != null ? lastEdit : editMagicButton);
        }
        else if (edit >= 0)
        {
            if (left && edit > 0) SetFocus(editButtons[edit - 1]);
            else if (right && edit < editButtons.Length - 1) SetFocus(editButtons[edit + 1]);
            else if (down || (right && edit == editButtons.Length - 1)) SetFocus(startButton);
        }
        else if (left || right || up || down) SetFocus(startButton);
    }

    void SetFocus(Button b)
    {
        focused = b;
        if (Array.IndexOf(editButtons, b) >= 0) lastEdit = b;
        foreach (Button e in editButtons) PaintFocus(e, e == focused);
        PaintFocus(startButton, startButton == focused);
    }

    // 選んでいるボタンは白い太い枠で少し大きく（魔法スキルの画面の下のボタンと同じ）
    static void PaintFocus(Button b, bool on)
    {
        if (b == null) return;
        b.transform.localScale = on ? new Vector3(1.06f, 1.06f, 1f) : Vector3.one;
        Outline line = b.GetComponent<Outline>();
        if (line == null) return;
        line.effectColor = on ? Color.white : RuntimeUi.WithAlpha(RuntimeUi.ArcadeInk, 0.8f);
        line.effectDistance = on ? new Vector2(6f, -6f) : new Vector2(3f, -3f);
    }

    void RefreshKeyHint()
    {
        if (keyHint == null) return;
        hintForPad = PadInput.ShowPadLabels;
        keyHint.text = hintForPad.Value
            ? "十字キー：選ぶ　　A：決定　　B：魔法スキルに戻る"
            : "クリックで押す　｜　← → ↑ ↓：選ぶ　Enter：決定　Esc：魔法スキルに戻る";
    }
}

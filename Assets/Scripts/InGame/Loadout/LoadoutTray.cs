using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 編成の画面の下の帯（プレハブ Assets/Prefabs/Loadout/LoadoutTray.prefab）。どの画面でも「今の編成」が同じ場所に見える：
//  戻る ／ 初期配置のコスト（駒を置いたあとの値の予告つき）／ 錬成駒の枠 ／ 魔法スキルの枠 ／ 決定
//  ・今直している欄は黄の枠
//  ・決定は、進めないときは灰色で、足りないものを文で出す（「必要な魔法が入っていません」）
//  ・通常対局は初期配置の欄を隠し（同じ場所に戦闘型の選択 BattleRulesetPicker が出る）、右の欄に、今直している魔法スキルか錬成駒を出す
public class LoadoutTray : MonoBehaviour
{
    [Serializable]
    private class Slot
    {
        public GameObject root;
        public Outline line;
        public Image icon;
        public TextMeshProUGUI glyph;
        public TextMeshProUGUI empty;   // 「空き」
    }

    [Serializable]
    private class Section
    {
        public GameObject root;
        public Outline line;
        public TextMeshProUGUI title;
        public TextMeshProUGUI count;   // 「20 枚」「1 / 2」
    }

    [Header("戻る・決定")]
    [SerializeField] private Button backButton;
    [SerializeField] private TextMeshProUGUI backLabel;
    [SerializeField] private Button nextButton;
    [SerializeField] private Image nextImage;
    [SerializeField] private Outline nextLine;
    [SerializeField] private Shadow nextShadow;
    [SerializeField] private TextMeshProUGUI nextLabel;      // 進めるときの字（Dela Gothic One）
    [SerializeField] private TextMeshProUGUI nextReason;     // 進めない理由（Noto Sans JP）

    [Header("初期配置のコスト")]
    [SerializeField] private Section placement;
    [SerializeField] private TextMeshProUGUI costText;
    [SerializeField] private TextMeshProUGUI forecastText;   // 「鳥を置くと 47」
    [SerializeField] private GameObject costBar;
    [SerializeField] private RectTransform costFill;
    [SerializeField] private Image costFillImage;
    [SerializeField] private RectTransform costAdd;          // 置いたら増える分

    [Header("錬成駒・魔法スキル")]
    [SerializeField] private Section forge;
    [SerializeField] private GridLayoutGroup forgeGrid;
    [SerializeField] private Slot[] forgeSlots;
    [SerializeField] private Section magic;
    [SerializeField] private Slot[] magicSlots;              // SkillRanks.SlotCount

    const float SlotSize = 66f, SmallSlotSize = 43f;         // 棋士戦の錬成駒（決まった 2〜4 種）は大きく

    public Button BackButton => backButton;
    public Button NextButton => nextButton;

    // 今直している欄（None はどれでもない）
    public void SetCurrent(RaidEditTarget current)
    {
        Paint(placement, current == RaidEditTarget.Placement);
        Paint(forge, current == RaidEditTarget.Forge);
        Paint(magic, current == RaidEditTarget.Magic);
    }

    static void Paint(Section s, bool on)
    {
        LoadoutArt.SetLine(s.line, on ? RuntimeUi.ArcadeYellow : LoadoutArt.OffLine, 3f);
        s.title.color = on ? RuntimeUi.ArcadeYellow : Color.white;
    }

    // 通常対局：初期配置の欄はなく、右の欄に今直しているもの（魔法スキル・錬成駒）だけを出す
    public void ShowVersus(RaidEditTarget current)
    {
        placement.root.SetActive(false);
        forge.root.SetActive(current == RaidEditTarget.Forge);
        magic.root.SetActive(current == RaidEditTarget.Magic);
        ((RectTransform)forge.root.transform).anchoredPosition = ((RectTransform)magic.root.transform).anchoredPosition;
        SetCurrent(current);
    }

    public void SetBack(string label) => backLabel.text = label;

    // reason：進めない理由（null なら進める）
    public void SetNext(string label, string reason)
    {
        bool ready = reason == null;
        nextButton.interactable = ready;
        nextLabel.gameObject.SetActive(ready);
        nextReason.gameObject.SetActive(!ready);
        nextLabel.text = label;
        nextReason.text = reason;
        nextImage.color = ready ? RuntimeUi.ArcadeYellow : LoadoutArt.OffFill;
        LoadoutArt.SetLine(nextLine, ready ? RuntimeUi.ArcadeInk : LoadoutArt.OffLine, 4f);
        nextShadow.enabled = ready;
    }

    // adding：これから置く駒（カーソルのマスに置くと増えるコストを予告する。なければ null）
    public void SetPlacement(BossDef def, List<RaidPlacement> pieces, PieceType? adding = null)
    {
        bool choosable = !def.NoPlacement && !def.IsShogiBoss;
        placement.title.text = choosable ? "初期配置コスト" : "初期配置";
        placement.count.text = $"{pieces.Count} 枚";
        costBar.SetActive(choosable);
        forecastText.text = "";
        if (!choosable)
        {
            costText.text = "<size=70%>王将だけで始まる</size>";
            return;
        }
        int cost = RaidRules.FormationCost(pieces);
        int add = adding.HasValue ? Mathf.Max(0, RaidRules.TeamCost(adding.Value)) : 0;
        bool over = cost > def.CostLimit, willOver = cost + add > def.CostLimit;
        costText.text = $"{(over ? "<color=#FF6B6B>" : "<color=#FFFFFF>")}{cost}</color><size=60%><color=#B9B9C4> / {def.CostLimit}</color></size>";
        if (add > 0) forecastText.text = $"<color={(willOver ? "#FF6B6B" : "#FFD400")}>{PieceNames.Full(adding.Value)}を置くと {cost + add}</color>";
        float limit = Mathf.Max(1, def.CostLimit);
        float now = Mathf.Clamp01(cost / limit), then = Mathf.Clamp01((cost + add) / limit);
        SetBar(costFill, 0f, now);
        SetBar(costAdd, now, then);
        costFillImage.color = over ? LoadoutArt.Bad : RuntimeUi.ArcadeYellow;
    }

    static void SetBar(RectTransform rt, float from, float to)
    {
        rt.anchorMin = new Vector2(from, 0f);
        rt.anchorMax = new Vector2(to, 1f);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // def：討伐任務のボス（通常対局は null）
    public void SetForge(BossDef def, List<PieceType> picks)
    {
        picks = RaidRules.ForgeOptions(picks).ConvertAll(o => o.Type); // 対局中の並び（コストの安い順）と同じ
        bool fixedPicks = def != null && def.IsShogiBoss; // 棋士戦の錬成駒は難易度で決まっていて選べない
        int slots = fixedPicks ? picks.Count : RaidRules.ForgePickMax;
        forge.count.text = slots == 0 ? "なし" : fixedPicks ? $"{picks.Count} 種" : $"{picks.Count} / {slots}";
        forge.count.color = slots > 0 && picks.Count >= slots ? LoadoutArt.Good : Color.white;
        float size = slots > 4 ? SmallSlotSize : SlotSize;
        forgeGrid.cellSize = new Vector2(size, size);
        for (int i = 0; i < forgeSlots.Length; i++)
        {
            Slot s = forgeSlots[i];
            s.root.SetActive(i < slots);
            if (i >= slots) continue;
            bool filled = i < picks.Count;
            SetEmpty(s, !filled, "空き");
            if (!filled) continue;
            LoadoutArt.SetPiece(s.icon, picks[i]);
            LoadoutArt.SetLine(s.line, SkillRanks.ColorOf(RaidRules.ForgeRankOf(picks[i])), 2f);
        }
    }

    // slots：魔法の枠の順（空きは null）
    public void SetMagic(SkillDefinition[] slots)
    {
        int n = 0;
        for (int i = 0; i < magicSlots.Length; i++)
        {
            Slot s = magicSlots[i];
            SkillDefinition skill = slots != null && i < slots.Length ? slots[i] : null;
            SetEmpty(s, skill == null, "空き");
            if (skill == null) continue;
            n++;
            LoadoutArt.SetMagic(s.icon, s.glyph, skill);
            LoadoutArt.SetLine(s.line, SkillRanks.ColorOf(skill.rank), 2f);
        }
        magic.count.text = $"{n} / {magicSlots.Length}";
        magic.count.color = n >= magicSlots.Length ? LoadoutArt.Good : Color.white;
    }

    static void SetEmpty(Slot s, bool empty, string label)
    {
        s.icon.gameObject.SetActive(!empty);
        s.empty.gameObject.SetActive(empty);
        s.empty.text = label;
        LoadoutArt.SetLine(s.line, empty ? LoadoutArt.OffLine : Color.white, 2f);
    }
}

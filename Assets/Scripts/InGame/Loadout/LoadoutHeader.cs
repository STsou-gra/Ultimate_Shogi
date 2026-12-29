using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 編成の画面の上の帯（プレハブ Assets/Prefabs/Loadout/LoadoutHeader.prefab。Formation・OrganizationScene の両方に置く）：
//  ・左：ボスの絵・「討伐任務」・ボスの名前・難易度（通常対局は王将の絵・「通常対局」・どちらの編成か）
//  ・右：手順のタブ。済み（✓）・今（黄）・この先（灰）。押せるタブ（onClick があるもの）はその画面へ移る
public class LoadoutHeader : MonoBehaviour
{
    [Serializable]
    private class Tab
    {
        public GameObject root;
        public LayoutElement layout;
        public Button button;
        public Image image;
        public Outline line;
        public TextMeshProUGUI label;
    }

    public enum StepState { Done, Current, Ahead }

    public struct Step
    {
        public string Label;
        public StepState State;
        public Action OnClick; // null なら押せない
        public Step(string label, StepState state, Action onClick = null) { Label = label; State = state; OnClick = onClick; }
    }

    [Header("References（プレハブの部品）")]
    [SerializeField] private Image art;
    [SerializeField] private TextMeshProUGUI glyph;      // 絵のないボス（棋士）の頭文字
    [SerializeField] private TextMeshProUGUI modeText;   // 「討伐任務」
    [SerializeField] private TextMeshProUGUI nameText;   // ボスの名前
    [SerializeField] private GameObject levelTag;        // 難易度の札
    [SerializeField] private TextMeshProUGUI levelText;
    [SerializeField] private Tab[] tabs;

    const float TabPadding = 48f; // 文字の左右の余白の合計

    Step[] steps = new Step[0];

    public void ShowBoss(BossDef def)
    {
        bool hasArt = !def.IsShogiBoss; // 棋士戦は盤上にボスの絵がない（BossCardView と同じ）
        art.gameObject.SetActive(hasArt);
        if (hasArt) art.sprite = MagicSprites.BossSprite(def.Id);
        glyph.gameObject.SetActive(!hasArt);
        glyph.text = def.Name.Substring(0, 1);
        glyph.color = RuntimeUi.Hex(def.Color);
        modeText.text = "討伐任務";
        nameText.text = def.Name;
        SetTag(def.HasLevels ? KishiLevels.Label(MatchSetup.LevelOf(def)) : null);
    }

    // 通常対局：title は「先手の編成」など、tag は「CPU と対戦」など
    public void ShowVersus(string title, string tag)
    {
        art.gameObject.SetActive(true);
        art.sprite = PieceIconSet.Of(PieceType.King);
        glyph.gameObject.SetActive(false);
        modeText.text = "通常対局";
        nameText.text = title;
        SetTag(tag);
    }

    void SetTag(string text)
    {
        levelTag.SetActive(!string.IsNullOrEmpty(text));
        levelText.text = text;
    }

    public void SetSteps(params Step[] list)
    {
        steps = list;
        if (list.Length > tabs.Length) Debug.LogWarning($"手順のタブが足りません（{list.Length} / {tabs.Length}）。LoadoutHeader.prefab に足してください");
        for (int i = 0; i < tabs.Length; i++)
        {
            Tab t = tabs[i];
            bool used = i < list.Length;
            t.root.SetActive(used);
            if (!used) continue;
            Step s = list[i];
            bool now = s.State == StepState.Current, done = s.State == StepState.Done;
            t.label.text = done ? "✓ " + s.Label : s.Label;
            t.label.color = now ? RuntimeUi.ArcadeInk : done ? Color.white : LoadoutArt.Quiet;
            t.image.color = now ? RuntimeUi.ArcadeYellow : done ? LoadoutArt.Tile : LoadoutArt.Panel;
            LoadoutArt.SetLine(t.line, now ? RuntimeUi.ArcadeYellow : done ? Color.white : LoadoutArt.OffLine, 3f);
            t.layout.preferredWidth = t.label.GetPreferredValues(t.label.text).x + TabPadding;
            t.button.interactable = s.OnClick != null;
            t.button.onClick.RemoveAllListeners();
            Action click = s.OnClick;
            if (click != null) t.button.onClick.AddListener(() => { RuntimeUi.ClearUiSelection(); click(); });
        }
    }

    // 討伐任務の直す画面（current）のタブ：ボス → 初期配置 → 錬成駒 → 魔法スキル → 出撃準備。このボスで選べないものは出さない。
    // go：別の画面へ移る（None は出撃準備）。今の画面の内容を決めてから移るのは呼び出し側
    public void ShowRaidEditSteps(BossDef def, RaidEditTarget current, Action<RaidEditTarget> go)
    {
        System.Collections.Generic.List<Step> list = new System.Collections.Generic.List<Step> { new Step("ボス", StepState.Done) };
        foreach (RaidEditTarget t in RaidPrep.EditTargets(def))
        {
            RaidEditTarget target = t;
            list.Add(t == current ? new Step(RaidPrep.Label(t), StepState.Current) : new Step(RaidPrep.Label(t), StepState.Done, () => go(target)));
        }
        list.Add(new Step("出撃準備", StepState.Ahead, () => go(RaidEditTarget.None)));
        SetSteps(list.ToArray());
    }

    // パッドの LB・RB：今のタブの隣（押せるもの）へ移る
    public void PressNeighbor(int direction)
    {
        int now = Array.FindIndex(steps, s => s.State == StepState.Current);
        for (int i = now + direction; now >= 0 && i >= 0 && i < steps.Length; i += direction)
        {
            if (steps[i].OnClick == null) continue;
            steps[i].OnClick();
            return;
        }
    }
}

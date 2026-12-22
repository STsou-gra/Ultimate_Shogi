using System;
using UnityEngine;
using UnityEngine.UI;

// 魔法スキルの編成画面（OrganizationScene）の右上の「戦闘型」の選択（Prototype の対戦モードの画面の ruleset の選択肢）。
// OrganizationScene のヒエラルキーに置く（パネル・戦闘型のボタン・説明の文）。
//  ・options に、戦闘型（BattleRulesets）の Id とボタンを並べる。選んだものは MatchSetup.RulesetId に入り、対局画面（GameSystem）が読む。
//    戦闘型を足したときは、ボタンを複製して rulesetId を変える
//  ・選んだ戦闘型の説明（BattleRuleset.Description）を下に出す
//  ・オンライン対戦は本将棋型だけ（GameSystem がオンラインなら本将棋型にする）
//  ・CPU と対戦でも出す。合戦将棋型なら、CPU が動く間隔（BattleRuleset.CpuIntervalSec）も説明に出す
//  ・討伐任務は戦闘型がボスで決まる（合戦将棋型）ので、パネルごと隠す
//  ・パッド：LB・RB で切り替える。編成画面（DeckSelectController）の十字キーでもボタンを選んで A で押せる（Buttons・SetFocused）
//  ・SetCovered(true) で隠せる（編成画面は 1 人ずつのステップになったので、今は討伐任務のときだけ隠れる）
public class BattleRulesetPicker : MonoBehaviour
{
    private static readonly Color ButtonColor = RuntimeUi.ArcadeOff;
    private static readonly Color SelectedColor = RuntimeUi.ArcadeRed;

    [Serializable]
    private class Option
    {
        public string rulesetId;
        public Button button;
    }

    [SerializeField] private Option[] options;
    [SerializeField] private TMPro.TextMeshProUGUI description;

    // 十字キーで選んでいるボタン（なければ null）と、そのボタンのもとの枠
    private Button focused;
    private Color focusedLineColor;
    private Vector2 focusedLineDistance;

    void Start()
    {
        if (MatchSetup.IsBossRaid)
        {
            gameObject.SetActive(false);
            return;
        }
        RuntimeUi.EnsureEventSystem();
        foreach (Option o in options)
        {
            BattleRuleset r = BattleRulesets.ById(o.rulesetId);
            if (r == null || o.button == null)
            {
                if (o.button != null) o.button.gameObject.SetActive(false);
                continue;
            }
            o.button.onClick.AddListener(() => Select(r));
        }
        Refresh();
    }

    // パッド：LB・RB で戦闘型を前・次に切り替える（ボタンはマウスで押す作りなので）
    void Update()
    {
        if (SkillDetailPopup.IsOpen || RulesOverlayView.IsBlockingInput) return;
        int step = PadInput.Pressed(PadInput.Button.LB) ? -1 : PadInput.Pressed(PadInput.Button.RB) ? 1 : 0;
        if (step == 0) return;

        // 押せる（定義のある・出ている）選択肢だけを順に回す
        System.Collections.Generic.List<BattleRuleset> list = new System.Collections.Generic.List<BattleRuleset>();
        int currentIndex = -1;
        BattleRuleset current = MatchSetup.Ruleset;
        foreach (Option o in options)
        {
            BattleRuleset r = BattleRulesets.ById(o.rulesetId);
            if (r == null || o.button == null || !o.button.gameObject.activeInHierarchy) continue;
            if (current != null && r.Id == current.Id) currentIndex = list.Count;
            list.Add(r);
        }
        if (list.Count == 0) return;
        int next = currentIndex < 0 ? 0 : ((currentIndex + step) % list.Count + list.Count) % list.Count;
        Select(list[next]);
    }

    // 今押せるボタン（左から順。討伐任務などでパネルを隠しているときは空）
    public System.Collections.Generic.List<Button> Buttons()
    {
        System.Collections.Generic.List<Button> list = new System.Collections.Generic.List<Button>();
        foreach (Option o in options)
        {
            if (o.button != null && o.button.isActiveAndEnabled && o.button.interactable && BattleRulesets.ById(o.rulesetId) != null) list.Add(o.button);
        }
        return list;
    }

    // 十字キーで選んでいるボタンを、黄色の太枠で少し大きく見せる（null で外す）
    public void SetFocused(Button b)
    {
        if (focused == b) return;
        Outline line = focused != null ? focused.GetComponent<Outline>() : null;
        if (focused != null) focused.transform.localScale = Vector3.one;
        if (line != null)
        {
            line.effectColor = focusedLineColor;
            line.effectDistance = focusedLineDistance;
        }
        focused = b;
        if (focused == null) return;
        focused.transform.localScale = new Vector3(1.06f, 1.06f, 1f);
        line = focused.GetComponent<Outline>();
        if (line == null) return;
        focusedLineColor = line.effectColor;
        focusedLineDistance = line.effectDistance;
        line.effectColor = RuntimeUi.ArcadeYellow;
        line.effectDistance = new Vector2(6f, -6f);
    }

    // ほかの UI（魔法スキルの選択パネル）が開いている間は隠す。討伐任務では隠したまま
    public void SetCovered(bool covered)
    {
        gameObject.SetActive(!covered && !MatchSetup.IsBossRaid);
    }

    void Select(BattleRuleset ruleset)
    {
        MatchSetup.RulesetId = ruleset.Id;
        Debug.Log($"戦闘型：{ruleset.Name}");
        Refresh();
        RuntimeUi.ClearUiSelection();
    }

    void Refresh()
    {
        BattleRuleset current = MatchSetup.Ruleset;
        foreach (Option o in options)
        {
            if (o.button == null) continue;
            Image image = o.button.targetGraphic as Image;
            if (image != null) image.color = current != null && o.rulesetId == current.Id ? SelectedColor : ButtonColor;
        }
        if (description == null || current == null) return;
        string text = current.Description;
        if (MatchSetup.IsVsCpu && current.Realtime && current.CpuIntervalSec != null && current.CpuIntervalSec.Length > 0)
        {
            int level = CpuLevels.Clamp(MatchSetup.CpuLevel);
            float sec = current.CpuIntervalSec[Math.Min(level, current.CpuIntervalSec.Length - 1)];
            text += $"\nCPU（{CpuLevels.Label(level)}）は {sec:0.0} 秒ごとに動く。{(PadInput.ShowPadLabels ? "あなたはコントローラーで操作する。" : "あなたはキーボード全体で操作する。")}";
        }
        description.text = text;
    }
}

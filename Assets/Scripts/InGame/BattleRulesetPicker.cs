using System;
using UnityEngine;
using UnityEngine.UI;

// 魔法スキルの編成画面（OrganizationScene）の「戦闘型」の選択。通常対局だけ、下の帯（LoadoutTray）の、討伐任務なら初期配置・錬成駒の欄がある所に出す。
// OrganizationScene のヒエラルキーに置く（パネル・戦闘型のボタン・説明の文）。
//  ・options に、戦闘型（BattleRulesets）の Id とボタンを並べる。選んだものは MatchSetup.RulesetId に入り、対局画面（GameSystem）が読む。
//    戦闘型を足したときは、ボタンを複製して rulesetId を変える
//  ・選んだ戦闘型の説明（BattleRuleset.Description）を横に出す
//  ・オンライン対戦は本将棋型だけ（GameSystem がオンラインなら本将棋型にする）
//  ・CPU と対戦でも出す。合戦将棋型なら、CPU が動く間隔（BattleRuleset.CpuIntervalSec）も説明に出す
//  ・討伐任務は戦闘型がボスで決まるので、パネルごと隠す（DeckSelectController）
//  ・パッド：LB・RB で切り替える。十字キーでもボタンを選んで A で押せる（PadButtonNavigator）
public class BattleRulesetPicker : MonoBehaviour
{
    private static readonly Color ButtonColor = LoadoutArt.Tile;
    private static readonly Color SelectedColor = LoadoutArt.Picked;

    [Serializable]
    private class Option
    {
        public string rulesetId;
        public Button button;
    }

    [SerializeField] private Option[] options;
    [SerializeField] private TMPro.TextMeshProUGUI description;

    void Start()
    {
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
            text += $"\nCPU（{CpuLevels.Label(level)}）は {sec:0.0} 秒ごとに動く。";
        }
        description.text = text;
    }
}

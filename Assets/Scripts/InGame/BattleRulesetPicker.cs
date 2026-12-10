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
//  ・魔法スキルの選択パネルを開いている間も隠す（DeckSelectController が SetCovered を呼ぶ。パネルの上の案内・「なし」ボタンと重なるため）
public class BattleRulesetPicker : MonoBehaviour
{
    private static readonly Color ButtonColor = new Color(0.22f, 0.25f, 0.32f, 1f);
    private static readonly Color SelectedColor = new Color(0.56f, 0.14f, 0.67f, 1f);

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
            text += $"\nCPU（{CpuLevels.Label(level)}）は {sec:0.0} 秒ごとに動く。あなたはキーボード全体で操作する。";
        }
        description.text = text;
    }
}

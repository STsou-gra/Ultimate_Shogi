using UnityEngine;
using TMPro;

// 結果画面のシーンに置いた勝者テキスト。勝ち負けは RaidResultView（討伐任務）・VersusResultView（通常対局）が出すので、空にする
[RequireComponent(typeof(TextMeshProUGUI))]
public class GameResultDisplay : MonoBehaviour
{
    void Start()
    {
        GetComponent<TextMeshProUGUI>().text = "";
    }
}

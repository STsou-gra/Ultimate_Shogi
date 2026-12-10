using UnityEngine;
using UnityEngine.SceneManagement; // シーン管理

// シーンの切り替え（シーンのボタンの OnClick から呼ぶ）。シーンの名前は SceneNames。
//  タイトル（GameTitle）→ 通常対局：対戦モード（ModeSelect）→ CPU 対戦の設定（CpuSetup）→ 魔法スキルの編成（OrganizationScene）→ 対局（Board）→ 結果（GameOver）
//                    → 討伐任務：ボス選択（BossSelect）→ 駒の編成（Formation）→ 魔法スキルの編成 → 対局 → 結果
public class GameSceneManager : MonoBehaviour
{
    public void GameTitle(){
        SceneManager.LoadScene(SceneNames.Title);
    }

    // ゲームオーバー時にこれを呼び出す
    public void GameOver()
    {
        SceneManager.LoadScene(SceneNames.GameOver);
    }

    // 通常対局：対戦モードを選ぶ画面（2人で対戦／CPU と対戦）へ（タイトル画面の「通常対局」と同じ）
    public void PlayGame(){
        TitleView.LastMode = "versus";
        SceneManager.LoadScene(SceneNames.ModeSelect);
    }

    // 討伐任務：ボス選択の画面へ（タイトル画面の「討伐任務」と同じ）
    public void PlayRaid(){
        TitleView.LastMode = "raid";
        SceneManager.LoadScene(SceneNames.BossSelect);
    }

    // スキル編成画面へ（対戦モードを選ばずに。MatchSetup は前回のまま）
    public void Organization(){
        SceneManager.LoadScene(SceneNames.Organization);
    }

    // スキル編成画面の「対局」から呼び出す（対局画面へ）
    public void StartMatch(){
        SceneManager.LoadScene(SceneNames.Match);
        Debug.Log("ゲームスタート");
    }
}

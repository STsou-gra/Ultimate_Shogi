using UnityEngine;

// シーンの切り替え（シーンのボタンの OnClick から呼ぶ）。シーンの名前は SceneNames。
//  タイトル（GameTitle）→ 通常対局：対戦モード（ModeSelect）→ CPU 対戦の設定（CpuSetup）→ 魔法スキルの編成（OrganizationScene）→ 対局（Board）→ 結果（GameOver）
//                    → 討伐任務：ボス選択（BossSelect）→ 出撃準備（OrganizationScene。変えるときだけ駒の編成（Formation）へ）→ 対局 → 結果
public class GameSceneManager : MonoBehaviour
{
    public void GameTitle(){
        SceneTransition.Load(SceneNames.Title);
    }

    // ゲームオーバー時にこれを呼び出す
    public void GameOver()
    {
        SceneTransition.Load(SceneNames.GameOver);
    }

    // スキル編成画面の「対局」から呼び出す（対局画面へ）
    public void StartMatch(){
        SceneTransition.Load(SceneNames.Match);
        Debug.Log("ゲームスタート");
    }
}

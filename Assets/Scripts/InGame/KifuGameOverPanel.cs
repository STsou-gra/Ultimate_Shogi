using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

// 結果画面（GameOver シーン）の棋譜の部品（Prototype の GameOverScene の「棋譜を保存」）。
//  ・「棋譜を保存（N 手）」… 終わった対局の棋譜（KifuSession.Current）を JSON ファイルに保存する
//  ・「棋譜を読み込んで再生」… 棋譜を選んで、Board シーンで最初から再生する
//  ・直前に棋譜を再生していたら、その結果（全手が一致したか・何手目でずれたか）も出す
//  ・討伐任務の結果なら、画面の左下に「もう一度」（同じボス・同じ編成・同じ魔法で対局をやり直す）・「ボス選択へ」・「タイトルへ」も出す
//    （Prototype の GameOverScene の討伐任務のボタン。「棋譜を保存」は右下のもの）
// GameOver シーンのヒエラルキーに置く（右下の棋譜の枠・左下の討伐任務の枠。討伐任務の枠は討伐任務の結果のときだけ出す）
public class KifuGameOverPanel : MonoBehaviour
{
    [Header("棋譜（画面の右下）")]
    [SerializeField] private TextMeshProUGUI kifuTitle;
    [SerializeField] private Button saveButton;
    [SerializeField] private Button replayButton;
    [SerializeField] private TextMeshProUGUI messageText;

    [Header("討伐任務（画面の左下。討伐任務の結果のときだけ出す）")]
    [SerializeField] private GameObject raidBox;
    [SerializeField] private TextMeshProUGUI raidTitle;
    [SerializeField] private Button againButton;
    [SerializeField] private Button bossSelectButton;
    [SerializeField] private Button titleButton;

    void Start()
    {
        RuntimeUi.EnsureEventSystem();
        // パッド：十字キーで画面のボタンを選んで A で押す（この画面のボタンはどれもマウスで押す作り）
        if (GetComponent<PadButtonNavigator>() == null) gameObject.AddComponent<PadButtonNavigator>();

        KifuFile k = KifuSession.Current;
        if (kifuTitle != null) kifuTitle.text = k != null ? $"棋譜：{k.Count} 手{KifuMenuView.KifuRulesetNote(k)}" : (KifuSession.NoKifuReason ?? "この対局は棋譜を記録していません");
        saveButton.interactable = k != null && k.Count > 0;
        saveButton.onClick.AddListener(() =>
        {
            SetMessage(KifuSession.SaveCurrent());
            RuntimeUi.ClearUiSelection();
        });
        replayButton.onClick.AddListener(() =>
        {
            SetMessage(ReplayFromFile());
            RuntimeUi.ClearUiSelection();
        });
        if (messageText != null) messageText.text = KifuSession.LastReplayResult ?? "";

        RaidResultInfo raid = GameResult.Raid;
        if (raidBox != null) raidBox.SetActive(raid != null);
        if (raid != null) SetupRaid(raid);
    }

    // 討伐任務の結果のボタン（画面の左下）：「もう一度」「ボス選択へ」「タイトルへ」
    void SetupRaid(RaidResultInfo raid)
    {
        if (raidTitle != null) raidTitle.text = raid.Cleared ? $"討伐任務：{raid.BossName}　クリアタイム {raid.TimeLabel}" : $"討伐任務：{raid.BossName}　討伐失敗";
        // もう一度：同じボス・同じ編成・同じ魔法（MatchSetup と DeckTransferManager に残っている）。棋譜の再生で来たなど、設定が残っていなければ押せない
        againButton.interactable = MatchSetup.IsBossRaid && MatchSetup.Boss != null && MatchSetup.Boss.Id == raid.BossId && MatchSetup.Formation != null;
        againButton.onClick.AddListener(() => SceneManager.LoadScene(SceneNames.Match));
        bossSelectButton.onClick.AddListener(() => SceneManager.LoadScene(SceneNames.BossSelect));
        titleButton.onClick.AddListener(() => SceneManager.LoadScene(SceneNames.Title));
    }

    void SetMessage(string message)
    {
        if (messageText != null && message != null) messageText.text = message;
    }

    // 棋譜を選んで、対局のシーンで最初から再生する。戻り値：始められなかった理由（キャンセルなら null）。タイトル画面（TitleView）からも使う
    public static string ReplayFromFile()
    {
        string error;
        string text = KifuFileDialog.OpenJson("棋譜を読み込んで再生", out error);
        if (text == null) return error;
        KifuFile kifu;
        try
        {
            kifu = KifuFile.Parse(text);
        }
        catch (KifuFormatException e)
        {
            return $"棋譜を読み込めません：{e.Message}";
        }
        SkillDeck[] decks = KifuSession.ResolveDecks(kifu.loadouts,
            new[] { DeckTransferManager.Player1SelectedDeck, DeckTransferManager.Player2SelectedDeck }, out error);
        if (decks == null) return $"棋譜を再生できません：{error}";
        KifuSession.RequestReplay(kifu, decks, 1f);
        SceneManager.LoadScene(SceneNames.Match);
        return null;
    }
}

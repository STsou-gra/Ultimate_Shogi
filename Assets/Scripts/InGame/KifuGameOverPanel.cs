using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

// 結果画面（GameOver シーン）の棋譜の部品（Prototype の GameOverScene の「棋譜を保存」）。
//  ・「棋譜を保存（N 手）」… 終わった対局の棋譜（KifuSession.Current）を JSON ファイルに保存する
//  ・「棋譜を読み込んで再生」… 棋譜を選んで、Board シーンで最初から再生する
//  ・直前に棋譜を再生していたら、その結果（全手が一致したか・何手目でずれたか）も出す
//  ・討伐任務の結果なら、画面の左下に「もう一度」（同じボス・同じ編成・同じ魔法で対局をやり直す）・「ボス選択へ」・「タイトルへ」も出す
//    （Prototype の GameOverScene の討伐任務のボタン。「棋譜を保存」は右下のもの）
//  ・通常対局（2人で対戦・CPU と対戦）の結果なら、画面の真ん中に「▶ もう一度（同じ設定）」と「タイトルへ」を並べる（展示の試遊の導線）。
//    シーンの RematchButton（今までは「再戦する」の名前でタイトルへ戻っていた）を「もう一度」に作り替え、横に「タイトルへ」を足す。
//    はじめから「もう一度」を選んだ状態にする（Enter・パッドの A で押せる。← → で選ぶ）
//  ・出てすぐは決定を受け付けない（OpenWaitSec。対局の攻撃の A・Space の連打で、結果を見る前に次の対局が始まらないように）。
//    その間はボタンを選んだ印も出さない。マウスのクリックは止めない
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

    [Header("試遊の導線（未設定なら、シーンの RematchButton を名前で探す）")]
    [SerializeField] private Button rematchButton;

    const float OpenWaitSec = 1f;    // 結果画面が出てから、決定を受け付けるまでの秒数
    const float MashWaitSec = 0.5f;  // その間に決定を押したら、最後に押してからこの秒数は待つ（連打が止まるまで受け付けない）

    PadButtonNavigator navigator;
    Button loopTitleButton;   // 通常対局の結果の「タイトルへ」（実行時に足す）
    Button firstButton;       // 受け付け始めたときに選んでおくボタン
    float inputWait = OpenWaitSec; // 決定を受け付けるまでの残り秒数（0 以下なら受け付けている）
    bool leaving;

    void Start()
    {
        RuntimeUi.EnsureEventSystem();
        // 展示の「討伐任務だけ」：棋譜の保存・読み込み（ファイルを選ぶ画面が開く）の枠は出さない
        if (ExhibitionConfig.RaidOnly && saveButton != null && saveButton.transform.parent != null) saveButton.transform.parent.gameObject.SetActive(false);
        // パッド：十字キーで画面のボタンを選んで A で押す（この画面のボタンはどれもマウスで押す作り）
        navigator = GetComponent<PadButtonNavigator>();
        if (navigator == null) navigator = gameObject.AddComponent<PadButtonNavigator>();
        navigator.enabled = false; // 受け付け始めるまで止めておく（UpdateInputWait）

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
        SetupLoop(raid);
    }

    // ------------------------------------------------------------
    //  試遊の導線（もう一度・タイトルへ）
    // ------------------------------------------------------------

    void SetupLoop(RaidResultInfo raid)
    {
        if (rematchButton == null)
        {
            GameObject found = GameObject.Find("RematchButton");
            if (found != null) rematchButton = found.GetComponent<Button>();
        }
        if (raid != null)
        {
            // 討伐任務：左下の枠に「もう一度」「ボス選択へ」「タイトルへ」があるので、真ん中のボタンは出さない
            if (rematchButton != null) rematchButton.gameObject.SetActive(false);
            firstButton = againButton != null && againButton.interactable ? againButton : titleButton;
            navigator.FirstFocus = () => firstButton;
            return;
        }
        if (rematchButton == null) return;

        // 「再戦する」（シーンではタイトルへ戻る OnClick）→「▶ もう一度（同じ設定）」：同じモード・編成・相手でもう一局
        rematchButton.onClick = new Button.ButtonClickedEvent();
        rematchButton.onClick.AddListener(Rematch);
        SetLabel(rematchButton, "▶ もう一度");

        // 横に「タイトルへ」（同じ見た目の複製。色は控えめに）
        loopTitleButton = Instantiate(rematchButton, rematchButton.transform.parent);
        loopTitleButton.name = "LoopTitleButton";
        loopTitleButton.onClick = new Button.ButtonClickedEvent();
        loopTitleButton.onClick.AddListener(GoTitle);
        SetLabel(loopTitleButton, "タイトルへ");
        Image img = loopTitleButton.targetGraphic as Image;
        if (img != null) img.color = RuntimeUi.ArcadeOff;
        foreach (TextMeshProUGUI t in loopTitleButton.GetComponentsInChildren<TextMeshProUGUI>(true)) t.color = Color.white;

        RectTransform a = (RectTransform)rematchButton.transform;
        RectTransform b = (RectTransform)loopTitleButton.transform;
        float half = a.rect.width * 0.5f + 24f;
        Vector2 home = a.anchoredPosition;
        a.anchoredPosition = home + new Vector2(-half, 0f);
        b.anchoredPosition = home + new Vector2(half, 0f);

        firstButton = rematchButton;
        navigator.FirstFocus = () => firstButton;
    }

    // 出てすぐの待ち（OpenWaitSec）。まだ待っていれば true。待ち終わったら、はじめのボタンを選んで受け付け始める
    bool UpdateInputWait()
    {
        if (inputWait <= 0f) return false;
        inputWait -= Mathf.Min(Time.unscaledDeltaTime, 0.1f); // シーンの読み込みで止まった分は数えない
        Keyboard k = Keyboard.current;
        bool ok = PadInput.Pressed(PadInput.Button.A)
            || (k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame));
        if (ok) inputWait = Mathf.Max(inputWait, MashWaitSec);
        if (inputWait > 0f) return true;
        navigator.enabled = true;
        if (firstButton != null) navigator.Focus(firstButton);
        return true;
    }

    static void SetLabel(Button b, string text)
    {
        TextMeshProUGUI label = b.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = text;
    }

    // 同じ設定（MatchSetup・DeckTransferManager に残っている対戦モード・編成・相手）でもう一局
    void Rematch()
    {
        if (leaving) return;
        leaving = true;
        MatchSetup.Seed = null; // 乱数は新しくする
        GameResult.Winner = null;
        GameResult.IsDraw = false;
        GameResult.Raid = null;
        SceneManager.LoadScene(SceneNames.Match);
    }

    void GoTitle()
    {
        if (leaving) return;
        leaving = true;
        SceneManager.LoadScene(SceneNames.Title);
    }

    // キーボード：← →（A D）で「もう一度」「タイトルへ」を選び、Enter・Space で押す（パッドは PadButtonNavigator）
    void Update()
    {
        if (leaving || navigator == null || UpdateInputWait() || RulesOverlayView.IsBlockingInput) return;
        Keyboard k = Keyboard.current;
        if (k == null) return;
        Button focused = navigator.Focused;
        if (loopTitleButton != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) navigator.Focus(rematchButton);
        else if (loopTitleButton != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) navigator.Focus(loopTitleButton);
        else if ((k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) && focused != null && focused.interactable)
        {
            RuntimeUi.ClearUiSelection();
            focused.onClick.Invoke();
        }
    }

    // 討伐任務の結果のボタン（画面の左下）：「もう一度」「ボス選択へ」「タイトルへ」
    void SetupRaid(RaidResultInfo raid)
    {
        if (raidTitle != null)
        {
            if (raid.Shogi) raidTitle.text = raid.Cleared ? $"{raid.BossName}戦（{raid.LevelLabel}）　第 {raid.Turns} ターンで討伐" : $"{raid.BossName}戦（{raid.LevelLabel}）　討伐失敗（{raid.Reason}）";
            else raidTitle.text = raid.Cleared ? $"討伐任務：{raid.BossName}　クリアタイム {raid.TimeLabel}" : $"討伐任務：{raid.BossName}　討伐失敗";
        }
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

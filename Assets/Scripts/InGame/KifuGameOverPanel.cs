using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 結果画面（GameOver シーン）の棋譜の部品（Prototype の GameOverScene の「棋譜を保存」）。
//  ・「棋譜を保存（N 手）」… 終わった対局の棋譜（KifuSession.Current）を JSON ファイルに保存する
//  ・「棋譜を読み込んで再生」… 棋譜を選んで、Board シーンで最初から再生する
//  ・直前に棋譜を再生していたら、その結果（全手が一致したか・何手目でずれたか）も出す
//  ・討伐任務の結果なら、ランク・タイム・本日のランキングの画面（RaidResultView）を開く。「もう一度」（同じボス・同じ編成・同じ魔法で
//    対局をやり直す）・「ボス選択へ」・「タイトルへ」は、その演出が終わってから出る。棋譜の枠は「棋譜」のボタンで出す（展示では出さない）
//  ・通常対局（2人で対戦・CPU と対戦）の結果なら、同じ見た目の VersusResultView を開く。ボタンは「もう一度」（同じ設定・同じ編成）・
//    「編成を変える」・「タイトルへ」・「棋譜」。はじめから「もう一度」を選んだ状態にする（Enter・パッドの A で押せる。← → で選ぶ）
//  ・出てすぐは決定を受け付けない（OpenWaitSec。対局の攻撃の A・Space の連打で、結果を見る前に次の対局が始まらないように）。
//    その間はボタンを選んだ印も出さない。マウスのクリックは止めない
// GameOver シーンのヒエラルキーに置く（右下の棋譜の枠）
public class KifuGameOverPanel : MonoBehaviour
{
    [Header("棋譜（画面の右下）")]
    [SerializeField] private TextMeshProUGUI kifuTitle;
    [SerializeField] private Button saveButton;
    [SerializeField] private Button replayButton;
    [SerializeField] private TextMeshProUGUI messageText;

    [Header("シーンの「再戦する」ボタン（使わないので隠す。未設定なら、シーンの RematchButton を名前で探す）")]
    [SerializeField] private Button rematchButton;

    const float OpenWaitSec = 1f;    // 結果画面が出てから、決定を受け付けるまでの秒数
    const float MashWaitSec = 0.5f;  // その間に決定を押したら、最後に押してからこの秒数は待つ（連打が止まるまで受け付けない）

    PadButtonNavigator navigator;
    Button firstButton;       // 受け付け始めたときに選んでおくボタン
    float inputWait = OpenWaitSec; // 決定を受け付けるまでの残り秒数（0 以下なら受け付けている）
    bool leaving;
    ResultView view;          // 結果の画面（討伐任務は RaidResultView・通常対局は VersusResultView）
    Button painted;           // 選んだ色にしているボタン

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
            if (leaving) return;
            SetMessage(ReplayFromFile());
            leaving = SceneTransition.IsLeaving; // 始められたら、暗転の間にほかのボタンを受け付けない
            RuntimeUi.ClearUiSelection();
        });
        if (messageText != null) messageText.text = KifuSession.LastReplayResult ?? "";

        if (rematchButton == null)
        {
            GameObject found = GameObject.Find("RematchButton");
            if (found != null) rematchButton = found.GetComponent<Button>();
        }
        if (GameResult.Raid != null) SetupRaid(GameResult.Raid);
        else SetupVersus();
    }

    // ------------------------------------------------------------
    //  結果の画面とボタン
    // ------------------------------------------------------------

    // 通常対局の結果：同じ設定（MatchSetup・DeckTransferManager に残っている対戦モード・編成・相手）でもう一局・編成から・タイトルへ
    void SetupVersus()
    {
        GameObject kifuBox = HideSceneParts();
        view = VersusResultView.Open(KifuSession.Current, "▶ もう一度", "編成を変える", "タイトルへ", "棋譜");
        view.Buttons[0].onClick.AddListener(Rematch);
        view.Buttons[1].onClick.AddListener(() => Leave(SceneNames.Organization));
        view.Buttons[2].onClick.AddListener(() => Leave(SceneNames.Title));
        AddKifuToggle(view.Buttons[3], kifuBox);
        if (KifuSession.LastReplayResult != null) kifuBox.SetActive(true); // 棋譜の再生のあと：再生の結果の文を見せる
        BeginButtons(view.Buttons[0]);
    }

    // シーンの「再戦する」のボタンと棋譜の枠を隠す。戻り値：棋譜の枠
    GameObject HideSceneParts()
    {
        if (rematchButton != null) rematchButton.gameObject.SetActive(false);
        GameObject kifuBox = saveButton.transform.parent.gameObject;
        kifuBox.SetActive(false);
        return kifuBox;
    }

    // 棋譜：保存・再生の枠を、画面の右下に出す（もう一度押すと閉じる）
    static void AddKifuToggle(Button button, GameObject kifuBox)
    {
        button.onClick.AddListener(() =>
        {
            kifuBox.SetActive(!kifuBox.activeSelf);
            RuntimeUi.ClearUiSelection();
        });
    }

    void BeginButtons(Button first)
    {
        firstButton = first;
        navigator.FirstFocus = () => firstButton;
        inputWait = MashWaitSec; // ボタンが出てからも、連打が止まるまでは受け付けない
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

    // 同じ設定（MatchSetup・DeckTransferManager に残っている対戦モード・編成・相手）でもう一局
    void Rematch()
    {
        if (leaving) return;
        leaving = true;
        MatchSetup.Seed = null; // 乱数は新しくする
        GameResult.Winner = null;
        GameResult.IsDraw = false;
        GameResult.Raid = null;
        SceneTransition.Load(SceneNames.Match);
    }

    // キーボード：← →（A D）で選び、Enter・Space で押す（パッドは PadButtonNavigator）
    void Update()
    {
        if (leaving || navigator == null || view == null || !view.Ready) return;
        if (UpdateInputWait() || RulesOverlayView.IsBlockingInput) return;
        Keyboard k = Keyboard.current;
        UpdateButtons(k);
        if (k == null) return;
        Button focused = navigator.Focused;
        if ((k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame) && focused != null && focused.interactable)
        {
            RuntimeUi.ClearUiSelection();
            focused.onClick.Invoke();
        }
    }

    // ------------------------------------------------------------
    //  討伐任務の結果（RaidResultView）
    // ------------------------------------------------------------

    // ランク・タイム・ランキングの画面を開いて、ボタンに動きを付ける（押せるようになるのは演出のあと）
    void SetupRaid(RaidResultInfo raid)
    {
        bool useKifu = !ExhibitionConfig.RaidOnly; // 展示では棋譜を使わない
        GameObject kifuBox = HideSceneParts();
        view = useKifu
            ? RaidResultView.Open(raid, "▶ もう一度", "ボス選択へ", "タイトルへ", "棋譜")
            : RaidResultView.Open(raid, "▶ もう一度", "ボス選択へ", "タイトルへ");

        Button again = view.Buttons[0];
        // もう一度：同じボス・同じ編成・同じ魔法（MatchSetup と DeckTransferManager に残っている）。棋譜の再生で来たなど、設定が残っていなければ押せない
        again.interactable = MatchSetup.IsBossRaid && MatchSetup.Boss != null && MatchSetup.Boss.GroupId == raid.BossId && (raid.Shogi || MatchSetup.Boss.Level == raid.Level) && MatchSetup.Formation != null;
        again.onClick.AddListener(() => Leave(SceneNames.Match));
        view.Buttons[1].onClick.AddListener(() => Leave(SceneNames.BossSelect));
        view.Buttons[2].onClick.AddListener(() => Leave(SceneNames.Title));
        if (useKifu) AddKifuToggle(view.Buttons[3], kifuBox);
        BeginButtons(again.interactable ? again : view.Buttons[1]);
    }

    // キーボード：← →（A D）でボタンを選ぶ。選んでいるボタンは黄色にする
    void UpdateButtons(Keyboard k)
    {
        Button[] buttons = view.Buttons;
        int step = k == null ? 0
            : k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame ? -1
            : k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame ? 1 : 0;
        if (step != 0)
        {
            int i = System.Array.IndexOf(buttons, navigator.Focused);
            for (int n = 0; n < buttons.Length; n++)
            {
                i = (i + step + buttons.Length) % buttons.Length;
                if (buttons[i].interactable) break;
            }
            navigator.Focus(buttons[i]);
        }
        if (painted == navigator.Focused) return;
        painted = navigator.Focused;
        foreach (Button b in buttons) RuntimeUi.PaintChoice(b, b == painted, b == painted);
    }

    void Leave(string scene)
    {
        if (leaving) return;
        leaving = true;
        SceneTransition.Load(scene);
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
        SceneTransition.Load(SceneNames.Match);
        return null;
    }
}

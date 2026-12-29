using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using DG.Tweening;
using TMPro;

// 棋譜メニュー（Prototype の src/ui/kifuMenu.js）と、棋譜の再生中の表示（Game.js の refreshReplayHud）。
//
//  ・画面の左下（「ルール」ボタンの上）に「棋譜 [K]」ボタン。押す（K キー）と、対局の上にメニューを重ねて開く
//      この対局の棋譜を保存（.json）／棋譜を読み込んで再生／棋譜を読み込んで早送り再生（4倍速）／
//      今の局面を書き出す（.json）／局面を読み込んで続きから指す／閉じる
//  ・閉じる：K・Esc・Space・「閉じる」ボタン・枠の外をクリック。開いている間は対局の操作を受け付けない（IsBlockingInput）。
//    棋譜の再生も、開いている間は止まる
//  ・展示の「討伐任務だけ」（ExhibitionConfig.RaidOnly）では使わない：ボタンを出さず、K キーでも開かない
//  ・再生中は画面の上に「棋譜の再生中 N / M 手」と速さ・「再生を止める」ボタン。終わったら結果を数秒出す
// 中身の処理は GameSystem.Kifu.cs。部品は Board シーンに置いてある（KifuMenu の子）
// GameSystem.Start（対局の準備）のあとに Start を呼ぶ（錬成できる駒・対局の状態を読むので）
[DefaultExecutionOrder(100)]
public class KifuMenuView : MonoBehaviour
{
    // 棋譜の戦闘型の注記（合戦将棋型なら「（合戦将棋型）」。本将棋型は ""）
    public static string KifuRulesetNote(KifuFile k)
    {
        BattleRuleset r = k != null && k.config != null ? k.config.Ruleset : null;
        // 討伐任務の棋譜は、ボスの名前も出す
        if (k != null && k.config != null && k.config.mode == GameModes.BossRaid.Id)
        {
            BossDef boss = BossDefs.ById(k.config.boss);
            return $"（討伐任務：{(boss != null ? boss.Name : k.config.boss)}）";
        }
        return r != null && r.Realtime ? $"（{r.Name}）" : "";
    }

    [SerializeField] private GameSystem gameSystem;
    [SerializeField] private Key toggleKey = Key.K;

    // シーンの部品（KifuButtonCanvas（並び順 60：カットインより奥）・KifuOverlayCanvas（1000：いちばん手前）・KifuHudCanvas（450））
    [Header("「棋譜」ボタン")]
    [SerializeField] private Button kifuButton;
    public RectTransform ButtonRect => (RectTransform)kifuButton.transform; // 画面の左下のボタン（RaidLoadoutView が場所を詰めるのに使う）
    [SerializeField] private TextMeshProUGUI kifuButtonLabel;

    [Header("メニュー（開いている間だけ出す）")]
    [SerializeField] private Canvas overlayCanvas;
    [SerializeField] private CanvasGroup overlayGroup;
    [SerializeField] private Button dimButton;        // 暗幕（クリックで閉じる）
    [SerializeField] private TextMeshProUGUI infoText;
    [SerializeField] private TextMeshProUGUI messageText;
    [SerializeField] private Button saveButton;
    [SerializeField] private Button replayButton;
    [SerializeField] private Button fastButton;
    [SerializeField] private TextMeshProUGUI fastLabel;
    [SerializeField] private Button exportButton;
    [SerializeField] private Button importButton;
    [SerializeField] private Button closeButton;
    [SerializeField] private TextMeshProUGUI closeLabel;

    [Header("再生中の表示・結果")]
    [SerializeField] private RectTransform replayBar;
    [SerializeField] private TextMeshProUGUI replayText;
    [SerializeField] private Button stopButton;
    [SerializeField] private Button toastButton;
    [SerializeField] private Image toastImage;
    [SerializeField] private TextMeshProUGUI toastText;

    private static KifuMenuView active;

    // 開いている間（と閉じた直後の 1 フレーム）は対局の操作を止める（RulesOverlayView と同じ）
    public static bool IsBlockingInput
    {
        get
        {
            if (active == null) return false;
            return active.isOpen || Time.frameCount <= active.closedFrame + 1;
        }
    }

    public static bool IsOpenAny => active != null && active.isOpen;

    private float toastUntil;

    private bool isOpen;
    private int closedFrame = -10;

    void Awake()
    {
        active = this;
    }

    void Start()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        RuntimeUi.EnsureEventSystem();

        // ボタンの文言（キーと倍速は設定から）と押したとき
        // パッドに棋譜メニューを開くボタンはない（閉じるのは B）。ふだんは Xbox のコントローラーの名前で出す（PadInput.AlwaysPadLabels）
        kifuButtonLabel.text = PadInput.ShowPadLabels ? "棋譜" : $"棋譜  [{toggleKey}]";
        closeLabel.text = PadInput.ShowPadLabels ? $"閉じる  [{PadInput.Name(PadInput.Button.B)}]" : $"閉じる  [{toggleKey}]";
        fastLabel.text = $"棋譜を読み込んで早送り再生（{GameSystem.ReplayFastSpeed:0}倍速）";
        kifuButton.onClick.AddListener(Toggle);
        dimButton.onClick.AddListener(Close);
        closeButton.onClick.AddListener(Close);
        saveButton.onClick.AddListener(OnSave);
        replayButton.onClick.AddListener(() => OnReplay(1f));
        fastButton.onClick.AddListener(() => OnReplay(GameSystem.ReplayFastSpeed));
        exportButton.onClick.AddListener(OnExport);
        importButton.onClick.AddListener(OnImport);
        stopButton.onClick.AddListener(() =>
        {
            if (gameSystem != null) gameSystem.StopReplay();
            RuntimeUi.ClearUiSelection();
        });
        toastButton.onClick.AddListener(() => { toastButton.gameObject.SetActive(false); RuntimeUi.ClearUiSelection(); });
        if (ExhibitionConfig.RaidOnly) kifuButton.gameObject.SetActive(false); // 展示では棋譜を使わない（Open も開かない）

        overlayCanvas.gameObject.SetActive(false);
        replayBar.gameObject.SetActive(false);
        toastButton.gameObject.SetActive(false);
        if (gameSystem != null)
        {
            gameSystem.ReplayEnded += OnReplayEnded;
            gameSystem.StateImported += OnStateImported;
        }
    }

    void OnDestroy()
    {
        if (active == this) active = null;
        if (gameSystem != null)
        {
            gameSystem.ReplayEnded -= OnReplayEnded;
            gameSystem.StateImported -= OnStateImported;
        }
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && overlayCanvas != null)
        {
            if (!isOpen)
            {
                // 合戦将棋型の 2人で対戦では、K は後手の錬成メニューのキーなので、棋譜は左下のボタンだけで開く
                bool keyTaken = gameSystem != null && gameSystem.SplitsHud;
                if (keyboard[toggleKey].wasPressedThisFrame && !keyTaken && !RulesOverlayView.IsBlockingInput) Open();
            }
            else if (keyboard[toggleKey].wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame)
            {
                Close();
            }
        }
        // パッド：開いている棋譜メニューは B で閉じる（開くのは左下の「棋譜」ボタン・K キー）
        if (isOpen && overlayCanvas != null && PadInput.Pressed(PadInput.Button.B)) Close();
        UpdateHud();
    }

    // ------------------------------------------------------------
    //  開く・閉じる
    // ------------------------------------------------------------
    public void Toggle()
    {
        if (isOpen) Close();
        else Open();
    }

    public void Open()
    {
        if (isOpen || overlayCanvas == null || gameSystem == null || ExhibitionConfig.RaidOnly) return;
        isOpen = true;
        overlayCanvas.gameObject.SetActive(true);
        messageText.text = "";
        Refresh();
        overlayGroup.DOKill();
        overlayGroup.alpha = 0f;
        overlayGroup.DOFade(1f, 0.2f).SetUpdate(true).SetLink(overlayCanvas.gameObject);
        RuntimeUi.ClearUiSelection();
    }

    public void Close()
    {
        if (!isOpen) return;
        isOpen = false;
        closedFrame = Time.frameCount;
        overlayGroup.DOKill();
        overlayGroup.DOFade(0f, 0.15f).SetUpdate(true).SetLink(overlayCanvas.gameObject)
            .OnComplete(() => { if (!isOpen) overlayCanvas.gameObject.SetActive(false); });
        RuntimeUi.ClearUiSelection();
    }

    // ボタンの押せる／押せないと説明を、今の対局に合わせる
    void Refresh()
    {
        string saveReason;
        bool canSave = gameSystem.CanSaveKifu(out saveReason);
        KifuFile k = gameSystem.Kifu;
        string head = k != null ? $"この対局：{k.Count} 手{KifuRulesetNote(k)}" : (KifuSession.NoKifuReason ?? "この対局は棋譜を記録していません");
        if (k != null && !canSave && saveReason != null) head += $"（{saveReason}）";
        if (k != null && k.debugEdited) head += "\n<color=#ff8a80>デバッグキーでマスを変えたので、この棋譜は再生しても同じ盤面になりません</color>";

        infoText.text = head + "\n" +
            "<size=85%><color=#bdbdbd>棋譜には、両者の魔法スキルの編成・乱数のシード・すべての行動が入ります。\n" +
            "読み込んだ棋譜は最初から再生し、終わるとその局面から続けて指せます（続きも同じ棋譜に記録）。\n" +
            "局面の書き出しは今の盤面だけを保存し、読み込むとそこから続けて指せます（棋譜は記録しません）。</color></size>";

        bool idle = !gameSystem.IsReplaying;
        string exportReason;
        saveButton.interactable = canSave;
        replayButton.interactable = idle;
        fastButton.interactable = idle;
        exportButton.interactable = gameSystem.CanExportState(out exportReason);
        importButton.interactable = idle;
    }

    void ShowMessage(string message)
    {
        messageText.text = message ?? "";
        Refresh();
        RuntimeUi.ClearUiSelection();
    }

    // 読み込んで再生は、成功するとシーンを読み込み直す（このメニューも消える）。局面の読み込みはその場で盤を作り直す
    void OnSave() => ShowMessage(gameSystem.SaveKifu());
    void OnReplay(float speed) => ShowMessage(gameSystem.LoadKifuAndReplay(speed));
    void OnExport() => ShowMessage(gameSystem.SaveState());
    void OnImport() => ShowMessage(gameSystem.LoadState());

    // ------------------------------------------------------------
    //  再生中の表示・結果
    // ------------------------------------------------------------
    void UpdateHud()
    {
        if (gameSystem == null || replayBar == null) return;
        GameSystem.ReplayProgress r = gameSystem.Replay;
        bool show = r != null;
        if (replayBar.gameObject.activeSelf != show) replayBar.gameObject.SetActive(show);
        if (show)
        {
            string speed = r.Speed > 1f ? $"（{r.Speed:0}倍速）" : "（等速）";
            string note = r.DebugEdited ? "<color=#ff8a80>デバッグキーで変えた棋譜（ずれることがある）</color>" : "<color=#bdbdbd>操作はできません</color>";
            replayText.text = $"棋譜の再生中　{r.Played} / {r.Total} 手{speed}　<size=75%>{note}</size>";
        }
        if (toastButton != null && toastButton.gameObject.activeSelf && Time.unscaledTime > toastUntil) toastButton.gameObject.SetActive(false);
    }

    void OnReplayEnded(GameSystem.ReplayResult result)
    {
        ShowToast(result.Message, result.Ok || result.Stopped ? RuntimeUi.Hex(0x1b5e20) : RuntimeUi.Hex(0xb71c1c));
    }

    void OnStateImported()
    {
        if (MatchSetup.IsTutorial) return; // チュートリアルは、課題ごとに局面を並べ直すだけなので知らせない
        ShowToast("局面を読み込んだ。この局面から続けて指せる（棋譜は記録しない）", RuntimeUi.Hex(0x1b5e20));
    }

    void ShowToast(string message, Color color)
    {
        if (toastButton == null) return;
        toastImage.color = RuntimeUi.WithAlpha(color, 0.95f);
        toastText.text = message;
        toastButton.gameObject.SetActive(true);
        toastUntil = Time.unscaledTime + 8f;
    }

}

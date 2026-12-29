using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// 合戦将棋型の HUD。
//  ・左の列のいちばん上：戦闘型と経過時間・「一時停止 [Esc]」ボタン（合戦将棋型の 2人で対戦は、列が埋まっているので右下）
//  ・討伐任務：エナジーのゲージを盤の下の帯の右半分に出す（左半分は王将の HP・盤の上の帯はボスの HP。BossView）。
//    プレイヤーのパネル（席の最後の案内文）は、右の列の錬成駒の一覧の下（raidSeatSlot）に出す。通常対局の両者のパネルは RaidLoadoutView（MatchSeatPanel）が出す
//  ・止めている間（一時停止・ルール説明を開いている・ウィンドウが非アクティブ）は画面を暗くして理由を出す。
//    一時停止のときは「対局に戻る」「ルール説明」「モード選択に戻る」のメニュー（PauseMenuView）も出す
// 部品は Board シーンに置いてある（RealtimeHud の子の RealtimeHudCanvas。ふだんは隠してあり、合戦将棋型の対局で GameSystem が Begin で出す）
public class RealtimeHudView : MonoBehaviour
{
    [SerializeField] private GameSystem gameSystem;

    // 席のパネルの部品
    [System.Serializable]
    private class SeatParts
    {
        public RectTransform rect;
        public Outline line;
        public TextMeshProUGUI header;
        public TextMeshProUGUI body;
        public TextMeshProUGUI status;
    }

    [Header("シーンの部品（RealtimeHudCanvas。並び順 55：ルールのボタン（60）・カットイン（500）より奥）")]
    [SerializeField] private Canvas canvas;
    [SerializeField] private TextMeshProUGUI clockText;
    [SerializeField] private Button pauseButton;
    [SerializeField] private TextMeshProUGUI pauseLabel;
    [SerializeField] private SeatParts sentePanel;   // 討伐任務のプレイヤーのパネル（通常対局では隠す）
    [SerializeField] private SeatParts gotePanel;    // 以前の後手のパネル（使わない。隠す）
    [SerializeField] private GameObject pauseOverlay; // 止めている間の暗幕（クリックは通す）
    [SerializeField] private TextMeshProUGUI pauseText;

    [Header("討伐任務：先手（プレイヤー）の席のパネルの置き場所（右の列の錬成駒の一覧の下。RaidHud の RaidSeatSlot）")]
    [SerializeField] private RectTransform raidSeatSlot;

    private static readonly Color SenteColor = new Color(0x2f / 255f, 0x7b / 255f, 1f, 1f);   // 陣営オーラと同じ青

    private class SeatPanel
    {
        public PlayerType Owner;
        public Outline Line;
        public TextMeshProUGUI Header;
        public TextMeshProUGUI Body;
        public TextMeshProUGUI Status;
        public EnergyGaugeView Gauge; // エナジー（盤の下の帯）

        // 前回の表示に使った値（同じなら文字列を作り直さない・Outline を書き直さない）
        public bool Shown;            // 一度でも書いたか
        public bool Focus;            // 枠（Outline）：操作中の席か
        public string State;          // 見出し：状態の文言（「（CPU）」など。どれも固定の文字列）
        public int AllyLevel;         // 本文：味方の CPU の強さ（いなければ -1）
        public string StatusRaw;      // 案内文：LocalizeKeys に渡す前の文字列
        public SeatKeys StatusKeys;   // 案内文：LocalizeKeys に渡したキー
        public bool StatusPad;        // 案内文：パッドのボタン名で出したか
    }

    private bool begun;
    private SeatPanel seat; // 討伐任務のプレイヤーのパネル（通常対局では null）
    private float nextRefresh = 0f;
    private string shownPauseReason; // 一時停止の理由（前回の表示）。null なら一時停止のメニューの見出し
    private bool pauseTextShown;
    public const float PauseTitleY = 195f; // 一時停止のメニュー（PauseMenuView）の上に「一時停止中」を出す高さ

    void Awake()
    {
        if (gameSystem == null) gameSystem = FindAnyObjectByType<GameSystem>();
        canvas.gameObject.SetActive(false);
    }

    // 合戦将棋型の対局が始まった（GameSystem.StartRealtime から呼ぶ）：HUD を出す
    public void Begin()
    {
        if (begun || gameSystem == null || !gameSystem.IsRealtime) return;
        begun = true;
        pauseButton.onClick.AddListener(() => gameSystem.TogglePause());
        gotePanel.rect.gameObject.SetActive(false);
        sentePanel.rect.gameObject.SetActive(gameSystem.IsRaid);
        if (gameSystem.IsRaid)
        {
            if (raidSeatSlot != null) PlaceForRaid(sentePanel, raidSeatSlot);
            seat = NewSeat(PlayerType.Player1, sentePanel);
            seat.Gauge = HudBar.AddGauge(HudBar.Create("EnergyBar", canvas.transform, false, true), PlayerType.Player1, sentePanel.header.font, false);
        }
        PlaceClock(gameSystem.SplitsHud);
        pauseOverlay.SetActive(false);
        PauseMenuView.Create(gameSystem, transform);
        canvas.gameObject.SetActive(true);
        nextRefresh = 0f; // 中身は次の Update で書く（対局の準備の途中で呼ばれるので）
    }

    public const float ClockHeight = 58f; // 経過時間の欄の高さ（左の列の部品はこの下から並ぶ。RaidLoadoutView）

    // 経過時間と「一時停止」のボタンを、列の幅の欄にして、左の列のいちばん上（bottomRight なら画面の右下）に置く。
    // 画面の上の真ん中は、相手の HP・エナジーの帯が使う
    void PlaceClock(bool bottomRight)
    {
        RectTransform bar = (RectTransform)clockText.transform.parent;
        RuntimeUi.Place(bar, bottomRight ? new Vector2(1f, 0f) : new Vector2(0f, 1f), new Vector2(16f, 16f), new Vector2(358f, ClockHeight));
        RectTransform button = (RectTransform)pauseButton.transform;
        button.sizeDelta = new Vector2(176f, button.sizeDelta.y);
        RuntimeUi.Stretch(pauseLabel.rectTransform, new Vector2(8f, 0f), new Vector2(-8f, 0f));
        pauseLabel.textWrappingMode = TextWrappingModes.NoWrap;
        pauseLabel.enableAutoSizing = true;
        pauseLabel.fontSizeMin = 12f;
        pauseLabel.fontSizeMax = 22f;
        RuntimeUi.Stretch(clockText.rectTransform, new Vector2(12f, 0f), new Vector2(-190f, 0f));
        clockText.alignment = TextAlignmentOptions.Center;
        clockText.enableAutoSizing = true;
        clockText.fontSizeMin = 14f;
        clockText.fontSizeMax = 26f;
        clockText.lineSpacing = -20f;
    }

    // 討伐任務：席のパネルを slot（右の列の錬成駒の一覧と錬成駒の説明欄の間）に置き、狭い幅に合わせて中の文字を詰める。
    // 左の列は経過時間・魔法の一覧・魔法の説明欄で埋まっているので、重ならないように右の列へ移す
    static void PlaceForRaid(SeatParts parts, RectTransform slot)
    {
        RectTransform rt = parts.rect;
        rt.anchorMin = slot.anchorMin;
        rt.anchorMax = slot.anchorMax;
        rt.pivot = slot.pivot;
        rt.anchoredPosition = slot.anchoredPosition;
        rt.sizeDelta = slot.sizeDelta;
        float h = slot.sizeDelta.y;
        const float statusHeight = 104f; // メニューの案内（選んでいるもの＋操作の 1 行）が 4 行まで入る（長ければ字を縮める）
        const float bodyTop = 38f; // 本文は 1 行（味方の CPU の説明）
        PlaceTop(parts.header.rectTransform, 5f, 28f);
        PlaceTop(parts.body.rectTransform, bodyTop, h - bodyTop - statusHeight - 8f);
        PlaceTop(parts.status.rectTransform, h - statusHeight - 6f, statusHeight);
        parts.header.enableAutoSizing = true; // 「☗ プレイヤー（相手の時間停止中は動けない）」が 1 行に入るように縮める
        parts.header.fontSizeMin = 15f;
        parts.header.fontSizeMax = 22f;
        parts.body.fontSize = 16f;
        parts.status.enableAutoSizing = true; // 長い案内は「…」で切らずに縮める
        parts.status.fontSizeMin = 12f;
        parts.status.fontSizeMax = 20f;
    }

    // 上の辺から top の位置に高さ height で置く（左右は親いっぱいのまま）
    static void PlaceTop(RectTransform t, float top, float height)
    {
        t.anchoredPosition = new Vector2(t.anchoredPosition.x, -top);
        t.sizeDelta = new Vector2(t.sizeDelta.x, height);
    }

    static SeatPanel NewSeat(PlayerType owner, SeatParts parts)
    {
        return new SeatPanel { Owner = owner, Line = parts.line, Header = parts.header, Body = parts.body, Status = parts.status };
    }

    void Update()
    {
        if (!begun || gameSystem == null) return;

        // マウスで押したボタンが選ばれたままだと、後手の決定（Enter）でもう一度押されるので外す
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        bool paused = gameSystem.IsRealtimePaused && gameSystem.IsInTurn && gameSystem.PauseReason.Length > 0 // 再開した直後の 1 フレーム（理由なし）は出さない
            && !(gameSystem.IsUserPaused && gameSystem.IsShowingOpening); // 対局開始の演出の途中は、PauseMenuView が暗幕と文字を出す
        if (pauseOverlay.activeSelf != paused) pauseOverlay.SetActive(paused);
        if (paused)
        {
            // 理由が前回と同じなら文字列を作り直さない
            string reason = gameSystem.IsUserPaused || RulesOverlayView.IsBlockingInput ? null : gameSystem.PauseReason;
            if (!pauseTextShown || reason != shownPauseReason)
            {
                pauseTextShown = true;
                shownPauseReason = reason;
                pauseText.text = reason == null ? "一時停止中" : $"一時停止中\n<size=40%>{reason}</size>";
                pauseText.rectTransform.anchoredPosition = new Vector2(0f, reason == null ? PauseTitleY : 0f);
            }
        }
        // パッドは Menu で止める・再開する（RulesOverlayView が読む）
        bool pad = PadInput.ShowPadLabels;
        pauseLabel.text = gameSystem.IsUserPaused ? (pad ? "再開  [Menu]" : "再開  [Esc]") : (pad ? "一時停止  [Menu]" : "一時停止  [Esc]");

        if (Time.unscaledTime >= nextRefresh)
        {
            nextRefresh = Time.unscaledTime + 0.1f;
            Refresh();
        }
    }

    void Refresh()
    {
        if (gameSystem.Match == null) return;
        clockText.text = $"<size=65%>{gameSystem.Policy.Ruleset.Name}</size>\n{gameSystem.Policy.ElapsedLabel}";
        if (seat != null) RefreshSeat(seat);
    }

    // 0.1 秒ごと。文字列は、元になる値が前回と変わったときだけ作る。比べる値：
    //  枠（Outline）：FocusSide がこの席か
    //  見出し：状態の文言（棋譜の再生／CPU／操作中／相手の時間停止中。どれも固定の文字列。名前は対局中に変わらない）
    //  ゲージ：エナジー（同じ値なら EnergyGaugeView が何もしない）
    //  本文：味方の CPU の強さ
    //  案内文：SeatStatus の文字列・キー（SeatKeys の参照）
    void RefreshSeat(SeatPanel p)
    {
        PlayerType owner = p.Owner;
        bool focus = gameSystem.FocusSide == owner;
        bool first = !p.Shown;
        p.Shown = true;
        if (first || focus != p.Focus)
        {
            // Outline は値を書くたびに頂点を作り直すので、変わったときだけ書く
            p.Focus = focus;
            p.Line.effectColor = focus ? Color.Lerp(SenteColor, Color.white, 0.35f) : WithAlpha(SenteColor, 0.45f);
            p.Line.effectDistance = focus ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
        }

        SeatKeys k = gameSystem.KeysOf(owner);
        IRealtimeSeatController ctrl = gameSystem.SeatController(owner);
        bool cpu = ctrl != null;
        p.Gauge.Show(gameSystem.Match.Energy.Get(owner), gameSystem.Match.Energy.Max);
        string state = ctrl is RealtimeReplayController ? "（棋譜の再生）" : cpu ? "（CPU）" : focus ? "（操作中）" : "";
        TimeStopState ts = gameSystem.TimeStop;
        if (ts != null && ts.Owner != owner) state = "（相手の時間停止中は動けない）";
        if (first || state != p.State)
        {
            p.State = state;
            p.Header.text = "☗ プレイヤー" + state;
        }

        // 操作は右の列の操作方法の欄に、魔法は左の列の一覧に出す（RaidLoadoutView）
        CpuPlayer ally = cpu ? null : gameSystem.AllyCpuOf(owner);
        int allyLevel = ally != null ? ally.Level : -1;
        if (first || allyLevel != p.AllyLevel)
        {
            p.AllyLevel = allyLevel;
            p.Body.text = ally != null ? "<size=85%>ほかの駒は自動で戦う</size>" : "";
        }

        string status = gameSystem.SeatStatus(owner);
        if (first || status != p.StatusRaw || k != p.StatusKeys || k.ShowsPad != p.StatusPad)
        {
            p.StatusRaw = status;
            p.StatusKeys = k;
            p.StatusPad = k.ShowsPad;
            p.Status.text = OrEmpty(GameSystem.LocalizeKeys(status, k));
        }
    }

    static string OrEmpty(string text)
    {
        return string.IsNullOrEmpty(text) ? "" : text;
    }

    static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }
}

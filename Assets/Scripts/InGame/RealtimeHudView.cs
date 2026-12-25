using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

// 合戦将棋型の HUD（Prototype の Game.js のヘッダーの経過時間・「一時停止」ボタン・両者の PlayerPanel）。
//  ・画面の上：戦闘型と経過時間・「一時停止 [Esc]」ボタン
//  ・画面の左：先手（下）・後手（上）の席のパネル。キーの割り当て・魔法（キーとコスト。今使えない魔法は暗い）・その席の最後の案内文。
//    操作中の席（スキルボタン・錬成ボタンが指す席）は枠が明るくなる
//  ・止めている間（一時停止・ルール説明を開いている・ウィンドウが非アクティブ）は画面を暗くして理由を出す。
//    一時停止のときは「対局に戻る」「ルール説明」「モード選択に戻る」のメニュー（PauseMenuView）も出す
//  ・エナジーは画面の右の両者のゲージ（PointManager。本将棋型と同じ）に出す。討伐任務では隠れるので、席のパネルにゲージ（EnergyGaugeView）を置く
//  ・討伐任務は先手（プレイヤー）の席のパネルだけ。右の列の錬成駒の一覧の下（raidSeatSlot）へ移し、魔法は並べない
//    （左の列はボスのパネル（BossView）・魔法の一覧と説明欄（RaidLoadoutView））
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
    [SerializeField] private SeatParts sentePanel;   // 先手（左下）
    [SerializeField] private SeatParts gotePanel;    // 後手（左上）
    [SerializeField] private GameObject pauseOverlay; // 止めている間の暗幕（クリックは通す）
    [SerializeField] private TextMeshProUGUI pauseText;

    [Header("討伐任務：先手（プレイヤー）の席のパネルの置き場所（右の列の錬成駒の一覧の下。RaidHud の RaidSeatSlot）")]
    [SerializeField] private RectTransform raidSeatSlot;

    private static readonly Color SenteColor = new Color(0x2f / 255f, 0x7b / 255f, 1f, 1f);   // 陣営オーラと同じ青
    private static readonly Color GoteColor = new Color(1f, 0x2a / 255f, 0x4a / 255f, 1f);     // 陣営オーラと同じ赤

    // 本文の元になる値（文字列を作らずに前回と比べるため）
    private struct BodyInputs
    {
        public SeatKeys Keys;         // キー（キー案内・魔法のキー）
        public SkillDeck Deck;        // 編成
        public int SkillCount;        // 編成の魔法の数
        public int SkillsHash;        // 編成の魔法（の参照）
        public int Ctrl;              // 席の操作：0 人・1 CPU（RealtimeCpuPacer）・2 それ以外の自動の席（棋譜の再生など）
        public int CpuLevel;          // CPU の強さ
        public int CpuInterval;       // CPU の動く間隔（tick）
        public bool Thinking;         // CPU が考え中か
        public int AllyLevel;         // 人の席の味方の CPU の強さ（王将だけ操作。いなければ -1）
        public long SkillStates;      // 魔法ごとに 3 ビット：使えるか・超常魔法の使用済み・解放済み
        public bool Overflow;         // 魔法が多すぎて SkillStates に入りきらない（毎回作り直す）
        public bool Pad;              // キーの名前をパッドのボタン名で出すか（SeatKeys.ShowsPad）

        public bool SameAs(in BodyInputs o)
        {
            return !Overflow && !o.Overflow && Keys == o.Keys && Deck == o.Deck && SkillCount == o.SkillCount && SkillsHash == o.SkillsHash
                && Ctrl == o.Ctrl && CpuLevel == o.CpuLevel && CpuInterval == o.CpuInterval && Thinking == o.Thinking && AllyLevel == o.AllyLevel && SkillStates == o.SkillStates
                && Pad == o.Pad;
        }
    }

    private class SeatPanel
    {
        public PlayerType Owner;
        public RectTransform Rect;
        public Outline Line;
        public TextMeshProUGUI Header;
        public TextMeshProUGUI Body;
        public TextMeshProUGUI Status;
        public EnergyGaugeView Gauge; // エナジー（討伐任務だけ。見出しのすぐ下。ほかは null）

        // 前回の表示に使った値（同じなら文字列を作り直さない・Outline を書き直さない）
        public bool Shown;            // 一度でも書いたか
        public bool Focus;            // 枠（Outline）：操作中の席か
        public string State;          // 見出し：状態の文言（「（CPU）」など。どれも固定の文字列）
        public BodyInputs BodyShown;      // 本文：前回の元の値
        public string StatusRaw;      // 案内文：LocalizeKeys に渡す前の文字列
        public SeatKeys StatusKeys;   // 案内文：LocalizeKeys に渡したキー
        public bool StatusPad;        // 案内文：パッドのボタン名で出したか
        public SeatKeys GuideKeys;    // キー案内（移動・決定・錬成など）を作ったときのキー
        public bool GuidePad;         // キー案内：パッドのボタン名で作ったか
        public string Guide;          // キー案内（キーごとに固定なので一度だけ作る）
    }

    private bool begun;
    private readonly List<SeatPanel> panels = new List<SeatPanel>();
    private float nextRefresh = 0f;
    private readonly StringBuilder bodyBuilder = new StringBuilder();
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
        // 討伐任務：後手の席はボス（その位置には BossView がボスのパネルを出す）
        gotePanel.rect.gameObject.SetActive(!gameSystem.IsRaid);
        if (!gameSystem.IsRaid) panels.Add(NewSeat(PlayerType.Player2, gotePanel));
        if (gameSystem.IsRaid && raidSeatSlot != null) PlaceForRaid(sentePanel, raidSeatSlot);
        SeatPanel sente = NewSeat(PlayerType.Player1, sentePanel);
        if (gameSystem.IsRaid) sente.Gauge = NewGauge(sentePanel);
        panels.Add(sente);
        pauseOverlay.SetActive(false);
        if (gameSystem.IsTutorial && !gameSystem.IsRaid)
        {
            // チュートリアル（基本対戦）：席のパネルは魔法の一覧と盤に重なるので出さない（操作の案内は TutorialView が出す）
            gotePanel.rect.gameObject.SetActive(false);
            sentePanel.rect.gameObject.SetActive(false);
            panels.Clear();
        }
        PauseMenuView.Create(gameSystem, transform);
        canvas.gameObject.SetActive(true);
        nextRefresh = 0f; // 中身は次の Update で書く（対局の準備の途中で呼ばれるので）
    }

    // 討伐任務：席のパネルを slot（右の列の錬成駒の一覧と錬成駒の説明欄の間）に置き、狭い幅に合わせて中の文字を詰める。
    // 左の列はボスのパネル・魔法の一覧・魔法の説明欄で埋まっているので、重ならないように右の列へ移す
    static void PlaceForRaid(SeatParts parts, RectTransform slot)
    {
        RectTransform rt = parts.rect;
        rt.anchorMin = slot.anchorMin;
        rt.anchorMax = slot.anchorMax;
        rt.pivot = slot.pivot;
        rt.anchoredPosition = slot.anchoredPosition;
        rt.sizeDelta = slot.sizeDelta;
        float h = slot.sizeDelta.y;
        const float statusHeight = 72f; // メニューの案内（選んでいるもの＋操作の 1 行）が 4 行まで入る（長ければ字を縮める）
        const float bodyTop = GaugeTop + GaugeHeight + 6f; // 本文は 2 行（味方の CPU の説明）まで入る
        PlaceTop(parts.header.rectTransform, 5f, 28f);
        PlaceTop(parts.body.rectTransform, bodyTop, h - bodyTop - statusHeight - 8f);
        PlaceTop(parts.status.rectTransform, h - statusHeight - 6f, statusHeight);
        parts.header.enableAutoSizing = true; // 「☗ プレイヤー（相手の時間停止中は動けない）」が 1 行に入るように縮める
        parts.header.fontSizeMin = 15f;
        parts.header.fontSizeMax = 22f;
        parts.body.fontSize = 16f;
        parts.status.enableAutoSizing = true; // 長い案内は「…」で切らずに縮める
        parts.status.fontSizeMin = 12f;
        parts.status.fontSizeMax = 16f;
        parts.status.fontSize = 16f;
    }

    const float GaugeTop = 35f;    // 討伐任務の席のパネルの上の辺からゲージまで（見出しのすぐ下）
    const float GaugeHeight = 22f;

    // 討伐任務の席のパネルのゲージ（左右は見出しと同じ幅）
    static EnergyGaugeView NewGauge(SeatParts parts)
    {
        EnergyGaugeView g = EnergyGaugeView.Create("EnergyGauge", parts.rect, PlayerType.Player1, "エナジー", 19f, parts.header.font);
        RectTransform rt = g.Rect;
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(parts.header.rectTransform.sizeDelta.x, GaugeHeight);
        rt.anchoredPosition = new Vector2(0f, -GaugeTop);
        return g;
    }

    // 上の辺から top の位置に高さ height で置く（左右は親いっぱいのまま）
    static void PlaceTop(RectTransform t, float top, float height)
    {
        t.anchoredPosition = new Vector2(t.anchoredPosition.x, -top);
        t.sizeDelta = new Vector2(t.sizeDelta.x, height);
    }

    static SeatPanel NewSeat(PlayerType owner, SeatParts parts)
    {
        return new SeatPanel { Owner = owner, Rect = parts.rect, Line = parts.line, Header = parts.header, Body = parts.body, Status = parts.status };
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
        clockText.text = gameSystem.Policy.ProgressLabel;
        foreach (SeatPanel p in panels) RefreshSeat(p);
    }

    // 0.1 秒ごと。文字列は、元になる値が前回と変わったときだけ作る。比べる値：
    //  枠（Outline）：FocusSide がこの席か
    //  見出し：状態の文言（棋譜の再生／CPU／操作中／相手の時間停止中。どれも固定の文字列。名前は対局中に変わらない）
    //  ゲージ：エナジー（同じ値なら EnergyGaugeView が何もしない）
    //  本文：BodyInputs（キー（SeatKeys の参照）・編成の魔法・席の操作の種類・CPU の強さと間隔・考え中か・魔法ごとの使える／使用済み／未解放）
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
            Color side = owner == PlayerType.Player1 ? SenteColor : GoteColor;
            p.Line.effectColor = focus ? Color.Lerp(side, Color.white, 0.35f) : WithAlpha(side, 0.45f);
            p.Line.effectDistance = focus ? new Vector2(4f, -4f) : new Vector2(2f, -2f);
        }

        SeatKeys k = gameSystem.KeysOf(owner);
        IRealtimeSeatController ctrl = gameSystem.SeatController(owner);
        bool cpu = ctrl != null;
        if (p.Gauge != null) p.Gauge.Show(gameSystem.Match.Energy.Get(owner), gameSystem.Match.Energy.Max);
        string state = ctrl is RealtimeReplayController ? "（棋譜の再生）" : cpu ? "（CPU）" : focus ? "（操作中）" : "";
        TimeStopState ts = gameSystem.TimeStop;
        if (ts != null && ts.Owner != owner) state = "（相手の時間停止中は動けない）";
        if (first || state != p.State)
        {
            p.State = state;
            string name = gameSystem.IsRaid ? "☗ プレイヤー" : owner == PlayerType.Player1 ? "☗ 先手" : "☖ 後手";
            p.Header.text = name + state;
        }

        SkillDeck deck = gameSystem.GetSkillDeck(owner);
        BodyInputs body = BodyInputsOf(owner, k, ctrl, deck);
        if (first || !body.SameAs(p.BodyShown))
        {
            p.BodyShown = body;
            p.Body.text = BuildBody(p, k, ctrl, deck);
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

    BodyInputs BodyInputsOf(PlayerType owner, SeatKeys k, IRealtimeSeatController ctrl, SkillDeck deck)
    {
        BodyInputs v = new BodyInputs { Keys = k, Deck = deck, SkillsHash = 17, AllyLevel = -1, Pad = k.ShowsPad };
        CpuPlayer ally = ctrl == null ? gameSystem.AllyCpuOf(owner) : null;
        if (ally != null) v.AllyLevel = ally.Level;
        if (ctrl is RealtimeCpuPacer pacer)
        {
            v.Ctrl = 1;
            v.CpuLevel = pacer.Level;
            v.CpuInterval = gameSystem.Policy.CpuIntervalTicks(pacer.Level);
            v.Thinking = pacer.IsThinking;
        }
        else if (ctrl != null)
        {
            v.Ctrl = 2;
        }
        if (deck == null || deck.skills == null) return v;
        v.SkillCount = deck.skills.Count;
        for (int i = 0; i < v.SkillCount; i++)
        {
            SkillDefinition skill = deck.skills[i];
            v.SkillsHash = v.SkillsHash * 31 + (skill != null ? skill.GetHashCode() : 0);
            if (skill == null) continue;
            if (i >= 21)
            {
                v.Overflow = true; // 今の編成は 5 枠まで。入りきらないときは毎回作り直す
                continue;
            }
            int b = gameSystem.CanUseSkill(owner, skill) ? 1 : 0;
            if (skill.rank == SkillRank.Transcendent)
            {
                if (gameSystem.IsTranscendentUsed(owner)) b |= 2;
                if (gameSystem.IsTranscendentUnlocked(owner)) b |= 4;
            }
            v.SkillStates |= (long)b << (i * 3);
        }
        return v;
    }

    string BuildBody(SeatPanel p, SeatKeys k, IRealtimeSeatController ctrl, SkillDeck deck)
    {
        PlayerType owner = p.Owner;
        bool cpu = ctrl != null;
        StringBuilder sb = bodyBuilder;
        sb.Clear();
        if (ctrl is RealtimeCpuPacer pacer)
        {
            // CPU の席：キーの代わりに強さと間隔（Lv0 2.0 秒／Lv1 1.5 秒／Lv2 1.2 秒）
            sb.Append($"<size=85%>{CpuLevels.Label(pacer.Level)}：{MatchPolicy.TicksToSec(gameSystem.Policy.CpuIntervalTicks(pacer.Level)):0.0} 秒ごとに動く{(pacer.IsThinking ? "（考え中）" : "")}</size>\n");
        }
        else if (!cpu)
        {
            if (!gameSystem.IsRaid) sb.Append(KeyGuide(p, k)); // 討伐任務の操作は右の列の操作方法の欄（RaidLoadoutView）に出す
            CpuPlayer ally = gameSystem.AllyCpuOf(owner);
            if (ally != null)
            {
                // 王将だけ操作：王将以外の駒・持ち駒は味方の CPU が動かす（討伐任務は右の列の幅に合わせて短く）
                if (gameSystem.IsRaid) sb.Append("<size=85%>ほかの駒は自動で戦う</size>\n");
                else sb.Append($"<size=85%>王将だけ操作：ほかの駒・持ち駒は味方の CPU（必殺技なし・{CpuLevels.Label(ally.Level)}・{gameSystem.AllyIntervalText(ally.Level)}）が動かす</size>\n");
            }
        }
        // 討伐任務の魔法は左の列の一覧（RaidLoadoutView）に出すので、ここには並べない
        if (!gameSystem.IsRaid && deck != null && deck.skills != null)
        {
            for (int i = 0; i < deck.skills.Count; i++)
            {
                SkillDefinition skill = deck.skills[i];
                if (skill == null) continue;
                string key = cpu ? "" : k.SkillLabel(i);
                bool usable = gameSystem.CanUseSkill(owner, skill);
                string color = usable ? "#FFFFFF" : "#7A7A86";
                string used = skill.rank == SkillRank.Transcendent
                    ? (gameSystem.IsTranscendentUsed(owner) ? "（使用済み）" : gameSystem.IsTranscendentUnlocked(owner) ? "" : "（未解放）")
                    : "";
                sb.Append($"<color={color}>{(key.Length > 0 ? $"[{key}] " : "")}{skill.skillName} {skill.cost}{used}</color>  ");
                if (i % 3 == 2) sb.Append('\n');
            }
        }
        return sb.ToString().TrimEnd();
    }

    // キー案内（移動・決定・取消・持ち駒・必殺技・狙撃・向き・解除・錬成）。キーごとに固定なので、キーが変わったときだけ作る
    string KeyGuide(SeatPanel p, SeatKeys k)
    {
        bool pad = k.ShowsPad;
        if (p.Guide != null && p.GuideKeys == k && p.GuidePad == pad) return p.Guide;
        // 錬成のキーが多い席（討伐任務）は「Z〜;（錬成パネルの順）」とまとめる。パッドは「LT+十字キーで選んで LT+A」
        string forge = k.ForgeRangeLabel;
        p.GuideKeys = k;
        p.GuidePad = pad;
        if (k.DirectKing)
        {
            // 討伐任務：王将の直接操作（GameSystem.DirectKing.cs）。メニューの中の操作は王将の上の選ぶ帯（DirectMenuPickerView）に出る
            p.Guide = $"<size=85%>王将の移動 {k.KingMoveLabel}（斜めも）　攻撃 {k.AttackLabel}＋方向\n"
                + $"錬成 {k.LabelOf(SeatAction.ForgeMenu)}　魔法 {k.LabelOf(SeatAction.MagicMenu)}　解除 {k.LabelOf(SeatAction.Release)}</size>\n";
            return p.Guide;
        }
        p.Guide =$"<size=85%>移動 {k.MoveLabel}　決定 {k.LabelOf(SeatAction.Ok)}　取消 {k.LabelOf(SeatAction.Cancel)}　持ち駒 {k.LabelOf(SeatAction.Hand)}\n"
            + $"必殺技 {k.LabelOf(SeatAction.Special)}　狙撃 {k.LabelOf(SeatAction.Snipe)}　向き {k.LabelOf(SeatAction.Orient)}　解除 {k.LabelOf(SeatAction.Release)}　錬成 {forge}</size>\n";
        return p.Guide;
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

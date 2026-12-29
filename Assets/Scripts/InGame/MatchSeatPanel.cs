using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 対局画面の、1 人分の表示：列の中のパネル（名前・持ち駒・案内文か魔法の一覧）と、盤の上下の帯（HudBar。名前・エナジー・手番）。通常対局の両者と、棋士戦のプレイヤーに使う（RaidLoadoutView が作る）。
// 見た目は討伐任務の説明欄（MagicInfo。Bar・Title・Cost・Body・State）の複製。
//  ・帯：相手は盤の上・自分は盤の下（合戦将棋型の 2人で対戦は、盤の向きのとおり後手が上・先手が下）
//  ・自分のパネル（討伐任務のプレイヤーのパネルと同じ場所）：持ち駒と、操作の案内文
//  ・相手のパネル（左の列の魔法の一覧の上）：持ち駒と、編成した魔法（今使えないものは暗い）
// 盤上のボスと戦う討伐任務のプレイヤーのパネルは、合戦将棋型の HUD（RealtimeHudView）が出す
internal class MatchSeatPanel
{
    static readonly Color SenteColor = RuntimeUi.Hex(0x2f7bff); // 先手の色（陣営オーラと同じ青）
    static readonly Color GoteColor = RuntimeUi.Hex(0xff2a4a);  // 後手の色（陣営オーラと同じ赤）
    const string OkColor = "#FFE14D";
    const string DimColor = "#C8C8D2";
    const string NgColor = "#FF8A80";

    private readonly GameSystem game;
    private readonly bool foe; // 相手のパネルか
    private readonly Image bar;
    private readonly TextMeshProUGUI title;
    private readonly TextMeshProUGUI body;
    private readonly TextMeshProUGUI barTitle; // 帯の左：名前
    private readonly TextMeshProUGUI barState; // 帯の右：手番など
    private readonly EnergyGaugeView gauge;    // 帯の真ん中：エナジー
    private readonly StringBuilder sb = new StringBuilder();

    private PlayerType? side;
    private int bodyKey;       // 本文の元の値（変わったときだけ文字列を作る）
    private string shownStatus;
    private string shownTitle;
    private string shownState;

    // template（説明欄）を複製して、parent いっぱいに置く。帯は hud（Canvas）の上（onTop）か下に作る
    public MatchSeatPanel(GameSystem game, GameObject template, Transform parent, Transform hud, bool foe, bool onTop)
    {
        this.game = game;
        this.foe = foe;
        GameObject panel = Object.Instantiate(template, parent, false);
        panel.name = foe ? "FoeSeatPanel" : "SeatPanel";
        RuntimeUi.Stretch((RectTransform)panel.transform, Vector2.zero, Vector2.zero);
        panel.SetActive(true);
        bar = Part<Image>(panel, "Bar");
        title = Part<TextMeshProUGUI>(panel, "Title");
        body = Part<TextMeshProUGUI>(panel, "Body");
        Part<TextMeshProUGUI>(panel, "State").gameObject.SetActive(false); // 手番は帯に出す
        TextMeshProUGUI cost = Part<TextMeshProUGUI>(panel, "Cost"); // コストの欄は使わない（名前をその幅まで広げる）
        cost.gameObject.SetActive(false);
        title.rectTransform.offsetMin = new Vector2(12f, title.rectTransform.offsetMin.y);
        title.rectTransform.offsetMax = new Vector2(-12f, title.rectTransform.offsetMax.y);

        RectTransform strip = HudBar.Create(foe ? "FoeBar" : "SeatBar", hud, onTop);
        gauge = HudBar.AddGauge(strip, PlayerType.Player1, title.font, true);
        barTitle = HudBar.SideText(strip, "Name", true, title.font);
        barState = HudBar.SideText(strip, "State", false, title.font);
        body.rectTransform.offsetMin = new Vector2(body.rectTransform.offsetMin.x, 10f);
        body.rectTransform.offsetMax = new Vector2(body.rectTransform.offsetMax.x, -46f);
        body.enableAutoSizing = true; // 長い案内文は縮めて欄に収める
        body.fontSizeMin = 11f;
        body.fontSizeMax = foe ? 20f : 17f;
    }

    static T Part<T>(GameObject root, string name) where T : Component => root.transform.Find(name).GetComponent<T>();

    // 表示を今の対局に合わせる（毎フレーム呼んでよい。変わったところだけ書き直す）。who はこのパネルに出す側
    public void Refresh(PlayerType who)
    {
        if (game.Match == null) return;
        if (side != who)
        {
            side = who;
            bar.color = who == PlayerType.Player1 ? SenteColor : GoteColor;
            gauge.SetOwner(who);
            shownTitle = shownStatus = shownState = null;
            bodyKey = 0;
        }
        gauge.Show(game.Match.Energy.Get(who), game.Match.Energy.Max);
        string name = TitleText(who);
        if (name != shownTitle) barTitle.text = name;
        SetText(title, ref shownTitle, name);
        SetText(barState, ref shownState, StateText(who));

        string status = foe ? "" : StatusOf(who);
        int key = BodyKey(who);
        if (key == bodyKey && status == shownStatus) return;
        bodyKey = key;
        shownStatus = status;
        body.text = BodyText(who, status);
    }

    static void SetText(TextMeshProUGUI label, ref string shown, string text)
    {
        if (text == shown) return;
        shown = text;
        label.text = text;
    }

    // ------------------------------------------------------------
    //  文（名前・手番は、決まった文字列だけを返す）
    // ------------------------------------------------------------

    private string title1, title2; // 先手・後手の名前（対局の間は変わらない）
    private bool titleReplay;

    string TitleText(PlayerType who)
    {
        if (title1 == null || titleReplay != game.IsReplaying)
        {
            titleReplay = game.IsReplaying;
            title1 = BuildTitle(PlayerType.Player1);
            title2 = BuildTitle(PlayerType.Player2);
        }
        return who == PlayerType.Player1 ? title1 : title2;
    }

    string BuildTitle(PlayerType who)
    {
        string mark = who == PlayerType.Player1 ? "☗ " : "☖ ";
        if (game.IsShogiBoss) return $"{mark}プレイヤー<size=70%><color={DimColor}>（王将 1 枚）</color></size>";
        string name = who == PlayerType.Player1 ? "先手" : "後手";
        string role = game.IsReplaying ? "棋譜の再生"
            : game.IsTutorial ? (foe ? "練習相手" : "あなた")
            : game.IsCpuSide(who) ? (MatchSetup.CpuOpponent != null ? MatchSetup.CpuOpponent.displayName : $"CPU {CpuLevels.Label(MatchSetup.CpuLevel)}")
            : game.HasCpu || (NetworkManager.Instance != null && NetworkManager.Instance.IsOnlineMatch) ? (foe ? "相手" : "あなた") : "";
        return role.Length > 0 ? $"{mark}{name}<size=70%><color={DimColor}>（{role}）</color></size>" : mark + name;
    }

    string StateText(PlayerType who)
    {
        TimeStopState ts = game.TimeStop;
        if (ts != null && ts.Owner != who) return $"<color={NgColor}>時間を止められて動けない</color>";
        if (ts != null) return $"<color={OkColor}>時間停止中</color>";
        if (game.IsRealtime) return foe ? $"<color={DimColor}>この王将を倒せば勝ち</color>" : "";
        if (!game.IsInTurn) return "";
        if (game.ActiveSide == who) return foe ? $"<color={OkColor}>● 相手の手番</color>" : $"<color={OkColor}>● あなたの手番</color>";
        if (foe) return "";
        return game.IsShogiBoss ? $"<color={DimColor}>○ 棋士の手番</color>" : $"<color={DimColor}>○ 相手の手番</color>";
    }

    // 操作の案内文（合戦将棋型は席ごとの案内文・本将棋型は共通の案内文）
    string StatusOf(PlayerType who)
    {
        if (game.IsRealtime) return GameSystem.LocalizeKeys(game.SeatStatus(who), game.KeysOf(who)) ?? "";
        return HandUIManager.Instance != null ? HandUIManager.Instance.StatusText : "";
    }

    Dictionary<PieceType, int> HandOf(PlayerType who) => game.PlayerOf(who) != null ? game.PlayerOf(who).Hand : null;

    int BodyKey(PlayerType who)
    {
        int h = 17;
        Dictionary<PieceType, int> hand = HandOf(who);
        if (hand != null)
        {
            foreach (PieceType type in PieceRules.HandOrder) h = h * 31 + (hand.TryGetValue(type, out int n) ? n : 0);
        }
        SkillDeck deck = foe ? game.GetSkillDeck(who) : null;
        for (int i = 0; deck != null && deck.skills != null && i < deck.skills.Count; i++)
        {
            SkillDefinition s = deck.skills[i];
            if (s == null) continue;
            h = h * 31 + s.GetInstanceID();
            h = h * 31 + (game.IsSkillUsable(who, s) ? 1 : 0) + (s.rank == SkillRank.Transcendent && game.IsTranscendentUsed(who) ? 2 : 0);
        }
        return h == 0 ? 1 : h;
    }

    string BodyText(PlayerType who, string status)
    {
        sb.Clear();
        if (!game.IsShogiBoss) sb.Append($"<color={DimColor}>持ち駒</color>　{HandText(who)}\n"); // 棋士戦のプレイヤーは持ち駒を持たない
        if (!foe) return sb.Append(status).ToString();
        SkillDeck deck = game.GetSkillDeck(who);
        sb.Append($"<color={DimColor}>魔法</color>");
        bool any = false;
        for (int i = 0; deck != null && deck.skills != null && i < deck.skills.Count; i++)
        {
            SkillDefinition s = deck.skills[i];
            if (s == null) continue;
            string note = s.rank != SkillRank.Transcendent ? "" : game.IsTranscendentUsed(who) ? "（使用済み）" : game.IsTranscendentUnlocked(who) ? "" : "（未解放）";
            sb.Append($"\n<color={(game.IsSkillUsable(who, s) ? "#FFFFFF" : "#7A7A86")}>　{s.skillName}　{s.cost}{note}</color>");
            any = true;
        }
        if (!any) sb.Append("　なし");
        return sb.ToString();
    }

    string HandText(PlayerType who)
    {
        Dictionary<PieceType, int> hand = HandOf(who);
        string res = "";
        if (hand != null)
        {
            foreach (PieceType type in PieceRules.HandOrder)
            {
                if (hand.TryGetValue(type, out int n) && n > 0) res += (res.Length > 0 ? "・" : "") + (n > 1 ? $"{PieceNames.Short(type)}×{n}" : PieceNames.Short(type));
            }
        }
        return res.Length > 0 ? res : "なし";
    }
}

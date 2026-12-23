using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

// 討伐任務の結果画面（GameOver シーン。KifuGameOverPanel が開く）。左にランク・タイム・ゲージ、右に本日のランキング（RaidRankingPanel）。
//
// 出す順（Play）：
//  ① ゲージが伸びる（討伐失敗なら伸びない）
//  ② ランクの字が、薄く大きい状態から濃く小さくなって丸の中に収まり、画面が揺れる
//  ③ タイムが出る（棋士戦はターン数と参考の時間、討伐失敗はボスの残り HP）
//  ④ 本日の 1 位なら「本日のベストタイム！」が虹色に光りながら前後する
//  ⑤ 今回の記録が右からランキングに入る
//  ⑥ それまで出ていなかった「もう一度」「ボス選択へ」「タイトルへ」が、下から出てくる → Ready
// Ready になるまでボタンは押せない（対局中の A の連打で、結果を見る前に次の対局が始まらないように）。
// 開いたときに記録を残す（討伐できたときだけ。棋譜の再生・局面の読み込み・デバッグキーを使った対局は残さない）
public class RaidResultView : MonoBehaviour
{
    const float Left = 64f;
    const float LeftWidth = 1160f;
    const float GaugeHeight = 84f;
    const float GaugeBorder = 4f;
    const string BestTime = "本日のベストタイム！", BestTurns = "本日のベストスコア！";

    static readonly Color Dim = RuntimeUi.Hex(0x4a4a56);
    static readonly RaidRank[] Zones = { RaidRank.C, RaidRank.B, RaidRank.A, RaidRank.S };

    static RaidResultInfo recorded; // 記録を残した結果（同じ結果を二重に残さない）
    static Sprite ring;

    // 演出が終わって、ボタンを押してよいか
    public bool Ready { get; private set; }
    // 左から「もう一度」「ボス選択へ」「タイトルへ」（KifuGameOverPanel が動きを付ける）
    public Button[] Buttons { get; private set; }

    TMP_FontAsset font, display;
    RectTransform content;      // 揺らす部分（背景は揺らさない）
    RectTransform fill;
    TextMeshProUGUI[] zoneTexts;
    Image rankRing;
    TextMeshProUGUI rankText, bestText;
    CanvasGroup scoreGroup, bestGroup, buttonGroup;
    RectTransform buttonRow;
    RaidRankingPanel ranking;

    RaidResultInfo raid;
    BossDef boss;
    RaidRank rank;
    float gauge;
    RaidScoreEntry entry;       // 今回の記録（残さなければ null）
    int place;                  // 今回の順位（0 が 1 位）
    string noRecord;            // 記録を残さない理由（ランキングの下に出す。残すなら null）
    string best;                // 「本日のベストタイム！」（1 位でなければ null）

    // labels：ボタンの文字（左から）
    public static RaidResultView Open(RaidResultInfo raid, params string[] labels)
    {
        Canvas canvas = RuntimeUi.CreateCanvas("RaidResultCanvas", null, 50); // 棋譜の枠（KifuGameOverCanvas：100）より奥
        RaidResultView v = canvas.gameObject.AddComponent<RaidResultView>();
        v.raid = raid;
        v.boss = BossDefs.ById(raid.BossId) ?? BossDefs.Akaoni;
        v.Build(labels);
        return v;
    }

    void Start()
    {
        StartCoroutine(Play());
    }

    // ------------------------------------------------------------
    //  記録
    // ------------------------------------------------------------

    // 記録を残さない理由（残すなら null）
    static string NoRecordReason(RaidResultInfo raid)
    {
        if (!raid.Cleared) return "今回：討伐失敗（記録なし）";
        if (KifuSession.LastReplayResult != null) return "棋譜の再生は記録しません";
        KifuFile kifu = KifuSession.Current;
        if (kifu == null || kifu.debugEdited || recorded == raid) return "この対局は記録しません";
        return null;
    }

    // ------------------------------------------------------------
    //  演出
    // ------------------------------------------------------------

    IEnumerator Play()
    {
        yield return new WaitForSecondsRealtime(0.35f);

        // ① ゲージ
        if (gauge > 0f)
        {
            float sec = Mathf.Lerp(0.5f, 1.4f, gauge);
            fill.DOSizeDelta(new Vector2((LeftWidth - GaugeBorder * 2f) * gauge, 0f), sec).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(fill.gameObject);
            yield return new WaitForSecondsRealtime(sec + 0.1f);
        }
        else yield return new WaitForSecondsRealtime(0.4f);

        // ② ランク
        const float StampSec = 0.38f;
        Color color = RaidRankingPanel.ColorOf(rank);
        rankText.gameObject.SetActive(true);
        rankText.color = RuntimeUi.WithAlpha(color, 0f);
        rankText.transform.localScale = Vector3.one * 5f;
        rankText.DOFade(1f, StampSec).SetEase(Ease.InQuad).SetUpdate(true).SetLink(rankText.gameObject);
        rankText.transform.DOScale(1f, StampSec).SetEase(Ease.InCubic).SetUpdate(true).SetLink(rankText.gameObject);
        yield return new WaitForSecondsRealtime(StampSec);
        rankRing.color = color;
        for (int i = 0; i < Zones.Length; i++) if (Zones[i] == rank) zoneTexts[i].color = color;
        rankRing.transform.DOPunchScale(Vector3.one * 0.12f, 0.3f, 6, 0.5f).SetUpdate(true).SetLink(rankRing.gameObject);
        content.DOShakeAnchorPos(0.45f, raid.Cleared ? 32f : 16f, 28, 90f, false, true).SetUpdate(true).SetLink(content.gameObject);
        yield return new WaitForSecondsRealtime(0.5f);
        content.anchoredPosition = Vector2.zero;

        // ③ タイム
        yield return PopIn(scoreGroup, 0.3f);
        yield return new WaitForSecondsRealtime(0.15f);

        // ④ 本日のベスト
        if (best != null)
        {
            StartCoroutine(RainbowLoop());
            yield return PopIn(bestGroup, 0.35f);
            yield return new WaitForSecondsRealtime(0.45f);
        }

        // ⑤ ランキング
        if (entry != null) yield return ranking.Insert(entry, place);
        else ranking.SetFooter(noRecord);

        // ⑥ ボタン
        Vector2 home = buttonRow.anchoredPosition;
        buttonRow.anchoredPosition = home + new Vector2(0f, -200f);
        buttonRow.gameObject.SetActive(true);
        buttonGroup.DOFade(1f, 0.35f).SetUpdate(true).SetLink(buttonRow.gameObject);
        buttonRow.DOAnchorPos(home, 0.45f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(buttonRow.gameObject);
        yield return new WaitForSecondsRealtime(0.45f);
        buttonGroup.interactable = true;
        buttonGroup.blocksRaycasts = true;
        Ready = true;
    }

    static IEnumerator PopIn(CanvasGroup g, float sec)
    {
        g.transform.localScale = Vector3.one * 0.7f;
        g.DOFade(1f, sec * 0.7f).SetUpdate(true).SetLink(g.gameObject);
        g.transform.DOScale(1f, sec).SetEase(Ease.OutBack).SetUpdate(true).SetLink(g.gameObject);
        yield return new WaitForSecondsRealtime(sec);
    }

    // 虹色に光りながら、前後（大きく・小さく）する
    IEnumerator RainbowLoop()
    {
        StringBuilder sb = new StringBuilder();
        for (float t = 0f; ; t += Time.unscaledDeltaTime)
        {
            sb.Clear();
            for (int i = 0; i < best.Length; i++)
            {
                Color c = Color.HSVToRGB(Mathf.Repeat(i * 0.08f - t * 0.7f, 1f), 0.72f, 1f);
                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(c)).Append('>').Append(best[i]);
            }
            bestText.text = sb.ToString();
            bestText.transform.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(t * Mathf.PI * 2f / 1.2f));
            yield return null;
        }
    }

    // ------------------------------------------------------------
    //  組み立て
    // ------------------------------------------------------------

    void Build(string[] labels)
    {
        font = RuntimeUi.LoadFont();
        display = RuntimeUi.LoadDisplayFont();
        List<RaidScoreEntry> before = RaidScoreStore.Today(boss.Id, raid.Level);
        PrepareScore(before);

        // 背景（下の結果画面の部品を隠す）
        Image back = RuntimeUi.CreatePanel("Back", transform, RuntimeUi.ArcadeInk, false);
        RuntimeUi.Stretch(back.rectTransform, Vector2.zero, Vector2.zero);

        content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(transform, false);
        content.sizeDelta = new Vector2(1920f, 1080f); // 画面の比率が違っても、真ん中の 1920×1080 に置く

        BuildHeader();
        float up = best != null ? 0f : 45f; // 「本日のベスト」がないときは、その分だけ上へ詰める
        if (best != null) BuildBest();
        BuildScore(366f - up, before);
        BuildRank(350f - up);
        BuildGauge(694f - up * 0.5f);
        ranking = new RaidRankingPanel(content);
        At(ranking.Root, 1300f, 56f, RaidRankingPanel.Size.x, RaidRankingPanel.Size.y);
        ranking.Show(boss, raid.Level, before);
        BuildButtons(labels);
    }

    // ランク・ゲージ・順位を決めて、記録を残す
    void PrepareScore(List<RaidScoreEntry> before)
    {
        rank = RaidRank.D;
        gauge = 0f;
        noRecord = NoRecordReason(raid);
        if (!raid.Cleared) return;
        RaidScoreEntry e = new RaidScoreEntry
        {
            bossId = boss.Id,
            level = raid.Level,
            turns = raid.Turns,
            timeMs = raid.TimeTicks * MatchConfig.TickMs,
        };
        rank = e.Rank;
        gauge = RaidScores.GaugeOf(e.bossId, e.level, e.Score);
        if (noRecord != null) return;
        entry = e;
        place = RaidScores.InsertIndex(before, e);
        if (place == 0) best = raid.Shogi ? BestTurns : BestTime;
        recorded = raid;
        RaidScoreStore.Add(e);
    }

    void BuildHeader()
    {
        SlantGraphic band = new GameObject("Band", typeof(RectTransform)).AddComponent<SlantGraphic>();
        band.transform.SetParent(content, false);
        band.color = raid.Cleared ? RuntimeUi.ArcadeYellow : RuntimeUi.Hex(0x3a3a46);
        band.raycastTarget = false;
        At(band.rectTransform, -400f, 48f, 1560f, 150f); // 左は画面の外まで（揺れても端が見えないように）

        if (boss.IsShogiBoss)
        {
            // 盤上の絵のないボス（棋士）は、頭文字
            TextMeshProUGUI glyph = Label("Glyph", boss.Name.Substring(0, 1), 130f, RuntimeUi.Hex(boss.Color), TextAlignmentOptions.Center, display);
            if (!raid.Cleared) glyph.color = Color.Lerp(glyph.color, Color.white, 0.4f);
            At(glyph.rectTransform, 64f, 48f, 190f, 150f);
        }
        else
        {
            Image art = RuntimeUi.CreatePanel("Boss", content, Color.white, false);
            art.sprite = MagicSprites.BossSprite(BossDefs.OfLevel(boss, raid.Level).Id);
            art.preserveAspect = true;
            art.raycastTarget = false;
            At(art.rectTransform, 64f, 24f, 190f, 200f);
        }

        Color ink = raid.Cleared ? Color.black : Color.white;
        TextMeshProUGUI title = Label("Title", raid.Cleared ? "討伐成功！" : "討伐失敗…", 76f, ink, TextAlignmentOptions.Left, display);
        At(title.rectTransform, 284f, 56f, 800f, 86f);
        string name = boss.HasLevels ? $"{raid.BossName}　{raid.LevelLabel}" : raid.BossName;
        string reason = raid.Shogi ? raid.Reason : raid.Cleared ? "" : raid.Outcome == RaidOutcome.KingLost ? "王将が倒れた" : "王将の HP が尽きた";
        TextMeshProUGUI sub = Label("Sub", reason.Length > 0 ? $"{name}　　{reason}" : name, 30f, ink, TextAlignmentOptions.Left, font);
        At(sub.rectTransform, 284f, 142f, 800f, 44f);
    }

    void BuildBest()
    {
        bestGroup = Group("Best", Left, 222f, LeftWidth, 116f);
        bestText = RuntimeUi.CreateText("Text", bestGroup.transform, best, 84f, Color.white, TextAlignmentOptions.Center, display);
        bestText.fontStyle = FontStyles.Normal;
        bestText.textWrappingMode = TextWrappingModes.NoWrap;
        RuntimeUi.Stretch(bestText.rectTransform, Vector2.zero, Vector2.zero);
    }

    void BuildScore(float y, List<RaidScoreEntry> before)
    {
        string head, value, note;
        if (raid.Shogi)
        {
            head = "決着ターン";
            value = $"{raid.Turns}<size=45%> ターン</size>";
            note = $"参考タイム {RaidScores.TimeLabel(raid.TimeTicks * MatchConfig.TickMs)}";
        }
        else if (raid.Cleared)
        {
            head = "クリアタイム";
            value = RaidScores.TimeLabel(raid.TimeTicks * MatchConfig.TickMs);
            note = "";
        }
        else
        {
            head = $"{BossDefs.OfLevel(boss, raid.Level).PieceName}の残り HP";
            value = $"{raid.BossHp}<size=50%> / {raid.BossMaxHp}</size>";
            note = raid.BossHp <= 0 ? "残りの兵を全滅させれば討伐成功！" : "";
        }
        string cheer = Cheer(before);
        if (cheer != null) note = note.Length > 0 ? $"{cheer}\n<color=#FFFFFF>{note}</color>" : cheer;

        scoreGroup = Group("Score", Left, y, 820f, 320f);
        TextMeshProUGUI h = RuntimeUi.CreateText("Head", scoreGroup.transform, head, 32f, Color.white, TextAlignmentOptions.Left, font);
        RuntimeUi.Place(h.rectTransform, new Vector2(0f, 1f), Vector2.zero, new Vector2(820f, 44f));
        TextMeshProUGUI v = RuntimeUi.CreateText("Value", scoreGroup.transform, value, 180f, Color.white, TextAlignmentOptions.Left, display);
        v.fontStyle = FontStyles.Normal;
        v.textWrappingMode = TextWrappingModes.NoWrap;
        v.enableAutoSizing = true;
        v.fontSizeMin = 90f;
        v.fontSizeMax = 180f;
        RuntimeUi.Place(v.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 40f), new Vector2(820f, 186f));
        TextMeshProUGUI n = RuntimeUi.CreateText("Note", scoreGroup.transform, note, 32f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.TopLeft, font);
        RuntimeUi.Place(n.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 228f), new Vector2(820f, 92f));
    }

    // タイムの下の一言：1 位ならこれまでの 1 位との差、ほかは次のランクまでの差（なければ null）
    string Cheer(List<RaidScoreEntry> before)
    {
        if (!raid.Cleared) return null;
        int score = raid.Shogi ? raid.Turns : raid.TimeTicks * MatchConfig.TickMs;
        if (best == null) return RaidScores.NextRankLabel(boss.Id, raid.Level, score);
        int gap = before.Count > 0 ? before[0].Score - score : 0;
        if (raid.Shogi) return gap > 0 ? $"これまでの 1 位より {gap} ターンはやい！" : null;
        return gap >= 100 ? $"これまでの 1 位より {gap / 1000}.{gap / 100 % 10} 秒はやい！" : null;
    }

    void BuildRank(float y)
    {
        rankRing = RuntimeUi.CreatePanel("RankRing", content, Dim, false);
        rankRing.sprite = Ring();
        rankRing.raycastTarget = false;
        At(rankRing.rectTransform, 910f, y, 300f, 300f);
        rankText = Label("Rank", rank.ToString(), 200f, Color.white, TextAlignmentOptions.Center, display);
        At(rankText.rectTransform, 910f, y - 14f, 300f, 300f); // この字体は少し下に寄るので、その分だけ上げる
        rankText.transform.localRotation = Quaternion.Euler(0f, 0f, 6f);
        rankText.gameObject.SetActive(false);
    }

    void BuildGauge(float y)
    {
        // 白い縁・地・伸びる部分
        Image border = RuntimeUi.CreatePanel("Gauge", content, Color.white, false);
        border.raycastTarget = false;
        float top = y + 56f;
        At(border.rectTransform, Left, top, LeftWidth, GaugeHeight);
        Image track = RuntimeUi.CreatePanel("Track", border.transform, RuntimeUi.ArcadeOff, false);
        track.raycastTarget = false;
        RuntimeUi.Stretch(track.rectTransform, Vector2.one * GaugeBorder, Vector2.one * -GaugeBorder);
        Image bar = RuntimeUi.CreatePanel("Fill", track.transform, RuntimeUi.ArcadeYellow, false);
        bar.raycastTarget = false;
        fill = bar.rectTransform;
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = new Vector2(0f, 1f);
        fill.pivot = new Vector2(0f, 0.5f);
        fill.anchoredPosition = Vector2.zero;
        fill.sizeDelta = Vector2.zero;

        // ランクの名前と、区切りの点線
        RaidRankLimits limits = RaidScores.LimitsOf(boss.Id, raid.Level);
        int[] at = { limits.B, limits.A, limits.S };
        float quarter = LeftWidth / 4f;
        zoneTexts = new TextMeshProUGUI[Zones.Length];
        for (int i = 0; i < Zones.Length; i++)
        {
            zoneTexts[i] = Label($"Zone_{Zones[i]}", Zones[i].ToString(), 40f, RuntimeUi.Hex(0xc3c3cf), TextAlignmentOptions.Center, display);
            At(zoneTexts[i].rectTransform, Left + quarter * i, y, quarter, 52f);
            if (i == 0) continue;
            float x = Left + quarter * i;
            for (float dy = y + 4f; dy < top + GaugeHeight + 14f; dy += 13f)
            {
                Image dot = RuntimeUi.CreatePanel("Dot", content, Color.white, false);
                dot.raycastTarget = false;
                At(dot.rectTransform, x - 3f, dy, 6f, 7f);
                Outline line = dot.gameObject.AddComponent<Outline>(); // 黄色の上でも見えるように、黒く縁取る
                line.effectColor = Color.black;
                line.effectDistance = new Vector2(2f, -2f);
            }
            TextMeshProUGUI limit = Label("Limit", RaidScores.LimitLabel(boss.Id, at[i - 1]), 28f, Color.white, TextAlignmentOptions.Center, font);
            At(limit.rectTransform, x - 140f, top + GaugeHeight + 18f, 280f, 40f);
        }
    }

    void BuildButtons(string[] labels)
    {
        const float Gap = 24f;
        buttonGroup = Group("Buttons", Left, 944f, LeftWidth, 88f);
        buttonGroup.interactable = false;
        buttonGroup.blocksRaycasts = false;
        buttonRow = (RectTransform)buttonGroup.transform;
        float w = (LeftWidth - Gap * (labels.Length - 1)) / labels.Length;
        Buttons = new Button[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            Button b = RuntimeUi.CreateButton($"Button_{i}", buttonRow, RuntimeUi.ArcadeOff, labels[i], 38f, font, out _);
            RectTransform rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.sizeDelta = new Vector2(w, 88f);
            rt.anchoredPosition = new Vector2((w + Gap) * i + w * 0.5f, 0f);
            RuntimeUi.PaintChoice(b, false, false);
            Buttons[i] = b;
        }
        buttonRow.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------
    //  部品
    // ------------------------------------------------------------

    // 1920×1080 の画面の左上から (x, y) に、w × h で置く（拡大・縮小の中心は真ん中）
    static void At(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(x + w * 0.5f, -(y + h * 0.5f));
    }

    // はじめは透明の入れ物
    CanvasGroup Group(string name, float x, float y, float w, float h)
    {
        CanvasGroup g = new GameObject(name, typeof(RectTransform)).AddComponent<CanvasGroup>();
        g.transform.SetParent(content, false);
        At((RectTransform)g.transform, x, y, w, h);
        g.alpha = 0f;
        return g;
    }

    TextMeshProUGUI Label(string name, string text, float size, Color color, TextAlignmentOptions align, TMP_FontAsset f)
    {
        TextMeshProUGUI t = RuntimeUi.CreateText(name, content, text, size, color, align, f);
        if (f == display) t.fontStyle = FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    // ランクの丸（白い輪。色は Image で付ける）
    static Sprite Ring()
    {
        if (ring != null) return ring;
        const int Px = 300;
        const float Width = 11f;
        Texture2D tex = new Texture2D(Px, Px, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontUnloadUnusedAsset };
        Color32[] pixels = new Color32[Px * Px];
        for (int y = 0; y < Px; y++)
        {
            for (int x = 0; x < Px; x++)
            {
                float d = new Vector2(x + 0.5f - Px * 0.5f, y + 0.5f - Px * 0.5f).magnitude;
                float a = Mathf.Clamp01(Width * 0.5f + 0.5f - Mathf.Abs(d - (Px * 0.5f - Width * 0.5f - 1f)));
                pixels[y * Px + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        ring = Sprite.Create(tex, new Rect(0f, 0f, Px, Px), new Vector2(0.5f, 0.5f));
        ring.hideFlags = HideFlags.DontUnloadUnusedAsset;
        return ring;
    }
}

// 右の辺が斜めの帯（結果画面の見出し）
[RequireComponent(typeof(CanvasRenderer))]
public class SlantGraphic : MaskableGraphic
{
    const float Slant = 30f;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        Rect r = GetPixelAdjustedRect();
        vh.Clear();
        vh.AddVert(new Vector3(r.xMin, r.yMin), color, Vector2.zero);
        vh.AddVert(new Vector3(r.xMin, r.yMax), color, Vector2.zero);
        vh.AddVert(new Vector3(r.xMax, r.yMax), color, Vector2.zero);
        vh.AddVert(new Vector3(r.xMax - Slant, r.yMin), color, Vector2.zero);
        vh.AddTriangle(0, 1, 2);
        vh.AddTriangle(2, 3, 0);
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DG.Tweening;

// 討伐任務の「本日のランキング」の枠（1 つのボス・難易度の上位 10 件）。結果画面（RaidResultView）と、ボス選択から開く一覧（RaidRankingView）で使う。
//  ・Show：並べて出す
//  ・Insert：新しい記録が右から入り、下の順位の行が 1 つずつ下へずれる（10 位だった行は下へずれてから消える）。
//    11 位より下なら、一覧の下の欄に右から入る
// 部品は実行時に作る。時間は Time.timeScale に関係なく進める
public class RaidRankingPanel
{
    public const int MaxRows = 10;
    public static readonly Vector2 Size = new Vector2(556f, 976f);

    const float Side = 28f;          // 左右の余白
    const float RowWidth = 500f;
    const float RowHeight = 70f;
    const float ListTop = 152f;
    const float FooterTop = 880f;    // 一覧の下の欄（11 位より下の今回の記録・「記録なし」）
    const float SlideFrom = 720f;    // 右から入る行の、はじめのずれ
    const float ShiftSec = 0.45f;

    // 1 行（順位・スコア・ランク・時刻）
    class Row
    {
        public RectTransform Rect;
        public CanvasGroup Group;
        public TextMeshProUGUI Place;
    }

    readonly RectTransform root;
    readonly TextMeshProUGUI title, count, scoreHead, empty, footer;
    readonly List<Row> rows = new List<Row>();
    readonly TMP_FontAsset font = RuntimeUi.LoadFont();
    readonly TMP_FontAsset display = RuntimeUi.LoadDisplayFont();

    string bossId;
    int total;

    public RectTransform Root => root;

    public RaidRankingPanel(Transform parent)
    {
        Image box = RuntimeUi.CreatePanel("Ranking", parent, RuntimeUi.Hex(0x1b1b22), true);
        root = box.rectTransform;
        root.sizeDelta = Size;
        title = Text("Title", 38f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.Left, Side, 22f, RowWidth, 50f, display);
        title.enableAutoSizing = true;
        title.fontSizeMin = 20f;
        title.fontSizeMax = 38f;
        title.textWrappingMode = TextWrappingModes.NoWrap;
        TextMeshProUGUI sub = Text("Sub", 26f, Color.white, TextAlignmentOptions.Left, Side, 74f, 320f, 36f, font);
        sub.text = "本日のランキング";
        count = Text("Count", 26f, Color.white, TextAlignmentOptions.Right, Side + 320f, 74f, RowWidth - 320f, 36f, font);
        Color gray = RuntimeUi.Hex(0xc3c3cf);
        Text("HeadPlace", 22f, gray, TextAlignmentOptions.Center, Side, 116f, 92f, 30f, font).text = "順位";
        scoreHead = Text("HeadScore", 22f, gray, TextAlignmentOptions.Right, Side + 92f, 116f, 178f, 30f, font);
        Text("HeadRank", 22f, gray, TextAlignmentOptions.Center, Side + 270f, 116f, 110f, 30f, font).text = "ランク";
        Text("HeadClock", 22f, gray, TextAlignmentOptions.Right, Side + 380f, 116f, 112f, 30f, font).text = "時刻";
        empty = Text("Empty", 30f, Color.white, TextAlignmentOptions.Center, Side, 400f, RowWidth, 120f, font);
        empty.text = "まだ記録がありません\n最初の記録を残そう！";
        footer = Text("Footer", 28f, Color.white, TextAlignmentOptions.Center, Side, FooterTop, RowWidth, RowHeight, font);
        footer.text = "";
    }

    // list（よい順）の上位を並べて出す
    public void Show(BossDef boss, int level, List<RaidScoreEntry> list)
    {
        bossId = boss.Id;
        total = list.Count;
        foreach (Row r in rows) Object.Destroy(r.Rect.gameObject);
        rows.Clear();
        title.text = boss.IsShogiBoss ? $"{boss.Name}　{KishiLevels.Label(level)}" : boss.Name;
        scoreHead.text = boss.IsShogiBoss ? "ターン" : "タイム";
        for (int i = 0; i < list.Count && i < MaxRows; i++) rows.Add(CreateRow(list[i], i, SlotY(i), false));
        empty.gameObject.SetActive(list.Count == 0);
        footer.text = "";
        RefreshCount();
    }

    // 一覧の下の欄の文（討伐失敗など、今回の記録がないとき）
    public void SetFooter(string text) => footer.text = text;

    // 今回の記録 entry を index（0 が 1 位）に入れる。終わるまで待てるように IEnumerator で返す
    public IEnumerator Insert(RaidScoreEntry entry, int index)
    {
        total++;
        empty.gameObject.SetActive(false);
        bool ranked = index < MaxRows;
        if (ranked)
        {
            for (int i = rows.Count - 1; i >= index; i--) ShiftDown(rows[i], i + 1);
            yield return new WaitForSecondsRealtime(ShiftSec * 0.5f); // 空いたところへ入る
        }
        Row row = CreateRow(entry, index, ranked ? SlotY(index) : FooterTop, true);
        if (ranked) rows.Insert(index, row);
        Vector2 home = row.Rect.anchoredPosition;
        row.Rect.anchoredPosition = home + new Vector2(SlideFrom, 0f);
        row.Rect.DOAnchorPos(home, 0.5f).SetEase(Ease.OutCubic).SetUpdate(true).SetLink(row.Rect.gameObject);
        RefreshCount();
        yield return new WaitForSecondsRealtime(0.5f);
        row.Rect.DOPunchScale(new Vector3(0.05f, 0.05f, 0f), 0.3f, 1, 0f).SetUpdate(true).SetLink(row.Rect.gameObject);
        yield return new WaitForSecondsRealtime(0.3f);
    }

    // 行を place（0 が 1 位）の場所へ下げる。11 位になったら、下がってから消える
    void ShiftDown(Row row, int place)
    {
        Sequence s = DOTween.Sequence().SetUpdate(true).SetLink(row.Rect.gameObject);
        s.Append(row.Rect.DOAnchorPosY(-SlotY(place), ShiftSec).SetEase(Ease.InOutCubic));
        s.InsertCallback(ShiftSec * 0.5f, () => row.Place.text = $"{place + 1}位");
        if (place < MaxRows) return;
        rows.Remove(row);
        s.Append(row.Group.DOFade(0f, 0.3f));
        s.OnComplete(() => Object.Destroy(row.Rect.gameObject));
    }

    void RefreshCount() => count.text = $"{total} 件";

    static float SlotY(int i) => ListTop + i * RowHeight;

    Row CreateRow(RaidScoreEntry e, int place, float y, bool current)
    {
        Image back = RuntimeUi.CreatePanel($"Row_{place + 1}", root, current ? RuntimeUi.ArcadeYellow : RuntimeUi.Hex(place % 2 == 0 ? 0x26262eu : 0x1f1f27u), false);
        back.raycastTarget = false;
        RectTransform rt = back.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.sizeDelta = new Vector2(RowWidth, RowHeight - 4f);
        rt.anchoredPosition = new Vector2(Side, -y);

        Color ink = current ? Color.black : Color.white;
        TextMeshProUGUI p = Cell(rt, $"{place + 1}位", 30f, ink, TextAlignmentOptions.Center, 0f, 92f, font);
        bool turns = RaidScores.UsesTurns(bossId);
        TextMeshProUGUI s = Cell(rt, turns ? e.turns.ToString() : RaidScores.TimeLabel(e.timeMs), 36f, ink, TextAlignmentOptions.Right, 92f, 178f, display);
        if (turns)
        {
            // 棋士戦：ターン数の下に、参考の時間を小さく出す
            s.rectTransform.offsetMin = new Vector2(s.rectTransform.offsetMin.x, 22f);
            TextMeshProUGUI time = Cell(rt, $"参考 {RaidScores.ShortTimeLabel(e.timeMs)}", 21f, ink, TextAlignmentOptions.Right, 92f, 178f, font);
            time.rectTransform.offsetMax = new Vector2(time.rectTransform.offsetMax.x, -38f);
        }
        Cell(rt, e.Rank.ToString(), 36f, current ? Color.black : ColorOf(e.Rank), TextAlignmentOptions.Center, 270f, 110f, display);
        Cell(rt, current ? "今回" : RaidScores.ClockLabel(e), 28f, ink, TextAlignmentOptions.Right, 380f, 112f, font);
        return new Row { Rect = rt, Group = back.gameObject.AddComponent<CanvasGroup>(), Place = p };
    }

    TextMeshProUGUI Cell(RectTransform row, string text, float size, Color color, TextAlignmentOptions align, float x, float w, TMP_FontAsset f)
    {
        TextMeshProUGUI t = RuntimeUi.CreateText("Cell", row, text, size, color, align, f);
        if (f == display) t.fontStyle = FontStyles.Normal;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform rt = t.rectTransform;
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 0.5f);
        rt.sizeDelta = new Vector2(w, 0f);
        rt.anchoredPosition = new Vector2(x, 0f);
        return t;
    }

    TextMeshProUGUI Text(string name, float size, Color color, TextAlignmentOptions align, float x, float y, float w, float h, TMP_FontAsset f)
    {
        TextMeshProUGUI t = RuntimeUi.CreateText(name, root, "", size, color, align, f);
        if (f == display) t.fontStyle = FontStyles.Normal;
        RuntimeUi.Place(t.rectTransform, new Vector2(0f, 1f), new Vector2(x, y), new Vector2(w, h));
        return t;
    }

    public static Color ColorOf(RaidRank rank)
    {
        switch (rank)
        {
            case RaidRank.S: return RuntimeUi.ArcadeYellow;
            case RaidRank.A: return RuntimeUi.Hex(0xff6b73);
            case RaidRank.B: return RuntimeUi.Hex(0x5cb8ff);
            case RaidRank.C: return RuntimeUi.Hex(0xc3c3cf);
            default: return RuntimeUi.Hex(0x8a8a99);
        }
    }
}

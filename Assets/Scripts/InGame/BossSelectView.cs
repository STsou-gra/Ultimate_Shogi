using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;

// 討伐任務のボス選択の画面（Prototype の src/scenes/BossSelectScene.js）。BossSelect シーンに置く。
// タイトル画面（TitleView）の「討伐任務」・結果画面の「ボス選択へ」・駒の編成の画面の「◀ ボス選択へ」で、このシーンへ移る。
// ボスのカード（BossCardView）はシーンのヒエラルキーに、ボスの数だけ並べてある。一番右は選べない「coming soon！」のカード。
// ボスを足したときは、カードを複製して bossId を変える（文はボスの定義から入る）。
// まだ移植していないボス（BossDef.Implemented = false）のカードは選べない（「準備中」）。
// 難易度のあるボス（今は全部）は、先に難易度を選ぶ（KishiLevelPicker）。
// ボスを選ぶと駒の編成の画面（Formation シーン）へ進む。棋士（本将棋型のボス）は編成がないので、魔法スキルの編成の画面（OrganizationScene）へ進む。
// シーンにカードのないボス（棋士・要塞・飛竜）は、ボスのカードを複製して足す（AddMissingCards）。
// 操作：マウス、またはキーボード・パッド（← → で選ぶ・↓ で下のボタンへ・Enter / A で決定・Esc / B で戻る）。「◀ タイトルに戻る」（Esc）でタイトル画面へ戻る
// 右下の「ランキング」（キーボード R・パッド Y）で、選んでいるボスの本日のランキングを出す（RaidRankingView。ボタンは実行時に作る）
// 展示の「討伐任務だけ」（ExhibitionConfig.raidOnly）：設定のボス（raidBosses）のカードだけをその順に並べ、
// ボスを選ぶと駒の配置・錬成駒・魔法を自動で決めてすぐ対局する（ExhibitionSetup.StartRaid）
public class BossSelectView : MonoBehaviour
{
    static readonly Color Focus = RuntimeUi.ArcadeYellow;

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private BossCardView[] cards;   // 左から順に
    [SerializeField] private TextMeshProUGUI notice;
    [SerializeField] private Button backButton;

    int focus;                                         // 選んでいるカード
    readonly List<Button> footer = new List<Button>(); // カードの下のボタン（左から順に）。十字キーの ↓ で移り、A で押す
    int footerFocus = -1;                              // 選んでいる下のボタン（-1 = カードを選んでいる）
    int openedFrame;
    float shakeTime;
    int shakeIndex = -1;
    float shakeBaseY;
    bool leaving;

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        AddMissingCards();
        if (ExhibitionConfig.RaidOnly) KeepExhibitionCards();
        for (int i = 0; i < cards.Length; i++)
        {
            int index = i;
            cards[i].Bind();
            cards[i].Button.onClick.AddListener(() => Choose(index));
        }
        if (backButton != null)
        {
            backButton.onClick.AddListener(Back);
            footer.Add(backButton);
        }
        AddRankingButton();
        if (notice != null) notice.text = ExhibitionConfig.RaidOnly ? "ボスを選ぶと、おまかせの編成ですぐバトル！" : "";
        BossDef last = BossDefs.ById(MatchSetup.LastBossId); // 難易度違いの定義なら、元のボスのカード
        focus = System.Array.FindIndex(cards, c => c.Selectable && last != null && c.BossId == last.GroupId);
        if (focus < 0) focus = Mathf.Max(0, System.Array.FindIndex(cards, c => c.Selectable));
        Refresh();
    }

    // 「ランキング」のボタンを、「◀ タイトルに戻る」の反対側（右下）に足す
    void AddRankingButton()
    {
        if (backButton == null) return;
        RectTransform back = (RectTransform)backButton.transform;
        string key = PadInput.ShowPadLabelsFor(-1) ? PadInput.Name(PadInput.Button.Y) : "R";
        Button b = RuntimeUi.CreateButton("Ranking", back.parent, RuntimeUi.ArcadeOff, $"ランキング [{key}]", 30f, RuntimeUi.LoadFont(), out _);
        RectTransform rt = (RectTransform)b.transform;
        rt.sizeDelta = back.sizeDelta;
        rt.anchoredPosition = new Vector2(-back.anchoredPosition.x, back.anchoredPosition.y);
        b.onClick.AddListener(OpenRanking);
        footer.Add(b); // 十字キーの ↓ でも選べる
        // 案内文は、2 つのボタンの間に収める
        if (notice == null) return;
        notice.rectTransform.anchoredPosition = new Vector2(0f, notice.rectTransform.anchoredPosition.y);
        notice.rectTransform.sizeDelta = new Vector2(2f * (Mathf.Abs(back.anchoredPosition.x) - back.sizeDelta.x * 0.5f) - 40f, notice.rectTransform.sizeDelta.y);
    }

    void OpenRanking()
    {
        if (leaving) return;
        List<BossDef> bosses = new List<BossDef>();
        foreach (BossCardView c in cards) if (c.Selectable) bosses.Add(c.Def);
        if (bosses.Count == 0) return;
        leaving = true; // 開いている間は、下の画面の操作を止める
        RaidRankingView.Open(bosses, cards[focus].BossId, () =>
        {
            leaving = false;
            openedFrame = Time.frameCount; // 閉じたキー（Esc・B）を「タイトルに戻る」として読まない
        });
    }

    // シーンにカードのないボス（BossDefs.All にあるもの）は、ボスのカードを複製して「coming soon！」の前に足し、並びを詰め直す
    void AddMissingCards()
    {
        BossCardView template = System.Array.Find(cards, c => c != null && !c.ComingSoon);
        if (template == null) return;
        List<BossCardView> list = new List<BossCardView>(cards);
        int insertAt = list.FindIndex(c => c.ComingSoon);
        if (insertAt < 0) insertAt = list.Count;
        foreach (BossDef def in BossDefs.All)
        {
            if (def == null || list.Exists(c => !c.ComingSoon && c.BossId == def.Id)) continue;
            BossCardView card = Instantiate(template, template.transform.parent);
            card.name = $"Card_{def.Id}";
            card.SetBoss(def.Id);
            list.Insert(insertAt++, card);
        }
        if (list.Count == cards.Length) return;
        cards = list.ToArray();
        LayOut(template.Rect.sizeDelta.x);
    }

    // 展示の「討伐任務だけ」：設定のボスのカードだけを設定の順に残し（「coming soon！」も隠す）、並べ直す
    void KeepExhibitionCards()
    {
        if (cards.Length == 0) return;
        // 編成の画面を通らないので「STEP 1 / 3」は出さない（シーンの Box/Step）
        Transform step = transform.root.Find("Box/Step");
        if (step != null) step.gameObject.SetActive(false);
        float w = cards[0].Rect.sizeDelta.x;
        List<BossCardView> keep = new List<BossCardView>();
        foreach (ExhibitionRaidBoss b in ExhibitionConfig.Current.RaidBosses)
        {
            BossCardView card = System.Array.Find(cards, c => c != null && !c.ComingSoon && c.BossId == b.bossId);
            if (card != null && !keep.Contains(card)) keep.Add(card);
        }
        if (keep.Count == 0)
        {
            Debug.LogWarning("展示の討伐任務のボス（ExhibitionConfig.raidBosses）のカードが 1 枚もないので、すべてのボスを並べます。");
            return;
        }
        foreach (BossCardView c in cards)
        {
            if (c != null && !keep.Contains(c)) c.gameObject.SetActive(false);
        }
        cards = keep.ToArray();
        LayOut(w);
    }

    // 横に等間隔で並べ直す（画面の幅に収まらなければ縮める）。w：カード 1 枚の幅
    void LayOut(float w)
    {
        const float Gap = 36f, MaxWidth = 1840f;
        int n = cards.Length;
        float total = n * w + (n - 1) * Gap;
        float scale = total > MaxWidth ? MaxWidth / total : 1f;
        for (int i = 0; i < n; i++)
        {
            RectTransform rt = cards[i].Rect;
            rt.anchoredPosition = new Vector2(((i - (n - 1) / 2f) * (w + Gap)) * scale, rt.anchoredPosition.y);
            rt.localScale = new Vector3(scale, scale, 1f);
        }
    }

    void Update()
    {
        if (shakeTime > 0f && shakeIndex >= 0 && shakeIndex < cards.Length)
        {
            shakeTime = Mathf.Max(0f, shakeTime - Time.unscaledDeltaTime);
            RectTransform rt = cards[shakeIndex].Rect;
            Vector2 p = rt.anchoredPosition;
            p.y = shakeBaseY + Mathf.Sin(shakeTime * 60f) * 8f * (shakeTime / 0.3f);
            rt.anchoredPosition = p;
        }

        Keyboard k = Keyboard.current;
        if (leaving || Time.frameCount == openedFrame || cards.Length == 0) return; // 開いたキー（Enter・A）を決定として読まない
        // パッド：十字キー・左スティックの左右で選んで A。下で下のボタンへ、上でカードへ戻る。B でも戻る
        if ((k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft) MoveSide(-1);
        if ((k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight) MoveSide(1);
        if ((k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown)
        {
            if (footerFocus < 0) { footerFocus = RuntimeUi.NearestByX(footer, cards[focus].transform); Refresh(); }
        }
        else if ((k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp)
        {
            if (footerFocus >= 0) { footerFocus = -1; Refresh(); }
        }
        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || PadInput.MenuOk)
        {
            if (footerFocus >= 0) footer[footerFocus].onClick.Invoke();
            else Choose(focus);
        }
        else if ((k != null && k.rKey.wasPressedThisFrame) || PadInput.Pressed(PadInput.Button.Y)) OpenRanking();
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack) Back();
    }

    // 左右：カードは端から反対の端へ回る。下のボタンは並びの中だけで動く
    void MoveSide(int d)
    {
        if (footerFocus >= 0) footerFocus = Mathf.Clamp(footerFocus + d, 0, footer.Count - 1);
        else focus = (focus + d + cards.Length) % cards.Length;
        Refresh();
    }

    // ------------------------------------------------------------
    //  決定
    // ------------------------------------------------------------

    void Choose(int index)
    {
        if (leaving) return;
        focus = index;
        footerFocus = -1;
        Refresh();
        BossCardView card = cards[index];
        BossDef def = card.Def;
        if (card.ComingSoon || def == null)
        {
            Shake(index, "新しいボスを準備中です……");
            return;
        }
        if (!def.Implemented)
        {
            Shake(index, $"{def.Name}は準備中です（まだ選べません）");
            return;
        }
        MatchSetup.LastBossId = def.Id;
        leaving = true;
        if (def.HasLevels)
        {
            // 先に難易度（NORMAL・HARD・EX-HARD）を選ぶ。戻ったらボス選択を続ける
            KishiLevelPicker.Open(def, level => Go(BossDefs.OfLevel(def, level)), () =>
            {
                leaving = false;
                openedFrame = Time.frameCount; // 閉じたキー（Esc・B）を「タイトルに戻る」として読まない
            });
            return;
        }
        Go(def);
    }

    // 選んだボスの対局・編成へ進む（難易度のあるボスは難易度を選んだあと。def はその難易度の定義。棋士だけは MatchSetup.KishiLevel で分かれる）
    void Go(BossDef def)
    {
        MatchSetup.LastBossId = def.Id;
        ExhibitionRaidBoss exhibition = ExhibitionConfig.RaidOnly ? ExhibitionConfig.Current.RaidBoss(def.GroupId) : null;
        if (exhibition != null)
        {
            // 展示：編成の画面を通らずに対局へ
            ExhibitionSetup.StartRaid(exhibition, def);
            return;
        }
        if (def.IsShogiBoss)
        {
            // 棋士戦：駒の編成はない（王将 1 枚だけ。NORMAL は展示の設定で錬成駒も）。そのまま魔法スキルの編成へ
            MatchSetup.SetBossRaid(def.Id, MatchSetup.KishiFormation(MatchSetup.KishiLevel)); // 難易度は KishiLevelPicker で選んだもの
            MatchSetup.RaidReturnToReview = false;
            MatchSetup.RaidEdit = RaidEditTarget.None;
            KishiTutorialView.ShowIntroNext = true; // 対局の始めに魔法スキルの説明を出す
            SceneManager.LoadScene(SceneNames.Organization);
            return;
        }
        SceneManager.LoadScene(SceneNames.Formation);
    }

    void Shake(int index, string message)
    {
        if (shakeTime > 0f && shakeIndex >= 0) StopShake();
        shakeIndex = index;
        shakeTime = 0.3f;
        shakeBaseY = cards[index].Rect.anchoredPosition.y;
        if (notice != null) notice.text = message;
    }

    void StopShake()
    {
        RectTransform rt = cards[shakeIndex].Rect;
        rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, shakeBaseY);
        shakeTime = 0f;
    }

    void Back()
    {
        if (leaving) return;
        leaving = true;
        SceneManager.LoadScene(SceneNames.Title);
    }

    void Refresh()
    {
        for (int i = 0; i < cards.Length; i++)
        {
            bool on = footerFocus < 0 && i == focus;
            cards[i].Line.effectColor = on ? Focus : new Color(1f, 1f, 1f, 0.25f);
            cards[i].Line.effectDistance = on ? new Vector2(5f, -5f) : new Vector2(2f, -2f);
        }
        for (int i = 0; i < footer.Count; i++) RuntimeUi.PaintChoice(footer[i], i == footerFocus, i == footerFocus);
        RuntimeUi.ClearUiSelection();
    }
}

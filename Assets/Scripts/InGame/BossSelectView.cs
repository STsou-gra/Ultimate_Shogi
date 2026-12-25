using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// 討伐任務のボス選択の画面（Prototype の src/scenes/BossSelectScene.js）。BossSelect シーンに置く。
// タイトル画面（TitleView）の「討伐任務」・結果画面の「ボス選択へ」・駒の編成の画面の「◀ ボス選択へ」で、このシーンへ移る。
// ボスのカード（BossCardView）はシーンのヒエラルキーに、ボスの数だけ並べてある。一番右は選べない「coming soon！」のカード。
// ボスを足したときは、カードを複製して bossId を変える（文はボスの定義から入る）。
// まだ移植していないボス（BossDef.Implemented = false）のカードは選べない（「準備中」）。
// 難易度のあるボス（今は全部）は、先に難易度を選ぶ（KishiLevelPicker）。
// ボスを選ぶと駒の編成の画面（Formation シーン）へ進む。棋士（本将棋型のボス）は編成がないので、魔法スキルの編成の画面（OrganizationScene）へ進む。
// シーンにカードのないボス（棋士・要塞・飛竜）は、ボスのカードを複製して足す（AddMissingCards）。
// カードは一度に 4 枚（VisibleCards）まで見せる。それより多いときは、端のカードからさらに端の方へ選ぶと 1 枚ずつずれる。
// まだ隠れているカードがある側には「◀」「▶」のボタンを出す（マウスではこれでずらす）
// 操作：マウス、またはキーボード・パッド（← → で選ぶ・↓ で下のボタンへ・Enter / A で決定・Esc / B で戻る）。「◀ タイトルに戻る」（Esc）でタイトル画面へ戻る
// 右下の「ランキング」（キーボード R・パッド Y）で、選んでいるボスの本日のランキングを出す（RaidRankingView。ボタンは実行時に作る）
// 右上の「チュートリアル」（キーボード T・パッド X、カードから ↑）で、討伐任務の動かし方のチュートリアルへ進む
// （RaidTutorialPicker で合戦将棋型・本将棋型を選ぶ。GameSystem.Tutorial.cs。終わるとこの画面へ戻る。ボタンは実行時に作る）
// 展示の「討伐任務だけ」（ExhibitionConfig.raidOnly）：設定のボス（raidBosses）のカードだけをその順に並べ、
// ボスを選ぶと駒の配置・錬成駒・魔法を自動で決めてすぐ対局する（ExhibitionSetup.StartRaid）
public class BossSelectView : MonoBehaviour
{
    static readonly Color Focus = RuntimeUi.ArcadeYellow;
    const int VisibleCards = 4;     // 一度に見せるカードの数（4 枚で枠の幅にちょうど収まる）
    const float CardGap = 36f;      // カードの間
    const float SlideSpeed = 14f;   // ずれる動きの速さ

    [Header("References（シーンに置いた部品）")]
    [SerializeField] private BossCardView[] cards;   // 左から順に
    [SerializeField] private TextMeshProUGUI notice;
    [SerializeField] private Button backButton;

    int focus;                                         // 選んでいるカード
    readonly List<Button> footer = new List<Button>(); // カードの下のボタン（左から順に）。十字キーの ↓ で移り、A で押す
    int firstVisible;                                  // 見えている一番左のカード
    float slide;                                       // 今の並びの位置（firstVisible へなめらかに近づく）
    Button prevButton, nextButton;                     // 「◀」「▶」（カードが全部見えているときは作らない）
    const int OnCards = -1, OnTutorial = -2;
    int footerFocus = OnCards;                         // 選んでいる下のボタン（OnCards = カード・OnTutorial = 右上の「チュートリアル」を選んでいる）
    Button tutorialButton;                             // 右上の「チュートリアル」
    TextMeshProUGUI tutorialLabel;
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
        BuildCardWindow();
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
        AddTutorialButton();
        if (notice != null) notice.text = "";
        Transform guide = transform.root.Find("Box/Guide"); // シーンの説明の文は出さない
        if (guide != null) guide.gameObject.SetActive(false);
        KeyHintText.Set(transform.root.Find("Keys"), "十字キー：選ぶ　　A：決定　　B：タイトルに戻る", "← →：選ぶ　　Enter：決定　　Esc：タイトルに戻る");
        BossDef last = BossDefs.ById(MatchSetup.LastBossId); // 難易度違いの定義なら、元のボスのカード
        focus = System.Array.FindIndex(cards, c => c.Selectable && last != null && c.BossId == last.GroupId);
        if (focus < 0) focus = Mathf.Max(0, System.Array.FindIndex(cards, c => c.Selectable));
        Refresh();
        slide = firstVisible; // 開いたときは動かさずに出す
        LayOut();
    }

    // 「ランキング」のボタンを、「◀ タイトルに戻る」の反対側（右下）に足す
    void AddRankingButton()
    {
        if (backButton == null) return;
        RectTransform back = (RectTransform)backButton.transform;
        Button b = RuntimeUi.CreateButton("Ranking", back.parent, RuntimeUi.ArcadeOff, "", 30f, RuntimeUi.LoadFont(), out TextMeshProUGUI label);
        KeyHintText.Set(label, $"ランキング [{PadInput.Name(PadInput.Button.Y)}]", "ランキング [R]");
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

    // 「チュートリアル」のボタンを、見出しの右（カードの上）に足す
    void AddTutorialButton()
    {
        if (backButton == null || TutorialChoices().Count == 0) return;
        Transform box = backButton.transform.parent;
        tutorialButton = RuntimeUi.CreateButton("Tutorial", box, RuntimeUi.ArcadeRed, "", 32f, RuntimeUi.LoadFont(), out tutorialLabel);
        tutorialLabel.richText = true;
        RuntimeUi.Place((RectTransform)tutorialButton.transform, new Vector2(1f, 1f), new Vector2(28f, 36f), new Vector2(360f, 112f));
        tutorialButton.onClick.AddListener(OpenTutorial);
        // 「STEP 1 / 3」（展示では出さない）は、ボタンの左へ寄せる
        Transform step = transform.root.Find("Box/Step");
        if (step != null) ((RectTransform)step).anchoredPosition += new Vector2(-380f, 0f);
    }

    // 「チュートリアル」のボタンの色と文字。目立つように、選んでいないときも赤。キーの名前は、最後に使った機器（キーボード・パッド）に合わせる
    void PaintTutorialButton()
    {
        if (tutorialButton == null) return;
        bool on = footerFocus == OnTutorial;
        string key = PadInput.ShowPadLabelsFor(-1) ? PadInput.Name(PadInput.Button.X) : "T";
        tutorialButton.image.color = on ? Focus : RuntimeUi.ArcadeRed;
        tutorialLabel.color = on ? RuntimeUi.ArcadeInk : Color.white;
        tutorialLabel.text = $"<size=72%>はじめての方へ</size>\nチュートリアル [{key}]";
    }

    // チュートリアルで選べる型：この画面にカードのあるボスから（合戦将棋型は赤鬼王で練習する）
    List<RaidTutorialPicker.Choice> TutorialChoices()
    {
        List<RaidTutorialPicker.Choice> list = new List<RaidTutorialPicker.Choice>();
        List<string> kassen = new List<string>();
        BossDef kishi = null;
        foreach (BossCardView c in cards)
        {
            if (!c.Selectable) continue;
            if (c.Def.IsShogiBoss) kishi = c.Def;
            else kassen.Add(c.Def.Name);
        }
        if (kassen.Count > 0)
        {
            list.Add(new RaidTutorialPicker.Choice
            {
                Boss = BossDefs.Akaoni, Title = "合戦将棋型", Bosses = string.Join("・", kassen),
                Text = "あなたが王将になって動く！\n敵の攻撃をよけて戦おう",
            });
        }
        if (kishi != null)
        {
            list.Add(new RaidTutorialPicker.Choice
            {
                Boss = kishi, Title = "本将棋型", Bosses = kishi.Name,
                Text = "本来の将棋に近い操作\n1 手ずつ交互に指す",
            });
        }
        return list;
    }

    void OpenTutorial()
    {
        if (leaving || tutorialButton == null) return;
        leaving = true; // 開いている間は、下の画面の操作を止める
        List<RaidTutorialPicker.Choice> choices = TutorialChoices();
        BossDef on = cards[focus].Def;
        int at = choices.FindIndex(c => on != null && c.Boss.IsShogiBoss == on.IsShogiBoss); // 選んでいるカードのボスの型から
        RaidTutorialPicker.Open(choices, at, boss =>
        {
            MatchSetup.LastBossId = boss.Id; // 戻ってきたときに、このボスのカードを選んでおく
            MatchSetup.SetRaidTutorial(boss.Id);
            SceneTransition.Load(SceneNames.Match);
        }, () =>
        {
            leaving = false;
            openedFrame = Time.frameCount; // 閉じたキー（Esc・B）を「タイトルに戻る」として読まない
        });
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

    // シーンにカードのないボス（BossDefs.All にあるもの）は、ボスのカードを複製して「coming soon！」の前に足す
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
        cards = list.ToArray();
    }

    // 展示の「討伐任務だけ」：設定のボスのカードだけを設定の順に残し（「coming soon！」も隠す）
    void KeepExhibitionCards()
    {
        if (cards.Length == 0) return;
        // 編成の画面を通らないので「STEP 1 / 3」は出さない（シーンの Box/Step）
        Transform step = transform.root.Find("Box/Step");
        if (step != null) step.gameObject.SetActive(false);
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
    }

    // カードが VisibleCards 枚より多いとき：カードを、はみ出した分を隠す枠（CardWindow）に入れ、両側に「◀」「▶」を足す
    void BuildCardWindow()
    {
        if (cards.Length <= VisibleCards) return;
        RectTransform first = cards[0].Rect;
        Transform box = first.parent;
        GameObject obj = new GameObject("CardWindow", typeof(RectTransform), typeof(RectMask2D));
        RectTransform window = (RectTransform)obj.transform;
        window.SetParent(box, false);
        window.SetSiblingIndex(first.GetSiblingIndex());
        // 選んでいるカードの枠線・揺れが切れないように、少し大きくする（隣のカードは見えない幅）
        float width = VisibleCards * first.sizeDelta.x + (VisibleCards - 1) * CardGap;
        float y = first.anchoredPosition.y;
        window.sizeDelta = new Vector2(width + CardGap - 4f, first.sizeDelta.y + 40f);
        window.anchoredPosition = new Vector2(0f, y);
        foreach (BossCardView c in cards)
        {
            c.transform.SetParent(window, false);
            c.Rect.anchoredPosition = Vector2.zero;
        }
        prevButton = ScrollButton(box, "Prev", "◀", -1, y);
        nextButton = ScrollButton(box, "Next", "▶", 1, y);
    }

    Button ScrollButton(Transform parent, string name, string label, int d, float y)
    {
        Button b = RuntimeUi.CreateButton(name, parent, RuntimeUi.ArcadeOff, label, 40f, RuntimeUi.LoadFont(), out _);
        RectTransform rt = (RectTransform)b.transform;
        rt.sizeDelta = new Vector2(60f, 150f);
        rt.anchoredPosition = new Vector2(d * 916f, y);
        b.onClick.AddListener(() => Scroll(d));
        return b;
    }

    // 「◀」「▶」：1 枚ずらす。選んでいるカードが隠れるときは、見えている端のカードを選ぶ
    void Scroll(int d)
    {
        if (leaving) return;
        firstVisible = Mathf.Clamp(firstVisible + d, 0, Mathf.Max(0, cards.Length - VisibleCards));
        focus = Mathf.Clamp(focus, firstVisible, firstVisible + VisibleCards - 1);
        Refresh();
    }

    // 横に等間隔で並べる（4 枚までなら中央に、多ければ slide の位置から）。縦は揺れ（Shake）が動かすので変えない
    void LayOut()
    {
        int shown = Mathf.Min(cards.Length, VisibleCards);
        for (int i = 0; i < cards.Length; i++)
        {
            RectTransform rt = cards[i].Rect;
            rt.anchoredPosition = new Vector2((i - slide - (shown - 1) / 2f) * (rt.sizeDelta.x + CardGap), rt.anchoredPosition.y);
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

        if (!Mathf.Approximately(slide, firstVisible))
        {
            slide = Mathf.Lerp(slide, firstVisible, 1f - Mathf.Exp(-SlideSpeed * Time.unscaledDeltaTime));
            if (Mathf.Abs(slide - firstVisible) < 0.002f) slide = firstVisible;
            LayOut();
        }

        Keyboard k = Keyboard.current;
        if (leaving || Time.frameCount == openedFrame || cards.Length == 0) return; // 開いたキー（Enter・A）を決定として読まない
        // パッド：十字キー・左スティックの左右で選んで A。下で下のボタンへ、上でカードへ戻る。B でも戻る
        if ((k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft) MoveSide(-1);
        if ((k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight) MoveSide(1);
        if ((k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown)
        {
            if (footerFocus == OnTutorial) { footerFocus = OnCards; Refresh(); }
            else if (footerFocus == OnCards) { footerFocus = RuntimeUi.NearestByX(footer, cards[focus].transform); Refresh(); }
        }
        else if ((k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp)
        {
            if (footerFocus >= 0) { footerFocus = OnCards; Refresh(); }
            else if (footerFocus == OnCards && tutorialButton != null) { footerFocus = OnTutorial; Refresh(); }
        }
        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || PadInput.MenuOk)
        {
            if (footerFocus >= 0) footer[footerFocus].onClick.Invoke();
            else if (footerFocus == OnTutorial) OpenTutorial();
            else Choose(focus);
        }
        else if ((k != null && k.rKey.wasPressedThisFrame) || PadInput.Pressed(PadInput.Button.Y)) OpenRanking();
        else if ((k != null && k.tKey.wasPressedThisFrame) || PadInput.Pressed(PadInput.Button.X)) OpenTutorial();
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack) Back();
    }

    // 左右：見えている端のカードからさらに端の方へは、1 枚ずれる（Refresh）。一番端のカードからは反対の端へ回る。下のボタンは並びの中だけで動く
    void MoveSide(int d)
    {
        if (footerFocus == OnTutorial) return;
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
        footerFocus = OnCards;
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
            SceneTransition.Load(SceneNames.Organization);
            return;
        }
        SceneTransition.Load(SceneNames.Formation);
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
        SceneTransition.Load(SceneNames.Title);
    }

    void Refresh()
    {
        // 選んでいるカードが見えるところまでずらす
        firstVisible = Mathf.Clamp(firstVisible, Mathf.Max(0, focus - VisibleCards + 1), focus);
        if (prevButton != null) prevButton.gameObject.SetActive(firstVisible > 0);
        if (nextButton != null) nextButton.gameObject.SetActive(firstVisible + VisibleCards < cards.Length);
        for (int i = 0; i < cards.Length; i++)
        {
            bool on = footerFocus == OnCards && i == focus;
            cards[i].Line.effectColor = on ? Focus : new Color(1f, 1f, 1f, 0.25f);
            cards[i].Line.effectDistance = on ? new Vector2(5f, -5f) : new Vector2(2f, -2f);
        }
        for (int i = 0; i < footer.Count; i++) RuntimeUi.PaintChoice(footer[i], i == footerFocus, i == footerFocus);
        PaintTutorialButton();
        RuntimeUi.ClearUiSelection();
    }
}

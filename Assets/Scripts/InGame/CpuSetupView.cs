using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

// CPU と対戦の設定の画面（Prototype の src/scenes/ModeScene.js の CPU の設定）。CpuSetup シーンに置く。
// 対戦モードの画面（ModeSelectView）の「CPU と対戦」で、このシーンへ移る。
//  ・対戦相手（展示の設定 ExhibitionConfig の CpuOpponentDef。2 体以上あるときだけ出す）を選ぶ
//  ・自分が先手か後手か・CPU の強さ（Lv0〜Lv2）を選ぶ → 魔法の編成（人の分だけ。CPU は自分で選ぶ。OrganizationScene）
// 対戦相手を選ぶと、手番・強さ・戦闘型は相手の定義のものになる（手番・強さの行は選べなくなる）。「指定なし」なら今までどおり自分で選ぶ。
// 選んだ設定は MatchSetup に入れる（前回の設定を覚えている）。
// ボタンなどの部品はシーンのヒエラルキーに置いてあり、このクラスは参照して動かすだけ（levelButtons は Lv0 から順に）。
// 対戦相手の行だけは実行時に作る（RuntimeUi。シーンのファイルは変えない）。
// 操作：マウス、またはキーボード・パッド（↑ ↓ で行を移る・← → で変える・Enter / A で決定・Esc / B で戻る）。
// 一番下の行は「戻る」と「編成へ」が並び、← → で移る
public class CpuSetupView : MonoBehaviour
{
    [Header("References（シーンに置いた部品）")]
    [SerializeField] private Button firstButton;      // 先手
    [SerializeField] private Button secondButton;     // 後手
    [SerializeField] private Button[] levelButtons;   // CpuLevels.Min から順に
    [SerializeField] private TextMeshProUGUI levelNote;
    [SerializeField] private Button startButton;
    [SerializeField] private Button backButton;

    // 行（上から順）。対戦相手の行は相手が 2 体以上あるときだけ、手番・強さの行は相手を選んでいないときだけ動ける
    const int RowOpponent = 0, RowSide = 1, RowLevel = 2, RowStart = 3;
    const int RowBack = 4; // 「戻る」。RowStart と同じ段の左（← → で行き来する）

    int row = RowStart;
    PlayerType side;      // 自分で選んだ手番（「指定なし」のとき使う）
    int level;            // 自分で選んだ強さ
    int openedFrame;
    bool leaving;

    // 対戦相手（0 = 指定なし、1〜 = opponents[i - 1]）
    readonly List<CpuOpponentDef> opponents = new List<CpuOpponentDef>();
    int opponentIndex;
    Button opponentButton, opponentPrev, opponentNext;
    TextMeshProUGUI opponentText;
    TextMeshProUGUI loadoutNote;
    string loadoutNoteDefault;

    bool HasOpponentRow => opponentButton != null;
    CpuOpponentDef Opponent => opponentIndex > 0 && opponentIndex <= opponents.Count ? opponents[opponentIndex - 1] : null;

    void Awake()
    {
        openedFrame = Time.frameCount;
        RuntimeUi.EnsureEventSystem();
        side = MatchSetup.HumanSide;
        level = MatchSetup.CpuLevel;
        BuildOpponentRow();
        firstButton.onClick.AddListener(() => { if (Opponent != null) return; side = PlayerType.Player1; row = RowSide; Refresh(); });
        secondButton.onClick.AddListener(() => { if (Opponent != null) return; side = PlayerType.Player2; row = RowSide; Refresh(); });
        for (int i = 0; i < levelButtons.Length; i++)
        {
            int lv = CpuLevels.Min + i;
            levelButtons[i].onClick.AddListener(() => { if (Opponent != null) return; level = lv; row = RowLevel; Refresh(); });
        }
        startButton.onClick.AddListener(StartMatch);
        if (backButton != null) backButton.onClick.AddListener(Back);
        KeyHintText.Set(transform.root.Find("Keys"), "十字キー：選ぶ　　A：決定　　B：戻る", "← → ↑ ↓：選ぶ　　Enter：決定　　Esc：戻る");
        Refresh();
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        if (leaving || Time.frameCount == openedFrame) return; // 開いたキー（Enter・A）を決定として読まない
        // パッド：十字キー・左スティックの上下で行、左右で値を選び、A で開始、B で戻る
        bool left = (k != null && (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame)) || PadInput.MenuLeft;
        bool right = (k != null && (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame)) || PadInput.MenuRight;
        if ((k != null && (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame)) || PadInput.MenuUp) { MoveRow(-1); Refresh(); }
        if ((k != null && (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame)) || PadInput.MenuDown) { MoveRow(1); Refresh(); }
        if (left || right)
        {
            int d = right ? 1 : -1;
            if (row == RowOpponent) StepOpponent(d);
            else if (row == RowSide) side = side == PlayerType.Player1 ? PlayerType.Player2 : PlayerType.Player1;
            else if (row == RowLevel) level = CpuLevels.Clamp(level + d);
            else if (row == RowStart && left && backButton != null) row = RowBack;
            else if (row == RowBack && right) row = RowStart;
            Refresh();
        }
        if ((k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame)) || PadInput.MenuOk)
        {
            if (row == RowBack) Back();
            else StartMatch();
        }
        else if ((k != null && k.escapeKey.wasPressedThisFrame) || PadInput.MenuBack) Back();
    }

    // いま動ける行（上から順）
    List<int> Rows()
    {
        List<int> rows = new List<int>();
        if (HasOpponentRow) rows.Add(RowOpponent);
        if (Opponent == null) { rows.Add(RowSide); rows.Add(RowLevel); }
        rows.Add(RowStart);
        return rows;
    }

    void MoveRow(int d)
    {
        List<int> rows = Rows();
        int i = rows.IndexOf(row);
        if (i < 0) i = rows.Count - 1; // 「戻る」は「編成へ」と同じ段
        row = rows[((i + d) % rows.Count + rows.Count) % rows.Count];
    }

    void StepOpponent(int d)
    {
        int n = opponents.Count + 1;
        opponentIndex = ((opponentIndex + d) % n + n) % n;
    }

    void StartMatch()
    {
        if (leaving) return;
        leaving = true;
        CpuOpponentDef opponent = Opponent;
        if (opponent != null) MatchSetup.SetVsCpuOpponent(opponent);
        else MatchSetup.SetVsCpu(side, level);
        SceneTransition.Load(SceneNames.Organization);
    }

    // 対戦モードの画面へ戻る
    void Back()
    {
        if (leaving) return;
        leaving = true;
        SceneTransition.Load(SceneNames.ModeSelect);
    }

    void Refresh()
    {
        CpuOpponentDef opponent = Opponent;
        bool locked = opponent != null;
        if (locked && (row == RowSide || row == RowLevel)) row = RowOpponent;

        // 相手を選んでいるときは、相手の定義の手番・強さを見せる（選べない）
        PlayerType shownSide = locked ? opponent.humanSide : side;
        int shownLevel = locked ? CpuLevels.Clamp(opponent.level) : level;

        bool first = shownSide == PlayerType.Player1;
        firstButton.interactable = !locked;
        secondButton.interactable = !locked;
        ModeSelectView.Paint(firstButton, first, row == RowSide && first);
        ModeSelectView.Paint(secondButton, !first, row == RowSide && !first);
        for (int i = 0; i < levelButtons.Length; i++)
        {
            bool on = CpuLevels.Min + i == shownLevel;
            levelButtons[i].interactable = !locked;
            ModeSelectView.Paint(levelButtons[i], on, row == RowLevel && on);
        }
        ModeSelectView.Paint(startButton, row != RowBack, row == RowStart);
        ModeSelectView.Paint(backButton, row == RowBack, row == RowBack);

        if (HasOpponentRow)
        {
            opponentText.text = opponent != null ? $"{opponent.Label}<size=70%>（{opponent.Ruleset.Name}）</size>" : "指定なし（手番・強さを選ぶ）";
            ModeSelectView.Paint(opponentButton, true, row == RowOpponent);
            ModeSelectView.Paint(opponentPrev, false, false);
            ModeSelectView.Paint(opponentNext, false, false);
        }

        if (levelNote != null)
        {
            // 相手の説明が長くても強さのボタンに重ならないように、枠に収まるまで字を小さくする
            if (!levelNote.enableAutoSizing)
            {
                levelNote.fontSizeMax = levelNote.fontSize;
                levelNote.fontSizeMin = levelNote.fontSize * 0.6f;
                levelNote.enableAutoSizing = true;
            }
            if (opponent == null) levelNote.text = CpuLevels.Note(shownLevel);
            else levelNote.text = string.IsNullOrEmpty(opponent.description) ? CpuLevels.Note(shownLevel) : opponent.description.Replace("\n", " ");
        }
        if (loadoutNote != null)
        {
            string problem;
            loadoutNote.text = opponent != null && opponent.loadout != null && opponent.loadout.IsComplete(out problem)
                ? $"魔法スキルの編成は、あなたの分だけ選びます（CPU は「{opponent.loadout.Label}」で戦います）"
                : loadoutNoteDefault;
        }
        RuntimeUi.ClearUiSelection();
    }

    // ------------------------------------------------------------
    //  対戦相手の行（ExhibitionConfig の相手が 2 体以上あるときだけ作る）
    // ------------------------------------------------------------

    void BuildOpponentRow()
    {
        opponents.AddRange(ExhibitionConfig.Current.Opponents);
        if (opponents.Count < 2)
        {
            opponents.Clear();
            return;
        }
        // 前回選んだ相手（タイトルの「すぐに遊ぶ」の相手を含む）を選んでおく
        CpuOpponentDef last = ExhibitionConfig.Current.OpponentById(MatchSetup.CpuOpponentId);
        opponentIndex = last != null ? opponents.IndexOf(last) + 1 : 0;

        Transform parent = firstButton.transform.parent;
        Transform title = parent.Find("Title");
        Transform sideLabel = parent.Find("SideLabel");
        Transform levelLabel = parent.Find("LevelLabel");
        Transform loadoutNoteObj = parent.Find("LoadoutNote");
        if (loadoutNoteObj != null)
        {
            loadoutNote = loadoutNoteObj.GetComponent<TextMeshProUGUI>();
            if (loadoutNote != null) loadoutNoteDefault = loadoutNote.text;
        }

        // 行を 1 つ足す分、上の行を詰める（タイトル +40・手番 -20・強さ +10・強さの説明 +10）
        Shift(title, 40f);
        Shift(sideLabel, -20f);
        Shift(firstButton != null ? firstButton.transform : null, -20f);
        Shift(secondButton != null ? secondButton.transform : null, -20f);
        Shift(levelLabel, 10f);
        foreach (Button b in levelButtons) Shift(b != null ? b.transform : null, 10f);
        Shift(levelNote != null ? levelNote.transform : null, 10f);
        // 相手の説明が右の帯にかからないように、強さの説明の欄を強さのボタンの幅（-330〜630）に合わせる
        if (levelNote != null) levelNote.rectTransform.sizeDelta = new Vector2(960f, levelNote.rectTransform.sizeDelta.y);

        float y = 280f;
        // 見出し：「あなたの手番」と同じ見た目（複製して文字だけ変える）
        TextMeshProUGUI heading;
        if (sideLabel != null && sideLabel.GetComponent<TextMeshProUGUI>() != null)
        {
            heading = Instantiate(sideLabel.GetComponent<TextMeshProUGUI>(), parent);
            heading.name = "OpponentLabel";
        }
        else heading = RuntimeUi.CreateText("OpponentLabel", parent, "", 38f, Color.white, TextAlignmentOptions.Center, RuntimeUi.LoadDisplayFont());
        heading.text = "対戦相手";
        RuntimeUi.Place(heading.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(360f, 70f));
        heading.rectTransform.anchoredPosition = new Vector2(-560f, y);

        // ◀ ［相手の名前］ ▶（手番の行のボタンと同じ横幅 -340〜570 に並べる）
        TMP_FontAsset font = RuntimeUi.LoadDisplayFont();
        TextMeshProUGUI unused;
        opponentPrev = RuntimeUi.CreateButton("OpponentPrev", parent, RuntimeUi.GrayButton, "◀", 34f, font, out unused);
        PlaceAt(opponentPrev, -300f, y, 80f);
        opponentButton = RuntimeUi.CreateButton("Opponent", parent, RuntimeUi.GrayButton, "", 34f, font, out opponentText);
        PlaceAt(opponentButton, 115f, y, 710f);
        opponentNext = RuntimeUi.CreateButton("OpponentNext", parent, RuntimeUi.GrayButton, "▶", 34f, font, out unused);
        PlaceAt(opponentNext, 530f, y, 80f);

        opponentPrev.onClick.AddListener(() => { StepOpponent(-1); row = RowOpponent; Refresh(); });
        opponentButton.onClick.AddListener(() => { StepOpponent(1); row = RowOpponent; Refresh(); });
        opponentNext.onClick.AddListener(() => { StepOpponent(1); row = RowOpponent; Refresh(); });
    }

    static void PlaceAt(Button b, float x, float y, float width)
    {
        RectTransform rt = (RectTransform)b.transform;
        RuntimeUi.Place(rt, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, 90f));
        rt.anchoredPosition = new Vector2(x, y);
    }

    static void Shift(Transform t, float dy)
    {
        RectTransform rt = t as RectTransform;
        if (rt != null) rt.anchoredPosition += new Vector2(0f, dy);
    }
}

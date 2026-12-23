using UnityEngine;
using UnityEngine.UI;
using TMPro;

// ボス選択の画面のカード（BossSelect シーンのヒエラルキーに置く）。BossSelectView が cards に並べて使う。
//  ・bossId：BossDefs のボスの Id。comingSoon のカードは選べない（「coming soon！」）
//  ・Bind で、ボスの定義（BossDefs）から名前・HP・説明などの文を入れる（定義を直すと表示も変わる）
//  ・準備中のボス（BossDef.Implemented = false）は、絵の代わりに頭文字を出し、文を灰色にする
public class BossCardView : MonoBehaviour
{
    static readonly Color ReadyColor = RuntimeUi.ArcadeInk;
    static readonly Color NotReadyColor = new Color(0.1f, 0.1f, 0.12f, 1f);

    [SerializeField] private string bossId;
    [SerializeField] private bool comingSoon;
    [SerializeField] private Button button;
    [SerializeField] private Outline line;
    [SerializeField] private Image background;
    [SerializeField] private Image band;
    [SerializeField] private Image art;               // ボスの絵（盤上と同じ絵）
    [SerializeField] private TextMeshProUGUI glyph;   // まだ遊べないボスの頭文字
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI infoText;
    [SerializeField] private TextMeshProUGUI descriptionText;

    public string BossId => bossId;
    public bool ComingSoon => comingSoon;
    public Button Button => button;
    public Outline Line => line;
    public RectTransform Rect => (RectTransform)transform;
    public BossDef Def => comingSoon ? null : BossDefs.ById(bossId);

    // 選べるか（定義があって、移植済み）
    public bool Selectable => Def != null && Def.Implemented;

    // シーンにカードのないボス（BossSelectView が既存のカードを複製して使う）：表示するボスを入れ替える
    public void SetBoss(string id)
    {
        bossId = id ?? "";
        comingSoon = false;
    }

    // 難易度ごとの HP（「100 / 200 / 300」。どの難易度でも同じなら 1 つだけ）
    static string LevelHps(BossDef def)
    {
        string[] hps = new string[def.LevelCount];
        for (int i = 0; i < hps.Length; i++) hps[i] = BossDefs.OfLevel(def, i).Hp.ToString();
        return System.Array.TrueForAll(hps, h => h == hps[0]) ? hps[0] : string.Join("/", hps);
    }

    public void Bind()
    {
        BossDef def = Def;
        if (comingSoon || def == null) return;
        Color color = RuntimeUi.Hex(def.Color);
        bool ready = def.Implemented;
        if (background != null) background.color = ready ? ReadyColor : NotReadyColor;
        if (band != null) band.color = RuntimeUi.WithAlpha(color, ready ? 0.3f : 0.12f);
        // 盤上の絵のないボス（棋士：本将棋型で、盤上にボスの絵を出さない）は、絵の代わりに頭文字を大きく出す
        bool hasArt = ready && !def.IsShogiBoss;
        if (art != null) art.gameObject.SetActive(hasArt);
        // 盤上と同じ駒の絵（Effect/BossSprites.cs）。シーンにないボス（要塞）は赤鬼王のカードの複製なので、ここで入れ替わる
        if (art != null && hasArt)
        {
            art.sprite = MagicSprites.BossSprite(def.Id);
            art.preserveAspect = true;
        }
        if (glyph != null)
        {
            glyph.gameObject.SetActive(!hasArt);
            glyph.text = def.Name.Substring(0, 1);
            glyph.color = RuntimeUi.WithAlpha(color, ready ? 0.95f : 0.5f);
        }

        Color text = ready ? Color.white : new Color(0.62f, 0.62f, 0.62f, 1f);
        if (nameText != null)
        {
            nameText.text = def.Name;
            nameText.color = text;
        }
        if (titleText != null)
        {
            titleText.text = def.Title ?? "";
            titleText.color = ready ? new Color(1f, 0.8f, 0.74f, 1f) : text;
        }
        if (infoText != null)
        {
            BattleRuleset r = BattleRulesets.ById(def.RulesetId);
            infoText.text = ready && def.IsShogiBoss
                ? "本将棋型　｜　王将と魔法で挑む\nNORMAL・HARD・EX-HARD　魔法の入門"
                : ready && def.IsFortress
                ? $"アドベンチャー　｜　全 {FortressRules.BossFloor} 階層\n{def.PieceName} HP {LevelHps(def)}・王将 1 枚から\n難易度 {def.LevelCount} 段階"
                : ready && def.HasLevels
                ? $"HP {LevelHps(def)}　｜　{def.W}×{def.H} マス\n{(def.KingOnlyStart ? "王将 1 枚から" : $"チームコスト上限 {def.CostLimit}")}・錬成駒 {def.ForgeSlots} 種\n難易度 {def.LevelCount} 段階"
                : ready
                ? $"HP {def.Hp}　｜　{def.W}×{def.H} マス　｜　{(r != null ? r.Name : def.RulesetId)}\nチームコスト上限 {def.CostLimit}・錬成駒 {def.ForgeSlots} 種"
                : "<color=#FFD54A>準備中</color>（まだ選べません）";
            infoText.color = text;
        }
        if (descriptionText != null)
        {
            descriptionText.text = def.Description;
            descriptionText.color = ready ? new Color(0.88f, 0.88f, 0.88f, 1f) : text;
        }
    }
}

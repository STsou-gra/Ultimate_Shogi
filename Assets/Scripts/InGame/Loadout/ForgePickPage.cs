using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// 錬成駒を選ぶページ（プレハブ Assets/Prefabs/Loadout/ForgePage.prefab）。対局中に錬成できる駒を RaidRules.ForgePickMax 種まで自由に選ぶ。
// 討伐任務は Formation シーン（FormationView）、通常対局は OrganizationScene（DeckSelectController）で使う。
//  ・カードを押すと選ぶ／外す。必ず入れる駒（要塞の歩・狙撃手）は「必須」で外せない。いっぱいのとき・外せないときは揺らして、上の 1 行に理由を出す
//  ・コストの数字の色はランク（RaidRules.ForgeRankOf。水色 … 軽い／黄 … 重い／紫 … とても重い）。対局中のリングと同じ色
public class ForgePickPage : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI guide;           // 見出しの右の 1 行（あと何種・注意）
    [SerializeField] private FormationPieceButton[] cards;    // RaidRules.ForgePickTypes の駒

    readonly List<PieceType> picks = new List<PieceType>();
    PieceType[] required = new PieceType[0];
    string notice = "";

    public List<PieceType> Picks => new List<PieceType>(picks);
    public Button FirstButton => cards[0].Button;

    public static int CostOf(PieceType type)
    {
        RaidForgeOption? r = RaidRules.ForgeRecipeOf(type);
        return r.HasValue ? r.Value.Cost : 0;
    }

    // listen：ボタンに操作を付ける（カーソル・画面を離れる間の無視は、画面のクラスが受け持つ）。changed：選び直したとき
    public void Setup(Action<Button, Action> listen, Action changed)
    {
        foreach (FormationPieceButton card in cards)
        {
            PieceType type = card.Type;
            card.Bind(CostOf(type), Array.IndexOf(RaidRules.BasicPalette, type) >= 0 ? "" : LoadoutArt.Energy, SkillRanks.ColorOf(RaidRules.ForgeRankOf(type)));
            listen(card.Button, () => { Toggle(type); changed(); });
        }
        foreach (PieceType t in RaidRules.ForgePickTypes)
        {
            if (!Array.Exists(cards, c => c.Type == t)) Debug.LogWarning($"錬成駒「{PieceNames.Full(t)}」のカードが ForgePage にありません");
        }
    }

    // def：討伐任務のボス（通常対局は null）
    public void Open(BossDef def, IEnumerable<PieceType> from)
    {
        required = RaidRules.RequiredForge(def);
        picks.Clear();
        picks.AddRange(RaidRules.ForgePicksOf(def, from));
        notice = "";
        Refresh();
    }

    public bool IsRequired(PieceType type) => Array.IndexOf(required, type) >= 0;

    // カーソルのあるカードの駒（なければ null）
    public PieceType? TypeOf(Button focused)
    {
        FormationPieceButton card = Array.Find(cards, c => c.Button == focused);
        return card != null ? card.Type : (PieceType?)null;
    }

    void Toggle(PieceType type)
    {
        notice = "";
        if (IsRequired(type)) notice = $"このボスでは、{PieceNames.Full(type)}は外せない";
        else if (picks.Remove(type)) { }
        else if (picks.Count >= RaidRules.ForgePickMax) notice = "枠がいっぱい：選んでいる駒を外してから選ぶ";
        else picks.Add(type);
        if (notice != "") LoadoutArt.Shake(Array.Find(cards, c => c.Type == type));
        Refresh();
    }

    void Refresh()
    {
        foreach (FormationPieceButton card in cards)
        {
            bool on = picks.Contains(card.Type);
            card.Paint(on ? FormationPieceButton.Look.Picked : FormationPieceButton.Look.Normal);
            card.SetStatus(IsRequired(card.Type) ? "必須" : on ? "✓ 選択中" : "", Color.white);
        }
        int left = RaidRules.ForgePickMax - picks.Count;
        guide.text = notice != "" ? $"<color=#FFD400>{notice}</color>"
            : $"{RaidRules.ForgePickMax} 種まで自由に選べる　" + (left > 0 ? $"<color=#FFD400>あと {left} 種</color>" : $"<color=#69F0AE>✓ {RaidRules.ForgePickMax} / {RaidRules.ForgePickMax}</color>");
    }

    // 説明欄に type を出す
    public void ShowDetail(LoadoutDetailView detail, PieceType type, bool raid)
    {
        bool giant = PieceRules.IsGiant(type);
        string note = (IsRequired(type) ? "<color=#FFD400>必須</color>：このボスを倒すのに要る" : picks.Contains(type) ? "<color=#FFD400>選択中</color>" : "選ぶと、対局中に錬成できる")
            + (giant ? "\n置くときは、中央のマスを選ぶ" : "");
        detail.ShowPiece(type, CostOf(type), LoadoutArt.Energy, TagsOf(type, raid), note);
    }

    // 名前の下の札。raid：討伐任務（ボスへのダメージも出す）
    public static string[] TagsOf(PieceType type, bool raid)
    {
        List<string> tags = new List<string>();
        if (PieceRules.IsBossPiece(type)) tags.Add("ボスの駒");
        else if (type != RaidRules.KingType && Array.IndexOf(RaidRules.BasicPalette, type) < 0) tags.Add("オリジナル駒");
        if (PieceRules.IsGiant(type)) tags.Add($"{GiantRules.MaxHpOf(type)} 回で倒れる");
        int damage = !raid ? 0 : PieceRules.IsSniper(type) ? RaidRules.SnipeBossDamage : PieceRules.IsExplosive(type) ? RaidRules.ExplosionBossDamage : RaidRules.PieceBossDamage(type, false);
        if (damage > 0) tags.Add($"ボスに {damage} ダメージ");
        return tags.ToArray();
    }
}

using UnityEngine;
using TMPro; // TextMeshProを使うために必要

// 通常対局（本将棋型・合戦将棋型）の画面右のエナジーの表示（値は MatchState の EnergyState が持ち、Player.BindEnergy で Show に渡される）。
// 見た目は共通のゲージ（EnergyGaugeView）。両者の PointManager が同じ scoreText を指しているので、その枠を上下に分けて、
// 後手を上・先手を下（合戦将棋型の席のパネルと同じ並び）に 1 本ずつ置く。
// 手番のプレイヤー（合戦将棋型は最後に操作した席）のゲージは枠を太くする。
// ゲージは scoreText の子に作るので、討伐任務で scoreText を隠すと（RaidLoadoutView の hiddenInRaid）一緒に隠れる
public class PointManager : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI scoreText; // インスペクターからTextを紐付け（ゲージの置き場所。文字は出さない）

    const float RowGap = 14f;    // 上下のゲージの間（枠の太さを含む）
    const float SideInset = 10f; // 左右の余白（上の駒錬成パネルと幅を揃える）
    const float ShiftDown = 16f; // 駒錬成パネルの影に重ならないように下げる量
    static readonly Color Player1Frame = RuntimeUi.Hex(0x2f7bff); // 陣営オーラと同じ青
    static readonly Color Player2Frame = RuntimeUi.Hex(0xff2a4a); // 陣営オーラと同じ赤

    private EnergyGaugeView gauge;
    private PlayerType owner;
    private bool? shownActive;

    // owner のエナジーを出す（max は上限。0 = 上限なし）
    public void Show(PlayerType player, int value, int max)
    {
        if (scoreText == null) return;
        owner = player;
        if (gauge == null) CreateGauge();
        gauge.Show(value, max);
    }

    // 手番のプレイヤーか（枠を太く明るくする）
    public void SetActivePlayer(bool active)
    {
        if (gauge == null || shownActive == active) return;
        shownActive = active;
        Color side = owner == PlayerType.Player1 ? Player1Frame : Player2Frame;
        gauge.SetFrame(active ? Color.Lerp(side, Color.white, 0.35f) : RuntimeUi.WithAlpha(side, 0.45f), active ? 4f : 2f);
    }

    void CreateGauge()
    {
        scoreText.enabled = false; // 「Point:」の文字は出さない（子のゲージだけ見せる）
        bool upper = owner == PlayerType.Player2;
        gauge = EnergyGaugeView.Create(upper ? "EnergyGauge_Player2" : "EnergyGauge_Player1", scoreText.transform, owner,
            upper ? "☖ 後手　エナジー" : "☗ 先手　エナジー", 24f, scoreText.font);
        RectTransform rt = gauge.Rect;
        rt.anchorMin = new Vector2(0f, upper ? 0.5f : 0f);
        rt.anchorMax = new Vector2(1f, upper ? 1f : 0.5f);
        rt.offsetMin = new Vector2(SideInset, (upper ? RowGap * 0.5f : 0f) - ShiftDown);
        rt.offsetMax = new Vector2(-SideInset, (upper ? 0f : -RowGap * 0.5f) - ShiftDown);
        SetActivePlayer(false);
    }
}

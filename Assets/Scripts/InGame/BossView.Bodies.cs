using System.Collections.Generic;
using UnityEngine;

// 体が 2 つ以上あるボス（天空要塞の第 3 階層の巨天使 4 体。BossState.ViewOf）の見た目（BossView の続き。partial）。
// もとの BossView（シーンの部品）が 1 番の体とボスのパネルを受け持ち、2 番からは BossView を 1 つずつ足して、体・武器・予告・倒れるときの爆発を描く
public partial class BossView
{
    private const float GiantScale = 0.82f; // 巨天使は、翼まで 3×3 に収まる大きさで描く（2 体に挟まれた王将が、翼に隠れて見えなくならないように）

    private int extraNo;                                             // 足した見た目が受け持つ体の番号（もとの見た目は 0）
    private readonly List<BossView> extras = new List<BossView>();   // 足した見た目（もとの見た目だけが持つ）

    bool IsExtra => extraNo > 0;
    int ShownNo => IsExtra ? extraNo : gameSystem.Boss.moon.bodyNo > 0 ? 1 : 0;
    // この見た目が受け持つ体（いなければ、眠っているボスとして返る）
    BossState Shown => gameSystem.Boss.ViewOf(ShownNo);

    void AddExtraViews(int count)
    {
        for (int no = extras.Count + 2; no <= count; no++)
        {
            BossView v = new GameObject($"BossView_{no}").AddComponent<BossView>();
            v.transform.SetParent(transform, false);
            v.extraNo = no;
            v.gameSystem = gameSystem;
            v.gameBoard = gameBoard;
            v.boardImage = boardImage;
            v.font = font;
            extras.Add(v);
        }
    }

    // この見た目が受け持つ通知か：体の動き・被弾・攻撃は、その体の見た目だけ。ほかの通知（王将の被弾・階層など）は、もとの見た目だけ
    bool IsMine(BossEvent e)
    {
        switch (e.Type)
        {
            case BossEventType.Damaged:
            case BossEventType.Defeated:
            case BossEventType.Guarded:
            case BossEventType.GuardStart:
            case BossEventType.Attack:
            case BossEventType.Step:
            case BossEventType.Deployed:
            case BossEventType.BreathStart:
            case BossEventType.BreathEnd:
            case BossEventType.MoonWarp:
                return e.Body == ShownNo;
            default:
                return !IsExtra;
        }
    }

    // no 番の体の絵を描いている位置（盤のローカル座標。浮いているぶんも含む。MoonFortressView のバリア・槍衾用）
    public Vector3 BodyPositionOf(int no)
    {
        foreach (BossView v in extras) if (v.extraNo == no && v.root != null) return v.BodyPosition;
        return BodyPosition;
    }

    // このフレームに (x, y) を予告・攻撃の色で光らせているか（要塞の舞台の床は、光らせるマスを空ける。FortressView）
    public bool IsCellLit(int x, int y)
    {
        if (IsOwnCellLit(x, y)) return true;
        foreach (BossView v in extras) if (v.IsOwnCellLit(x, y)) return true;
        return false;
    }

    // (x, y) の光が、どれも攻撃のあとの消えかけか（月面要塞は、ここで床を戻す。光が消えきるまで床を外していると、下の盤が一瞬見えるので）
    public bool IsCellFading(int x, int y)
    {
        if (IsOwnCellLit(x, y) && !IsOwnCellFading(x, y)) return false;
        foreach (BossView v in extras) if (v.IsOwnCellLit(x, y) && !v.IsOwnCellFading(x, y)) return false;
        return true;
    }

    // ボスのパネルに出す状態。巨天使は、HP を全員の合計にして、いちばん早く攻撃が来る体の行動を出す
    static BossState HudBody(BossState boss)
    {
        if (boss.moon.bodyNo == 0) return boss;
        BossState best = null;
        for (int no = 1; no <= boss.moon.bodyMax; no++)
        {
            BossState v = boss.ViewOf(no);
            if (v.hp <= 0 || v.dormant) continue;
            if (best == null || HudRank(v) < HudRank(best) || (HudRank(v) == HudRank(best) && v.ai.until < best.ai.until)) best = v;
        }
        if (best == null) return boss;
        BossState hud = best.Clone();
        hud.hp = boss.TotalHp;
        hud.maxHp = boss.TotalMaxHp;
        return hud;
    }

    // 予告中 → 続く攻撃の途中 → それ以外
    static int HudRank(BossState b) => b.ai.phase == BossAiState.Telegraph ? 0 : b.ai.phase == BossAiState.Acting ? 1 : 2;
}

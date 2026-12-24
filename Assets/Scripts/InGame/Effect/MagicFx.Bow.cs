using UnityEngine;
using DG.Tweening;

// 通常魔法「弓矢」の演出（Unity 版だけの魔法）。MagicFx の続き（partial）
//
//  駒が弓を引き絞る（光が集まり、少し縮む。相手のマスに狙いの輪）→ 光の尾を引く矢が一直線に飛ぶ
//  → 刺さる（火花・衝撃波・小さなシェイク）。取られた駒の吹き飛びは SpecialMoveFx
public partial class MagicFx
{
    public static readonly Color BowColor = Hex(0x1de9b6);

    // aim を狙って弓を引き絞って矢を放つ（BowEffect.DrawTime 秒後に放ち、FlightTime 秒で at に刺さる）。at は aim か、軌道の途中で当たるマス
    public void BowShot(GamePiece archer, Vector2Int at, Vector2Int aim, float time)
    {
        if (archer == null) return;
        Vector2Int fromCell = new Vector2Int(archer.X, archer.Y);
        At(time, () =>
        {
            Vector3 from = CellWorld(fromCell.x, fromCell.y);
            Vector3 to = CellWorld(aim.x, aim.y);
            Implode(from, 16, 60f * PX, new[] { BowColor, Color.white }, BowEffect.DrawTime, 0.18f);
            fx.Shockwave(to, BowColor, 1.4f, BowEffect.DrawTime);

            // 引き絞る（少し縮み、放つと弾んで戻る。合戦将棋型では演出の間に駒が動くので、位置は動かさない）
            if (archer != null)
            {
                Transform t = archer.transform;
                Vector3 baseScale = t.localScale;
                DOTween.Sequence().SetLink(archer.gameObject)
                    .Append(t.DOScale(baseScale * 0.85f, BowEffect.DrawTime).SetEase(Ease.OutQuad))
                    .Append(t.DOScale(baseScale, 0.3f).SetEase(Ease.OutBack, 3f))
                    .OnKill(() => { if (t != null) t.localScale = baseScale; });
            }
        });
        At(time + BowEffect.DrawTime, () => FlyArrow(CellWorld(fromCell.x, fromCell.y), ArrowEnd(fromCell, at, aim)));
    }

    // 矢の止まる位置：狙った向きの直線の上で、当たるマス at にいちばん近い点（途中で当たっても、矢の向きは狙った相手のまま）
    Vector3 ArrowEnd(Vector2Int fromCell, Vector2Int at, Vector2Int aim)
    {
        Vector2 d = aim - fromCell;
        float t = d.sqrMagnitude > 0f ? Vector2.Dot(at - fromCell, d) / d.sqrMagnitude : 1f;
        return Vector3.Lerp(CellWorld(fromCell.x, fromCell.y), CellWorld(aim.x, aim.y), t);
    }

    // 光の尾を引く矢（尾・矢柄・矢じり）が from から to へ一直線に飛ぶ
    void FlyArrow(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        Transform arrow = new GameObject("BowArrow").transform;
        arrow.position = new Vector3(from.x, from.y, from.z - 0.3f);
        arrow.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);

        SpriteRenderer tail = CreateChild(arrow, MagicSprites.Tail, WithAlpha(BowColor, 0.6f), fxOrder + 3);
        tail.transform.localScale = new Vector3(2.2f, 0.3f, 1f);
        SpriteRenderer shaft = CreateChild(arrow, MagicSprites.Square, Hex(0x6d4c41), fxOrder + 4);
        shaft.transform.localPosition = new Vector3(-0.4f, 0f, 0f);
        shaft.transform.localScale = new Vector3(0.8f, 0.07f, 1f);
        CreateChild(arrow, MagicSprites.Arrow, Color.white, fxOrder + 5);

        arrow.DOMove(new Vector3(to.x, to.y, from.z - 0.3f), BowEffect.FlightTime).SetEase(Ease.Linear)
            .SetLink(arrow.gameObject)
            .OnComplete(() => { if (arrow != null) Destroy(arrow.gameObject); });
    }

    // 矢が刺さった
    public void BowHit(Vector2Int at, float time)
    {
        At(time, () =>
        {
            Vector3 pos = CellWorld(at.x, at.y);
            PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
            burst.count = 22; burst.colors = new[] { BowColor, Color.white };
            burst.speed = 240f * PX; burst.life = 0.45f; burst.size = 0.18f;
            fx.Burst(pos, burst);
            fx.Shockwave(pos, BowColor, 2f, 0.35f);
            fx.Shake(7f, 0.22f);
        });
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using DG.Tweening;

// 停止世界の中で当てた攻撃の見た目。TimeStopView の続き（partial）
//  ・ボス・巨人・防壁・魔法「壁」に攻撃を当てるたびに、飛び散る途中で凍りついた火花を 1 つ、そのマスに重ねる
//    （位置と角度を少しずつずらすので、何回当てたかが文字なしで分かる）
//  ・時間が動き出したら、ダメージが入るのに合わせて弾けて消える（本将棋型は 1 つずつ順に。合戦将棋型・討伐任務は解除の瞬間にまとめて）
// 火花は色の反転（430）より手前に描くので、反転した画面の中で元の色のまま光る
public partial class TimeStopView
{
    private const float HitSize = 0.66f;        // 火花 1 つの大きさ（マス）
    private const float HitPopTime = 0.2f;      // 当たった瞬間に飛び出す時間
    private const float HitBurstTime = 0.2f;    // 時間が動き出して弾ける時間
    private const float GoldenAngle = 137.508f; // 何個重ねても同じ向きに並ばない角度

    private static readonly Color HitRimColor = Hex(0x5d1000);
    private static readonly Color HitBodyColor = Hex(0xff5a1f);
    private static readonly Color HitInnerColor = Hex(0xffd54a);

    private readonly Dictionary<TimeStopPending, SortingGroup> hitMarks = new Dictionary<TimeStopPending, SortingGroup>();
    private Transform hitsRoot;

    // 攻撃が当たった予定か（取り・消失・爆発などは、灰色の駒やバッジで見せる）
    static bool IsHit(TimeStopPending e)
    {
        return e.Kind == TimeStopKind.Giant || e.Kind == TimeStopKind.Boss || e.Kind == TimeStopKind.Wall
            || (e.Kind == TimeStopKind.Cell && e.CellEffect == TimeStopCellEffect.WallHit);
    }

    // 火花を予定に合わせる：増えた攻撃の分を足し、処理が済んだ攻撃の分を弾けさせる（upto は RenderMarks と同じ）
    void SyncHits(TimeStopState ts, int upto, bool animate)
    {
        HashSet<TimeStopPending> wanted = new HashSet<TimeStopPending>();
        if (ts != null)
        {
            Dictionary<Vector2Int, int> counts = new Dictionary<Vector2Int, int>(); // そのマスに当てた回数
            for (int i = 0; i < ts.Pending.Count; i++)
            {
                TimeStopPending e = ts.Pending[i];
                if (!IsHit(e)) continue;
                counts.TryGetValue(e.At, out int index);
                counts[e.At] = index + 1;
                if (!IsMarkShown(e, i, upto)) continue;
                wanted.Add(e);
                if (!hitMarks.ContainsKey(e)) hitMarks[e] = CreateHit(e, index, animate);
            }
        }

        List<TimeStopPending> gone = new List<TimeStopPending>();
        foreach (TimeStopPending e in hitMarks.Keys)
        {
            if (!wanted.Contains(e)) gone.Add(e);
        }
        foreach (TimeStopPending e in gone)
        {
            RemoveHit(hitMarks[e], animate);
            hitMarks.Remove(e);
        }
    }

    // そのマスの index 個目（0 から）の火花。1 個目は中央、2 個目からは周りへずらして手前に重ねる
    SortingGroup CreateHit(TimeStopPending e, int index, bool animate)
    {
        GameObject obj = new GameObject("TimeStopHit");
        Transform root = obj.transform;
        root.SetParent(hitsRoot, false);
        Vector2 cell = GameHelper.CalcPanelLocation(e.At.x, e.At.y);
        float angle = (40f + index * GoldenAngle) * Mathf.Deg2Rad;
        float radius = index == 0 ? 0f : 0.19f + 0.03f * (index % 3);
        root.localPosition = new Vector3(cell.x + Mathf.Cos(angle) * radius, cell.y + Mathf.Sin(angle) * radius, -0.002f - 0.0005f * index);
        root.localRotation = Quaternion.Euler(0f, 0f, index * 47f);
        SortingGroup group = obj.AddComponent<SortingGroup>(); // 火花ごとにまとめて重ねる（縁が下の火花を隠し、数が見分けられる）
        group.sortingOrder = markOrder;

        AddHitPart(root, MagicSprites.HitSpark, HitRimColor, HitSize, 1);
        AddHitPart(root, MagicSprites.HitSpark, HitBodyColor, HitSize * 0.86f, 2);
        AddHitPart(root, MagicSprites.HitSpark, HitInnerColor, HitSize * 0.6f, 3);
        AddHitPart(root, MagicSprites.HitSpark, Color.white, HitSize * 0.36f, 4);
        // 飛び散る途中で止まった火の粉
        for (int i = 0; i < 5; i++)
        {
            float a = i * 72f + 20f;
            SpriteRenderer spark = AddHitPart(root, MagicSprites.Glow, i % 2 == 0 ? Color.white : HitInnerColor, 1f, 5);
            spark.transform.localPosition = Quaternion.Euler(0f, 0f, a) * new Vector3(HitSize * (0.46f + 0.05f * (i % 3)), 0f, 0f);
            spark.transform.localRotation = Quaternion.Euler(0f, 0f, a);
            spark.transform.localScale = new Vector3(0.2f, 0.07f, 1f);
        }

        if (!animate) return group;
        // 攻撃が届いた瞬間に、光と一緒に飛び出して、そのまま止まる
        SpriteRenderer flash = AddHitPart(root, MagicSprites.Glow, Color.white, 1.5f, 6);
        root.localScale = Vector3.zero;
        DOTween.Sequence().SetTarget(root).SetLink(obj)
            .AppendInterval(Mathf.Max(0f, e.FxDelay))
            .Append(root.DOScale(1f, HitPopTime).SetEase(Ease.OutBack, 3f))
            .Join(flash.DOFade(0f, HitPopTime * 1.4f).SetEase(Ease.InQuad))
            .AppendCallback(() => Destroy(flash.gameObject));
        return group;
    }

    // 止まっていた火花が弾けて消える
    void RemoveHit(SortingGroup hit, bool animate)
    {
        if (hit == null) return;
        Transform root = hit.transform;
        DOTween.Kill(root);
        if (!animate)
        {
            Destroy(hit.gameObject);
            return;
        }
        Sequence seq = DOTween.Sequence().SetTarget(root).SetLink(hit.gameObject);
        seq.Insert(0f, root.DOScale(1.8f, HitBurstTime).SetEase(Ease.OutQuad));
        foreach (SpriteRenderer sr in hit.GetComponentsInChildren<SpriteRenderer>()) seq.Insert(0f, sr.DOFade(0f, HitBurstTime).SetEase(Ease.InQuad));
        seq.OnComplete(() => Destroy(hit.gameObject));
    }

    static SpriteRenderer AddHitPart(Transform root, Sprite sprite, Color color, float scale, int order)
    {
        SpriteRenderer sr = new GameObject("HitPart").AddComponent<SpriteRenderer>();
        sr.transform.SetParent(root, false);
        sr.transform.localScale = new Vector3(scale, scale, 1f);
        sr.sprite = sprite;
        sr.color = color;
        sr.sortingOrder = order;
        return sr;
    }
}

public static partial class MagicSprites
{
    private static Sprite hitSpark;

    // 攻撃が当たった火花（長短のとげが交互に出た星形。幅 1unit）
    public static Sprite HitSpark => hitSpark != null ? hitSpark : (hitSpark = Make(128, 0.5f, (ux, uy) =>
    {
        const int spikes = 10;
        float t = Mathf.Repeat(Mathf.Atan2(uy, ux) / (Mathf.PI * 2f), 1f) * spikes;
        int spike = Mathf.RoundToInt(t);
        float near = 1f - 2f * Mathf.Abs(t - spike);                       // 1（とげの先）〜 0（とげの間）
        spike %= spikes;
        float tip = spike % 2 == 0 ? 0.96f - 0.05f * (spike % 3) : 0.7f;
        float edge = Mathf.Lerp(0.42f, tip, near * near);
        return new Color(1f, 1f, 1f, Mathf.Clamp01((edge - Mathf.Sqrt(ux * ux + uy * uy)) * 40f));
    }, FilterMode.Bilinear));
}

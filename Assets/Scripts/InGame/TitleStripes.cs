using UnityEngine;
using UnityEngine.UI;

// タイトル画面の赤い帯の中を流れる斜めの縞。形は一度だけ作り、TitleMotion が上下に Period ぶんずらして流れているように見せる
[RequireComponent(typeof(CanvasRenderer))]
public class TitleStripes : MaskableGraphic
{
    [SerializeField] private float period = 180f;    // 縞の間隔
    [SerializeField] private float thickness = 90f;  // 縞の太さ
    [SerializeField] private float skew = 520f;      // 右の端が左の端よりどれだけ高いか

    public float Period => period;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (period <= 0f) return;
        Rect r = rectTransform.rect;
        // ずらしても端が切れて見えないよう、上下に 1 本ずつ多く描く
        for (float y = r.yMin - skew - period; y < r.yMax + period; y += period)
        {
            int v = vh.currentVertCount;
            vh.AddVert(new Vector3(r.xMin, y), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMin, y + thickness), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, y + thickness + skew), color, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, y + skew), color, Vector2.zero);
            vh.AddTriangle(v, v + 1, v + 2);
            vh.AddTriangle(v + 2, v + 3, v);
        }
    }
}

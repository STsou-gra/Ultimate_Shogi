using UnityEngine;
using UnityEngine.UI;

// UI の四角を平行四辺形に傾ける（編成の画面の上の手順のタブ）。上の辺が右、下の辺が左へずれる。
// Outline・Shadow より下に付けると、枠と影も一緒に傾く。子の文字には効かない（文字はまっすぐのまま）
public class UiSkew : BaseMeshEffect
{
    [SerializeField] private float degrees = 12f;

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive()) return;
        float tan = Mathf.Tan(degrees * Mathf.Deg2Rad);
        float center = graphic.rectTransform.rect.center.y;
        UIVertex v = default;
        for (int i = 0; i < vh.currentVertCount; i++)
        {
            vh.PopulateUIVertex(ref v, i);
            v.position.x += (v.position.y - center) * tan;
            vh.SetUIVertex(v, i);
        }
    }
}

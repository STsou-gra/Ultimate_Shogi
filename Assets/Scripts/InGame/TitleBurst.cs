using UnityEngine;
using UnityEngine.UI;

// タイトル画面の背景の集中線（中心から外へ広がるくさび形）。形は一度だけ作り、TitleMotion が transform を回して動かす
[RequireComponent(typeof(CanvasRenderer))]
public class TitleBurst : MaskableGraphic
{
    [SerializeField] private int rays = 36;
    [SerializeField] private float radius = 2600f;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        float step = Mathf.PI * 2f / rays;
        for (int i = 0; i < rays; i++)
        {
            int v = vh.currentVertCount;
            vh.AddVert(Vector3.zero, color, Vector2.zero);
            vh.AddVert(Point(i * step), color, Vector2.zero);
            vh.AddVert(Point((i + 0.5f) * step), color, Vector2.zero);
            vh.AddTriangle(v, v + 2, v + 1);
        }
    }

    Vector3 Point(float angle) => new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;
}

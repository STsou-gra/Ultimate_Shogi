using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

// 対象選択中の範囲の表示（Prototype の対象選択中の範囲プレビュー：Game.js の drawArea）
//  ・カーソル位置で選ぶ範囲（SkillEffect.GetAreaCells）を、スキルの色で塗って明滅させる
//  ・範囲を選べないとき（GetAreaBlockers が空でない）は範囲全体を赤くし、原因のマスをさらに濃い赤にする
// 81 マスぶんの四角（SkillArea）は Board シーンの GameBoard の子に置いてある（駒・マスのハイライトと同じ座標系。1マス = 1。
// 盤の描画順 ＋ 2：マスのハイライト(1)より上、駒(10)より下。マスの状態(BoardCellView)よりカメラ側）。
// 表示・非表示は GameSystem が Show / Hide で切り替える
public class SkillAreaView : MonoBehaviour
{
    [Header("シーンの部品")]
    [SerializeField] private Transform root;          // GameBoard の子の SkillArea
    [SerializeField] private SpriteRenderer[] cells;  // GameHelper.CalcPanelNum(x, y) の順（81 マス）

    [Header("Colors")]
    [SerializeField] private Color blockedColor = new Color(0xff / 255f, 0x17 / 255f, 0x44 / 255f); // 選べない範囲 #ff1744
    [SerializeField, Range(0f, 1f)] private float areaAlpha = 0.4f;
    [SerializeField, Range(0f, 1f)] private float blockedAlpha = 0.35f;
    [SerializeField, Range(0f, 1f)] private float blockerAlpha = 0.7f;

    private readonly float[] baseAlpha = new float[BoardCells.Size * BoardCells.Size];
    private bool visible;
    private float time;

    // 範囲 area を color で塗る。blockers が1つでもあれば範囲全体を赤くし、blockers のマスを濃い赤にする
    public void Show(IList<Vector2Int> area, IList<Vector2Int> blockers, Color color)
    {
        HideCells();

        bool blocked = blockers != null && blockers.Count > 0;
        if (area != null)
        {
            foreach (Vector2Int c in area) Paint(c, blocked ? blockedColor : color, blocked ? blockedAlpha : areaAlpha);
        }
        if (blocked)
        {
            foreach (Vector2Int c in blockers) Paint(c, blockedColor, blockerAlpha);
        }
        visible = true;
    }

    public void Hide()
    {
        HideCells();
        visible = false;
        if (root != null) root.DOKill(true);
    }

    // 選べない範囲で決定しようとした：範囲を小さく揺らす
    public void Shake()
    {
        if (root == null) return;
        root.DOKill(true);
        root.DOShakePosition(0.25f, new Vector3(0.08f, 0.08f, 0f), 30, 90f, false, true).SetLink(root.gameObject);
    }

    void Paint(Vector2Int c, Color color, float alpha)
    {
        int index = GameHelper.CalcPanelNum(c.x, c.y);
        if (index < 0 || index >= cells.Length || cells[index] == null) return;
        SpriteRenderer sr = cells[index];
        sr.gameObject.SetActive(true);
        sr.color = new Color(color.r, color.g, color.b, alpha);
        baseAlpha[index] = alpha;
    }

    void HideCells()
    {
        foreach (SpriteRenderer sr in cells)
        {
            if (sr != null) sr.gameObject.SetActive(false);
        }
    }

    // 明滅（マスのハイライトと同じ sin(t*6)）
    void LateUpdate()
    {
        if (!visible) return;
        time += Time.deltaTime;
        float k = 0.7f + 0.3f * Mathf.Sin(time * 6f);
        for (int i = 0; i < cells.Length; i++)
        {
            SpriteRenderer sr = cells[i];
            if (sr == null || !sr.gameObject.activeSelf) continue;
            Color c = sr.color;
            c.a = baseAlpha[i] * k;
            sr.color = c;
        }
    }
}

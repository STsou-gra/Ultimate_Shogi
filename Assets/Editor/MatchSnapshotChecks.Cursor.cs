using System.Collections.Generic;
using UnityEngine;

// 盤のカーソルの確認（GameCursor.NextSelectable）
public static partial class MatchSnapshotChecks
{
    // 移動先・打つマス・狙撃の対象を選ぶとき、上下左右だけで選べるマス全部に行ける
    public static void CheckCursorReachesAllSquares()
    {
        // 王将の移動：まわり 8 マスのふさがり方を全部（元のマスにも戻れる）
        Vector2Int king = new Vector2Int(4, 4);
        List<Vector2Int> squares = new List<Vector2Int>();
        for (int mask = 1; mask < 256; mask++)
        {
            squares.Clear();
            squares.Add(king);
            for (int i = 0, bit = 0; i < 9; i++)
            {
                if (i == 4) continue;
                if ((mask & (1 << bit++)) != 0) squares.Add(new Vector2Int(king.x + i / 3 - 1, king.y + i % 3 - 1));
            }
            CursorReachesAll(king, squares);
        }

        // 狙撃・持ち駒：盤のどこにあっても（始めのカーソルは、選べるマスの外のこともある）
        System.Random random = new System.Random(1);
        for (int n = 0; n < 1000; n++)
        {
            squares.Clear();
            int percent = random.Next(2, 90);
            for (int i = 0; i < 81; i++)
            {
                if (random.Next(100) < percent) squares.Add(new Vector2Int(i / 9, i % 9));
            }
            CursorReachesAll(new Vector2Int(random.Next(9), random.Next(9)), squares);
        }

        // 王将の前と右がふさがっている：上 → 右 で右前のマスへ
        squares.Clear();
        squares.AddRange(new[] { king, new Vector2Int(3, 3), new Vector2Int(3, 4), new Vector2Int(3, 5), new Vector2Int(4, 3), new Vector2Int(5, 3), new Vector2Int(5, 5) });
        Vector2Int up = GameCursor.NextSelectable(king, 1, 0, squares);
        Equal(5, up.x, "上を押しても前の段へ行かない");
        Equal(new Vector2Int(5, 5), GameCursor.NextSelectable(up, 0, 1, squares), "前の段で右を押しても、右前のマスへ行かない");
    }

    static void CursorReachesAll(Vector2Int start, List<Vector2Int> squares)
    {
        HashSet<Vector2Int> seen = new HashSet<Vector2Int> { start };
        Queue<Vector2Int> queue = new Queue<Vector2Int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            Vector2Int at = queue.Dequeue();
            foreach (Vector2Int dir in new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down })
            {
                Vector2Int next = GameCursor.NextSelectable(at, dir.x, dir.y, squares);
                if (seen.Add(next)) queue.Enqueue(next);
            }
        }
        foreach (Vector2Int pos in squares)
        {
            True(seen.Contains(pos), $"カーソルが {pos} に行けない（始め {start}・選べるマス {string.Join(" ", squares)}）");
        }
    }
}

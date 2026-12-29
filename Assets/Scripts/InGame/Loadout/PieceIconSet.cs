using System;
using System.Collections.Generic;
using UnityEngine;

// 駒の種類ごとの絵（盤の駒と同じ Assets/Image/Piece の絵）。盤（GameBoard）のない編成の画面で、駒の絵を出すのに使う。
// Resources/PieceIconSet.asset に 1 つだけ置く。ボスの駒の絵は MagicSprites.BossPieceSprite（Resources/RaidPiece）なので、ここには入れない。
// 新しい駒を足すときは、このアセットに 1 行足す
[CreateAssetMenu(menuName = "UltimateShogi/Piece Icon Set")]
public class PieceIconSet : ScriptableObject
{
    const string ResourcePath = "PieceIconSet";

    [Serializable]
    public class Entry
    {
        public PieceType type;
        public Sprite sprite;
    }

    public List<Entry> entries = new List<Entry>();

    static PieceIconSet cached;

    // 駒 type の絵（なければ null）
    public static Sprite Of(PieceType type)
    {
        if (PieceRules.IsBossPiece(type)) return MagicSprites.BossPieceSprite(type);
        if (cached == null) cached = Resources.Load<PieceIconSet>(ResourcePath);
        if (cached == null)
        {
            Debug.LogError($"駒の絵の一覧（Resources/{ResourcePath}）がありません");
            return null;
        }
        Entry e = cached.entries.Find(x => x.type == type);
        return e != null ? e.sprite : null;
    }
}

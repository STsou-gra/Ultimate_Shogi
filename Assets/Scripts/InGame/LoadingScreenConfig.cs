using System.Collections.Generic;
using UnityEngine;

// ロード中の画面（SceneTransition）の設定。Resources/LoadingScreenConfig を読む（なければ既定の値で、駒なしで動く）
[CreateAssetMenu(menuName = "UltimateShogi/Loading Screen Config")]
public class LoadingScreenConfig : ScriptableObject
{
    public const string ResourcePath = "LoadingScreenConfig";

    [Header("右下で回る駒（1 回転するごとに、この中からランダムに替わる）")]
    public List<Sprite> pieces = new List<Sprite>();

    [Header("時間（秒）")]
    [Min(0f)] public float fadeOutSec = 0.25f;   // 前の画面が暗くなるまで
    [Min(0f)] public float minLoadingSec = 1.2f; // ロード中の画面を出しておく最短の時間（読み込みが早く終わっても、これだけは見せる）
    [Min(0f)] public float fadeInSec = 0.35f;    // 次の画面が明るくなるまで
    [Min(0.1f)] public float spinSec = 0.9f;     // 駒が 1 回転する時間

    public static LoadingScreenConfig LoadDefault()
    {
        LoadingScreenConfig config = Resources.Load<LoadingScreenConfig>(ResourcePath);
        return config != null ? config : CreateInstance<LoadingScreenConfig>();
    }
}

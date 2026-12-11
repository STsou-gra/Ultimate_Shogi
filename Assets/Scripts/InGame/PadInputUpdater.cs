using UnityEngine;

// PadInput の状態を毎フレームの頭で更新する（ほかのスクリプトの Update より先に動く）。
// ゲームの起動時に自動で作り、シーンをまたいで残す
[DefaultExecutionOrder(-1000)]
public class PadInputUpdater : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<PadInputUpdater>() != null) return;
        GameObject obj = new GameObject("PadInputUpdater");
        obj.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(obj);
        obj.AddComponent<PadInputUpdater>();
    }

    void Update()
    {
        PadInput.Refresh();
    }
}

using UnityEngine;
using UnityEngine.EventSystems;

// PadInput の状態を毎フレームの頭で更新する（ほかのスクリプトの Update より先に動く）。
// ゲームの起動時に自動で作り、シーンをまたいで残す
//
// パッドを触ったフレームは、UI の選択（EventSystem）を外す。
// UI の入力モジュール（InputSystemUIInputModule・DefaultInputActions）はパッドの A を「決定」、十字キー・左スティックを「移動」に使うので、
// マウスでクリックしたボタンが選択されたまま残っていると、盤の決定のつもりの A でそのボタンまで押されてしまう
// （魔法のボタンをクリックしたあと、A で駒を選ぶと魔法が発動する など）。パッドの操作は EventSystem の選択を使わない作りなので、外してよい。
// EventSystem（入力モジュール）の Update より先に動くので、同じフレームの「決定」も止まる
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
        if (PadInput.UsedThisFrame) DropUiSelection();
    }

    static void DropUiSelection()
    {
        EventSystem es = EventSystem.current;
        if (es == null) return;
        GameObject selected = es.currentSelectedGameObject;
        if (selected == null) return;
        // 文字の入力欄は外さない（入力中にパッドを触っても入力が切れないように）
        if (selected.GetComponent<TMPro.TMP_InputField>() != null || selected.GetComponent<UnityEngine.UI.InputField>() != null) return;
        es.SetSelectedGameObject(null);
    }
}

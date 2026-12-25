using TMPro;
using UnityEngine;

// 操作の案内の文を、Xbox のコントローラー用とキーボード用で出し分ける。
// どちらを出すかは PadInput.ShowPadLabels（コントローラー用に固定するなら PadInput.AlwaysPadLabels を true）。
// シーンに置いた文にも、実行時に作った文にも付けられる
public class KeyHintText : MonoBehaviour
{
    TMP_Text label;
    string pad, keyboard;
    bool shownPad;

    // at の文を、コントローラー用 pad とキーボード用 keyboard の出し分けにする（もう付いていれば、文だけ替える）
    public static void Set(Component at, string pad, string keyboard)
    {
        TMP_Text label = at != null ? at.GetComponent<TMP_Text>() : null;
        if (label == null) return;
        if (!label.TryGetComponent(out KeyHintText hint)) hint = label.gameObject.AddComponent<KeyHintText>();
        hint.label = label;
        hint.pad = pad;
        hint.keyboard = keyboard;
        hint.Refresh();
    }

    void Update()
    {
        if (label != null && shownPad != PadInput.ShowPadLabels) Refresh();
    }

    void Refresh()
    {
        shownPad = PadInput.ShowPadLabels;
        label.text = shownPad ? pad : keyboard;
    }
}

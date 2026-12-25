using UnityEngine;
using UnityEngine.UI;
using TMPro;

// チュートリアルの課題を達成したときの「OK！」（TutorialView.PlayOk）。
//  画面が少し暗くなる → 中央の光が大きくなってから小さくなり、その中から「OK！」が出る → 文字が消える → 元の明るさに戻る
// 見せるだけで、クリックは受けない（操作は止めない）。一時停止・ルール説明を開く課題でも出るので、止まらない時計で動かす
public class TutorialOkFx : MonoBehaviour
{
    private const int CanvasOrder = 1010;       // ルール説明（1000）を開く課題でも見えるように、その手前。画面の切り替え（4000）より奥
    private const float DimAlpha = 0.5f;

    // 時刻（秒）
    private const float DimInEnd = 0.12f;
    private const float FlashPeak = 0.16f;      // 光がいちばん大きい
    private const float FlashEnd = 0.45f;
    private const float TextStart = 0.08f;
    private const float TextPeak = 0.22f;       // 文字がいちばん大きい
    private const float TextSettle = 0.38f;     // 元の大きさに落ち着く
    private const float TextOutStart = 0.75f;
    private const float TextOutEnd = 0.88f;     // ここから明るさを戻す（戻り始めるときには、文字は消えている）
    private const float End = 1.12f;

    private Canvas canvas;
    private Image dim, halo, core;
    private TextMeshProUGUI label;
    private float startedAt;
    private float dimFrom;                      // 続けて達成したとき、暗さが途切れないように

    public bool IsPlaying => canvas != null && canvas.gameObject.activeSelf;

    void Awake()
    {
        canvas = RuntimeUi.CreateCanvas("TutorialOkCanvas", null, CanvasOrder);
        dim = RuntimeUi.CreatePanel("Dim", canvas.transform, Color.clear, false);
        dim.raycastTarget = false;
        RuntimeUi.Stretch(dim.rectTransform, Vector2.zero, Vector2.zero);
        halo = CreateLight("Halo", 1100f);
        core = CreateLight("Core", 560f);
        label = RuntimeUi.CreateText("Label", canvas.transform, "OK！", 220f, RuntimeUi.ArcadeYellow, TextAlignmentOptions.Center, RuntimeUi.LoadDisplayFont());
        label.fontStyle = FontStyles.Normal;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        RuntimeUi.Place(label.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 320f));
        canvas.gameObject.SetActive(false);
    }

    Image CreateLight(string name, float size)
    {
        Image image = RuntimeUi.CreatePanel(name, canvas.transform, Color.clear, false);
        image.sprite = MagicSprites.Glow;
        image.raycastTarget = false;
        RuntimeUi.Place(image.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
        return image;
    }

    void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
    }

    public void Play()
    {
        dimFrom = IsPlaying ? dim.color.a : 0f;
        startedAt = Time.unscaledTime;
        canvas.gameObject.SetActive(true);
        Draw(0f);
    }

    void Update()
    {
        if (!IsPlaying) return;
        float t = Time.unscaledTime - startedAt;
        if (t >= End) canvas.gameObject.SetActive(false);
        else Draw(t);
    }

    void Draw(float t)
    {
        float dark = t < TextOutEnd ? Mathf.Lerp(dimFrom, DimAlpha, Ease(0f, DimInEnd, t)) : Mathf.Lerp(DimAlpha, 0f, Ease(TextOutEnd, End, t));
        dim.color = RuntimeUi.WithAlpha(Color.black, dark);

        float flash = t < FlashPeak ? Ease(0f, FlashPeak, t) : 1f - Ease(FlashPeak, FlashEnd, t);
        halo.color = RuntimeUi.WithAlpha(RuntimeUi.ArcadeYellow, 0.75f * flash);
        core.color = RuntimeUi.WithAlpha(Color.white, flash);
        halo.rectTransform.localScale = core.rectTransform.localScale = Vector3.one * flash;

        float size = t < TextPeak ? Mathf.Lerp(0.3f, 1.4f, Ease(TextStart, TextPeak, t)) : Mathf.Lerp(1.4f, 1f, Ease(TextPeak, TextSettle, t));
        label.rectTransform.localScale = Vector3.one * size;
        // 出てきた瞬間は白く光り、落ち着くと黄色になる
        Color c = Color.Lerp(Color.white, RuntimeUi.ArcadeYellow, Ease(TextPeak, TextSettle, t));
        label.color = RuntimeUi.WithAlpha(c, Ease(TextStart, FlashPeak, t) * (1f - Ease(TextOutStart, TextOutEnd, t)));
    }

    static float Ease(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));
}

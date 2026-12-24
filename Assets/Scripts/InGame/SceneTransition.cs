using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

// 画面（シーン）の切り替え：暗転 → ロード中の画面（右下で駒が回り、その左に「Now Loading...」）→ 次の画面が明るくなる。
// シーンを移るときは SceneManager.LoadScene ではなく SceneTransition.Load を呼ぶ。
//  ・暗くなりきるまで前のシーンは動いたまま。その間に来た 2 つ目の依頼は無視する（先に選んだ方へ移る）
//  ・暗くなったら前のシーンを止めて（ルートを非アクティブにする）、裏で読み込む。早く終わっても LoadingScreenConfig.minLoadingSec は見せる
//  ・LoadImmediate（スタッフ用リセット）は、暗転を待たずにその場でシーンを切り替える（前のシーンを 1 フレームも残さない）。途中の切り替えより優先する
//  ・時間は Time.unscaledDeltaTime で数える（スローモーション・棋譜の再生の速さに関係しない）。DOTween は使わない（リセットの DOTween.KillAll で止まるので）
// 部品はすべて実行時に作り、シーンをまたいで残す。駒の絵と時間は Resources/LoadingScreenConfig
public class SceneTransition : MonoBehaviour
{
    const int CanvasOrder = 4000;        // どの画面の UI よりも手前（スタッフ用リセットの帯 5000 よりは奥）
    const float MaxStepSec = 0.05f;      // 読み込みの重いフレームで、暗転や回転が飛ばないように
    const float ContentFadeSec = 0.12f;  // 暗い間に、駒と文字が出る・消えるまで
    const float PieceScale = 0.42f;      // 駒の絵の大きさ（絵のピクセル → 1920x1080 の画面）
    const float Thickness = 16f;         // 駒の厚み
    const string LoadingText = "Now Loading...";
    const int DotCount = 3;
    const float DotSec = 0.3f;

    static SceneTransition instance;

    LoadingScreenConfig config;
    Canvas canvas;
    CanvasGroup group;         // 黒い幕と中身
    CanvasGroup content;       // 駒と文字
    Image face, side;
    TextMeshProUGUI label;
    Camera blackCamera;        // 前のシーンのカメラを止めている間、画面を黒く塗る
    readonly System.Random random = new System.Random(); // 対局の乱数（GameRng・UnityEngine.Random）には触らない

    Coroutine running;
    bool leaving;      // 前のシーンを離れる途中（次のシーンが動き始めるまで）
    float spin;        // 今の駒の回転（0〜1 で 1 回転。0 = 真横）
    float dotTime;
    int pieceIndex = -1;

    // 前のシーンを離れる途中か（ほかの選択を受け付けない）
    public static bool IsLeaving => instance != null && instance.leaving;

    // 暗転・ロード中の画面が少しでも出ているか（次の画面が明るくなりきるまで）
    public static bool IsBusy => instance != null && instance.running != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install() => Ensure();

    static SceneTransition Ensure()
    {
        if (instance != null) return instance;
        GameObject obj = new GameObject("SceneTransition");
        DontDestroyOnLoad(obj);
        instance = obj.AddComponent<SceneTransition>();
        instance.Build();
        return instance;
    }

    // 暗転してから scene へ移る
    public static void Load(string scene)
    {
        SceneTransition t = Ensure();
        if (t.leaving || !CanLoad(scene)) return;
        t.Begin(t.Run(scene));
    }

    // すぐに幕をかけて、その場で scene へ移る（スタッフ用リセット）
    public static void LoadImmediate(string scene)
    {
        if (!CanLoad(scene)) return;
        SceneTransition t = Ensure();
        t.Begin(t.RunImmediate(scene));
    }

    static bool CanLoad(string scene)
    {
        if (Application.CanStreamedLevelBeLoaded(scene)) return true;
        Debug.LogError($"シーン「{scene}」を読み込めません（Build Settings の Scenes In Build を確かめてください）");
        return false;
    }

    void Begin(IEnumerator routine)
    {
        if (running != null) StopAllCoroutines();
        else
        {
            group.alpha = 0f;
            content.alpha = 0f;
            spin = 0f;
            dotTime = 0f;
            NextPiece();
        }
        leaving = true;
        canvas.gameObject.SetActive(true);
        Animate(0f);
        running = StartCoroutine(routine);
    }

    // ------------------------------------------------------------
    //  切り替え
    // ------------------------------------------------------------

    IEnumerator Run(string scene)
    {
        yield return Fade(group, 1f, config.fadeOutSec);

        // 見えなくなった前のシーンを止める（読み込みの間に、対局や入力が裏で進まないように）
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) root.SetActive(false);
        blackCamera.enabled = true;

        AsyncOperation op = SceneManager.LoadSceneAsync(scene);
        op.allowSceneActivation = false;
        yield return ShowLoading(() => op.progress >= 0.9f);

        leaving = false; // ここからの依頼は、次のシーンからのもの
        op.allowSceneActivation = true;
        while (!op.isDone) yield return Tick();
        yield return Reveal();
    }

    IEnumerator RunImmediate(string scene)
    {
        group.alpha = 1f;
        content.alpha = 1f;
        SceneManager.LoadScene(scene); // 途中だった読み込みも、ここで片付く
        yield return null;
        leaving = false;
        yield return ShowLoading(() => true);
        yield return Reveal();
    }

    // 駒と文字を出して、読み込みが終わり、最短の時間がたつまで待つ
    IEnumerator ShowLoading(System.Func<bool> loaded)
    {
        for (float t = 0f; t < config.minLoadingSec || !loaded(); t += Step)
        {
            content.alpha = Mathf.MoveTowards(content.alpha, 1f, Step / ContentFadeSec);
            yield return Tick();
        }
    }

    // 次の画面を明るくする
    IEnumerator Reveal()
    {
        blackCamera.enabled = false;
        yield return Fade(content, 0f, ContentFadeSec); // 駒と文字を先に消す（読み込んだ直後の重いフレームも、この間に幕の裏で済ませる）
        yield return Fade(group, 0f, config.fadeInSec);
        canvas.gameObject.SetActive(false);
        running = null;
    }

    IEnumerator Fade(CanvasGroup target, float to, float sec)
    {
        while (!Mathf.Approximately(target.alpha, to))
        {
            target.alpha = sec > 0f ? Mathf.MoveTowards(target.alpha, to, Step / sec) : to;
            yield return Tick();
        }
    }

    static float Step => Mathf.Min(Time.unscaledDeltaTime, MaxStepSec);

    // 1 フレーム待つ（駒と文字を動かす）
    object Tick()
    {
        Animate(Step);
        return null;
    }

    // ------------------------------------------------------------
    //  駒と文字
    // ------------------------------------------------------------

    void Animate(float dt)
    {
        // 真横（見えない向き）から 1 回転して真横に戻ったら、次の駒に替える
        spin += dt / config.spinSec;
        if (spin >= 1f)
        {
            spin -= Mathf.Floor(spin);
            NextPiece();
        }
        float angle = (spin - 0.25f) * Mathf.PI * 2f;
        float cos = Mathf.Cos(angle);
        float width = Mathf.Abs(cos);
        float shift = Mathf.Sin(angle) * Mathf.Sign(cos); // こちらを向いている面の、左右の傾き（-1〜1）

        // 厚み：面の後ろに暗い駒を重ね、面と厚みの幅が合わせて駒 1 枚の見かけの幅になるようにずらす
        float w = face.rectTransform.sizeDelta.x;
        face.rectTransform.localScale = new Vector3(width, 1f, 1f);
        face.rectTransform.anchoredPosition = new Vector2(shift * Thickness * 0.5f, 0f);
        side.rectTransform.localScale = new Vector3(w > 0f ? width + Thickness * Mathf.Abs(shift) / w : width, 1f, 1f);
        float light = Mathf.Lerp(0.55f, 1f, width); // 横を向くほど暗く
        face.color = new Color(light, light, light, 1f);

        dotTime += dt;
        label.maxVisibleCharacters = LoadingText.Length - DotCount + (int)(dotTime / DotSec) % (DotCount + 1);
    }

    // 今と違う駒をランダムに選ぶ
    void NextPiece()
    {
        int n = config.pieces.Count;
        if (n == 0) return;
        if (pieceIndex < 0 || n == 1) pieceIndex = random.Next(n);
        else pieceIndex = (pieceIndex + 1 + random.Next(n - 1)) % n;
        Sprite sprite = config.pieces[pieceIndex];
        face.enabled = side.enabled = sprite != null;
        if (sprite == null) return;
        foreach (Image image in new[] { side, face })
        {
            image.sprite = sprite;
            image.rectTransform.sizeDelta = sprite.rect.size * PieceScale;
        }
    }

    // ------------------------------------------------------------
    //  部品
    // ------------------------------------------------------------

    void Build()
    {
        config = LoadingScreenConfig.LoadDefault();

        canvas = RuntimeUi.CreateCanvas("SceneTransitionCanvas", transform, CanvasOrder);
        group = canvas.gameObject.AddComponent<CanvasGroup>();

        // 黒い幕（出ている間は、下の画面のクリックを受け付けない）
        Image black = RuntimeUi.CreatePanel("Black", canvas.transform, Color.black, false);
        RuntimeUi.Stretch(black.rectTransform, new Vector2(-4f, -4f), new Vector2(4f, 4f));

        GameObject contentObj = new GameObject("Content", typeof(RectTransform));
        contentObj.transform.SetParent(canvas.transform, false);
        RuntimeUi.Stretch((RectTransform)contentObj.transform, Vector2.zero, Vector2.zero);
        content = contentObj.AddComponent<CanvasGroup>();

        // 右下の駒と、その左の文字
        GameObject piece = new GameObject("Piece", typeof(RectTransform));
        piece.transform.SetParent(contentObj.transform, false);
        RuntimeUi.Place((RectTransform)piece.transform, new Vector2(1f, 0f), new Vector2(56f, 44f), new Vector2(170f, 190f));
        side = CreatePieceImage("Side", piece.transform);
        side.color = new Color(0.42f, 0.27f, 0.16f, 1f);
        face = CreatePieceImage("Face", piece.transform);

        label = RuntimeUi.CreateText("Label", contentObj.transform, LoadingText, 52f, Color.white, TextAlignmentOptions.Right, RuntimeUi.LoadDisplayFont());
        label.fontStyle = FontStyles.Normal;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        RuntimeUi.Place(label.rectTransform, new Vector2(1f, 0f), new Vector2(250f, 99f), new Vector2(700f, 80f));

        GameObject cameraObj = new GameObject("BlackCamera");
        cameraObj.transform.SetParent(transform, false);
        blackCamera = cameraObj.AddComponent<Camera>();
        blackCamera.clearFlags = CameraClearFlags.SolidColor;
        blackCamera.backgroundColor = Color.black;
        blackCamera.cullingMask = 0;
        blackCamera.depth = -100f;
        blackCamera.enabled = false;

        canvas.gameObject.SetActive(false);
    }

    static Image CreatePieceImage(string name, Transform parent)
    {
        Image image = RuntimeUi.CreatePanel(name, parent, Color.white, false);
        image.raycastTarget = false;
        image.enabled = false; // 駒の絵が決まるまで出さない
        RectTransform rt = image.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        return image;
    }
}

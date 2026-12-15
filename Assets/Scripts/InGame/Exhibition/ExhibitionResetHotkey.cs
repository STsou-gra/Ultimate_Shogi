using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using TMPro;
using DG.Tweening;

// スタッフ用の強制リセット（展示）：来場者が対局の途中で席を立ったときなどに、どの画面からでもタイトル画面へ戻す。
//  ・F12：すぐ戻す（ExhibitionConfig.resetWithF12）
//  ・Esc を resetHoldSeconds 秒（既定 2 秒）押し続ける：画面の下に進み具合を出し、たまったら戻す。
//    パッドは View（Select）と Menu（Start）を同時に押し続ける。
//    ふつうの Esc（戻る・一時停止）はそのまま効く（押し始めて 0.35 秒たつまでは何も出さない）
// 戻すときは、CPU の思考・演出（DOTween）・再生の速さ・開いているポップアップ・前の来場者の編成と結果を片付けてから、タイトルのシーンを読み込む。
// 盤面の決まり・対局の結果には関わらない（途中の対局は記録せずに捨てる）。
// ゲームの起動時に自動で作り、シーンをまたいで残す（PadInputUpdater と同じ形）
[DefaultExecutionOrder(-900)]
public class ExhibitionResetHotkey : MonoBehaviour
{
    const float ShowAfter = 0.35f; // これより短い Esc は、ふつうの Esc として扱う（進み具合を出さない）

    float held;
    bool waitRelease;   // リセットした直後：キーを離すまで数えない
    Canvas canvas;
    Image fill;
    TextMeshProUGUI label;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        if (FindAnyObjectByType<ExhibitionResetHotkey>() != null) return;
        GameObject obj = new GameObject("ExhibitionResetHotkey");
        obj.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(obj);
        obj.AddComponent<ExhibitionResetHotkey>();
    }

    void Update()
    {
        ExhibitionConfig config = ExhibitionConfig.Current;
        if (!config.resetEnabled) return;
        Keyboard k = Keyboard.current;

        if (config.resetWithF12 && k != null && k.f12Key.wasPressedThisFrame)
        {
            ResetToTitle("F12");
            return;
        }

        bool holding = config.resetHoldSeconds > 0f &&
            ((k != null && k.escapeKey.isPressed) || (PadInput.Held(PadInput.Button.View) && PadInput.Held(PadInput.Button.Menu)));
        if (!holding)
        {
            held = 0f;
            waitRelease = false;
            ShowProgress(0f);
            return;
        }
        if (waitRelease) return;
        held += Time.unscaledDeltaTime; // 再生の速さ（Time.timeScale）・一時停止に関係なく数える
        ShowProgress(held < ShowAfter ? 0f : Mathf.Clamp01(held / config.resetHoldSeconds));
        if (held >= config.resetHoldSeconds)
        {
            waitRelease = true;
            held = 0f;
            ShowProgress(0f);
            ResetToTitle("Esc 長押し");
        }
    }

    // どの画面からでも、タイトル画面へ安全に戻す（展示のスタッフ用）
    public static void ResetToTitle(string reason)
    {
        Debug.Log($"[展示] スタッフ用リセット（{reason}）：タイトル画面へ戻します");

        // 考えている CPU を止める（別スレッドの結果は捨てる。オブジェクトはシーンの読み込みで消える）
        foreach (CpuPlayer cpu in FindObjectsByType<CpuPlayer>(FindObjectsSortMode.None)) cpu.CancelThinking();
        // 棋譜の再生（4 倍速）・演出の途中で止まっていても戻せるように
        Time.timeScale = 1f;
        DOTween.KillAll();
        SkillDetailPopup.CloseCurrent();

        // 前の来場者の設定・結果を残さない（次の人はおすすめ編成から始まる）
        GameResult.Winner = null;
        GameResult.IsDraw = false;
        GameResult.Raid = null;
        DeckTransferManager.Player1SelectedDeck = null;
        DeckTransferManager.Player2SelectedDeck = null;
        KifuSession.TakeRequest();          // 予約されていた棋譜の再生を捨てる
        KifuSession.LastReplayResult = null;
        MatchSetup.Seed = null;
        MatchSetup.RaidEdit = RaidEditTarget.None;
        MatchSetup.RaidReturnToReview = false;
        MatchSetup.SetTwoPlayers();
        TitleView.LastMode = "versus";
        RuntimeUi.ClearUiSelection();

        SceneManager.LoadScene(SceneNames.Title);
    }

    // 長押しの進み具合（0 なら隠す）。画面の下の真ん中に帯を出す
    void ShowProgress(float t)
    {
        if (t <= 0f)
        {
            if (canvas != null && canvas.gameObject.activeSelf) canvas.gameObject.SetActive(false);
            return;
        }
        if (canvas == null) Build();
        if (!canvas.gameObject.activeSelf) canvas.gameObject.SetActive(true);
        fill.fillAmount = t;
        label.text = $"スタッフ用リセット：押し続けるとタイトルへ戻ります（{Mathf.CeilToInt((1f - t) * ExhibitionConfig.Current.resetHoldSeconds * 10f) / 10f:0.0} 秒）";
    }

    void Build()
    {
        canvas = RuntimeUi.CreateCanvas("ResetHoldCanvas", transform, 5000);
        Image box = RuntimeUi.CreatePanel("Box", canvas.transform, RuntimeUi.BoxColor, true);
        RuntimeUi.Place(box.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 40f), new Vector2(980f, 96f));
        label = RuntimeUi.CreateText("Label", box.transform, "", 26f, Color.white, TextAlignmentOptions.Center, RuntimeUi.LoadFont());
        RuntimeUi.Stretch(label.rectTransform, new Vector2(16f, 34f), new Vector2(-16f, -6f));
        Image track = RuntimeUi.CreatePanel("Track", box.transform, RuntimeUi.ArcadeOff, false);
        RuntimeUi.Stretch(track.rectTransform, new Vector2(16f, 12f), new Vector2(-16f, -66f));
        fill = RuntimeUi.CreatePanel("Fill", track.transform, RuntimeUi.ArcadeRed, false);
        RuntimeUi.Stretch(fill.rectTransform, Vector2.zero, Vector2.zero);
        Texture2D white = Texture2D.whiteTexture;
        fill.sprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(0.5f, 0.5f));
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        canvas.gameObject.SetActive(false);
    }
}

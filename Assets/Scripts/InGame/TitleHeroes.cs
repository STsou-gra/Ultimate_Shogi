using UnityEngine;
using UnityEngine.UI;

// タイトル画面のロゴの下の場面（GameTitle シーンの B_Heroes）：炎をまとった飛竜を、狙撃手が照準で追って撃つ。文字を使わずにゲームの雰囲気を伝える。
// 部品はシーンに置いてあり、このクラスは動かすだけ（炎は TitleFlames が自分で動く）
public class TitleHeroes : MonoBehaviour
{
    const float SniperIn = 0.9f, DragonIn = 1.05f, InTime = 0.4f; // 登場の時刻と長さ
    const float FirstAim = 1.8f, Cycle = 5.2f;                    // 狙い始める時刻と、1 発ごとの間隔
    const float LockAt = 2.9f, ShotAt = 3.4f, FadeAt = 3.9f;      // 1 周の中の時刻：狙いを定める・撃つ・照準が消える

    [SerializeField] private RectTransform sniper;
    [SerializeField] private RectTransform dragon;   // 飛竜の本体と炎をまとめた枠
    [SerializeField] private Image dragonGlow;
    [SerializeField] private RectTransform muzzle;   // 狙撃手の銃口（弾の出どころ。sniper の子）
    [SerializeField] private Image reticle;
    [SerializeField] private Image tracer;           // 弾の軌跡（左の端が銃口。長さは標的まで）
    [SerializeField] private Image muzzleFlash;
    [SerializeField] private Image hitFlash;

    Vector2 sniperHome, dragonHome;
    float sniperAngle, glowAlpha, time;

    void Start()
    {
        sniperHome = sniper.anchoredPosition;
        sniperAngle = sniper.localEulerAngles.z;
        dragonHome = dragon.anchoredPosition;
        glowAlpha = dragonGlow.color.a;
        reticle.sprite = MagicSprites.Reticle;
        LateUpdate();
    }

    void LateUpdate()
    {
        time += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        float t = time < FirstAim ? -1f : (time - FirstAim) % Cycle;
        float sinceShot = t >= ShotAt ? t - ShotAt : -1f;
        float kick = sinceShot >= 0f ? Mathf.Exp(-sinceShot * 9f) : 0f;         // 狙撃手の反動
        float hit = sinceShot >= 0.05f ? Mathf.Exp(-(sinceShot - 0.05f) * 6f) : 0f; // 飛竜ののけぞり

        float enter = Ease((time - SniperIn) / InTime);
        sniper.anchoredPosition = sniperHome + new Vector2(-520f * (1f - enter) - 34f * kick, Mathf.Sin(time * 1.7f) * 5f);
        sniper.localEulerAngles = new Vector3(0f, 0f, sniperAngle + 9f * kick);

        enter = Ease((time - DragonIn) / InTime);
        dragon.anchoredPosition = dragonHome + new Vector2(30f * hit + Mathf.Sin(time * 70f) * 7f * hit, Mathf.Sin(time * 2.1f) * 11f - 460f * (1f - enter));
        dragon.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(time * 1.3f) * 2.5f - 8f * hit);
        float beat = Mathf.Sin(time * 4.2f) * 0.018f; // 羽ばたくように、横と縦が交互に伸び縮みする
        dragon.localScale = new Vector3(1f + beat, 1f - beat, 1f);
        dragonGlow.color = RuntimeUi.WithAlpha(dragonGlow.color, glowAlpha * enter * (0.8f + 0.2f * Mathf.Sin(time * 5f)));

        // 照準：飛竜の上をさまよい（黄）、狙いを定めると縮んで止まる（赤。対局中の照準と同じ色分け）
        float locked = Mathf.Clamp01((t - LockAt) / 0.2f);
        Vector2 wander = new Vector2(Mathf.Sin(time * 1.9f) * 105f, Mathf.Sin(time * 2.7f + 1f) * 85f);
        Vector2 target = dragonHome + Vector2.Lerp(wander, new Vector2(0f, 20f), locked);
        reticle.rectTransform.anchoredPosition = target;
        reticle.rectTransform.localScale = Vector3.one * (Mathf.Lerp(1.25f, 0.8f, locked) + 0.5f * kick);
        reticle.rectTransform.localEulerAngles = new Vector3(0f, 0f, 90f * (1f - locked) * Mathf.Sin(time * 0.9f));
        reticle.color = RuntimeUi.WithAlpha(Color.Lerp(RuntimeUi.ArcadeYellow, RuntimeUi.ArcadeRed, locked), t < 0f ? 0f : Mathf.Clamp01(t / 0.3f) * Mathf.Clamp01((FadeAt - t) / 0.3f));

        // 弾：軌跡が銃口から伸びて、すぐ消える
        float shot = sinceShot >= 0f ? Mathf.Clamp01(1f - sinceShot / 0.22f) : 0f;
        RectTransform root = (RectTransform)transform;
        Vector2 from = root.InverseTransformPoint(muzzle.position);
        Vector2 to = target - from;
        tracer.rectTransform.anchoredPosition = from;
        tracer.rectTransform.sizeDelta = new Vector2(to.magnitude, 4f + 14f * shot);
        tracer.rectTransform.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg);
        tracer.color = RuntimeUi.WithAlpha(tracer.color, shot);
        Flash(muzzleFlash, from, shot);
        Flash(hitFlash, target, sinceShot >= 0.05f ? Mathf.Clamp01(1f - (sinceShot - 0.05f) / 0.3f) : 0f);
    }

    static void Flash(Image image, Vector2 at, float strength)
    {
        image.rectTransform.anchoredPosition = at;
        image.rectTransform.localScale = Vector3.one * (1.4f - 0.6f * strength);
        image.color = RuntimeUi.WithAlpha(image.color, strength);
    }

    // 行き過ぎてから戻る
    static float Ease(float t)
    {
        t = Mathf.Clamp01(t) - 1f;
        return 1f + t * t * (2.4f * t + 1.4f);
    }
}

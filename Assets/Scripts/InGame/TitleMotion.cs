using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// タイトル画面（TitleView）の背景とロゴの動き。GameTitle シーンの TitleCanvas に置き、シーンの部品を参照して動かすだけ（参照が空のものは動かさない）。
//  ・ロゴ：開くと 1 文字ずつ判を押すように出て、そのあとは数秒ごとに文字が順に跳ねる
//  ・英語の題：1 文字ずつ打ち出し、ときどきちらつく
//  ・背景：集中線が回る・赤い帯の縞が流れる・駒の影が漂って上っていく・飾りの駒が揺れる
// ロゴの下の狙撃手と飛竜は TitleHeroes、カードの動きは TitleView と TitleModeCard
public class TitleMotion : MonoBehaviour
{
    const float StampStart = 0.15f, StampGap = 0.1f, StampTime = 0.24f; // ロゴの文字が出る時刻・間隔・長さ
    const float HopStart = 3f, HopEvery = 5f, HopGap = 0.08f, HopTime = 0.42f, HopHeight = 30f;
    const float TypeStart = 0.8f, TypePerSecond = 26f;

    [Header("ロゴ")]
    [SerializeField] private RectTransform logo;
    [SerializeField] private TextMeshProUGUI[] logoLayers; // 同じ文字の重なり（影・本体）。同じ動きをさせる
    [SerializeField] private TextMeshProUGUI english;

    [Header("背景")]
    [SerializeField] private RectTransform burst;
    [SerializeField] private TitleStripes stripes;
    [SerializeField] private RectTransform edge;           // 赤い帯の左の黄色い線
    [SerializeField] private RectTransform[] pieces;       // 飾りの駒
    [SerializeField] private RectTransform drift;          // 漂う駒の影を入れるところ
    [SerializeField] private Sprite driftSprite;
    [SerializeField] private int driftCount = 16;

    class Drifter
    {
        public RectTransform Rect;
        public float X, Y, Speed, Spin, Angle, Phase;
    }

    struct Home
    {
        public Vector2 Position;
        public float Angle;
    }

    readonly List<Drifter> drifters = new List<Drifter>();
    Home[] pieceHome;
    TMP_MeshInfo[][] baseMesh; // ロゴの、動かす前の頂点
    Vector2 logoHome, edgeSize;
    float time;

    void Start()
    {
        if (logo != null) logoHome = logo.anchoredPosition;
        if (edge != null) edgeSize = edge.sizeDelta;
        pieceHome = new Home[pieces.Length];
        for (int i = 0; i < pieces.Length; i++) pieceHome[i] = HomeOf(pieces[i]);

        baseMesh = new TMP_MeshInfo[logoLayers.Length][];
        for (int i = 0; i < logoLayers.Length; i++)
        {
            logoLayers[i].ForceMeshUpdate();
            baseMesh[i] = logoLayers[i].textInfo.CopyMeshInfoVertexData();
        }
        BuildDrift();
        LateUpdate();
    }

    static Home HomeOf(RectTransform r) => new Home { Position = r.anchoredPosition, Angle = r.localEulerAngles.z };

    // 駒の影：位置・大きさ・速さは番号ごとに決まった乱数（毎回同じ並びで始まる）
    void BuildDrift()
    {
        if (drift == null || driftSprite == null) return;
        Rect area = drift.rect;
        for (int i = 0; i < driftCount; i++)
        {
            int seed = i + 1;
            float R(int k) => Mathf.Abs(Mathf.Sin(seed * 12.9898f + k * 78.233f) * 43758.5453f) % 1f;
            Image img = new GameObject("Drift", typeof(RectTransform)).AddComponent<Image>();
            img.sprite = driftSprite;
            img.raycastTarget = false;
            float depth = R(1); // 0：遠い（小さく・暗く・遅い）〜 1：近い
            img.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.06f, 0.2f, depth));
            RectTransform rect = img.rectTransform;
            rect.SetParent(drift, false);
            float size = Mathf.Lerp(44f, 130f, depth);
            rect.sizeDelta = new Vector2(size, size);
            drifters.Add(new Drifter
            {
                Rect = rect,
                X = Mathf.Lerp(area.xMin, area.xMax, (i + R(2)) / driftCount),
                Y = Mathf.Lerp(area.yMin, area.yMax, R(3)),
                Speed = Mathf.Lerp(24f, 78f, depth),
                Spin = Mathf.Lerp(-28f, 28f, R(4)),
                Angle = R(5) * 360f,
                Phase = R(6) * Mathf.PI * 2f,
            });
        }
    }

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); // シーンを読み込んだ直後の長いフレームで演出が飛ばないように
        time += dt;
        AnimateLogo();
        AnimateEnglish();
        AnimateBackground(dt);
    }

    // ------------------------------------------------------------
    //  ロゴ
    // ------------------------------------------------------------

    void AnimateLogo()
    {
        for (int i = 0; i < logoLayers.Length; i++) AnimateLetters(logoLayers[i], baseMesh[i]);
        if (logo == null) return;
        // 文字が押されるたびに小さく揺れる。そのあとはゆっくり上下する
        float shake = 0f;
        int count = logoLayers.Length > 0 ? logoLayers[0].textInfo.characterCount : 0;
        for (int i = 0; i < count; i++)
        {
            float since = time - (StampStart + i * StampGap + StampTime);
            if (since >= 0f && since < 0.18f) shake = Mathf.Max(shake, 1f - since / 0.18f);
        }
        Vector2 jitter = new Vector2(Mathf.Sin(time * 91f), Mathf.Cos(time * 77f)) * (9f * shake);
        logo.anchoredPosition = logoHome + jitter + new Vector2(0f, Mathf.Sin(time * 1.3f) * 6f);
    }

    void AnimateLetters(TextMeshProUGUI text, TMP_MeshInfo[] source)
    {
        TMP_TextInfo info = text.textInfo;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo c = info.characterInfo[i];
            if (!c.isVisible || c.materialReferenceIndex >= source.Length) continue;
            Vector3[] from = source[c.materialReferenceIndex].vertices;
            Vector3[] to = info.meshInfo[c.materialReferenceIndex].vertices;
            Color32[] fromColors = source[c.materialReferenceIndex].colors32;
            Color32[] toColors = info.meshInfo[c.materialReferenceIndex].colors32;
            int v = c.vertexIndex;
            if (v + 3 >= from.Length || v + 3 >= to.Length) continue;

            float enter = Mathf.Clamp01((time - StampStart - i * StampGap) / StampTime);
            float scale = 1f + 1.6f * (1f - enter * enter);
            float hop = time < HopStart ? 0f : ((time - HopStart) % HopEvery - i * HopGap) / HopTime;
            float lift = hop > 0f && hop < 1f ? Mathf.Sin(hop * Mathf.PI) : 0f;
            Vector3 center = (from[v] + from[v + 2]) * 0.5f;
            Vector3 up = new Vector3(0f, lift * HopHeight, 0f);
            float alpha = Mathf.Clamp01(enter * 2f);
            for (int k = 0; k < 4; k++)
            {
                to[v + k] = center + (from[v + k] - center) * (scale + lift * 0.06f) + up;
                Color32 color = fromColors[v + k];
                color.a = (byte)(color.a * alpha);
                toColors[v + k] = color;
            }
        }
        text.UpdateVertexData(TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32);
    }

    void AnimateEnglish()
    {
        if (english == null) return;
        english.maxVisibleCharacters = Mathf.Max(0, Mathf.FloorToInt((time - TypeStart) * TypePerSecond));
        // 数秒に一度、短く 2 回ちらつく（電光の表示らしく）
        float t = time % 4.3f;
        english.alpha = (t > 4f && t < 4.05f) || (t > 4.12f && t < 4.17f) ? 0.25f : 1f;
    }

    // ------------------------------------------------------------
    //  背景
    // ------------------------------------------------------------

    void AnimateBackground(float dt)
    {
        if (burst != null) burst.localEulerAngles = new Vector3(0f, 0f, time * 3f);
        if (stripes != null) stripes.rectTransform.anchoredPosition = new Vector2(0f, time * 45f % stripes.Period);
        if (edge != null) edge.sizeDelta = new Vector2(edgeSize.x + 5f * Mathf.Sin(time * 2.4f), edgeSize.y);

        for (int i = 0; i < pieces.Length; i++)
        {
            float phase = i * 2.1f;
            pieces[i].anchoredPosition = pieceHome[i].Position + new Vector2(Mathf.Sin(time * 0.9f + phase) * 10f, Mathf.Sin(time * 1.5f + phase) * 18f);
            pieces[i].localEulerAngles = new Vector3(0f, 0f, pieceHome[i].Angle + Mathf.Sin(time * 1.1f + phase) * 9f);
        }

        if (drifters.Count == 0) return;
        Rect area = drift.rect;
        foreach (Drifter d in drifters)
        {
            float margin = d.Rect.sizeDelta.y;
            d.Y += d.Speed * dt;
            if (d.Y > area.yMax + margin) d.Y = area.yMin - margin;
            d.Angle += d.Spin * dt;
            d.Rect.anchoredPosition = new Vector2(d.X + Mathf.Sin(time * 0.6f + d.Phase) * 24f, d.Y) - area.center;
            d.Rect.localEulerAngles = new Vector3(0f, 0f, d.Angle);
        }
    }
}

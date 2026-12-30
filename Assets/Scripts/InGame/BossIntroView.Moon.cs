using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using TMPro;

// 月王（要塞の EX-HARD）の登場演出（BossIntroView の続き。partial）。
//  1. 画面の左右と盤のふちに、エラーメッセージのホログラムの窓が次々と開く（位置がずれたり、またたいたりする）
//  2. 定位置に、月王の絵が 1 ビット（四角い 1 マス）ずつ現れる（Resources/Shaders/BitReveal）。周りの窓からビットが飛んできて組み上がる
//  3. 全部そろうと光り、名前の帯へ。窓は、帯が閉じる前に次々と消える
// ほかの EX-HARD のボスにある黒雲・落雷・差し込む光・盤の上の電流は出さない
public partial class BossIntroView
{
    private const int PanelOrder = 20;          // 窓の描画順（1 つにつき 3 つ使う。駒（10）の上・ビットの下）
    private const float PanelsSec = 2.3f;       // 窓がすべて開くまで
    private const float BitsSec = 2.3f;         // 月王がすべて表示されるまで
    private const float PanelsCloseAt = 1.55f;  // 名前の帯が開き始めてから、窓が閉じ始めるまで

    private static readonly Color HoloCyan = RuntimeUi.Hex(0x35f5e4), HoloRed = RuntimeUi.Hex(0xff4060), HoloAmber = RuntimeUi.Hex(0xffb52e);

    private static readonly string[][] Messages =
    {
        new[] { "ERROR", "UNAUTHORIZED ACCESS" },
        new[] { "WARNING", "INTRUDER DETECTED" },
        new[] { "SYSTEM FAILURE", "DEFENSE PROGRAM LOST" },
        new[] { "ACCESS DENIED", "PERMISSION : NONE" },
        new[] { "CRITICAL ERROR", "LUNAR GATE BREACHED" },
        new[] { "警告", "侵入者を検知" },
        new[] { "エラー", "防衛プログラム 応答なし" },
        new[] { "DATA CORRUPTED", "SECTOR 05 UNREADABLE" },
        new[] { "FATAL ERROR", "MEMORY OVERFLOW" },
        new[] { "警告", "月王 強制起動" },
    };

    private class Panel
    {
        public Transform Root;
        public SpriteRenderer Back, Bar;
        public LineRenderer Frame;
        public TextMeshPro Title, Body;
        public Vector2 Pos;
        public Color Color;
        public float OpenAt, CloseAt;           // 開き始める・閉じ始める時刻（holoTime）
        public float GlitchIn, Glitch, Shift;   // 次に乱れるまで・乱れている残り・横のずれ
    }
    private readonly List<Panel> panels = new List<Panel>();
    private float holoTime = -1f;
    private float bitDue, stripIn;
    private Vector2 moonCenter;
    private SpriteRenderer bitBody;
    private Material bitMaterial;
    private float bitProgress;
    private static readonly int ProgressId = Shader.PropertyToID("_Progress");

    async Awaitable CompileMoonKing(Vector2 center, CancellationToken token)
    {
        moonCenter = center;
        BuildPanels();
        holoTime = 0f;
        bossView.SetIntroDrop(0f);
        bossView.SetIntroLook(Color.white, 0f); // 絵は、そろうまで BitReveal のほうを見せる
        Shader shader = Resources.Load<Shader>("Shaders/BitReveal");
        if (shader != null && shader.isSupported)
        {
            bitMaterial = new Material(shader);
            bitMaterial.SetFloat(ProgressId, 0f);
            bitBody = NewSprite("BitBody", null, FrontOrder - 25);
            bitBody.sharedMaterial = bitMaterial;
            bitBody.enabled = false;
        }
        else Debug.LogWarning("ビット表示のシェーダー（Resources/Shaders/BitReveal）が使えないので、月王は少しずつ濃くして表示します");
        await Awaitable.WaitForSecondsAsync(0.75f, token);

        for (float t = 0f; t < BitsSec; t += Time.deltaTime)
        {
            bitProgress = t / BitsSec;
            if (bitMaterial != null) bitMaterial.SetFloat(ProgressId, bitProgress);
            else bossView.SetIntroLook(Color.white, bitProgress);
            await Awaitable.NextFrameAsync(token);
        }
        // すべてそろった
        bitProgress = 1f;
        DropBitBody();
        bossView.SetIntroLook(Color.white, 1f);
        fx.Flash(HoloCyan, 0.28f, 0.35f);
        fx.Spark(center, HoloCyan, 1.6f, 24);
        Ring(center, HoloCyan, 8.5f, 0.6f);
        fx.After(0.1f, () => Ring(center, Color.white, 6f, 0.5f));
        fx.Shake(9f, 0.35f);
        foreach (Panel p in panels) p.Glitch = Random.Range(0.1f, 0.3f); // 窓が一斉に乱れる
        await Awaitable.WaitForSecondsAsync(0.5f, token);
        fx.After(PanelsCloseAt, ClosePanels);
    }

    void DropBitBody()
    {
        if (bitBody != null) Destroy(bitBody.gameObject);
        bitBody = null;
    }

    // ------------------------------------------------------------
    //  エラーメッセージの窓
    // ------------------------------------------------------------

    void BuildPanels()
    {
        TMP_FontAsset font = RuntimeUi.LoadFont();
        // 画面の周り：左右 3 列 × 6 段（盤の外）と、盤の左右のふちに小さな窓。中央は空けておく
        List<Vector3> slots = new List<Vector3>(); // x, y, 大きさ
        for (int side = -1; side <= 1; side += 2)
        {
            for (int row = 0; row < 6; row++)
            {
                float y = 4.3f - row * 1.72f;
                slots.Add(new Vector3(side * 8.3f, y - 0.5f, 1f));
                slots.Add(new Vector3(side * 6.7f, y + 0.25f, 1.08f));
                slots.Add(new Vector3(side * 5.3f, y - 0.35f, 0.84f));
            }
            for (int row = 0; row < 3; row++) slots.Add(new Vector3(side * (4.2f - 0.25f * (row % 2)), 0.6f - row * 2.1f, 0.62f));
        }
        for (int i = slots.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (slots[i], slots[j]) = (slots[j], slots[i]);
        }
        for (int i = 0; i < slots.Count; i++)
        {
            Vector2 at = new Vector2(slots[i].x + Random.Range(-0.3f, 0.3f), slots[i].y + Random.Range(-0.22f, 0.22f));
            // はじめはぽつぽつ、だんだん速く開く
            float open = PanelsSec * Mathf.Pow((i + 0.5f) / slots.Count, 0.62f);
            panels.Add(NewPanel(font, at, slots[i].z, PanelOrder + i * 2, open));
        }
    }

    Panel NewPanel(TMP_FontAsset font, Vector2 at, float scale, int order, float openAt)
    {
        float r = Random.value;
        Panel p = new Panel { Pos = at, OpenAt = openAt, CloseAt = float.MaxValue, Color = r < 0.58f ? HoloRed : r < 0.72f ? HoloAmber : HoloCyan, GlitchIn = Random.Range(0.2f, 1.4f) };
        p.Root = new GameObject("HoloPanel").transform;
        p.Root.SetParent(transform, false);
        p.Root.localPosition = new Vector3(at.x, at.y, -0.08f);
        float w = Random.Range(2.3f, 2.9f) * scale, h = Random.Range(1.05f, 1.35f) * scale, bar = 0.34f * scale;

        p.Back = Child(p.Root, NewSprite("Back", MagicSprites.Square, order), Vector2.zero, new Vector2(w, h));
        p.Bar = Child(p.Root, NewSprite("Bar", MagicSprites.Square, order + 1), new Vector2(0f, (h - bar) * 0.5f), new Vector2(w, bar));
        p.Frame = NewLine("Frame");
        p.Frame.transform.SetParent(p.Root, false);
        p.Frame.loop = true;
        p.Frame.sortingOrder = order + 1;
        p.Frame.positionCount = 4;
        p.Frame.startWidth = p.Frame.endWidth = 0.035f;
        p.Frame.SetPositions(new[] { new Vector3(-w, h) * 0.5f, new Vector3(w, h) * 0.5f, new Vector3(w, -h) * 0.5f, new Vector3(-w, -h) * 0.5f });

        string[] text = Messages[Random.Range(0, Messages.Length)];
        p.Title = NewText(p.Root, font, text[0], 2.5f * scale, new Vector2(0f, (h - bar) * 0.5f), new Vector2(w - 0.16f, bar), order + 1, FontStyles.Bold);
        string body = $"{text[1]}\nCODE 0x{Random.Range(0x1000, 0xffff):X4}{Random.Range(0x1000, 0xffff):X4}";
        p.Body = NewText(p.Root, font, body, 1.75f * scale, new Vector2(0f, -bar * 0.5f), new Vector2(w - 0.16f, h - bar), order + 1, FontStyles.Normal);
        p.Root.gameObject.SetActive(false);
        return p;
    }

    static SpriteRenderer Child(Transform parent, SpriteRenderer sr, Vector2 at, Vector2 size)
    {
        sr.transform.SetParent(parent, false);
        sr.transform.localPosition = at;
        sr.transform.localScale = new Vector3(size.x, size.y, 1f);
        return sr;
    }

    TextMeshPro NewText(Transform parent, TMP_FontAsset font, string text, float size, Vector2 at, Vector2 rect, int order, FontStyles style)
    {
        GameObject obj = new GameObject("Text", typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = new Vector3(at.x, at.y, -0.01f);
        TextMeshPro t = obj.AddComponent<TextMeshPro>();
        if (font != null) t.font = font;
        t.rectTransform.sizeDelta = rect;
        t.enableAutoSizing = true; // 窓の幅に収める
        t.fontSizeMin = 0.6f;
        t.fontSizeMax = size;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.MidlineLeft;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.overflowMode = TextOverflowModes.Overflow;
        t.sortingLayerID = layer;
        t.sortingOrder = order;
        t.text = text;
        return t;
    }

    // 窓を次々に閉じる
    void ClosePanels()
    {
        foreach (Panel p in panels) p.CloseAt = holoTime + Random.Range(0f, 0.45f);
    }

    void UpdateHolograms(float dt)
    {
        if (holoTime < 0f) return;
        holoTime += dt;
        foreach (Panel p in panels) UpdatePanel(p, dt);
        if (fadeTo <= 0f) return;

        // ときどき、画面を横切る乱れの線
        stripIn -= dt;
        if (stripIn <= 0f)
        {
            stripIn = Random.Range(0.08f, 0.3f);
            AddMote(MagicSprites.Square, FrontOrder - 15, new Vector2(0f, Random.Range(-5f, 5f)), new Vector2(0f, -1.5f), new Vector2(21f, Random.Range(0.03f, 0.14f)), 0.13f, new Color(HoloCyan.r, HoloCyan.g, HoloCyan.b, 0.22f));
        }
        if (bitProgress <= 0f || bitProgress >= 0.9f) return;
        // 周りから飛んでくるビット
        bitDue += dt * 60f;
        while (bitDue >= 1f)
        {
            bitDue -= 1f;
            Vector2 to = moonCenter + new Vector2(Random.Range(-1.2f, 1.2f), Random.Range(-1.4f, 1.4f));
            Vector2 from = new Vector2((Random.value < 0.5f ? -1f : 1f) * Random.Range(4f, 7.5f), Random.Range(-3f, 5f));
            float sec = Random.Range(0.3f, 0.5f), size = Random.Range(0.08f, 0.15f);
            AddMote(MagicSprites.Square, FrontOrder - 24, from, (to - from) / sec, new Vector2(size, size), sec, Random.value < 0.3f ? Color.white : HoloCyan);
        }
    }

    void UpdatePanel(Panel p, float dt)
    {
        const float openSec = 0.14f, closeSec = 0.12f;
        bool on = holoTime >= p.OpenAt && holoTime < p.CloseAt + closeSec;
        if (p.Root.gameObject.activeSelf != on) p.Root.gameObject.SetActive(on);
        if (!on) return;
        float open = Mathf.Clamp01((holoTime - p.OpenAt) / openSec), close = Mathf.Clamp01((holoTime - p.CloseAt) / closeSec);

        p.GlitchIn -= dt;
        if (p.GlitchIn <= 0f)
        {
            p.GlitchIn = Random.Range(0.5f, 1.8f);
            p.Glitch = Random.Range(0.05f, 0.14f);
        }
        p.Glitch = Mathf.Max(0f, p.Glitch - dt);
        bool glitch = p.Glitch > 0f;
        if (dt > 0f) p.Shift = glitch ? Random.Range(-0.16f, 0.16f) : 0f;

        // 横の線から上下に開く・上下につぶれて閉じる
        p.Root.localScale = new Vector3((0.4f + 0.6f * open) * (1f + 0.15f * close), Mathf.Max(0.02f, open * open * (1f - close)), 1f);
        p.Root.localPosition = new Vector3(p.Pos.x + p.Shift, p.Pos.y, -0.08f);

        float a = fade * (1f - 0.6f * close) * (glitch ? Random.Range(0.35f, 1f) : 0.93f + 0.07f * Mathf.Sin(holoTime * 23f + p.Pos.y * 5f));
        Color c = p.Color;
        p.Back.color = new Color(c.r * 0.13f, c.g * 0.13f, c.b * 0.15f, 0.95f * a);
        p.Bar.color = new Color(c.r, c.g, c.b, 0.85f * a);
        p.Frame.startColor = p.Frame.endColor = new Color(c.r, c.g, c.b, 0.95f * a);
        p.Title.color = new Color(0.03f, 0.03f, 0.05f, a);
        p.Body.color = new Color(Mathf.Lerp(c.r, 1f, 0.35f), Mathf.Lerp(c.g, 1f, 0.35f), Mathf.Lerp(c.b, 1f, 0.35f), a);
    }
}

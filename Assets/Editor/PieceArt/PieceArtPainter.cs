using System.Collections.Generic;
using TMPro;
using UnityEngine;

// 駒の絵を 1 枚描く（エディタ専用。CPU で 1 ピクセルずつ色を決める。MagicSprites.Make と同じ考え方）。
// 駒の地は図形だけで描く（五角形・側面の厚み・縁の帯・木目）。文字は TMP のフォントアセットの SDF（文字の輪郭までの距離の画像）から描く。
// 座標は単位（絵の中心が原点・上が +y）。形はどれも「外側が正の距離」で表し、距離から縁の滑らかさ（アンチエイリアス）を出す
public static class PieceArtPainter
{
    // 絵を描いて返す（呼んだ側が Object.DestroyImmediate で消す）。font には entry の文字が入っていること（PieceArtBaker.CreateFont）
    public static Texture2D Paint(PieceArtSet set, PieceArtEntry entry, TMP_FontAsset font, bool useLongText)
    {
        float ppu = set.pixelsPerUnit * entry.detail;
        float px = 1f / ppu;
        Shape shape = new Shape(set, entry.size);
        Palette pal = new Palette(set, entry);

        // 絵の大きさ：駒の形（側面・外の線まで）に 2 ピクセルの余裕。光・導火線があればそこまで。駒の中心が絵の中心
        Vector2 half = new Vector2(shape.Width * 0.5f, shape.Top) + Vector2.one * 2f * px;
        if (pal.glow.a > 0f) half += Vector2.one * (entry.theme == PieceArtTheme.Custom ? 0.18f : 0.1f); // ボスは大きく広げるので、光が端で切れて見えないように広めに
        if (entry.mark == PieceArtMark.Fuse) half = Vector2.Max(half, FuseTip + Vector2.one * 0.03f);
        Vector2[][] ornaments = Ornaments(entry.mark, entry.size);
        float around = entry.hologram ? HoloGlowWidth : set.outlineWidth; // ホログラムは飾りの外にも光がある
        foreach (Vector2[] poly in ornaments)
            foreach (Vector2 v in poly) half = Vector2.Max(half, new Vector2(Mathf.Abs(v.x), Mathf.Abs(v.y)) + Vector2.one * (around + 2f * px));
        if (HasHalo(entry.mark)) half = Vector2.Max(half, HaloCenter(shape, entry.size) + new Vector2(0f, HaloSize.y * entry.size) + Vector2.one * (0.05f + 2f * px));
        if (entry.hologram) half = Vector2.Max(half, new Vector2(shape.Width * 0.5f, shape.Top) + Vector2.one * (HoloGlowWidth + 2f * px));
        int w = Mathf.CeilToInt(half.x * 2f * ppu);
        int h = Mathf.CeilToInt(half.y * 2f * ppu);
        Vector2 canvas = new Vector2(w, h) * px;
        List<Glyph> glyphs = Layout(set, entry, font, shape, useLongText);
        Vector2 textCenter = glyphs.Count > 0 ? (glyphs[0].center + glyphs[glyphs.Count - 1].center) * 0.5f : new Vector2(0f, shape.TextY);
        Vector2[] fuse = entry.mark == PieceArtMark.Fuse ? FusePoints(shape) : null;
        float seed = (entry.fileName ?? "").GetHashCode() % 997 * 0.37f; // 駒ごとに木目を少し変える

        Color[] pixels = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) * px - canvas.x * 0.5f, (y + 0.5f) * px - canvas.y * 0.5f);
                pixels[y * w + x] = entry.hologram ? ShadeHologram(p, px, set, entry, shape, pal, glyphs, textCenter, ornaments)
                    : Shade(p, px, set, entry, shape, pal, glyphs, textCenter, fuse, ornaments, seed);
            }
        }

        Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    static Color Shade(Vector2 p, float px, PieceArtSet set, PieceArtEntry entry, Shape shape, Palette pal,
                       List<Glyph> glyphs, Vector2 textCenter, Vector2[] fuse, Vector2[][] ornaments, float seed)
    {
        Color c = new Color(0f, 0f, 0f, 0f);
        float body = shape.Distance(p);                                  // 駒の表
        float sideBody = shape.Distance(p + new Vector2(0f, set.thickness)); // 側面（表を少し下にずらした形）
        float silhouette = Mathf.Min(body, sideBody);

        // 外の光（火薬）
        if (pal.glow.a > 0f && silhouette > 0f) c = Over(c, pal.glow, Mathf.Exp(-silhouette / 0.035f));

        // 導火線（駒の外へ出るので、駒より先に描く。根元は駒の下に隠れる）
        if (fuse != null)
        {
            float d = PolylineDistance(p, fuse);
            c = Over(c, pal.outline, Cover(d - 0.016f, px));
            c = Over(c, set.fuse, Cover(d - 0.009f, px));
        }

        // 角・鍬形（肩の後ろから出る。根元は駒の下に隠れる）
        foreach (Vector2[] poly in ornaments)
        {
            float d = PolygonDistance(p, poly);
            c = Over(c, pal.outline, Cover(d - set.outlineWidth * 0.8f, px));
            float along = Mathf.InverseLerp(OrnamentBaseY * entry.size, OrnamentTipY * entry.size, p.y);
            Color horn = Color.Lerp(pal.ornamentBase, pal.ornamentTip, along);
            horn = Shade(horn, 1f - 0.22f * Mathf.Clamp01(1f + d / 0.02f)); // 縁に近いほど暗く（丸み）
            c = Over(c, horn, Cover(d, px));
        }

        // 光輪（頂点の後ろ）
        if (HasHalo(entry.mark))
        {
            float d = HaloDistance(p, shape, entry.size);
            Color shine = pal.crest;
            shine.a = 0.7f;
            if (d > 0f) c = Over(c, shine, Mathf.Exp(-d / 0.02f));
            c = Over(c, pal.outline, Cover(d - 0.01f, px) * 0.9f);
            c = Over(c, pal.crest, Cover(d, px));
            c = Over(c, Color.white, Cover(d + 0.012f, px) * 0.8f);
        }

        // 外の濃い線 → 側面 → 縁の帯 → 細い線 → 地
        c = Over(c, pal.outline, Cover(silhouette, px));
        c = Over(c, pal.side, Cover(sideBody + set.outlineWidth, px));

        float rimEdge = body + set.outlineWidth;
        if (rimEdge > 0.5f * px) return c; // 表の外（側面だけ）

        // 縁の帯は、上を向いた辺ほど明るく・下を向いた辺ほど暗くする（光は左上から）
        float light = Vector2.Dot(shape.NearestNormal(p), new Vector2(-0.6f, 0.8f));
        Color rim = Shade(pal.rim, 1f + 0.22f * light);
        c = Over(c, rim, Cover(rimEdge, px));
        float lineEdge = rimEdge + set.rimWidth;
        c = Over(c, pal.line, Cover(lineEdge, px));
        float faceEdge = lineEdge + set.lineWidth;
        float faceMask = Cover(faceEdge, px);
        if (faceMask <= 0f) return c;

        // 地：上ほど明るい・縦の木目・縁の近くに薄い影
        float t = Mathf.InverseLerp(shape.Bottom, shape.Top, p.y);
        Color face = Color.Lerp(pal.faceDark, pal.faceLight, t);
        float wobble = Mathf.PerlinNoise(p.x * 3f + seed, p.y * 1.3f + seed) * 7f;
        float stripe = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(p.x * 46f + wobble), 6f);
        float blotch = Mathf.PerlinNoise(p.x * 5f + seed * 2f, p.y * 2.2f) - 0.5f;
        face = Color.Lerp(face, pal.grain, Mathf.Clamp01(stripe * 0.22f + blotch * 0.12f));
        face = Shade(face, 1f - 0.12f * Mathf.Clamp01(1f + faceEdge / 0.03f));
        c = Over(c, face, faceMask);

        // 石積みの目地（防壁。段ごとに半分ずらす）
        if (entry.mark == PieceArtMark.Bricks)
        {
            const float BrickW = 0.36f, BrickH = 0.2f;
            float row = Mathf.Floor(p.y / BrickH);
            float bx = p.x / BrickW + (((int)row & 1) == 0 ? 0f : 0.5f);
            float fx = bx - Mathf.Floor(bx), fy = p.y / BrickH - row;
            float joint = Mathf.Min(Mathf.Min(fx, 1f - fx) * BrickW, Mathf.Min(fy, 1f - fy) * BrickH);
            c = Over(c, pal.line, Cover(joint - 0.009f, px) * faceMask * 0.75f);
        }

        // 縁の内側のもう 1 本の線と、頂点の下の紋（ボス）
        if (entry.innerLine) c = Over(c, pal.rim, Cover(Mathf.Abs(faceEdge + 0.03f) - 0.006f, px) * faceMask * 0.9f);
        float crest = CrestDistance(p, entry, shape);
        if (crest < 1f) c = Over(c, pal.crest, Cover(crest, px) * faceMask);

        // 飾り（文字の下。地からはみ出さない）
        if (entry.mark == PieceArtMark.Scope)
        {
            float r = shape.Width * 0.31f, lw = 0.016f;
            Vector2 q = p - textCenter;
            float ring = Mathf.Abs(q.magnitude - r) - lw * 0.5f;
            float lineH = Mathf.Max(Mathf.Abs(q.y) - lw * 0.5f, Mathf.Abs(q.x) - r * 1.3f);
            float lineV = Mathf.Max(Mathf.Abs(q.x) - lw * 0.5f, Mathf.Abs(q.y) - r * 1.3f);
            float d = Mathf.Min(ring, Mathf.Min(lineH, lineV));
            c = Over(c, set.scope, Cover(d, px) * faceMask);
        }

        // 文字
        if (glyphs.Count == 0) return c;
        float ink = TextDistance(p, glyphs) - set.textWeight; // 外側が正
        if (pal.textGlow.a > 0f && ink > 0f) c = Over(c, pal.textGlow, Mathf.Exp(-ink / 0.018f) * faceMask);
        if (set.textEmboss > 0f && pal.emboss)
        {
            float raised = TextDistance(p + new Vector2(-0.005f, 0.006f), glyphs) - set.textWeight; // 文字を右下にずらした形（明るい縁になる）
            Color hi = Color.Lerp(pal.faceLight, Color.white, 0.55f);
            hi.a = set.textEmboss;
            c = Over(c, hi, Cover(raised, px) * faceMask);
        }
        Color inkColor = Color.Lerp(pal.inkBottom, pal.inkTop, Mathf.InverseLerp(textCenter.y - 0.3f, textCenter.y + 0.3f, p.y));
        c = Over(c, inkColor, Cover(ink, px) * faceMask);
        return c;
    }

    const float HoloGlowWidth = 0.17f; // ホログラムの外の光が届く幅（絵の端で切れて見えないように、ここでちょうど消える）

    // ホログラムの駒（月面要塞の守護プログラム）：木目と厚みの代わりに、少し透ける光の板・走査線・光る縁
    static Color ShadeHologram(Vector2 p, float px, PieceArtSet set, PieceArtEntry entry, Shape shape, Palette pal, List<Glyph> glyphs, Vector2 textCenter, Vector2[][] ornaments)
    {
        Color c = new Color(0f, 0f, 0f, 0f);
        float body = shape.Distance(p), ornament = float.MaxValue;
        foreach (Vector2[] poly in ornaments) ornament = Mathf.Min(ornament, PolygonDistance(p, poly));
        float pitch = 0.05f / Mathf.Max(1f, entry.detail);                                   // 走査線の間隔（盤上で広げる駒は細かく）
        float scan = 0.5f + 0.5f * Mathf.Sin(p.y / pitch * Mathf.PI * 2f);
        float outside = Mathf.Min(body, ornament);
        if (outside > 0f) c = Over(c, pal.glow, Mathf.Exp(-outside / 0.04f) * Mathf.Clamp01(1f - outside / HoloGlowWidth));

        // 角・翼など：縁だけ明るい、透けた板
        if (ornament < 0.03f)
        {
            Color wing = Color.Lerp(pal.ornamentBase, pal.ornamentTip, Mathf.InverseLerp(OrnamentBaseY * entry.size, OrnamentTipY * entry.size, p.y));
            wing.a = 0.55f + 0.3f * scan;
            c = Over(c, wing, Cover(ornament, px));
            c = Over(c, pal.rim, Cover(Mathf.Abs(ornament + 0.012f) - 0.012f, px));
        }
        if (body > px) return c;

        // 光の板：上ほど明るい・走査線・回路のような格子・縁から差す光・斜めの照り返し
        float mask = Cover(body, px), t = Mathf.InverseLerp(shape.Bottom, shape.Top, p.y);
        Color face = Color.Lerp(pal.faceDark, pal.faceLight, t * 0.75f);
        face = Color.Lerp(face, pal.grain, 0.35f * (1f - scan));
        face.a = 0.8f + 0.12f * scan;
        c = Over(c, pal.outline, mask * 0.55f);
        c = Over(c, face, mask);
        const float Cell = 0.17f;
        float gx = Mathf.Abs(Mathf.Repeat(p.x + Cell * 0.5f, Cell) - Cell * 0.5f), gy = Mathf.Abs(Mathf.Repeat(p.y, Cell) - Cell * 0.5f);
        c = Over(c, pal.rim, Cover(Mathf.Min(gx, gy) - 0.0025f, px) * mask * 0.16f);
        c = Over(c, pal.rim, Mathf.Exp(Mathf.Min(0f, body) / 0.06f) * mask * 0.5f);
        float shine = Mathf.Abs(p.x + p.y * 0.55f + 0.18f * entry.size) - 0.07f * entry.size;
        c = Over(c, Color.white, Mathf.Clamp01(-shine / (0.05f * entry.size)) * mask * 0.13f);

        // 光る縁（2 本。外側は太く、芯は白い）
        c = Over(c, pal.rim, Cover(Mathf.Abs(body + 0.022f) - 0.018f, px));
        c = Over(c, Color.white, Cover(Mathf.Abs(body + 0.022f) - 0.006f, px) * 0.85f);
        c = Over(c, pal.rim, Cover(Mathf.Abs(body + 0.068f) - 0.004f, px) * 0.75f);
        float crest = CrestDistance(p, entry, shape);
        if (crest < 1f) c = Over(c, pal.crest, Cover(crest, px) * mask);
        if (entry.mark == PieceArtMark.Scope)
        {
            float r = shape.Width * 0.33f;
            Vector2 q = p - textCenter;
            float ring = Mathf.Abs(q.magnitude - r) - 0.009f;
            float cross = Mathf.Max(Mathf.Min(Mathf.Abs(q.x), Mathf.Abs(q.y)) - 0.009f, Mathf.Abs(q.magnitude - r) - 0.09f);
            c = Over(c, pal.crest, Cover(Mathf.Min(ring, cross), px) * mask * 0.8f);
        }

        // 文字：暗い縁取りと光で浮かせる
        if (glyphs.Count == 0) return c;
        float ink = TextDistance(p, glyphs) - set.textWeight;
        if (ink > 0f)
        {
            c = Over(c, pal.rim, Mathf.Exp(-ink / 0.05f) * mask * 0.35f);
            c = Over(c, pal.outline, Mathf.Exp(-ink / 0.02f) * mask * 0.95f);
        }
        Color inkColor = Color.Lerp(pal.inkBottom, pal.inkTop, Mathf.InverseLerp(textCenter.y - 0.3f, textCenter.y + 0.3f, p.y));
        return Over(c, inkColor, Cover(ink, px) * mask);
    }

    // ---- 文字の置き方 ----

    // 1 文字は駒の真ん中より少し下に大きく。2 文字は縦に並べる。大きさは駒の幅に比べて決める（小さい駒ほど文字も小さい）
    static List<Glyph> Layout(PieceArtSet set, PieceArtEntry entry, TMP_FontAsset font, Shape shape, bool useLongText)
    {
        List<Glyph> list = new List<Glyph>();
        string text = entry.Text(useLongText);
        if (string.IsNullOrEmpty(text) || font == null) return list;

        bool single = text.Length <= 1;
        float em = shape.Width * (single ? set.shortTextSize : set.longTextSize) * entry.textScale;
        float step = em * (entry.innerLine ? 0.9f : 0.97f); // ボスの駒は頂点の下に紋が入るので、字の間を詰める
        float top = shape.TextY + step * (text.Length - 1) * 0.5f + (single ? 0f : shape.Height * (entry.innerLine ? 0.01f : 0.03f));
        for (int i = 0; i < text.Length; i++)
        {
            if (!font.characterLookupTable.TryGetValue(text[i], out TMP_Character ch) || ch.glyph == null)
            {
                Debug.LogWarning($"駒の絵：書体に「{text[i]}」がありません（{entry.fileName}）");
                continue;
            }
            list.Add(new Glyph(font, ch.glyph, new Vector2(0f, top - step * i), em / font.faceInfo.pointSize));
        }
        return list;
    }

    static float TextDistance(Vector2 p, List<Glyph> glyphs)
    {
        float d = float.MinValue;
        foreach (Glyph g in glyphs) d = Mathf.Max(d, g.Inside(p));
        return -d; // 外側が正にそろえる
    }

    // 1 文字ぶん（文字の外枠の中心を center に置く。scale は書体の 1 ピクセルあたりの単位）
    sealed class Glyph
    {
        public readonly Vector2 center;
        readonly float scale, pad;
        readonly RectInt rect;
        readonly byte[] atlas;
        readonly int atlasW, atlasH;

        public Glyph(TMP_FontAsset font, UnityEngine.TextCore.Glyph glyph, Vector2 center, float scale)
        {
            this.center = center;
            this.scale = scale;
            pad = font.atlasPadding;
            var r = glyph.glyphRect;
            rect = new RectInt(r.x, r.y, r.width, r.height);
            Texture2D tex = font.atlasTextures[glyph.atlasIndex];
            atlasW = tex.width;
            atlasH = tex.height;
            atlas = AtlasCache.Get(tex);
        }

        // 文字の内側までの距離（単位。内側が正）
        public float Inside(Vector2 p)
        {
            float gx = (p.x - center.x) / scale + rect.width * 0.5f;
            float gy = (p.y - center.y) / scale + rect.height * 0.5f;
            if (gx < -pad || gy < -pad || gx > rect.width + pad || gy > rect.height + pad) return -pad * scale;
            float v = Sample(rect.x + gx - 0.5f, rect.y + gy - 0.5f) / 255f;
            return (v - 0.5f) * 2f * pad * scale;
        }

        float Sample(float ax, float ay)
        {
            int x0 = Mathf.FloorToInt(ax), y0 = Mathf.FloorToInt(ay);
            float fx = ax - x0, fy = ay - y0;
            float a = At(x0, y0), b = At(x0 + 1, y0), c = At(x0, y0 + 1), d = At(x0 + 1, y0 + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        float At(int x, int y)
        {
            x = Mathf.Clamp(x, 0, atlasW - 1);
            y = Mathf.Clamp(y, 0, atlasH - 1);
            return atlas[y * atlasW + x];
        }
    }

    // 書体の画像（Alpha8）の中身を 1 回だけ読む
    static class AtlasCache
    {
        static Texture2D last;
        static byte[] data;

        public static byte[] Get(Texture2D tex)
        {
            if (tex == last && data != null) return data;
            Color32[] px = tex.GetPixels32();
            data = new byte[px.Length];
            for (int i = 0; i < px.Length; i++) data[i] = px[i].a;
            last = tex;
            return data;
        }

        public static void Clear()
        {
            last = null;
            data = null;
        }
    }

    public static void ReleaseCache() => AtlasCache.Clear();

    // ---- 駒の形 ----

    // 将棋の駒の五角形（底・肩・頂点）。大きさ size で縮め、側面の厚みを含めた全体が絵の中央に来るように置く
    sealed class Shape
    {
        readonly Vector2[] a;   // 辺の始点
        readonly Vector2[] n;   // 辺の外向きの法線
        public readonly float Bottom, Top, Width, Height, TextY;

        public Shape(PieceArtSet set, float size)
        {
            Width = set.baseSize.x * size;
            Height = set.baseSize.y * size;
            float bw = Width * 0.5f, sw = bw * set.shoulderWidth;
            Bottom = -(Height - set.thickness) * 0.5f;
            Top = Bottom + Height;
            float sy = Bottom + Height * set.shoulderHeight;
            TextY = Bottom + Height * 0.43f;

            // 反時計回り：左下 → 右下 → 右肩 → 頂点 → 左肩
            Vector2[] v = { new Vector2(-bw, Bottom), new Vector2(bw, Bottom), new Vector2(sw, sy), new Vector2(0f, Top), new Vector2(-sw, sy) };
            a = v;
            n = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                Vector2 d = (v[(i + 1) % v.Length] - v[i]).normalized;
                n[i] = new Vector2(d.y, -d.x);
            }
        }

        // 辺までの距離（外側が正。凸形なので、内側では正確な距離）
        public float Distance(Vector2 p)
        {
            float d = float.MinValue;
            for (int i = 0; i < a.Length; i++) d = Mathf.Max(d, Vector2.Dot(n[i], p - a[i]));
            return d;
        }

        public Vector2 NearestNormal(Vector2 p)
        {
            float best = float.MinValue;
            Vector2 normal = Vector2.up;
            for (int i = 0; i < a.Length; i++)
            {
                float d = Vector2.Dot(n[i], p - a[i]);
                if (d > best) { best = d; normal = n[i]; }
            }
            return normal;
        }

        public Vector2 Apex => new Vector2(0f, Top);
    }

    // 導火線：頂点から右上へ曲がって、火花の位置（火薬のプレハブの fuseOffset = (0.17, 0.7)）で終わる
    static readonly Vector2 FuseTip = new Vector2(0.17f, 0.7f);

    static Vector2[] FusePoints(Shape shape)
    {
        Vector2 p0 = shape.Apex - new Vector2(0f, 0.04f);
        Vector2 p1 = shape.Apex + new Vector2(-0.01f, 0.12f);
        Vector2 p2 = FuseTip;
        Vector2[] pts = new Vector2[17];
        for (int i = 0; i < pts.Length; i++)
        {
            float t = i / (pts.Length - 1f);
            pts[i] = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * p1 + t * t * p2;
        }
        return pts;
    }

    static float PolylineDistance(Vector2 p, Vector2[] pts)
    {
        float best = float.MaxValue;
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            Vector2 ab = pts[i + 1] - pts[i];
            float t = Mathf.Clamp01(Vector2.Dot(p - pts[i], ab) / ab.sqrMagnitude);
            best = Mathf.Min(best, (p - (pts[i] + ab * t)).magnitude);
        }
        return best;
    }

    // ---- 角・鍬形・紋 ----

    // 飾りの根元と先の高さ（大きさ 1 の駒で。色の移り変わりに使う）
    const float OrnamentBaseY = 0.42f, OrnamentTipY = 0.76f;

    // 駒の後ろに描く飾りの形（左右 1 本ずつ）。先は駒の頂点の高さ（約 0.73）の近くまで：盤上のマスから大きくはみ出さないように
    static Vector2[][] Ornaments(PieceArtMark mark, float size)
    {
        switch (mark)
        {
            case PieceArtMark.Horns: return Pair(new Vector2(0.36f, 0.46f), new Vector2(0.56f, 0.52f), new Vector2(0.55f, 0.76f), 0.085f, size);
            case PieceArtMark.Kuwagata: return Pair(new Vector2(0.12f, 0.60f), new Vector2(0.40f, 0.60f), new Vector2(0.44f, 0.81f), 0.05f, size);
            case PieceArtMark.DemonHorns: return Pair(new Vector2(0.38f, 0.40f), new Vector2(0.80f, 0.44f), new Vector2(0.52f, 0.80f), 0.10f, size);
            case PieceArtMark.DragonWings: return Wings(size);
            case PieceArtMark.AngelWings: return Feathers(size);
            default: return new Vector2[0][];
        }
    }

    // 竜の翼：肩から上へ伸びる骨と、下へ向かって波打つ膜（左右 1 枚ずつ）
    static Vector2[][] Wings(float size)
    {
        Vector2[] right =
        {
            new Vector2(0.30f, 0.44f), new Vector2(0.48f, 0.66f), new Vector2(0.60f, 0.78f), new Vector2(0.70f, 0.60f), new Vector2(0.80f, 0.34f),
            new Vector2(0.70f, 0.38f), new Vector2(0.72f, 0.12f), new Vector2(0.60f, 0.22f), new Vector2(0.58f, -0.04f), new Vector2(0.44f, 0.10f),
        };
        Vector2[] left = new Vector2[right.Length];
        for (int i = 0; i < right.Length; i++)
        {
            right[i] *= size;
            left[i] = new Vector2(-right[i].x, right[i].y);
        }
        return new[] { right, left };
    }

    // 天使の翼：肩から扇のように広がる羽根。長い羽根（風切羽）を下から順に重ね、その上に短い羽根を重ねる（左右 9 枚ずつ）
    static Vector2[][] Feathers(float size)
    {
        List<Vector2[]> list = new List<Vector2[]>();
        Vector2 root = new Vector2(0.34f, 0.34f);
        Vector2[] tips =
        {
            new Vector2(0.55f, -0.12f), new Vector2(0.69f, 0.00f), new Vector2(0.80f, 0.16f), new Vector2(0.86f, 0.35f), new Vector2(0.86f, 0.56f), new Vector2(0.78f, 0.77f), // 長い羽根
            new Vector2(0.62f, 0.22f), new Vector2(0.68f, 0.40f), new Vector2(0.64f, 0.58f), // 短い羽根
        };
        for (int i = 0; i < tips.Length; i++)
        {
            Vector2 bend = Vector2.Lerp(root, tips[i], 0.55f) + new Vector2(0.02f, 0.09f); // 上へふくらむ
            Vector2[] right = Feather(root, bend, tips[i], i < 6 ? 0.075f : 0.07f, size);
            Vector2[] left = new Vector2[right.Length];
            for (int k = 0; k < right.Length; k++) left[k] = new Vector2(-right[k].x, right[k].y);
            list.Add(right);
            list.Add(left);
        }
        return list.ToArray();
    }

    // 羽根 1 枚：a → b（曲げる点）→ c の曲線に沿って、先の近くでいちばん太く、先が丸い形
    static Vector2[] Feather(Vector2 a, Vector2 b, Vector2 c, float width, float size)
    {
        const int N = 12;
        Vector2[] res = new Vector2[N * 2 + 1];
        for (int i = 0; i < N; i++)
        {
            float t = i / (float)N;
            Vector2 at = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * b + t * t * c;
            Vector2 dir = ((1 - t) * (b - a) + t * (c - b)).normalized;
            Vector2 n = new Vector2(-dir.y, dir.x) * width * Mathf.Sin(Mathf.PI * Mathf.Pow(Mathf.Lerp(0.12f, 1f, t), 1.5f)); // 太さ
            res[i] = (at + n) * size;
            res[N * 2 - i] = (at - n) * size;
        }
        res[N] = c * size;
        return res;
    }

    // ---- 光輪（天使） ----

    static readonly Vector2 HaloSize = new Vector2(0.23f, 0.062f); // 大きさ 1 の駒での、横と縦の半径

    static bool HasHalo(PieceArtMark mark) => mark == PieceArtMark.AngelWings || mark == PieceArtMark.Halo;

    static Vector2 HaloCenter(Shape shape, float size) => shape.Apex + new Vector2(0f, 0.015f * size);

    // 光輪（横長の輪）の太さの縁までの距離（内側が負）
    static float HaloDistance(Vector2 p, Shape shape, float size)
    {
        Vector2 q = p - HaloCenter(shape, size), r = HaloSize * size;
        float k = new Vector2(q.x / r.x, q.y / r.y).magnitude;
        if (k < 0.001f) return r.y;
        float slope = new Vector2(q.x / (r.x * r.x), q.y / (r.y * r.y)).magnitude / k;
        return Mathf.Abs((k - 1f) / slope) - 0.02f * size;
    }

    // a → b（曲げる点）→ c の曲線に沿って、先へ細くなる形を左右に作る。width は根元の太さの半分
    static Vector2[][] Pair(Vector2 a, Vector2 b, Vector2 c, float width, float size)
    {
        const int N = 28;
        Vector2[] right = new Vector2[N * 2 + 1], left = new Vector2[N * 2 + 1];
        for (int i = 0; i < N; i++)
        {
            float t = i / (float)N;
            Vector2 at = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * b + t * t * c;
            Vector2 dir = ((1 - t) * (b - a) + t * (c - b)).normalized;
            Vector2 n = new Vector2(-dir.y, dir.x) * width * Mathf.Pow(1f - t, 0.75f);
            right[i] = (at + n) * size;
            right[N * 2 - i] = (at - n) * size;
        }
        right[N] = c * size;
        for (int i = 0; i < right.Length; i++) left[i] = new Vector2(-right[i].x, right[i].y);
        return new[] { right, left };
    }

    // 頂点の下の紋までの距離（紋のない駒は大きな値）。ボスの駒だけに入れる
    static float CrestDistance(Vector2 p, PieceArtEntry entry, Shape shape)
    {
        if (!entry.innerLine) return float.MaxValue;
        Vector2 q = (p - (shape.Apex - new Vector2(0f, 0.205f * entry.size))) / entry.size;
        switch (entry.mark)
        {
            case PieceArtMark.Kuwagata: // 三日月（上が開く）
                return Mathf.Max(q.magnitude - 0.075f, 0.062f - (q - new Vector2(0f, 0.035f)).magnitude) * entry.size;
            case PieceArtMark.DemonHorns:
            case PieceArtMark.DragonWings:
            case PieceArtMark.AngelWings: // 縦長のひし形の宝石
                return (Mathf.Abs(q.x) * 1.5f + Mathf.Abs(q.y) - 0.085f) * 0.55f * entry.size;
            default: // 丸い玉
                return (q.magnitude - 0.05f) * entry.size;
        }
    }

    // 多角形までの距離（内側が負）
    static float PolygonDistance(Vector2 p, Vector2[] pts)
    {
        float d = float.MaxValue;
        bool inside = false;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
        {
            Vector2 ab = pts[i] - pts[j];
            float t = Mathf.Clamp01(Vector2.Dot(p - pts[j], ab) / Mathf.Max(1e-9f, ab.sqrMagnitude));
            d = Mathf.Min(d, (p - (pts[j] + ab * t)).magnitude);
            if ((pts[i].y > p.y) != (pts[j].y > p.y) &&
                p.x < (pts[j].x - pts[i].x) * (p.y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x) inside = !inside;
        }
        return inside ? -d : d;
    }

    // ---- 色 ----

    struct Palette
    {
        public Color outline, side, rim, line, faceLight, faceDark, grain, inkTop, inkBottom, glow, textGlow, ornamentTip, ornamentBase, crest;
        public bool emboss; // 文字の右下の明るい縁（火薬は光らせるので入れない）

        public Palette(PieceArtSet s, PieceArtEntry e)
        {
            ornamentTip = ornamentBase = crest = s.rim;
            if (e.theme == PieceArtTheme.Custom)
            {
                PieceArtColors k = e.colors;
                outline = k.outline; side = k.side; rim = k.rim; line = k.line;
                faceLight = k.faceLight; faceDark = k.faceDark; grain = k.grain;
                inkTop = k.inkTop; inkBottom = k.inkBottom;
                glow = k.glow;
                textGlow = new Color(k.outline.r, k.outline.g, k.outline.b, 0.7f); // 濃い地の上の文字を縁取って読みやすく
                ornamentTip = k.ornamentTip; ornamentBase = k.ornamentBase; crest = k.crest;
                emboss = false;
            }
            else if (e.theme == PieceArtTheme.Ember)
            {
                outline = s.emberOutline; side = s.emberSide; rim = s.emberRim; line = s.emberLine;
                faceLight = s.emberFaceLight; faceDark = s.emberFaceDark; grain = s.emberGrain;
                inkTop = s.emberInkTop; inkBottom = s.emberInkBottom;
                glow = s.emberGlow;
                textGlow = new Color(s.emberGlow.r, s.emberGlow.g, s.emberGlow.b, 0.5f);
                emboss = false;
            }
            else
            {
                outline = s.outline; side = s.side; rim = s.rim; line = s.line;
                faceLight = s.faceLight; faceDark = s.faceDark; grain = s.grain;
                inkTop = inkBottom = e.promoted ? s.promotedInk : s.ink;
                glow = textGlow = new Color(0f, 0f, 0f, 0f);
                emboss = true;
            }
        }
    }

    // 縁の滑らかさ：距離（外側が正）から 1 ピクセルぶんの幅で 1 → 0
    static float Cover(float distance, float px) => Mathf.Clamp01(0.5f - distance / px);

    static Color Shade(Color c, float k) => new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), c.a);

    // src を coverage の濃さで dst の上に重ねる（ふつうのアルファ）
    static Color Over(Color dst, Color src, float coverage)
    {
        float a = src.a * Mathf.Clamp01(coverage);
        if (a <= 0f) return dst;
        float outA = a + dst.a * (1f - a);
        float r = (src.r * a + dst.r * dst.a * (1f - a)) / outA;
        float g = (src.g * a + dst.g * dst.a * (1f - a)) / outA;
        float b = (src.b * a + dst.b * dst.a * (1f - a)) / outA;
        return new Color(r, g, b, outA);
    }
}

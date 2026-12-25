using System.Collections.Generic;
using UnityEngine;

// 討伐任務のボス・手下の絵と、盤上の印（武器・照準・守りの輪・矢印）。
//  ・ボスと手下は将棋の駒の絵（Assets/Resources/RaidPiece。エディタの Tools > 駒の絵 > 書き出す（討伐任務の敵）で書き出す。
//    文字・色・飾りの定義は Assets/Editor/PieceArt/RaidPieceArtSet.asset）。頂点が上の向きで描いてあり、盤上ではプレイヤー側へ向けて置く
//  ・武器・照準などは実行時に図形で作る（MagicSprites の続き）
public static partial class MagicSprites
{
    private static Sprite club, bossArrow, greatsword, reticle, guardRing, slashArc, groundCrack;
    private static readonly Sprite[] dragonTails = new Sprite[KishiLevels.Count]; // 難易度ごと
    private static readonly Dictionary<string, Sprite> raidPieces = new Dictionary<string, Sprite>();

    // 絵を引くときのボスの Id（難易度違いの定義は、元のボスにそろえる）
    static string ArtId(string bossId)
    {
        BossDef def = BossDefs.ById(bossId);
        return def != null ? def.GroupId : bossId;
    }

    // ボスの駒の絵（ボスの Id ごと。難易度違いの定義は Id も絵も別。知らない Id・盤上の絵のない棋士は赤鬼王。月面要塞の動力源だけは駒でなくカプセル）
    public static Sprite BossSprite(string bossId)
    {
        BossDef def = BossDefs.ById(bossId);
        if (def == BossDefs.MoonCore) return MoonCore;
        return RaidPiece(def != null && !def.IsShogiBoss ? "Boss_" + (string.IsNullOrEmpty(def.HashId) ? bossId : def.HashId) : "Boss_akaoni");
    }

    // ボスの駒（錬成駒。PieceRules.IsBossPiece）の絵：討伐任務の NORMAL のボスと同じ絵（大魔王の絵のファイル名は yousai）。ほかの種類は null
    public static Sprite BossPieceSprite(PieceType type)
    {
        switch (type)
        {
            case PieceType.BossAkaoni: return RaidPiece("Boss_akaoni");
            case PieceType.BossDaishogun: return RaidPiece("Boss_daishogun");
            case PieceType.BossMaou: return RaidPiece("Boss_yousai");
            case PieceType.BossHiryu: return RaidPiece("Boss_hiryu");
            default: return PieceRules.IsMoonPiece(type) ? MoonPieceSprite(type) : null; // 月面要塞の巨人型・幻影のボス駒
        }
    }

    // 手下（小赤鬼・軍歩兵・軍銃兵・防壁・番兵）の駒の絵。ボスの難易度（BossDef.Level）ごとに色が違う。
    // ファイルの名前は PieceType の名前 ＋ 難易度（NORMAL は付けない）
    static readonly string[] MinionArtSuffix = { "", "Hard", "ExHard" };
    public static Sprite MinionSprite(PieceType type, int level)
    {
        return PieceRules.IsMoonPiece(type) ? MoonPieceSprite(type) : RaidPiece(type + MinionArtSuffix[KishiLevels.Clamp(level)]); // 守護プログラムの色は 1 種類だけ
    }

    static Sprite RaidPiece(string file)
    {
        if (raidPieces.TryGetValue(file, out Sprite sprite) && sprite != null) return sprite;
        sprite = Resources.Load<Sprite>("RaidPiece/" + file);
        if (sprite == null) Debug.LogError($"討伐任務の駒の絵がありません：Resources/RaidPiece/{file}");
        raidPieces[file] = sprite;
        return sprite;
    }

    // ボスの向きの印（赤鬼王は金棒・大将軍と要塞の大魔王は大剣・飛竜はしっぽ）
    public static Sprite BossWeapon(string bossId)
    {
        string id = ArtId(bossId);
        return id == "hiryu" ? DragonTail(BossDefs.ById(bossId).Level) : id == "daishogun" || id == "yousai" ? Greatsword : Club;
    }

    // 飛竜のしっぽ（+X 向き。基準点は付け根。長さ 1unit × 太さ 0.5unit。先へ細くなり、背にとげが並び、先は矢じり形。薙ぎ払いの演出に使う）
    // 色は難易度ごと（体と同じ赤・青・黒。黒はとげが黄緑）
    static readonly int[][] TailColors = // ふち・暗い側・明るい側・とげ
    {
        new int[] { 0x2b0505, 0x8c1515, 0xff6e56, 0xffe082 },
        new int[] { 0x01263f, 0x01579b, 0x4fc3f7, 0xffe082 },
        new int[] { 0x050805, 0x121512, 0x4a524a, 0xaeff00 },
    };
    public static Sprite DragonTail(int level) => dragonTails[level] != null ? dragonTails[level] : (dragonTails[level] = Make(256, 0.5f, (ux, uy) =>
    {
        int[] tint = TailColors[level];
        float t = (ux + 1f) * 0.5f; // 0 = 付け根・1 = 先
        float v = uy * 0.5f;
        Color c = new Color(0f, 0f, 0f, 0f);
        if (t < 0f || t > 1f) return c;
        float bend = 0.03f * Mathf.Sin(t * Mathf.PI * 2f);
        v -= bend;
        float half = t < 0.84f ? Mathf.Lerp(0.105f, 0.035f, t / 0.84f) : Mathf.Lerp(0.12f, 0f, (t - 0.84f) / 0.16f); // 胴 → 矢じり形の先
        // 背のとげ（上の縁）
        float saw = Mathf.Repeat(t * 9f, 1f);
        float spike = t < 0.8f ? half + 0.07f * (1f - saw) * (1f - 0.5f * t) : 0f;
        if (v > 0f) c = Over(c, Hex(tint[3]), Mathf.Clamp01((spike - v) * 70f));
        c = Over(c, Hex(tint[0]), Mathf.Clamp01((half + 0.02f - Mathf.Abs(v)) * 70f));
        Color scale = Color.Lerp(Hex(tint[1]), Hex(tint[2]), Mathf.Clamp01(v / Mathf.Max(0.01f, half) * 0.5f + 0.5f));
        if (saw < 0.12f) scale = Color.Lerp(scale, Hex(tint[0]), 0.45f); // うろこの節
        return Over(c, scale, Mathf.Clamp01((half - Mathf.Abs(v)) * 70f));
    }, FilterMode.Bilinear, new Vector2(0f, 0.5f)));

    // 大剣（+X 向き。基準点は柄の端。長さ 1unit × 太さ 0.5unit。大将軍の向きの印・大剣斬りの演出に使う）
    public static Sprite Greatsword => greatsword != null ? greatsword : (greatsword = Make(256, 0.5f, (ux, uy) =>
    {
        float t = (ux + 1f) * 0.5f; // 0 = 柄の端・1 = 切っ先
        float v = uy * 0.5f;
        Color c = new Color(0f, 0f, 0f, 0f);
        if (t < 0f || t > 1f) return c;
        // 柄
        if (t < 0.2f) c = Over(c, Hex(0x4e342e), Mathf.Clamp01((0.045f - Mathf.Abs(v)) * 60f));
        // 鍔
        c = Over(c, Hex(0xffc400), Mathf.Clamp01((0.03f - Mathf.Abs(t - 0.22f)) * 80f) * Mathf.Clamp01((0.16f - Mathf.Abs(v)) * 60f));
        // 刃（切っ先へ細くなる）
        if (t > 0.24f)
        {
            float half = Mathf.Lerp(0.10f, 0.0f, Mathf.Clamp01((t - 0.82f) / 0.18f));
            float a = Mathf.Clamp01((half - Mathf.Abs(v)) * 60f);
            c = Over(c, Hex(0x263238), Mathf.Clamp01((half + 0.02f - Mathf.Abs(v)) * 60f));
            c = Over(c, Color.Lerp(Hex(0xcfd8dc), Hex(0xeceff1), Mathf.Clamp01(v / Mathf.Max(0.01f, half) * 0.5f + 0.5f)), a);
            c = Over(c, Hex(0x90a4ae), a * Mathf.Clamp01((0.012f - Mathf.Abs(v)) * 90f));
        }
        return c;
    }, FilterMode.Bilinear, new Vector2(0f, 0.5f)));

    // 武器の軌跡（半径 1unit の三日月。+X が刃先で、後ろ（時計回りの側）へ 150° 尾を引いて細く薄くなる。白。色は SpriteRenderer で付ける）
    public static Sprite SlashArc => slashArc != null ? slashArc : (slashArc = Make(256, 1f, (ux, uy) =>
    {
        float r = Mathf.Sqrt(ux * ux + uy * uy);
        float back = Mathf.Repeat(-Mathf.Atan2(uy, ux) * Mathf.Rad2Deg, 360f); // 刃先から後ろへの角度
        if (r > 1f || back > 150f) return new Color(1f, 1f, 1f, 0f);
        float k = 1f - back / 150f;                       // 1（刃先）〜 0（尾の先）
        float inner = Mathf.Lerp(0.95f, 0.42f, k);        // 尾へ行くほど外側に細くなる
        float a = Mathf.Clamp01((1f - r) * 40f) * Mathf.Clamp01((r - inner) / Mathf.Max(0.02f, 0.98f - inner) * 1.4f);
        return new Color(1f, 1f, 1f, a * k * Mathf.Clamp01(back * 0.5f));
    }, FilterMode.Bilinear));

    // 地割れ（半径 1unit。中心から四方へ枝分かれする割れ目。白。色は SpriteRenderer で付ける。形はいつも同じ：使うときに回す）
    public static Sprite GroundCrack
    {
        get
        {
            if (groundCrack != null) return groundCrack;
            System.Random rnd = new System.Random(7);
            float Range(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble();
            List<Vector2> from = new List<Vector2>(), to = new List<Vector2>();
            List<float> width = new List<float>();
            void Add(Vector2 a, Vector2 b, float w)
            {
                from.Add(a);
                to.Add(b);
                width.Add(w);
            }
            const int arms = 8;
            for (int i = 0; i < arms; i++)
            {
                float angle = (i + Range(-0.3f, 0.3f)) / arms * Mathf.PI * 2f;
                float length = Range(0.7f, 0.95f);
                Vector2 p = Vector2.zero;
                const int joints = 4;
                for (int j = 1; j <= joints; j++)
                {
                    Vector2 q = Polar(length * j / joints, angle + Range(-0.16f, 0.16f));
                    Add(p, q, Mathf.Lerp(0.03f, 0.008f, j / (float)joints));
                    if (j == 2) Add(q, q + Polar(Range(0.15f, 0.28f), angle + (rnd.Next(2) == 0 ? 0.8f : -0.8f)), 0.009f);
                    p = q;
                }
            }
            groundCrack = Make(192, 1f, (ux, uy) =>
            {
                Vector2 p = new Vector2(ux, uy);
                float a = 0f;
                for (int i = 0; i < from.Count; i++) a = Mathf.Max(a, Mathf.Clamp01((width[i] - SegmentDistance(p, from[i], to[i])) * 90f + 0.5f));
                return new Color(1f, 1f, 1f, a * 0.85f);
            }, FilterMode.Bilinear);
            return groundCrack;
        }
    }

    // 照準（1 マスぶん。白い輪と十字。色は SpriteRenderer で付ける：追っている間は黄・固まったら赤。弓・軍銃兵）
    public static Sprite Reticle => reticle != null ? reticle : (reticle = Make(96, 0.5f, (ux, uy) =>
    {
        float r = Mathf.Sqrt(ux * ux + uy * uy);
        float ring = Mathf.Clamp01((0.07f - Mathf.Abs(r - 0.72f)) * 28f);
        float inner = Mathf.Clamp01((0.045f - Mathf.Abs(r - 0.34f)) * 28f) * 0.8f;
        float cross = (Mathf.Abs(ux) < 0.06f || Mathf.Abs(uy) < 0.06f) && r > 0.46f && r < 0.98f ? 1f : 0f;
        float dot = Mathf.Clamp01((0.09f - r) * 28f);
        return new Color(1f, 1f, 1f, Mathf.Max(Mathf.Max(ring, inner), Mathf.Max(cross, dot)));
    }, FilterMode.Bilinear));

    // 気絶の星（ボスの頭の上を回る五角の星。白。色は SpriteRenderer で付ける）
    private static Sprite stunStar;
    public static Sprite StunStar => stunStar != null ? stunStar : (stunStar = Make(64, 0.5f, (ux, uy) =>
    {
        Vector2[] star = new Vector2[10];
        for (int i = 0; i < star.Length; i++)
        {
            float a = (90f + 36f * i) * Mathf.Deg2Rad;
            star[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? 0.92f : 0.42f);
        }
        return new Color(1f, 1f, 1f, Mathf.Clamp01(-PolygonDistance(new Vector2(ux, uy), star) * 24f));
    }, FilterMode.Bilinear));

    // 守りの輪（3×3 マスぶん。白い二重の輪。色は SpriteRenderer で付ける。大将軍の「守備」のバリア）
    public static Sprite GuardRing => guardRing != null ? guardRing : (guardRing = Make(192, 1.7f, (ux, uy) =>
    {
        float r = Mathf.Sqrt(ux * ux + uy * uy);
        float outer = Mathf.Clamp01((0.045f - Mathf.Abs(r - 0.92f)) * 40f);
        float fill = Mathf.Clamp01((0.92f - r) * 40f) * (0.10f + 0.22f * Mathf.Clamp01((r - 0.5f) * 2f));
        // 六角の模様
        float ang = Mathf.Atan2(uy, ux);
        float hex = Mathf.Clamp01((0.03f - Mathf.Abs(Mathf.Sin(ang * 6f)) * r * 0.25f) * 30f) * Mathf.Clamp01((0.92f - r) * 20f) * Mathf.Clamp01((r - 0.55f) * 6f) * 0.5f;
        return new Color(1f, 1f, 1f, Mathf.Max(outer, Mathf.Max(fill, hex)));
    }, FilterMode.Bilinear));

    // 金棒（+X 向き。基準点は持ち手の端。長さ 1unit × 太さ 0.5unit。向きの印・薙ぎ払いの演出に使う）
    public static Sprite Club => club != null ? club : (club = Make(256, 0.5f, (ux, uy) =>
    {
        // 持ち手（細い）から先（太い）へ。ux = -1（持ち手の端）〜 1（先）
        float t = (ux + 1f) * 0.5f;
        float half = Mathf.Lerp(0.07f, 0.24f, Mathf.Clamp01((t - 0.15f) / 0.85f));
        float d = Mathf.Abs(uy) * 0.5f - half; // uy は ±1 = ±0.5unit
        Color c = new Color(0f, 0f, 0f, 0f);
        if (t < 0f || t > 1f) return c;
        float a = Mathf.Clamp01(-d * 60f);
        Color body = t < 0.18f ? Hex(0x5d4037) : Hex(0x37474f);
        c = Over(c, body, a);
        // 縁
        c = Over(c, Hex(0x1b1b1b), Mathf.Clamp01(1f - Mathf.Abs(d) * 45f) * (a > 0f || d < 0.02f ? 1f : 0f));
        // いぼ（とげ）
        if (t > 0.3f)
        {
            float px = t * 12f, py = (uy * 0.5f / Mathf.Max(0.05f, half)) * 1.5f;
            float gx = px - Mathf.Floor(px) - 0.5f, gy = py - Mathf.Floor(py) - 0.5f;
            float dot = Mathf.Sqrt(gx * gx + gy * gy);
            c = Over(c, Hex(0xb0bec5), a * Mathf.Clamp01((0.22f - dot) * 12f));
        }
        return c;
    }, FilterMode.Bilinear, new Vector2(0f, 0.5f)));

    // 行き先の矢印（+X 向きの太い矢印。白。色は SpriteRenderer で付ける。小赤鬼・暴れ回りの次の 1 歩）
    public static Sprite BossArrow => bossArrow != null ? bossArrow : (bossArrow = Make(64, 0.5f, (ux, uy) =>
    {
        Vector2 p = new Vector2(ux, uy);
        Vector2[] head = { new Vector2(0.95f, 0f), new Vector2(0.2f, 0.7f), new Vector2(0.2f, -0.7f) };
        float d = PolygonDistance(p, head);
        bool shaft = ux >= -0.9f && ux <= 0.25f && Mathf.Abs(uy) <= 0.28f;
        float a = Mathf.Max(Mathf.Clamp01(-d * 24f), shaft ? 1f : 0f);
        return new Color(1f, 1f, 1f, a);
    }, FilterMode.Bilinear));
}

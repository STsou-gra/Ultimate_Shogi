using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// 駒の絵の定義（エディタ専用）。PieceArtBaker がこの定義から駒の絵を PNG に書き出す。
// 駒の地の形・色・書体は全部の駒で共通（このアセット 1 つ）。駒ごとに変えるのは文字・大きさ・飾りだけ（pieces）。
// ゲームの中では今までどおり「駒の状態 1 つに絵 1 枚」（プレハブの SpriteRenderer）なので、ゲームのコードは変えなくてよい。
// 書き出す絵は駒ごとに、駒の形（と光・導火線）がちょうど入る大きさで、駒の中心が絵の中心になる。
// 陣営オーラ・翼（GameTickEffects）は駒の絵の大きさ（sprite.bounds）に合わせて作るので、余白を付けないこと
[CreateAssetMenu(menuName = "Ultimate Shogi/駒の絵の定義", fileName = "PieceArtSet")]
public class PieceArtSet : ScriptableObject
{
    [Header("書き出し")]
    [Tooltip("書き出すフォルダー（Assets/Image/Piece が本番の駒の絵。同じ名前のファイルは中身だけ置き換え、プレハブの参照はそのまま）")]
    public string outputFolder = "Assets/Image/Piece";
    [Tooltip("1 単位のピクセル数。300 で王将が 357×437 ピクセルほど（いらすとやの絵の 3 倍の細かさ）")]
    public float pixelsPerUnit = 300f;

    [Header("文字")]
    [Tooltip("駒の文字の書体（TTF / OTF）。埋め込みが許されている書体にすること")]
    public Font font;
    [Tooltip("オンなら 2 文字（歩兵・王将）、オフなら 1 文字（歩・王）で書く")]
    public bool useLongText = false;
    [Tooltip("1 文字のときの文字の大きさ（駒の幅に対する割合）")]
    public float shortTextSize = 0.68f;
    [Tooltip("2 文字のときの 1 文字の大きさ（駒の幅に対する割合）")]
    public float longTextSize = 0.5f;
    [Tooltip("文字の太さを足す（単位。0 で書体のまま。負で細く。盤上では駒が小さいので、太い書体は少し細くすると画数の多い字がつぶれない）")]
    public float textWeight = -0.004f;
    [Tooltip("文字の右下に入れる明るい縁の濃さ（彫った文字のように見せる。0 でなし）")]
    [Range(0f, 1f)] public float textEmboss = 0.4f;

    [Header("駒の形（王将の大きさを 1 とする）")]
    [Tooltip("大きさ 1 の駒の底の幅と高さ（単位）")]
    public Vector2 baseSize = new Vector2(1.19f, 1.42f);
    [Tooltip("肩の高さ（下から。高さに対する割合）")]
    [Range(0.5f, 0.95f)] public float shoulderHeight = 0.79f;
    [Tooltip("肩の幅（底の幅に対する割合）")]
    [Range(0.5f, 1f)] public float shoulderWidth = 0.81f;
    [Tooltip("駒の厚み（下に見える側面の高さ。単位）")]
    public float thickness = 0.035f;
    [Tooltip("いちばん外の濃い線の太さ（単位）")]
    public float outlineWidth = 0.024f;
    [Tooltip("縁の帯の太さ（単位）")]
    public float rimWidth = 0.032f;
    [Tooltip("縁と地の間の細い線の太さ（単位）")]
    public float lineWidth = 0.01f;

    [Header("木の駒の色（巨人の絵と同じ色）")]
    public Color outline = Hex(0x3e2723);
    public Color side = Hex(0x8d5a2b);
    public Color rim = Hex(0xc89b5c);
    public Color line = Hex(0x5d4037);
    public Color faceLight = Hex(0xe8cc9a);
    public Color faceDark = Hex(0xcfa76c);
    public Color grain = Hex(0xa8794a);
    public Color ink = Hex(0x2b1407);
    public Color promotedInk = Hex(0xb3261e);

    [Header("火薬の駒の色（Theme = Ember）")]
    public Color emberOutline = Hex(0x1a0f0d);
    public Color emberSide = Hex(0x4a1f10);
    public Color emberRim = Hex(0xff8a1a);
    public Color emberLine = Hex(0x5a2a12);
    public Color emberFaceLight = Hex(0x4a3532);
    public Color emberFaceDark = Hex(0x2e201f);
    public Color emberGrain = Hex(0x231716);
    public Color emberInkTop = Hex(0xffd27a);
    public Color emberInkBottom = Hex(0xff8a1a);
    public Color emberGlow = new Color(1f, 0.55f, 0.1f, 0.55f);

    [Header("飾りの色")]
    public Color scope = new Color(0.78f, 0.16f, 0.16f, 0.6f);
    public Color fuse = Hex(0x9e9e9e);

    [Header("駒ごとの定義（fileName が書き出すファイルの名前）")]
    public List<PieceArtEntry> pieces = new List<PieceArtEntry>();

    // アセットを作ったとき（とインスペクターの Reset）に、今の駒の絵と同じ名前の一式を入れる
    void Reset() => FillDefaults();

    // 書体は試作として Dela Gothic One（プロジェクトにある、SIL Open Font License の書体）。筆文字の書体に替えるときはここか、インスペクターで
    public void FillDefaults()
    {
        font = AssetDatabase.LoadAssetAtPath<Font>("Assets/TextMesh Pro/Resources/Fonts & Materials/DelaGothicOne-Regular.ttf");
        pieces = DefaultPieces();
    }

    // 今の Assets/Image/Piece の絵と同じ名前（巨人は 3×3 マスの別の絵なのでまだ入れていない）。
    // 大きさは本物の駒と同じく、王将がいちばん大きく、歩兵がいちばん小さい（今の絵の大きさの差に合わせてある）
    public static List<PieceArtEntry> DefaultPieces()
    {
        return new List<PieceArtEntry>
        {
            Piece("King",           "王", "王将", 1.00f),
            Piece("PromotedKing",   "玉", "玉将", 1.00f),   // 王将は成らない（PieceRules.CanPromote）。プレハブにあるので同じ形で作っておく
            Piece("Rook",           "飛", "飛車", 0.96f),
            Piece("PromotedRock",   "龍", "龍王", 0.96f, promoted: true),
            Piece("Bishop",         "角", "角行", 0.96f),
            Piece("PromotedBishop", "馬", "龍馬", 0.96f, promoted: true),
            Piece("GoldGeneral",    "金", "金将", 0.94f),
            Piece("SilverGeneral",  "銀", "銀将", 0.93f),
            Piece("PromotedSilver", "全", "成銀", 0.93f, promoted: true),
            Piece("Knight",         "桂", "桂馬", 0.90f),
            Piece("PromotedKnight", "圭", "成桂", 0.90f, promoted: true),
            Piece("Lance",          "香", "香車", 0.89f),
            Piece("PromotedLance",  "杏", "成香", 0.89f, promoted: true),
            Piece("Pawn",           "歩", "歩兵", 0.86f),
            Piece("PromotedPawn",   "と", "と金", 0.86f, promoted: true),
            Piece("Bird",           "鳥", "鳥",   0.93f),
            Piece("Gunpowder",      "火", "火薬", 0.86f, theme: PieceArtTheme.Ember, mark: PieceArtMark.Fuse),
            Piece("Sniper",         "狙", "狙撃", 0.93f, mark: PieceArtMark.Scope),
        };
    }

    // 討伐任務の敵の駒（RaidPieceArtSet.asset）。木の駒（プレイヤーの駒）と見分けやすいように、漆塗りの濃い色の駒にする。
    // 書き出した絵はゲーム中に名前で読む（Effect/BossSprites.cs の MagicSprites.RaidPiece。ボスは "Boss_" ＋ BossDef.Id）。
    // Boss_akaoni・Boss_daishogun はボス選択・タイトルのシーンも参照している
    public void FillRaidDefaults()
    {
        FillDefaults();
        outputFolder = "Assets/Resources/RaidPiece";
        useLongText = true;
        pieces = RaidPieces();
    }

    public static List<PieceArtEntry> RaidPieces()
    {
        Color none = new Color(0f, 0f, 0f, 0f);
        return new List<PieceArtEntry>
        {
            Raid("Kooni",   "鬼", 0.88f, PieceArtMark.Horns, new PieceArtColors {
                outline = Hex(0x2b0505), side = Hex(0x5c0f0f), rim = Hex(0xe8604c), line = Hex(0x4a0a0a),
                faceLight = Hex(0xc93a30), faceDark = Hex(0x9c1f1c), grain = Hex(0x7a1414), inkTop = Hex(0xfff3d6), inkBottom = Hex(0xffdf9e),
                glow = none, ornamentTip = Hex(0xfff3d0), ornamentBase = Hex(0xd9a552) }),
            Raid("GunFu",   "兵", 0.88f, PieceArtMark.None, new PieceArtColors {
                outline = Hex(0x080d26), side = Hex(0x141b4d), rim = Hex(0x6f83d6), line = Hex(0x0d1335),
                faceLight = Hex(0x3a4bb0), faceDark = Hex(0x28357f), grain = Hex(0x1c2662), inkTop = Hex(0xffe9a8), inkBottom = Hex(0xffc845), glow = none }),
            Raid("GunJu",   "銃", 0.88f, PieceArtMark.Scope, new PieceArtColors {
                outline = Hex(0x0c1114), side = Hex(0x1c262b), rim = Hex(0x90a4ae), line = Hex(0x10181c),
                faceLight = Hex(0x4f626c), faceDark = Hex(0x34434b), grain = Hex(0x25323a), inkTop = Hex(0xffffff), inkBottom = Hex(0xd5e2e8), glow = none }),
            Raid("Bouheki", "壁", 0.92f, PieceArtMark.Bricks, new PieceArtColors {
                outline = Hex(0x2b2320), side = Hex(0x5a4a43), rim = Hex(0xc9b8ae), line = Hex(0x3e322d),
                faceLight = Hex(0xa8978d), faceDark = Hex(0x85746b), grain = Hex(0x6b5b53), inkTop = Hex(0xfffaf0), inkBottom = Hex(0xe8d9c8), glow = none }, textScale: 0.84f), // 角に HP の数字が入る（PieceSoldier）
            Raid("Banpei",  "番", 0.88f, PieceArtMark.None, new PieceArtColors {
                outline = Hex(0x0b0612), side = Hex(0x1d1230), rim = Hex(0x9575cd), line = Hex(0x120a1e),
                faceLight = Hex(0x4a3a66), faceDark = Hex(0x2f2446), grain = Hex(0x211833), inkTop = Hex(0xff9d9d), inkBottom = Hex(0xff5252), glow = none }),
            Boss("akaoni",    "鬼", "鬼王", PieceArtMark.Horns, new PieceArtColors {
                outline = Hex(0x2b0505), side = Hex(0x5c0f0f), rim = Hex(0xffc23d), line = Hex(0x4a0a0a),
                faceLight = Hex(0xcf2f27), faceDark = Hex(0x8c1515), grain = Hex(0x6a0d0d), inkTop = Hex(0xfff0b8), inkBottom = Hex(0xffc23d),
                glow = new Color(1f, 0.25f, 0.1f, 0.6f), ornamentTip = Hex(0xfff3d0), ornamentBase = Hex(0xc98a35), crest = Hex(0xffc23d) }),
            Boss("daishogun", "将", "大将", PieceArtMark.Kuwagata, new PieceArtColors {
                outline = Hex(0x080d26), side = Hex(0x141b4d), rim = Hex(0xffc23d), line = Hex(0x0d1335),
                faceLight = Hex(0x2f3fa6), faceDark = Hex(0x1a2468), grain = Hex(0x131b50), inkTop = Hex(0xfff0b8), inkBottom = Hex(0xffc23d),
                glow = new Color(0.35f, 0.5f, 1f, 0.55f), ornamentTip = Hex(0xfff0a8), ornamentBase = Hex(0xf0b02c), crest = Hex(0xffd35c) }),
            Boss("yousai",    "魔", "魔王", PieceArtMark.DemonHorns, new PieceArtColors {
                outline = Hex(0x0d0010), side = Hex(0x2a0a40), rim = Hex(0xc77dff), line = Hex(0x1a0033),
                faceLight = Hex(0x4d1f73), faceDark = Hex(0x220a38), grain = Hex(0x180526), inkTop = Hex(0xfff59d), inkBottom = Hex(0xff9100),
                glow = new Color(0.75f, 0.2f, 1f, 0.65f), ornamentTip = Hex(0xefe6ea), ornamentBase = Hex(0x5b4550), crest = Hex(0xe040fb) }),
        };
    }

    static PieceArtEntry Raid(string file, string text, float size, PieceArtMark mark, PieceArtColors colors, float textScale = 1f)
    {
        return new PieceArtEntry { fileName = file, shortText = text, longText = text, size = size, textScale = textScale, theme = PieceArtTheme.Custom, mark = mark, colors = colors };
    }

    // ボス（3×3 マス。盤上で BossView が広げる）
    static PieceArtEntry Boss(string bossId, string shortText, string longText, PieceArtMark mark, PieceArtColors colors)
    {
        return new PieceArtEntry
        {
            fileName = "Boss_" + bossId, shortText = shortText, longText = longText, textScale = 0.9f, size = 1f, detail = 1.6f,
            innerLine = true, theme = PieceArtTheme.Custom, mark = mark, colors = colors,
        };
    }

    static PieceArtEntry Piece(string file, string shortText, string longText, float size,
                               bool promoted = false, PieceArtTheme theme = PieceArtTheme.Wood, PieceArtMark mark = PieceArtMark.None)
    {
        return new PieceArtEntry { fileName = file, shortText = shortText, longText = longText, size = size, promoted = promoted, theme = theme, mark = mark };
    }

    static Color Hex(uint rgb)
    {
        return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}

// 駒の地の色の組（Custom：駒ごとの色 PieceArtEntry.colors。討伐任務の敵の漆塗りの駒）
public enum PieceArtTheme { Wood, Ember, Custom }

// 文字の下・駒の外に描く飾り。数値で保存しているので末尾に足すこと
//  Scope：狙撃手の照準。Fuse：火薬の導火線（先端の火花は GameTickEffects が出す）
//  Horns：肩から伸びる鬼の角。Kuwagata：兜の鍬形と三日月の紋。DemonHorns：外へ反る魔王の角と宝石の紋。Bricks：石積みの目地（防壁）
public enum PieceArtMark { None, Scope, Fuse, Horns, Kuwagata, DemonHorns, Bricks }

// 駒ごとの色（theme が Custom のとき）
[System.Serializable]
public class PieceArtColors
{
    public Color outline = Color.black;
    public Color side = Color.gray;
    public Color rim = Color.gray;
    public Color line = Color.black;
    public Color faceLight = Color.white;
    public Color faceDark = Color.gray;
    public Color grain = Color.gray;
    public Color inkTop = Color.white;
    public Color inkBottom = Color.white;
    [Tooltip("駒の外の光（アルファ 0 でなし）")]
    public Color glow = new Color(0f, 0f, 0f, 0f);
    [Tooltip("飾り（角・鍬形）の先と根元の色")]
    public Color ornamentTip = Color.white;
    public Color ornamentBase = Color.gray;
    [Tooltip("紋（三日月・宝石）の色")]
    public Color crest = Color.white;
}

[System.Serializable]
public class PieceArtEntry
{
    [Tooltip("書き出すファイルの名前（拡張子なし）")]
    public string fileName;
    [Tooltip("1 文字のときの文字")]
    public string shortText;
    [Tooltip("2 文字のときの文字（縦に並べる。1 文字でもよい）")]
    public string longText;
    [Tooltip("駒の大きさ（王将 = 1）")]
    [Range(0.6f, 1.05f)] public float size = 1f;
    [Tooltip("文字の大きさの倍率")]
    public float textScale = 1f;
    [Tooltip("成り駒（文字を赤で書く）")]
    public bool promoted;
    public PieceArtTheme theme = PieceArtTheme.Wood;
    public PieceArtMark mark = PieceArtMark.None;
    [Tooltip("細かさの倍率（盤上で 3×3 マスに広げるボスは大きく）")]
    [Range(1f, 3f)] public float detail = 1f;
    [Tooltip("縁の内側にもう 1 本線を入れる（ボスの駒）")]
    public bool innerLine;
    [Tooltip("Theme = Custom のときの色")]
    public PieceArtColors colors = new PieceArtColors();

    public string Text(bool useLong)
    {
        return useLong && !string.IsNullOrEmpty(longText) ? longText : shortText;
    }
}

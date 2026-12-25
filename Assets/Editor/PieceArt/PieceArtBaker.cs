using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

// 駒の絵を PNG に書き出す（エディタ専用。メニューの Tools > 駒の絵）。
// 定義は Assets/Editor/PieceArt/PieceArtSet.asset（PieceArtSet）。絵を描くのは PieceArtPainter。
// 同じ名前の PNG がすでにあれば中身だけ置き換える（.meta の GUID はそのままなので、プレハブ・シーンの参照は切れない）。
// 今の駒の絵は「複数スプライト（Multiple）」で切り出してあり、プレハブは切り出した 1 枚を ID で参照しているので、
// その場合は切り出しの名前と ID を残したまま、範囲を絵全体・基準点を中央に直す
public static class PieceArtBaker
{
    public const string SetPath = "Assets/Editor/PieceArt/PieceArtSet.asset";
    public const string RaidSetPath = "Assets/Editor/PieceArt/RaidPieceArtSet.asset"; // 討伐任務の敵・ボスの駒
    static readonly string[] LiveFolders = { "Assets/Image/Piece", "Assets/Resources/RaidPiece" };

    [MenuItem("Tools/駒の絵/書き出す")]
    static void BakeMenu() => BakeFromMenu(LoadOrCreateSet());

    [MenuItem("Tools/駒の絵/書き出す（討伐任務の敵）")]
    static void BakeRaidMenu() => BakeFromMenu(LoadOrCreateRaidSet());

    // 討伐任務の敵のうち、まだ PNG のない駒だけを書き出す（今ある絵は書き直さない）。定義に足りない駒は、既定の一式から足す。
    // コマンドラインからは -executeMethod PieceArtBaker.BakeMissingRaid（文字の画像を読み戻すので -nographics は付けない）
    [MenuItem("Tools/駒の絵/足りない絵だけ書き出す（討伐任務の敵）")]
    public static void BakeMissingRaid()
    {
        PieceArtSet set = LoadOrCreateRaidSet();
        int added = set.AddMissingRaidPieces();
        if (added > 0)
        {
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssetIfDirty(set);
        }
        string folder = set.outputFolder.TrimEnd('/');
        int count = Bake(set, false, e => !File.Exists($"{folder}/{e.fileName}.png"));
        Debug.Log($"駒の絵：定義に {added} 件を足し、{count} 枚を {folder} に書き出しました");
    }

    static void BakeFromMenu(PieceArtSet set)
    {
        int count = Bake(set);
        if (count > 0)
        {
            Debug.Log($"駒の絵：{count} 枚を {set.outputFolder} に書き出しました");
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Object>(set.outputFolder));
        }
    }

    [MenuItem("Tools/駒の絵/定義を開く")]
    static void OpenSet() => Open(LoadOrCreateSet());

    [MenuItem("Tools/駒の絵/定義を開く（討伐任務の敵）")]
    static void OpenRaidSet() => Open(LoadOrCreateRaidSet());

    static void Open(PieceArtSet set)
    {
        Selection.activeObject = set;
        EditorGUIUtility.PingObject(set);
    }

    // 定義のアセットを読む（なければ既定の一式で作る）
    public static PieceArtSet LoadOrCreateSet() => LoadOrCreate(SetPath, set => set.FillDefaults());

    public static PieceArtSet LoadOrCreateRaidSet() => LoadOrCreate(RaidSetPath, set => set.FillRaidDefaults());

    static PieceArtSet LoadOrCreate(string assetPath, System.Action<PieceArtSet> fill)
    {
        PieceArtSet set = AssetDatabase.LoadAssetAtPath<PieceArtSet>(assetPath);
        if (set != null) return set;
        set = ScriptableObject.CreateInstance<PieceArtSet>();
        fill(set);
        AssetDatabase.CreateAsset(set, assetPath);
        AssetDatabase.SaveAssets();
        return set;
    }

    // 定義の駒をすべて書き出す。書き出した枚数を返す（本番のフォルダーへの上書きをやめたときは 0）。
    // confirmOverwrite が true なら、本番のフォルダーを上書きする前に確かめる（メニューから。スクリプトから呼ぶときは false にできる）。
    // only を渡すと、それに合う駒だけを書き出す
    public static int Bake(PieceArtSet set, bool confirmOverwrite = true, System.Predicate<PieceArtEntry> only = null)
    {
        if (set.font == null)
        {
            Debug.LogError("駒の絵：書体（font）が設定されていません");
            return 0;
        }
        string folder = set.outputFolder.TrimEnd('/');
        if (System.Array.IndexOf(LiveFolders, folder) >= 0 && confirmOverwrite && !Application.isBatchMode &&
            !EditorUtility.DisplayDialog("駒の絵", $"{folder} の駒の絵を上書きします（同じ名前のファイルの中身を置き換えます）。", "上書きする", "やめる"))
        {
            return 0;
        }
        Directory.CreateDirectory(folder);

        TMP_FontAsset font = CreateFont(set);
        List<(string path, float pixelsPerUnit, int width, int height)> written = new List<(string, float, int, int)>();
        try
        {
            foreach (PieceArtEntry entry in set.pieces)
            {
                if (string.IsNullOrEmpty(entry.fileName) || (only != null && !only(entry))) continue;
                Texture2D tex = PieceArtPainter.Paint(set, entry, font, set.useLongText);
                string path = $"{folder}/{entry.fileName}.png";
                File.WriteAllBytes(path, tex.EncodeToPNG());
                written.Add((path, set.pixelsPerUnit * entry.detail, tex.width, tex.height));
                Object.DestroyImmediate(tex);
            }
        }
        finally
        {
            DestroyFont(font);
        }

        AssetDatabase.Refresh();
        foreach (var f in written) ConfigureSprite(f.path, f.pixelsPerUnit, f.width, f.height);
        return written.Count;
    }

    // 定義の全部の文字を入れた、使い捨ての SDF の書体を作る（アセットにはしない。DestroyFont で消す）
    public static TMP_FontAsset CreateFont(PieceArtSet set)
    {
        TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(set.font, 160, 20, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, false);
        StringBuilder chars = new StringBuilder();
        foreach (PieceArtEntry e in set.pieces) chars.Append(e.shortText).Append(e.longText);
        if (!font.TryAddCharacters(chars.ToString(), out string missing) && !string.IsNullOrEmpty(missing))
        {
            Debug.LogWarning($"駒の絵：書体に入っていない文字があります：{missing}");
        }
        return font;
    }

    public static void DestroyFont(TMP_FontAsset font)
    {
        PieceArtPainter.ReleaseCache();
        if (font == null) return;
        if (font.atlasTextures != null) foreach (Texture2D t in font.atlasTextures) if (t != null) Object.DestroyImmediate(t);
        if (font.material != null) Object.DestroyImmediate(font.material);
        Object.DestroyImmediate(font);
    }

    // スプライトとして読み込む設定（基準点は中央・縮小画像なし）
    static void ConfigureSprite(string path, float pixelsPerUnit, int width, int height)
    {
        TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) return;
        ti.textureType = TextureImporterType.Sprite;
        ti.spritePixelsPerUnit = pixelsPerUnit;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.filterMode = FilterMode.Bilinear;
        ti.wrapMode = TextureWrapMode.Clamp;

        TextureImporterSettings settings = new TextureImporterSettings();
        ti.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        settings.spriteAlignment = (int)SpriteAlignment.Center;
        ti.SetTextureSettings(settings);

        SpriteRect[] rects = null;
        ISpriteEditorDataProvider provider = null;
        if (ti.spriteImportMode == SpriteImportMode.Multiple)
        {
            SpriteDataProviderFactories factories = new SpriteDataProviderFactories();
            factories.Init();
            provider = factories.GetSpriteEditorDataProviderFromObject(ti);
            provider.InitSpriteEditorDataProvider();
            rects = provider.GetSpriteRects();
        }

        if (rects != null && rects.Length > 0)
        {
            // 今の駒の絵を上書きしたとき（新しい画像を自動で切り出したときも）：切り出しの名前と ID（プレハブが参照している）はそのまま、範囲を絵全体に
            foreach (SpriteRect r in rects)
            {
                r.rect = new Rect(0, 0, width, height);
                r.alignment = SpriteAlignment.Center;
                r.pivot = new Vector2(0.5f, 0.5f);
            }
            provider.SetSpriteRects(rects);
            provider.Apply();
        }
        else
        {
            ti.spriteImportMode = SpriteImportMode.Single;
        }
        ti.SaveAndReimport();
    }
}

using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// ビルドのあと、クレジット・ライセンスの文章（Resources/Credits/ThirdPartyNotices.txt。# の行を除く）を
// THIRD_PARTY_NOTICES.txt としてビルドの横に置く（ゲームの中ではタイトルの「クレジット」で同じ文章を出す。CreditsOverlayView）。
// 置く場所：書き出し先がフォルダー（WebGL など）ならその中、ファイル（.exe）や .app ならその隣
public class CreditsBuildStep : IPostprocessBuildWithReport
{
    public const string FileName = "THIRD_PARTY_NOTICES.txt";

    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        string output = report.summary.outputPath;
        if (string.IsNullOrEmpty(output)) return;
        TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>($"Assets/Resources/{CreditsOverlayView.ResourcePath}.txt");
        if (asset == null)
        {
            Debug.LogWarning($"クレジットの文章（Assets/Resources/{CreditsOverlayView.ResourcePath}.txt）が見つからないので、{FileName} を置きませんでした");
            return;
        }
        string folder = Directory.Exists(output) && !output.EndsWith(".app") ? output : Path.GetDirectoryName(output);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
        string path = Path.Combine(folder, FileName);
        File.WriteAllText(path, CreditsOverlayView.StripComments(asset.text));
        Debug.Log($"クレジット・ライセンスの文章を {path} に置きました");
    }
}

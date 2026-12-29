// 画面ごとのシーンの名前（Build Settings の Scenes In Build に入れる）。
//  タイトル → 通常対局：対戦モード（→ CPU と対戦なら CPU 対戦の設定）→ 魔法スキルの編成 → 対局 → 結果
//          → 討伐任務：ボス選択 → 出撃準備（魔法スキルの編成と同じシーン）→ 対局 → 結果
//            　出撃準備の「変更」で、駒の編成（初期配置・錬成駒）・魔法スキルの編成を開き、直したら出撃準備へ戻る
public static class SceneNames
{
    public const string Title = "GameTitle";
    public const string ModeSelect = "ModeSelect";
    public const string CpuSetup = "CpuSetup";
    public const string BossSelect = "BossSelect";
    public const string Formation = "Formation";
    public const string Organization = "OrganizationScene";
    public const string Match = "Board";
    public const string GameOver = "GameOver";
}

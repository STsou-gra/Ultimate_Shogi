// 対戦モードの設定（Prototype の src/scenes/ModeScene.js が Match に渡す設定）。タイトル画面（TitleView）の「通常対局」→ 対戦モードの画面（ModeSelectView）で決め、
// 編成画面（DeckSelectController）と対局（GameSystem・CpuPlayer）が読む。シーンをまたいで残すので static に持つ。
// Board シーンを直接開いたときは既定（2人で対戦）
public enum MatchMode
{
    TwoPlayers, // 2人で対戦（1 台の画面で交代に操作）
    VsCpu,      // CPU と対戦
    BossRaid,   // 討伐任務（ボスバトル。プレイヤーは先手の 1 人。戦闘型は合戦将棋型だけ。Prototype の src/defs/modes/bossRaid.js）
    Tutorial,   // チュートリアル（操作とルールを 1 つずつ試す。プレイヤーは先手の 1 人。戦闘型は本将棋型・合戦将棋型のどちらか。TutorialDirector）
}

// 討伐任務の出撃準備から直しに行くもの（MatchSetup.RaidEdit）
public enum RaidEditTarget
{
    None,       // 直すものはない（出撃準備を出す）
    Placement,  // 初期配置（Formation シーン）
    Forge,      // 錬成駒（Formation シーン）
    Magic,      // 魔法スキル（OrganizationScene）
}

public static class MatchSetup
{
    public static MatchMode Mode = MatchMode.TwoPlayers;

    // 戦闘型（編成画面で選ぶ。BattleRulesetPicker）：選んだ戦闘型の Id（未設定なら本将棋型）
    public static string RulesetId { get; set; } = BattleRulesets.Honshogi.Id;

    public static BattleRuleset Ruleset => BattleRulesets.ById(RulesetId) ?? BattleRulesets.Honshogi;

    // 対局の乱数のシード（null なら対局ごとに決める。棋譜の再生では記録したシードを入れて、同じ対局にする）
    public static uint? Seed { get; set; }

    // CPU と対戦：人が指す側（先手 = Player1・盤の手前）と CPU の強さ（CpuLevels）
    public static PlayerType HumanSide = PlayerType.Player1;
    public static int CpuLevel = 1;

    public static bool IsVsCpu => Mode == MatchMode.VsCpu;

    // CPU の対戦相手の定義（CpuOpponentDef の Id。ExhibitionConfig.opponents から引く）。
    // 展示のクイックスタートで決める。CPU 対戦の設定の画面（CpuSetupView）から来たときは空（今までどおり強さだけ・編成はランダム）
    public static string CpuOpponentId { get; set; } = "";
    public static CpuOpponentDef CpuOpponent => IsVsCpu ? ExhibitionConfig.Current.OpponentById(CpuOpponentId) : null;

    // ------------------------------------------------------------
    //  討伐任務（タイトル → ボス選択（BossSelectView）→ 出撃準備（RaidReviewView。おすすめの編成が入っている）→ 対局。
    //  　　　　　変えたい所だけ、出撃準備から 初期配置・錬成駒（FormationView）・魔法スキル（DeckSelectController）を開いて直す）
    // ------------------------------------------------------------

    public static bool IsBossRaid => Mode == MatchMode.BossRaid;
    // ボスの種類（BossDefs の Id）と編成（自陣の駒・錬成駒）
    public static string BossId { get; set; } = "";
    public static RaidFormation Formation { get; set; }
    public static BossDef Boss => BossDefs.ById(BossId);
    // 本将棋型のボス（棋士戦）か：編成はなく（王将 1 枚）、駒の編成の画面をとばして魔法スキルの画面へ進む
    public static bool IsShogiBoss => IsBossRaid && Boss != null && Boss.IsShogiBoss;
    // 要塞（アドベンチャー形式のボス）か：初期配置は選ばず（王将 1 枚）、錬成駒と魔法スキルだけ編成する
    public static bool IsFortress => IsBossRaid && Boss != null && Boss.IsFortress;
    // モードの定義（棋譜の config.mode・局面の mode・ハッシュに Id が入る）
    // 棋士戦の難易度（KishiLevels。ボス選択で棋士を選んだあとに選ぶ。モードは難易度ごとに別：GameModes.ShogiRaidOf）
    public static int KishiLevel { get; set; } = KishiLevels.Normal;
    // 盤上のボス（棋士のほか）の難易度。難易度ごとに別の定義なので、対局には BossDefs.OfLevel で引いた定義を渡す（ここは次に選ぶときの初期値）
    public static int BossLevel { get; set; } = KishiLevels.Normal;
    // ボス def の、前に選んだ難易度（難易度のないボスは 0）
    public static int LevelOf(BossDef def) => def == null || !def.HasLevels ? 0 : KishiLevels.Clamp(def.IsShogiBoss ? KishiLevel : BossLevel);
    public static void SetLevel(BossDef def, int level)
    {
        if (def == null || !def.HasLevels) return;
        if (def.IsShogiBoss) KishiLevel = KishiLevels.Clamp(level);
        else BossLevel = KishiLevels.Clamp(level);
    }
    public static GameModeDef GameMode => IsTutorial ? GameModes.Tutorial : !IsBossRaid ? GameModes.Versus : IsShogiBoss ? GameModes.ShogiRaidOf(KishiLevel) : GameModes.BossRaid;

    // 前回の編成（ボスごと。この起動の間だけ覚える。Prototype の game.raidChoice.setups）
    static readonly System.Collections.Generic.Dictionary<string, RaidFormation> lastFormations = new System.Collections.Generic.Dictionary<string, RaidFormation>();
    // 前回選んだボス
    public static string LastBossId { get; set; } = "";
    // 編成は難易度が違っても同じボスなら共通（難易度違いの定義の Id は、元のボスの Id にそろえる）
    static string FormationKey(string id)
    {
        BossDef def = BossDefs.ById(id);
        return def != null ? def.GroupId : id;
    }

    // ボス id の前回の編成（なければ null）
    public static RaidFormation LastFormation(string id)
    {
        RaidFormation f;
        id = FormationKey(id);
        return !string.IsNullOrEmpty(id) && lastFormations.TryGetValue(id, out f) ? f.Clone() : null;
    }

    public static void RememberFormation(string id, RaidFormation formation)
    {
        id = FormationKey(id);
        if (!string.IsNullOrEmpty(id) && formation != null) lastFormations[id] = formation.Clone();
    }

    // 前回の魔法（ボスの定義ごと。難易度で必要な魔法が違うので、難易度違いは別に覚える。この起動の間だけ）
    static readonly System.Collections.Generic.Dictionary<string, SkillDefinition[]> lastMagics = new System.Collections.Generic.Dictionary<string, SkillDefinition[]>();

    // ボス id の前回の魔法（枠の順。なければ null）
    public static SkillDefinition[] LastMagic(string id)
    {
        SkillDefinition[] slots;
        return !string.IsNullOrEmpty(id) && lastMagics.TryGetValue(id, out slots) ? (SkillDefinition[])slots.Clone() : null;
    }

    public static void RememberMagic(string id, SkillDefinition[] slots)
    {
        if (!string.IsNullOrEmpty(id) && slots != null) lastMagics[id] = (SkillDefinition[])slots.Clone();
    }

    // 前回の編成・魔法を全部忘れる（次の人は、おすすめの編成から始まる）
    public static void ForgetLoadouts()
    {
        lastFormations.Clear();
        lastMagics.Clear();
    }

    // 討伐任務で、次に開く編成の画面で直すもの。None なら出撃準備（RaidReviewView）を出す。
    // 開いた画面（FormationView・DeckSelectController）が受け取って None に戻す
    public static RaidEditTarget RaidEdit { get; set; } = RaidEditTarget.None;

    // 討伐任務にする：ボスと編成を決める（戦闘型はボスの定義のもの＝合戦将棋型。プレイヤーは先手）
    public static void SetBossRaid(string bossId, RaidFormation formation)
    {
        Mode = MatchMode.BossRaid;
        CpuOpponentId = "";
        BossId = bossId ?? "";
        Formation = formation != null ? formation.Clone() : null;
        HumanSide = PlayerType.Player1;
        BossDef def = Boss;
        if (def != null) RulesetId = def.RulesetId;
        if (def != null && def.IsShogiBoss) Formation = KishiFormation(KishiLevel); // 棋士戦：王将 1 枚だけ（NORMAL は設定で錬成駒も）
        if (def != null && def.NoPlacement) Formation = RaidRules.KingStartFormation(Formation, def); // 要塞・飛竜：王将 1 枚と錬成駒
        LastBossId = BossId;
        RememberFormation(BossId, Formation);
    }
    // 棋士戦の編成：王将 1 枚だけ。NORMAL で展示の設定が錬成を許していれば、設定の錬成駒も入れる（ExhibitionConfig.kishiNormalForge・KishiForgePicks）
    public static RaidFormation KishiFormation(int level)
    {
        ExhibitionConfig c = ExhibitionConfig.Current;
        bool forge = KishiLevels.Clamp(level) == KishiLevels.Normal && c.kishiNormalForge;
        return RaidRules.KishiFormation(forge ? c.KishiForgePicks : null);
    }

    public static PlayerType CpuSide => HumanSide == PlayerType.Player1 ? PlayerType.Player2 : PlayerType.Player1;

    // side を CPU が指すか
    public static bool IsCpu(PlayerType side) => IsVsCpu && side == CpuSide;

    public static void SetTwoPlayers()
    {
        Mode = MatchMode.TwoPlayers;
        CpuOpponentId = "";
    }

    public static void SetVsCpu(PlayerType humanSide, int level)
    {
        Mode = MatchMode.VsCpu;
        HumanSide = humanSide;
        CpuLevel = CpuLevels.Clamp(level);
        CpuOpponentId = "";
    }

    // CPU の対戦相手の定義（CpuOpponentDef）で CPU と対戦にする：人の側・強さ・戦闘型も定義のものにする
    public static void SetVsCpuOpponent(CpuOpponentDef opponent)
    {
        if (opponent == null)
        {
            SetVsCpu(PlayerType.Player1, 1);
            return;
        }
        SetVsCpu(opponent.humanSide, opponent.level);
        RulesetId = opponent.Ruleset.Id;
        CpuOpponentId = opponent.Id;
    }

    // チュートリアル（モード選択の「チュートリアル」→ 戦闘型を選ぶと、編成をとばして対局のシーンへ）
    public static bool IsTutorial => Mode == MatchMode.Tutorial;

    // 討伐任務のチュートリアル（ボス選択の「チュートリアル」）で戦うボスの Id（""：モード選択からの、基本対戦のチュートリアル）
    static string tutorialBossId = "";
    public static BossDef TutorialBoss => IsTutorial ? BossDefs.ById(tutorialBossId) : null;

    // bossId のボスの討伐任務のチュートリアルにする（戦闘型はボスの定義のもの：赤鬼王＝合戦将棋型・棋士＝本将棋型）
    public static void SetRaidTutorial(string bossId)
    {
        BossDef def = BossDefs.ById(bossId);
        SetTutorialMatch(def != null ? def.RulesetId : RulesetId, def != null ? def.Id : "");
        PracticeSetup.Begin(RulesetId, def);
    }

    // rulesetId の戦闘型のチュートリアルにする（魔法の編成は課題ごとに TutorialDirector が決める）
    public static void SetTutorial(string rulesetId)
    {
        SetTutorialMatch(rulesetId, "");
        PracticeSetup.Begin(RulesetId, null);
    }

    // チュートリアルの対局の種類だけを決める（自由練習で相手を替えて盤を読み直すとき。PracticeSetup から）
    public static void SetTutorialMatch(string rulesetId, string bossId)
    {
        Mode = MatchMode.Tutorial;
        tutorialBossId = bossId;
        CpuOpponentId = "";
        Seed = null;
        RulesetId = rulesetId;
    }

    // 画面に出す名前（「先手（CPU Lv1）」など）
    public static string SideLabel(PlayerType side)
    {
        string name = side == PlayerType.Player1 ? "先手" : "後手";
        if (IsTutorial) return side == PlayerType.Player1 ? "あなた" : TutorialBoss != null ? TutorialBoss.Name : "練習相手";
        if (IsBossRaid) return side == PlayerType.Player1 ? "あなた" : (Boss != null ? Boss.Name : "ボス");
        if (!IsVsCpu) return name;
        return IsCpu(side) ? $"{name}（CPU Lv{CpuLevel}）" : $"{name}（あなた）";
    }
}

// CPU の強さ（Prototype の src/controller/CpuController.js の CPU_LEVELS）
public static class CpuLevels
{
    public const int Min = 0;
    public const int Max = 2;

    public static int Clamp(int level) => level < Min ? Min : level > Max ? Max : level;

    public static string Label(int level)
    {
        switch (level)
        {
            case 0: return "Lv0 ランダム";
            case 2: return "Lv2 つよい";
            default: return "Lv1 ふつう";
        }
    }

    public static string Note(int level)
    {
        switch (level)
        {
            case 0: return "気まぐれに指す";
            case 2: return "相手の応手まで読んで選ぶ（少し考える時間が長い）";
            default: return "1 手先を全部試して、いちばん良い手を選ぶ";
        }
    }
}

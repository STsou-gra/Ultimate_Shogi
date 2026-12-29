using System.Collections.Generic;

// モードの定義：「誰と戦い、何をすれば勝ちか」（Prototype の src/defs/modes/）。
// 討伐任務がメインのモードで、基本対戦はその派生：同じ決まり（超常魔法は最初から・魔法は王将だけ・錬成した駒を自分で置くなど）で、ボスの代わりに人・CPU と戦う
//  ・Versus（基本対戦）   … 2人で対戦・CPU と対戦。両方の席がプレイヤー。王将をすべて倒したら勝ち（本将棋型は詰み・千日手も）
//  ・VersusOld            … 討伐任務の決まりにそろえる前の基本対戦（版 20 までの棋譜の再生と、Prototype の棋譜のテストだけ。新しい対局には使わない）
//  ・BossRaid（討伐任務） … プレイヤー 1 人（先手・盤の手前）対 ボス（後手の席。行動するのは Match/BossEngine.cs の AI）。
//                           ボスの HP を 0 にすれば討伐成功。王将が倒れた・王将の被弾がボスの上限に達したら討伐失敗
//  ・ShogiRaid（討伐任務・棋士戦）… 本将棋型のボス（棋士。BossDef.IsShogiBoss）。後手の席はボスではなくふつうの将棋の席で、
//                           棋士の CPU（Cpu/KishiSearch.cs）が本将棋の初期配置の駒でふつうの将棋だけを指す（魔法・錬成・必殺技は使わない）。
//                           プレイヤー（先手）は王将 1 枚だけ。取った駒は持ち駒にならない。魔法スキルは使える
//                           （魔法のチュートリアルを兼ねる）。勝ち負けは本将棋型と同じ（詰み・王将を取る）。
//                           王将の盾が割れたら、3 ターンの間は王将に張り直せない（KingShieldCooldown）。
//                           難易度ごとに別のモード（ShogiRaid = NORMAL・ShogiRaidHard・ShogiRaidExHard。KishiLevel）：
//                             NORMAL  … 錬成は展示の設定で使える（ExhibitionConfig.kishiNormalForge。錬成駒の編成があれば錬成できる）
//                             HARD    … 棋士が長く考え、盾の張り直しを読む（Cpu/KishiSearch.cs）。プレイヤーの手番のエナジーは +2。錬成なし
//                             EX-HARD … 棋士の考えは最大。プレイヤーの手番のエナジーは +1。棋士は KishiReinforceEvery ターンごとに、
//                                       ランダムな駒を 1 枚もらって、ふだんの 1 手とは別に打つ（王手になるマスには打てない。GameSystem.ShogiBoss.cs）
//
// 対局の設定 MatchSetup.Mode（MatchMode）から決まり、棋譜の config.mode・局面の mode・ハッシュには Id が入る。
// ほかの処理はモードの Id を直接見ずに、ここの値と MatchPolicy を見る（if (mode == "bossRaid") を散らさない）。
// MonoBehaviour に依存しない（盤面のスナップショット・棋譜・テストからも同じ値を使える）
public class GameModeDef
{
    public string Id;
    public string Name;

    // 後手の席がボスか（その席は行動できず、時間・手番のエナジーも増えない。Prototype の seats: ['player', 'boss'] と energySeats: [0]）
    public bool BossSeat;

    // 超常魔法を対局の開始時点から解放済みにする（プレイヤーの席だけ。1 対局 1 回の制限は残る。Prototype の transcendentUnlockedFromStart）
    public bool TranscendentUnlockedFromStart;

    // 停止世界に行動回数の上限（MatchConfig.TimeStopMoves）があるか。false なら合戦将棋型の TimeStopSec 秒だけ止まる（Prototype の timeStopMoveLimit）
    public bool TimeStopLimitsMoves = true;

    // 合戦将棋型で、王将が攻撃した（ボス・相手の駒のいるマスへ動いた）あと、次の行動をできるまでの秒数（0 なら BattleRuleset.PieceCooldownSec のまま）。
    // 王将を直接動かす討伐任務で、体当たりの連打だけで勝ててしまわないように、ふつうの移動より長くする
    public float KingAttackCooldownSec;

    // 王将だけ操作（MatchPolicy.PlayersControlKingOnly）のとき、錬成した駒をプレイヤーが自分で盤に置くか
    // （持ち駒を打つ行動を、味方の CPU だけでなくプレイヤーも出せる。停止世界の間も打てる）。討伐任務：錬成メニューで駒とマスを選んで置く
    public bool PlayerPlacesForgedPieces;

    // 王将だけ操作のとき、味方の CPU の駒が 1 枚ずつ自分の間隔（秒）で動くか。0 なら、席の全部の駒から 1 手ずつ選ぶ（BattleRuleset.CpuIntervalSec の間隔。基本対戦）。
    // 1 枚ずつのときは、その駒の手だけを調べ、動かないほうがよければ待機する（GameSystem.Realtime.cs の AllyPiecePacer）
    public float AllyPieceIntervalSec;

    // 1 枚ずつ動くとき、同時に動く味方の駒の枚数の上限（0 なら制限なし）。残りの駒は、枠が空くまで休む（AllyPieceSchedule）。
    // 味方の火力はほぼ「枚数 ÷ 間隔」で決まる。赤鬼王（HP 100）では、枚数を間隔（秒）の 1.25 倍くらいまでにすると、早く倒れすぎない
    public int AllyPieceActiveMax;

    // 棋士戦（本将棋型のボス）か：後手の席は棋士の CPU がふつうの将棋を指し、先手（プレイヤー）は王将 1 枚と魔法だけで戦う。
    // 先手は錬成できず、取った駒は持ち駒にならない。魔法は討伐任務で使えるものだけ。敵陣への打ち込みの禁止の期間はない（ふつうの将棋と同じ）
    public bool ShogiBoss;

    // チュートリアルか：勝敗で対局を終えず（GameSystem.Tutorial.cs が受け取って局面を作り直す）、千日手・敵陣への打ち込みの禁止もない
    public bool Tutorial;

    // 手番の始めに得るエナジー（プレイヤーの席。0 なら MatchConfig.PointsPerTurn）。棋士戦は魔法を早く試せるように多め
    public int PlayerTurnEnergy;

    // プレイヤーの席が駒を取ったとき、駒の価値の全額のエナジーを得るか（false なら半分・切り捨て。PieceValues）。
    // 棋士戦：王将 1 枚で戦い、取った駒が持ち駒にならない代わり。半分だと、いちばんよく取る歩が 0 になってしまう
    public bool FullCaptureEnergy;

    // ボスの手下を倒したプレイヤーが、手下の種類ごとのエナジー（PieceValues.MinionGain）を得るか。取り・狙撃だけでなく、
    // 魔法・爆発・炎上などの消失と、防壁の崩壊も。テストで Prototype の棋譜を再生するときは false にする（Prototype では得ない）
    public bool MinionsGiveEnergy;

    // 棋士戦の難易度（KishiLevels：0 = NORMAL・1 = HARD・2 = EX-HARD）。棋士の考え方（CpuPlayer.UseKishiEngine）とルールが変わる
    public int KishiLevel;

    // 棋士の援軍（EX-HARD）：棋士の手番の始めに、この数のターンごとにランダムな駒を 1 枚もらい、ふだんの 1 手とは別に打つ（0 ならなし）
    public int KishiReinforceEvery;

    // 使える魔法を討伐任務の分（RaidRules.IsMagicUsable）に絞るか
    public bool RestrictsMagic;

    // 自分の駒を対象・起点にする魔法（盾・剣・翼・ワープ・ボムなど。SkillEffect.PicksOwnPiece）を、王将だけにかけられるか。
    // 討伐任務と、その決まりを使う基本対戦：魔法は王将の力なので、王将だけ。対象の駒は選ばず、決定するとそのまま王将にかかる
    // （GameSystem.AutoTargetsKing）。テストで Prototype の棋譜（味方の駒にも魔法をかける）を再生するときは false にする
    public bool MagicTargetsKingOnly;

    // 落とし穴・カウンター・ファランクスが今の決まり（BattleMagicRules.cs）で効くか。魔法を王将だけにかける対局は、どれもこの決まり
    public bool UsesBattleMagicRules => MagicTargetsKingOnly;

    // 王将の盾が割れたあと、王将に盾を張り直せないターン数（割れた次の自分の手番から数える。0 なら制限なし）。
    // 棋士戦だけ：盾を毎回張り直すだけで千日手（討伐失敗）に流れるのを防ぐ
    public int KingShieldCooldown;

    // ターン turnNumber に王将の盾が割れたとき、また王将に盾を張れるようになるターン（0 = 制限なし）
    public int KingShieldReadyTurn(int turnNumber) => KingShieldCooldown > 0 ? turnNumber + KingShieldCooldown + 1 : 0;

    // 王将に盾を張れるまで、あと何ターンか（nextTurn = その席の今の手番・次の手番のターン。0 なら張れる）
    public int KingShieldWait(int readyTurn, int nextTurn) => KingShieldCooldown > 0 && readyTurn > nextTurn ? readyTurn - nextTurn : 0;

    // owner の席がプレイヤーの席か（討伐任務の後手の席はボス）
    public bool IsPlayerSeat(PlayerType owner)
    {
        return !(BossSeat && owner == PlayerType.Player2);
    }

    // 時間・手番でエナジーが増える席か
    public bool GainsEnergy(PlayerType owner)
    {
        return IsPlayerSeat(owner);
    }

    // 手番の始めに owner が得るエナジー（本将棋型）
    public int TurnEnergy(PlayerType owner)
    {
        if (PlayerTurnEnergy > 0 && owner == PlayerType.Player1) return PlayerTurnEnergy;
        return MatchConfig.PointsPerTurn;
    }

    // by の席が type の駒を取ったときに得るエナジー（取られた側の分は、どのモードも PieceValues.CapturedSideGain）
    public int CaptureEnergy(PlayerType by, PieceType type)
    {
        if (PieceRules.IsMinion(type)) return by == PlayerType.Player1 ? MinionEnergy(type) : 0;
        return FullCaptureEnergy && by == PlayerType.Player1 ? PieceValues.Of(type) : PieceValues.CapturerGain(type);
    }

    // ボスの手下（type）が倒れたときに、プレイヤーが得るエナジー（手下でなければ 0）
    public int MinionEnergy(PieceType type)
    {
        return MinionsGiveEnergy ? PieceValues.MinionGain(type) : 0;
    }

    // 本将棋の駒を取ったときに by が得るエナジーの説明：「歩 +1・香桂 +2・銀金 +3・角飛 +5」（同じ値の駒はまとめる）
    public string CaptureEnergyText(PlayerType by)
    {
        PieceType[] types = { PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral, PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook };
        List<string> parts = new List<string>();
        for (int i = 0; i < types.Length;)
        {
            int gain = CaptureEnergy(by, types[i]);
            string names = "";
            for (; i < types.Length && CaptureEnergy(by, types[i]) == gain; i++) names += PieceNames.Short(types[i]);
            parts.Add($"{names} +{gain}");
        }
        return string.Join("・", parts);
    }

    // 王将 1 枚だけで戦う席か（棋士戦のプレイヤー）：取った駒は持ち駒にならない（錬成できるかは錬成駒の編成で決まる。NORMAL だけ）
    public bool IsSoloKingSeat(PlayerType owner)
    {
        return ShogiBoss && owner == PlayerType.Player1;
    }

    // owner の席が錬成できるか（棋士戦の棋士はしない。プレイヤーは錬成できる駒（レシピ）があるときだけ錬成できる）
    public bool CanForgeSeat(PlayerType owner)
    {
        return !(ShogiBoss && owner == PlayerType.Player2);
    }

    // owner が取った駒が持ち駒になるか
    public bool CapturesGoToHand(PlayerType owner)
    {
        return !IsSoloKingSeat(owner);
    }

    // 敵陣に持ち駒を打てない期間があるか（基本対戦だけ。開幕に相手の王将のそばへ打ち込むのを防ぐ決まりなので、
    // 討伐任務にはない。棋士戦もふつうの将棋と同じく、ない。チュートリアルも、すぐ試せるようにない）。false なら解禁のお知らせも出ない
    public bool HasDropLock => !BossSeat && !ShogiBoss && !Tutorial;
}

public static class GameModes
{
    public static readonly GameModeDef Versus = new GameModeDef
    {
        Id = "versus",
        Name = "基本対戦",
        TranscendentUnlockedFromStart = true,
        KingAttackCooldownSec = 0.5f,
        PlayerPlacesForgedPieces = true,
        AllyPieceIntervalSec = 4f,
        AllyPieceActiveMax = 5,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
    };

    // 討伐任務の決まりにそろえる前の基本対戦（KifuFile.OldVersus の棋譜の再生用）
    public static readonly GameModeDef VersusOld = new GameModeDef
    {
        Id = "versusOld",
        Name = "基本対戦（以前の決まり）",
    };

    public static readonly GameModeDef BossRaid = new GameModeDef
    {
        Id = "bossRaid",
        Name = "討伐任務",
        BossSeat = true,
        TranscendentUnlockedFromStart = true,
        TimeStopLimitsMoves = false,
        MinionsGiveEnergy = true,
        KingAttackCooldownSec = 0.5f,
        PlayerPlacesForgedPieces = true,
        AllyPieceIntervalSec = 4f,
        AllyPieceActiveMax = 5,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
    };

    // 討伐任務・棋士戦（本将棋型のボス）の NORMAL。プレイヤーは王将 1 枚と魔法（と設定によっては錬成）。手番の始めのエナジーは +3（魔法を早く試せるように）
    // （Id は難易度ができる前の棋譜と同じ "shogiRaid"）
    public static readonly GameModeDef ShogiRaid = new GameModeDef
    {
        Id = "shogiRaid",
        Name = "討伐任務（棋士戦）",
        ShogiBoss = true,
        TranscendentUnlockedFromStart = true,
        PlayerTurnEnergy = 3,
        FullCaptureEnergy = true,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
        KingShieldCooldown = 3,
        KishiLevel = KishiLevels.Normal,
    };

    // 棋士戦の HARD：錬成なし。プレイヤーの手番のエナジーは +2。棋士が長く考え、盾の張り直しを読む
    // （+3 だと盾（コスト 3）を毎ターン張り直せて、棋士は「王将は取れない」と読み、優勢でも千日手に流れたので +2 にした）
    public static readonly GameModeDef ShogiRaidHard = new GameModeDef
    {
        Id = "shogiRaidHard",
        Name = "討伐任務（棋士戦・HARD）",
        ShogiBoss = true,
        TranscendentUnlockedFromStart = true,
        PlayerTurnEnergy = 2,
        FullCaptureEnergy = true,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
        KingShieldCooldown = 3,
        KishiLevel = KishiLevels.Hard,
    };

    // 棋士戦の EX-HARD：プレイヤーの手番のエナジーは +1。棋士は 5 ターンごとに援軍の駒を打つ
    public static readonly GameModeDef ShogiRaidExHard = new GameModeDef
    {
        Id = "shogiRaidExHard",
        Name = "討伐任務（棋士戦・EX-HARD）",
        ShogiBoss = true,
        TranscendentUnlockedFromStart = true,
        PlayerTurnEnergy = 1,
        FullCaptureEnergy = true,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
        KingShieldCooldown = 3,
        KishiLevel = KishiLevels.ExHard,
        KishiReinforceEvery = 5,
    };

    // チュートリアル（TutorialDirector）。Tutorial のほかは Versus と同じ決まりにする（勝敗・千日手・敵陣への打ち込みの禁止だけがない）
    public static readonly GameModeDef Tutorial = new GameModeDef
    {
        Id = "tutorial",
        Name = "チュートリアル",
        Tutorial = true,
        TranscendentUnlockedFromStart = true,
        KingAttackCooldownSec = 0.5f,
        PlayerPlacesForgedPieces = true,
        AllyPieceIntervalSec = 4f,
        AllyPieceActiveMax = 5,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
    };

    // 討伐任務のチュートリアル（ボス選択から。赤鬼王）。Tutorial のほかは BossRaid と同じ決まりにする（片方を変えたら、もう片方も変える）
    public static readonly GameModeDef TutorialRaid = new GameModeDef
    {
        Id = "tutorialRaid",
        Name = "チュートリアル（討伐任務）",
        Tutorial = true,
        BossSeat = true,
        TranscendentUnlockedFromStart = true,
        TimeStopLimitsMoves = false,
        MinionsGiveEnergy = true,
        KingAttackCooldownSec = 0.5f,
        PlayerPlacesForgedPieces = true,
        AllyPieceIntervalSec = 4f,
        AllyPieceActiveMax = 5,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
    };

    // 棋士戦のチュートリアル（ボス選択から）。Tutorial のほかは ShogiRaid（NORMAL）と同じ決まりにする
    public static readonly GameModeDef TutorialShogiRaid = new GameModeDef
    {
        Id = "tutorialShogiRaid",
        Name = "チュートリアル（棋士戦）",
        Tutorial = true,
        ShogiBoss = true,
        TranscendentUnlockedFromStart = true,
        PlayerTurnEnergy = 3,
        FullCaptureEnergy = true,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
        KingShieldCooldown = 3,
        KishiLevel = KishiLevels.Normal,
    };

    // 棋士戦の自由練習の HARD。Tutorial のほかは ShogiRaidHard と同じ決まりにする
    public static readonly GameModeDef TutorialShogiRaidHard = new GameModeDef
    {
        Id = "tutorialShogiRaidHard",
        Name = "自由練習（棋士戦・HARD）",
        Tutorial = true,
        ShogiBoss = true,
        TranscendentUnlockedFromStart = true,
        PlayerTurnEnergy = 2,
        FullCaptureEnergy = true,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
        KingShieldCooldown = 3,
        KishiLevel = KishiLevels.Hard,
    };

    // 棋士戦の自由練習の EX-HARD。Tutorial のほかは ShogiRaidExHard と同じ決まりにする
    public static readonly GameModeDef TutorialShogiRaidExHard = new GameModeDef
    {
        Id = "tutorialShogiRaidExHard",
        Name = "自由練習（棋士戦・EX-HARD）",
        Tutorial = true,
        ShogiBoss = true,
        TranscendentUnlockedFromStart = true,
        PlayerTurnEnergy = 1,
        FullCaptureEnergy = true,
        RestrictsMagic = true,
        MagicTargetsKingOnly = true,
        KingShieldCooldown = 3,
        KishiLevel = KishiLevels.ExHard,
        KishiReinforceEvery = 5,
    };

    public static readonly IReadOnlyList<GameModeDef> All = new List<GameModeDef>
    {
        Versus, VersusOld, BossRaid, ShogiRaid, ShogiRaidHard, ShogiRaidExHard, Tutorial, TutorialRaid, TutorialShogiRaid, TutorialShogiRaidHard, TutorialShogiRaidExHard,
    };

    // 棋士戦のチュートリアル・自由練習の難易度のモード
    public static GameModeDef TutorialShogiRaidOf(int level)
    {
        switch (KishiLevels.Clamp(level))
        {
            case KishiLevels.Hard: return TutorialShogiRaidHard;
            case KishiLevels.ExHard: return TutorialShogiRaidExHard;
            default: return TutorialShogiRaid;
        }
    }

    // 棋士戦の難易度のモード（KishiLevels。範囲の外は NORMAL）
    public static GameModeDef ShogiRaidOf(int level)
    {
        switch (KishiLevels.Clamp(level))
        {
            case KishiLevels.Hard: return ShogiRaidHard;
            case KishiLevels.ExHard: return ShogiRaidExHard;
            default: return ShogiRaid;
        }
    }

    // Id が棋士戦（どの難易度でも）のモードか
    public static bool IsShogiRaidId(string id) => !string.IsNullOrEmpty(id) && ById(id).ShogiBoss;

    // Id からモードを引く（なければ基本対戦）
    public static GameModeDef ById(string id)
    {
        foreach (GameModeDef m in All)
        {
            if (m.Id == id) return m;
        }
        return Versus;
    }
}

// 棋士戦の難易度（GameModeDef.KishiLevel・MatchSetup.KishiLevel）
public static class KishiLevels
{
    public const int Normal = 0;
    public const int Hard = 1;
    public const int ExHard = 2;
    public const int Count = 3;

    public static int Clamp(int level) => level < Normal ? Normal : level > ExHard ? ExHard : level;

    // 画面に出す名前
    public static string Label(int level)
    {
        switch (Clamp(level))
        {
            case Hard: return "HARD";
            case ExHard: return "EX-HARD";
            default: return "NORMAL";
        }
    }

    // 難易度ごとの違い（1 行ずつ。ルール説明に使う）
    public static string[] Lines(int level)
    {
        switch (Clamp(level))
        {
            case Hard:
                return new[] { "棋士がじっくり考え、盾を張り直す手も読んでくる", "手番のエナジーは +2", "錬成はできない" };
            case ExHard:
                return new[] { "棋士の考えは最大", "手番のエナジーは +1 だけ", "5 ターンごとに棋士が持ち駒を打つ" };
            default:
                return new[] { "棋士はこちらの魔法を知らない", "手番のエナジーは +3", "錬成も使える" };
        }
    }
}

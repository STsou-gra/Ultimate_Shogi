using System.Collections.Generic;

// ボスの定義（Prototype の src/defs/bosses/・src/defs/bossAttacks/）。数値は Prototype と同じ。
// BossDefs.All に足すと、ボス選択の画面（BossSelectView）に並ぶ（一番右に「coming soon！」のカード）。
// ボスの動き（AI・攻撃の範囲・手下）は Match/BossEngine.cs、プレイヤーの攻撃のダメージは Match/RaidRules.cs。
//
// 座標は GamePiece と同じ（x = 段：先手の前進方向が +x、y = 筋）。Prototype（x = 筋・y = 段。先手は下）とは
// 「Unity の x = 8 − Prototype の y、Unity の y = Prototype の x」。ボスは StartX・StartY を「段・筋のいちばん小さいマス」として H × W マスを占める
public class BossAttackEntry
{
    public string Id;        // BossAttacks の Id
    public int Weight;       // 重み付きの抽選の重み
    public bool NoRepeat;    // 2 回続けない
    public bool NeedsPrey;   // 今の位置で範囲にプレイヤーの駒が 1 枚もいなければ、抽選から外す（飛竜のしっぽ：空の上で空振りし続けないように）
}

// ボスの席の初期配置の駒（Prototype のボスの定義の enemies。大将軍の陣）
public class BossEnemy
{
    public PieceType Type;
    public int X;   // 段
    public int Y;   // 筋

    public BossEnemy(PieceType type, int x, int y)
    {
        Type = type;
        X = x;
        Y = y;
    }
}

public class BossDef
{
    public string Id;
    public string Name;
    public string Title;
    public string Description;
    public string RulesetId = "kassen";  // 戦闘型（討伐任務のボスは合戦将棋型）
    public int W = 3;                    // 幅（筋の方向のマス数）
    public int H = 3;                    // 奥行き（段の方向のマス数）
    public int StartX;                   // 開始位置（占めるマスのうち、段のいちばん小さいマス）
    public int StartY;                   // 開始位置（占めるマスのうち、筋のいちばん小さいマス）
    public int Hp;                       // HP（0 になったら討伐成功）
    public float CooldownSec;            // 行動ペース（前の行動が終わってから次の攻撃を選ぶまでの秒数）
    public BossAttackEntry[] Attacks = new BossAttackEntry[0];
    public int KingMaxHits = 3;          // 王将がボスの攻撃を受けて、この回数目で負け（赤鬼王：2 回まで耐え、3 回目でゲームオーバー）
    public int CostLimit;                // 編成のチームコストの上限
    public int ForgeSlots;               // 版 21 までの棋譜の、錬成駒の編成の数（今は RaidRules.ForgePickMax 種まで自由）
    public uint Color = 0xd32f2f;        // 表示の色（0xRRGGBB）
    public bool Implemented = true;      // false のボスは、ボス選択の画面に並ぶが選べない（まだ移植していないボス）

    // 本将棋型のボス（棋士）か：盤上の 3×3 のボスではなく、後手の席でふつうの将棋を指す相手（GameModes.ShogiRaid）。
    // 編成（駒の配置・錬成駒）はなく、プレイヤーは王将 1 枚と魔法だけで戦う。W・H・Hp・攻撃・CostLimit・ForgeSlots は使わない
    public bool IsShogiBoss;
    // 本将棋型のボスが 1 手に考える時間（ミリ秒。Cpu/KishiSearch.cs）
    public double ThinkMs = 2500;

    // 要塞（アドベンチャー形式のボス）か：回廊の階層を 1 つずつ進み、最後の階層で盤上のボス（大魔王）と戦う（Match/FortressEngine.cs）。
    // プレイヤーは王将 1 枚で始まり、使える力（持ち駒・錬成・魔法）は階層を進むと増える。初期配置は選ばない（錬成駒と魔法だけ編成する）
    public bool IsFortress;
    // 専用のエンジンで動く要塞（月面要塞 ＝ EX-HARD・天空要塞 ＝ HARD）か：階層の中身が要塞（NORMAL）と違い、魔法と錬成をはじめから使える（Match/MoonFortressEngine.cs。IsFortress も true）
    public bool IsMoon;
    // そのうち、天空要塞か（階層の中身は Match/SkyFortressEngine.cs。IsMoon も true）
    public bool IsSkyFort;
    // 月面要塞・天空要塞の途中の階層で、盤の上のボスになるもの（動力源・守護プログラム・巨天使・番人）か。HP が 0 になっても討伐成功にはならず、次の階層への出口が開く
    public bool IsMoonBody;
    // 動かないボスか（動力源・宙に浮く守護プログラム）：ブラックホールに引き寄せられない
    public bool Anchored;
    // 宙に浮いているボスか（飛竜・動力源・守護プログラム・巨天使）：落とし穴にはまらない
    public bool Floats => HasSky || Anchored || this == BossDefs.SkyGiant;
    // 棋譜のハッシュに入れる Id（空なら Id のまま。棋譜の版 14 までの月面要塞・版 17 までの天空要塞・版 18 までの赤鬼王と大将軍の HARD・EX-HARD：BossDefs.ForKifu）
    public string HashId;
    // 盤上のボスで、プレイヤーが王将 1 枚で始まるか（飛竜）。初期配置は選ばず、錬成駒と魔法だけ編成する。錬成は対局の始めから使える
    public bool KingOnlyStart;
    // 初期配置を選ばないボスか（要塞・飛竜。編成は RaidRules.KingStartFormation）
    public bool NoPlacement => IsFortress || KingOnlyStart;
    // 盤上のボスの駒の名前（ボスの名前 Name と違うとき。要塞 → 大魔王）。なければ Name
    public string BossName;
    public string PieceName => string.IsNullOrEmpty(BossName) ? Name : BossName;
    // 編成に関係なく、いつも錬成できる駒（要塞：歩・狙撃手。錬成駒の枠は使わない）
    public PieceType[] FixedForgeTypes = new PieceType[0];

    // 難易度のあるボス（棋士のほかの全部）：難易度ごとに別の定義（Id も別。名前・色・攻撃の速さなども別にできる）で、棋譜・局面・ハッシュには難易度ごとの Id が入る。
    // ボス選択のカード（BossDefs.All）・絵・ランキングは、いちばん下の難易度の定義（元のボス。GroupId）でまとめる。
    // 棋士戦の難易度はモードで分かれる（GameModes.ShogiRaidOf）ので、ここは使わない
    public string BaseId;                       // 元のボスの Id（自分が元なら空）
    public int Level;                           // この定義の難易度（KishiLevels：0 = NORMAL・1 = HARD・2 = EX-HARD）
    public string[] LevelIds = new string[0];   // 難易度ごとの定義の Id（NORMAL から順。難易度のないボスは空）
    public string GroupId => string.IsNullOrEmpty(BaseId) ? Id : BaseId;
    // 選べる難易度の数（難易度のないボスは 1）
    public int LevelCount => IsShogiBoss ? KishiLevels.Count : System.Math.Max(1, LevelIds.Length);
    public bool HasLevels => LevelCount > 1;
    // 難易度つきの名前（「飛竜　HARD」「黄鬼王　HARD」。名前は難易度ごとの定義のもの。難易度のないボスは名前だけ）
    public string NameWithLevel(int level) => HasLevels ? $"{BossDefs.OfLevel(this, level).Name}　{KishiLevels.Label(level)}" : Name;

    // 空（飛竜）：この段から先（中立陣地・敵陣）は空で、翼状態でない駒は入れない・通れない・打てない・ワープや押し出しでも入らない。
    // 翼状態の駒（鳥・魔法「翼」の駒）は入れる。ボスには関係しない。空は炎上せず、範囲がすべて空の隕石は激突せずに落ちていく（BoardCells.NeverBurns・FallsIntoSky）。空のない盤は BoardCells.Size
    public int SkyFromX = BoardCells.Size;
    public bool HasSky => SkyFromX < BoardCells.Size;

    // 炎の息を吐き続ける秒数（飛竜。難易度で変わる。吐き終わったあと、範囲のマスが同じ秒数だけ炎上する）
    public float BreathSec;

    // 稲妻のオーラの色（0 = なし）。最高難易度（EX-HARD）の飛竜・黒鬼王・大将軍がまとう。見た目だけ（Effect/BossAura.cs）
    public uint AuraColor;

    // 要塞の舞台の色（0 = なし：木の盤と暗い奈落のまま）。奈落を StageVoidColor で覆い、床に StageColor を薄く重ねる。見た目だけ（FortressView）
    public uint StageColor;
    public uint StageVoidColor;

    // 攻撃の予告の秒数の倍率（難易度で攻撃を速くする。1 = 攻撃の定義のまま。BossDefs.TelegraphRates）。照準が固まる時刻（LockSecBefore）にも同じ倍率をかける
    public float TelegraphRate = 1f;
    public float OldTelegraphRate = 1f;  // 棋譜の版 10 までの倍率（照準が固まる時刻にはかけない）
    // 攻撃 atk の予告の秒数（天空王の進撃・跳躍・斬り払いは、ほかの技と同じ SkyRules.AttackSec）・着弾の何秒前に照準が固まるか。old なら版 10 までの棋譜の決まり（MatchPolicy.OldBossTelegraph）
    public float TelegraphOf(BossAttackDef atk, bool old = false) =>
        atk.IsMoon ? atk.TelegraphSec : IsSkyFort ? SkyRules.AttackSec : old ? (atk.OldTelegraphSec > 0f ? atk.OldTelegraphSec : atk.TelegraphSec) * OldTelegraphRate : atk.TelegraphSec * TelegraphRate;
    public float LockSecOf(BossAttackDef atk, bool old = false) => old ? atk.LockSecBefore : atk.LockSecBefore * TelegraphRate;

    // 小赤鬼の呼び名（黄鬼王は小黄鬼・黒鬼王は小黒鬼。空なら小赤鬼のまま）。駒の種類は同じで、表示だけ変える
    public string KooniName;
    // 攻撃・手下の名前や説明 text を、このボスの呼び名に直す（「小赤鬼号令」→「小黄鬼号令」）
    public string TextOf(string text) => string.IsNullOrEmpty(KooniName) || text == null ? text : text.Replace("小赤鬼", KooniName);

    // 続く行動 atk の秒数（炎の息はボスごと。それ以外は攻撃の定義のまま）
    public float DurationOf(BossAttackDef atk) => atk.IsBreath && BreathSec > 0f ? BreathSec : atk.DurationSec;

    // 向きを固定する（Prototype の fixedFacing。動かない・向きを変えないボス：大将軍はいつもプレイヤー側）。false なら攻撃を選ぶたびに王将の方を向く
    public bool HasFixedFacing;
    public int FixedFacingX = -1;        // 固定する向き（段の方向。-1 = プレイヤー側）
    public int FixedFacingY;             // 固定する向き（筋の方向）

    // ボスの席の初期配置の駒（Prototype の enemies。この順に置く：乱数を引く順・手下を動かす順になる）
    public BossEnemy[] Enemies = new BossEnemy[0];

    // 勝ちの条件（Prototype の clearRule.requireNoMinions）：HP 0 に加えて、この種類の手下が盤上に 1 体もいないこと。
    // 空でなければ、ボスの HP が 0 になったあとも手下は動き続ける（ボスの攻撃は止まる・ボスのマスは空く）
    public PieceType[] ClearRequireNoMinions = new PieceType[0];

    public bool MinionsOutliveBoss => ClearRequireNoMinions != null && ClearRequireNoMinions.Length > 0;

    public bool IsRequiredMinion(PieceType type)
    {
        return ClearRequireNoMinions != null && System.Array.IndexOf(ClearRequireNoMinions, type) >= 0;
    }

    // ダメージの倍率（Prototype の damageTaken。なければ 1）。0 以下なら効かない
    public System.Func<BossHit, float> DamageRate;

    // 味方の CPU が動かす駒（王将以外）をボスのマスへ動かして攻撃したときの、ダメージの上限（0 = 上限なし。駒ごとの値のまま）。
    // 味方の CPU の駒だけでボスが倒れるのを防ぐ。王将の体当たり・魔法・必殺技・爆発・狙撃は変えない（Unity 版だけの規則）
    public int AllyPieceDamageCap;

    // 攻撃の選び方を上書きする（任意。引数はボスの状態と対局の時間。攻撃の Id を返す。例：HP が半分を切ったら変える・テストで攻撃を固定する）。
    // なければ Attacks の重み付きの抽選（対局の乱数。Prototype の chooseAttack）
    public System.Func<BossState, int, string> ChooseAttack;
}

// ボスの攻撃の定義（Prototype の src/defs/bossAttacks/*.js のうち、数値と表示の文言。範囲と当たり方は BossEngine）
public class BossAttackDef
{
    public string Id;
    public string Name;
    public string Summary;        // 短い説明（今は画面に出していない）
    public string Description;
    public float TelegraphSec;    // 予告の秒数（範囲は予告を始めた時点で確定し、そのあと基本は動かない。0 なら予告なしですぐ始める：守備）
    public float OldTelegraphSec; // 棋譜の版 10 までの予告の秒数（0 なら TelegraphSec と同じ）
    public string TelegraphText;  // 範囲を出さない予告の文言（暴れ回り。範囲を出す攻撃は null）
    public float DurationSec;     // 続く行動（暴れ回り・守備）の秒数（一発の攻撃は 0）
    public float StepSec;         // 続く行動：1 歩の間隔（次の行き先はこの秒数だけ前に表示する）
    public float RestSec;         // 続く行動のあとの休憩の秒数（休憩の間は行動ペースを数えない）
    public uint Color = 0xff5252;
    public bool Retarget;         // 予告の間、照準が駒を追う（弓。Prototype の retarget）。期限の LockSecBefore 秒前に固まる
    public float LockSecBefore;   // 照準が固まるのは着弾の何秒前か
    public bool Invulnerable;     // 続く行動の間、ボスはダメージを受けない（守備。BossEngine.Damage の 1 か所で止める）
    public bool Harmless;         // 駒に攻撃を当てない行動（出陣命令。予告を青で光らせる。Prototype の telegraphColor）

    public bool IsBreath;         // 続く行動の間、予告した範囲（ai.cells）に当たり判定が出続け、終わると範囲が炎上する（炎の息）

    public bool IsMoon;           // 月面要塞・天空要塞だけの攻撃（範囲・当て方は MoonFortressEngine・SkyFortressEngine。予告の秒数は難易度の倍率をかけずに、そのまま使う）
    public bool NoEmbers;         // IsBreath の攻撃で、終わっても範囲が炎上しない（月王のレーザー・巨天使のめった斬り）
    public bool StripsWing;       // IsBreath の攻撃で、受けた駒が魔法「翼」の翼状態を失う（巨天使のめった斬り）

    public bool IsLasting => DurationSec > 0f;
}

public static class BossAttacks
{
    // ランダムに選ぶ行き先・範囲（突進・進撃・暴れ回り・炎の息・薙ぎ払いの側）の狙いやすさ：候補の重みは 1 ＋ 範囲にいるプレイヤーの駒 1 枚ごとの値
    // （BossEngine.AimWeight）。大きくすると駒・王将を狙いやすくなる。両方 0 なら駒を見ない。変えると保存した棋譜の再生がずれる（棋譜の版を上げる）
    public const int AimPieceWeight = 3;
    public const int AimKingWeight = 6;

    // 薙ぎ払い：ボスに接する 1 列に 5 マス（ボスの幅 3 ＋左右 1 マスずつ。盤の外は切る）。
    // 薙ぎ払う側は予告の始めに重み付きの抽選で決める（正面 4・右 1・左 1・裏 1。範囲が 1 マスもない側は抽選から外す。プレイヤーの駒がいる側は重みが増える）
    public static readonly BossAttackDef Sweep = new BossAttackDef
    {
        Id = "sweep", Name = "薙ぎ払い", Summary = "前方5×1（ときどき左右・裏側）",
        Description = "前方 5×1 マスを金棒で薙ぎ払う。ときどき右側・左側（1×5）や裏側（5×1）を薙ぎ払う。",
        TelegraphSec = 3f, OldTelegraphSec = 5f, Color = 0xff5252,
    };
    // 薙ぎ払いの側ごとの重み（正面・右・左・裏の順。Prototype の sweep.js の sides）。テストで書き換えられるように配列で持つ
    public static int[] SweepSideWeights = { 4, 1, 1, 1 };

    // ぶっ叩き：正面の中央の筋に奥行き 3 マス
    public static readonly BossAttackDef Smash = new BossAttackDef
    {
        Id = "smash", Name = "ぶっ叩き", Summary = "正面1×3に叩きつける",
        Description = "正面 1×3 マスに金棒を叩きつける。",
        TelegraphSec = 3f, OldTelegraphSec = 5f, Color = 0xff6d00,
    };
    public const int SmashDepth = 3;

    // 回転薙ぎ払い：周り（正面 5×1・裏側 5×1・右側 1×5・左側 1×5。3×3 のボスなら周りの 16 マス）
    public static readonly BossAttackDef Spin = new BossAttackDef
    {
        Id = "spin", Name = "回転薙ぎ払い", Summary = "周り（前後5×1・左右1×5）",
        Description = "金棒を振り回し、周り（正面・裏側 5×1、右側・左側 1×5）をまとめて薙ぎ払う。",
        TelegraphSec = 3f, OldTelegraphSec = 5f, Color = 0xff1744,
    };

    // 小赤鬼号令：予告 3 秒のあと、1一・1二・1三・9一・9二・9三に小赤鬼を呼び出す（盤上は SummonMax 体まで）
    public static readonly BossAttackDef Summon = new BossAttackDef
    {
        Id = "summon", Name = "小赤鬼号令", Summary = "1一〜1三・9一〜9三に小赤鬼",
        Description = "1一〜1三・9一〜9三に小赤鬼を呼び出す。小赤鬼は 3 秒ごとに周りへ 1 マス動き、踏んだ駒を倒す。",
        TelegraphSec = 3f, OldTelegraphSec = 4f, Color = 0xff7043,
    };
    // 呼び出すマス（1一・1二・1三・9一・9二・9三の順。Prototype の (8,0)(8,1)(8,2)(0,0)(0,1)(0,2) を Unity の座標に直したもの）
    public static readonly MatchSquare[] SummonSquares =
    {
        new MatchSquare(8, 8), new MatchSquare(7, 8), new MatchSquare(6, 8),
        new MatchSquare(8, 0), new MatchSquare(7, 0), new MatchSquare(6, 0),
    };
    public const PieceType SummonPiece = PieceType.Kooni;
    public static int SummonMax = 12;

    // 暴れ回り：予告 3 秒（範囲は出さず、ボスが赤く光る）→ 10 秒間、1 秒ごとに 8 方向のどれか（駒を踏む方向ほど選ばれやすい）へ 1 マス動く → 5 秒休む
    public static readonly BossAttackDef Rampage = new BossAttackDef
    {
        Id = "rampage", Name = "暴れ回り", Summary = "盤上を暴れ回り、駒を踏む",
        Description = "盤上を暴れ回り、踏みつけた駒を蹴散らす。",
        TelegraphSec = 3f, OldTelegraphSec = 5f, TelegraphText = "暴れ回り！", DurationSec = 10f, StepSec = 1f, RestSec = 5f, Color = 0xd50000,
    };

    // ---- 大将軍の攻撃（Prototype の bow.js・greatsword.js・guard.js・deploy.js）

    // 弓：プレイヤーの駒（王将も含む）を 1 枚ランダムに選び、予告の間その駒を照準で追う。着弾の 2 秒前（難易度で短くなる）に照準が固まり、
    // 予告が終わると照準のマス 1 つを射抜く。追っていた駒が途中で消えたら、残っている駒からまた選ぶ（対局の乱数）
    public static readonly BossAttackDef Bow = new BossAttackDef
    {
        Id = "bow", Name = "弓", Summary = "駒を狙い撃つ（直前に照準が止まる）",
        Description = "プレイヤーの駒を1枚選んで照準で追い、予告が終わると照準のマス1つを射抜く。照準は着弾の少し前に赤く固まる（そこから逃げれば当たらない）。",
        TelegraphSec = 5f, Retarget = true, LockSecBefore = 2f, Color = 0xffca28,
    };

    // 大剣斬り：正面に接する 横（ボスの幅 ＋ 左右 1 マス）× 奥行き GreatswordDepth マス
    public static readonly BossAttackDef Greatsword = new BossAttackDef
    {
        Id = "greatsword", Name = "大剣斬り", Summary = "正面5×2を斬る",
        Description = "大剣を振り下ろし、正面に接する横5×奥行き2マスを斬る。",
        TelegraphSec = 3f, Color = 0x90caf9,
    };
    public const int GreatswordDepth = 2;

    // 守備：予告なしですぐ構え、5 秒のあいだ、ボスはどの攻撃を受けても 0 ダメージ（攻撃した駒が跳ね返るのは今までどおり）。休憩なし。防壁・兵は守らない
    public static readonly BossAttackDef Guard = new BossAttackDef
    {
        Id = "guard", Name = "守備", Summary = "5秒間、ボスへのダメージが0",
        Description = "大剣を地に突き立てて守りを固める。5秒間、ボスへの攻撃はすべて0ダメージになる（防壁・兵は守らない）。",
        TelegraphSec = 0f, DurationSec = 5f, RestSec = 0f, Invulnerable = true, Color = 0x4fc3f7,
    };

    // 出陣命令：ボスの正面に接する 1 列（盤の端から端まで）の空いたマスに、軍歩兵を置く。予告では列全体を光らせ、
    // 置けるかどうか（駒・ボス・破壊マス・壁がないか）は予告が終わって実行するときに判定する。駒に攻撃は当てない
    public static readonly BossAttackDef Deploy = new BossAttackDef
    {
        Id = "deploy", Name = "出陣命令", Summary = "四段の空きマスに軍歩兵を出す",
        Description = "正面の1列（四段の9マス）の空いたマスに軍歩兵を出す。駒がいるマスには出さない。",
        TelegraphSec = 2f, Harmless = true, Color = 0x7986cb,
    };
    public const PieceType DeployPiece = PieceType.GunFu;

    // ---- 大魔王（要塞の第 5 階層のボス）の攻撃

    // 進撃：周り 8 方向のうち立てる方向を 1 つ選び（駒を踏む方向ほど選ばれやすい）、予告のあとその方向へ 1 マス進む（踏まれた駒は攻撃を受け、生き残った駒は押し出される）。
    // 予告の範囲は、進んだあとに新しく踏むマス
    public static readonly BossAttackDef MaouStep = new BossAttackDef
    {
        Id = "maouStep", Name = "進撃", Summary = "8方向のどこかへ1マス進む（踏まれた駒は攻撃を受ける）",
        Description = "8 方向のどれかへ 1 マス進み、踏みつけた駒を蹴散らす（王将は被弾して押し出される）。進む先は予告の間、赤く光る。",
        TelegraphSec = 2.5f, Color = 0xff9100,
    };

    // 跳躍：王将のいるマスを中心に着地点（3×3）を決め、予告の 3 秒間ずっと表示する。予告が終わると着地し、着地点の駒は踏まれて攻撃を受ける。
    // 生き残った駒（王将など）は着地点の外へはじき飛ばされる（ノックバック）
    public static readonly BossAttackDef MaouJump = new BossAttackDef
    {
        Id = "maouJump", Name = "跳躍", Summary = "王将のいた場所へ跳んで踏みつける（3×3）",
        Description = "王将のいた場所を狙って跳び上がり、着地して 3×3 マスを踏みつける。着地点は予告の間ずっと表示される。踏まれた王将は被弾し、外へはじき飛ばされる。",
        TelegraphSec = 3f, Color = 0xd500f9,
    };

    // 斬り払い：王将の方を向き、正面に接する 横 3（ボスの幅）× 縦 1 か、正面の中央の筋の 縦 MaouSlashDepth × 横 1 を斬る（どちらかを予告の始めにランダムで選ぶ）
    public static readonly BossAttackDef MaouSlash = new BossAttackDef
    {
        Id = "maouSlash", Name = "斬り払い", Summary = "正面の 横3×縦1 か 縦3×横1 を斬る",
        Description = "剣で正面を斬り払う。正面に接する横 3 マス × 縦 1 マスか、正面の中央の縦 3 マス × 横 1 マスのどちらか。範囲は予告の間ずっと表示される。",
        TelegraphSec = 2f, Color = 0xff1744,
    };
    public const int MaouSlashDepth = 3;

    // ---- 飛竜の攻撃

    // 突進：盤の中の立てる位置（今いるところは除く）から行き先を 1 つ選び（駒に当たる行き先ほど選ばれやすい）、予告のあとそこへまっすぐ突っ込んで移動する。
    // 当たるのは、行き先の 3×3 と、そこまでに体（3×3）が通るマスすべて（BossEngine.DashCells）。行き先で生き残った駒は外へはじき飛ばし
    // （跳躍と同じ）、通り道で生き残った駒は進む向きの横へはじき飛ばす（BossEngine.KnockAside）。棋譜の版 8 までは行き先の 3×3 だけ（MatchPolicy.DashHitsLandingOnly）
    public static readonly BossAttackDef HiryuDash = new BossAttackDef
    {
        Id = "hiryuDash", Name = "突進", Summary = "駒を狙って突っ込み、通り道も攻撃",
        Description = "盤のどこか（3×3）へ、駒や王将のいるところを優先して狙いを定め、まっすぐ突っ込んで移動する。行き先だけでなく、通り道のマスすべてに当たる。範囲は予告の間ずっと表示される。ぶつかった王将は被弾し、外へはじき飛ばされる。",
        TelegraphSec = 3f, Color = 0xff9100,
    };

    // 炎の息：飛竜を起点に、横 BreathWidth × 縦 BreathDepth マス（盤の外は切る）をまっすぐか斜め（左右）に焼く。段の方向は王将のいる側。
    // 吐いている間（BossDef.BreathSec 秒）は範囲に当たり判定が出続け、同じ駒には BreathHitSec 秒に 1 回当たる。
    // 吐き終わると、範囲のマス（空を除く）が吐いた時間と同じ秒数だけ炎上する。DurationSec は BreathSec のないボスのときの値
    public static readonly BossAttackDef HiryuBreath = new BossAttackDef
    {
        Id = "hiryuBreath", Name = "炎の息", Summary = "縦か斜めに3×9の炎。終わると炎上マス",
        Description = "横 3 × 縦 9 マスの炎を、まっすぐか斜めに吐き続ける。吐いている間は範囲に入った駒にも当たり、吐き終わると範囲の地上のマスが同じ秒数だけ炎上する（空は炎上しない）。",
        TelegraphSec = 3f, DurationSec = 3f, IsBreath = true, Color = 0xff3d00,
    };
    public const int BreathWidth = 3;
    public const int BreathDepth = 9;
    public const float BreathHitSec = 1f;

    // 飛竜のしっぽ：王将の方を向き、正面に接する 横 3（ボスの幅）× 縦 1 を薙ぎ払う
    public static readonly BossAttackDef HiryuTail = new BossAttackDef
    {
        Id = "hiryuTail", Name = "飛竜のしっぽ", Summary = "正面の横3×縦1を薙ぎ払う",
        Description = "しっぽで正面に接する横 3 マス × 縦 1 マスを薙ぎ払う。",
        TelegraphSec = 2f, Color = 0xff1744,
    };

    // ---- 月王（月面要塞の第 5 階層）の攻撃。進撃・跳躍・斬り払いに加えて使う

    // ビット：体から 1×1 のビットを 1〜4 体呼び出す。ビットは MoonRules.KingBit～ の間隔で、その時に狙ったマスを撃つ（狙ったあとは動かない）
    public static readonly BossAttackDef MoonBits = new BossAttackDef
    {
        Id = "moonBits", Name = "ビット射出", Summary = "1〜4体のビットが1秒ごとに狙い撃つ",
        Description = "体から 1×1 マスのビットを 1〜4 体呼び出す。ビットは 1 秒ごとに駒 1 枚のいるマスを狙い、1 秒後に撃ち抜く。照準は狙ったマスから動かないので、すぐ離れれば当たらない。ビットは攻撃すれば壊せる。",
        TelegraphSec = 1f, IsMoon = true, Harmless = true, Color = 0x26e0d0,
    };

    // レーザー：破壊砲と同じ 3×9（縦）か、横の 9×3。範囲が出てから 3 秒後に放ち、5 秒間 当たり判定が出続ける。マスは壊さない
    public static readonly BossAttackDef MoonLaser = new BossAttackDef
    {
        Id = "moonLaser", Name = "月光砲", Summary = "縦3×9か横9×3に5秒間のレーザー",
        Description = "王将のいるあたりの縦 3 筋、または横 3 段をまるごと焼くレーザー。範囲が光ってから 3 秒後に放たれ、5 秒間続く。その間に範囲へ入っても当たる。マスは壊れない。",
        TelegraphSec = 3f, DurationSec = 5f, IsMoon = true, IsBreath = true, NoEmbers = true, Color = 0x18ffff,
    };

    // バリア：予告なしで張り、すぐ次の行動へ移る。10 秒たつか、合わせて 20 ダメージを受けると消える
    public static readonly BossAttackDef MoonBarrier = new BossAttackDef
    {
        Id = "moonBarrier", Name = "月光障壁", Summary = "20ダメージか10秒で消えるバリア",
        Description = "体をバリアで包み、すぐ次の行動に移る。バリアは 10 秒たつか、合わせて 20 ダメージを与えると消える。それまでは月王の HP は減らない。",
        TelegraphSec = 0f, IsMoon = true, Harmless = true, Color = 0x4fc3f7,
    };

    // ボス駒の錬成：錬成駒のボスの駒と同じ性能の、ホログラムの幻影（3×3・HP 5）を 1 体呼び出す（盤上に 1 体まで）
    public static readonly BossAttackDef MoonForge = new BossAttackDef
    {
        Id = "moonForge", Name = "幻影錬成", Summary = "ボスの駒の幻影（3×3・HP5）を呼び出す",
        Description = "赤鬼王・大将軍・大魔王・飛竜のどれかの幻影（3×3 マス・HP 5）を錬成する。動きと追撃は、こちらが錬成するボスの駒と同じ。盤上に 1 体まで。",
        TelegraphSec = 2f, IsMoon = true, Harmless = true, Color = 0x7c4dff,
    };

    // ---- 守護プログラム（月面要塞の第 3 階層）の攻撃

    public static readonly BossAttackDef MoonRay = new BossAttackDef
    {
        Id = "moonRay", Name = "細光線", Summary = "王将へ向けた幅1マスのレーザー",
        Description = "中央から王将のいる方へ、幅 1 マスの細長いレーザーを放つ。床の動きを先読みして狙ってくる。HP が半分を切ると 2 本になる。",
        TelegraphSec = 1.6f, IsMoon = true, Color = 0x18ffff,
    };
    public static readonly BossAttackDef MoonCharge = new BossAttackDef
    {
        Id = "moonCharge", Name = "突進", Summary = "床に突っ込んで、中央へ戻る",
        Description = "回る床の先へ突っ込み、通り道と着地したマスを攻撃して中央へ戻る。床の 3 マス以上は必ず空くので、光っていないマスへ逃げる。",
        TelegraphSec = 2.5f, IsMoon = true, Color = 0xff9100,
    };

    // ---- 番人（月面要塞の第 4 階層）の攻撃

    public static readonly BossAttackDef MoonSword = new BossAttackDef
    {
        Id = "moonSword", Name = "剣", Summary = "向いた側の3マスを斬る", Description = "魔法「剣」と同じ、向いた側の 3 マスを斬る。",
        TelegraphSec = 0.8f, IsMoon = true, Color = 0xff5252,
    };
    public static readonly BossAttackDef MoonLongSword = new BossAttackDef
    {
        Id = "moonLongSword", Name = "縦斬り", Summary = "向いた側のまっすぐ3マスを斬る", Description = "向いた側へまっすぐ 3 マスを斬る。",
        TelegraphSec = 0.8f, IsMoon = true, Color = 0xff5252,
    };
    // 盾を構えている間はダメージを受けず、終わるとすぐシールドバッシュ
    public static readonly BossAttackDef MoonGuard = new BossAttackDef
    {
        Id = "moonGuard", Name = "盾", Summary = "1.5秒間 無敵。続けてシールドバッシュ", Description = "盾を構え、1.5 秒間ダメージを受けない。構えを解くと、すぐにシールドバッシュで突っ込んでくる。",
        TelegraphSec = 0f, DurationSec = 1.5f, IsMoon = true, Invulnerable = true, Color = 0x4fc3f7,
    };
    public static readonly BossAttackDef MoonBash = new BossAttackDef
    {
        Id = "moonBash", Name = "シールドバッシュ", Summary = "盾ごと3マス突っ込む", Description = "盾を構えたまま、まっすぐ 3 マス突っ込む。当たった王将は突き飛ばされる。",
        TelegraphSec = 0.7f, IsMoon = true, Color = 0xff9100,
    };
    public static readonly BossAttackDef MoonPhalanx = new BossAttackDef
    {
        Id = "moonPhalanx", Name = "ファランクス", Summary = "槍を構え、近づいた駒を突き続ける", Description = "槍衾を構え、王将のいる側のまっすぐ 3 マスを 5 回続けて突く。",
        TelegraphSec = 0.6f, DurationSec = 4.6f, IsMoon = true, Color = 0xffab40,
    };
    public static readonly BossAttackDef MoonWall = new BossAttackDef
    {
        Id = "moonWall", Name = "壁", Summary = "前の3マスに壁を建てる", Description = "魔法「壁」と同じ、前の 3 マスに壁を建てて道をふさぐ。壁は攻撃すれば崩せる。",
        TelegraphSec = 0.5f, IsMoon = true, Harmless = true, Color = 0x80cbc4,
    };
    public static readonly BossAttackDef MoonWarp = new BossAttackDef
    {
        Id = "moonWarp", Name = "ワープ", Summary = "王将のそばへ飛び、すぐ斬りかかる", Description = "魔法「ワープ」のように王将の近くのマスへ瞬間移動し、続けて斬りかかる。",
        TelegraphSec = 0.6f, IsMoon = true, Harmless = true, Color = 0x7c4dff,
    };
    public static readonly BossAttackDef MoonFlash = new BossAttackDef
    {
        Id = "moonFlash", Name = "飛翔一閃", Summary = "飛び立って1列を5回一閃する", Description = "盤の上へ飛び立ち、1 段（1×9）か 1 筋（9×1）をまるごと 5 回一閃してから戻ってくる。飛んでいる間は攻撃が当たらない。",
        TelegraphSec = 0.6f, DurationSec = 6.6f, IsMoon = true, Harmless = true, Color = 0x18ffff,
    };
    public static readonly BossAttackDef MoonSpin = new BossAttackDef
    {
        Id = "moonSpin", Name = "回転斬り", Summary = "周り8マスを斬る", Description = "その場で回り、周りの 8 マスを斬る。",
        TelegraphSec = 0.8f, IsMoon = true, Color = 0xff1744,
    };
    public static readonly BossAttackDef MoonSpinMove = new BossAttackDef
    {
        Id = "moonSpinMove", Name = "旋回突撃", Summary = "回転斬りしながら王将へ迫る", Description = "回転斬りをしながら、王将の方へ 1 マスずつ 5 回進む。進むたびに周りの 8 マスを斬る。",
        TelegraphSec = 0.7f, DurationSec = 4.2f, IsMoon = true, Color = 0xff1744,
    };
    public static readonly BossAttackDef MoonFire = new BossAttackDef
    {
        Id = "moonFire", Name = "炎の弾", Summary = "着弾した3×3が炎上マスになる", Description = "狙ったマスへ炎の弾を放つ。途中で駒に当たるとそこで着弾し、3×3 マスを攻撃して炎上させる。",
        TelegraphSec = 1f, IsMoon = true, Color = 0xff6d00,
    };
    public static readonly BossAttackDef MoonIce = new BossAttackDef
    {
        Id = "moonIce", Name = "氷の弾", Summary = "着弾した3×3が氷漬けになる", Description = "狙ったマスへ氷の弾を放つ。途中で駒に当たるとそこで着弾し、3×3 マスを氷漬けにする。溶けるまで、その範囲には入れず、中にいた駒は動けない。",
        TelegraphSec = 1f, IsMoon = true, Color = 0x81d4fa,
    };
    public static readonly BossAttackDef MoonBolt = new BossAttackDef
    {
        Id = "moonBolt", Name = "雷の弾", Summary = "着弾した3×3が電流マスになる", Description = "狙ったマスへ雷の弾を放つ。途中で駒に当たるとそこで着弾し、3×3 マスに電流が残る。中にいた駒・入った駒は、しばらくしびれて動けない。",
        TelegraphSec = 1f, IsMoon = true, Color = 0xffee58,
    };

    // ---- 天空要塞（Match/SkyFortressEngine.cs の SkyRules）：巨天使・番人・天空王の攻撃。範囲は体の大きさ（1×1・3×3）で変わる
    public static readonly BossAttackDef SkySword = new BossAttackDef
    {
        Id = "skySword", Name = "剣", Summary = "向いた側を横に斬る", Description = "剣で横に薙ぐ。番人は魔法「剣」と同じ 3 マス、巨天使と天空王は前の 5×2 マス。",
        TelegraphSec = SkyRules.AttackSec, IsMoon = true, Color = 0xff5252,
    };
    public static readonly BossAttackDef SkyLongSword = new BossAttackDef
    {
        Id = "skyLongSword", Name = "縦斬り", Summary = "まっすぐ縦に長く斬る", Description = "剣をまっすぐ振り下ろす。番人は 3 マス、巨天使と天空王は 5 マス先まで届く。",
        TelegraphSec = SkyRules.AttackSec, IsMoon = true, Color = 0xff5252,
    };
    public static readonly BossAttackDef SkyFlurry = new BossAttackDef
    {
        Id = "skyFlurry", Name = "めった斬り", Summary = "前3マスを5秒間斬り刻む。受けると翼を失う",
        Description = "前の 3 マスを 5 秒間斬り刻み続ける。中にいると 1 秒ごとに攻撃を受け、1 回でも受けた駒は翼状態を失う（盾で防いだ 1 回は失わない）。",
        TelegraphSec = SkyRules.AttackSec, DurationSec = SkyRules.FlurrySec, IsMoon = true, IsBreath = true, NoEmbers = true, StripsWing = true, Color = 0xff1744,
    };
    public static readonly BossAttackDef SkyGuard = new BossAttackDef
    {
        Id = "skyGuard", Name = "盾", Summary = "3秒間 無敵。続けてシールドバッシュ", Description = "盾を構え、3 秒間ダメージを受けない。構えを解くと、続けてシールドバッシュの構えに入る。",
        TelegraphSec = 0f, DurationSec = SkyRules.GuardSec, IsMoon = true, Invulnerable = true, Color = 0x4fc3f7,
    };
    public static readonly BossAttackDef SkyBash = new BossAttackDef
    {
        Id = "skyBash", Name = "シールドバッシュ", Summary = "盾ごと3マス突っ込む", Description = "盾を構えたまま、まっすぐ 3 マス突っ込む。当たった王将は突き飛ばされる。",
        TelegraphSec = SkyRules.AttackSec, IsMoon = true, Color = 0xff9100,
    };
    public static readonly BossAttackDef SkyPhalanx = new BossAttackDef
    {
        Id = "skyPhalanx", Name = "ファランクス", Summary = "槍を構え、王将の側を突き続ける", Description = "盾の間から槍を構え、王将のいる側を 4 回続けて突く。番人はまっすぐ 3 マス、巨天使と天空王は前の 3×2 マス。",
        TelegraphSec = SkyRules.AttackSec, DurationSec = 3.9f, IsMoon = true, Color = 0xffab40,
    };
    public static readonly BossAttackDef SkySpin = new BossAttackDef
    {
        Id = "skySpin", Name = "回転斬り", Summary = "周り1マスをすべて斬る", Description = "その場で回り、体のまわりのマスをすべて斬る。",
        TelegraphSec = SkyRules.AttackSec, IsMoon = true, Color = 0xff1744,
    };
    public static readonly BossAttackDef SkySpinMove = new BossAttackDef
    {
        Id = "skySpinMove", Name = "旋回移動", Summary = "回転斬りしながら王将へ迫る", Description = "回転斬りをしながら、王将の方へ 1 マスずつ 4 回進む。進むたびに体のまわりを斬る。",
        TelegraphSec = SkyRules.AttackSec, DurationSec = 5.1f, IsMoon = true, Color = 0xff1744,
    };
    public static readonly BossAttackDef SkyBow = new BossAttackDef
    {
        Id = "skyBow", Name = "弓矢", Summary = "駒を狙い撃つ（3秒前に照準が止まる）", Description = "駒を 1 つ狙って矢を放つ。照準は駒を追い、当たる 3 秒前に止まる。",
        TelegraphSec = SkyRules.BowSec, Retarget = true, LockSecBefore = SkyRules.BowLockSec, IsMoon = true, Color = 0xffd54f,
    };
    public static readonly BossAttackDef SkyFlash = new BossAttackDef
    {
        Id = "skyFlash", Name = "飛翔一閃", Summary = "飛び立って1列を一閃する", Description = "空へ飛び立ち、1 段（1×9）か 1 筋（9×1）をまるごと一閃してから、元の場所へ戻ってくる。飛んでいる間は攻撃が当たらない。",
        TelegraphSec = 0.6f, DurationSec = SkyRules.AttackSec + 0.6f, IsMoon = true, Harmless = true, Color = 0xffd54f,
    };
    public static readonly BossAttackDef SkyFly = new BossAttackDef
    {
        Id = "skyFly", Name = "飛翔", Summary = "5秒間飛び回り、攻撃を受けない", Description = "王将の頭の上を 5 秒間飛び回る。その間は攻撃が当たらない。攻撃はしてこず、別の場所へ降りる。",
        TelegraphSec = 0.6f, DurationSec = SkyRules.FlySec, IsMoon = true, Harmless = true, Color = 0x80d8ff,
    };
    public static readonly BossAttackDef SkySummon = new BossAttackDef
    {
        Id = "skySummon", Name = "小天使召喚", Summary = "小天使を1〜2体 呼び出す", Description = "空の上から小天使を 1〜2 体呼び出す。小天使は 3 秒ごとに駒を狙い、3 秒後にそのマスを撃つ（狙ったあと、照準は動かない）。",
        TelegraphSec = SkyRules.AttackSec, IsMoon = true, Harmless = true, Color = 0x80d8ff,
    };
    public static readonly BossAttackDef SkyForge = new BossAttackDef
    {
        Id = "skyForge", Name = "天使錬成", Summary = "天使駒を1体 錬成する", Description = "弓・狙撃手・戦士・飛車・角行の天使駒のどれかを、体のそばに 1 体錬成する。",
        TelegraphSec = SkyRules.AttackSec, IsMoon = true, Harmless = true, Color = 0xfff176,
    };

    public static readonly IReadOnlyList<BossAttackDef> All = new List<BossAttackDef>
    {
        Sweep, Smash, Rampage, Spin, Summon, Bow, Greatsword, Guard, Deploy, MaouStep, MaouJump, MaouSlash, HiryuDash, HiryuBreath, HiryuTail,
        MoonBits, MoonLaser, MoonBarrier, MoonForge, MoonRay, MoonCharge,
        MoonSword, MoonLongSword, MoonGuard, MoonBash, MoonPhalanx, MoonWall, MoonWarp, MoonFlash, MoonSpin, MoonSpinMove, MoonFire, MoonIce, MoonBolt,
        SkySword, SkyLongSword, SkyFlurry, SkyGuard, SkyBash, SkyPhalanx, SkySpin, SkySpinMove, SkyBow, SkyFlash, SkyFly, SkySummon, SkyForge,
    };

    public static BossAttackDef ById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (BossAttackDef a in All)
        {
            if (a.Id == id) return a;
        }
        return null;
    }

    public const string BurnId = "burn"; // 炎上マス（攻撃の定義はない。討伐任務の王将が入ったとき：BossEngine.BurnKing）
    public const string BlastId = "blast"; // 火薬の爆発（攻撃の定義はない。討伐任務の王将が自分から火薬のマスに入ったとき：BossEngine.BlastKing）

    // ボスの攻撃ではなく、王将が自分から受けたダメージか（炎上・火薬）。盾・カウンターでは防げない
    public static bool IsSelfInflicted(string id) => id == BurnId || id == BlastId;

    public static string NameOf(string id)
    {
        if (id == BurnId) return "炎上";
        if (id == BlastId) return "火薬の爆発";
        BossAttackDef a = ById(id);
        return a != null ? a.Name : "ボスの攻撃";
    }
}

public static class BossDefs
{
    // 難易度（NORMAL・HARD・EX-HARD）ごとの、攻撃の予告の秒数の倍率：3 秒の予告が 3 秒・2 秒・1 秒になる。盤上のボスはどれも同じ
    static readonly float[] TelegraphRates = { 1f, 2f / 3f, 1f / 3f };
    // 棋譜の版 10 までの倍率（飛竜だけは、どの難易度も 1 だった）
    static readonly float[] OldTelegraphRates = { 1f, 0.8f, 0.6f };

    // 赤鬼王（Prototype の src/defs/bosses/akaoni.js）：3×3・HP 100（Prototype は 30）・行動ペース 5 秒・攻撃 5 種。
    // Prototype は人がすべての駒を動かす前提の HP 30。Unity 版は味方の CPU が攻撃し続けるので、HP と味方の駒のダメージを調整している
    // （調整したときは席全体で 1.5 秒ごとに 1 手。今は同時に 5 枚まで、1 枚ずつ約 4 秒ごと。GameModeDef.AllyPieceIntervalSec・AllyPieceActiveMax）
    // 開始位置は盤の奥の中央（Prototype の (3,0)〜(5,2) ＝ Unity の段 6〜8・筋 3〜5）
    // 難易度で名前と色が変わる：NORMAL は赤鬼王・HARD は黄鬼王・EX-HARD は黒鬼王（白い稲妻のオーラ）。
    // 難易度の違いは、見た目・HP（100・200・300）・攻撃の速さ（行動ペース・予告の長さ）。数値は仮（難易度ごとの攻撃は、これから AkaoniOf の Attacks に足す）
    static readonly string[] AkaoniIds = { "akaoni", "akaoniHard", "akaoniExHard" };
    public static readonly BossDef Akaoni = AkaoniOf(KishiLevels.Normal, 100, "赤鬼", "紅蓮の大鬼", 5f, 0xd32f2f);
    public static readonly BossDef AkaoniHard = AkaoniOf(KishiLevels.Hard, 200, "黄鬼", "黄金の大鬼", 3f, 0xf9a825);
    public static readonly BossDef AkaoniExHard = AkaoniOf(KishiLevels.ExHard, 300, "黒鬼", "漆黒の大鬼", 1f, 0x212121, 0xffffff);
    // 棋譜の版 18 までの黄鬼王・黒鬼王（HP 100）。古い棋譜の再生だけに使う
    static readonly BossDef OldAkaoniHard = OldOf(AkaoniOf(KishiLevels.Hard, 100, "黄鬼", "黄金の大鬼", 3f, 0xf9a825));
    static readonly BossDef OldAkaoniExHard = OldOf(AkaoniOf(KishiLevels.ExHard, 100, "黒鬼", "漆黒の大鬼", 1f, 0x212121, 0xffffff));

    // 古い棋譜の再生だけに使う定義にする：Id を分け、棋譜のハッシュと絵には元の Id を使う
    static BossDef OldOf(BossDef d)
    {
        d.HashId = d.Id;
        d.Id += "Old";
        return d;
    }

    static BossDef AkaoniOf(int level, int hp, string oni, string title, float cooldownSec, uint color, uint auraColor = 0)
    {
        return new BossDef
        {
            Id = AkaoniIds[level], BaseId = level == KishiLevels.Normal ? "" : AkaoniIds[0], Level = level, LevelIds = AkaoniIds,
            Name = oni + "王", Title = title, KooniName = "小" + oni,
            Description = $"金棒を振り回す巨大な{oni}の王。周りを薙ぎ払い、叩きつけ、小{oni}を呼び出し、ときに盤上を暴れ回る。",
            W = 3, H = 3, StartX = 6, StartY = 3, Hp = hp, AllyPieceDamageCap = 1,
            CooldownSec = cooldownSec, TelegraphRate = TelegraphRates[level], OldTelegraphRate = OldTelegraphRates[level],
            Attacks = new[]
            {
                new BossAttackEntry { Id = "sweep", Weight = 4 },
                new BossAttackEntry { Id = "smash", Weight = 4 },
                new BossAttackEntry { Id = "spin", Weight = 2 },
                new BossAttackEntry { Id = "summon", Weight = 2, NoRepeat = true },
                new BossAttackEntry { Id = "rampage", Weight = 2, NoRepeat = true },
            },
            KingMaxHits = 3,
            CostLimit = 50, ForgeSlots = 2,
            Color = color, AuraColor = auraColor,
        };
    }

    // 大将軍（Prototype の src/defs/bosses/daishogun.js）：3×3・HP 30・行動ペース 10 秒・攻撃 4 種。動かず、向きはいつもプレイヤー側。
    // 陣（ボスの席の初期配置）：軍銃兵 6 体（一段の 1〜3 筋・7〜9 筋）・防壁 6 枚（その手前の二段）・軍歩兵 9 体（四段）。
    // 勝ちの条件：HP 0 に加えて、軍歩兵・軍銃兵が盤上に 1 体もいないこと（防壁は残っていてよい。大将軍を倒しても兵は動き続ける）。
    // 座標：Prototype の (x, y) は Unity の (8 − y, x)。一段 = 段 8・二段 = 段 7・四段 = 段 5。筋は Prototype の x（6・7・8・0・1・2 の順）
    // 難易度で色が変わる：NORMAL は青・HARD は紫・EX-HARD は黒（紫の稲妻のオーラ）。兵と防壁の色も合わせる。
    // 難易度の違いは、見た目・HP（100・200・300）・攻撃の速さ（行動ペース・予告の長さ）。数値は仮
    static readonly string[] DaishogunIds = { "daishogun", "daishogunHard", "daishogunExHard" };
    public static readonly BossDef Daishogun = DaishogunOf(KishiLevels.Normal, 100, 10f, 0x3949ab);
    public static readonly BossDef DaishogunHard = DaishogunOf(KishiLevels.Hard, 200, 7f, 0x8e24aa);
    public static readonly BossDef DaishogunExHard = DaishogunOf(KishiLevels.ExHard, 300, 4f, 0x212121, 0xb44cff);
    // 棋譜の版 18 までの HARD・EX-HARD の大将軍（HP 100）。古い棋譜の再生だけに使う
    static readonly BossDef OldDaishogunHard = OldOf(DaishogunOf(KishiLevels.Hard, 100, 7f, 0x8e24aa));
    static readonly BossDef OldDaishogunExHard = OldOf(DaishogunOf(KishiLevels.ExHard, 100, 4f, 0x212121, 0xb44cff));

    static BossDef DaishogunOf(int level, int hp, float cooldownSec, uint color, uint auraColor = 0)
    {
        return new BossDef
        {
            Id = DaishogunIds[level], BaseId = level == KishiLevels.Normal ? "" : DaishogunIds[0], Level = level, LevelIds = DaishogunIds,
            Name = "大将軍", Title = "鉄壁の陣の主",
            Description = "陣の奥に構える甲冑の武将。弓と大剣で攻め、守りを固め、軍歩兵を出陣させる。銃兵・防壁・歩兵の陣を崩し、兵を全滅させて大将軍を討て。",
            W = 3, H = 3, StartX = 6, StartY = 3, Hp = hp,
            CooldownSec = cooldownSec, TelegraphRate = TelegraphRates[level], OldTelegraphRate = OldTelegraphRates[level],
            HasFixedFacing = true, FixedFacingX = -1, FixedFacingY = 0,
            Attacks = new[]
            {
                new BossAttackEntry { Id = "bow", Weight = 3 },
                new BossAttackEntry { Id = "greatsword", Weight = 3 },
                new BossAttackEntry { Id = "guard", Weight = 2, NoRepeat = true },
                new BossAttackEntry { Id = "deploy", Weight = 2, NoRepeat = true },
            },
            Enemies = DaishogunEnemies(),
            ClearRequireNoMinions = new[] { PieceType.GunFu, PieceType.GunJu },
            KingMaxHits = 3,
            CostLimit = 50, ForgeSlots = 2,
            Color = color, AuraColor = auraColor,
        };
    }

    static BossEnemy[] DaishogunEnemies()
    {
        int[] flanks = { 6, 7, 8, 0, 1, 2 }; // 軍銃兵（一段）・防壁（二段）を置く筋：1〜3 筋と 7〜9 筋（Prototype の FLANKS）
        List<BossEnemy> res = new List<BossEnemy>();
        foreach (int y in flanks) res.Add(new BossEnemy(PieceType.GunJu, 8, y));
        foreach (int y in flanks) res.Add(new BossEnemy(PieceType.Bouheki, 7, y));
        for (int y = 0; y < BoardCells.Size; y++) res.Add(new BossEnemy(PieceType.GunFu, 5, y));
        return res.ToArray();
    }

    // 棋士：本将棋型のボス。本将棋の初期配置の駒で、魔法・錬成・必殺技を使わずにふつうの将棋を指す（強い CPU。Cpu/KishiSearch.cs）。
    // プレイヤーは王将 1 枚と魔法スキルだけで戦う（錬成できず、取った駒も持ち駒にならない）。魔法スキルのチュートリアルを兼ねる（KishiTutorialView）
    public static readonly BossDef Kishi = new BossDef
    {
        Id = "kishi", Name = "棋士", Title = "盤上の求道者",
        Description = "魔法も錬成も使わず、ただ将棋だけを究めた棋士。本将棋の陣で、ふつうの将棋を指してくる。こちらは王将 1 枚と魔法スキルだけ。魔法を使いこなして、棋士の王将を討ち取れ。",
        RulesetId = "honshogi",
        IsShogiBoss = true,
        W = 0, H = 0, Hp = 0,
        KingMaxHits = 1,
        CostLimit = 0, ForgeSlots = 0,
        ThinkMs = 2500,
        Color = 0x00897b,
    };

    // 要塞：アドベンチャー形式のボス（Match/FortressEngine.cs）。王将 1 枚で回廊の 5 階層を進む。
    //  第 1 階層：番兵を 10 体倒す（盤上は 3 体まで・倒すと歩が持ち駒に入る）→ 一番上の 3 マスへ
    //  第 2 階層：左右の道のスイッチを、持ち駒の歩で 2 つとも押す → 一番上の 3 マスへ（ここまで魔法・錬成なし）
    //  第 3 階層：錬成が使える。離れたマスの番兵 2 体を狙撃手で倒す → 一番上の 3 マスへ
    //  第 4 階層：魔法の剣・ワープが使える。門の番兵 3 体を剣で同時に倒す → ワープで 5一へ
    //  第 5 階層：9×9 の盤で大魔王（3×3・HP 100）と戦う。すべての力が使える。大魔王を倒せば討伐成功
    // 難易度で名前・最上階のボス・色が変わる：NORMAL は要塞（大魔王・紫）・HARD は天空要塞（天空王・白）・EX-HARD は月面要塞（月王・ターコイズブルー）。
    // 天空要塞と月面要塞は、階層の中身も違う（下の SkyOf・MoonOf）。数値は仮
    static readonly string[] YousaiIds = { "yousai", "yousaiHard", "yousaiExHard" };
    public static readonly BossDef Yousai = YousaiOf(KishiLevels.Normal, "要塞", "大魔王", 0x6a1b9a);
    // 天空要塞は、専用の 5 階層（Match/SkyFortressEngine.cs）：
    //  第 1 階層：中央の 3×3 だけの床で、空を舞う天使駒 10 体を倒す ／ 第 2 階層：「田」の字の床で、狙撃手型 4 体と戦士型 10 体を倒す ／
    //  第 3 階層：「王」の字の床で、翼の飛車・角行を倒し、4 つの空から沸く巨天使（HP 10）4 体を倒す ／ 第 4 階層：番人（HP 30）を倒す ／ 第 5 階層：天空王（HP 200）。魔法と錬成は、はじめからすべて使える
    public static readonly BossDef YousaiHard = SkyOf();
    public static readonly BossDef SkyGiant = SkyBodyOf("yousaiHardGiant", "巨天使", 3, 3, 0, 10,
        new BossAttackEntry { Id = "skyLongSword", Weight = 3 }, new BossAttackEntry { Id = "skySword", Weight = 2 }, new BossAttackEntry { Id = "skySpin", Weight = 3 },
        new BossAttackEntry { Id = "skyFlurry", Weight = 3, NoRepeat = true }, new BossAttackEntry { Id = "skyGuard", Weight = 1, NoRepeat = true },
        new BossAttackEntry { Id = "skyPhalanx", Weight = 2, NoRepeat = true });
    public static readonly BossDef SkySentinel = SkyBodyOf("yousaiHardSentinel", "番人", 1, 7, 4, 30,
        new BossAttackEntry { Id = "skySword", Weight = 3 }, new BossAttackEntry { Id = "skyLongSword", Weight = 3 }, new BossAttackEntry { Id = "skySpin", Weight = 3 },
        new BossAttackEntry { Id = "skyGuard", Weight = 2, NoRepeat = true }, new BossAttackEntry { Id = "skyPhalanx", Weight = 2, NoRepeat = true },
        new BossAttackEntry { Id = "skyBow", Weight = 3, NoRepeat = true }, new BossAttackEntry { Id = "skyFlash", Weight = 2, NoRepeat = true },
        new BossAttackEntry { Id = "skySpinMove", Weight = 2, NoRepeat = true }, new BossAttackEntry { Id = "skyFly", Weight = 1, NoRepeat = true });
    // 棋譜の版 17 までの天空要塞（要塞と同じ 5 階層・天空王 HP 100）。古い棋譜の再生だけに使う
    static readonly BossDef OldYousaiHard = OldSkyOf();
    // 月面要塞も、専用の 5 階層（Match/MoonFortressEngine.cs）：
    //  第 1 階層：巨人型の守護プログラムを 10 体倒す（盤上は 3 体まで）／ 第 2 階層：動力源（HP 50）を壊す ／ 第 3 階層：回り続ける床の上で、宙に浮く守護プログラム（HP 100）を倒す ／
    //  第 4 階層：竜王型・竜馬型を全滅させ、番人（HP 75）を倒す ／ 第 5 階層：月王（HP 300）。魔法と錬成は、はじめからすべて使える
    public static readonly BossDef YousaiExHard = MoonOf();
    // 途中の階層の盤上のボス（ボス選択・難易度には出ない。盤の上のボスは、この定義に替わりながら進む）
    public static readonly BossDef MoonCore = MoonBodyOf("yousaiExHardCore", "動力源", 3, 3, 3, 50, true, 0f);
    public static readonly BossDef MoonGuardian = MoonBodyOf("yousaiExHardGuardian", "守護プログラム", 3, 3, 3, 100, true, 1.4f,
        new BossAttackEntry { Id = "moonRay", Weight = 3 }, new BossAttackEntry { Id = "moonCharge", Weight = 2, NoRepeat = true });
    public static readonly BossDef MoonSentinel = MoonBodyOf("yousaiExHardSentinel", "番人", 1, 4, 4, 75, false, 0.9f,
        new BossAttackEntry { Id = "moonSword", Weight = 4 }, new BossAttackEntry { Id = "moonLongSword", Weight = 3 },
        new BossAttackEntry { Id = "moonGuard", Weight = 2, NoRepeat = true }, new BossAttackEntry { Id = "moonPhalanx", Weight = 1, NoRepeat = true },
        new BossAttackEntry { Id = "moonWall", Weight = 1, NoRepeat = true }, new BossAttackEntry { Id = "moonWarp", Weight = 2, NoRepeat = true },
        new BossAttackEntry { Id = "moonFlash", Weight = 1, NoRepeat = true }, new BossAttackEntry { Id = "moonSpin", Weight = 3 },
        new BossAttackEntry { Id = "moonSpinMove", Weight = 1, NoRepeat = true }, new BossAttackEntry { Id = "moonFire", Weight = 2, NoRepeat = true },
        new BossAttackEntry { Id = "moonIce", Weight = 2, NoRepeat = true }, new BossAttackEntry { Id = "moonBolt", Weight = 2, NoRepeat = true });
    // 棋譜の版 14 までの月面要塞（ほかの要塞と同じ 5 階層・月王 HP 100）。古い棋譜の再生だけに使う
    static readonly BossDef OldYousaiExHard = OldMoonOf();

    static BossDef YousaiOf(int level, string name, string bossName, uint color, uint stageColor = 0, uint stageVoidColor = 0)
    {
        const int MaouHp = 100;
        return new BossDef
        {
            Id = YousaiIds[level], BaseId = level == KishiLevels.Normal ? "" : YousaiIds[0], Level = level, LevelIds = YousaiIds,
            Name = name, Title = $"{bossName}の回廊", BossName = bossName,
            Description = $"{bossName}が待つ 5 階層の{name}。王将 1 枚で乗り込み、番兵を倒し、スイッチを押し、錬成と魔法の封印を解きながら回廊を進め。最上階で{bossName}（HP {MaouHp}）を倒せば討伐成功。",
            IsFortress = true,
            W = 3, H = 3, StartX = 6, StartY = 3, Hp = MaouHp,
            CooldownSec = 0.5f, TelegraphRate = TelegraphRates[level], OldTelegraphRate = OldTelegraphRates[level],
            Attacks = new[]
            {
                new BossAttackEntry { Id = "maouStep", Weight = 3 },
                new BossAttackEntry { Id = "maouJump", Weight = 1 },
                new BossAttackEntry { Id = "maouSlash", Weight = 1 },
            },
            KingMaxHits = 5,
            CostLimit = 0, ForgeSlots = 2,
            FixedForgeTypes = new[] { PieceType.Pawn, PieceType.Sniper },
            Color = color, StageColor = stageColor, StageVoidColor = stageVoidColor,
        };
    }

    const uint SkyColor = 0x3f97cc, SkyStageColor = 0xffffff, SkyVoidColor = 0xa6d8f5; // 表示の色は、白い文字を重ねて読めるように空の青（絵と床は白）

    static BossDef OldSkyOf()
    {
        BossDef d = YousaiOf(KishiLevels.Hard, "天空要塞", "天空王", SkyColor, SkyStageColor, SkyVoidColor);
        d.HashId = d.Id;
        d.Id = "yousaiHardOld";
        return d;
    }

    // 攻撃の間隔・予告の秒数（SkyRules）をそのまま使う、天空要塞のボス
    static BossDef SkyBossOf(string bossName, params BossAttackEntry[] attacks)
    {
        BossDef d = YousaiOf(KishiLevels.Hard, "天空要塞", bossName, SkyColor, SkyStageColor, SkyVoidColor);
        d.IsMoon = true;
        d.IsSkyFort = true;
        d.CooldownSec = SkyRules.BossIntervalSec;
        d.TelegraphRate = 1f;
        d.OldTelegraphRate = 1f;
        d.Attacks = attacks;
        return d;
    }

    static BossDef SkyOf()
    {
        const int KingHp = 200;
        BossDef d = SkyBossOf("天空王",
            new BossAttackEntry { Id = "skySword", Weight = 3 }, new BossAttackEntry { Id = "skyLongSword", Weight = 3 }, new BossAttackEntry { Id = "skySpin", Weight = 3 },
            new BossAttackEntry { Id = "skyGuard", Weight = 2, NoRepeat = true }, new BossAttackEntry { Id = "skyPhalanx", Weight = 2, NoRepeat = true },
            new BossAttackEntry { Id = "skySpinMove", Weight = 2, NoRepeat = true }, new BossAttackEntry { Id = "skyBow", Weight = 3, NoRepeat = true },
            new BossAttackEntry { Id = "skySummon", Weight = 2, NoRepeat = true }, new BossAttackEntry { Id = "skyForge", Weight = 2, NoRepeat = true },
            new BossAttackEntry { Id = "maouStep", Weight = 3 }, new BossAttackEntry { Id = "maouJump", Weight = 2 }, new BossAttackEntry { Id = "maouSlash", Weight = 2 }); // 前からの技
        d.Hp = KingHp;
        d.Description = $"天使駒が守る、雲の上の 5 階層の天空要塞。魔法も錬成も、はじめからすべて使える。床の外は空で、翼のない駒は入れない。「翼」「弓矢」「ワープ」で空を越え、最上階で天空王（HP {KingHp}）を倒せば討伐成功。";
        return d;
    }

    static BossDef SkyBodyOf(string id, string bossName, int size, int startX, int startY, int hp, params BossAttackEntry[] attacks)
    {
        BossDef d = SkyBossOf(bossName, attacks);
        d.Id = id;
        d.IsMoonBody = true;
        d.W = size;
        d.H = size;
        d.StartX = startX;
        d.StartY = startY;
        d.Hp = hp;
        return d;
    }

    const uint MoonColor = 0x1fc7bd, MoonStageColor = 0x22b3aa, MoonVoidColor = 0x05303a;

    static BossDef OldMoonOf()
    {
        BossDef d = YousaiOf(KishiLevels.ExHard, "月面要塞", "月王", MoonColor, MoonStageColor, MoonVoidColor);
        d.HashId = d.Id;
        d.Id = "yousaiExHardOld";
        return d;
    }

    static BossDef MoonOf()
    {
        const int KingHp = 300;
        BossDef d = YousaiOf(KishiLevels.ExHard, "月面要塞", "月王", MoonColor, MoonStageColor, MoonVoidColor);
        d.IsMoon = true;
        d.Hp = KingHp;
        d.Description = $"ホログラムの守護プログラムが守る 5 階層の月面要塞。魔法も錬成も、はじめからすべて使える。盤の外のビットに狙われながら階層を進み、最上階で月王（HP {KingHp}）を倒せば討伐成功。";
        List<BossAttackEntry> attacks = new List<BossAttackEntry>(d.Attacks)
        {
            new BossAttackEntry { Id = "moonBits", Weight = 1, NoRepeat = true },
            new BossAttackEntry { Id = "moonLaser", Weight = 1, NoRepeat = true },
            new BossAttackEntry { Id = "moonBarrier", Weight = 1, NoRepeat = true },
            new BossAttackEntry { Id = "moonForge", Weight = 1, NoRepeat = true },
        };
        d.Attacks = attacks.ToArray();
        return d;
    }

    static BossDef MoonBodyOf(string id, string bossName, int size, int startX, int startY, int hp, bool anchored, float cooldownSec, params BossAttackEntry[] attacks)
    {
        BossDef d = YousaiOf(KishiLevels.ExHard, "月面要塞", bossName, MoonColor, MoonStageColor, MoonVoidColor);
        d.Id = id;
        d.IsMoon = true;
        d.IsMoonBody = true;
        d.Anchored = anchored;
        d.W = size;
        d.H = size;
        d.StartX = startX;
        d.StartY = startY;
        d.Hp = hp;
        d.CooldownSec = cooldownSec;
        d.TelegraphRate = 1f;
        d.OldTelegraphRate = 1f;
        d.Attacks = attacks;
        return d;
    }

    // 棋譜の版 version のボス id の定義：月面要塞は版 14 まで、天空要塞は版 17 まで、要塞と同じ仕組みだった。
    // 赤鬼王・大将軍の HARD・EX-HARD は版 18 まで、HP が 100 だった
    public static BossDef ForKifu(string id, int version)
    {
        if (version < 19)
        {
            if (id == AkaoniHard.Id) return OldAkaoniHard;
            if (id == AkaoniExHard.Id) return OldAkaoniExHard;
            if (id == DaishogunHard.Id) return OldDaishogunHard;
            if (id == DaishogunExHard.Id) return OldDaishogunExHard;
        }
        if (id == YousaiIds[KishiLevels.Hard] && version < 18) return OldYousaiHard;
        return id == YousaiIds[KishiLevels.ExHard] && version < 15 ? OldYousaiExHard : ById(id);
    }

    // 途中の階層の盤上のボス（動力源・巨天使など）なら、その要塞のボス（月王・天空王）の定義。それ以外は def のまま
    public static BossDef MainOf(BossDef def) => def != null && def.IsMoonBody ? (def.IsSkyFort ? YousaiHard : YousaiExHard) : def;
    public static string MainId(string id) => MainOf(ById(id))?.Id ?? id;
    // 棋譜のハッシュに入れるボスの Id
    public static string HashIdOf(string id)
    {
        BossDef def = MainOf(ById(id));
        return def == null ? id : string.IsNullOrEmpty(def.HashId) ? def.Id : def.HashId;
    }

    // 飛竜：3×3・攻撃 3 種（突進・炎の息・しっぽ）。中立陣地と敵陣は「空」で、翼状態でない駒は味方の陣地（手前 3 段）でしか動けない（SkyFromX）。
    // 難易度で HP・行動ペース・予告の長さ（TelegraphRates）・炎の息の秒数が変わる：
    //   NORMAL：HP 100・5 秒・3 秒 ／ HARD：HP 200・3 秒・5 秒 ／ EX-HARD：HP 300・1 秒・7 秒
    // 体の色も変わる：NORMAL は赤・HARD は青・EX-HARD は黒（文字は黄緑で、黄緑の稲妻のオーラをまとう）。駒の絵は PieceArtSet.RaidPieces
    static readonly string[] HiryuIds = { "hiryu", "hiryuHard", "hiryuExHard" };
    public static readonly BossDef Hiryu = HiryuOf(KishiLevels.Normal, 100, 5f, 3f, 0xd32f2f);
    public static readonly BossDef HiryuHard = HiryuOf(KishiLevels.Hard, 200, 3f, 5f, 0x0288d1);
    public static readonly BossDef HiryuExHard = HiryuOf(KishiLevels.ExHard, 300, 1f, 7f, 0x212121, 0xaeff00);

    static BossDef HiryuOf(int level, int hp, float cooldownSec, float breathSec, uint color, uint auraColor = 0)
    {
        return new BossDef
        {
            Id = HiryuIds[level], BaseId = level == KishiLevels.Normal ? "" : HiryuIds[0], Level = level, LevelIds = HiryuIds,
            Name = "飛竜", Title = "天空の覇者",
            Description = "空を舞う巨大な竜。中立陣地と敵陣は空になり、ふつうの駒は味方の陣地でしか動けない。鳥や魔法「翼」の駒は空を飛べる。突進で降りてきたところを迎え撃ち、炎の息から逃げろ。",
            W = 3, H = 3, StartX = 6, StartY = 3, Hp = hp,
            CooldownSec = cooldownSec, TelegraphRate = TelegraphRates[level], BreathSec = breathSec,
            SkyFromX = 3, KingOnlyStart = true,
            Attacks = new[]
            {
                new BossAttackEntry { Id = "hiryuDash", Weight = 1 },
                new BossAttackEntry { Id = "hiryuBreath", Weight = 1, NoRepeat = true },
                new BossAttackEntry { Id = "hiryuTail", Weight = 1, NeedsPrey = true },
            },
            KingMaxHits = 3,
            CostLimit = 50, ForgeSlots = 2,
            Color = color, AuraColor = auraColor,
        };
    }

    // ボス選択に並べるボス（難易度のあるボスは NORMAL の定義だけ）
    public static readonly IReadOnlyList<BossDef> All = new List<BossDef> { Akaoni, Daishogun, Kishi, Yousai, Hiryu };
    // 難易度違いの定義も含めた全部（Id で引くとき）
    static readonly BossDef[] Every =
    {
        Akaoni, AkaoniHard, AkaoniExHard, Daishogun, DaishogunHard, DaishogunExHard, Kishi,
        Yousai, YousaiHard, YousaiExHard, Hiryu, HiryuHard, HiryuExHard,
        MoonCore, MoonGuardian, MoonSentinel, OldYousaiExHard, SkyGiant, SkySentinel, OldYousaiHard,
        OldAkaoniHard, OldAkaoniExHard, OldDaishogunHard, OldDaishogunExHard,
    };

    // Id からボスの定義を引く（なければ null）
    public static BossDef ById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (BossDef b in Every)
        {
            if (b.Id == id) return b;
        }
        return null;
    }

    // ボス def の難易度 level の定義（難易度ごとの定義のないボスは def のまま）
    public static BossDef OfLevel(BossDef def, int level)
    {
        if (def == null || def.LevelIds.Length == 0) return def;
        return ById(def.LevelIds[System.Math.Max(0, System.Math.Min(def.LevelIds.Length - 1, level))]) ?? def;
    }

    // 難易度ごとの名前を重ならないように並べる（「赤鬼王・黄鬼王・黒鬼王」。名前の変わらないボスは 1 つだけ）。難易度を決めていないところの見出しに使う
    public static string LevelNames(BossDef def)
    {
        if (def == null) return "";
        List<string> names = new List<string>();
        for (int i = 0; i < def.LevelCount; i++)
        {
            string name = OfLevel(def, i).Name;
            if (!names.Contains(name)) names.Add(name);
        }
        return string.Join("・", names);
    }

    // 難易度ごとの違い。ルール説明に出す（盤上のボス。棋士戦は KishiLevels.Lines）
    public static string[] LevelLines(BossDef def, int level)
    {
        if (def == null) return new string[0];
        if (def.IsShogiBoss) return KishiLevels.Lines(level);
        BossDef d = OfLevel(def, level);
        List<string> lines = new List<string> { $"HP {d.Hp}", $"攻撃の間隔 {d.CooldownSec:0.#} 秒" + (d.TelegraphRate >= 1f ? "" : d.TelegraphRate < 0.5f ? "・予告がとても短い" : "・予告が短い") };
        if (d.BreathSec > 0f) lines.Add($"炎の息 {d.BreathSec:0.#} 秒（吐き終わると {d.BreathSec:0.#} 秒間、炎上マス）");
        return lines.ToArray();
    }

    // ボスの定義の検査（盤は 9×9 だけ）。問題の一覧を返す（空なら OK。Prototype の validateBossDef）
    public static List<string> Validate(BossDef def)
    {
        List<string> errors = new List<string>();
        if (def == null)
        {
            errors.Add("ボスが定義されていません");
            return errors;
        }
        if (def.IsShogiBoss)
        {
            // 本将棋型のボス：盤上のボス・攻撃・陣はない
            if (def.RulesetId != BattleRulesets.Honshogi.Id) errors.Add("本将棋型のボスの戦闘型は本将棋型だけ");
            if (def.Attacks != null && def.Attacks.Length > 0) errors.Add("本将棋型のボスは攻撃を持たない");
            if (def.Enemies != null && def.Enemies.Length > 0) errors.Add("本将棋型のボスは陣を持たない（本将棋の初期配置）");
            return errors;
        }
        if (!(def.W > 0 && def.H > 0 && def.StartX >= 0 && def.StartY >= 0 && def.StartX + def.H <= BoardCells.Size && def.StartY + def.W <= BoardCells.Size))
        {
            errors.Add("ボスの大きさ・開始位置が盤に収まりません");
        }
        if (def.Hp <= 0) errors.Add("HP は 1 以上");
        foreach (BossAttackEntry a in def.Attacks)
        {
            if (BossAttacks.ById(a.Id) == null) errors.Add($"攻撃 {a.Id} が定義されていません");
        }
        HashSet<int> seen = new HashSet<int>();
        foreach (BossEnemy e in def.Enemies ?? new BossEnemy[0])
        {
            string name = PieceNames.Full(e.Type);
            if (!PieceRules.IsMinion(e.Type)) errors.Add($"{name} はボス側の駒ではありません");
            if (!BoardCells.InBounds(e.X, e.Y)) errors.Add($"ボス側の駒 {name} が盤に収まりません");
            else if (e.X >= def.StartX && e.X < def.StartX + def.H && e.Y >= def.StartY && e.Y < def.StartY + def.W) errors.Add($"ボス側の駒 {name} がボスに重なっています");
            if (!seen.Add(e.X * 100 + e.Y)) errors.Add($"ボス側の駒が同じマス（{e.X}, {e.Y}）に重なっています");
        }
        return errors;
    }
}

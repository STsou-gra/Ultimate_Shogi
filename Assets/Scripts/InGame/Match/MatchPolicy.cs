// 対局の時間（合戦将棋型だけ。Prototype の src/core/clockState.js の state.clock）。
//  Tick … RealtimeTick を呼んだ回数（棋譜の行動の t。停止世界の間も進む）
//  Time … 対局の時間（Tick と同じ単位。停止世界の間は止まる。エナジー・炎上・世界の終わり・自動行動はこちらで進む）
public class MatchClock
{
    public int Tick;
    public int Time;
}

// ポリシー：戦闘型（BattleRuleset）の違いを閉じ込める入口（Prototype の src/core/policies.js）。
// ほかの処理は戦闘型の Id を直接見ずに、ここの関数を呼ぶ（if (ruleset == "kassen") を散らさない）。
//  ・演出の方針      … ShowsCutIns・AwaitsEffects（演出だけ。ルールには影響しない）
//  ・手番・判定      … HasTurns・JudgesCheckmate など（合戦将棋型は手番がなく、詰み・千日手・打ち歩詰め・王手の表示はない）
//  ・行動する人      … ActorOf（本将棋型は手番の人。合戦将棋型は MatchAction.owner）
//  ・時間の単位      … SecToTicks（1 tick = MatchConfig.TickMs）
//  ・「N ターン」の読み替え … IsDropLocked・BurnUntilFor・Now・IsEvery など
// MonoBehaviour に依存しない
public class MatchPolicy
{
    private readonly MatchState match;

    public BattleRuleset Ruleset { get; }

    // モード（基本対戦・討伐任務。Match/GameMode.cs）
    public GameModeDef Mode { get; }

    public MatchPolicy(BattleRuleset ruleset, MatchState match, GameModeDef mode = null)
    {
        Ruleset = ruleset ?? BattleRulesets.Honshogi;
        Mode = mode ?? GameModes.Versus;
        this.match = match;
    }

    // ------------------------------------------------------------
    //  モード（討伐任務：後手の席はボス）
    // ------------------------------------------------------------

    // 討伐任務か（後手の席がボス）
    public bool IsRaid => Mode.BossSeat;
    // owner の席がプレイヤーの席か（討伐任務の後手の席はボスで、行動できない）
    public bool IsPlayerSeat(PlayerType owner) => Mode.IsPlayerSeat(owner);
    // 時間・手番でエナジーが増える席か
    public bool GainsEnergy(PlayerType owner) => Mode.GainsEnergy(owner);
    // 停止世界に行動回数の上限があるか（討伐任務・王将だけ操作の合戦将棋型はなし：TimeStopSec 秒だけ止まる）
    public bool TimeStopLimitsMoves => Mode.TimeStopLimitsMoves && !PlayersControlKingOnly;
    // 超常魔法を対局の開始時点から解放済みにするか（討伐任務）
    public bool TranscendentUnlockedFromStart => Mode.TranscendentUnlockedFromStart;
    // 盤上の駒の移動・必殺技ごとに得るエナジー。今の決まりは 0（エナジーは 1 秒ごとの EnergyPerSec で増える）。
    // 版 6 までの討伐任務の棋譜の再生だけ +2（KifuFile.MoveEnergy）
    public int MoveEnergy { get; set; }
    // 棋士戦（本将棋型のボス。後手の席は棋士の CPU、先手は王将 1 枚と魔法だけ）か
    public bool IsShogiBoss => Mode.ShogiBoss;
    public int KishiLevel => Mode.KishiLevel;                // 棋士戦の難易度（KishiLevels）
    // 使える魔法を討伐任務の分に絞るか（以前の基本対戦 VersusOld のほか、すべて）
    public bool RestrictsMagic => Mode.RestrictsMagic;
    // 自分の駒にかける魔法を、王将だけにかけられるか（以前の基本対戦 VersusOld のほか、すべて）
    public bool MagicTargetsKingOnly => Mode.MagicTargetsKingOnly;
    // 落とし穴・カウンター・ファランクスが今の決まりで効くか（BattleMagicRules.cs）
    public bool UsesBattleMagicRules => Mode.UsesBattleMagicRules;
    // 手番の始めに owner が得るエナジー（本将棋型）
    public int TurnEnergy(PlayerType owner) => Mode.TurnEnergy(owner);
    // by が type の駒を取ったときに得るエナジー（棋士戦のプレイヤーは駒の価値の全額。ほかは半分。ボスの手下は種類ごとの値）
    public int CaptureEnergy(PlayerType by, PieceType type) => OldCaptureEnergy ? PieceValues.CapturerGain(type) : Mode.CaptureEnergy(by, type);
    // ボスの手下（type）が消失・崩壊で倒れたときに、プレイヤーが得るエナジー（手下でなければ 0）
    public int MinionEnergy(PieceType type) => OldCaptureEnergy ? 0 : Mode.MinionEnergy(type);
    // 版 5 までの棋譜の再生：棋士戦でも取った側のエナジーは半分・ボスの手下はエナジーなしのまま、今までの決まりで進める（KifuFile.OldCaptureEnergy）
    public bool OldCaptureEnergy { get; set; }
    // 版 7 までの棋譜の再生：魔法「壁」は攻撃では壊れない（KifuFile.UnbreakableWalls。判定は BoardCells.CanHitWall）
    public bool UnbreakableWalls { get; set; }
    // 版 8 までの棋譜の再生：飛竜の突進は、通り道には当たらず行き先の 3×3 だけに当たる（KifuFile.DashHitsLandingOnly）
    public bool DashHitsLandingOnly { get; set; }
    // 版 9 までの棋譜の再生：飛竜の空のマスも、地上と同じく炎上し、隕石が激突する（KifuFile.SkyActsAsGround。判定は BoardCells）
    public bool SkyActsAsGround { get; set; }
    // 版 10 までの棋譜の再生：ボスの攻撃の予告は、短くする前の長さ（KifuFile.OldBossTelegraph。秒数は BossDef.TelegraphOf）
    public bool OldBossTelegraph { get; set; }
    // 版 11 までの棋譜の再生：ボスの攻撃の行き先・範囲は、駒を見ずに選ぶ（KifuFile.OldBossAim。選び方は BossEngine.PickAimed）
    public bool OldBossAim { get; set; }
    // 版 12 までの棋譜の再生：対局開始の演出の間は王将も動かせず、tick 0 の移動にも連打の間隔が付く（KifuFile.NoOpeningMoves）
    public bool NoOpeningMoves { get; set; }
    // 版 15 までの棋譜の再生：討伐任務の王将も、炎上マスに入ると消失する（KifuFile.KingBurnsAway。今は HP -1：BossEngine.BurnKing）
    public bool KingBurnsAway { get; set; }
    // 版 15 までの棋譜の再生：番人の旋回突撃は、踏んだ駒に同じ 1 歩で 2 回当たる（KifuFile.OldMoonSpin。MoonEngine.LastingTick）
    public bool OldMoonSpin { get; set; }
    // 版 16 までの棋譜の再生：討伐任務の敵の巨人型の駒は、魔法でも HP が 1 しか減らない（KifuFile.OldGiantDamage。今は攻撃力の半分：RaidRules.GiantDamage）
    public bool OldGiantDamage { get; set; }
    // 版 19 までの棋譜の再生：天空要塞の第 3 階層は、「工」の字の床と巨天使 1 体（KifuFile.OldSkyFloor3。今は「王」の字と 4 体：SkyRules）
    public bool OldSkyFloor3 { get; set; }
    // 版 22 までの棋譜の再生：討伐任務の王将は、火薬のマスに入っても HP が減らない（KifuFile.KingBlastproof。今は HP -1：BossEngine.BlastKing）
    public bool KingBlastproof { get; set; }
    // 版 23 までの棋譜の再生：無敵の駒の攻撃は強くならない（KifuFile.OldInvincible。今はダメージ 2 倍・間隔が半分：InvincibleRules）
    public bool OldInvincible { get; set; }
    // owner が取った駒が持ち駒になるか（棋士戦のプレイヤーはならない）
    public bool CapturesGoToHand(PlayerType owner) => Mode.CapturesGoToHand(owner);
    // owner がエナジーを使う席か（表示だけ）。討伐任務のボス・棋士戦の棋士は使わないので、増えても見せない
    public bool UsesEnergy(PlayerType owner) => !((IsRaid || IsShogiBoss) && owner == PlayerType.Player2);
    // owner が錬成できない席か（棋士戦のプレイヤー）
    public bool IsSoloKingSeat(PlayerType owner) => Mode.IsSoloKingSeat(owner);

    // 手番がなく、時間で進む戦闘型か
    public bool IsRealtime => Ruleset.Realtime;

    // ------------------------------------------------------------
    //  王将だけ操作（合戦将棋型の基本対戦・討伐任務。BattleRuleset.KingOnlyControl）
    // ------------------------------------------------------------

    // 人が動かせるのは王将だけで、王将以外の駒は席ごとの味方の CPU が動かすか（合戦将棋型。討伐任務も同じ）
    public bool PlayersControlKingOnly => IsRealtime && Ruleset.KingOnlyControl;

    // 王将だけ操作のとき、錬成した駒をプレイヤーが自分で盤に置くか（討伐任務・基本対戦。持ち駒を打つ行動をプレイヤーも出せる）
    public bool PlayerPlacesForgedPieces => PlayersControlKingOnly && Mode.PlayerPlacesForgedPieces;

    // 王将だけ操作のとき、人（王将）が自分で行う行動か：王将の移動・必殺技・狙撃と、魔法・錬成・停止世界の解除。
    // playerPlaces（PlayerPlacesForgedPieces。討伐任務）なら、持ち駒を打つ（錬成した駒を置く）のも人の行動にする。
    // 停止世界の間は、発動した側もこの行動しかできない（王将だけが動ける。味方の CPU・CPU の王将以外の駒も止まる）。
    // actorPiece は行動する盤上の駒（action.from）の種類（なければ null）
    public static bool IsHumanActionUnderKingOnly(MatchAction action, PieceType? actorPiece, bool playerPlaces = false)
    {
        if (action == null) return false;
        switch (action.type)
        {
            case MatchActionType.Move:
            case MatchActionType.Special:
            case MatchActionType.Snipe:
                return actorPiece == PieceType.King;
            case MatchActionType.Drop:
                return playerPlaces; // 錬成した駒はプレイヤーが置く（以前の基本対戦 VersusOld は味方の CPU だけが打つ）
            default:
                return true;  // 魔法・錬成・停止世界の解除
        }
    }

    // 王将だけ操作のとき、味方の CPU が行う行動か：王将以外の駒の移動・狙撃と、持ち駒を打つ
    // （必殺技は使わない。魔法・錬成・停止世界の解除は王将（プレイヤー）だけが使う）
    public static bool IsAllyActionUnderKingOnly(MatchAction action, PieceType? actorPiece)
    {
        if (action == null) return false;
        switch (action.type)
        {
            case MatchActionType.Move:
            case MatchActionType.Snipe:
                return actorPiece.HasValue && actorPiece.Value != PieceType.King;
            case MatchActionType.Drop:
                return true;
            default:
                return false;
        }
    }

    MatchClock Clock => match != null ? match.Clock : null;
    RulesetDurations Dur => Ruleset.Durations ?? new RulesetDurations();

    // ------------------------------------------------------------
    //  演出の方針（PresentationPolicy）
    // ------------------------------------------------------------

    // 全画面のカットイン（必殺技・魔法・時よ止まれ・超常魔法の解放・自動行動の小さなカットイン）を出すか
    public bool ShowsCutIns => Ruleset.CutIns;
    // 演出が終わってから次の行動に進むか（false なら演出は待たずに重ねて再生する）
    public bool AwaitsEffects => Ruleset.AwaitEffects;

    // ------------------------------------------------------------
    //  手番と判定
    // ------------------------------------------------------------

    // 手番があるか（2回行動・手番交代の前の自動行動・カメラの回転・手番開始時のエナジー）
    public bool HasTurns => !IsRealtime;
    // 詰みを判定するか（合戦将棋型は王将を取ったら勝ち。Prototype と同じく詰みはない）
    public bool JudgesCheckmate => !IsRealtime;
    // 千日手を判定するか（合戦将棋型は手番がないので局面の繰り返しを数えない）
    public bool JudgesRepetition => !IsRealtime && !Mode.Tutorial;
    // 打ち歩詰めを禁止するか（詰みがないので禁止しない）
    public bool ForbidsUchifuzume => !IsRealtime;
    // 「王手」を表示するか（合戦将棋型は手番がないので出さない。Prototype と同じ）
    public bool AnnouncesCheck => !IsRealtime;

    // 行動するプレイヤー。本将棋型は手番のプレイヤー（owner があって手番と違えば null）、
    // 合戦将棋型は action.owner（省略したら current = 操作している席）
    public PlayerType? ActorOf(MatchAction action, PlayerType current)
    {
        if (action == null) return null;
        if (!IsRealtime) return action.owner < 0 || action.owner == (int)current ? current : (PlayerType?)null;
        int o = action.owner >= 0 ? action.owner : (int)current;
        return o == 0 || o == 1 ? (PlayerType)o : (PlayerType?)null;
    }

    // ------------------------------------------------------------
    //  時間の単位
    // ------------------------------------------------------------

    // 秒 → tick
    public static int SecToTicks(float sec)
    {
        return (int)System.Math.Round(sec * 1000.0 / MatchConfig.TickMs);
    }

    // tick → 秒
    public static float TicksToSec(int ticks)
    {
        return ticks * MatchConfig.TickMs / 1000f;
    }

    // ------------------------------------------------------------
    //  「N ターン」の規則の読み替え（DurationPolicy）
    // ------------------------------------------------------------

    // 「今」の時刻（世界の終わりの発動時刻・炎上の期限など。本将棋型：ターン数 ／ 合戦将棋型：Clock.Time）
    public int Now => IsRealtime ? (Clock != null ? Clock.Time : 0) : match.Turn.TurnNumber;

    // 敵陣に持ち駒を打てない期間か（本将棋型：MatchConfig.EnemyZoneDropLockTurns ターン以下 ／ 合戦将棋型：開始から DropLockSec 秒）
    public bool IsDropLocked
    {
        get
        {
            if (!Mode.HasDropLock) return false; // 討伐任務・棋士戦：いつでも打てる
            if (IsRealtime) return Now < SecToTicks(Dur.DropLockSec);
            return match.Turn.IsEnemyZoneDropLocked;
        }
    }

    // 合戦将棋型：ちょうど今、敵陣への打ち込みが解禁されたか（RealtimeTick が見る。禁止の期間がない討伐任務では、いつも false）
    public bool IsDropUnlockMoment => Mode.HasDropLock && IsRealtime && Now == SecToTicks(Dur.DropLockSec);

    // 敵陣への打ち込み禁止の期間（ルール説明用。本将棋型：「第10ターンまで」／ 合戦将棋型：「開始から60秒」）
    public string DropLockLabel => IsRealtime ? $"開始から {Dur.DropLockSec:0} 秒" : $"第 {MatchConfig.EnemyZoneDropLockTurns} ターンまで";

    // 「turns ターン炎上」の期限（BoardCell.BurnUntil）。期限が Now 以下になったら鎮火する。
    // 本将棋型：発動したターンを 1 ターン目とした最後のターン（そのターンの終わりに鎮火）／ 合戦将棋型：期限の Clock.Time
    public int BurnUntilFor(int turns)
    {
        if (IsRealtime) return Now + turns * SecToTicks(Dur.BurnSecPerTurn);
        return match.Turn.TurnNumber + turns - 1;
    }

    // しばらく続く状態（カウンター・落とし穴にはまった駒）の期限：合戦将棋型は sec 秒後、本将棋型は turns ターン後
    public int StateUntil(float sec, int turns) => IsRealtime ? Now + SecToTicks(sec) : match.Turn.TurnNumber + turns;

    // 合戦将棋型：隕石を発動してから着弾して、範囲の駒・ボスに当たるまでの tick（MatchState.Meteors に予定を入れて待つ）。
    // 本将棋型（手番の交代が演出を待つ）・版 3 までの棋譜の再生は 0（発動した時点で当たる）
    public int MeteorImpactTicks => IsRealtime && !MeteorHitsImmediately ? System.Math.Max(0, SecToTicks(Dur.MeteorImpactSec)) : 0;

    // 版 3 までの棋譜の再生：隕石を発動した時点で駒・ボスに当たる、今までの決まりで進める（KifuFile.MeteorHitsImmediately）
    public bool MeteorHitsImmediately { get; set; }

    // 合戦将棋型：ボム・剣・弓矢・破壊砲・狙撃などを、演出の爆発・着弾と同時に当てる決まりか（MatchState.Strikes に予定を入れて待つ）。
    // 本将棋型（手番の交代が演出を待つ）・版 13 までの棋譜の再生は、発動した時点で当たる
    public bool DelaysStrikes => IsRealtime && !StrikesHitImmediately;

    // 版 13 までの棋譜の再生：魔法・狙撃を発動した時点で当てる、今までの決まりで進める（KifuFile.StrikesHitImmediately）
    public bool StrikesHitImmediately { get; set; }

    // 合戦将棋型：kind の攻撃を発動してから当たるまでの tick（すぐ当たる決まりなら 0）
    public int StrikeTicks(StrikeKind kind) => DelaysStrikes ? StrikeTicksOf(Dur, kind) : 0;

    // 合戦将棋型：ブラックホールを発動してから飲み込み始めるまでの tick（すぐ飲み込む決まりなら 0）
    public int BlackHoleOpenTicks => DelaysStrikes ? System.Math.Max(0, SecToTicks(Dur.BlackHoleOpenSec)) : 0;

    // 上の tick の数え方（BoardSimulator と同じものを使う）
    public static int StrikeTicksOf(RulesetDurations d, StrikeKind kind) => System.Math.Max(0, SecToTicks(StrikeSec(d, kind)));

    static float StrikeSec(RulesetDurations d, StrikeKind kind)
    {
        switch (kind)
        {
            case StrikeKind.Bomb: return d.BombImpactSec;
            case StrikeKind.Sword: return d.SwordImpactSec;
            case StrikeKind.Bow: return d.BowImpactSec;
            case StrikeKind.Cannon: return d.CannonImpactSec;
            case StrikeKind.Snipe: return d.SnipeImpactSec;
            case StrikeKind.PieceStrike: return d.PieceStrikeImpactSec;
            default: return d.ExplosionImpactSec;
        }
    }

    // 合戦将棋型：隕石を発動してから範囲のマスが炎上し始めるまでの tick（着弾するまでは炎上マスにならない）。
    // 本将棋型は 0（演出の時刻に SetBurning が呼ばれ、手番の交代はそれを待つ）
    public int MeteorIgniteTicks => IgniteTicksAfter(Dur.MeteorIgniteSec);

    // 合戦将棋型：sec 秒後に炎上させるときの tick。本将棋型・版 2 までの棋譜の再生は 0（すぐ炎上する）
    public int IgniteTicksAfter(float sec) => IsRealtime && !IgnitesImmediately ? System.Math.Max(0, SecToTicks(sec)) : 0;

    // 版 2 までの棋譜の再生：隕石を発動した時点で炎上する、今までの決まりで進める（KifuFile.IgnitesImmediately）
    public bool IgnitesImmediately { get; set; }

    // 炎上の残り（表示用。本将棋型：残りターン ／ 合戦将棋型：残り秒（切り上げ））
    public int BurnRemaining(BoardCell cell)
    {
        if (cell == null || !cell.IsBurning || !cell.BurnUntil.HasValue) return 0;
        if (IsRealtime) return System.Math.Max(0, (int)System.Math.Ceiling(TicksToSec(cell.BurnUntil.Value - Now) - 1e-4));
        return cell.BurnUntil.Value - match.Turn.TurnNumber + 1;
    }

    // 合戦将棋型：sec 秒ごとの時刻か（Clock.Time が sec 秒の倍数）
    public bool IsEvery(float sec)
    {
        int n = SecToTicks(sec);
        return IsRealtime && Clock != null && n > 0 && Clock.Time % n == 0;
    }

    public bool IsEveryWorldEnd => IsEvery(Dur.WorldEndIntervalSec);
    public bool IsEveryAutoAct => IsEvery(Dur.AutoActSec);
    public bool IsEveryUnlockCheck => IsEvery(Dur.UnlockCheckSec);
    public bool IsEverySecond => IsEvery(1f);

    // 1 秒ごとのエナジー（合戦将棋型だけ）
    public int EnergyPerSec => IsRealtime ? Ruleset.EnergyPerSec : 0;

    // ------------------------------------------------------------
    //  連打の間隔・停止世界・CPU
    // ------------------------------------------------------------

    // 動いた駒が次の行動をできるようになるまでの tick（合戦将棋型。0 なら制限なし）
    public int PieceCooldownTicks => IsRealtime ? SecToTicks(Ruleset.PieceCooldownSec) : 0;

    // 行動した駒が次の行動をできるようになるまでの tick。kingAttack は王将の攻撃（ボス・相手の駒のいるマスへの移動）のあとか
    // （討伐任務は GameModeDef.KingAttackCooldownSec。ふつうの移動より短くはしない）
    // divisor：王将の攻撃の間隔を割る数（ファランクス・無敵なら 2。GameSystem.AttackIntervalDivisor）
    public int CooldownTicksAfter(bool kingAttack, int divisor = 1)
    {
        if (!IsRealtime || !kingAttack) return PieceCooldownTicks;
        int cd = System.Math.Max(PieceCooldownTicks, SecToTicks(Mode.KingAttackCooldownSec));
        return divisor > 1 ? System.Math.Max(1, cd / divisor) : cd;
    }

    // 連打の間隔を付けない行動か：討伐任務の、時間が動き出す前（tick 0）の王将の移動（攻撃は除く）。
    // 対局開始の演出の間は時間が 0 のまま進まないので、間隔を付けると 2 歩目が動けなくなる（GameSystem.Opening.cs）
    public bool WaivesKingCooldown(MatchActionType action, PieceType piece, bool kingAttack)
    {
        return IsRealtime && IsRaid && !NoOpeningMoves && Clock != null && Clock.Tick == 0
            && action == MatchActionType.Move && piece == PieceType.King && !kingAttack;
    }

    // 駒 p が連打の間隔のために、まだ行動できないか。落とし穴にはまっている駒も同じ（どちらの戦闘型でも）
    public bool IsCoolingDown(GamePiece p)
    {
        if (p != null && p.stuckUntil > 0) return true;
        return IsRealtime && p != null && Clock != null && p.cooldownUntilTick > Clock.Tick;
    }

    // 停止世界が時間で解除されるまでの tick（合戦将棋型。本将棋型は 0 = 時間では解除しない）
    public int TimeStopTicks => IsRealtime ? SecToTicks(Dur.TimeStopSec) : 0;

    // 停止世界の残り秒（切り上げ。合戦将棋型の時間停止中でなければ -1）
    public int TimeStopSecLeft(TimeStopState ts)
    {
        if (ts == null || !IsRealtime) return -1;
        return System.Math.Max(0, (int)System.Math.Ceiling(TicksToSec(TimeStopTicks - ts.Elapsed) - 1e-4));
    }

    // CPU（Lv level）が行動する間隔の tick（合戦将棋型。設定がなければ 1 秒）
    public int CpuIntervalTicks(int level)
    {
        float[] list = Ruleset.CpuIntervalSec;
        if (list == null || list.Length == 0) return SecToTicks(1f);
        int i = System.Math.Max(0, System.Math.Min(level, list.Length - 1));
        return System.Math.Max(1, SecToTicks(list[i]));
    }

    // 味方の CPU の駒が 1 枚ずつ動く間隔の tick（討伐任務。GameModeDef.AllyPieceIntervalSec）。0 なら 1 枚ずつではなく、席の全部の駒から 1 手ずつ（CpuIntervalTicks）
    public int AllyPieceIntervalTicks => PlayersControlKingOnly && Mode.AllyPieceIntervalSec > 0f ? System.Math.Max(1, SecToTicks(Mode.AllyPieceIntervalSec)) : 0;

    // 1 枚ずつ動くとき、同時に動く味方の駒の枚数の上限（0 なら制限なし。GameModeDef.AllyPieceActiveMax）
    public int AllyPieceActiveMax => Mode.AllyPieceActiveMax;

    // ------------------------------------------------------------
    //  表示
    // ------------------------------------------------------------

    // 画面上部の「第Nターン（第M手）」／「経過 m:ss」
    public string ProgressLabel
    {
        get
        {
            if (!IsRealtime) return match.Turn.Label;
            return $"{Ruleset.Name}　{ElapsedLabel}";
        }
    }

    // 合戦将棋型の経過時間「経過 m:ss」
    public string ElapsedLabel
    {
        get
        {
            int sec = Clock != null ? (int)TicksToSec(Clock.Time) : 0;
            return $"経過 {sec / 60}:{sec % 60:00}";
        }
    }
}

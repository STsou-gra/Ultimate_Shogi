using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

// 討伐任務（ボスバトル。Prototype の src/defs/modes/bossRaid.js・src/core/boss/）。GameSystem の続き（partial）。
//
//  ・モード「討伐任務」：プレイヤー 1 人（先手・盤の手前）対 ボス（後手の席。行動するのは Match/BossEngine.cs の AI）。戦闘型は合戦将棋型だけ。
//    対局の始め（Start）に、MatchSetup（棋譜の再生なら棋譜）のボスと編成で、自陣に駒を並べてボスを置く（SetupRaid）
//  ・ボスは駒ではない：盤の駒の配列には入れず、MatchState.Boss（BossState）が持つ（GameBoard.Boss からも引ける）。3×3 マス・HP 30
//  ・駒をボスのマスへ動かすと攻撃になり、駒は元のマスへ跳ね返る（MovePieceCore）。必殺技・魔法は 1 回の効果につき 1 回だけ当たる
//    （BeginBossEffect 〜 EndBossEffect の間の EffectHitBoss）。爆発・ファランクスの槍・狙撃も当たる。ダメージの表は Match/RaidRules.cs。
//    時間停止中のダメージは予定にして、時間が動き出してから与える（TimeStopKind.Boss）
//  ・ボスの AI・攻撃・手下（小赤鬼）は、盤面のシミュレーション（BoardSimulator.Boss.cs）と同じ BossEngine を使う
//    （ここは盤の読み書きと演出の通知だけ：BossHostImpl）。毎 tick、自動行動のあとに進める（RealtimeTick）。停止世界の間は進めない
//  ・勝敗：ボスの HP 0 → 討伐成功 ／ 王将が倒れた・王将の被弾がボスの上限 → 討伐失敗（ResolveKingLoss から ResolveRaid）
//    討伐成功なら、最後の討伐対象（ボス。大将軍は最後の兵）を倒した瞬間から RaidClearSlowmoSec 秒（実時間）スローモーションにしてから
//    結果画面へ移る（RaidClearSlowmoThenResult。ボスが倒れたときの爆発は BossView）
//  ・エナジー：1 秒ごとに +1（先手だけ）。移動・必殺技では増えない
//  ・見た目（盤上のボス・予告の範囲と残り秒・小赤鬼の矢印・HP のパネル）は BossView が BossEventRaised を受けて出す
// ここ（ダメージの当て方・勝敗・行動のあとの処理）を変えたら、BoardSimulator.Boss.cs も同じように変えること
public partial class GameSystem
{
    // ボスの攻撃で撃破された駒の消失の理由（PieceDefeat.Reason。演出で見分けるのに使う）
    public const string ReasonBossAttack = "ボスの攻撃";

    // ボス・手下の動きの通知（BossView・ログ用。盤面はもう変わっている）
    public event System.Action<BossEvent> BossEventRaised;

    // 討伐任務の対局か
    public bool IsRaid => match != null && match.Policy.IsRaid && match.HasBoss;
    // ボスの状態（討伐任務でなければ null）
    public BossState Boss => match != null && match.HasBoss ? match.Boss : null;
    public RaidState Raid => IsRaid ? match.Raid : null;
    // ボスの攻撃 atk の予告の秒数（古い版の棋譜の再生中は、その版の長さ）
    public float BossTelegraphSec(BossDef def, BossAttackDef atk) => def.TelegraphOf(atk, match != null && match.Policy.OldBossTelegraph);
    public BossDef BossDefinition => Boss != null ? Boss.Def : null;
    // 要塞（アドベンチャー形式のボス）の対局か（Match/FortressEngine.cs）。階層は Raid.floor（1〜FortressRules.BossFloor）
    public bool IsFortress => IsRaid && BossDefinition != null && BossDefinition.IsFortress && match.Raid != null && match.Raid.floor > 0;
    // 要塞の今の階層（要塞でなければ 0）
    // 月面要塞は、はじめから魔法も錬成も使えるので 0（階層は match.Raid.floor）
    public int FortressFloor => IsFortress && !match.Raid.moon ? match.Raid.floor : 0;
    // 要塞の階層が変わった・目標が進んだ（FortressView・案内文用）
    public event System.Action<BossEvent> FortressChanged;
    // (x, y) がボスのマスか（倒れたボスはどのマスも占めない）
    public bool BossAt(int x, int y) => match != null && match.BossAt(x, y);
    // 今の勝敗（討伐任務でなければ None）
    public RaidOutcome RaidOutcomeNow => IsRaid ? RaidResults.Of(match.Boss, TutorialKingEndless ? null : match.Raid, IsKingAlive(PlayerType.Player1), RequiredMinionsLeft) : RaidOutcome.None;
    // ボスの勝ちの条件で、まだ盤上に残っていてはいけない手下の数（大将軍：軍歩兵・軍銃兵。赤鬼王は 0）
    public int RequiredMinionsLeft => IsRaid && bossHost != null ? BossEngine<GamePiece>.RequiredMinionsLeft(bossHost) : 0;
    // 王将があと何回ボスの攻撃に耐えられるか
    public int KingHitsLeft
    {
        get
        {
            BossDef def = BossDefinition;
            return def != null && Raid != null ? Mathf.Max(0, def.KingMaxHits - 1 - Raid.kingHits) : 0;
        }
    }

    private List<ForgeRecipe> raidRecipes;   // 錬成できる駒（討伐任務は編成から決まる。基本対戦は全種類。以前の基本対戦の棋譜の再生だけ null = ForgeRecipeBook）
    private BossHostImpl bossHost;

    // ------------------------------------------------------------
    //  対局の準備（Start から）
    // ------------------------------------------------------------

    // この対局のモードを決める：棋譜の再生なら棋譜の設定、それ以外は MatchSetup（オンライン対戦は基本対戦）。
    // 討伐任務なら def にボス、formation に編成（正しくない編成なら、おまかせ配置にする）
    GameModeDef DecideStartMode(out BossDef def, out RaidFormation formation)
    {
        def = null;
        formation = null;
        if (IsOnlineMatch) return GameModes.Versus;
        if (MatchSetup.IsTutorial && !IsReplaying) return DecideTutorialMode(out def, out formation); // チュートリアル（GameSystem.Tutorial.cs）
        if (IsReplaying)
        {
            KifuFile k = replay.Kifu;
            if (k.config != null && (k.config.mode == GameModes.BossRaid.Id || GameModes.IsShogiRaidId(k.config.mode)))
            {
                def = k.BossDefinition; // 月面要塞は、棋譜の版によって仕組みが違う
                formation = k.setup;
            }
        }
        else if (MatchSetup.IsBossRaid)
        {
            def = MatchSetup.Boss;
            formation = MatchSetup.Formation;
        }
        if (def == null) return IsReplaying && replay.Kifu.OldVersus ? GameModes.VersusOld : GameModes.Versus;
        if (!def.Implemented)
        {
            Debug.LogWarning($"ボス「{def.Name}」はまだ遊べません。基本対戦として始めます");
            def = null;
            return GameModes.Versus;
        }
        if (def.IsShogiBoss)
        {
            // 棋士戦（本将棋型のボス）：プレイヤーは王将 1 枚だけ（GameSystem.ShogiBoss.cs）。難易度はモードで分かれる（棋譜の再生は棋譜のモード）。
            // 錬成駒は NORMAL だけ（MatchSetup.KishiFormation）。棋譜の錬成駒はそのまま使う（選べない種類は外す）
            GameModeDef shogiMode = IsReplaying ? GameModes.ById(replay.Kifu.config.mode) : MatchSetup.GameMode;
            if (!shogiMode.ShogiBoss) shogiMode = GameModes.ShogiRaid;
            bool forge = shogiMode.KishiLevel == KishiLevels.Normal && formation != null;
            formation = RaidRules.KishiFormation(forge ? formation.forgePicks : null);
            return shogiMode;
        }
        // 要塞・飛竜：王将 1 枚（5九）と錬成駒だけ。飛竜の棋譜の再生は、棋譜の配置のまま（駒を並べていたころの棋譜も同じように再生できる）
        if (def.IsFortress || def.KingOnlyStart && !IsReplaying) formation = RaidRules.KingStartFormation(formation, def); // 王将 1 枚（5九）と錬成駒だけ
        if (!RaidRules.IsValid(formation, def))
        {
            if (formation != null) Debug.LogWarning("討伐任務の編成が正しくないので、おまかせ配置で始めます：" + string.Join(" / ", RaidRules.Validate(formation, def, out _)));
            formation = new RaidFormation { pieces = RaidRules.AutoFormation(def) };
        }
        return GameModes.BossRaid;
    }

    // 討伐任務の準備（Prototype の setupRaid）：ボスを置き、編成を自陣に並べ、錬成できる駒を決める。後手（ボスの席）は魔法を持たない
    void SetupRaid(BossDef def, RaidFormation formation)
    {
        match.SetupRaid(def, formation);
        gameBoard.Boss = match.Boss;
        gameBoard.Raid = match.Raid; // 駒の番号を、ここから作った順に振る（編成 → ボスの席の初期配置）
        bossHost = new BossHostImpl(this);

        List<PieceSpawnData> layout = new List<PieceSpawnData>();
        foreach (RaidPlacement f in formation.pieces)
        {
            layout.Add(new PieceSpawnData { X = f.x, Y = f.y, type = f.type, player = PlayerType.Player1 });
        }
        gameBoard.UseLayout(layout);
        // ボスの席の初期配置の駒（大将軍の陣：軍銃兵・防壁・軍歩兵）。軍銃兵は置いたときに照準を選ぶ（対局の乱数。Prototype の setupRaid）
        BossEngine<GamePiece>.PlaceEnemies(bossHost, def);

        raidRecipes = BuildRaidRecipes(formation);
        if (player2 != null) player2.SetSkillDeck(EmptyDeck("Boss Seat Deck"));
        // 要塞：ボス（大魔王）は眠らせて、第 1 階層から始める（Match/FortressEngine.cs。マスを階層の形にして番兵を出す）
        if (def.IsFortress)
        {
            FortressEngine<GamePiece>.Begin(bossHost);
            if (FindAnyObjectByType<FortressView>() == null) new GameObject("FortressView").AddComponent<FortressView>();
            if (def.IsMoon && FindAnyObjectByType<MoonFortressView>() == null) new GameObject("MoonFortressView").AddComponent<MoonFortressView>();
        }
        // 飛竜：中立陣地と敵陣を空に見せる
        if (def.HasSky && FindAnyObjectByType<SkyView>() == null) new GameObject("SkyView").AddComponent<SkyView>();

        if (FindAnyObjectByType<BossView>() == null) Debug.LogWarning("ボスの見た目（BossView）がシーンにありません");
        Debug.Log($"討伐任務：{def.NameWithLevel(def.Level)}（HP {def.Hp}）。編成 {formation.pieces.Count} 枚（コスト {RaidRules.FormationCost(formation.pieces)} / {def.CostLimit}）・" +
                  $"錬成できる駒 {raidRecipes.Count} 種。王将はボスの攻撃に {def.KingMaxHits - 1} 回まで耐える");
    }

    static SkillDeck EmptyDeck(string name)
    {
        SkillDeck deck = ScriptableObject.CreateInstance<SkillDeck>();
        deck.name = name;
        deck.skills = new List<SkillDefinition>();
        for (int i = 0; i < SkillRanks.SlotCount; i++) deck.skills.Add(null);
        return deck;
    }

    // 錬成できる駒（RaidRules.ForgeRecipes）のレシピを作る。オリジナル駒は Resources/ForgeRecipeBook のレシピ（絵・説明つき）を使い、
    // 通常の駒は実行時に作る（コストは RaidRules.RegularForgeCost）
    List<ForgeRecipe> BuildRaidRecipes(RaidFormation formation) => BuildRecipes(RaidRules.ForgeRecipes(formation, BossDefinition));

    // 基本対戦・そのチュートリアル：錬成できる駒を討伐任務の決まりで作る（RaidRules.VersusForgeRecipes）。
    // 以前の基本対戦（VersusOld。版 20 までの棋譜の再生）は作らず、ForgeRecipeBook のまま
    void SetupVersusRecipes()
    {
        if (match.Mode != GameModes.VersusOld) raidRecipes = BuildRecipes(RaidRules.VersusForgeRecipes());
    }

    List<ForgeRecipe> BuildRecipes(List<RaidForgeOption> options)
    {
        List<ForgeRecipe> res = new List<ForgeRecipe>();
        if (forgeRecipeBook == null) forgeRecipeBook = ForgeRecipeBook.LoadDefault();
        foreach (RaidForgeOption o in options)
        {
            ForgeRecipe recipe = null;
            if (forgeRecipeBook != null)
            {
                foreach (ForgeRecipe r in forgeRecipeBook.recipes)
                {
                    if (r != null && r.pieceType == o.Type) recipe = r;
                }
            }
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<ForgeRecipe>();
                recipe.name = $"Raid_{o.Type}_Recipe";
                recipe.pieceType = o.Type;
                recipe.label = o.Label;
                recipe.cost = o.Cost;
                recipe.description = $"{RaidRulesBook.PieceText(o.Type, false)}。";
            }
            res.Add(recipe);
        }
        return res;
    }

    // ------------------------------------------------------------
    //  盤の読み書き（BossEngine へ渡す）
    // ------------------------------------------------------------

    sealed class BossHostImpl : IBossHost<GamePiece>
    {
        readonly GameSystem sys;

        public BossHostImpl(GameSystem sys)
        {
            this.sys = sys;
        }

        public BossState Boss => sys.match.Boss;
        public RaidState Raid => sys.match.Raid;
        public int Now => sys.match.Clock != null ? sys.match.Clock.Time : 0;
        public bool IsOver => !sys.IsInTurn;
        public double NextRandom() => sys.match.Rng.Next();
        public bool DashHitsLandingOnly => sys.match.Policy.DashHitsLandingOnly;
        public bool OldBossTelegraph => sys.match.Policy.OldBossTelegraph;
        public bool OldBossAim => sys.match.Policy.OldBossAim;
        public bool OldMoonSpin => sys.match.Policy.OldMoonSpin;
        public bool OldSkyFloor3 => sys.match.Policy.OldSkyFloor3;

        public bool IsBlocked(int x, int y) => sys.Cells != null && sys.Cells.IsBlocked(x, y);
        public bool CanHitWall(int x, int y) => sys.Cells != null && sys.Cells.CanHitWall(x, y);
        public void HitWallCell(int x, int y, string by) => sys.HitWallCell(x, y, by);
        public bool IsHazard(int x, int y) => sys.Cells != null && sys.Cells.IsHazard(x, y);

        public bool IsPlainCell(int x, int y)
        {
            BoardCell c = sys.Cells != null ? sys.Cells.At(x, y) : null;
            return c != null && c.State == CellState.Normal && !c.HasTrap && !sys.Cells.NoPlace(x, y);
        }

        public GamePiece PieceAt(int x, int y) => sys.gameBoard.GetPieceAt(x, y);
        public bool IsAlive(GamePiece p) => p != null && sys.gameBoard.GetPieceAt(p.X, p.Y) == p;
        public PieceType TypeOf(GamePiece p) => p.type;
        public PlayerType OwnerOf(GamePiece p) => p.player;
        public int XOf(GamePiece p) => p.X;
        public int YOf(GamePiece p) => p.Y;
        public bool HasShield(GamePiece p) => p.hasShield;
        public bool HasWing(GamePiece p) => PieceRules.HasWing(p);
        public bool IsInvincible(GamePiece p) => PieceRules.IsInvincible(p);
        public void ReflectTo(GamePiece attacker, GamePiece p) => sys.Reflect(p, attacker);
        public bool IsUndead(GamePiece p) => p.isUndead;
        public bool UsesBattleMagicRules => sys.match.Policy.UsesBattleMagicRules;
        public bool HasTrap(int x, int y) => sys.Cells != null && sys.Cells.At(x, y) is BoardCell c && c.HasTrap;
        public void SpringTrap(int x, int y) => sys.Cells.SpringTrap(x, y);
        public bool IsStuck(GamePiece p) => p.stuckUntil > 0;
        public bool IsCountering(GamePiece p) => PieceRules.IsCountering(p);
        public void CounterTo(GamePiece attacker, GamePiece p) => sys.CounterAttack(p, attacker, PlayerType.Player2);
        public int HpOf(GamePiece p) => p.hp;
        public int SerialOf(GamePiece p) => p.serial;
        public MinionData GetMinion(GamePiece p) => p.minion;
        public void SetMinion(GamePiece p, MinionData d) => p.minion = d;

        public void Explode(GamePiece bomb) => sys.Explode(bomb.X, bomb.Y, 0f);
        public void BreakShield(GamePiece p) => sys.BreakShield(p, null, PlayerType.Player2);
        public void VanishUndead(GamePiece p) => sys.VanishPiece(p, ReasonUndeadRest);
        public bool DamageGiant(GamePiece p, string by) => sys.HitGiant(p, by);

        public void Smash(GamePiece p)
        {
            PlayerType owner = p.player;
            PieceType type = p.type;
            sys.RemoveDefeatedPiece(new PieceDefeat(p, DefeatKind.Vanish, null, ReasonBossAttack));
            sys.AddPoint(owner, PieceValues.Of(type)); // 持ち主が駒の価値ぶんのエナジーを得る（誰の持ち駒にもならない）
        }

        public void Destroy(GamePiece p)
        {
            sys.RemoveDefeatedPiece(new PieceDefeat(p, DefeatKind.Vanish, null, ReasonBossAttack));
        }

        public void Relocate(GamePiece p, int x, int y)
        {
            bool fromFire = sys.Cells != null && sys.Cells.IsBurning(p.X, p.Y);
            if (PieceRules.IsGiant(p)) sys.gameBoard.MoveGiant(p, x, y);
            else
            {
                sys.gameBoard.UpdateBoardData(p.X, p.Y, x, y);
                p.X = x;
                p.Y = y;
            }
            sys.AnimatePieceMove(p, GameHelper.CalcPanelLocation(x, y));
            sys.EnterCell(p, x, y, fromFire);
        }

        public bool Ignite(int x, int y, int ticks)
        {
            return sys.Cells != null && ticks > 0 && sys.Cells.SetBurningUntil(x, y, Now + ticks);
        }

        public GamePiece SpawnMinion(PieceType type, int x, int y)
        {
            return sys.gameBoard.SpawnPiece(type, PlayerType.Player2, x, y);
        }

        // 要塞：マスを階層の形にする（階層にないマスは破壊。見た目は BoardCellView が描き直し、FortressView が奈落で覆う）
        public void SetFloorCells(bool[] open)
        {
            sys.match.Meteors.Clear(); // 前の階層に落ちてくる途中だった隕石・飛んでいた攻撃は消える
            sys.match.Strikes.Clear();
            sys.match.BlackHoles.Clear();
            if (sys.Cells == null) return;
            List<CellSnapshot> list = new List<CellSnapshot>();
            for (int x = 0; x < BoardCells.Size; x++)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    int i = GameHelper.CalcPanelNum(x, y);
                    if (i >= 0 && i < open.Length && open[i]) continue;
                    list.Add(new CellSnapshot { x = x, y = y, state = CellState.Broken, burnUntil = -1, trap = -1, wall = -1 });
                }
            }
            sys.Cells.Restore(list);
        }

        public int HandCount(PlayerType owner, PieceType type)
        {
            Player p = sys.PlayerOf(owner);
            return p != null && p.Hand.TryGetValue(type, out int n) ? n : 0;
        }

        public void AddToHand(PlayerType owner, PieceType type) => sys.GiveHandPiece(owner, type);

        public void ReturnToHand(GamePiece p)
        {
            if (!IsAlive(p)) return;
            PlayerType owner = p.player;
            PieceType type = p.type;
            sys.RemoveDefeatedPiece(new PieceDefeat(p, DefeatKind.Vanish, null, ReasonFortressFloor));
            sys.GiveHandPiece(owner, type);
        }

        // ---- 月面要塞（Match/MoonFortressEngine.cs）

        public void Immobilize(GamePiece p, int ticks) => p.cooldownUntilTick = Mathf.Max(p.cooldownUntilTick, sys.match.Clock.Tick + ticks);
        public void RaiseShield(GamePiece p) => sys.GiveShield(p);

        public bool BuildWall(int x, int y)
        {
            return IsPlainCell(x, y) && !sys.gameBoard.HasPieceAt(x, y) && !sys.gameBoard.BossAt(x, y) && sys.Cells.SetWall(x, y, PlayerType.Player2);
        }

        public void ShiftCells(List<MatchSquare> from, List<MatchSquare> to)
        {
            List<Vector2Int> a = from.ConvertAll(c => (Vector2Int)c), b = to.ConvertAll(c => (Vector2Int)c);
            List<GamePiece> riders = new List<GamePiece>();
            foreach (Vector2Int c in a)
            {
                GamePiece p = sys.gameBoard.GetPieceAt(c.x, c.y);
                if (p != null && !riders.Contains(p)) riders.Add(p);
            }
            sys.gameBoard.RearrangePieces(a, b);
            if (sys.Cells != null) sys.Cells.Rearrange(a, b);
            foreach (GamePiece p in riders) sys.RidePiece(p); // 床と一緒に滑らせる
        }

        public bool SetWing(GamePiece p, bool on)
        {
            if (p.hasWing == on) return false;
            p.hasWing = on; // 天使駒の翼・めった斬りで失う翼（魔法「翼」の演出は出さない）
            return true;
        }

        public void RestoreTranscendent()
        {
            sys.match.RestoreTranscendent(PlayerType.Player1, sys.match.IsTranscendentUnlocked(PlayerType.Player1), false);
            sys.UpdateActivePlayerSkillUI();
        }

        public void Emit(BossEvent e)
        {
            if (e.Body == 0) e.Body = Boss.moon.bodyNo;
            sys.OnBossEvent(e);
        }
    }

    // 動く床に乗った駒を、今のマスまで滑らせる（月面要塞の第 3 階層。自分で動いている途中なら、その動きは今のマスで終わらせる）
    void RidePiece(GamePiece p)
    {
        Transform t = p.transform;
        Vector2 to = GameHelper.CalcPanelLocation(p.X, p.Y);
        DOTween.Kill(t, true); // 駒の移動（PieceMoveAnimator）は駒の Transform を目印にしている
        t.DOLocalMove(new Vector3(to.x, to.y, t.localPosition.z), MoonFortressView.IslandMoveSec).SetEase(MoonFortressView.IslandEase).SetId(t).SetLink(p.gameObject);
    }

    // 要塞で、階層を進むときに持ち駒へ戻した駒の消失の理由（PieceDefeat.Reason）
    public const string ReasonFortressFloor = "階層の移動";

    // 要塞の階層が変わった：開いていた錬成・魔法のメニューと対象の選択を閉じる（盤の形が変わるので、選んでいたマスは使えない）
    void CancelFortressInput()
    {
        if (targetSelection != null) CancelTargetSelection();
        ResetDirectMenus();
    }

    // 持ち駒に 1 枚加えて、持ち駒の表示を直す（要塞：番兵を倒したときの歩・階層を進むときに戻した駒。取った駒の決まりは見ない）
    void GiveHandPiece(PlayerType owner, PieceType type)
    {
        Player p = PlayerOf(owner);
        if (p == null || type == PieceType.King) return;
        p.AddPieceToHand(type);
        if (Hud != null && CurrentPlayer != null)
        {
            Hud.UpdateActiveHandDisplay(ActiveSide, CurrentPlayer.Hand);
        }
    }

    // ボス・手下の動きの通知：ログ・案内文を出して、BossView へ渡す
    void OnBossEvent(BossEvent e)
    {
        boardChangedThisStep = true;
        BossDef def = BossDefinition;
        string boss = def != null ? def.PieceName : "ボス";
        string attack = def != null ? def.TextOf(BossAttacks.NameOf(e.Attack)) : BossAttacks.NameOf(e.Attack); // 手下の呼び名（小赤鬼）は難易度に合わせる
        switch (e.Type)
        {
            case BossEventType.FloorStart:
            {
                CancelFortressInput();
                string unlock = FortressRules.UnlockText(e.Hits, def);
                Debug.Log($"[Fortress] {FortressRules.FloorHeading(e.Hits, def)}：{e.Text}");
                ShowSeatNotice(PlayerType.Player1, $"【{def.Name} {FortressRules.FloorHeading(e.Hits, def)}】 {(string.IsNullOrEmpty(unlock) ? "" : unlock + "\n")}{e.Text}");
                FortressChanged?.Invoke(e);
                if (e.Hits == FortressRules.BossFloor) PlayFortressBossIntro(); // 最上階：ボスの登場演出（GameSystem.Opening.cs）
                break;
            }
            case BossEventType.FloorOpen:
                Debug.Log($"[Fortress] 第 {e.Hits} 階層の出口が開いた");
                ShowSeatNotice(PlayerType.Player1, $"【{def.Name}】 {e.Text}");
                FortressChanged?.Invoke(e);
                break;
            case BossEventType.FloorProgress:
                Debug.Log($"[Fortress] {e.Text}");
                FortressChanged?.Invoke(e);
                break;
            // ---- 月面要塞（Match/MoonFortressEngine.cs）
            case BossEventType.MoonBody:
                Debug.Log($"[Moon] {e.Text}が現れた（HP {e.Hp} / {e.MaxHp}）");
                if (e.Body > 1) break; // 巨天使 4 体の通知は、1 体目のときにまとめて出す
                if (def != null && (def.Id == BossDefs.MoonSentinel.Id || def.Id == BossDefs.SkyGiant.Id)) ShowSeatNotice(PlayerType.Player1, $"【{def.Name}】 {e.Text}が{(e.Body > 0 ? $" {Boss.moon.bodyMax} 体" : "")}現れた！"); // ほかは階層の始めの通知に出ている
                break;
            case BossEventType.MoonBodyDown:
                Debug.Log($"[Moon] {e.Text}を倒した");
                break;
            case BossEventType.MoonHeal:
                Debug.Log("[Moon] 回復アイテム：王将の HP が全回復し、超常魔法をもう一度使えるようになった");
                ShowSeatNotice(PlayerType.Player1, "王将の HP が全回復！ 超常魔法をもう一度使える");
                break;
            case BossEventType.WingLost:
                Debug.Log($"[Sky] ({e.At.x}, {e.At.y}) の駒が翼状態を失った");
                ShowSeatNotice(PlayerType.Player1, "めった斬りで翼を失った！");
                break;
            case BossEventType.MoonBarrier:
                Debug.Log($"[Moon] {boss}がバリアを張った（{MoonRules.BarrierHp} ダメージか {MoonRules.BarrierSec:0} 秒で消える）");
                ShowSeatNotice(PlayerType.Player1, $"【{boss}】 バリアを張った！ {MoonRules.BarrierHp} ダメージで破壊できる");
                break;
            case BossEventType.MoonBarrierEnd:
                Debug.Log($"[Moon] {boss}のバリアが{(e.Locked ? "壊れた" : "消えた")}");
                break;
            case BossEventType.MoonStun:
                Debug.Log($"[Moon] ({e.At.x}, {e.At.y}) の駒が{(e.Hits == MoonZoneKind.Ice ? "氷漬けになった" : "しびれた")}");
                break;
            case BossEventType.Telegraph:
            {
                Debug.Log($"[Boss] {boss}：「{attack}」の予告（{e.Sec:0} 秒後。{(e.Cells != null ? $"範囲 {e.Cells.Count} マス" : e.Text)}）");
                if (def != null && def.IsMoonBody) break; // 月面要塞の番人など：攻撃の間隔が短いので、通知は出さない（ボスのパネルに技の名前が出る）
                ShowSeatNotice(PlayerType.Player1, $"【{boss}】 「{attack}」が来る！"); // 範囲は盤に、残り秒数は盤の上の帯に出る
                break;
            }
            case BossEventType.Attack:
                Debug.Log($"[Boss] {boss}：「{attack}」（{e.Hits} 枚に当たった）");
                break;
            case BossEventType.KingHit:
                // 画面には通知を出さない（ボスのパネルの王将の HP のバーが減って揺れる・盤に「-1」が出る。BossView）
                Debug.Log($"[Boss] 王将が{(e.Attack == BossAttacks.BurnId ? "炎上マスに入った" : e.Attack == BossAttacks.BlastId ? "火薬を踏んだ" : "ボスの攻撃を受けた")}（HP {Mathf.Max(0, e.Max - e.Hits)} / {e.Max}）");
                break;
            case BossEventType.Damaged:
                if (e.Source.magic == RaidRules.BlackHoleId && e.Hp % 10 != 0) break; // 0.1 秒ごとに当たるので、10 ごとに出す
                Debug.Log($"[Boss] {boss}に {e.Amount} ダメージ（{RaidRules.HitLabel(e.Source)}。HP {e.Hp} / {e.MaxHp}）");
                break;
            case BossEventType.Defeated:
                Debug.Log(def != null && def.IsMoonBody ? $"[Boss] {boss}の HP が 0 になった" : $"[Boss] {boss}を討伐した！");
                break;
            case BossEventType.MinionSpawned:
                Debug.Log($"[Boss] ({e.At.x}, {e.At.y}) に{(e.Piece is GamePiece mp ? PieceNames.Full(mp.type) : "手下")}が現れた");
                break;
            case BossEventType.GuardStart:
                Debug.Log($"[Boss] {boss}：「{attack}」（{e.Sec:0.#} 秒間、{boss}へのダメージが 0）");
                if (def != null && def.IsMoonBody) break;
                ShowSeatNotice(PlayerType.Player1, $"【{boss}】 「{attack}」！ {e.Sec:0} 秒間 無敵");
                break;
            case BossEventType.Stunned:
            {
                bool pit = e.Text == PitfallRules.StuckText;
                Debug.Log($"[Boss] {boss}：{(pit ? "落とし穴にはまって" : "体勢を崩して")} {e.Sec:0} 秒間{(pit ? "動けない" : "気絶する")}");
                ShowSeatNotice(PlayerType.Player1, pit ? $"【{boss}】 落とし穴にはまった！ {e.Sec:0} 秒間 動けない" : $"【{boss}】 体勢を崩した！ {e.Sec:0} 秒間 気絶");
                break;
            }
            case BossEventType.BreathStart:
                Debug.Log($"[Boss] {boss}：「{attack}」（{e.Sec:0} 秒間。範囲 {e.Cells.Count} マス）");
                break;
            case BossEventType.BreathEnd:
                Debug.Log($"[Boss] {boss}：「{attack}」が終わり、{e.Cells.Count} マスが {e.Sec:0} 秒間炎上する");
                break;
            case BossEventType.Guarded:
                Debug.Log($"[Boss] {boss}が攻撃を防いだ（{RaidRules.HitLabel(e.Source)}。0 ダメージ）");
                break;
            case BossEventType.Deployed:
                Debug.Log($"[Boss] {boss}：「{attack}」（{(e.Cells != null ? e.Cells.Count : 0)} 体）");
                break;
            case BossEventType.GunnerShot:
                Debug.Log($"[Boss] ({e.From.x}, {e.From.y}) の軍銃兵が ({e.At.x}, {e.At.y}) を撃った（{(e.Hits > 0 ? "命中" : "外れ")}）");
                break;
            case BossEventType.WallHit:
                Debug.Log($"[Boss] ({e.At.x}, {e.At.y}) の防壁が{(string.IsNullOrEmpty(e.Text) ? "" : e.Text + "の")}攻撃を受けた（HP {e.Hp} / {e.MaxHp}）");
                break;
            case BossEventType.WallBroken:
                Debug.Log($"[Boss] ({e.At.x}, {e.At.y}) の防壁が崩れた");
                break;
        }
        BossEventRaised?.Invoke(e);
    }

    // ボスの AI と手下を 1 tick 進める（RealtimeTick から。停止世界の間は呼ばれない）
    void TickBoss()
    {
        if (!IsRaid || timeStop != null || bossHost == null) return;
        RefillTutorialHp(); // 自由練習の HP 無限（GameSystem.Tutorial.cs。本番では何もしない）
        if (IsTutorialBossResting) return; // チュートリアル：ボスが動く課題・自由練習のほかは、ボスも手下も動かない
        BossEngine<GamePiece>.Tick(bossHost);
    }

    // ------------------------------------------------------------
    //  防壁（Prototype の effects.js の hitWall・board.js の isShieldedByWall）。BoardSimulator の HitWall・BoardSnapshot.IsShieldedByWall と同じ
    // ------------------------------------------------------------

    // 防壁が崩れたときの消失の理由（PieceDefeat.Reason。演出で見分けるのに使う）
    public const string ReasonWallBroken = "防壁の崩壊";

    // 防壁の後ろの守り：(x, y) のボスの席の駒が、同じ筋で手前にある防壁に守られているか（討伐任務でなければ false）
    public bool IsShieldedByWall(int x, int y) => IsRaid && gameBoard.IsShieldedByWall(x, y);

    // 駒 q がプレイヤーの攻撃の当たらない駒か（盤上にいて、防壁に守られている）
    bool IsUntouchable(GamePiece q)
    {
        return q != null && IsRaid && gameBoard.GetPieceAt(q.X, q.Y) == q && gameBoard.IsShieldedByWall(q.X, q.Y);
    }

    // 防壁 w がプレイヤーの攻撃を受けた：何で当てても 1 回につき WallRules.DamagePerHit だけ HP が減り、0 になったら崩れて盤から消える
    // （持ち駒にならない。プレイヤーがエナジーを得る）。by は攻撃の名前（演出・ログ用）。崩れたら true。
    // 時間停止中は予定（TimeStopKind.Wall）にして、時間が動き出してから HP を減らす
    public bool HitWall(GamePiece w, string by)
    {
        if (w == null || !IsOnBoard(w) || !PieceRules.IsWallPiece(w.type)) return false;
        MatchSquare at = new MatchSquare(w.X, w.Y);
        if (timeStop != null)
        {
            AddPending(new TimeStopPending { Kind = TimeStopKind.Wall, Target = w, TargetType = w.type, Reason = by ?? "", At = new Vector2Int(w.X, w.Y), BossHit = bossEffectActive ? bossEffectHit : default(BossHit) }, "防壁に攻撃");
            return false;
        }
        w.hp = Mathf.Max(0, (w.hp > 0 ? w.hp : WallRules.MaxHp) - WallRules.DamagePerHit * WallDamageRate);
        float delay = ActiveSpecial != null ? Mathf.Max(0f, ActiveSpecial.HitTime) : Mathf.Max(captureFxDelay, enterCellFxDelay);
        pendingActionFxTime = Mathf.Max(pendingActionFxTime, delay + 0.3f);
        OnBossEvent(new BossEvent { Type = BossEventType.WallHit, Piece = w, At = at, Hp = w.hp, MaxHp = WallRules.MaxHp, Text = by, Sec = delay });
        if (w.hp > 0) return false;
        OnBossEvent(new BossEvent { Type = BossEventType.WallBroken, Piece = w, At = at, Sec = delay });
        PieceDefeat defeat = new PieceDefeat(w, DefeatKind.Vanish, null, ReasonWallBroken);
        GainMinionEnergy(defeat);
        RemoveDefeatedPiece(defeat);
        return true;
    }

    // ------------------------------------------------------------
    //  ボスへのダメージ（Prototype の damage.js の damageBoss・hitBossCells、context.js の hitBoss）
    // ------------------------------------------------------------

    // ボスにダメージを与える。与えた（時間停止中は予定にした）ダメージを返す。
    // fxDelay は攻撃が届くまでの秒数（時間停止中に、当たった火花を出す時刻だけに使う）
    public int DamageBoss(BossHit hit, Vector2Int at, float fxDelay = 0f)
    {
        BossState b = Boss;
        if (b == null || (b.hp <= 0 && !b.IsAlive) || bossHost == null) return 0;
        if (timeStop != null)
        {
            // 時間停止中：ダメージの予定にして、時間が動き出してから与える
            int planned = RaidRules.BossDamage(b.Def, hit);
            if (planned <= 0) return 0;
            AddPending(new TimeStopPending { Kind = TimeStopKind.Boss, BossHit = hit, At = at, FxDelay = fxDelay }, $"{(b.Def != null ? b.Def.Name : "ボス")}に {planned} ダメージ");
            return planned;
        }
        return BossEngine<GamePiece>.Damage(bossHost, hit, at);
    }

    // マスの一覧がボスに重なれば、1 回だけダメージを与える（爆発・ファランクスの槍）。与えたダメージを返す。
    // 巨天使は、重なった体のそれぞれに 1 回ずつ
    public int HitBossCells(IEnumerable<Vector2Int> cells, BossHit hit)
    {
        int done = 0;
        return HitBossCells(cells, hit, ref done);
    }

    // done：もう当てた体（番号のビット）。ダメージを与えた体を足す
    int HitBossCells(IEnumerable<Vector2Int> cells, BossHit hit, ref int done)
    {
        if (Boss == null || !Boss.IsAlive || cells == null) return 0;
        int tried = done, sum = 0;
        foreach (Vector2Int c in cells)
        {
            int no = Boss.BodyNoAt(c.x, c.y);
            if (no < 0 || (tried & (1 << no)) != 0) continue;
            tried |= 1 << no;
            int dealt = DamageBoss(hit, c);
            if (dealt > 0) done |= 1 << no;
            sum += dealt;
        }
        return sum;
    }

    private bool bossEffectActive;   // 必殺技・魔法の効果の途中か
    private int bossEffectDone;      // その効果でもう当てたボスの体（番号のビット。1 回の効果につき、体ごとに 1 回だけ）
    private BossHit bossEffectHit;   // その効果のダメージの種類

    // 必殺技・魔法の効果の始まり・終わり（ExecuteSpecial・ExecuteSkill とその合戦将棋型の分から）
    void BeginBossEffect(BossHit hit)
    {
        bossEffectActive = true;
        bossEffectDone = 0;
        bossEffectHit = hit;
    }

    void EndBossEffect()
    {
        bossEffectActive = false;
        bossEffectDone = 0;
    }

    // 今の必殺技・魔法の範囲 cells がボスに重なれば、この効果で 1 回だけダメージを与える（Prototype の ctx.hitBoss）。当てたら true
    public bool EffectHitBoss(IEnumerable<Vector2Int> cells)
    {
        if (!bossEffectActive || Boss == null) return false;
        return HitBossCells(cells, bossEffectHit, ref bossEffectDone) > 0;
    }

    // 駒 p がボスのマス (x, y) へ入ろうとした（必殺技の突進・跳躍、押し出し、アンデッドの移動）：攻撃して元のマスに残る。
    // 必殺技・魔法の効果の途中（viaEffect）なら、その技のダメージで 1 回だけ。それ以外は駒の種類のダメージ
    public void AttackBossByStep(GamePiece p, int x, int y, bool viaEffect)
    {
        Vector2Int at = new Vector2Int(x, y);
        if (viaEffect && bossEffectActive) EffectHitBoss(new[] { at });
        else DamageBoss(BossHit.OfPiece(p.type, p.isPromoted), at);
    }

    // 駒 p の前方 1×3 マスにボスがいるか（Prototype の MagicKit.frontHasBoss）
    public bool FrontHasBoss(GamePiece p)
    {
        if (Boss == null || p == null) return false;
        return gameBoard.BossOverlap(MagicKit.FrontSquares(gameBoard, p)).HasValue;
    }

    // ------------------------------------------------------------
    //  勝敗
    // ------------------------------------------------------------

    // 討伐任務の勝敗が決まっていれば対局を終える（討伐成功＝先手の勝ち ／ 討伐失敗＝後手の勝ち）。終わったら true
    bool ResolveRaid()
    {
        RaidOutcome o = RaidOutcomeNow;
        if (o == RaidOutcome.None) return false;
        if (currentState == GameState.GameOver) return true;
        if (IsTutorial) return EndTutorialBout(o == RaidOutcome.Cleared ? PlayerType.Player2 : PlayerType.Player1, false); // 終局にしない（GameSystem.Tutorial.cs）
        int ticks = match.Clock != null ? match.Clock.Time : 0;
        BossDef def = BossDefinition;
        GameResult.Raid = new RaidResultInfo
        {
            BossId = def != null ? def.GroupId : "", // 難易度違いの定義は元のボスにそろえる（ランキング・絵）。難易度は Level
            Level = def != null ? def.Level : 0,
            BossName = def != null ? def.Name : "ボス",
            Outcome = o,
            TimeTicks = ticks,
            BossHp = def != null && def.IsMoonBody ? BossDefs.MainOf(def).Hp : Boss.hp, // 月面要塞：途中の階層で倒れたら、月王は無傷
            BossMaxHp = def != null && def.IsMoonBody ? BossDefs.MainOf(def).Hp : Boss.maxHp,
            KingHits = Raid.kingHits,
        };
        Debug.Log(o == RaidOutcome.Cleared
            ? $"討伐成功！ {GameResult.Raid.BossName}を倒した（クリアタイム {RaidResults.TimeLabel(ticks)}）"
            : $"討伐失敗……（{(o == RaidOutcome.KingLost ? "王将が倒れた" : "王将がボスの攻撃に耐えきれなかった")}。{RaidResults.TimeLabel(ticks)}・ボスの残り HP {Boss.hp}）");
        EndGame(o == RaidOutcome.Cleared ? PlayerType.Player1 : PlayerType.Player2);
        return true;
    }

    // ------------------------------------------------------------
    //  討伐成功のスローモーション
    // ------------------------------------------------------------

    // 最後の討伐対象を倒した瞬間から、結果画面へ移るまでのスローモーションの長さ（実時間の秒）と、その間の時間の速さ
    public const float RaidClearSlowmoSec = 3f;
    const float RaidClearTimeScale = 0.25f;
    private bool raidClearSlowmo;   // スローモーションの途中か

    // 結果画面へ移る前に、討伐成功のスローモーションを見せるか（討伐任務で、討伐成功した）
    bool WantsRaidClearSlowmo => IsRaid && !isDraw && GameResult.Raid != null && GameResult.Raid.Cleared;

    // 時間をゆっくりにして（演出・爆発・駒の動きは Time.timeScale に従う。対局はもう終わっているので盤面は変わらない）、
    // RaidClearSlowmoSec 秒（実時間）待ってから、速さを戻して結果画面へ
    System.Collections.IEnumerator RaidClearSlowmoThenResult()
    {
        raidClearSlowmo = true;
        Time.timeScale = RaidClearTimeScale;
        yield return new WaitForSecondsRealtime(RaidClearSlowmoSec);
        Time.timeScale = 1f;
        raidClearSlowmo = false;
        sceneManager.GameOver();
    }

    // シーンを離れる（GameSystem.OnDestroy から）：スローモーションの途中なら速さを戻す（展示の巻き戻し・タイトルへ）
    void OnDestroyRaidClear()
    {
        if (!raidClearSlowmo) return;
        Time.timeScale = 1f;
        raidClearSlowmo = false;
    }

    // ボスの席（後手）の Controller：何もしない（その席はキーで操作できない。行動するのは BossEngine）
    sealed class BossSeatController : IRealtimeSeatController
    {
        public IEnumerable<MatchAction> RealtimeActions(GameSystem system, PlayerType seat) => null;
        public void OnRejected(GameSystem system, MatchAction action, string reason) { }
        public void OnAction(GameSystem system, MatchAction entry) { }
    }

    private readonly BossSeatController bossSeat = new BossSeatController();

    // ボスの席に、何もしない Controller を付ける（対局の始め・棋譜の再生が終わったあと）
    void AttachBossSeat()
    {
        if (IsRaid && IsRealtime && SeatController(PlayerType.Player2) == null) SetSeatController(PlayerType.Player2, bossSeat);
    }
}

// 討伐任務の結果（結果画面へ渡す。GameResult.Raid）
public class RaidResultInfo
{
    public string BossId;
    public string BossName;
    public RaidOutcome Outcome;
    public int TimeTicks;      // 対局の時間（tick。クリアタイム）
    public int BossHp;
    public int BossMaxHp;
    public int KingHits;

    // 棋士戦（本将棋型のボス）：時間・HP の代わりに、決着したターン数と決着の理由を出す
    public bool Shogi;
    public int Turns;
    public string Reason = "";
    public int Level;          // 難易度（KishiLevels。難易度のないボスは 0）
    public string LevelLabel => KishiLevels.Label(Level);

    public bool Cleared => Outcome == RaidOutcome.Cleared;
    public string TimeLabel => RaidResults.TimeLabel(TimeTicks);
}

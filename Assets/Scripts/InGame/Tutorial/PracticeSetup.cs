using System.Collections.Generic;
using System.Linq;

// 自由練習の相手
public enum PracticeFoe
{
    Akaoni,          // 赤鬼王・黄鬼王・黒鬼王
    Daishogun,       // 大将軍
    Maou,            // 要塞の第 5 階層のボス（大魔王・天空王・月王）
    Hiryu,           // 飛竜
    Kishi,           // 棋士（本将棋型）
    KassenPieces,    // ふつうの将棋の駒（合戦将棋型）
    HonshogiPieces,  // ふつうの将棋の駒（本将棋型）
    KassenNone,      // だれもいない（合戦将棋型。討伐任務の操作）
    HonshogiNone,    // だれもいない（本将棋型）
}

// 自由練習の盤（討伐任務のボスごとの地形）
public enum PracticeField { Plain, Camp, Sky, Floor1, Floor2, Floor3, Floor4, SkyFort, MoonFort }

// ボスの HP
public enum PracticeBossHp { Practice, Real, Endless }

// 自由練習の設定 1 つ分（相手・難易度・盤・HP・駒の配置）と、それから作る局面。
// 設定の画面は TutorialDirector.Setup.cs、駒の配置の画面は PracticePlacementView
public class PracticeConfig
{
    public const int PracticeHp = 30; // 練習用の HP（倒して並べ直すところまで試せるように、本番より少なくする）

    public PracticeFoe Foe = PracticeFoe.Akaoni;
    public int Level;                       // ボス・棋士は KishiLevels、将棋の駒は CpuLevels
    public PracticeField Field = PracticeField.Plain;
    public PracticeBossHp BossHp = PracticeBossHp.Practice;
    public bool KingEndless;                // ボスの攻撃を何回受けても、王将が倒れない
    public bool FoeMoves = true;
    public List<PieceSnapshot> Placement;   // 自分で決めた配置（null：相手と盤に合わせた、最初の配置）

    public PracticeConfig Clone()
    {
        PracticeConfig c = (PracticeConfig)MemberwiseClone();
        c.Placement = Placement != null ? Copy(Placement) : null;
        return c;
    }

    // ------------------------------------------------------------
    //  相手
    // ------------------------------------------------------------

    // 討伐任務の盤（ボスの席がある対局）で遊ぶか
    public bool IsRaid => Foe <= PracticeFoe.Hiryu || Foe == PracticeFoe.KassenNone;
    public bool HasBoss => Foe <= PracticeFoe.Hiryu;
    public bool HasNobody => Foe == PracticeFoe.KassenNone || Foe == PracticeFoe.HonshogiNone;
    public bool IsHonshogi => Foe == PracticeFoe.Kishi || Foe == PracticeFoe.HonshogiPieces || Foe == PracticeFoe.HonshogiNone;

    // 盤のシーンを読み直さずに切り替えられる組（戦闘型・モードが同じ）
    public string World => IsRaid ? "raid" : Foe == PracticeFoe.Kishi ? "kishi" + Level : IsHonshogi ? "honshogi" : "kassen";

    // 盤上のボスの定義（だれもいない討伐任務の盤は、赤鬼王の定義を借りて眠らせる）。ボスの席のない対局は null
    public BossDef Boss
    {
        get
        {
            switch (Foe)
            {
                case PracticeFoe.Akaoni: return BossDefs.OfLevel(BossDefs.Akaoni, Level);
                case PracticeFoe.Daishogun: return BossDefs.OfLevel(BossDefs.Daishogun, Level);
                case PracticeFoe.Maou: return BossDefs.OfLevel(BossDefs.Yousai, Level);
                case PracticeFoe.Hiryu: return BossDefs.OfLevel(BossDefs.Hiryu, Level);
                case PracticeFoe.KassenNone: return BossDefs.Akaoni;
                default: return null;
            }
        }
    }

    // 相手の名前（難易度で名前の変わるボスは、その名前）
    public string FoeName
    {
        get
        {
            switch (Foe)
            {
                case PracticeFoe.Kishi: return "棋士";
                case PracticeFoe.KassenPieces: return "将棋の駒（合戦将棋型）";
                case PracticeFoe.HonshogiPieces: return "将棋の駒（本将棋型）";
                case PracticeFoe.KassenNone: return "だれもいない（合戦将棋型）";
                case PracticeFoe.HonshogiNone: return "だれもいない（本将棋型）";
                default: return Boss.PieceName;
            }
        }
    }

    // 倒す相手の呼び名（「○○を倒した！」）
    public string TargetName => HasBoss ? Boss.PieceName : Foe == PracticeFoe.Kishi ? "棋士の王将" : "相手の王将";

    public bool HasLevel => !HasNobody;
    public string LevelName => !HasLevel ? "" : HasBoss || Foe == PracticeFoe.Kishi ? KishiLevels.Label(Level) : CpuLevels.Label(Level);

    public void StepFoe(int dir)
    {
        int n = System.Enum.GetValues(typeof(PracticeFoe)).Length;
        bool wasPieces = Foe == PracticeFoe.KassenPieces || Foe == PracticeFoe.HonshogiPieces;
        Foe = (PracticeFoe)(((int)Foe + dir + n) % n);
        bool pieces = Foe == PracticeFoe.KassenPieces || Foe == PracticeFoe.HonshogiPieces;
        if (pieces != wasPieces) Level = 0; // 強さの意味が違うので、いちばん弱いところから
        Field = DefaultField;
        Placement = null;
    }

    public void StepLevel(int dir)
    {
        if (HasLevel) Level = (Level + dir + 3) % 3;
    }

    // ------------------------------------------------------------
    //  盤
    // ------------------------------------------------------------

    // 本番で、その相手と戦う盤
    public PracticeField DefaultField => Foe == PracticeFoe.Hiryu ? PracticeField.Sky : Foe == PracticeFoe.Daishogun ? PracticeField.Camp : PracticeField.Plain;

    // その盤を選べるか：空と陣は、討伐任務の盤だけ。第 4 階層は床が途切れていて、3×3 のボスが立てない
    public bool CanUse(PracticeField f)
    {
        if (f == PracticeField.Sky || f == PracticeField.Camp) return IsRaid;
        return f != PracticeField.Floor4 || !HasBoss;
    }

    public void StepField(int dir)
    {
        int n = System.Enum.GetValues(typeof(PracticeField)).Length;
        do Field = (PracticeField)(((int)Field + dir + n) % n); while (!CanUse(Field));
        Placement = null;
    }

    public string FieldName
    {
        get
        {
            switch (Field)
            {
                case PracticeField.Camp: return "大将軍の陣（防壁と兵）";
                case PracticeField.Sky: return "飛竜の空";
                case PracticeField.Floor1: return "要塞 第 1 階層（番兵の回廊）";
                case PracticeField.Floor2: return "要塞 第 2 階層（スイッチの回廊）";
                case PracticeField.Floor3: return "要塞 第 3 階層（狙撃の回廊）";
                case PracticeField.Floor4: return "要塞 第 4 階層（剣の門）";
                case PracticeField.SkyFort: return "天空要塞の床";
                case PracticeField.MoonFort: return "月面要塞の床";
                default: return "ふつうの盤";
            }
        }
    }

    public string FieldNote
    {
        get
        {
            switch (Field)
            {
                case PracticeField.Camp: return "防壁と、軍歩兵・軍銃兵が並びます。防壁の後ろの駒には、攻撃が当たりません。";
                case PracticeField.Sky: return "手前の 3 段より先は空です。翼のある駒しか入れません。";
                case PracticeField.Floor1:
                case PracticeField.Floor2:
                case PracticeField.Floor3:
                case PracticeField.Floor4: return "床のないマスには入れません。階層のしかけは動かず、魔法と錬成は全部使えます。\n床のないマスの駒は、並びから外れます。";
                case PracticeField.SkyFort:
                case PracticeField.MoonFort: return "床の色だけが変わります。形はふつうの盤と同じです。";
                default: return "9×9 の、しかけのない盤です。";
            }
        }
    }

    // 要塞の階層の形（1〜4。それ以外の盤は 0）
    public int Floor => Field >= PracticeField.Floor1 && Field <= PracticeField.Floor4 ? Field - PracticeField.Floor1 + 1 : 0;

    // 床の色を借りる要塞の定義（なければ null）
    BossDef Stage => Field == PracticeField.SkyFort ? BossDefs.YousaiHard : Field == PracticeField.MoonFort ? BossDefs.YousaiExHard : null;

    int SkyFrom => Field == PracticeField.Sky ? BossDefs.Hiryu.SkyFromX : BoardCells.Size;

    // 床のあるマスか
    public bool IsOpen(int x, int y) => BoardCells.InBounds(x, y) && FortressRules.IsOpen(Floor, x, y);
    public bool IsSky(int x) => x >= SkyFrom;
    public bool IsBossCell(int x, int y)
    {
        BossDef b = HasBoss ? Boss : null;
        return b != null && x >= b.StartX && x < b.StartX + b.H && y >= b.StartY && y < b.StartY + b.W;
    }

    // type の駒が占めるマス（巨人は 3×3。中央が x・y）
    public static IEnumerable<MatchSquare> CellsOf(PieceType type, int x, int y)
    {
        return PieceRules.IsGiant(type) ? GiantRules.Cells(x, y) : new[] { new MatchSquare(x, y) };
    }

    // type の駒を (x, y) に置けない理由（置けるなら null）。ほかの駒と重なるかは見ない
    public string PlaceBlock(PieceType type, int x, int y)
    {
        foreach (MatchSquare c in CellsOf(type, x, y))
        {
            if (!BoardCells.InBounds(c.x, c.y)) return "盤からはみ出します";
            if (!IsOpen(c.x, c.y)) return "床のないマスには置けません";
            if (IsBossCell(c.x, c.y)) return "ボスのいるマスには置けません";
            if (IsSky(c.x) && !PieceRules.IsWingType(type)) return "空には、鳥しか置けません";
        }
        return null;
    }

    // ------------------------------------------------------------
    //  駒の配置
    // ------------------------------------------------------------

    // 相手の側に王将が要るか（いないと、始めた瞬間に勝ってしまう）
    public bool FoeNeedsKing => !IsRaid && !HasNobody;

    static readonly PieceType[] Regular =
    {
        PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral, PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook,
    };
    static readonly PieceType[] Originals = { PieceType.Gunpowder, PieceType.Sniper, PieceType.Bird, PieceType.Giant,
        PieceType.BossAkaoni, PieceType.BossDaishogun, PieceType.BossMaou, PieceType.BossHiryu };
    static readonly PieceType[] Minions = { PieceType.Bouheki, PieceType.GunFu, PieceType.GunJu, PieceType.Kooni, PieceType.Banpei };

    // 配置の画面で選べる駒。相手の側：討伐任務の盤はボスの手下と、動かない的になる将棋の駒。棋士・動かない的は、ふつうの将棋の駒だけ
    public List<PieceType> Palette(PlayerType owner)
    {
        if (owner == PlayerType.Player1) return Regular.Concat(new[] { PieceType.King }).Concat(Originals).ToList();
        List<PieceType> res = Regular.ToList();
        if (FoeNeedsKing) res.Add(PieceType.King);
        if (IsRaid) res.AddRange(Minions);
        else if (Foe != PracticeFoe.Kishi && !HasNobody) res.AddRange(Originals);
        return res;
    }

    // 今の配置（自分で決めたもの。なければ、相手と盤に合わせた最初の配置）
    public List<PieceSnapshot> Pieces(GameBoard board) => Placement != null ? Copy(Placement) : DefaultPieces(board);

    // 最初の配置：討伐任務は本番のおまかせ配置から、両端の歩 2 枚が倒されたところ（9 筋とも歩があると、二歩で、錬成した歩を置けない）。
    // 初期配置のないボス（要塞・飛竜）は王将 1 枚。棋士は、本番と同じく王将 1 枚と棋士の駒 20 枚
    public List<PieceSnapshot> DefaultPieces(GameBoard board)
    {
        TutorialBoard b = new TutorialBoard();
        if (IsRaid)
        {
            List<RaidPlacement> mine = Boss.NoPlacement ? RaidRules.SoloKingFormation().pieces : RaidRules.AutoFormation(Boss);
            foreach (RaidPlacement p in mine)
            {
                if (p.type != PieceType.Pawn || p.y > 0 && p.y < BoardCells.Size - 1) b.Mine(p.type, p.x, p.y, q => q.initial = true);
            }
            if (Field == PracticeField.Camp)
            {
                foreach (BossEnemy e in BossDefs.Daishogun.Enemies) b.Enemy(e.Type, e.X, e.Y);
            }
        }
        else
        {
            foreach (PieceSnapshot p in TutorialBoard.Initial(board).Pieces)
            {
                bool foe = p.owner == (int)PlayerType.Player2;
                if (foe ? !HasNobody : Foe != PracticeFoe.Kishi || p.type == PieceType.King) b.Pieces.Add(p);
            }
        }
        b.Pieces.RemoveAll(p => PlaceBlock(p.type, p.x, p.y) != null);
        return b.Pieces;
    }

    public static List<PieceSnapshot> Copy(IEnumerable<PieceSnapshot> list)
    {
        return list.Select(p => new PieceSnapshot { type = p.type, owner = p.owner, x = p.x, y = p.y, promoted = p.promoted, initial = p.initial, hp = p.hp }).ToList();
    }

    // ------------------------------------------------------------
    //  局面
    // ------------------------------------------------------------

    // 始めから倒されている、自分の駒（アンデッド・パラダイスで復活する）
    static readonly PieceType[] FallenAtStart = { PieceType.Pawn, PieceType.Pawn, PieceType.SilverGeneral, PieceType.GoldGeneral };
    static readonly PieceType[] FallenPawns = { PieceType.Pawn, PieceType.Pawn };

    // 盤・ボス・エナジー・編成まで入った、駒のない局面
    public TutorialBoard EmptyBoard(IEnumerable<string> deck)
    {
        TutorialBoard b = new TutorialBoard { TranscendentUnlocked = true }.WithEnergy(MatchConfig.EnergyMax)
            .WithEverything(deck, IsRaid && !Boss.NoPlacement ? FallenPawns : FallenAtStart);
        b.FieldFloor = Floor;
        b.Stage = Stage;
        b.Foeless = HasNobody;
        if (!IsRaid) return b;
        b.BossId = Boss.Id;
        b.SkyFrom = SkyFrom;
        b.BossEndless = HasBoss && BossHp == PracticeBossHp.Endless;
        b.KingEndless = KingEndless;
        return HasBoss && BossHp == PracticeBossHp.Practice ? b.WithBossHp(PracticeHp, PracticeHp) : b;
    }

    public TutorialBoard BuildBoard(GameBoard board, IEnumerable<string> deck)
    {
        TutorialBoard b = EmptyBoard(deck);
        b.Pieces.AddRange(Pieces(board));
        PieceSnapshot king = b.Pieces.Find(p => p.type == PieceType.King && p.owner == (int)PlayerType.Player1);
        if (king != null && (IsRaid || Foe == PracticeFoe.Kishi)) b.CursorAt(king.x, king.y);
        return b;
    }
}

// 自由練習の設定を、盤のシーンの読み直しをまたいで持つ（この起動の間だけ）
public static class PracticeSetup
{
    public static PracticeConfig Current { get; private set; } = new PracticeConfig();

    // チュートリアルの入口：ボス選択から来たか（false ならモード選択）と、課題をする対局
    public static bool EntryIsRaid { get; private set; }
    static string entryRuleset = "", entryBoss = "";
    static PracticeConfig entry = new PracticeConfig();

    // 今の対局の棋士の難易度（課題は NORMAL）
    public static int KishiLevel { get; private set; }

    static bool resume; // 読み直した盤で、章の選択をとばして自由練習から始めるか

    // MatchSetup.SetTutorial・SetRaidTutorial から：チュートリアルに入った。設定を最初に戻す
    public static void Begin(string rulesetId, BossDef boss)
    {
        EntryIsRaid = boss != null;
        entryRuleset = rulesetId;
        entryBoss = boss != null ? boss.Id : "";
        entry = Default();
        Current = entry.Clone();
        KishiLevel = 0;
        resume = false;
    }

    // 入口に合わせた、最初の設定
    public static PracticeConfig Default() => new PracticeConfig
    {
        Foe = entryBoss == BossDefs.Kishi.Id ? PracticeFoe.Kishi : EntryIsRaid ? PracticeFoe.Akaoni
            : entryRuleset == BattleRulesets.Kassen.Id ? PracticeFoe.KassenPieces : PracticeFoe.HonshogiPieces,
    };

    // 設定を決めた。盤のシーンを読み直す必要があれば読み直して true（続きは、読み直したあとの TutorialDirector）
    public static bool Apply(PracticeConfig next)
    {
        bool reload = next.World != Current.World;
        Current = next.Clone();
        if (!reload) return false;
        resume = true;
        Load(Current);
        return true;
    }

    // 課題に戻る。相手に合わせて対局の種類を変えていたら、入口の対局に戻すために読み直して true
    public static bool ReturnToLessons()
    {
        if (Current.World == entry.World) return false;
        Current = Default();
        Load(null);
        return true;
    }

    static void Load(PracticeConfig c)
    {
        KishiLevel = c != null && c.Foe == PracticeFoe.Kishi ? c.Level : 0;
        if (c == null) MatchSetup.SetTutorialMatch(entryRuleset, entryBoss);
        else MatchSetup.SetTutorialMatch(c.IsHonshogi ? BattleRulesets.Honshogi.Id : BattleRulesets.Kassen.Id,
            c.IsRaid ? BossDefs.Akaoni.Id : c.Foe == PracticeFoe.Kishi ? BossDefs.Kishi.Id : "");
        SceneTransition.Load(SceneNames.Match);
    }

    // 自由練習から始めるか（1 回だけ true）
    public static bool TakeResume()
    {
        bool r = resume;
        resume = false;
        return r;
    }
}

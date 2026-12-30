using System.Collections.Generic;

// 討伐任務の決まりの数値（Prototype の src/defs/teamCost.js・src/core/boss/formation.js・damage.js・src/config.js の BOSS_DAMAGE）。
//  ・編成：チームコスト制の初期配置（自陣 3 段。王将は必ず 1 枚）・錬成駒の編成・錬成できる駒
//  ・ボスへのダメージ：駒ごと・技ごと・魔法ごとの値の表
//  ・討伐任務で使える魔法
// MonoBehaviour に依存しない（編成画面・対局・盤面のスナップショット・テストが同じ値を使う）。
// 座標は GamePiece と同じ（x = 段、y = 筋。先手の自陣は x = 0〜2）

// 編成の駒 1 枚（棋譜・局面にも残す。JsonUtility でそのまま JSON にできる）
[System.Serializable]
public class RaidPlacement
{
    public PieceType type;
    public int x;
    public int y;

    public RaidPlacement() { }

    public RaidPlacement(PieceType type, int x, int y)
    {
        this.type = type;
        this.x = x;
        this.y = y;
    }

    public RaidPlacement Clone() => new RaidPlacement(type, x, y);
}

// 討伐任務の編成（Prototype の setup = { formation, forgePicks }）
[System.Serializable]
public class RaidFormation
{
    public List<RaidPlacement> pieces = new List<RaidPlacement>();   // 自陣に並べる駒
    public List<PieceType> forgePicks = new List<PieceType>();       // 錬成駒の編成
    // 錬成できる駒の決まり。true：forgePicks に選んだ駒だけ（RaidRules.ForgePickMax 種まで自由に選ぶ）。
    // false：以前の決まり（初期配置に置いた駒の種類は自動で錬成でき、forgePicks はそれ以外から BossDef.ForgeSlots 種まで）。版 21 までの棋譜・棋士戦
    public bool freeForge;

    public RaidFormation Clone()
    {
        RaidFormation f = new RaidFormation();
        foreach (RaidPlacement p in pieces) f.pieces.Add(p.Clone());
        f.forgePicks.AddRange(forgePicks);
        f.freeForge = freeForge;
        return f;
    }
}

// 錬成できる駒 1 つ（駒・ボタンの名前・コスト）
public struct RaidForgeOption
{
    public PieceType Type;
    public string Label;
    public int Cost;
    public bool Auto;   // 以前の決まり：初期配置に置いてあるので自動で錬成できる（錬成駒には選べない）
}

public static class RaidRules
{
    // 盤上の駒の移動・必殺技ごとのエナジー（Prototype・版 6 までの棋譜の決まり。今はなし：MatchPolicy.MoveEnergy）
    public const int OldMoveEnergy = 2;

    // ------------------------------------------------------------
    //  編成（チームコスト）
    // ------------------------------------------------------------

    public const PieceType KingType = PieceType.King;

    // 初期配置のチームコスト（合計がボスの CostLimit 以下になるように並べる。王将は 0。必ず 1 枚だけ）。
    // 置けない駒は -1（Prototype の TEAM_COST。火薬 3・狙撃手 8・鳥 2 も置ける。巨人・小赤鬼・ボスの駒は置けない）
    public static int TeamCost(PieceType type)
    {
        switch (type)
        {
            case PieceType.Pawn: return 1;
            case PieceType.Lance: return 3;
            case PieceType.Knight: return 3;
            case PieceType.SilverGeneral: return 4;
            case PieceType.GoldGeneral: return 4;
            case PieceType.Bishop: return 6;
            case PieceType.Rook: return 6;
            case PieceType.King: return 0;
            case PieceType.Gunpowder: return 3;
            case PieceType.Sniper: return 8;
            case PieceType.Bird: return 2;
            default: return -1;
        }
    }

    public static bool CanPlace(PieceType type) => TeamCost(type) >= 0;

    // 編成画面の駒のボタンのタブと並び順（Prototype の PALETTE_CATEGORIES）
    public static readonly PieceType[] BasicPalette =
    {
        PieceType.King, PieceType.Rook, PieceType.Bishop, PieceType.GoldGeneral, PieceType.SilverGeneral,
        PieceType.Knight, PieceType.Lance, PieceType.Pawn,
    };
    public static readonly PieceType[] OriginalPalette = { PieceType.Gunpowder, PieceType.Sniper, PieceType.Bird };

    // 通常の駒の錬成コスト（エナジー。Prototype の FORGE_COST）。錬成できない駒は -1
    public static int RegularForgeCost(PieceType type)
    {
        switch (type)
        {
            case PieceType.Pawn: return 2;
            case PieceType.Lance: return 4;
            case PieceType.Knight: return 4;
            case PieceType.SilverGeneral: return 6;
            case PieceType.GoldGeneral: return 6;
            case PieceType.Bishop: return 10;
            case PieceType.Rook: return 10;
            default: return -1;
        }
    }

    // オリジナル駒の錬成コスト（Prototype の FORGE_RECIPES。Unity の Resources/ForgeRecipeBook と同じ値）。錬成できない駒は -1
    public static int OriginalForgeCost(PieceType type)
    {
        switch (type)
        {
            case PieceType.Gunpowder: return 3;
            case PieceType.Sniper: return 5;
            case PieceType.Bird: return 2;
            case PieceType.Giant: return 5;
            // ボスの駒：切り札なので、上限 50 のエナジーの半分近くを使う
            case PieceType.BossAkaoni: return 20;
            case PieceType.BossDaishogun: return 20;
            case PieceType.BossMaou: return 25;
            case PieceType.BossHiryu: return 25;
            default: return -1;
        }
    }

    // 錬成駒の編成で選べる駒の種類の全部（オリジナル駒 → ボスの駒 → 通常の駒の順。ボスの駒のほかは Prototype の FORGE_PICK_TYPES）。
    // 錬成駒のカード・錬成できる駒の一覧は、この順に並べる
    public static readonly PieceType[] ForgePickTypes =
    {
        PieceType.Gunpowder, PieceType.Sniper, PieceType.Bird, PieceType.Giant,
        PieceType.BossAkaoni, PieceType.BossDaishogun, PieceType.BossMaou, PieceType.BossHiryu,
        PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral, PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook,
    };

    // 駒の種類を ForgePickTypes の順に並べ直したもの（編成の画面・出撃準備の一覧の表示用。もとの一覧は変えない。ForgePickTypes にない種類は除く）
    public static List<PieceType> InForgePickOrder(ICollection<PieceType> types)
    {
        List<PieceType> res = new List<PieceType>();
        foreach (PieceType t in ForgePickTypes)
        {
            if (types.Contains(t)) res.Add(t);
        }
        return res;
    }

    // 初期配置の駒の種類から自動で錬成できる駒の並び（Prototype の HAND_ORDER：飛・角・金・銀・桂・香・歩・火薬・狙撃手・鳥・巨人）
    static readonly PieceType[] AutoForgeOrder =
    {
        PieceType.Rook, PieceType.Bishop, PieceType.GoldGeneral, PieceType.SilverGeneral, PieceType.Knight, PieceType.Lance, PieceType.Pawn,
        PieceType.Gunpowder, PieceType.Sniper, PieceType.Bird, PieceType.Giant,
    };

    // 錬成できる駒の種類のレシピ（通常の駒は RegularForgeCost、オリジナル駒は OriginalForgeCost。錬成できない種類は null）
    public static RaidForgeOption? ForgeRecipeOf(PieceType type)
    {
        int cost = OriginalForgeCost(type);
        if (cost < 0 && type != KingType) cost = RegularForgeCost(type);
        if (cost < 0) return null;
        return new RaidForgeOption { Type = type, Label = PieceNames.Short(type), Cost = cost };
    }

    // ------------------------------------------------------------
    //  錬成駒の編成（討伐任務・通常対局。棋士戦は設定の駒）
    // ------------------------------------------------------------

    // 錬成駒に選べる数。どの駒でも自由に選べる（強い駒はエナジーのコストで釣り合う。ランクごとの枠はない）
    public const int ForgePickMax = 8;

    // 錬成駒のランク（色分け・並び順だけに使う）：コストが魔法の必殺（7〜18）・超常（30）に当たる重さか
    public static SkillRank ForgeRankOf(PieceType type)
    {
        RaidForgeOption? r = ForgeRecipeOf(type);
        int cost = r.HasValue ? r.Value.Cost : 0;
        return cost >= 20 ? SkillRank.Transcendent : cost >= 10 ? SkillRank.Ultimate : SkillRank.Normal;
    }

    // 必ず入れる錬成駒（要塞：歩・狙撃手。番兵が落とす駒を置くのに要る）
    public static PieceType[] RequiredForge(BossDef def) => def != null && def.FixedForgeTypes != null ? def.FixedForgeTypes : new PieceType[0];

    // 通常対局のはじめの錬成駒
    public static readonly PieceType[] VersusDefaultForge =
    {
        PieceType.Pawn, PieceType.Bird, PieceType.Gunpowder, PieceType.Sniper, PieceType.Giant, PieceType.Bishop, PieceType.Rook, PieceType.BossAkaoni,
    };

    // おすすめの錬成駒で枠を埋めるときの順（初期配置にある駒 → その他）
    static readonly PieceType[] ForgeFillOrder =
    {
        PieceType.Pawn, PieceType.GoldGeneral, PieceType.SilverGeneral, PieceType.Rook, PieceType.Bishop, PieceType.Knight, PieceType.Lance,
        PieceType.Sniper, PieceType.Giant, PieceType.Bird, PieceType.Gunpowder, PieceType.BossAkaoni,
    };

    // 錬成駒を ForgePickMax 種そろえる：必ず入れる駒 → picks → 初期配置に置いた駒の種類 → その他。
    // fill が false なら、必ず入れる駒と picks だけ（選べない種類・重なり・超えた分は外す）
    public static List<PieceType> ForgePicksOf(BossDef def, IEnumerable<PieceType> picks, IEnumerable<RaidPlacement> pieces = null, bool fill = false)
    {
        List<PieceType> res = new List<PieceType>();
        void Add(PieceType t)
        {
            if (res.Count < ForgePickMax && !res.Contains(t) && System.Array.IndexOf(ForgePickTypes, t) >= 0) res.Add(t);
        }
        foreach (PieceType t in RequiredForge(def)) Add(t);
        if (picks != null) foreach (PieceType t in picks) Add(t);
        if (!fill) return res;
        HashSet<PieceType> placed = AutoForgeTypes(pieces);
        foreach (PieceType t in ForgeFillOrder) if (placed.Contains(t)) Add(t);
        foreach (PieceType t in ForgeFillOrder) Add(t);
        return res;
    }

    // 編成のコストの合計
    public static int FormationCost(IEnumerable<RaidPlacement> pieces)
    {
        int n = 0;
        if (pieces == null) return n;
        foreach (RaidPlacement f in pieces) n += System.Math.Max(0, TeamCost(f.type));
        return n;
    }

    // 初期配置に置いた駒の種類のうち、自動で錬成できるもの（王将を除く）。def があれば、ボスの FixedForgeTypes（要塞：歩・狙撃手）も入れる
    public static HashSet<PieceType> AutoForgeTypes(IEnumerable<RaidPlacement> pieces, BossDef def = null)
    {
        HashSet<PieceType> res = new HashSet<PieceType>();
        if (def != null && def.FixedForgeTypes != null)
        {
            foreach (PieceType t in def.FixedForgeTypes)
            {
                if (ForgeRecipeOf(t).HasValue) res.Add(t);
            }
        }
        if (pieces == null) return res;
        foreach (RaidPlacement f in pieces)
        {
            if (f.type != KingType && ForgeRecipeOf(f.type).HasValue) res.Add(f.type);
        }
        return res;
    }

    // 錬成駒の候補（ForgePickTypes の順）。Auto = 初期配置に置いてあるので自動で錬成できる（錬成駒には選べない）
    public static List<RaidForgeOption> ForgePickOptions(IEnumerable<RaidPlacement> pieces, BossDef def = null)
    {
        HashSet<PieceType> auto = AutoForgeTypes(pieces, def);
        List<RaidForgeOption> res = new List<RaidForgeOption>();
        foreach (PieceType t in ForgePickTypes)
        {
            RaidForgeOption o = ForgeRecipeOf(t).Value;
            o.Auto = auto.Contains(t);
            res.Add(o);
        }
        return res;
    }

    // 錬成駒の編成から、初期配置に置いた駒の種類（自動で錬成できる）を外す（初期配置を変えたときに枠を空ける）
    public static List<PieceType> PrunedForgePicks(IEnumerable<RaidPlacement> pieces, IEnumerable<PieceType> picks, BossDef def = null)
    {
        HashSet<PieceType> auto = AutoForgeTypes(pieces, def);
        List<PieceType> res = new List<PieceType>();
        if (picks == null) return res;
        foreach (PieceType t in picks)
        {
            if (!auto.Contains(t)) res.Add(t);
        }
        return res;
    }

    // 編成の検査（Prototype の validateFormation）。問題の一覧を返す（空なら OK）。cost に編成のコストの合計
    public static List<string> Validate(RaidFormation setup, BossDef def, out int cost)
    {
        List<string> errors = new List<string>();
        List<RaidPlacement> formation = setup != null && setup.pieces != null ? setup.pieces : new List<RaidPlacement>();
        List<PieceType> picks = setup != null && setup.forgePicks != null ? setup.forgePicks : new List<PieceType>();
        HashSet<int> seen = new HashSet<int>();
        void Add(string e) { if (!errors.Contains(e)) errors.Add(e); }

        foreach (RaidPlacement f in formation)
        {
            if (!CanPlace(f.type)) { Add($"{PieceNames.Full(f.type)} は初期配置に置けません"); continue; }
            if (!BoardCells.InBounds(f.x, f.y) || !BoardZones.IsOwnZone(PlayerType.Player1, f.x)) { Add("駒は自陣（手前 3 段）にだけ置けます"); continue; }
            if (!seen.Add(GameHelper.CalcPanelNum(f.x, f.y))) Add("同じマスに 2 つの駒は置けません");
        }
        int kings = 0;
        foreach (RaidPlacement f in formation)
        {
            if (f.type == KingType) kings++;
        }
        if (kings == 0) Add("王将を 1 枚入れてください");
        if (kings > 1) Add("王将は 1 枚だけです");
        cost = FormationCost(formation);
        if (cost > def.CostLimit) Add($"コストが上限を超えています（{cost} / {def.CostLimit}）");
        int slots = setup != null && setup.freeForge ? ForgePickMax : def.ForgeSlots;
        if (picks.Count > slots) Add($"錬成駒は {slots} 種までです");
        if (new HashSet<PieceType>(picks).Count != picks.Count) Add("同じ錬成駒は 2 回選べません");
        if (setup != null && setup.freeForge)
        {
            foreach (PieceType t in picks)
            {
                if (System.Array.IndexOf(ForgePickTypes, t) < 0) Add($"{PieceNames.Full(t)} は錬成駒に選べません");
            }
            foreach (PieceType t in RequiredForge(def))
            {
                if (!picks.Contains(t)) Add($"このボスでは、錬成駒に{PieceNames.Full(t)}が要ります");
            }
            return errors;
        }
        HashSet<PieceType> auto = AutoForgeTypes(formation, def);
        foreach (PieceType t in picks)
        {
            if (System.Array.IndexOf(ForgePickTypes, t) < 0) Add($"{PieceNames.Full(t)} は錬成駒に選べません");
            else if (def.FixedForgeTypes != null && System.Array.IndexOf(def.FixedForgeTypes, t) >= 0) Add($"{PieceNames.Full(t)} は最初から錬成できるので、錬成駒に選ばなくてよいです");
            else if (auto.Contains(t)) Add($"{PieceNames.Full(t)} は初期配置にあるので、錬成駒に選ばなくても錬成できます");
        }
        return errors;
    }

    public static bool IsValid(RaidFormation setup, BossDef def)
    {
        return def != null && Validate(setup, def, out _).Count == 0;
    }

    // おまかせ配置の優先順（上から、コストの上限に入るものだけ置く）。全部入れば本将棋の初期配置（20 枚・コスト 49）。
    // Prototype の AUTO_FORMATION を Unity の座標に直したもの（先手の初期配置：GameBoard.CreateLayout と同じマス）
    static readonly RaidPlacement[] AutoOrder = BuildAutoOrder();

    static RaidPlacement[] BuildAutoOrder()
    {
        List<RaidPlacement> list = new List<RaidPlacement> { new RaidPlacement(PieceType.King, 0, 4) };
        for (int y = 0; y < BoardCells.Size; y++) list.Add(new RaidPlacement(PieceType.Pawn, 2, y));
        list.Add(new RaidPlacement(PieceType.GoldGeneral, 0, 3));
        list.Add(new RaidPlacement(PieceType.GoldGeneral, 0, 5));
        list.Add(new RaidPlacement(PieceType.SilverGeneral, 0, 2));
        list.Add(new RaidPlacement(PieceType.SilverGeneral, 0, 6));
        list.Add(new RaidPlacement(PieceType.Rook, 1, 7));
        list.Add(new RaidPlacement(PieceType.Bishop, 1, 1));
        list.Add(new RaidPlacement(PieceType.Knight, 0, 1));
        list.Add(new RaidPlacement(PieceType.Knight, 0, 7));
        list.Add(new RaidPlacement(PieceType.Lance, 0, 0));
        list.Add(new RaidPlacement(PieceType.Lance, 0, 8));
        return list.ToArray();
    }

    // おまかせ配置：優先順に、コストの上限に入るものだけ置く（Prototype の autoFormation）。王将だけで始まるボス（飛竜）は王将 1 枚
    public static List<RaidPlacement> AutoFormation(BossDef def)
    {
        if (def.KingOnlyStart) return SoloKingFormation().pieces;
        List<RaidPlacement> res = new List<RaidPlacement>();
        int cost = 0;
        foreach (RaidPlacement f in AutoOrder)
        {
            int c = System.Math.Max(0, TeamCost(f.type));
            if (cost + c > def.CostLimit) continue;
            cost += c;
            res.Add(f.Clone());
        }
        return res;
    }

    // 本将棋型のボス（棋士戦）の編成：王将 1 枚だけ（5九。本将棋の先手の王将のマス）。錬成駒はない
    public static RaidFormation SoloKingFormation()
    {
        RaidFormation f = new RaidFormation();
        f.pieces.Add(new RaidPlacement(KingType, 0, 4));
        return f;
    }

    // 初期配置を選ばないボス（BossDef.NoPlacement。要塞・飛竜）の編成：王将 1 枚だけ（5九）＋ 錬成駒（setup の錬成駒のうち選べるものを ForgeSlots 種まで。要塞でいつも錬成できる歩・狙撃手は外す）
    public static RaidFormation KingStartFormation(RaidFormation setup, BossDef def)
    {
        RaidFormation f = SoloKingFormation();
        if (setup == null || setup.forgePicks == null) return f;
        if (setup.freeForge)
        {
            f.freeForge = true;
            f.forgePicks = ForgePicksOf(def, setup.forgePicks);
            return f;
        }
        foreach (PieceType t in PrunedForgePicks(f.pieces, setup.forgePicks, def))
        {
            if (f.forgePicks.Count >= def.ForgeSlots) break;
            if (System.Array.IndexOf(ForgePickTypes, t) >= 0 && !f.forgePicks.Contains(t)) f.forgePicks.Add(t);
        }
        return f;
    }

    // 棋士戦の編成：王将 1 枚だけ（5九）＋ 錬成駒（NORMAL で錬成を使うときだけ。picks のうち錬成駒に選べる種類を、選んだ順に 1 回ずつ）
    public static RaidFormation KishiFormation(IEnumerable<PieceType> picks)
    {
        RaidFormation f = SoloKingFormation();
        if (picks == null) return f;
        foreach (PieceType t in picks)
        {
            if (System.Array.IndexOf(ForgePickTypes, t) >= 0 && !f.forgePicks.Contains(t)) f.forgePicks.Add(t);
        }
        return f;
    }

    // 棋士戦の編成として正しいか（王将 1 枚だけ・錬成駒なし）
    public static bool IsSoloKingFormation(RaidFormation setup)
    {
        return setup != null && setup.pieces != null && setup.pieces.Count == 1 && setup.pieces[0].type == KingType
            && BoardCells.InBounds(setup.pieces[0].x, setup.pieces[0].y) && BoardZones.IsOwnZone(PlayerType.Player1, setup.pieces[0].x)
            && (setup.forgePicks == null || setup.forgePicks.Count == 0);
    }

    // types のレシピを、コストの安い順（同じなら ForgePickTypes の順）に並べたもの
    public static List<RaidForgeOption> ForgeOptions(ICollection<PieceType> types)
    {
        List<RaidForgeOption> res = new List<RaidForgeOption>();
        foreach (PieceType t in InForgePickOrder(types))
        {
            RaidForgeOption r = ForgeRecipeOf(t).Value;
            int at = res.FindIndex(x => x.Cost > r.Cost);
            res.Insert(at < 0 ? res.Count : at, r);
        }
        return res;
    }

    // 錬成できる駒。編成が freeForge なら、選んだ錬成駒だけ。以前の決まり：初期配置の駒の種類（王将を除く。飛・角・金・銀・桂・香・歩・火薬・狙撃手・鳥の順）＋ 錬成駒の編成（選んだ順）。
    // 同じ種類は 1 回だけ（Prototype の raidForgeRecipes）。def があれば、ボスの FixedForgeTypes（要塞：歩・狙撃手）も初期配置の駒と同じ並びで入れる
    public static List<RaidForgeOption> ForgeRecipes(RaidFormation setup, BossDef def = null)
    {
        List<RaidForgeOption> res = new List<RaidForgeOption>();
        if (setup == null) return res;
        if (setup.freeForge) return ForgeOptions(setup.forgePicks);
        HashSet<PieceType> auto = AutoForgeTypes(setup.pieces, def);
        foreach (PieceType t in AutoForgeOrder)
        {
            if (auto.Contains(t)) res.Add(ForgeRecipeOf(t).Value);
        }
        foreach (PieceType t in setup.forgePicks)
        {
            RaidForgeOption? r = ForgeRecipeOf(t);
            if (r.HasValue && !res.Exists(x => x.Type == t)) res.Add(r.Value);
        }
        return res;
    }

    // 通常対局の錬成のリングに出る駒の全部。錬成できるのは、そのうち編成で選んだ錬成駒（SkillDeck.forgePicks）だけで、
    // ほかの種類は持ち駒にあるときに置ける（GameSystem.IsForgePicked）
    public static List<RaidForgeOption> VersusForgeRecipes() => ForgeRecipes(KishiFormation(ForgePickTypes));

    // ------------------------------------------------------------
    //  ボスへのダメージ（1 か所で計算する。Prototype の damage.js）
    // ------------------------------------------------------------

    // 駒をボスのマスへ動かしたときのダメージ（成った駒は +1。Prototype の PIECE_DEFS の bossDamage。値のない駒は 1）
    public static int PieceBossDamage(PieceType type, bool promoted)
    {
        int d;
        switch (type)
        {
            case PieceType.Knight:
            case PieceType.SilverGeneral:
            case PieceType.GoldGeneral:
                d = 2;
                break;
            case PieceType.Bishop:
            case PieceType.Rook:
            case PieceType.Giant:
                d = 3;
                break;
            case PieceType.BossAkaoni:
            case PieceType.BossDaishogun:
            case PieceType.BossMaou:
            case PieceType.BossHiryu:
                d = 5;
                break;
            default:
                d = 1; // 歩・香・王・鳥（と、値を持たない火薬・狙撃手・小赤鬼）
                break;
        }
        return promoted ? d + 1 : d;
    }

    public const int SpecialBossDamage = 3;    // 必殺技（どの技も）
    public const int ExplosionBossDamage = 3;  // 火薬の爆発
    public const int SnipeBossDamage = 2;      // 狙撃
    public const int PhalanxBossDamage = 1;    // ファランクスの突き

    // 隕石の魔法の Id（着弾は発動のあとなので、ダメージの種類をここから作る）
    public const string MeteorId = "Meteor";

    // 範囲がすべて空の隕石（激突せずに落ちていく）が、飛んでいるボスに当たったとき：ダメージの倍率と、気絶する秒数
    public const int SkyfallDamageRate = 2;
    public const float SkyfallStunSec = 5f;

    // ブラックホールの魔法の Id（ダメージは発動のあと毎 tick の処理で与えるので、種類をここから作る）
    public const string BlackHoleId = "BlackHole";

    // 魔法のダメージの表（魔法の Id = SkillDefinition.Id → ダメージ。1 回の発動で 1 回だけ当たる。ブラックホールだけは MatchConfig.BlackHoleHitSec ごと）。
    // Unity 版だけの調整（2026-12-24。Prototype は剣 2・ボム 3・隕石 5・破壊砲 8）：体当たり（エナジーなし・0.5 秒ごとに 1）を続けるより得になるように、
    // 近づく危険のある魔法・コストの高い魔法ほど、1 エナジーあたりのダメージを大きくする（弓矢 0.8・ボム 1・隕石 1.2・剣 1.25・破壊砲 1.33）。
    // ゲームの中では書き換えない。readonly にしていないのは、単体テストが Prototype の棋譜と照合する間だけ差し替えるため（SnapshotSuite.Run。BossDef.Hp と同じ）
    public static Dictionary<string, int> MagicBossDamages = new Dictionary<string, int>
    {
        { "Bow", 4 }, { "Bomb", 4 }, { "Sword", 5 }, { MeteorId, 12 }, { "Cannon", 24 }, { BlackHoleId, 1 },
    };

    // 魔法のダメージ（表にない魔法はボスに効かないので 0）
    public static int MagicBossDamage(string skillId)
    {
        return skillId != null && MagicBossDamages.TryGetValue(skillId, out int damage) ? damage : 0;
    }

    // 基本のダメージ（ボスごとの倍率をかける前。無敵の駒の攻撃は InvincibleRules.DamageRate 倍）
    public static int BaseBossDamage(BossHit hit)
    {
        return KindBossDamage(hit) * (hit.invincible ? InvincibleRules.DamageRate : 1);
    }

    static int KindBossDamage(BossHit hit)
    {
        switch (hit.kind)
        {
            case BossHitKind.Piece: return PieceBossDamage(hit.piece, hit.promoted);
            case BossHitKind.Special: return SpecialBossDamage;
            case BossHitKind.Magic: return MagicBossDamage(hit.magic) * (hit.skyfall ? SkyfallDamageRate : 1);
            case BossHitKind.Explosion: return ExplosionBossDamage;
            case BossHitKind.Snipe: return SnipeBossDamage;
            case BossHitKind.Phalanx: return PhalanxBossDamage;
            case BossHitKind.Bash: return PieceBossDamage(PieceType.King, false) * PhalanxRules.DamageRate;
            case BossHitKind.Counter: return CounterRules.Damage;
            case BossHitKind.Pitfall: return PitfallRules.Damage;
            default: return 0;
        }
    }

    // ボスへのダメージ（ボスの倍率込み。切り捨て・1 以上。倍率 0 以下なら効かない）
    public static int BossDamage(BossDef def, BossHit hit)
    {
        int baseDamage = BaseBossDamage(hit);
        if (baseDamage <= 0) return 0;
        // 味方の駒のダメージの上限（赤鬼王）。王将と、コストの高いボスの駒は対象外
        if (def != null && def.AllyPieceDamageCap > 0 && hit.kind == BossHitKind.Piece && hit.piece != PieceType.King && !PieceRules.IsBossPiece(hit.piece))
        {
            baseDamage = System.Math.Min(baseDamage, def.AllyPieceDamageCap);
        }
        float k = def != null && def.DamageRate != null ? def.DamageRate(hit) : 1f;
        if (k <= 0f) return 0;
        return System.Math.Max(1, (int)System.Math.Floor(baseDamage * k));
    }

    // 討伐任務：敵の巨人型の駒（3×3・HP 制。PieceRules.IsGiant）が受ける魔法のダメージは、ボスへのダメージ（魔法の攻撃力）の 1 / GiantMagicDivisor
    public const int GiantMagicDivisor = 2;

    // 敵の巨人型の駒が 1 回の攻撃で減る HP。攻撃力が決まっている魔法（MagicBossDamages）は攻撃力の半分（切り捨て・1 以上）、それ以外の攻撃は 1
    public static int GiantDamage(BossHit hit)
    {
        if (hit.kind == BossHitKind.Piece) return hit.invincible ? InvincibleRules.DamageRate : 1; // 駒の攻撃は、種類によらず 1（無敵なら 2 倍）
        if (IsKingArt(hit)) return BaseBossDamage(hit); // シールドバッシュ・カウンターは、そのままのダメージ
        return hit.kind == BossHitKind.Magic ? System.Math.Max(1, BaseBossDamage(hit) / GiantMagicDivisor) : 1;
    }

    // ファランクス・カウンター・無敵で強くなった攻撃か（どのモードでも、巨人に GiantDamage のダメージが入る）
    public static bool IsKingArt(BossHit hit) => hit.kind == BossHitKind.Bash || hit.kind == BossHitKind.Counter || hit.invincible;

    // 攻撃の名前（ログ・ルール説明用）
    public static string HitLabel(BossHit hit)
    {
        switch (hit.kind)
        {
            case BossHitKind.Piece: return PieceNames.Short(hit.piece) + (hit.promoted ? "（成）" : "");
            case BossHitKind.Special: return "必殺技";
            case BossHitKind.Magic: return "魔法";
            case BossHitKind.Explosion: return "爆発";
            case BossHitKind.Snipe: return "狙撃";
            case BossHitKind.Phalanx: return "ファランクスの槍";
            case BossHitKind.Bash: return "シールドバッシュ";
            case BossHitKind.Counter: return "カウンター";
            case BossHitKind.Pitfall: return "落とし穴";
            default: return "";
        }
    }

    // ------------------------------------------------------------
    //  討伐任務で使える魔法（魔法の Id = SkillDefinition.Id）
    // ------------------------------------------------------------

    // 天変地異・世界の終わり・2回行動・駒入替・爆発・王将複製は使えない（魔力の火花は動作確認用で、編成では選べない）
    static readonly HashSet<string> RaidMagicIds = new HashSet<string>
    {
        "Shield", "Wall", "Pitfall", "Counter", "Sword", "Warp", "Bomb", "Bow", "Wing", "Phalanx", "Meteor", "Cannon", "TimeStop", "UndeadParadise", BlackHoleId, "Invincible", "TestSpark",
    };

    public static bool IsMagicUsable(string skillId)
    {
        return !string.IsNullOrEmpty(skillId) && RaidMagicIds.Contains(skillId);
    }

    public const string MagicBlockedText = "討伐任務では使えません";
}

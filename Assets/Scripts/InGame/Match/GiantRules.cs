using System.Collections.Generic;

// 3×3 マスを占める錬成駒の決まり：「巨人」と、討伐任務のボスの駒（赤鬼王・大将軍・大魔王・飛竜。PieceRules.IsBossPiece）。
// 巨人は Prototype の src/defs/pieces.js の KYOJIN の giant: { size: 3, hp: 3, maxSteps: 5 } と
// src/core/board.js の giantCells・footprint、src/core/moves.js の giantFrontRow・giantMoves・giantDropSquares。ボスの駒は Unity 版だけのもの。
// GameObject に依存しないので、本編（GameSystem・GameBoard・CheckRules）と盤面のスナップショット（BoardSimulator・SnapshotRules）の両方が使う。
//
// 座標は GamePiece と同じ（x = 段、y = 筋。先手の前は +x）。駒の X・Y は 3×3 の中央のマスで、盤のデータには占めるマス全部に同じ駒を入れる。
// 駒ごとの違い（HP・動ける向きとマス数・突進か・追撃）は GiantSpec。
//  ・移動 … 決まった向きへまっすぐ 1〜MaxSteps マス。移動先は「動く向きの先頭のマス」で表す（クリックするマス。前後左右は先頭の 1 列の中央、
//           斜めは先頭の角。駒の中央はその 1 つ手前）。
//           1 マス進むごとに、新しく入るマスが全部入れるマス（盤内・破壊／壁でない・空き／相手の駒／火薬）でなければ、その手前で止まる。
//           新しく入るマスに駒・炎上・落とし穴があれば、そこまで（そこで止まる）。時間停止中は動けない。
//           新しく入るマスに魔法「壁」があれば、そこへの移動は攻撃になる（壁を一撃で崩す。元の位置へ跳ね返る）
//  ・突進（Charge） … 途中の駒・炎上・落とし穴では止まらない。通ったマスの相手の駒を全部取り、自分の駒と火薬の上は飛び越える（自分の駒の上には止まれない）。
//           壁・破壊マス・討伐任務のボスと防壁では止まる。相手の王将に届くのは、そこまでに駒を 1 つも通っていないときだけ（間に駒を置けば王手を防げる）
//  ・追撃（Strike） … 動いたあと（跳ね返ったときは除く）、決まった範囲の相手の駒を 1 回ずつ攻撃する。王将と火薬には当たらない
//  ・打つ … 中央のマスを選ぶ。占めるマスが全部盤内の、駒のいない通常状態のマス（破壊・炎上・落とし穴・壁・時間停止の予定の駒がない）。
//           前にしか動けない巨人は、前へ 1 マスも動けない位置（相手側の端から 1 段以内に中央）には打てない。序盤は占めるマスが 1 つでも敵陣なら打てない
//  ・HP … 攻撃（取り・消失）を受けるたびに 1 減り、0 になった攻撃で倒れる（それまでの攻撃では、入ろうとした駒は元のマスへ跳ね返る）。
//           討伐任務の敵の駒だけは、攻撃力が決まっている魔法（剣・ボム・弓矢・隕石・破壊砲）で攻撃力の半分減る（RaidRules.GiantDamage）
public static class GiantRules
{
    public const int Size = 3;      // 3×3 マス
    public const int Radius = 1;    // 中央から端までのマス数
    public const int MaxHp = 3;     // 巨人の HP（種類ごとの HP は MaxHpOf）
    public const int MaxSteps = 5;  // 巨人が 1 回に進めるマス数

    public const int BossPieceHp = 5; // ボスの駒の HP

    // 魔法「壁」に与えるダメージ：巨人・ボスの駒の移動の攻撃は、壁を一撃で崩す（ほかの駒は 1）
    public const int WallDamage = MatchConfig.WallHp;

    // 追撃の範囲（持ち主から見た向き）
    public enum StrikeShape
    {
        None,
        Around,  // 占めるマスのまわり 16 マス
        Front5x2, // 前方 横 5 × 奥行き 2 マス
        Front3x1, // 前方 横 3 マス
    }

    public sealed class GiantSpec
    {
        public PieceType Type;
        public int MaxHp;
        public int MaxSteps;
        public int[] Orients;      // 動ける向き（PieceRules.SwordDirection の番号。0 = 前から右回り）
        public bool Charge;        // 突進（途中の駒を貫く）
        public StrikeShape Strike;
        public string StrikeName;  // 追撃の名前（演出・ログ・ルール説明用）

        // 前にしか動けないか
        public bool ForwardOnly => Orients.Length == 1 && Orients[0] == 0;
    }

    static readonly int[] Forwards = { 0 };
    static readonly int[] Cross = { 0, 2, 4, 6 };
    static readonly int[] AllAround = { 0, 1, 2, 3, 4, 5, 6, 7 };

    static readonly GiantSpec GiantDef = new GiantSpec { Type = PieceType.Giant, MaxHp = MaxHp, MaxSteps = MaxSteps, Orients = Forwards };
    static readonly GiantSpec[] BossSpecs =
    {
        new GiantSpec { Type = PieceType.BossAkaoni, MaxHp = BossPieceHp, MaxSteps = 2, Orients = AllAround, Strike = StrikeShape.Around, StrikeName = "回転薙ぎ払い" },
        new GiantSpec { Type = PieceType.BossDaishogun, MaxHp = BossPieceHp, MaxSteps = 3, Orients = Cross, Strike = StrikeShape.Front5x2, StrikeName = "大剣斬り" },
        new GiantSpec { Type = PieceType.BossMaou, MaxHp = BossPieceHp, MaxSteps = 3, Orients = AllAround, Charge = true, Strike = StrikeShape.Front3x1, StrikeName = "斬り払い" },
        new GiantSpec { Type = PieceType.BossHiryu, MaxHp = BossPieceHp, MaxSteps = BoardCells.Size, Orients = AllAround, Charge = true },
    };

    // 種類ごとの決まり（3×3 の駒でなければ巨人のもの）
    public static GiantSpec Spec(PieceType type)
    {
        type = BodyOf(type);
        foreach (GiantSpec s in BossSpecs)
        {
            if (s.Type == type) return s;
        }
        return GiantDef;
    }

    // 月面要塞のホログラムの駒は、もとの駒と同じ性能（巨人・錬成駒のボスの駒）
    public static PieceType BodyOf(PieceType type)
    {
        switch (type)
        {
            case PieceType.MoonGiant: return PieceType.Giant;
            case PieceType.MoonAkaoni: return PieceType.BossAkaoni;
            case PieceType.MoonDaishogun: return PieceType.BossDaishogun;
            case PieceType.MoonMaou: return PieceType.BossMaou;
            case PieceType.MoonHiryu: return PieceType.BossHiryu;
            default: return type;
        }
    }

    public static int MaxHpOf(PieceType type) => Spec(type).MaxHp;

    // 動く先のマスに何があるか（移動の判定用）
    public enum Occupant
    {
        Empty,
        Own,
        Enemy,
        King,    // 相手の王将（突進は、駒を通ったあとでは届かない）
        Solid,   // 攻撃できるが、突進でも通り抜けられないもの（討伐任務のボス・防壁）
        Barrier, // 攻撃も通過もできないもの（防壁に守られた駒）
        Bomb,
    }

    // 中央 (cx, cy) の駒が占めるマス（盤外も含む。x → y の順）
    public static List<MatchSquare> Cells(int cx, int cy)
    {
        List<MatchSquare> res = new List<MatchSquare>(Size * Size);
        for (int x = cx - Radius; x <= cx + Radius; x++)
        {
            for (int y = cy - Radius; y <= cy + Radius; y++) res.Add(new MatchSquare(x, y));
        }
        return res;
    }

    // (x, y) が中央 (cx, cy) の駒の占めるマスか
    public static bool Covers(int cx, int cy, int x, int y)
    {
        return System.Math.Abs(x - cx) <= Radius && System.Math.Abs(y - cy) <= Radius;
    }

    // 中央 (cx, cy) から移動先 to へ向かう向き（段・筋。-1・0・+1）と、進むマス数
    static int StepsTo(int cx, int cy, MatchSquare to, out int dx, out int dy)
    {
        dx = System.Math.Sign(to.x - cx);
        dy = System.Math.Sign(to.y - cy);
        return System.Math.Max(System.Math.Abs(to.x - cx), System.Math.Abs(to.y - cy)) - Radius;
    }

    // 中央 (cx, cy) の駒が移動先 to へ動いたあとの中央のマス
    public static MatchSquare CenterAfter(int cx, int cy, MatchSquare to)
    {
        StepsTo(cx, cy, to, out int dx, out int dy);
        return new MatchSquare(to.x - dx * Radius, to.y - dy * Radius);
    }

    // 中央 (cx, cy) の type の駒の動きの形だけを見て、(x, y) が移動先になりうるか（途中や移動先に何があるかは見ない）
    public static bool IsInReach(PieceType type, PlayerType owner, int cx, int cy, int x, int y)
    {
        int ax = System.Math.Abs(x - cx), ay = System.Math.Abs(y - cy);
        if (ax != 0 && ay != 0 && ax != ay) return false;
        GiantSpec spec = Spec(type);
        int k = StepsTo(cx, cy, new MatchSquare(x, y), out int dx, out int dy);
        return k >= 1 && k <= spec.MaxSteps && System.Array.IndexOf(spec.Orients, PieceRules.SwordOrientOf(owner, dx, dy)) >= 0;
    }

    // 中央 (cx, cy) から向き (dx, dy) へ k マス目に進むとき、新しく入るマス（盤外も含む。x → y の順）
    static List<MatchSquare> EnteredAt(int cx, int cy, int dx, int dy, int k)
    {
        int px = cx + dx * (k - 1), py = cy + dy * (k - 1);
        List<MatchSquare> res = Cells(px + dx, py + dy);
        res.RemoveAll(c => Covers(px, py, c.x, c.y));
        return res;
    }

    // 中央 (cx, cy) の type の駒が移動先 to へ動くときに攻撃するマス：最後の 1 マスで新しく入るマス（巨人は先頭の 1 列）。
    // 突進は、通るマス全部（手前から順。はじめに占めていたマスは除く）
    public static List<MatchSquare> HitCells(PieceType type, int cx, int cy, MatchSquare to)
    {
        int steps = StepsTo(cx, cy, to, out int dx, out int dy);
        if (!Spec(type).Charge) return EnteredAt(cx, cy, dx, dy, steps);
        List<MatchSquare> res = new List<MatchSquare>();
        for (int k = 1; k <= steps; k++) res.AddRange(EnteredAt(cx, cy, dx, dy, k));
        return res;
    }

    // 中央 (cx, cy) の type の駒の追撃が当たるマス（盤内だけ。追撃のない駒は空）
    public static List<MatchSquare> StrikeCells(PieceType type, PlayerType owner, int cx, int cy)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        int f = owner == PlayerType.Player1 ? 1 : -1;
        void Add(int x, int y)
        {
            if (BoardCells.InBounds(x, y)) res.Add(new MatchSquare(x, y));
        }
        switch (Spec(type).Strike)
        {
            case StrikeShape.Around:
                for (int x = cx - Radius - 1; x <= cx + Radius + 1; x++)
                {
                    for (int y = cy - Radius - 1; y <= cy + Radius + 1; y++)
                    {
                        if (!Covers(cx, cy, x, y)) Add(x, y);
                    }
                }
                break;
            case StrikeShape.Front5x2:
                for (int i = 1; i <= 2; i++)
                {
                    for (int y = cy - 2; y <= cy + 2; y++) Add(cx + f * (Radius + i), y);
                }
                break;
            case StrikeShape.Front3x1:
                for (int y = cy - Radius; y <= cy + Radius; y++) Add(cx + f * (Radius + 1), y);
                break;
        }
        return res;
    }

    // 追撃が当たる駒か（相手の駒かどうかは呼び出し側が見る）：王将と火薬には当たらない（追撃では王手にならない）
    public static bool IsStruck(PieceType target)
    {
        return target != PieceType.King && !PieceRules.IsExplosive(target);
    }

    // 中央 (cx, cy) の type の駒の移動先（向きの順、近い順）。
    // occupant：マスの駒（自分自身のマスは呼ばれない）、blocked：入れないマス（破壊・壁）、hazard：炎上・落とし穴、
    // wall：攻撃できる壁（移動の手を作るときだけ渡す。新しく入るマスにあれば、そこまで進む手が壁への攻撃になる。利きの判定では渡さず、壁の手前で止まる）
    public static List<MatchSquare> Moves(PieceType type, PlayerType owner, int cx, int cy,
        System.Func<int, int, Occupant> occupant, System.Func<int, int, bool> blocked, System.Func<int, int, bool> hazard,
        System.Func<int, int, bool> wall = null)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        GiantSpec spec = Spec(type);
        foreach (int orient in spec.Orients)
        {
            PieceRules.SwordDirection(owner, orient, out int dx, out int dy);
            HashSet<MatchSquare> own = new HashSet<MatchSquare>(); // 突進で飛び越えた自分の駒のマス（ここには止まれない）
            bool passed = false;                                   // 突進で、ここまでに駒を通ったか
            for (int k = 1; k <= spec.MaxSteps; k++)
            {
                bool ok = true, stop = false, solid = false, king = false, met = false;
                foreach (MatchSquare c in EnteredAt(cx, cy, dx, dy, k))
                {
                    if (wall != null && BoardCells.InBounds(c.x, c.y) && wall(c.x, c.y)) { stop = solid = true; continue; }
                    if (!BoardCells.InBounds(c.x, c.y) || blocked(c.x, c.y)) { ok = false; break; }
                    Occupant o = occupant(c.x, c.y);
                    if (o == Occupant.Barrier || (o == Occupant.Own && !spec.Charge)) { ok = false; break; }
                    if (o == Occupant.Own) own.Add(c);
                    if (o == Occupant.King) king = true;
                    if (o == Occupant.Solid) solid = true;
                    if (o != Occupant.Empty) met = true;
                    if (king || solid || (!spec.Charge && (o != Occupant.Empty || hazard(c.x, c.y)))) stop = true;
                }
                if (!ok || (king && passed && spec.Charge)) break;
                // ボス・防壁・壁への攻撃は跳ね返るので、自分の駒が下にいてもよい
                int nx = cx + dx * k, ny = cy + dy * k;
                bool lands = true;
                foreach (MatchSquare c in own) if (Covers(nx, ny, c.x, c.y)) lands = false;
                if (solid || lands) res.Add(new MatchSquare(nx + dx * Radius, ny + dy * Radius));
                if (stop) break;
                passed |= met;
            }
        }
        return res;
    }

    // owner が中央 (cx, cy) に type の駒を打てるか。free：駒のいない通常状態のマス（破壊・炎上・落とし穴・壁・予定の駒がない）か、
    // zoneLocked：序盤で敵陣に打てない期間か
    public static bool CanDropAt(PieceType type, PlayerType owner, int cx, int cy, System.Func<int, int, bool> free, bool zoneLocked)
    {
        if (cx - Radius < 0 || cx + Radius >= BoardCells.Size || cy - Radius < 0 || cy + Radius >= BoardCells.Size) return false;
        int distToEnd = owner == PlayerType.Player1 ? BoardCells.Size - 1 - cx : cx;
        if (Spec(type).ForwardOnly && distToEnd <= Radius) return false; // 前へ 1 マスも動けない
        foreach (MatchSquare c in Cells(cx, cy))
        {
            if (!free(c.x, c.y)) return false;
            if (zoneLocked && BoardZones.IsEnemyZone(owner, c.x)) return false;
        }
        return true;
    }
}

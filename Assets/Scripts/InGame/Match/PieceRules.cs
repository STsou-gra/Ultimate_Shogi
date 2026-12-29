using System.Collections.Generic;

// 駒の種類ごとの性質（Prototype の src/defs/pieces.js の explosive・sniper・capturable と HAND_ORDER）
// MonoBehaviour に依存しないので、ルール判定・CPU・サーバーからも同じ判定を使える
public static class PieceRules
{
    // 持ち駒の並び（表示・局面の記録・持ち駒の選択の順）。新しい駒は末尾に足す
    public static readonly PieceType[] HandOrder =
    {
        PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral,
        PieceType.GoldGeneral, PieceType.Bishop, PieceType.Rook,
        PieceType.Gunpowder, PieceType.Sniper, PieceType.Bird, PieceType.Giant,
        PieceType.BossAkaoni, PieceType.BossDaishogun, PieceType.BossMaou, PieceType.BossHiryu,
    };

    // 他の駒が重なると爆発する（火薬）
    public static bool IsExplosive(PieceType type)
    {
        return type == PieceType.Gunpowder;
    }

    // 「狙撃」で王将以外の相手の駒を取れる（狙撃手）
    public static bool IsSniper(PieceType type)
    {
        return type == PieceType.Sniper;
    }

    // 段 fromX にいる owner の駒から、段 x のマスが見えるか（魔法「弓矢」の射れる範囲）：同じ段（横）と前方すべて。
    // 後ろ・斜め後ろ（自分より手前の段）は見えない。筋・距離は関係ない（間に駒・壁があれば、矢はそれに当たる：ArrowPath）
    public static bool IsInView(PlayerType owner, int fromX, int x)
    {
        return owner == PlayerType.Player1 ? x >= fromX : x <= fromX;
    }

    // 魔法「弓矢」の矢が (fromX, fromY) から (toX, toY) へまっすぐ飛ぶときに通るマス（射る駒に近い順。射る駒のマスは除き、的のマスで終わる）。
    // 長い方の向きに 1 マス進むごとに、直線にいちばん近いマスを通る（桂馬の位置のように、ちょうど 2 マスの真ん中を通るときは両方）
    public static List<MatchSquare> ArrowPath(int fromX, int fromY, int toX, int toY)
    {
        List<MatchSquare> path = new List<MatchSquare>();
        int dx = System.Math.Abs(toX - fromX), dy = System.Math.Abs(toY - fromY);
        int sx = System.Math.Sign(toX - fromX), sy = System.Math.Sign(toY - fromY);
        bool alongX = dx >= dy;
        int n = System.Math.Max(dx, dy), m = System.Math.Min(dx, dy);
        for (int i = 1; i <= n; i++)
        {
            int low = m * i / n, rest = 2 * (m * i % n);
            if (rest <= n) path.Add(alongX ? new MatchSquare(fromX + sx * i, fromY + sy * low) : new MatchSquare(fromX + sx * low, fromY + sy * i));
            if (rest >= n) path.Add(alongX ? new MatchSquare(fromX + sx * i, fromY + sy * (low + 1)) : new MatchSquare(fromX + sx * (low + 1), fromY + sy * i));
        }
        return path;
    }

    // 魔法「剣」の向きの数（MatchAction.orient）。owner から見て 0 = 前、そこから右回りに
    // 1 = 右前、2 = 右、3 = 右後ろ、4 = 後ろ、5 = 左後ろ、6 = 左、7 = 左前
    public const int SwordOrientCount = 8;

    static readonly string[] SwordOrientNames = { "前", "右前", "右", "右後ろ", "後ろ", "左後ろ", "左", "左前" };
    static readonly int[] SwordDirX = { 1, 1, 0, -1, -1, -1, 0, 1 }; // 段（前が +。後手は逆）
    static readonly int[] SwordDirY = { 0, 1, 1, 1, 0, -1, -1, -1 }; // 筋（右が +。後手は逆）

    public static string SwordOrientName(int orient) => SwordOrientNames[SwordOrientIndex(orient)];

    static int SwordOrientIndex(int orient) => ((orient % SwordOrientCount) + SwordOrientCount) % SwordOrientCount;

    // 向き orient の、盤の上での向き（段 x・筋 y の増える量。-1・0・+1）
    public static void SwordDirection(PlayerType owner, int orient, out int dx, out int dy)
    {
        int sign = owner == PlayerType.Player1 ? 1 : -1;
        dx = SwordDirX[SwordOrientIndex(orient)] * sign;
        dy = SwordDirY[SwordOrientIndex(orient)] * sign;
    }

    // 盤の上での向き (dx, dy) に当たる orient（(0, 0) なら -1）
    public static int SwordOrientOf(PlayerType owner, int dx, int dy)
    {
        for (int i = 0; i < SwordOrientCount; i++)
        {
            SwordDirection(owner, i, out int x, out int y);
            if (x == dx && y == dy) return i;
        }
        return -1;
    }

    // (x, y) にいる owner の駒が、向き orient へ剣を振るう 3 マス：まわりの 8 マスのうち、その向きのマスと両隣。
    // 上下左右は 1×3、斜めは角を囲む鍵括弧の形（右前なら 前・右前・右）。盤の外も含む。並びは筋 y の小さい順（同じ筋は段 x の小さい順）
    public static List<MatchSquare> SwordSquares(PlayerType owner, int x, int y, int orient)
    {
        List<MatchSquare> cells = new List<MatchSquare>(3);
        for (int i = -1; i <= 1; i++)
        {
            SwordDirection(owner, orient + i, out int dx, out int dy);
            cells.Add(new MatchSquare(x + dx, y + dy));
        }
        cells.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        return cells;
    }

    // 魔法「ボム」で狙うマスの数：駒を中心とした 5×5 の外周（2 マス先）16 マス。owner から見て 0 = 前、そこから右回り。
    // 偶数は剣と同じ 8 方向の 2 マス先（2 = 右前、4 = 右 …）、奇数はその間のマス（1 = 前と右前の間。桂馬の位置）
    public const int BombAimCount = SwordOrientCount * 2;

    public static string BombAimName(int aim)
    {
        string name = SwordOrientName(aim / 2);
        return aim % 2 == 0 ? name : $"{name}・{SwordOrientName(aim / 2 + 1)}の間";
    }

    // 盤の上での向き (dx, dy) に当たる、狙うマスの番号（(0, 0) なら -1）
    public static int BombAimOf(PlayerType owner, int dx, int dy)
    {
        int orient = SwordOrientOf(owner, dx, dy);
        return orient < 0 ? -1 : orient * 2;
    }

    // (x, y) にいる owner の駒が、番号 aim で狙うマス（盤の外のこともある）
    public static MatchSquare BombLanding(PlayerType owner, int x, int y, int aim)
    {
        SwordDirection(owner, aim / 2, out int ax, out int ay);
        SwordDirection(owner, (aim + 1) / 2, out int bx, out int by);
        return new MatchSquare(x + ax + bx, y + ay + by);
    }

    // (fromX, fromY) の駒から (x, y) へ爆弾が届くか（ちょうど 2 マス先＝5×5 の外周か）
    public static bool IsBombRange(int fromX, int fromY, int x, int y)
    {
        return System.Math.Max(System.Math.Abs(x - fromX), System.Math.Abs(y - fromY)) == 2;
    }

    // 3×3 マスを占める、HP のある駒（巨人とボスの駒。GiantRules）。巨人の決まり（魔法の起点にできない・時間停止中は動けないなど）は、ボスの駒にも同じように効く
    public static bool IsGiant(PieceType type)
    {
        return type == PieceType.Giant || IsBossPiece(type) || IsMoonGiant(type);
    }

    // 月面要塞の守護プログラム（ホログラムの駒）と、天空要塞の天使駒。どちらもボスの席の手下で、専用のエンジン（Match/MoonFortressEngine.cs・SkyFortressEngine.cs）が動かす
    public static bool IsMoonPiece(PieceType type)
    {
        return type >= PieceType.MoonGiant && type <= PieceType.MoonHiryu || IsSkyPiece(type);
    }

    // 天空要塞の天使駒（白い駒。どれも翼があり、空の上にもいられる）
    public static bool IsSkyPiece(PieceType type)
    {
        return type >= PieceType.SkyAngel && type <= PieceType.SkyCherub;
    }

    // 月面要塞の守護プログラムのうち、3×3 マスを占めて HP のある駒（第 1 階層の巨人・月王が錬成する幻影のボス駒。性能は GiantRules.Spec）
    public static bool IsMoonGiant(PieceType type)
    {
        return type == PieceType.MoonGiant || (type >= PieceType.MoonAkaoni && type <= PieceType.MoonHiryu);
    }

    // 討伐任務のボスを錬成駒にしたもの（赤鬼王・大将軍・大魔王・飛竜）。討伐任務で戦うボスそのもの（BossState）とは別
    public static bool IsBossPiece(PieceType type)
    {
        return type == PieceType.BossAkaoni || type == PieceType.BossDaishogun || type == PieceType.BossMaou || type == PieceType.BossHiryu;
    }

    public static bool IsGiant(GamePiece p)
    {
        return p != null && IsGiant(p.type);
    }

    // ボスの手下（討伐任務。ボスの席＝後手の駒。Prototype の駒の定義の minion）：ボスの攻撃は当たらず、ボスの AI と一緒に時間で動く。
    // プレイヤーの駒で取れる・魔法や爆発で倒せる（持ち駒にならない。倒すとエナジーを得る：PieceValues.MinionGain）。自分では動けない・成らない
    // 小赤鬼（赤鬼王）・軍歩兵・軍銃兵・防壁（大将軍）・番兵（要塞）・守護プログラム（月面要塞）。動き方は MinionRules.PatternOf
    public static bool IsMinion(PieceType type)
    {
        return type == PieceType.Kooni || type == PieceType.GunFu || type == PieceType.GunJu || type == PieceType.Bouheki || type == PieceType.Banpei || IsMoonPiece(type);
    }

    // 防壁（討伐任務の障害物。Prototype の駒の定義の wall。WallRules）：プレイヤーの攻撃は何で当てても 1 回につき HP が 1 減り、0 で崩れる。
    // 駒が入ろうとすると攻撃になって跳ね返る。同じ筋で防壁より奥にいるボスの席の駒は、防壁が残っている間プレイヤーの攻撃を受けない（WallRules.IsShielded）
    public static bool IsWallPiece(PieceType type)
    {
        return type == PieceType.Bouheki;
    }

    // 成れる駒か（王将・金将・火薬・狙撃手・鳥・巨人・ボスの駒と、ボスの席の駒（小赤鬼・軍歩兵・軍銃兵・防壁）は成らない）
    public static bool CanPromote(PieceType type)
    {
        if (IsMoonPiece(type)) return false;
        switch (type)
        {
            case PieceType.King:
            case PieceType.GoldGeneral:
            case PieceType.Gunpowder:
            case PieceType.Sniper:
            case PieceType.Bird:
            case PieceType.Giant:
            case PieceType.Kooni:
            case PieceType.GunFu:
            case PieceType.GunJu:
            case PieceType.Bouheki:
            case PieceType.Banpei:
            case PieceType.BossAkaoni:
            case PieceType.BossDaishogun:
            case PieceType.BossMaou:
            case PieceType.BossHiryu:
                return false;
            default:
                return true;
        }
    }

    // 取ったときに持ち駒になるか（王将は持ち駒の枠がない。火薬とボスの席の駒は Prototype の capturable: false）
    public static bool GoesToHand(PieceType type)
    {
        return type != PieceType.King && type != PieceType.Gunpowder && !IsMinion(type);
    }

    // 駒 mover が target のいるマスに入れるか（駒だけを見る。マスの状態は IsBlockedFor）：空き・相手の駒・火薬（敵味方問わず）。
    // 鳥は火薬を爆発させないので、火薬もほかの駒と同じ扱い（相手の火薬は取れる・味方の火薬には入れない）。Prototype の board.js の canLandOn
    public static bool CanLandOn(GamePiece mover, GamePiece target)
    {
        return target == null || target.player != mover.player || Detonates(mover, target);
    }

    // ------------------------------------------------------------
    //  翼状態（Prototype の src/core/board.js の hasWing・hasMagicWing・isWingType・detonates・isBlockedFor・isHazardFor）
    //  マスの効果を見るときは、駒ごとにこれらを使う。新しい移動・突進・押し出しを足すときもこれらを通すと翼に対応できる
    // ------------------------------------------------------------

    // 駒の種類が常に翼状態か（鳥。持ち駒を打つマスの判定にも使う）
    public static bool IsWingType(PieceType type)
    {
        return type == PieceType.Bird;
    }

    // 翼状態か（鳥、または通常魔法「翼」をかけた駒）。マスの効果（破壊・炎上・落とし穴）を受けない
    public static bool HasWing(GamePiece p)
    {
        return p != null && (p.hasWing || IsWingType(p.type));
    }

    // 通常魔法「翼」による翼状態か（いるマスが破壊されても消失しない。鳥は消失する）
    public static bool HasMagicWing(GamePiece p)
    {
        return p != null && p.hasWing;
    }

    // 無敵状態か（超常魔法「無敵」。InvincibleRules）
    public static bool IsInvincible(GamePiece p)
    {
        return p != null && p.invincibleUntil > 0;
    }

    // 今の決まりのカウンター状態か（CounterRules。前の決まりの、1 回だけのカウンターは hasCounter）
    public static bool IsCountering(GamePiece p)
    {
        return p != null && p.counterUntil > 0;
    }

    // 攻撃を受け付けず、攻撃した駒に返す駒か（無敵・カウンター）
    public static bool RepelsAttack(GamePiece p)
    {
        return IsInvincible(p) || IsCountering(p);
    }

    // 駒 mover が火薬 target のマスに入ると爆発するか（鳥は爆発させずに取る。魔法「翼」の駒は止まれば爆発する）
    public static bool Detonates(GamePiece mover, GamePiece target)
    {
        return target != null && IsExplosive(target.type) && !(mover != null && IsWingType(mover.type));
    }

    // 壁のマスか（Prototype の通常魔法「壁」の isWallCell）。翼状態の駒も含めて「入れない・通れない」（翼状態でも壁は通れない）
    public static bool IsWallCell(BoardCells cells, int x, int y)
    {
        return cells != null && cells.IsWall(x, y);
    }

    // 駒 p にとって (x, y) が入れない・通れないマスか（破壊マス・空・壁・氷漬けのマス。翼の駒は破壊マス・空にも入れるが、壁と氷漬けのマスは通れない）
    public static bool IsBlockedFor(BoardCells cells, GamePiece p, int x, int y)
    {
        if (cells == null) return false;
        return IsWallCell(cells, x, y) || cells.IsIced(x, y) || ((cells.IsBroken(x, y) || cells.IsSky(x, y)) && !HasWing(p));
    }

    // 駒 p が (x, y) の壁へ動いて攻撃できるか（入れずに跳ね返り、壁の耐久が 1 減る。自分の壁も攻撃できる）。
    // 空（討伐任務の飛竜）にある壁は、空に入れる翼状態の駒だけ。動きの形・通り道は呼び出し側で調べる
    public static bool CanAttackWall(BoardCells cells, GamePiece p, int x, int y)
    {
        return cells != null && cells.CanHitWall(x, y) && (!cells.IsSky(x, y) || HasWing(p));
    }

    // 駒の種類 type を (x, y) に打てないマスか（持ち駒は駒がないので種類で判定する。鳥は破壊マス・空にも打てる）
    public static bool IsBlockedForType(BoardCells cells, PieceType type, int x, int y)
    {
        if (cells == null) return false;
        return IsWallCell(cells, x, y) || cells.IsIced(x, y) || ((cells.IsBroken(x, y) || cells.IsSky(x, y)) && !IsWingType(type));
    }

    // 駒 p が (x, y) に入ると消失するマスか（炎上・落とし穴。翼・無敵の駒には効かない）
    public static bool IsHazardFor(BoardCells cells, GamePiece p, int x, int y)
    {
        return cells != null && cells.IsHazard(x, y) && !HasWing(p) && !IsInvincible(p);
    }

    // 駒の種類 type を (x, y) に打つと消失するマスか（持ち駒を打つとき。鳥には効かない）
    public static bool IsHazardForType(BoardCells cells, PieceType type, int x, int y)
    {
        return cells != null && cells.IsHazard(x, y) && !IsWingType(type);
    }

    // 爆発の範囲（中心から EXPLOSION_RADIUS マス以内）に入っているか
    public static bool IsInExplosion(int centerX, int centerY, int x, int y)
    {
        int r = MatchConfig.ExplosionRadius;
        return System.Math.Abs(x - centerX) <= r && System.Math.Abs(y - centerY) <= r;
    }

    // 爆発で消失する駒か（王将は爆発では倒せない：火薬・爆発スキル共通）
    public static bool IsDestroyedByExplosion(PieceType type)
    {
        return !(type == PieceType.King && MatchConfig.ExplosionSparesKing);
    }
}

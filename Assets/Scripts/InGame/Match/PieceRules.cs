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

    // 巨人（3×3 マスを占める駒。GiantRules）
    public static bool IsGiant(PieceType type)
    {
        return type == PieceType.Giant;
    }

    public static bool IsGiant(GamePiece p)
    {
        return p != null && p.type == PieceType.Giant;
    }

    // ボスの手下（討伐任務。ボスの席＝後手の駒。Prototype の駒の定義の minion）：ボスの攻撃は当たらず、ボスの AI と一緒に時間で動く。
    // プレイヤーの駒で取れる・魔法や爆発で倒せる（持ち駒にならない。倒すとエナジーを得る：PieceValues.MinionGain）。自分では動けない・成らない
    // 小赤鬼（赤鬼王）・軍歩兵・軍銃兵・防壁（大将軍）・番兵（要塞）。動き方は MinionRules.PatternOf
    public static bool IsMinion(PieceType type)
    {
        return type == PieceType.Kooni || type == PieceType.GunFu || type == PieceType.GunJu || type == PieceType.Bouheki || type == PieceType.Banpei;
    }

    // 防壁（討伐任務の障害物。Prototype の駒の定義の wall。WallRules）：プレイヤーの攻撃は何で当てても 1 回につき HP が 1 減り、0 で崩れる。
    // 駒が入ろうとすると攻撃になって跳ね返る。同じ筋で防壁より奥にいるボスの席の駒は、防壁が残っている間プレイヤーの攻撃を受けない（WallRules.IsShielded）
    public static bool IsWallPiece(PieceType type)
    {
        return type == PieceType.Bouheki;
    }

    // 成れる駒か（王将・金将・火薬・狙撃手・鳥・巨人と、ボスの席の駒（小赤鬼・軍歩兵・軍銃兵・防壁）は成らない）
    public static bool CanPromote(PieceType type)
    {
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

    // 駒 p にとって (x, y) が入れない・通れないマスか（破壊マス・空・壁。翼の駒は破壊マス・空にも入れるが、壁は通れない）
    public static bool IsBlockedFor(BoardCells cells, GamePiece p, int x, int y)
    {
        if (cells == null) return false;
        return IsWallCell(cells, x, y) || ((cells.IsBroken(x, y) || cells.IsSky(x, y)) && !HasWing(p));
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
        return IsWallCell(cells, x, y) || ((cells.IsBroken(x, y) || cells.IsSky(x, y)) && !IsWingType(type));
    }

    // 駒 p が (x, y) に入ると消失するマスか（炎上・落とし穴。翼の駒には効かない）
    public static bool IsHazardFor(BoardCells cells, GamePiece p, int x, int y)
    {
        return cells != null && cells.IsHazard(x, y) && !HasWing(p);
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

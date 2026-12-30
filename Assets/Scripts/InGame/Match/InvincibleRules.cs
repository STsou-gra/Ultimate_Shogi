using System.Collections.Generic;

// 超常魔法「無敵」（InvincibleEffect）の決まりのうち、動きの形と数だけのもの。
// GameObject に依存しないので、本編（GameSystem・CheckRules・GameHelper）と盤面のスナップショット（BoardSimulator・SnapshotRules）の両方が使う。
//
// 無敵の駒（GamePiece.invincibleUntil・SnapshotPiece.invincibleUntil が 0 より大きい）：
//  ・取り・消失・押し出し・ボスの攻撃を受けない。盾・カウンターも減らない。攻撃したのが駒なら、その駒が代わりに取られる（反射。その駒の盾・カウンターは効く）
//  ・移動の形が 2 倍になる：ふつうの動きに加えて、同じ動きを同じ向きに 2 回続けた先にも行ける（IsDoubleMove）
//  ・通ったマス（Path）にも攻撃が当たる：相手の駒は取り、火薬は爆発させ（自分は無傷）、壁・防壁は一撃で壊し、炎上・落とし穴は消す。
//    走り駒は、取れる相手の駒を貫いて進む
//  ・通れないマス：自分の駒・ボス・破壊マスと空（翼の駒は通れる）・一撃では倒せない駒（盾・カウンター・無敵・HP が残る巨人・防壁に守られた駒）。
//    そこへ止まる手は、ふつうの駒と同じく攻撃になる（防がれたら元のマスへ跳ね返る）
//  ・ブラックホールの範囲（5×5）に入ると、飲み込まれずにブラックホールを消す
//  ・攻撃（移動・シールドバッシュ）のダメージが DamageRate 倍になり、王将の攻撃の間隔が 1 / IntervalDivisor になる（ファランクスの間隔とは重ならない）。
//    王将の直接操作では、攻撃のボタンを押さなくても、動くだけで体当たりになる（GameSystem.DirectKing.cs）。版 23 までの棋譜の再生では、強くならない
public static class InvincibleRules
{
    // 続くターン数（発動したターンを含めて数える。合戦将棋型は 1 ターン = RulesetDurations.BurnSecPerTurn 秒なので 10 秒）
    public const int Turns = 5;

    // 攻撃のダメージの倍率と、王将の攻撃の間隔を割る数（合戦将棋型）
    public const int DamageRate = 2;
    public const int IntervalDivisor = 2;

    // 同じ動きを 2 回続けた先か（移動の形だけ。マスの状態・途中の駒は見ない）
    public static bool IsDoubleMove(PieceType type, PlayerType owner, bool promoted, int dx, int dy)
    {
        if ((dx == 0 && dy == 0) || dx % 2 != 0 || dy % 2 != 0) return false;
        return PieceMoves.CanMoveByPattern(type, owner, promoted, dx / 2, dy / 2);
    }

    // 途中のマスを飛び越える動きか（成っていない桂馬）
    public static bool Jumps(PieceType type, bool promoted)
    {
        return type == PieceType.Knight && !promoted;
    }

    // (fromX, fromY) から (toX, toY) へ動くときに通るマス（移動先は入れない。手前から順に）。
    // 桂馬は飛び越えるので、2 回分の動きの 1 回目に着地するマスだけ
    public static List<MatchSquare> Path(PieceType type, bool promoted, int fromX, int fromY, int toX, int toY)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        int dx = toX - fromX, dy = toY - fromY;
        if (Jumps(type, promoted))
        {
            if (System.Math.Abs(dx) == 4) res.Add(new MatchSquare(fromX + dx / 2, fromY + dy / 2));
            return res;
        }
        int n = System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dy));
        int stepX = System.Math.Sign(dx), stepY = System.Math.Sign(dy);
        for (int i = 1; i < n; i++) res.Add(new MatchSquare(fromX + stepX * i, fromY + stepY * i));
        return res;
    }
}

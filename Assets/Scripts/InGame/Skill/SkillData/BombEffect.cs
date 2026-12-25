using System.Collections.Generic;
using UnityEngine;

// 通常魔法「ボム」（Prototype の src/defs/magic/bomb.js）。対象を 2 段階で選ぶ：
//  1. 爆弾を投げる自分の駒（狙えるマスが 1 つ以上あるもの）
//  2. 投げる向き：十字キーで 8 方向（最初は前。剣と同じ AimsDirection）。その向きの 2 マス先を狙う。LB・RB（R キー）で 1 マスずつずらすと、
//     8 方向の間のマスも狙える（全部で 5×5 の外周の 16 マス。PieceRules.BombLanding）。そこを中心とした 3×3 に王将がいるマスは狙えない
// 行動には、狙うマスが行き先 to として入る（向きは入らない。Prototype と同じ形）
// 狙ったマスを中心に 3×3 が爆発し（盤外にはみ出した分は何も起こらない）、範囲の駒は敵味方問わず消失する
// （取りではないので盾は無効。火薬は誘爆せずにそのまま消える。MatchConfig.ChainExplosion なら爆発する）。
// 盤外の向きには投げられず、狙えるマスがない駒は選べない。破壊マスも狙える（落ちて爆発する）。
// 向きを選んでいる間は、爆発の 3×3 を盤に塗る（王将を巻き込むなら赤）
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Bomb")]
public class BombEffect : SkillEffect
{
  public const string Reason = "ボム";

  public override int TargetCount => 1;
  public override bool PicksOwnPiece => true;
  public override bool UsesDestination => true;

  // 投げる向き（context.Orient。0 = 前、右回りに 16 マス。偶数が 8 方向）
  public override bool AimsDirection => true;
  public override int AimCount => PieceRules.BombAimCount;
  public override string AimPrompt => "爆弾を投げる向きを選択";
  public override string GetOrientLabel(int orient) => PieceRules.BombAimName(orient);
  public override int OrientOfDirection(SkillContext context, Vector2Int boardDir)
  {
    return PieceRules.BombAimOf(context.Player, boardDir.x, boardDir.y);
  }

  public override Vector2Int GetAimDestination(SkillContext context)
  {
    if (context.Targets.Count == 0) return new Vector2Int(-1, -1);
    return PieceRules.BombLanding(context.Player, context.Targets[0].x, context.Targets[0].y, context.Orient);
  }

  public override string BlockedText => "その向きには投げられません（盤の外か、爆発に王将を巻き込む）";

  public override string GetTargetPrompt(int index)
  {
    return "爆弾を投げる自分の駒を選択（次に向きを選ぶ）";
  }

  // 狙えるマスがある自分の駒（Prototype の getTargets）
  public override bool IsValidTarget(SkillContext context, Vector2Int pos)
  {
    GamePiece piece = context.PieceAt(pos);
    return MagicKit.IsOwnPiece(context, piece) && MagicKit.BombAimSquares(context.GameBoard, piece).Count > 0;
  }

  // 選んだ駒（context.Targets[0]）が to を狙えるか（Prototype の getDestinations）
  public override bool IsValidDestination(SkillContext context, Vector2Int to)
  {
    if (context.Targets.Count == 0) return false;
    GamePiece piece = context.PieceAt(context.Targets[0]);
    if (!MagicKit.IsOwnPiece(context, piece)) return false;
    return MagicKit.CanBombAim(context.GameBoard, piece, to.x, to.y);
  }

  // 自分の駒が狙えるマス
  public override List<Vector2Int> GetAreaCells(SkillContext context, Vector2Int cursor)
  {
    GamePiece piece = context.PieceAt(cursor);
    if (!MagicKit.IsOwnPiece(context, piece)) return null;
    return MagicKit.BombAimSquares(context.GameBoard, piece);
  }

  // 向きを選んでいる間：狙うマスを中心とした爆発の 3×3
  public override List<Vector2Int> GetDestinationAreaCells(SkillContext context, Vector2Int cursor)
  {
    return MagicKit.SquareArea(cursor.x, cursor.y, 1);
  }

  public override void Execute(SkillContext context)
  {
    if (context.Targets.Count == 0 || !context.Destination.HasValue) return;
    GamePiece caster = context.PieceAt(context.Targets[0]);
    SpecialContext tl = context.Timeline;
    GameSystem system = context.GameSystem;
    if (caster == null) return;
    Vector2Int at = context.Destination.Value, from = new Vector2Int(caster.X, caster.Y);
    List<Vector2Int> area = MagicKit.SquareArea(at.x, at.y, 1);

    if (tl == null)
    {
      foreach (GamePiece q in MagicKit.PiecesIn(context.GameBoard, area)) system.VanishPiece(q, Reason); // 巨人は 1 回だけ
      system.HitWallCells(area, Reason);
      return;
    }

    // 1. 投擲：駒から爆弾が放物線を描いて飛ぶ。合戦将棋型は、爆発の予定を入れて対局の時間で待つ（爆発は GameSystem.LandStrikes → Land）
    MagicStrike strike = system.LaunchStrike(StrikeKind.Bomb, at, from, 0, context.Player);
    if (context.Fx != null) context.Fx.BombThrow(caster, from, at, area, tl.Time, strike);
    if (strike != null)
    {
      Debug.Log($"({at.x}, {at.y}) へボムを投げた（{system.Policy.Ruleset.Durations.BombImpactSec:0.0} 秒後に爆発）");
      return;
    }
    tl.Wait(MagicFx.BombFlightTime);
    Land(system, context.GameBoard, at, tl, context.Fx);
    tl.Wait(0.4f);
  }

  // 2. 着弾と同時に爆発：今の時刻 tl.Time に、at を中心とした 3×3 の駒・ボス・壁に当てる。BoardSimulator.LandBomb と同じ。
  // 狙うときに王将を巻き込めないのと同じで、飛んでいる間に範囲へ入ってきた王将は残る
  public static void Land(GameSystem system, GameBoard board, Vector2Int at, SpecialContext tl, MagicFx fx)
  {
    List<Vector2Int> area = MagicKit.SquareArea(at.x, at.y, 1);
    List<GamePiece> victims = MagicKit.PiecesIn(board, area); // 巨人は 1 回だけ
    if (fx != null) fx.BombBlast(at, area, tl.Time);
    tl.Wait(0.15f);

    // 3. 範囲の駒はすべて消失（取りではないので盾は関係ない。火薬は MatchConfig.ChainExplosion のときだけ誘爆する）。
    //    駒は、狙ったマスから外へ吹き飛ぶ（Prototype の originCell: at）
    List<Vector2Int> chain = new List<Vector2Int>();
    int[] lost = new int[2];
    foreach (GamePiece q in victims)
    {
      if (!tl.IsAlive(q) || q.type == PieceType.King) continue;
      Vector2Int pos = new Vector2Int(q.X, q.Y);
      if (MatchConfig.ChainExplosion && SpecialContext.IsExplosive(q)) chain.Add(pos);
      PlayerType owner = q.player;
      if (tl.Vanish(q, Reason, new Vector2Int(System.Math.Sign(pos.x - at.x), System.Math.Sign(pos.y - at.y)))) lost[(int)owner]++;
    }
    tl.HitBoss(area); // 討伐任務：3×3 がボスに重なれば当たる
    tl.HitWalls(area, Reason); // 範囲の壁は 1 回ずつ攻撃を受ける
    tl.Wait(0.5f);
    foreach (Vector2Int c in chain) system.Explode(c.x, c.y, tl.Time);

    int total = lost[0] + lost[1];
    Debug.Log(total > 0
      ? $"({at.x}, {at.y}) でボムが炸裂！ 駒 {total} 枚が消失（先手 {lost[0]}・後手 {lost[1]}）"
      : $"({at.x}, {at.y}) でボムが炸裂！ 巻き込まれた駒はなかった");
  }
}

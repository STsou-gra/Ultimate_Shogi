using System.Collections.Generic;
using UnityEngine;

// 通常魔法「弓矢」（Unity 版だけの魔法。Prototype にはない）。対象を 2 段階で選ぶ（ワープ・ボムと同じ UsesDestination）：
//  1. 矢を射る自分の駒（射れる相手が 1 つ以上いるもの）。討伐任務は王将だけが使うので、選ばずに 2 へ進む（GameSystem.AutoTargetsKing）
//  2. 射る相手：その駒から見える範囲（同じ段と前方すべて。PieceRules.IsInView）にいる、王将以外の相手の駒。
//     距離は問わない。後ろ・斜め後ろの駒は狙えない。魔法「壁」・討伐任務のボスのマスも狙える
// 矢はまっすぐ飛ぶ。軌道の上（PieceRules.ArrowPath）に敵味方の駒・壁・ボスがあれば、いちばん手前のものに当たり、狙った相手には届かない
// （MagicKit.BowHitAt。途中で当たるのが王将なら、その相手は狙えない）。当たるまでの軌道を盤に塗って見せる。
// 当たった味方の駒は消失する。相手の駒は「取り」（エナジー・持ち駒化あり。盾・カウンター・巨人と防壁の HP で防がれる）、火薬ならその場で爆発する。狙撃手の「狙撃」と同じ扱い。
// 判定を変えたら、BoardSimulator.Skills.cs の BowTargets・BowHitAt・MagicKind.Bow も同じように変えること
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Bow")]
public class BowEffect : SkillEffect
{
  public const string Reason = "弓矢"; // 味方の駒に当たったときの消失の理由

  // 弓を引き絞ってから放つまで／矢が飛んで刺さるまで（MagicFx.Bow.cs と合わせる）
  public const float DrawTime = 0.3f;
  public const float FlightTime = 0.15f;

  public override int TargetCount => 1;
  public override bool PicksOwnPiece => true;
  public override bool UsesDestination => true;

  public override string DestinationName => "射る相手";

  // 途中の駒・壁に当たるときは、それを知らせる
  public override string GetDestinationActionLabel(SkillContext context, Vector2Int cursor)
  {
    GamePiece piece = context.Targets.Count > 0 ? context.PieceAt(context.Targets[0]) : null;
    if (piece == null) return "ここを射る";
    Vector2Int at = MagicKit.BowHitAt(context.GameBoard, piece, cursor.x, cursor.y);
    bool boss = context.GameBoard.BossAt(at.x, at.y);
    GamePiece hit = context.PieceAt(at);
    if (at == cursor || (boss && context.GameBoard.BossAt(cursor.x, cursor.y)) || (hit != null && hit == context.PieceAt(cursor))) return "ここを射る"; // ボス・巨人は何マスも占める
    if (boss) return "手前のボスに当たる";
    if (hit == null) return "手前の壁に当たる";
    return $"手前の{(hit.player == piece.player ? "味方の" : "")}{HandUIManager.GetJapaneseName(hit.type)}に当たる";
  }

  public override string GetTargetPrompt(int index)
  {
    return "矢を射る自分の駒を選択";
  }

  public override string GetDestinationPrompt()
  {
    return "射る相手か壁を選択（横と前方。手前に駒や壁があれば、矢はそれに当たる）";
  }

  // 射れる相手がいる自分の駒
  public override bool IsValidTarget(SkillContext context, Vector2Int pos)
  {
    GamePiece piece = context.PieceAt(pos);
    return MagicKit.IsOwnPiece(context, piece) && MagicKit.BowTargets(context.GameBoard, piece).Count > 0;
  }

  // 選んだ駒（context.Targets[0]）が to を射れるか
  public override bool IsValidDestination(SkillContext context, Vector2Int to)
  {
    if (context.Targets.Count == 0) return false;
    GamePiece piece = context.PieceAt(context.Targets[0]);
    return MagicKit.IsOwnPiece(context, piece) && MagicKit.CanBowHit(context.GameBoard, piece, to.x, to.y);
  }

  // 1 段階目：カーソルの自分の駒が射れる相手のマス
  public override List<Vector2Int> GetAreaCells(SkillContext context, Vector2Int cursor)
  {
    GamePiece piece = context.PieceAt(cursor);
    if (!MagicKit.IsOwnPiece(context, piece)) return null;
    return MagicKit.BowTargets(context.GameBoard, piece);
  }

  // 2 段階目：矢の軌道（当たるマスまで）
  public override List<Vector2Int> GetDestinationAreaCells(SkillContext context, Vector2Int cursor)
  {
    GamePiece piece = context.PieceAt(context.Targets[0]);
    if (piece == null) return null;
    Vector2Int at = MagicKit.BowHitAt(context.GameBoard, piece, cursor.x, cursor.y);
    List<Vector2Int> path = new List<Vector2Int>();
    foreach (MatchSquare c in PieceRules.ArrowPath(piece.X, piece.Y, cursor.x, cursor.y))
    {
      path.Add(c);
      if (at == (Vector2Int)c) break;
    }
    return path;
  }

  public override void Execute(SkillContext context)
  {
    if (context.Targets.Count == 0 || !context.Destination.HasValue) return;
    GamePiece archer = context.PieceAt(context.Targets[0]);
    SpecialContext tl = context.Timeline;
    if (archer == null || tl == null) return;
    // 矢が当たるマス（途中に駒・壁・ボスがあれば、いちばん手前のもの）
    Vector2Int at = MagicKit.BowHitAt(context.GameBoard, archer, context.Destination.Value.x, context.Destination.Value.y);
    if (!tl.BossAt(at.x, at.y) && !tl.CanHitWall(at.x, at.y) && context.PieceAt(at) == null) return;
    Vector2Int from = new Vector2Int(archer.X, archer.Y);

    // 1. 弓を引き絞って放つ → 矢が飛ぶ。合戦将棋型は、命中の予定を入れて対局の時間で待つ（命中は GameSystem.LandStrikes → Land）
    MagicStrike strike = context.GameSystem.LaunchStrike(StrikeKind.Bow, at, from, 0, context.Player);
    if (context.Fx != null) context.Fx.BowShot(archer, from, at, context.Destination.Value, tl.Time, strike);
    if (strike != null) return;
    tl.Wait(DrawTime + FlightTime);
    Land(context.GameBoard, context.Player, from, at, tl, context.Fx);
    tl.Wait(0.4f);
  }

  // 2. 命中：今の時刻 tl.Time に、矢が届いたマス at にあるもの（ボス・壁・駒）に当てる。BoardSimulator.LandBow と同じ。
  // 何もなくなっていれば外れ。狙うときに王将には当てられないのと同じで、矢が飛んでいる間に入ってきた王将には当たらない
  public static void Land(GameBoard board, PlayerType owner, Vector2Int from, Vector2Int at, SpecialContext tl, MagicFx fx)
  {
    GamePiece archer = board.GetPieceAt(from.x, from.y); // 射た駒（いなくなっていれば null）
    if (archer != null && archer.player != owner) archer = null;
    GamePiece target = board.GetPieceAt(at.x, at.y);
    if (tl.BossAt(at.x, at.y))
    {
      tl.HitBoss(new[] { at }); // 討伐任務：ボスを射る
      Debug.Log($"弓矢！ ({from.x}, {from.y}) → ({at.x}, {at.y}) のボスに命中");
    }
    else if (tl.CanHitWall(at.x, at.y))
    {
      tl.HitWalls(new[] { at }, "弓矢"); // 魔法「壁」を射る（耐久 -1）
    }
    else if (target == null || target.type == PieceType.King)
    {
      Debug.Log($"弓矢！ ({at.x}, {at.y}) には、もう当たる相手がいなかった");
    }
    else
    {
      string name = HandUIManager.GetJapaneseName(target.type);
      if (SpecialContext.IsExplosive(target))
      {
        tl.Explode(at.x, at.y);
        Debug.Log($"弓矢！ ({at.x}, {at.y}) の{name}を射抜いて爆発させた！");
      }
      else
      {
        Vector2Int dir = new Vector2Int(System.Math.Sign(at.x - from.x), System.Math.Sign(at.y - from.y));
        bool own = target.player == owner;
        // 味方の駒に当たれば消失、相手の駒は取り（盾・カウンターなどなら防がれる）
        bool pierced = own ? tl.Vanish(target, Reason, dir) : tl.Capture(target, dir, archer, true);
        Debug.Log($"弓矢！ ({at.x}, {at.y})：{(own ? "味方の" : "")}{name}{(pierced ? "を射抜いた！" : "に当たったが、倒せなかった")}");
      }
    }
    if (fx != null) fx.BowHit(at, tl.Time);
  }
}

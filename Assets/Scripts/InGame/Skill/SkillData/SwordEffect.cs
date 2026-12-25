using System.Collections.Generic;
using UnityEngine;

// 通常魔法「剣」（Prototype の src/defs/magic/sword.js）。
// 自分の駒（王将も可）を1つ選び、次に発動する向きを選んで、その向きの3マスにいる相手の駒をすべて取る。
// 向きは十字キーで8方向（最初は前）。上下左右は1×3、斜めは角を囲む鍵括弧の形（右前なら 前・右前・右）。PieceRules.SwordSquares。
// 範囲内の火薬は（敵味方問わず）爆発し、壁は（敵味方問わず）耐久が 1 減る。取りなので盾で防がれる。取った駒は持ち駒になる。
// 向きを選んでいる間は、その向きの3マスを盤に塗る（斬れるものがなければ赤）。
// ボスへのダメージ（剣の攻撃力）は RaidRules.MagicBossDamage の "Sword"
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Sword")]
public class SwordEffect : SkillEffect
{
  // 構えてから斬撃の弧が前方の駒に届くまで（MagicFx.SwordSlash と合わせる）
  public const float WindUp = 0.15f;
  public const float SweepTime = 0.18f;

  public override int TargetCount => 1;
  public override bool PicksOwnPiece => true;

  // 発動する向き（context.Orient。0 = 前、右回りに 8 方向）
  public override bool AimsDirection => true;
  public override int OrientCount => PieceRules.SwordOrientCount;
  public override string GetOrientLabel(int orient) => PieceRules.SwordOrientName(orient);
  public override int OrientOfDirection(SkillContext context, Vector2Int boardDir)
  {
    return PieceRules.SwordOrientOf(context.Player, boardDir.x, boardDir.y);
  }

  public override string GetTargetPrompt(int index)
  {
    return "剣を振るう自分の駒を選択（次に向きを選ぶ）";
  }

  public override bool IsValidTarget(SkillContext context, Vector2Int pos)
  {
    GamePiece piece = context.PieceAt(pos);
    return MagicKit.IsOwnPiece(context, piece) && MagicKit.SwordHasTarget(context.GameBoard, piece, context.Orient);
  }

  // 自分の駒から見て、今の向きの 3 マス
  public override List<Vector2Int> GetAreaCells(SkillContext context, Vector2Int cursor)
  {
    GamePiece piece = context.PieceAt(cursor);
    if (!MagicKit.IsOwnPiece(context, piece)) return null;
    return MagicKit.SwordSquares(context.GameBoard, piece, context.Orient);
  }

  // 今の向きに斬れるものがなければ、範囲全体が選べない
  public override List<Vector2Int> GetAreaBlockers(SkillContext context, Vector2Int cursor, List<Vector2Int> area)
  {
    GamePiece piece = context.PieceAt(cursor);
    if (MagicKit.SwordHasTarget(context.GameBoard, piece, context.Orient)) return new List<Vector2Int>();
    return new List<Vector2Int>(area);
  }

  public override string BlockedText => "その向きには斬れる相手も壁もありません";

  public override void Execute(SkillContext context)
  {
    GamePiece caster = context.PieceAt(context.Targets[0]);
    SpecialContext tl = context.Timeline;
    if (caster == null || tl == null) return;
    Vector2Int from = new Vector2Int(caster.X, caster.Y);

    // 構え → 選んだ向きへ斬撃の弧。合戦将棋型は、振り抜く予定を入れて対局の時間で待つ（当たるのは GameSystem.LandStrikes → Land）
    MagicStrike strike = context.GameSystem.LaunchStrike(StrikeKind.Sword, from, from, context.Orient, context.Player);
    PieceRules.SwordDirection(caster.player, context.Orient, out int dirX, out int dirY);
    if (context.Fx != null) context.Fx.SwordSlash(caster, new Vector2Int(dirX, dirY), tl.Time);
    if (strike != null) return;
    tl.Wait(WindUp + SweepTime);
    Land(context.GameBoard, context.Player, from, context.Orient, tl, context.Fx);
    tl.Wait(0.2f);
  }

  // 振り抜いた：今の時刻 tl.Time に、from から見て orient の向きの 3 マスを斬る（from は発動したときのマス。使った駒が動いても変わらない）。
  // BoardSimulator.LandSword と同じ
  public static void Land(GameBoard board, PlayerType owner, Vector2Int from, int orient, SpecialContext tl, MagicFx fx)
  {
    GamePiece caster = board.GetPieceAt(from.x, from.y); // 斬った駒（いなくなっていれば null）
    if (caster != null && caster.player != owner) caster = null;

    // 範囲内の駒：相手の駒は取る（CapturePiece 経由。盾なら防がれる）、火薬は敵味方問わず爆発、それ以外の味方の駒は無視
    List<Vector2Int> cells = MagicKit.SwordSquares(board, owner, from.x, from.y, orient);
    List<GamePiece> inRange = MagicKit.PiecesIn(board, cells); // 巨人は 1 回だけ
    if (fx != null) fx.SwordHit(inRange, tl.Time);
    tl.HitBoss(cells); // 討伐任務：範囲がボスに重なれば斬る

    foreach (GamePiece q in inRange)
    {
      if (!tl.IsAlive(q) || q.player == owner || SpecialContext.IsExplosive(q)) continue;
      string name = HandUIManager.GetJapaneseName(q.type);
      if (tl.Capture(q, new Vector2Int(Mathf.Clamp(q.X - from.x, -1, 1), Mathf.Clamp(q.Y - from.y, -1, 1)), caster))
      {
        Debug.Log($"({q.X}, {q.Y})：{q.player} の{name}を剣で斬った！");
      }
    }
    foreach (GamePiece q in inRange)
    {
      if (tl.IsAlive(q) && SpecialContext.IsExplosive(q)) tl.Explode(q.X, q.Y);
    }
    tl.HitWalls(MagicKit.SwordSquares(board, owner, from.x, from.y, orient), "剣"); // 範囲の壁も 1 回ずつ斬る
  }
}

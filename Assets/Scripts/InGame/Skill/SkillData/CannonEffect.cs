using System.Collections.Generic;
using UnityEngine;

// 必殺魔法「破壊砲」（Prototype の src/defs/magic/cannon.js）。
// 縦 3×9（連続する 3 筋。カーソル位置を中央の筋とする。盤の端では内側へずらす）の範囲に、術者の側から盤の端から端へ破壊光線を放つ。
// 範囲内の駒はすべて消失し（取りではないので盾は無効・火薬は爆発しない）、マスは破壊される（対局中は戻らない）。
// どちらかの王将がいる範囲は選べない。向きは縦のみ（横 9×3 も入れるなら OrientCount を 2 にして Band の horizontal を切り替える）
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Cannon")]
public class CannonEffect : SkillEffect
{
  public const string Reason = "破壊砲";

  // 演出の長さ（MagicFx の CannonCharge・CannonFire と合わせる）
  public const float ChargeTime = 0.65f;
  public const float FireTime = 0.25f;

  public override int TargetCount => 1;
  public override bool UsesArea => true;

  public override string GetTargetPrompt(int index)
  {
    return "破壊光線を放つ範囲を選択（縦3×9。範囲の駒は消失し、マスは破壊される）";
  }

  // 範囲だけを塗る（選べる中心のマスは光らせない）
  public override List<Vector2Int> GetPreviewCells(SkillContext context, Vector2Int cursor)
  {
    return new List<Vector2Int>();
  }

  public override List<Vector2Int> GetAreaCells(SkillContext context, Vector2Int cursor)
  {
    return MagicKit.Band(cursor.x, cursor.y, false);
  }

  public override List<Vector2Int> GetAreaBlockers(SkillContext context, Vector2Int cursor, List<Vector2Int> area)
  {
    return MagicKit.KingSquares(context.GameBoard, area);
  }

  public override string BlockedText => "王将がいる範囲（赤）は選べません";

  public override string GetOrientLabel(int orient)
  {
    return "縦3×9";
  }

  public override void Execute(SkillContext context)
  {
    Vector2Int at = context.Targets[0];
    SpecialContext tl = context.Timeline;
    GameSystem system = context.GameSystem;
    PlayerType owner = context.Player;
    List<Vector2Int> cells = MagicKit.Band(at.x, at.y, false);

    if (tl == null)
    {
      List<Vector2Int> kept = KeptCells(system, context.GameBoard, cells);
      foreach (GamePiece q in MagicKit.PiecesIn(context.GameBoard, cells)) system.VanishPiece(q, Reason);
      foreach (Vector2Int c in cells)
      {
        if (!kept.Contains(c)) system.BreakCell(c.x, c.y);
      }
      return;
    }

    // 1. 充填。合戦将棋型は、発射の予定を入れて対局の時間で待つ（発射は GameSystem.LandStrikes → Land）
    MagicStrike strike = system.LaunchStrike(StrikeKind.Cannon, at, at, 0, owner);
    if (context.Fx != null) context.Fx.CannonCharge(cells, owner, tl.Time);
    if (strike != null) return;
    tl.Wait(ChargeTime);
    Land(system, context.GameBoard, at, owner, tl, context.Fx);
    tl.Wait(0.5f);
  }

  // 壊さないマス：討伐任務の、防壁に守られている駒のマス（防壁は HP が 1 減り、守られた駒は消えない：GameSystem.VanishPiece）と、
  // 溜めている間に範囲へ入ってきた王将のマス
  static List<Vector2Int> KeptCells(GameSystem system, GameBoard board, List<Vector2Int> cells)
  {
    return cells.FindAll(c =>
    {
      GamePiece q = board.GetPieceAt(c.x, c.y);
      return system.IsShieldedByWall(c.x, c.y) || (q != null && q.type == PieceType.King);
    });
  }

  // 2. 発射：今の時刻 tl.Time に光線を放ち、範囲の駒・ボスに当てて、マスを壊す。BoardSimulator.LandCannon と同じ。
  // 選ぶときに王将を巻き込めないのと同じで、溜めている間に範囲へ入ってきた王将は残る（そのマスも壊れない）
  public static void Land(GameSystem system, GameBoard board, Vector2Int at, PlayerType owner, SpecialContext tl, MagicFx fx)
  {
    List<Vector2Int> cells = MagicKit.Band(at.x, at.y, false);
    int f = SpecialContext.Forward(owner); // 光線の進む向き（術者の側から相手の側へ）
    // 巨人は何マス重なっても 1 回の攻撃（生き残れば、そのマスは壊れない：GameSystem.BreakCell）
    List<GamePiece> victims = MagicKit.PiecesIn(board, cells);
    List<Vector2Int> kept = KeptCells(system, board, cells);

    if (fx != null) fx.CannonFire(cells, owner, tl.Time);
    tl.Wait(FireTime);

    // 3. 範囲内の駒をすべて消失させる（盾は関係なく、火薬も爆発しない）。駒は光線の進む向きへ吹き飛ぶ
    int[] lost = new int[2];
    foreach (GamePiece q in victims)
    {
      if (q.type == PieceType.King) continue;
      PlayerType side = q.player;
      if (tl.Vanish(q, Reason, new Vector2Int(f, 0))) lost[side == PlayerType.Player1 ? 0 : 1]++;
    }
    tl.HitBoss(cells); // 討伐任務：帯がボスに重なれば当たる
    tl.Wait(0.25f);

    // 4. 範囲内のマスをすべて破壊状態にする（光線の進む向きに、術者の側から崩れていく）
    List<Vector2Int> order = new List<Vector2Int>(cells);
    order.Sort((a, b) => a.x * f - b.x * f);
    int prev = int.MinValue;
    foreach (Vector2Int c in order)
    {
      int step = c.x * f;
      if (prev != int.MinValue && step != prev) tl.Wait(0.035f);
      prev = step;
      tl.ScheduleState(() =>
      {
        if (!system.BossAt(c.x, c.y) && !kept.Contains(c)) system.BreakCell(c.x, c.y); // ボスのいるマス・防壁に守られていた駒のマスは壊さない
      });
    }
    Debug.Log($"破壊砲が筋 {cells[0].y}〜{cells[cells.Count - 1].y} を撃ち抜いた！ 駒 {lost[0] + lost[1]} 枚が消失（先手 {lost[0]}・後手 {lost[1]}）");
  }
}

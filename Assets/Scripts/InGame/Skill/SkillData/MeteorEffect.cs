using System.Collections.Generic;
using UnityEngine;

// 必殺魔法「隕石」（Prototype の src/defs/magic/meteor.js）。
// 自陣か中立の、破壊されていないマスを中心に 3×3 へ隕石を落とす（3×3 は盤外にはみ出してもよい。はみ出した分は何も起こらない）。
// 合戦将棋型は、着弾するまで（発動から MeteorImpactSec 秒）何も起こらず、着弾した時点で範囲にいる駒・ボスに当たる（Land）。
// 範囲の駒は敵味方問わずすべて消失する（取りではないので盾では防げない。火薬は誘爆せず、そのまま消える）。
// 着弾したあと、範囲の破壊されていないマスが 10 ターン炎上する（合戦将棋型は発動から MeteorIgniteSec 秒後。着弾してから炎上するまでに範囲へ入った駒は消えない。壁のマスは炎上しない。着弾した時点で範囲にある壁は、耐久が 1 減る。中心に壁のマスを選んでもよい）。どちらかの王将が範囲にいる位置は選べない
//
// 飛竜の空（BoardCells.IsSky）：範囲に地上のマスが 1 つでもあれば、今までどおり激突する（炎上するのは地上のマスだけ）。
// 範囲がすべて空なら激突せずに落ちていき、飛んでいるボスにだけ当たる（ダメージ 2 倍と 5 秒間の気絶。駒は消えず、炎上もしない。BoardCells.FallsIntoSky）
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Meteor")]
public class MeteorEffect : SkillEffect
{
  public const string Reason = "隕石";
  public const int BurnTurns = 10;

  public override int TargetCount => 1;
  public override bool UsesArea => true;

  public override string GetTargetPrompt(int index)
  {
    return "隕石を落とす中心のマスを選択（自陣か中立。3×3 の駒は消失し、10ターン炎上）";
  }

  // 選べる中心のマスを全部光らせると範囲の表示と重なって見づらいので、範囲だけを塗る
  public override List<Vector2Int> GetPreviewCells(SkillContext context, Vector2Int cursor)
  {
    return new List<Vector2Int>();
  }

  // カーソル位置を中心とした 3×3（盤内の分だけ）
  public override List<Vector2Int> GetAreaCells(SkillContext context, Vector2Int cursor)
  {
    return MagicKit.SquareArea(cursor.x, cursor.y, 1);
  }

  // 中心が自陣・中立以外か破壊マスなら中心のマス、王将がいればそのマスが選べない原因
  public override List<Vector2Int> GetAreaBlockers(SkillContext context, Vector2Int cursor, List<Vector2Int> area)
  {
    List<Vector2Int> blockers = new List<Vector2Int>();
    // 討伐任務（ボスがいる）は敵陣も中心にできる
    bool raid = context.GameBoard.Boss != null && context.GameBoard.Boss.active;
    bool centerOk = (raid || BoardZones.IsOwnZone(context.Player, cursor.x) || BoardZones.ZoneOf(cursor.x) == BoardZone.Neutral)
                    && !context.GameBoard.Cells.IsBroken(cursor.x, cursor.y);
    if (!centerOk) blockers.Add(cursor);
    blockers.AddRange(MagicKit.KingSquares(context.GameBoard, area));
    return blockers;
  }

  public override string BlockedText => "中心は自陣か中立のマス（討伐任務は敵陣も可。破壊マス以外）。王将を巻き込む範囲（赤）は選べません";

  public override void Execute(SkillContext context)
  {
    Vector2Int center = context.Targets[0];
    SpecialContext tl = context.Timeline;
    GameSystem system = context.GameSystem;
    List<Vector2Int> area = MagicKit.SquareArea(center.x, center.y, 1);

    // 合戦将棋型：着弾の予定を入れて、対局の時間で待つ（着弾は GameSystem.LandMeteors → Land）
    MeteorStrike strike = system.LaunchMeteor(center.x, center.y, context.Player);

    // 落下予告（範囲が赤く明滅）→ 術者の側の斜め上から落下 → 着弾
    if (context.Fx != null) context.Fx.MeteorFall(center, area, context.Player, context.Time, strike);
    if (strike != null)
    {
      // 着弾したあとの炎上も予定にする（MeteorIgniteTicks）
      foreach (Vector2Int s in area) system.SetBurning(s.x, s.y, BurnTurns, system.Policy.MeteorIgniteTicks);
      Debug.Log($"({center.x}, {center.y}) へ隕石が落ちてくる（{system.Policy.Ruleset.Durations.MeteorImpactSec:0.0} 秒後に着弾）");
      return;
    }
    if (tl == null)
    {
      if (HitThroughSky(system, context.GameBoard, center, area)) return;
      foreach (GamePiece q in MagicKit.PiecesIn(context.GameBoard, area)) system.VanishPiece(q, Reason); // 巨人は何マス重なっても 1 回
      system.HitWallCells(area, Reason);
      foreach (Vector2Int s in area) system.SetBurning(s.x, s.y, BurnTurns, system.Policy.MeteorIgniteTicks);
      return;
    }
    tl.Wait(MagicFx.MeteorFallTime);
    Land(system, context.GameBoard, center, tl);
    tl.Wait(0.5f);

    // 範囲のマスを炎上させる（破壊マスは SetBurning 側で除外される）。本将棋型はこの演出の時刻に、
    // 合戦将棋型（時間停止中・版 3 までの棋譜）は ScheduleState がすぐ行うので、着火の予定（MeteorIgniteTicks）を入れて対局の時間で待つ
    tl.ScheduleState(() =>
    {
      foreach (Vector2Int s in area) system.SetBurning(s.x, s.y, BurnTurns, system.Policy.MeteorIgniteTicks);
    });
    tl.Wait(0.6f);
  }

  // 着弾：今の時刻 tl.Time に、center を中心とした 3×3 の駒・ボスに当てる（炎上は別）。BoardSimulator.LandMeteor と同じ。
  // 選ぶときに王将を巻き込めないのと同じで、落下中に範囲へ入ってきた王将は残る
  public static void Land(GameSystem system, GameBoard board, Vector2Int center, SpecialContext tl)
  {
    List<Vector2Int> area = MagicKit.SquareArea(center.x, center.y, 1);
    if (HitThroughSky(system, board, center, area)) return;

    // 範囲の駒はすべて消失（火薬も誘爆せず、そのまま消える）。駒は中心から外へ吹き飛ぶ。
    // 巨人は何マス重なっても 1 回の攻撃（生き残った巨人は数えない）
    int n = 0;
    foreach (GamePiece q in MagicKit.PiecesIn(board, area))
    {
      if (q.type == PieceType.King) continue;
      Vector2Int dir = new Vector2Int(System.Math.Sign(q.X - center.x), System.Math.Sign(q.Y - center.y));
      if (tl.Vanish(q, Reason, dir)) n++;
    }
    system.HitBossCells(area, BossHit.OfMeteor(false)); // 討伐任務：3×3 がボスに重なれば当たる（炎上はボスに効かない）
    tl.HitWalls(area, Reason); // 範囲の壁は 1 回ずつ攻撃を受ける
    Debug.Log($"({center.x}, {center.y}) に隕石が落下！ {(n > 0 ? $"駒 {n} 個が消失し、" : "")}周囲が {BurnTurns} ターン炎上する！");
  }

  // 範囲がすべて空なら、激突せずに落ちていく：飛んでいるボスに重なれば 2 倍のダメージを与えて気絶させるだけ。空へ落ちたら true
  static bool HitThroughSky(GameSystem system, GameBoard board, Vector2Int center, List<Vector2Int> area)
  {
    if (!board.Cells.FallsIntoSky(area)) return false;
    int dealt = system.HitBossCells(area, BossHit.OfMeteor(true));
    Debug.Log($"({center.x}, {center.y}) の隕石は空へ落ちていった{(dealt > 0 ? $"（ボスに {dealt} ダメージ）" : "")}");
    return true;
  }
}

using System.Collections.Generic;
using UnityEngine;

// 超常魔法「ブラックホール」（Unity 版だけの魔法。Prototype にはない）。
// 選んだマスを中心に 3×3 のブラックホールを出し、5×5（MatchConfig.BlackHoleRadius。盤外にはみ出してもよい）にある駒を、敵味方問わず飲み込んで破壊する。
//  ・対局が終わるまで開き続け、あとから範囲に入った駒も飲み込む（王将は残る。GameSystem.BlackHole.cs）
//  ・攻撃ではなく丸ごと飲み込む：盾・巨人と防壁の HP・防壁の後ろの守りは効かず、火薬も爆発しない。持ち駒にもならない
//  ・炎上・落とし穴・壁も吸い込み、そのマスは通常に戻る（破壊マスは変わらない）
//  ・どちらかの王将が 5×5 にいる位置は選べない（隕石・破壊砲と同じ）
//  ・討伐任務だけは BlackHoleSec 秒で消える。その間、ボスへダメージを与えて中心へ引き寄せる
[CreateAssetMenu(menuName = "UltimateShogi/Effects/BlackHole")]
public class BlackHoleEffect : SkillEffect
{
  public const string Reason = "ブラックホール";

  public override int TargetCount => 1;
  public override bool UsesArea => true;

  public override string GetTargetPrompt(int index)
  {
    return "ブラックホールの中心のマスを選択（5×5 の駒・炎上・壁などを、敵味方問わず飲み込み続ける）";
  }

  // 選べる中心のマスを全部光らせると範囲の表示と重なって見づらいので、範囲だけを塗る
  public override List<Vector2Int> GetPreviewCells(SkillContext context, Vector2Int cursor)
  {
    return new List<Vector2Int>();
  }

  // カーソル位置を中心とした 5×5（盤内の分だけ）
  public override List<Vector2Int> GetAreaCells(SkillContext context, Vector2Int cursor)
  {
    return MagicKit.SquareArea(cursor.x, cursor.y, MatchConfig.BlackHoleRadius);
  }

  // 王将がいるマスが選べない原因
  public override List<Vector2Int> GetAreaBlockers(SkillContext context, Vector2Int cursor, List<Vector2Int> area)
  {
    return MagicKit.KingSquares(context.GameBoard, area);
  }

  public override string BlockedText => "王将を巻き込む範囲（赤）は選べません";

  public override void Execute(SkillContext context)
  {
    Vector2Int c = context.Targets[0];
    SpecialContext tl = context.Timeline;
    GameSystem system = context.GameSystem;

    // 範囲に無敵の駒がいれば、開いたとたんに消される（何も飲み込まない。InvincibleRules）
    if (system.HasInvincibleIn(c.x, c.y))
    {
      if (context.Fx != null) context.Fx.BlackHole(c, context.Time);
      if (tl != null) tl.Wait(MagicFx.BlackHoleOpenTime + MagicFx.BlackHolePullTime);
      Debug.Log($"({c.x}, {c.y}) のブラックホールは、無敵の駒に消し飛ばされた！");
      return;
    }

    // 開いたままにする（このあとは GameSystem.SwallowOpenHoles・TickBlackHoles が飲み込み続ける）
    BlackHoleField hole = system.OpenBlackHole(c.x, c.y, context.Player, out bool opening);
    if (context.Fx != null) context.Fx.BlackHole(c, context.Time, hole);
    if (opening)
    {
      // 合戦将棋型：穴が開ききってから飲み込み始める（GameSystem.TickBlackHoles）
      Debug.Log($"({c.x}, {c.y}) にブラックホールが開き始めた");
      return;
    }
    if (system.IsRaid || tl == null)
    {
      if (tl != null) tl.MarkHit(Vector2Int.zero);
      Log(c, system.SwallowPieces(c.x, c.y), system.SwallowCells(c.x, c.y));
      return;
    }

    // 基本対戦・棋士戦：穴が開く → 5×5 の駒とマスの状態を飲み込む
    tl.Wait(MagicFx.BlackHoleOpenTime);
    tl.MarkHit(Vector2Int.zero);
    int n = system.SwallowPieces(c.x, c.y);
    tl.ScheduleState(() => Log(c, n, system.SwallowCells(c.x, c.y)));
    tl.Wait(MagicFx.BlackHolePullTime);
  }

  static void Log(Vector2Int c, int pieces, int cells)
  {
    Debug.Log($"({c.x}, {c.y}) にブラックホールが出現！ 駒 {pieces} 個{(cells > 0 ? $"・炎上や壁などのマス {cells} つ" : "")}を飲み込んだ");
  }
}

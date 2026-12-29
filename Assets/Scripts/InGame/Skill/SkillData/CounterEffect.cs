using UnityEngine;

// 通常魔法「カウンター」。自分の王将を、しばらくの間（本将棋型は 1 ターン・合戦将棋型は 3 秒）カウンター状態にする：
// 攻撃を無効化し、近くから攻撃してきた相手に 1.5 倍のダメージで反撃する（CounterRules・GameSystem.BattleMagic.cs）。
// 前の決まり（VersusOld・Prototype の棋譜の再生）では、どの自分の駒にもかけられ、相手の取りを 1 回だけ無効にして、
// 前方 1×3 マスにいれば動いて取り返す（GameSystem.CapturePiece・ResolveCounters。Prototype の src/defs/magic/counter.js）
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Counter")]
public class CounterEffect : SkillEffect
{
  public override int TargetCount => 1;
  public override bool PicksOwnPiece => true;

  public override string GetTargetPrompt(int index)
  {
    return "カウンター状態にする自分の駒を選択";
  }

  public override bool IsValidTarget(SkillContext context, Vector2Int pos)
  {
    GamePiece piece = context.PieceAt(pos);
    return MagicKit.IsOwnPiece(context, piece) && !piece.hasCounter && !PieceRules.IsCountering(piece);
  }

  public override void Execute(SkillContext context)
  {
    GamePiece piece = context.PieceAt(context.Targets[0]);
    if (piece == null) return;
    context.GameSystem.GiveCounter(piece);
    if (context.Timeline != null) context.Timeline.Wait(0.5f);
  }
}

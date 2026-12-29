using UnityEngine;

// 必殺魔法「ファランクス」。盾状態の自分の王将を、ファランクス状態にする（盾はそのまま。盾が割れると終わる）：
// 合戦将棋型は攻撃が 3 マス・2 倍・間隔が半分、本将棋型は手番の終わりに敵へ 1 マス進んで攻撃する（PhalanxRules・GameSystem.BattleMagic.cs）。
// 前の決まり（VersusOld・Prototype の棋譜の再生）では、王将以外の盾の駒にかけて、手番の終わりに前進して前方 1×3 を突く（PhalanxAdvance）
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Phalanx")]
public class PhalanxEffect : SkillEffect
{
  public override int TargetCount => 1;
  public override bool PicksOwnPiece => true;

  public override string GetTargetPrompt(int index)
  {
    return "ファランクス状態にする盾状態の自分の駒を選択（王将以外）";
  }

  public override bool IsValidTarget(SkillContext context, Vector2Int pos)
  {
    GamePiece piece = context.PieceAt(pos);
    return MagicKit.IsOwnPiece(context, piece) && piece.hasShield && !piece.hasPhalanx
      && (piece.type != PieceType.King || (context.GameSystem != null && context.GameSystem.MagicTargetsKingOnly));
  }

  public override void Execute(SkillContext context)
  {
    GamePiece piece = context.PieceAt(context.Targets[0]);
    if (piece == null) return;
    context.GameSystem.GivePhalanx(piece);
    if (context.Timeline != null) context.Timeline.Wait(0.6f);
  }
}

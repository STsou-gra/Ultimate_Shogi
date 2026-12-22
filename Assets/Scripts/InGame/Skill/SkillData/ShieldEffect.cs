using UnityEngine;

// 通常魔法「盾」（Prototype の src/defs/magic/shield.js）。
// 盾状態ではない自分の駒を1つ選び、盾状態にする。盾状態の駒は、相手の「取り」を1回だけ防ぐ（盾は割れる）。
// 消失（爆発・炎上・落とし穴など）は防げない。判定は GameSystem.CapturePiece の中で行う。
// 棋士戦では、王将の盾が割れたあとしばらくは王将に張り直せない（GameModeDef.KingShieldCooldown）
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Shield")]
public class ShieldEffect : SkillEffect
{
  public override int TargetCount => 1;
  public override bool PicksOwnPiece => true;

  public override string GetTargetPrompt(int index)
  {
    return "盾状態にする自分の駒を選択";
  }

  public override bool IsValidTarget(SkillContext context, Vector2Int pos)
  {
    GamePiece piece = context.PieceAt(pos);
    if (!MagicKit.IsOwnPiece(context, piece) || piece.hasShield) return false;
    return piece.type != PieceType.King || context.GameSystem == null || context.GameSystem.KingShieldWait(context.Player) == 0;
  }

  public override void Execute(SkillContext context)
  {
    GamePiece piece = context.PieceAt(context.Targets[0]);
    if (piece == null) return;
    context.GameSystem.GiveShield(piece);
    if (context.Timeline != null) context.Timeline.Wait(0.5f);
  }
}

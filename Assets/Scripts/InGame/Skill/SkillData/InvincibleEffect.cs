using UnityEngine;

// 超常魔法「無敵」（Unity 版だけの魔法。Prototype にはない）。
// 自分の駒（王将も可。火薬・アンデッド・巨人は不可。討伐任務では王将だけ）を 1 つ選び、5 ターン（InvincibleRules.Turns。合戦将棋型は 10 秒）の間、無敵にする。
//  ・攻撃を受けない。攻撃したのが駒なら、その駒に返る（代わりに取られる）
//  ・壁・防壁を一撃で壊し、ブラックホール・炎上・落とし穴を消す
//  ・移動範囲が 2 倍になり（同じ動きを同じ向きに 2 回続けた先まで）、通ったマスの相手の駒にも攻撃が当たる
//  ・攻撃のダメージが 2 倍・王将の攻撃の間隔が半分になり、王将の直接操作では、動くだけで体当たりになる
// 決まりは Match/InvincibleRules.cs、盤面の処理は GameSystem.Invincible.cs
[CreateAssetMenu(menuName = "UltimateShogi/Effects/Invincible")]
public class InvincibleEffect : SkillEffect
{
  public override int TargetCount => 1;
  public override bool PicksOwnPiece => true;

  public override string GetTargetPrompt(int index)
  {
    return "無敵にする自分の駒を選択";
  }

  public override bool IsValidTarget(SkillContext context, Vector2Int pos)
  {
    GamePiece piece = context.PieceAt(pos);
    return MagicKit.IsOwnPiece(context, piece) && !PieceRules.IsInvincible(piece) && !PieceRules.IsExplosive(piece.type);
  }

  public override void Execute(SkillContext context)
  {
    GamePiece piece = context.PieceAt(context.Targets[0]);
    if (piece == null) return;
    context.GameSystem.GiveInvincible(piece, InvincibleRules.Turns);
    if (context.Timeline != null) context.Timeline.Wait(0.9f);
  }
}

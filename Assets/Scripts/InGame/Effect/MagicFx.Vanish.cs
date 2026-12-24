using System.Collections.Generic;
using UnityEngine;

// 消失した駒の演出（Prototype の view/events.js の vanished）。MagicFx の続き（partial）
//
//  ・ブラックホール … 穴の中心へ吸い込まれる（MagicFx.BlackHole.cs）
//  ・アンデッド … 成仏する（MagicFx.Undead.cs の OnUndeadDefeated）
//  ・王将 … 「王 消失！」（勝敗に関わるので、これだけは文字を出す）
//  ほかの駒は、燃える・穴に落ちる・吹き飛ぶ演出（BoardCellView・SpecialMoveFx）だけで見せる。
//  Prototype の「炎上！」「落とし穴！」など、理由の文字は出さない（2026-12-23）
//  出す時刻は、駒が消える見た目に合わせる：
//   ・必殺技・魔法・自動行動の中 … 攻撃が届く時刻（ActiveSpecial.HitTime）
//   ・移動して炎上・落とし穴のマスに入った … そのマスに着いたとき（GameSystem.EnterCellFxDelay）
public partial class MagicFx
{
    private static readonly Color KingLostColor = Hex(0xff1744);

    // 倒された駒の通知（取り・消失）
    void OnPieceDefeatedFx(PieceDefeat defeat)
    {
        SpecialContext ctx = gameSystem != null ? gameSystem.ActiveSpecial : null;
        if (defeat.Kind == DefeatKind.Vanish && defeat.Reason == BlackHoleEffect.Reason)
        {
            SwallowGhost(defeat, ctx != null ? Mathf.Max(0f, ctx.HitTime) : 0f);
            return;
        }
        if (defeat.WasUndead)
        {
            OnUndeadDefeated(defeat);
            return;
        }
        if (defeat.Kind != DefeatKind.Vanish) return;
        PopKingVanish(defeat, ctx != null ? Mathf.Max(0f, ctx.HitTime) : (gameSystem != null ? gameSystem.EnterCellFxDelay : 0f));
    }

    // 王将が消失したら、「王 消失！」を delay 秒後に出す
    void PopKingVanish(PieceDefeat defeat, float delay)
    {
        if (defeat.Type != PieceType.King || defeat.Kind != DefeatKind.Vanish) return;
        Vector3 pos = CellWorld(defeat.X, defeat.Y);
        At(delay, () => PopText("王 消失！", pos - ScreenUp * (20f * PX), 50f, Color.white, KingLostColor, Hex(0x2a0000), 40f, 1.4f));
    }
}

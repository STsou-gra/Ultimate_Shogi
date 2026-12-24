using UnityEngine;

// 超常魔法「無敵」の演出。MagicFx の続き（partial）
//
//  無敵になる       … 光が集まり、金色の閃光と虹色の光の粒がはじける。虹色に輝く光は GameTickEffects が出す
//  攻撃をはね返した … 虹色の衝撃波・光の粒・閃光・画面シェイク。攻撃した駒は、元のマスへ跳ね返ってから倒れる
//  切れた           … 光が静かに散る
public partial class MagicFx
{
    public static readonly Color InvincibleColor = Hex(0xffd740);
    public static readonly Color[] InvincibleColors = { Hex(0xff5252), Hex(0xffab40), Hex(0xffff00), Hex(0x69f0ae), Hex(0x40c4ff), Hex(0xe040fb), Color.white };

    // 虹色（時刻 t で色が変わる。白を混ぜて明るくする）
    public static Color InvincibleHue(float t) => Color.Lerp(Color.HSVToRGB(Mathf.Repeat(t, 1f), 0.85f, 1f), Color.white, 0.15f);

    void OnInvincibleGiven(GamePiece piece)
    {
        if (piece == null) return;
        Vector3 pos = piece.transform.position;
        MagicCircle(pos, InvincibleColor, 1.6f);
        Implode(pos, 40, 2.4f * BoardUnit, InvincibleColors, 0.4f, 0.24f);
        At(0.4f, () =>
        {
            if (piece == null) return;
            Vector3 at = piece.transform.position;
            fx.Shockwave(at, InvincibleColor, 4.2f, 0.5f);
            PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
            burst.count = 60; burst.colors = InvincibleColors;
            burst.speed = 380f * PX; burst.life = 0.8f; burst.size = 0.24f;
            fx.Burst(at, burst);
            if (newPieceFx != null) newPieceFx.Flash(InvincibleColor, 0.4f, 0.45f);
            fx.Shake(12f, 0.35f);
        });
    }

    // 攻撃をはね返した・受け付けなかった（攻撃が届く info.Delay 秒後）
    void OnInvincibleGuarded(InvincibleGuard info)
    {
        GamePiece piece = info.Piece;
        if (piece == null) return;
        bool returned = info.Attacker != null;
        At(info.Delay, () =>
        {
            if (piece == null) return;
            Vector3 pos = piece.transform.position;
            fx.Shockwave(pos, InvincibleColor, returned ? 2.8f : 1.9f, 0.4f);
            PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
            burst.count = returned ? 32 : 16; burst.colors = InvincibleColors;
            burst.speed = 280f * PX; burst.life = 0.5f; burst.size = 0.2f;
            fx.Burst(pos, burst);
            if (!returned) return;
            if (newPieceFx != null) newPieceFx.Flash(InvincibleColor, 0.2f, 0.2f);
            fx.Shake(10f, 0.25f);
        });
    }

    void OnInvincibleEnded(GamePiece piece)
    {
        if (piece == null) return;
        PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
        burst.count = 18; burst.colors = InvincibleColors;
        burst.speed = 90f * PX; burst.life = 0.7f; burst.size = 0.16f;
        fx.Burst(piece.transform.position, burst);
    }
}

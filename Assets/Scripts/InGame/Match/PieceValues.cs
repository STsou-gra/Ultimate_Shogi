// 駒の価値（エナジー配分の基準。Prototype の src/defs/pieces.js の value）
// 駒が取られると、取られた側が価値の全額、取った側が価値の半分（切り捨て）のエナジーを得る。
// 棋士戦のプレイヤーは、取った側でも全額を得る（GameModeDef.CaptureEnergy）。
// 各駒プレハブの piecePoint は使わない（値をここ1か所で管理し、CPU・棋譜・サーバーからも引けるようにする）
public static class PieceValues
{
    public static int Of(PieceType type)
    {
        switch (type)
        {
            case PieceType.Pawn: return 1;
            case PieceType.Lance: return 2;
            case PieceType.Knight: return 2;
            case PieceType.SilverGeneral: return 3;
            case PieceType.GoldGeneral: return 3;
            case PieceType.Bishop: return 5;
            case PieceType.Rook: return 5;
            case PieceType.King: return 10;
            case PieceType.Gunpowder: return 0; // 取られても誰もエナジーを得ない（爆発するので通常は取られない）
            case PieceType.Sniper: return 3;
            case PieceType.Bird: return 1;      // Prototype の TORI の value
            case PieceType.Giant: return 5;     // Prototype の KYOJIN の value
            case PieceType.BossAkaoni: return 10; // ボスの駒（錬成のコストの半分くらい）
            case PieceType.BossDaishogun: return 10;
            case PieceType.BossMaou: return 10;
            case PieceType.BossHiryu: return 10;
            case PieceType.Kooni: return 0;     // ボスの手下（倒したプレイヤーが得る分は MinionGain）
            case PieceType.GunFu: return 0;     // 大将軍の兵・防壁も同じ
            case PieceType.GunJu: return 0;
            case PieceType.Bouheki: return 0;
            case PieceType.Banpei: return 0;    // 要塞の番兵（倒すと歩が持ち駒に入る。FortressEngine）
            default: return 0;
        }
    }

    // ボスの手下（ボスの席の駒）を倒したプレイヤーが得るエナジー（討伐任務。GameModeDef.MinionEnergy）。強さに合わせて決めた値。
    // 手下の駒の価値（Of）は 0 のまま：取られた側（ボス）は何も得ない
    public static int MinionGain(PieceType type)
    {
        switch (type)
        {
            case PieceType.Banpei: return 1;   // 番兵（倒すと歩も持ち駒に入る）
            case PieceType.GunFu: return 1;    // 軍歩兵
            case PieceType.Kooni: return 2;    // 小赤鬼
            case PieceType.Bouheki: return 2;  // 防壁（3 回攻撃して崩したとき）
            case PieceType.GunJu: return 3;    // 軍銃兵
            // 月面要塞の守護プログラム（Match/MoonFortressEngine.cs）
            case PieceType.MoonBit: return 1;
            case PieceType.MoonSword:
            case PieceType.MoonSniper:
            case PieceType.MoonShield:
            case PieceType.MoonSpear: return 2;
            case PieceType.MoonGiant:
            case PieceType.MoonRyuou:
            case PieceType.MoonRyuma: return 3;
            case PieceType.MoonAkaoni:
            case PieceType.MoonDaishogun:
            case PieceType.MoonMaou:
            case PieceType.MoonHiryu: return 5;
            // 天空要塞の天使駒（Match/SkyFortressEngine.cs）
            case PieceType.SkyCherub: return 1;
            case PieceType.SkyAngel:
            case PieceType.SkySniper:
            case PieceType.SkyWarrior: return 2;
            case PieceType.SkyHisha:
            case PieceType.SkyKaku: return 3;
            default: return 0;
        }
    }

    // 駒を取られた側が得るエナジー
    public static int CapturedSideGain(PieceType type)
    {
        return Of(type);
    }

    // 駒を取った側が得るエナジー（モードによる違いは GameModeDef.CaptureEnergy。ふつうはそちらを呼ぶ）
    public static int CapturerGain(PieceType type)
    {
        return Of(type) / 2; // 0 以上なので切り捨てになる
    }
}

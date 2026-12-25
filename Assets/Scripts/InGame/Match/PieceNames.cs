// 駒の日本語名（Prototype の src/defs/pieces.js の name・label）。
// MonoBehaviour に依存しないので、ルール説明・棋譜・CPU からも同じ名前を使える
public static class PieceNames
{
    // 短い名前（持ち駒の一覧・必殺技の説明など。「歩」「香」…）
    public static string Short(PieceType type)
    {
        switch (type)
        {
            case PieceType.Pawn: return "歩";
            case PieceType.Lance: return "香";
            case PieceType.Knight: return "桂";
            case PieceType.SilverGeneral: return "銀";
            case PieceType.GoldGeneral: return "金";
            case PieceType.Bishop: return "角";
            case PieceType.Rook: return "飛";
            case PieceType.King: return "玉";
            case PieceType.Gunpowder: return "火薬";
            case PieceType.Sniper: return "狙撃手";
            case PieceType.Bird: return "鳥";
            case PieceType.Giant: return "巨人";
            case PieceType.Kooni: return "鬼";
            case PieceType.GunFu: return "軍歩";
            case PieceType.GunJu: return "銃";
            case PieceType.Bouheki: return "壁";
            case PieceType.Banpei: return "番";
            case PieceType.BossAkaoni: return "赤鬼王";
            case PieceType.BossDaishogun: return "大将軍";
            case PieceType.BossMaou: return "大魔王";
            case PieceType.BossHiryu: return "飛竜";
            case PieceType.MoonGiant: return "巨人";
            case PieceType.MoonSword: return "剣";
            case PieceType.MoonSniper: return "狙撃";
            case PieceType.MoonShield: return "盾";
            case PieceType.MoonSpear: return "槍";
            case PieceType.MoonRyuou: return "竜王";
            case PieceType.MoonRyuma: return "竜馬";
            case PieceType.MoonBit: return "ビット";
            case PieceType.MoonAkaoni: return "赤鬼王";
            case PieceType.MoonDaishogun: return "大将軍";
            case PieceType.MoonMaou: return "大魔王";
            case PieceType.MoonHiryu: return "飛竜";
            case PieceType.SkyAngel: return "天使";
            case PieceType.SkySniper: return "狙撃";
            case PieceType.SkyWarrior: return "戦士";
            case PieceType.SkyHisha: return "飛車";
            case PieceType.SkyKaku: return "角行";
            case PieceType.SkyCherub: return "小天使";
            default: return type.ToString();
        }
    }

    // 正式な名前（「歩兵」ではなく、DEVELOPMENT_PLAN の表記に合わせて「歩」「香車」…）
    public static string Full(PieceType type)
    {
        switch (type)
        {
            case PieceType.Pawn: return "歩";
            case PieceType.Lance: return "香車";
            case PieceType.Knight: return "桂馬";
            case PieceType.SilverGeneral: return "銀将";
            case PieceType.GoldGeneral: return "金将";
            case PieceType.Bishop: return "角行";
            case PieceType.Rook: return "飛車";
            case PieceType.King: return "王将";
            case PieceType.Gunpowder: return "火薬";
            case PieceType.Sniper: return "狙撃手";
            case PieceType.Bird: return "鳥";
            case PieceType.Giant: return "巨人";
            case PieceType.Kooni: return "小赤鬼";
            case PieceType.GunFu: return "軍歩兵";
            case PieceType.GunJu: return "軍銃兵";
            case PieceType.Bouheki: return "防壁";
            case PieceType.Banpei: return "番兵";
            case PieceType.BossAkaoni: return "赤鬼王";
            case PieceType.BossDaishogun: return "大将軍";
            case PieceType.BossMaou: return "大魔王";
            case PieceType.BossHiryu: return "飛竜";
            case PieceType.MoonGiant: return "守護プログラム・巨人";
            case PieceType.MoonSword: return "守護プログラム・剣";
            case PieceType.MoonSniper: return "守護プログラム・狙撃手";
            case PieceType.MoonShield: return "守護プログラム・盾";
            case PieceType.MoonSpear: return "守護プログラム・槍";
            case PieceType.MoonRyuou: return "守護プログラム・竜王";
            case PieceType.MoonRyuma: return "守護プログラム・竜馬";
            case PieceType.MoonBit: return "月王のビット";
            case PieceType.MoonAkaoni: return "幻影・赤鬼王";
            case PieceType.MoonDaishogun: return "幻影・大将軍";
            case PieceType.MoonMaou: return "幻影・大魔王";
            case PieceType.MoonHiryu: return "幻影・飛竜";
            case PieceType.SkyAngel: return "天使駒・弓";
            case PieceType.SkySniper: return "天使駒・狙撃手";
            case PieceType.SkyWarrior: return "天使駒・戦士";
            case PieceType.SkyHisha: return "天使駒・飛車";
            case PieceType.SkyKaku: return "天使駒・角行";
            case PieceType.SkyCherub: return "小天使";
            default: return type.ToString();
        }
    }

    // 駒の種類（PieceType の並び順）
    public static readonly PieceType[] All =
    {
        PieceType.Pawn, PieceType.Lance, PieceType.Knight, PieceType.SilverGeneral, PieceType.GoldGeneral,
        PieceType.Bishop, PieceType.Rook, PieceType.King, PieceType.Gunpowder, PieceType.Sniper, PieceType.Bird, PieceType.Giant, PieceType.Kooni,
        PieceType.GunFu, PieceType.GunJu, PieceType.Bouheki, PieceType.Banpei,
        PieceType.BossAkaoni, PieceType.BossDaishogun, PieceType.BossMaou, PieceType.BossHiryu,
        PieceType.MoonGiant, PieceType.MoonSword, PieceType.MoonSniper, PieceType.MoonShield, PieceType.MoonSpear, PieceType.MoonRyuou, PieceType.MoonRyuma,
        PieceType.MoonBit, PieceType.MoonAkaoni, PieceType.MoonDaishogun, PieceType.MoonMaou, PieceType.MoonHiryu,
        PieceType.SkyAngel, PieceType.SkySniper, PieceType.SkyWarrior, PieceType.SkyHisha, PieceType.SkyKaku, PieceType.SkyCherub,
    };
}

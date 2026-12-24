// 盤面のスナップショット（BoardSnapshot）で、必殺技・魔法を GameObject なしで判定・実行するための「種類」と「編成した魔法」。
// GameSystem.CaptureSnapshot が、SpecialMove・SkillEffect のクラスから種類を決めて入れる（GameSystem.Snapshot.cs の SpecialKindOf・MagicKindOf）。
// 判定・効果の中身は BoardSimulator.Skills.cs（元のクラスを変えたら、そちらも同じように変えること）
//
// 種類が Unknown（BoardSimulator が知らない技・魔法）のものがあるスナップショットは、必殺技・魔法の合法手を
// 作った局面の skillActions でしか分からない（行動を当てはめたあとは、その技・魔法は使えないものとして扱う）

// 必殺技の種類（Special/*.cs の 1 クラスに 1 つ）
public enum SpecialKind
{
    None = 0,      // 必殺技なし
    PawnCharge,    // 歩「突撃」（PawnChargeSpecial）
    LancePierce,   // 香「貫通槍」（LancePierceSpecial）
    KnightLeap,    // 桂「天馬跳躍」（KnightLeapSpecial）
    GoldShock,     // 金「金剛衝」（GoldShockSpecial）
    BishopBeam,    // 角「光芒四射」（BishopBeamSpecial）
    RookBeam,      // 飛「龍王旋風」（RookBeamSpecial）
    Unknown,       // BoardSimulator が知らない技
}

// 魔法の種類（Skill/SkillData/*Effect.cs の 1 クラスに 1 つ）
public enum MagicKind
{
    Unknown = 0,
    Shield,         // 盾（ShieldEffect）
    Sword,          // 剣（SwordEffect）
    Pitfall,        // 落とし穴（PitfallEffect）
    DoubleTurn,     // 2回行動（DoubleTurnEffect）
    Swap,           // 駒入替（SwapPieceEffect）
    Explosion,      // 爆発（ExplosionEffect）
    ReplicateKing,  // 王将複製（ReplicateKingEffect）
    Phalanx,        // ファランクス（PhalanxEffect）
    Meteor,         // 隕石（MeteorEffect）
    Cannon,         // 破壊砲（CannonEffect）
    Cataclysm,      // 天変地異（CataclysmEffect）
    WorldEnd,       // 世界の終わり（WorldEndEffect）
    UndeadParadise, // アンデッド・パラダイス（UndeadParadiseEffect）
    TimeStop,       // 停止世界（TimeStopEffect）
    Bomb,           // ボム（BombEffect。2 段階で選ぶ：駒 → 狙うマス。スナップショットの JSON に数で入るので、足すときは末尾に）
    Counter,        // カウンター（CounterEffect）
    Spark,          // 魔力の火花（SparkEffect。動作確認用：自分の駒を 1 つ選ぶ・盤面への効果はない。編成では選べない）
    BlackHole,      // ブラックホール（BlackHoleEffect）
    Bow,            // 弓矢（BowEffect。2 段階で選ぶ：駒 → 射る相手）
    Invincible,     // 無敵（InvincibleEffect）
}

// 編成した魔法 1 つ分（SkillDefinition のうち、判定・効果に使う値）
[System.Serializable]
public class SnapshotSkill
{
    public string id = "";         // SkillDefinition.Id（行動の skill）
    public MagicKind kind;
    public int cost;
    public bool transcendent;      // 超常魔法（1 対局に 1 回・解放条件あり）
    public bool endsTurn;          // SkillDefinition.EndsTurn（手番を使う）

    public SnapshotSkill Clone()
    {
        return (SnapshotSkill)MemberwiseClone();
    }

    // 対象を選ぶ数（SkillEffect.TargetCount と同じ）
    public int TargetCount
    {
        get
        {
            switch (kind)
            {
                case MagicKind.Shield:
                case MagicKind.Counter:
                case MagicKind.Sword:
                case MagicKind.Pitfall:
                case MagicKind.Explosion:
                case MagicKind.Phalanx:
                case MagicKind.Meteor:
                case MagicKind.BlackHole:
                case MagicKind.Cannon:
                case MagicKind.Bomb:
                case MagicKind.Bow:
                case MagicKind.Spark:
                case MagicKind.Invincible:
                    return 1;
                case MagicKind.Swap:
                    return 2;
                default:
                    return 0;
            }
        }
    }

    // 自分の駒を対象・起点に選ぶ魔法か（SkillEffect.PicksOwnPiece と同じ）
    public bool PicksOwnPiece
    {
        get
        {
            switch (kind)
            {
                case MagicKind.Shield:
                case MagicKind.Counter:
                case MagicKind.Sword:
                case MagicKind.Phalanx:
                case MagicKind.Bomb:
                case MagicKind.Bow:
                case MagicKind.Swap:
                case MagicKind.Spark:
                case MagicKind.Invincible:
                    return true;
                default:
                    return false;
            }
        }
    }

    // 範囲の向きの数（SkillEffect.OrientCount と同じ。剣だけ 8 方向）
    public int OrientCount => kind == MagicKind.Sword ? PieceRules.SwordOrientCount : 1;

    // 対象を選んだあとに行き先を選ぶか（SkillEffect.UsesDestination。行き先は MatchAction.to）
    public bool UsesDestination => kind == MagicKind.Bomb || kind == MagicKind.Bow;
}

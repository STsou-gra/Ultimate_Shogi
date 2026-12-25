using UnityEngine;

// 少しあとで当たる攻撃（合戦将棋型。Unity 版だけの決まり）。GameSystem の続き（partial）。BoardSimulator.Skills.cs の LaunchStrike・LandStrikes と同じ
//
//  合戦将棋型は時間が止まらず、演出を待たない。そのため、ボム・剣・弓矢・破壊砲・狙撃は、発動した時に「いつ・どこに当たるか」の予定
//  （MatchState.Strikes）を入れ、対局の時間がその時刻になったら、その時点で範囲にいる駒・ボス・壁に当てる（隕石の LandMeteors と同じ考え方）。
//  爆発・着弾の演出も、当てた時に出す（ダメージと演出がずれない）。
//   ・当たるまでの時間は RulesetDurations（MatchPolicy.StrikeTicks）。対局の時間なので、一時停止・停止世界の間は止まる
//   ・本将棋型（手番の交代が演出を待つ）・時間停止中（予定になる）・版 13 までの棋譜の再生は、今までどおり発動した時点で当てる
// ここを変えたら、BoardSimulator.Skills.cs も同じように変えること
public partial class GameSystem
{
    // 攻撃の予定を入れる。to は狙うマス、from は起点（攻撃する駒）のマス。待たないときは null（呼び出し側がその場で当てる）
    public MagicStrike LaunchStrike(StrikeKind kind, Vector2Int to, Vector2Int from, int orient, PlayerType owner)
    {
        int ticks = Policy.StrikeTicks(kind);
        if (ticks <= 0 || timeStop != null) return null;
        MagicStrike m = new MagicStrike
        {
            at = Policy.Now + ticks, kind = kind, x = to.x, y = to.y, fromX = from.x, fromY = from.y, orient = orient, owner = (int)owner,
        };
        match.Strikes.Add(m);
        return m;
    }

    // 時刻になった攻撃を、発動した順に当てる。1 つでも当てたら true
    bool LandStrikes()
    {
        bool any = false;
        for (int i = 0; i < match.Strikes.Count;)
        {
            MagicStrike m = match.Strikes[i];
            if (m.at > Policy.Now)
            {
                i++;
                continue;
            }
            match.Strikes.RemoveAt(i);
            m.landed = true; // 飛んでいる演出も、このフレームで終わる（MagicFx.Follow）
            LandStrike(m);
            boardChangedThisStep = true;
            any = true;
        }
        return any;
    }

    void LandStrike(MagicStrike m)
    {
        Vector2Int at = new Vector2Int(m.x, m.y), from = new Vector2Int(m.fromX, m.fromY);
        switch (m.kind)
        {
            case StrikeKind.Snipe:
                LandSnipe(m.Owner, from, at);
                return;
            case StrikeKind.Explosion:
                HitBossCells(MagicKit.SquareArea(m.x, m.y, MatchConfig.ExplosionRadius), BossHit.Explosion);
                return;
            case StrikeKind.PieceStrike:
                PieceType type = (PieceType)m.orient;
                HitBossCells(GiantRules.StrikeCells(type, m.Owner, m.x, m.y).ConvertAll(c => (Vector2Int)c), BossHit.OfPiece(type, false));
                return;
        }
        RunRealtimeAuto(m.Owner, ctx =>
        {
            // 魔法：1 回の発動で 1 回だけボスに当たる（StrikeKind の名前は魔法の Id と同じ）
            BeginBossEffect(BossHit.OfMagic(m.kind.ToString()));
            try
            {
                switch (m.kind)
                {
                    case StrikeKind.Bomb: BombEffect.Land(this, gameBoard, at, ctx.Timeline, ctx.Fx); break;
                    case StrikeKind.Sword: SwordEffect.Land(gameBoard, m.Owner, from, m.orient, ctx.Timeline, ctx.Fx); break;
                    case StrikeKind.Bow: BowEffect.Land(gameBoard, m.Owner, from, at, ctx.Timeline, ctx.Fx); break;
                    case StrikeKind.Cannon: CannonEffect.Land(this, gameBoard, at, m.Owner, ctx.Timeline, ctx.Fx); break;
                }
            }
            finally
            {
                EndBossEffect();
            }
        });
    }

    // 飛んでいる演出の進み具合（0 = 発動 〜 1 = 当たる時）。対局の時間に合わせるので、一時停止・停止世界の間は止まり、早送りなら速くなる
    public float StrikeProgress(MagicStrike m)
    {
        int ticks = Policy.StrikeTicks(m.kind);
        if (m.landed || ticks <= 0) return 1f;
        float part = timeStop != null ? 0f : Mathf.Clamp01(realtimeAccMs / MatchConfig.TickMs);
        return Mathf.Clamp01(1f - (m.at - Policy.Now - part) / ticks);
    }

    // まだ当たっていないか（当たった・階層の移動や局面の読み込みで消えたら false）
    public bool IsStrikePending(MagicStrike m) => match != null && match.Strikes.Contains(m);

    // 局面を読み込んだとき：飛んでいる途中のボム・矢と、溜めている破壊砲の演出を続きから出す
    void ResumeStrikeFx()
    {
        if (magicFx == null) return;
        foreach (MagicStrike m in match.Strikes)
        {
            Vector2Int at = new Vector2Int(m.x, m.y), from = new Vector2Int(m.fromX, m.fromY);
            switch (m.kind)
            {
                case StrikeKind.Bomb: magicFx.BombThrow(null, from, at, MagicKit.SquareArea(m.x, m.y, 1), 0f, m); break;
                case StrikeKind.Bow: magicFx.BowShot(null, from, at, at, 0f, m); break;
                case StrikeKind.Cannon: magicFx.CannonCharge(MagicKit.Band(m.x, m.y, false), m.Owner, 0f); break;
            }
        }
    }
}

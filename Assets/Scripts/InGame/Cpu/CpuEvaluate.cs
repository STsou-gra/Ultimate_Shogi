using System.Collections.Generic;

// CPU の評価関数（Prototype の src/cpu/evaluate.js）：局面が me にとってどれだけ良いかを数値にする（大きいほど良い。単位はおおよそ「歩 1 枚」）。
// 盤面のスナップショット（BoardSnapshot）だけを見る（GameObject・UnityEngine の API に依存しないので、別スレッドでも動く）。
//
// Prototype との違い：
//  ・鳥・翼は Prototype でも評価に入れていないので入れていない（巨人は Prototype と同じく価値 5・残りの HP で減らす・先頭の 1 列に届く・
//    HP 1 のときだけ取られそうな駒として数える）
//  ・王の安全（相手の駒が王に届くか）は、王将が 1 枚のときだけ見る（Unity は王将が 2 枚以上なら王手・詰みがない。R-1）
//  ・超常魔法の「解放済み・未使用」は、超常魔法を編成しているときだけ数える
public static class CpuEvaluate
{
    public const double Win = 100000;

    // 盤上の駒の価値（[成っていない, 成った]）。王将は勝敗で扱うので 0
    static double BoardValue(PieceType type, bool promoted)
    {
        switch (type)
        {
            case PieceType.Pawn: return promoted ? 4 : 1;
            case PieceType.Lance: return promoted ? 4 : 2.5;
            case PieceType.Knight: return promoted ? 4 : 2.5;
            case PieceType.SilverGeneral: return promoted ? 4 : 3.5;
            case PieceType.GoldGeneral: return 4;
            case PieceType.Bishop: return promoted ? 8 : 6;
            case PieceType.Rook: return promoted ? 9 : 7;
            case PieceType.Sniper: return 3;
            case PieceType.Gunpowder: return 1.5;
            case PieceType.Giant: return 5;
            case PieceType.BossAkaoni:
            case PieceType.BossDaishogun:
            case PieceType.BossMaou:
            case PieceType.BossHiryu: return 14;
            case PieceType.King: return 0;
            default: return 2;
        }
    }

    // 持ち駒の価値（盤上より少し高い：どこにでも打てるので）
    static double HandValue(PieceType type)
    {
        switch (type)
        {
            case PieceType.Pawn: return 1.1;
            case PieceType.Lance: return 2.6;
            case PieceType.Knight: return 2.6;
            case PieceType.SilverGeneral: return 3.6;
            case PieceType.GoldGeneral: return 4.2;
            case PieceType.Bishop: return 6.2;
            case PieceType.Rook: return 7.2;
            case PieceType.Sniper: return 3;
            case PieceType.Gunpowder: return 1.5;
            case PieceType.Giant: return 5;
            case PieceType.BossAkaoni:
            case PieceType.BossDaishogun:
            case PieceType.BossMaou:
            case PieceType.BossHiryu: return 14;
            default: return 2;
        }
    }

    // 盤上の駒 p の価値（アンデッドは自分では動かせないので 0.7 倍。巨人は残りの HP で減らす）
    public static double PieceValue(SnapshotPiece p)
    {
        double v = BoardValue(p.type, p.promoted);
        if (p.IsGiant) v *= 0.4 + 0.6 * ((p.hp > 0 ? p.hp : GiantRules.MaxHpOf(p.type)) / (double)GiantRules.MaxHpOf(p.type));
        return p.undead ? v * 0.7 : v;
    }

    const double WEnergy = 0.2;        // エナジー 1 あたり
    const double WShield = 0.3;        // 盾の駒 1 つ（取られそうな駒を守る効果は hanging で別に入る）
    const double WCounter = 0.5;       // カウンターの駒 1 つ（取りを無効にして反撃する。hanging でも盾と同じく取られない駒として扱う）
    const double WInvincible = 2;      // 無敵の駒 1 つ（取られず、攻撃をはね返す。移動範囲も 2 倍だが、それは mobility・hanging に入る）
    const double WPhalanx = 1.5;       // ファランクスの駒 1 つ
    const double WSpecial = 0.6;       // 必殺技が使える駒 1 つ
    const double WTranscendent = 4;    // 超常魔法が解放されていて、まだ使っていない
    const double WHanging = 0.7;       // 次に相手が取れる自分の駒（いちばん高いもの）
    const double WThreat = 0.3;        // 次に自分が取れる相手の駒（いちばん高いもの）
    const double WMobility = 0.03;     // 動ける手の数の差
    const double WKingDanger = 900;    // 相手の手番で、相手が王を取れる
    const double WCheck = 0.5;         // 王手をかけている

    // 局面 s の、me から見た評価値。勝敗がついていれば ±Win（引き分けは 0）。
    // 手番（s.current）によって、取られそうな駒・取れそうな駒の重みを変える（次に動くのがどちらか）
    public static double Evaluate(BoardSnapshot s, PlayerType me)
    {
        PlayerType opp = BoardZones.Opponent(me);
        if (s.gameOver)
        {
            if (s.winner == BoardSnapshot.Draw || s.winner < 0) return 0;
            return s.winner == (int)me ? Win : -Win;
        }
        if (s.IsRaid)
        {
            // 討伐任務：ボスの席には王将がいない。プレイヤー（先手）の王将がいなくなったら負け
            if (s.KingCount(PlayerType.Player1) == 0) return me == PlayerType.Player1 ? -Win : Win;
        }
        else
        {
            bool meKing = s.KingCount(me) > 0, oppKing = s.KingCount(opp) > 0;
            if (!meKing || !oppKing) return meKing == oppKing ? 0 : meKing ? Win : -Win;
        }

        double score = 0;
        // 持ち主ごとに、その持ち主の駒が届くマス（添字は GameHelper.CalcPanelNum）
        bool[][] attacks = { new bool[81], new bool[81] };
        int[] mobility = new int[2];
        SnapshotPiece[] grid = s.Grid;
        for (int i = 0; i < grid.Length; i++)
        {
            SnapshotPiece p = grid[i];
            if (p == null || !BoardSnapshot.IsAnchor(p, i)) continue; // 巨人は中央のマスで 1 回だけ
            double sign = p.Owner == me ? 1 : -1;
            score += sign * PieceValue(p);
            if (p.shield) score += sign * WShield;
            if (p.counter || p.IsCountering) score += sign * WCounter;
            if (p.IsInvincible) score += sign * WInvincible;
            if (p.phalanx) score += sign * WPhalanx;
            if (IsSpecialReady(s, p)) score += sign * WSpecial;
            bool[] map = attacks[p.owner];
            int n = 0;
            for (int x = 0; x < BoardCells.Size; x++)
            {
                for (int y = 0; y < BoardCells.Size; y++)
                {
                    if (!BoardSimulator.CanMoveTo(s, p, x, y) || s.MoveAttacksWall(p, x, y)) continue; // 壁への攻撃（動けない）は、動ける手に数えない
                    n++;
                    if (!p.IsGiant)
                    {
                        map[GameHelper.CalcPanelNum(x, y)] = true;
                        continue;
                    }
                    // 巨人・ボスの駒は、動いたときに攻撃するマスに届く（追撃は王将に当たらないので、ここには入れない）
                    foreach (MatchSquare c in GiantRules.HitCells(p.type, p.x, p.y, new MatchSquare(x, y))) map[GameHelper.CalcPanelNum(c.x, c.y)] = true;
                }
            }
            mobility[p.owner] += n;
        }
        foreach (PlayerType o in new[] { PlayerType.Player1, PlayerType.Player2 })
        {
            double sign = o == me ? 1 : -1;
            SnapshotPlayer sp = s.Player(o);
            for (int h = 0; h < PieceRules.HandOrder.Length; h++)
            {
                if (sp.hand[h] > 0) score += sign * sp.hand[h] * HandValue(PieceRules.HandOrder[h]);
            }
            score += sign * sp.energy * WEnergy;
            if (sp.transcendentUnlocked && !sp.transcendentUsed && HasTranscendent(sp)) score += sign * WTranscendent;
        }
        score += (mobility[(int)me] - mobility[(int)opp]) * WMobility;

        // 次に動く側が取れる駒：動く側には得、動かれる側には損（いちばん高い 1 つだけ数える。盾・カウンターの駒は取られない）
        PlayerType toMove = s.Current, waiting = BoardZones.Opponent(toMove);
        double best = 0;
        foreach (SnapshotPiece p in s.pieces)
        {
            if (p.Owner != waiting || p.shield || p.counter || p.RepelsAttack) continue;
            if (p.IsGiant && p.hp > 1) continue; // 巨人は HP 1 のときだけ取られる
            bool attacked = false;
            foreach (MatchSquare c in p.Footprint())
            {
                int i = GameHelper.CalcPanelNum(c.x, c.y);
                if (i >= 0 && attacks[(int)toMove][i]) attacked = true;
            }
            if (!attacked) continue;
            best = System.Math.Max(best, PieceValue(p));
        }
        score += (toMove == me ? WThreat : -WHanging) * best;

        // 王の安全：相手の手番で相手の駒が王に届くなら、ほぼ負け
        if (toMove == opp && IsKingThreatened(s, me, attacks[(int)opp])) score -= WKingDanger;
        else if (toMove == me && IsKingThreatened(s, opp, attacks[(int)me])) score += WKingDanger / 2; // こちらの手番で相手の王を取れる
        else if (IsKingThreatened(s, opp, attacks[(int)me])) score += WCheck;

        // 討伐任務：ボスに与えたダメージ・ボスへの近さ・ボスの攻撃の予告範囲（味方の CPU がボスを攻め、赤く光るマスから逃げる）
        if (s.HasBoss)
        {
            double raid = RaidScore(s, attacks[(int)PlayerType.Player1]);
            score += me == PlayerType.Player1 ? raid : -raid;
        }
        return score;
    }

    const double WBossDamage = 1.2;     // ボスに与えたダメージ 1 あたり（ボスの HP は 30。駒の攻撃は 1〜3）
    const double WBossReach = 0.4;      // 次に駒で攻撃できるボスのマス 1 つ（3 つまで）
    const double WBossApproach = 0.06;  // 王将以外の駒がボスに 1 マス近いごと
    const double WTelegraph = 0.9;      // ボスの攻撃の予告範囲にいる駒（駒の価値に掛ける）
    const double WTelegraphKing = 40;   // ボスの攻撃の予告範囲にいる王将（当たる回数がボスの上限に達すると負け）

    // 討伐任務の項目（プレイヤー（先手）から見た値）。p1Attacks は先手の駒が届くマス
    static double RaidScore(BoardSnapshot s, bool[] p1Attacks)
    {
        BossState b = s.boss;
        double score = WBossDamage * (b.TotalMaxHp - b.TotalHp);
        if (s.FortressFloor == 2) score += FortressRoadScore(s);
        if (s.raid != null && s.raid.moon) score += MoonScore(s);
        if (!b.IsAlive) return score; // 要塞の第 1〜4 階層は、ボス（大魔王）が眠っている


        // 次に攻撃できるボスのマス
        int reach = 0;
        for (int body = BossState.MainBody; body < b.moon.bodies.Count; body++) // 巨天使は、残っている体ぜんぶ
        {
            SkyBody o = body >= 0 ? b.moon.bodies[body] : null;
            if ((o != null ? o.hp : b.hp) <= 0) continue;
            int bx = o != null ? o.x : b.x, by = o != null ? o.y : b.y;
            for (int x = bx; x < bx + b.h; x++)
            {
                for (int y = by; y < by + b.w; y++)
                {
                    int i = GameHelper.CalcPanelNum(x, y);
                    if (i >= 0 && i < p1Attacks.Length && p1Attacks[i]) reach++;
                }
            }
        }
        score += WBossReach * System.Math.Min(reach, 3);

        BossAiState ai = b.ai;
        bool telegraph = b.hp > 0 && IsBossDanger(ai);
        foreach (SnapshotPiece p in s.pieces)
        {
            if (p.Owner != PlayerType.Player1) continue;
            bool hit = telegraph && InCells(ai.cells, p);
            for (int i = 0; i < b.moon.bodies.Count && !hit; i++)
            {
                SkyBody o = b.moon.bodies[i];
                hit = o.hp > 0 && IsBossDanger(o.ai) && InCells(o.ai.cells, p);
            }
            if (hit && !p.RepelsAttack)
            {
                score -= p.type == PieceType.King ? WTelegraphKing : WTelegraph * System.Math.Max(0.5, PieceValue(p)) * (p.shield ? 0.3 : 1);
            }
            if (p.type == PieceType.King) continue;
            score -= WBossApproach * b.DistanceTo(p.x, p.y); // ボスの四角までの距離（8 方向に何マスか）
        }
        return score;
    }

    // ボスの攻撃の範囲 ai.cells が、いま危ないか（予告中。炎の息は吐いている間も範囲に当たり続けるので、そのあいだも避ける）
    static bool IsBossDanger(BossAiState ai)
    {
        return ai != null && ai.hasCells && ai.cells != null && ai.cells.Count > 0
            && (ai.phase == BossAiState.Telegraph || (ai.phase == BossAiState.Acting && BossAttacks.ById(ai.attack) is { IsBreath: true }));
    }

    const double WMoonProgress = 400;   // 月面要塞：階層の中のボス（動力源など）を倒すと HP の項目が 0 に戻るので、進んだ分をそれより大きく足す（とどめをためらわない）

    // 月面要塞（Match/MoonFortressEngine.cs）：進み具合と、守護プログラムの攻撃の予告にいる駒
    static double MoonScore(BoardSnapshot s)
    {
        double score = WMoonProgress * (s.raid.floor * 3 + s.raid.switches + (s.raid.gateOpen ? 2 : 0));
        foreach (MoonShot shot in s.boss.moon.shots)
        {
            if (shot.cells == null || (s.boss.moon.skyFort > 0 && shot.kind == MoonShotKind.Spawn)) continue; // 天使駒の出現は、駒を傷つけない
            foreach (SnapshotPiece p in s.pieces)
            {
                if (p.Owner != PlayerType.Player1 || p.RepelsAttack || !InCells(shot.cells, p)) continue;
                score -= p.type == PieceType.King ? WTelegraphKing : WTelegraph * System.Math.Max(0.5, PieceValue(p)) * (p.shield ? 0.3 : 1);
            }
        }
        return score;
    }

    const double WFortressRoad = 0.5;   // 要塞の第 2 階層：押していないスイッチの道を 1 マス進むごと（味方の CPU が歩をスイッチへ進める）

    static double FortressRoadScore(BoardSnapshot s)
    {
        double score = 0;
        foreach (SnapshotPiece p in s.pieces)
        {
            if (p.Owner != PlayerType.Player1 || p.type == PieceType.King) continue;
            int i = FortressRules.RoadOf(2, p.x, p.y);
            if (i < 0 || (s.raid.switches & (1 << i)) != 0) continue;
            score += WFortressRoad * (p.x - FortressRules.RoadMinX + 1);
        }
        return score;
    }

    static bool InCells(List<MatchSquare> cells, SnapshotPiece p)
    {
        foreach (MatchSquare c in cells)
        {
            if (c.x == p.x && c.y == p.y) return true;
        }
        return false;
    }

    static bool IsSpecialReady(BoardSnapshot s, SnapshotPiece p)
    {
        int i = (int)p.type;
        bool has = s.specialKinds != null && i < s.specialKinds.Length ? s.specialKinds[i] != SpecialKind.None : s.SpecialMovesOf(p.type) > 0;
        return has && s.IsSpecialReady(p);
    }

    static bool HasTranscendent(SnapshotPlayer sp)
    {
        if (sp.skills == null || sp.skills.Count == 0) return true; // 編成が分からないスナップショット（テストなど）は Prototype と同じ
        foreach (SnapshotSkill k in sp.skills)
        {
            if (k != null && k.transcendent) return true;
        }
        return false;
    }

    // owner の王将（1 枚だけのとき）が、attacks のマスにいるか（Prototype の isKingThreatened）
    static bool IsKingThreatened(BoardSnapshot s, PlayerType owner, bool[] attacks)
    {
        SnapshotPiece king = null;
        foreach (SnapshotPiece p in s.Grid)
        {
            if (p == null || p.Owner != owner || p.type != PieceType.King) continue;
            if (king != null) return false; // 王将が 2 枚以上：1 枚取られても負けではない
            king = p;
        }
        return king != null && !king.IsInvincible && !king.IsCountering && attacks[GameHelper.CalcPanelNum(king.x, king.y)];
    }
}

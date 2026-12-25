// 少しあとで当たる攻撃（合戦将棋型。BoardSimulator.Skills.cs の LaunchStrike・LandStrikes）のテスト：
// ボム・剣・弓矢・破壊砲・狙撃・ブラックホール・駒が火薬に着いた爆発・ボスの駒の追撃は、演出の爆発・着弾と同時に当たる。
// Unity 版だけの決まり（Prototype は発動した時点で当たる）。座標は Unity のまま（x = 段、y = 筋）
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestStrike()
    {
        TestStrikeTiming();
        TestStrikeDodge();
        TestStrikeState();
        TestStrikeBoss();
        TestStrikeBlackHole();
        TestStrikePolicy();
        TestStrikeRandom();
    }

    static int StrikeWait(StrikeKind kind) => MatchPolicy.StrikeTicksOf(K.Durations, kind);

    // 先手の王将が (2, 4)、相手の駒が前に並ぶ合戦将棋型の盤
    static BoardSnapshot StrikeBoard(string magic, bool delays)
    {
        BoardSnapshot s = Kassen(1, new[] { magic }, new string[0]);
        ClearToKings(s);
        s.delaysStrikes = delays;
        s.MovePiece(KingOf(s), 2, 4);
        s.MovePiece(s.pieces.First(p => p.type == PieceType.King && p.Owner == P2), 8, 8);
        Put(s, PieceType.Pawn, P2, 3, 4);
        Put(s, PieceType.GoldGeneral, P2, 4, 3);
        Put(s, PieceType.Rook, P2, 5, 4);
        Put(s, PieceType.Sniper, P1, 0, 0);
        SnapshotCell wall = s.Cell(3, 3);
        wall.state = CellState.Wall; wall.wall = 1; wall.wallHp = 5;
        s.players[0].energy = 40;
        BoardSimulator.Advance(s, 7);
        return s;
    }

    static (StrikeKind kind, string magic, MatchAction action)[] StrikeCases() => new[]
    {
        (StrikeKind.Bomb, "Bomb", Own(MgTo("Bomb", 2, 4, 4, 4), P1)),
        (StrikeKind.Sword, "Sword", Own(Mg("Sword", (2, 4)), P1)),
        (StrikeKind.Bow, "Bow", Own(MgTo("Bow", 2, 4, 3, 4), P1)),
        (StrikeKind.Cannon, "Cannon", Own(Mg("Cannon", (4, 1)), P1)),
        (StrikeKind.Snipe, "Shield", Own(MatchAction.Snipe(new Vector2Int(0, 0), new Vector2Int(5, 4)), P1)),
    };

    // 演出の時刻まで当たらず、その時刻に、すぐ当たる決まりと同じ結果になる
    static void TestStrikeTiming()
    {
        Check(StrikeWait(StrikeKind.Bomb) == 12 && StrikeWait(StrikeKind.Sword) == 7 && StrikeWait(StrikeKind.Bow) == 9 && StrikeWait(StrikeKind.Cannon) == 13
              && StrikeWait(StrikeKind.Snipe) == 17, "着弾: 待つ tick は演出の長さ（0.6・0.33・0.45・0.65・0.85 秒）");
        foreach ((StrikeKind kind, string magic, MatchAction action) in StrikeCases())
        {
            int wait = StrikeWait(kind);
            BoardSnapshot old = StrikeBoard(magic, false), s = StrikeBoard(magic, true);
            int before = s.pieces.Count;
            string cells = string.Join(",", s.cells.Select(c => c.Describe()));
            Check(BoardSimulator.Apply(old, action.Clone()) && old.strikes.Count == 0 && old.pieces.Count < before, $"着弾（{kind}）: すぐ当たる決まり（版 13 までの棋譜）");
            Check(BoardSimulator.Apply(s, action.Clone()) && s.strikes.Count == 1 && s.strikes[0].kind == kind && s.strikes[0].at == 7 + wait, $"着弾（{kind}）: 予定が入る");
            BoardSimulator.Advance(s, wait - 1);
            Check(s.pieces.Count == before && s.strikes.Count == 1 && cells == string.Join(",", s.cells.Select(c => c.Describe())), $"着弾（{kind}）: 当たる 1 tick 前まで、駒もマスも変わらない");
            BoardSimulator.Tick(s);
            BoardSimulator.Advance(old, wait);
            List<string> diff = old.Diff(s);
            Check(s.strikes.Count == 0 && diff.Count == 0, $"着弾（{kind}）: 当たったあとは、すぐ当たる決まりと同じ（{string.Join(" / ", diff)}）");
        }
        // 本将棋型は変わらない（すぐ当たる）
        BoardSnapshot h = BowBoard();
        h.delaysStrikes = true;
        Put(h, PieceType.SilverGeneral, P1, 2, 4);
        Put(h, PieceType.Rook, P2, 7, 4);
        Check(BoardSimulator.Apply(h, MgTo("Bow", 2, 4, 7, 4)) && h.At(7, 4) == null && h.strikes.Count == 0, "着弾: 本将棋型はすぐ当たる");
    }

    // 当たる時点で範囲にいるものに当たる：出た駒は助かり、入った駒に当たる。王将は残る
    static void TestStrikeDodge()
    {
        void Move(BoardSnapshot b, int fx, int fy, int tx, int ty) => b.MovePiece(b.At(fx, fy), tx, ty);

        BoardSnapshot s = StrikeBoard("Bomb", true);
        SnapshotPiece gold = s.At(4, 3), rook = s.At(5, 4), late = Put(s, PieceType.SilverGeneral, P2, 7, 7);
        BoardSimulator.Apply(s, StrikeCases()[0].action);
        BoardSimulator.Advance(s, 3);
        Move(s, 4, 3, 4, 1);
        Move(s, 7, 7, 5, 5);
        SnapshotPiece foeKing = s.At(8, 8);
        Move(s, 8, 8, 4, 5);
        BoardSimulator.Advance(s, 9);
        Check(s.Contains(gold) && !s.Contains(late) && !s.Contains(rook), "着弾（ボム）: 爆発した時に 3×3 にいる駒だけが消える");
        Check(s.Contains(foeKing) && !s.gameOver, "着弾（ボム）: 飛んでいる間に入った王将は残る");

        BoardSnapshot c = StrikeBoard("Cannon", true);
        BoardSimulator.Apply(c, StrikeCases()[3].action);
        Move(c, 8, 8, 6, 1);
        BoardSimulator.Advance(c, 13);
        Check(!c.gameOver && c.KingCount(P2) == 1 && !c.Cell(6, 1).IsBroken && c.Cell(5, 1).IsBroken, "着弾（破壊砲）: 溜めている間に入った王将と、そのマスは残る");

        foreach (int i in new[] { 2, 4 }) // 弓矢・狙撃：狙ったマスから逃げたら外れ
        {
            (StrikeKind kind, string magic, MatchAction action) = StrikeCases()[i];
            BoardSnapshot b = StrikeBoard(magic, true);
            MatchSquare at = kind == StrikeKind.Bow ? new MatchSquare(3, 4) : new MatchSquare(5, 4);
            SnapshotPiece target = b.At(at.x, at.y);
            BoardSimulator.Apply(b, action);
            Move(b, at.x, at.y, 7, 2);
            Move(b, 8, 8, at.x, at.y);
            BoardSimulator.Advance(b, 20);
            Check(b.Contains(target) && b.strikes.Count == 0 && !b.gameOver, $"着弾（{kind}）: 逃げた駒には当たらず、入れ替わった王将も残る");
        }

        // 撃った狙撃手が、当たる前に倒されても弾は届く
        BoardSnapshot d = StrikeBoard("Shield", true);
        BoardSimulator.Apply(d, StrikeCases()[4].action);
        d.Remove(d.At(0, 0));
        BoardSimulator.Advance(d, 17);
        Check(d.At(5, 4) == null && Hand(d, P1, PieceType.Rook) == 1, "着弾（狙撃）: 撃った駒がいなくなっても当たる");

        // カウンター：当たった時点で無効にして反撃する
        BoardSnapshot k = StrikeBoard("Sword", true);
        k.At(4, 3).counter = true;
        Put(k, PieceType.SilverGeneral, P2, 3, 5).counter = true;
        BoardSimulator.Apply(k, StrikeCases()[1].action);
        Check(k.At(3, 5).counter, "着弾（剣）: 振り抜くまでカウンターも残る");
        BoardSimulator.Advance(k, 7);
        Check(k.At(3, 5) == null && k.At(2, 4) != null && k.At(2, 4).Owner == P2 && k.gameOver && k.winner == (int)P2, "着弾（剣）: 当たった時点でカウンターの反撃を受ける");
    }

    // JSON の往復・写し・先読み・停止世界・階層の移動・ハッシュ
    static void TestStrikeState()
    {
        BoardSnapshot s = StrikeBoard("Bomb", true);
        BoardSimulator.Apply(s, StrikeCases()[0].action);
        BoardSnapshot back = BoardSnapshot.FromJson(s.ToJson());
        Check(back.Diff(s, true).Count == 0 && back.delaysStrikes && back.strikes.Count == 1, "着弾: 予定が JSON で往復する");
        BoardSnapshot copy = s.Clone();
        BoardSimulator.LandAllMeteors(copy);
        Check(copy.At(5, 4) == null && copy.strikes.Count == 0 && copy.clockTime == s.clockTime && s.strikes.Count == 1 && s.At(5, 4) != null, "着弾: 先読みは当たったあとで評価し、元の局面は変わらない");
        Check(s.Diff(copy).Count > 0, "着弾: 予定の違いを Diff が見つける");

        BoardSnapshot t = s.Clone();
        t.timeStopped = true; t.timeStopOwner = 0; t.timeStopRemaining = -1;
        BoardSimulator.Advance(t, 40);
        Check(t.At(5, 4) != null && t.strikes.Count == 1, "着弾: 停止世界の間は当たらない");
        t.timeStopped = false;
        BoardSimulator.Advance(t, 12);
        Check(t.At(5, 4) == null, "着弾: 時間が動き出したあとに当たる");

        BoardSnapshot f = s.Clone();
        Host(f).SetFloorCells(Enumerable.Repeat(true, 81).ToArray());
        Check(f.strikes.Count == 0, "着弾: 要塞の階層を進むと消える");

        MatchSnapshot m = new MatchSnapshot();
        string none = MatchHash.BuildText(m);
        m.strikes.Add(new MagicStrike { at = 19, kind = StrikeKind.Bow, x = 5, y = 4, fromX = 2, fromY = 4, orient = 1, owner = 0 });
        Check(MatchHash.BuildText(m) == none.Substring(0, none.Length - 1) + ",[\"strike\",[2,5,4,2,4,1,19,0]]]", "着弾: 予定があるときだけ、ハッシュの最後に入る");
    }

    // 討伐任務：ボスのダメージも、当たった時点で入る
    static void TestStrikeBoss()
    {
        // 王将はボスの手前。ボスは止める
        BoardSnapshot Ready(string magic)
        {
            BoardSnapshot s = Raid(null, 1, null, new[] { magic });
            FreezeAi(s);
            s.delaysStrikes = true;
            s.MovePiece(KingOf(s), s.boss.x - 1, s.boss.y + 1);
            s.players[0].energy = 100;
            return s;
        }
        void Expect(BoardSnapshot s, MatchAction a, StrikeKind kind, int damage, string name)
        {
            int hp = s.boss.hp;
            Check(BoardSimulator.Apply(s, a) && s.boss.hp == hp && s.strikes.Count == 1, $"着弾（{name}）: 発動した時点ではボスに当たらない（{hp} → {s.boss.hp}）");
            BoardSimulator.Advance(s, StrikeWait(kind) - 1);
            Check(s.boss.hp == hp, $"着弾（{name}）: 1 tick 前もまだ当たらない（{s.boss.hp}）");
            BoardSimulator.Tick(s);
            Check(s.boss.hp == hp - damage && s.strikes.Count == 0, $"着弾（{name}）: 当たった時点でボスに {damage}（{hp} → {s.boss.hp}）");
        }

        foreach (string id in new[] { "Bomb", "Sword", "Bow", "Cannon" })
        {
            BoardSnapshot s = Ready(id);
            SnapshotPiece k = KingOf(s);
            StrikeKind kind = (StrikeKind)Enum.Parse(typeof(StrikeKind), id); // 名前は魔法の Id と同じ
            MatchAction a = id == "Sword" ? Mg(id, (k.x, k.y)) : id == "Cannon" ? Mg(id, (k.x, k.y)) : MgTo(id, k.x, k.y, k.x + (id == "Bomb" ? 2 : 1), k.y);
            if (id == "Cannon") s.MovePiece(k, 0, 8);
            Expect(s, Own(a, P1), kind, RaidRules.MagicBossDamage(id), id);
        }
        {
            BoardSnapshot s = Ready("Shield");
            Put(s, PieceType.Sniper, P1, 0, 0);
            Expect(s, Own(MatchAction.Snipe(new Vector2Int(0, 0), new Vector2Int(s.boss.x + 1, s.boss.y + 1)), P1), StrikeKind.Snipe, RaidRules.SnipeBossDamage, "狙撃");
        }
        {
            // 駒が火薬のマスに着いた爆発：駒はすぐ消え、ボスのダメージは駒が着いてから
            BoardSnapshot s = Ready("Shield");
            int x = s.boss.x - 1, y = s.boss.y;
            Put(s, PieceType.Gunpowder, P1, x, y);
            SnapshotPiece pawn = Put(s, PieceType.Pawn, P1, x - 1, y);
            int damage = Ready("Shield").boss.hp - Blast();
            Expect(s, KMv(P1, x - 1, y, x, y), StrikeKind.Explosion, damage, "火薬");
            Check(!s.Contains(pawn), "着弾（火薬）: 入った駒は消える");

            int Blast()
            {
                BoardSnapshot b = Ready("Shield");
                b.delaysStrikes = false;
                Put(b, PieceType.Gunpowder, P1, x, y);
                Put(b, PieceType.Pawn, P1, x - 1, y);
                BoardSimulator.Apply(b, KMv(P1, x - 1, y, x, y));
                return b.boss.hp;
            }
        }
        {
            // ボスの駒の追撃（赤鬼王：まわり 16 マス。移動先は、動く向きの先頭のマスで選ぶ）
            BoardSnapshot s = Ready("Shield");
            s.MovePiece(KingOf(s), 0, 8);
            SnapshotPiece p = PutBossPiece(s, PieceType.BossAkaoni, P1, s.boss.x - 3, s.boss.y + 1);
            Expect(s, KMv(P1, p.x, p.y, p.x + 2, p.y), StrikeKind.PieceStrike, RaidRules.BossDamage(s.boss.Def, BossHit.OfPiece(PieceType.BossAkaoni, false)), "追撃");
        }
        {
            // 当たった時点で HP 0 なら討伐成功
            BoardSnapshot s = Ready("Bomb");
            SnapshotPiece k = KingOf(s);
            s.boss.hp = 1;
            BoardSimulator.Apply(s, Own(MgTo("Bomb", k.x, k.y, k.x + 2, k.y), P1));
            Check(!s.gameOver, "着弾: 投げた時点では終わらない");
            BoardSimulator.Advance(s, 12);
            Check(s.gameOver && s.winner == 0, "着弾: 爆発でボスを倒したら討伐成功");
        }
    }

    // ブラックホールは、穴が開ききってから飲み込み始める（ボスへの合計のダメージは変わらない）
    static void TestStrikeBlackHole()
    {
        int open = MatchPolicy.SecToTicks(K.Durations.BlackHoleOpenSec);
        BoardSnapshot s = HoleRaid();
        s.delaysStrikes = true;
        SetBoss(s, 3, 3);
        SnapshotPiece pawn = Put(s, PieceType.Pawn, P1, 2, 2);
        int hp = s.boss.hp = 1000;
        BoardSnapshot old = s.Clone();
        old.delaysStrikes = false;
        Check(BoardSimulator.Apply(s, Hole(4, 4)) && s.At(2, 2) != null && s.blackHoles.Count == 1 && s.blackHoles[0].since == s.clockTime + open, "着弾（ブラックホール）: 開くまでは飲み込まない");
        BoardSimulator.Advance(s, open - 1);
        Check(s.At(2, 2) != null && s.boss.hp == hp, "着弾（ブラックホール）: 開ききる 1 tick 前もまだ");
        BoardSimulator.Tick(s);
        Check(s.At(2, 2) == null && s.boss.hp == hp, "着弾（ブラックホール）: 開ききったら飲み込む");
        BoardSimulator.Apply(old, Hole(4, 4));
        BoardSimulator.Advance(old, 300);
        BoardSimulator.Advance(s, 300);
        Check(s.blackHoles.Count == 0 && old.boss.hp < hp && s.boss.hp == old.boss.hp, $"着弾（ブラックホール）: ボスへの合計のダメージは変わらない（{hp - old.boss.hp} ／ {hp - s.boss.hp}）");
    }

    // 戦闘型・棋譜の版ごとの決まり
    static void TestStrikePolicy()
    {
        MatchPolicy policy = new MatchPolicy(K, null), honshogi = new MatchPolicy(BattleRulesets.Honshogi, null);
        foreach (StrikeKind kind in (StrikeKind[])Enum.GetValues(typeof(StrikeKind)))
        {
            Check(policy.StrikeTicks(kind) == StrikeWait(kind) && StrikeWait(kind) > 0 && honshogi.StrikeTicks(kind) == 0, $"着弾（{kind}）: 待つのは合戦将棋型だけ");
        }
        policy.StrikesHitImmediately = true;
        Check(!policy.DelaysStrikes && policy.StrikeTicks(StrikeKind.Bomb) == 0 && policy.BlackHoleOpenTicks == 0, "着弾: 版 13 までの棋譜は、発動した時点で当たる");
    }

    // いろいろな行動を続けても壊れない・JSON で途中から続けても同じ結果になる・予定は残らない
    static void TestStrikeRandom()
    {
        System.Random r = new System.Random(11);
        int launched = 0;
        for (int g = 0; g < 24; g++)
        {
            BoardSnapshot s = Raid(null, (uint)(g + 1), null, new[] { "Bomb", "Bow", "Cannon" });
            s.delaysStrikes = true;
            Put(s, PieceType.Sniper, P1, 0, 0);
            Put(s, PieceType.Gunpowder, P1, 3, 2);
            Put(s, PieceType.Pawn, P1, 2, 2);
            bool ok = true;
            for (int i = 0; i < 40 && !s.gameOver && ok; i++)
            {
                s.players[0].energy = 40;
                List<MatchAction> acts = BoardSimulator.LegalActions(s, P1);
                List<MatchAction> shots = acts.FindAll(a => a.type == MatchActionType.Magic || a.type == MatchActionType.Snipe);
                if (shots.Count > 0 && r.Next(2) == 0) acts = shots;
                if (acts.Count > 0)
                {
                    int before = s.strikes.Count;
                    ok = BoardSimulator.Apply(s, Own(acts[r.Next(acts.Count)], P1));
                    if (s.strikes.Count > before) launched++;
                }
                BoardSnapshot back = BoardSnapshot.FromJson(s.ToJson());
                int n = r.Next(1, 25);
                BoardSimulator.Advance(s, n);
                BoardSimulator.Advance(back, n);
                ok &= back.Diff(s, true).Count == 0 && s.strikes.All(m => m.at > s.clockTime);
            }
            if (!s.gameOver) BoardSimulator.Advance(s, 20);
            Check(ok && (s.gameOver || s.strikes.Count == 0), $"着弾（乱数）: {g} 局目");
        }
        Check(launched > 50, $"着弾（乱数）: 攻撃が出ている（{launched}）");
        Log($"strike random: 24 局・{launched} 回");
    }
}

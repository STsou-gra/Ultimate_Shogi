// 超常魔法「無敵」のテスト（BoardSimulator の PassThrough・Reflect・ExpireInvincible、BossEngine.HitPiece、InvincibleRules）。
// Unity 版だけの魔法なので、Prototype のテストはない。座標は Unity のまま（x = 段、y = 筋。先手は +x が前）
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static void TestInvincible()
    {
        TestInvincibleCast();
        TestInvincibleGuard();
        TestInvincibleMoves();
        TestInvinciblePath();
        TestInvincibleObstacles();
        TestInvincibleBlackHole();
        TestInvincibleSkills();
        TestInvincibleCheck();
        TestInvincibleKassen();
        TestInvincibleRaid();
        TestInvinciblePower();
        TestInvincibleState();
        TestInvincibleRandomRules(1500, new System.Random(11));
        TestInvinciblePlayouts(120, new System.Random(12));
    }

    static BoardSnapshot ReadyInvincible(PlayerType current = PlayerType.Player1, params string[] other)
    {
        return ReadyHole(Known(Basic(current), new[] { "Invincible" }, other));
    }

    // 期限は遠い先（途中で切れない）
    static SnapshotPiece Inv(SnapshotPiece p)
    {
        p.invincibleUntil = 1000000;
        return p;
    }

    static HashSet<(int, int)> InvMoves(BoardSnapshot s, SnapshotPiece p)
    {
        HashSet<(int, int)> res = new HashSet<(int, int)>();
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++)
            if (BoardSimulator.CanMoveTo(s, p, x, y)) res.Add((x, y));
        return res;
    }

    static void TestInvincibleCast()
    {
        BoardSnapshot s = ReadyInvincible();
        SnapshotPiece ki = Put(s, PieceType.GoldGeneral, P1, 4, 4);
        Put(s, PieceType.GoldGeneral, P2, 6, 4);
        Put(s, PieceType.Gunpowder, P1, 1, 1);
        Put(s, PieceType.Pawn, P1, 3, 3).undead = true;
        Check(BoardSimulator.CanApply(s, Mg("Invincible", (4, 4))) && BoardSimulator.CanApply(s, Mg("Invincible", (0, 0))), "無敵: 自分の駒・王将を選べる");
        foreach ((int, int) t in new[] { (6, 4), (1, 1), (3, 3), (5, 5) })
            Check(!BoardSimulator.CanApply(s, Mg("Invincible", t)), $"無敵: {t} は選べない（相手の駒・火薬・アンデッド・空きマス）");
        Check(BoardSimulator.Apply(s, Mg("Invincible", (4, 4))) && ki.IsInvincible, "無敵: 発動");
        Check(s.players[0].energy == 0 && s.players[0].transcendentUsed && s.Current == P2, "無敵: コスト 30・1 回だけ・手番を使う");
        s.players[0].energy = 30; s.players[0].transcendentUsed = false;
        BoardSnapshot again = s.Clone(); again.current = (int)P1;
        Check(!BoardSimulator.CanApply(again, Mg("Invincible", (4, 4))), "無敵: すでに無敵の駒は選べない");

        // 5 ターン（発動した第 3 ターンから第 7 ターンの終わりまで）
        int kingAt = 8;
        for (int i = 0; i < 20 && s.turnNumber < 8; i++)
        {
            Check(ki.IsInvincible, $"無敵: 第 {s.turnNumber} ターンはまだ無敵");
            if (s.Current == P1) BoardSimulator.Apply(s, s.At(0, 0) != null ? Mv(0, 0, 0, 1) : Mv(0, 1, 0, 0));
            else { int to = kingAt == 8 ? 7 : 8; BoardSimulator.Apply(s, Mv(8, kingAt, 8, to)); kingAt = to; }
        }
        Check(s.turnNumber == 8 && !ki.IsInvincible, "無敵: 5 ターンで切れる");
    }

    static void TestInvincibleGuard()
    {
        // 取られず、攻撃した駒が代わりに取られる。盾・カウンターは減らない
        BoardSnapshot s = Known(Basic(P2));
        SnapshotPiece ki = Inv(Put(s, PieceType.GoldGeneral, P1, 4, 4));
        ki.shield = true; ki.counter = true;
        SnapshotPiece hi = Put(s, PieceType.Rook, P2, 7, 4);
        Check(BoardSimulator.Apply(s, Mv(7, 4, 4, 4)), "無敵（反射）: apply");
        Check(!s.Contains(hi) && s.At(4, 4) == ki && ki.shield && ki.counter && Hand(s, P1, PieceType.Rook) == 1, "無敵（反射）: 攻撃した飛車が取られる。盾・カウンターは残る");

        // 攻撃した駒の盾は、反射を 1 回防ぐ
        s = Known(Basic(P2));
        ki = Inv(Put(s, PieceType.GoldGeneral, P1, 4, 4));
        hi = Put(s, PieceType.Rook, P2, 7, 4); hi.shield = true;
        BoardSimulator.Apply(s, Mv(7, 4, 4, 4));
        Check(s.At(7, 4) == hi && !hi.shield && s.Contains(ki), "無敵（反射）: 攻撃した駒の盾が割れて残る");

        // 無敵どうしは何も起きない
        s = Known(Basic(P2));
        ki = Inv(Put(s, PieceType.GoldGeneral, P1, 4, 4));
        hi = Inv(Put(s, PieceType.Rook, P2, 7, 4));
        BoardSimulator.Apply(s, Mv(7, 4, 4, 4));
        Check(s.At(7, 4) == hi && s.At(4, 4) == ki, "無敵どうし: 跳ね返るだけ");

        // 王将で攻撃すると、王将が取られて負け
        s = Known(Empty(3, P2));
        Put(s, PieceType.King, P1, 0, 0);
        Put(s, PieceType.King, P2, 5, 4);
        Inv(Put(s, PieceType.GoldGeneral, P1, 4, 4));
        BoardSimulator.Apply(s, Mv(5, 4, 4, 4));
        Check(s.gameOver && s.winner == (int)P1, "無敵（反射）: 王将で攻撃すると負ける");

        // 狙撃も反射する
        s = Known(Basic(P2));
        Inv(Put(s, PieceType.GoldGeneral, P1, 4, 4));
        SnapshotPiece sniper = Put(s, PieceType.Sniper, P2, 7, 2);
        Check(BoardSimulator.Apply(s, MatchAction.Snipe(new Vector2Int(7, 2), new Vector2Int(4, 4))) && !s.Contains(sniper), "無敵（反射）: 狙撃手に返る");

        // 爆発・破壊砲・炎上では消えない。マスが壊れても残る
        s = ReadyHole(Known(Basic(), new[] { "Cannon", "Explosion" }));
        ki = Inv(Put(s, PieceType.GoldGeneral, P2, 4, 4));
        BoardSimulator.Apply(s, Mg("Explosion", (4, 4)));
        Check(s.Contains(ki), "無敵: 爆発で消えない");
        MatchAction cannon = BoardSimulator.LegalActions(s, P1).Find(a => a.skill == "Cannon" && a.targets[0].x == 4 && a.targets[0].y == 4);
        Check(cannon != null && BoardSimulator.Apply(s, cannon) && s.Contains(ki) && s.IsBroken(4, 4), "無敵: 破壊砲で消えず、壊れたマスに残る");
    }

    static void TestInvincibleMoves()
    {
        BoardSnapshot s = Known(Basic());
        SnapshotPiece ki = Put(s, PieceType.GoldGeneral, P1, 4, 4);
        HashSet<(int, int)> normal = InvMoves(s, ki);
        Inv(ki);
        HashSet<(int, int)> twice = InvMoves(s, ki);
        HashSet<(int, int)> want = new HashSet<(int, int)>(normal);
        foreach ((int x, int y) in normal) want.Add((4 + (x - 4) * 2, 4 + (y - 4) * 2));
        Check(normal.Count == 6 && twice.SetEquals(want) && twice.Count == 12, "無敵: 金の移動範囲が 2 倍（6 → 12 マス）");

        s = Known(Basic());
        SnapshotPiece fu = Inv(Put(s, PieceType.Pawn, P1, 3, 4));
        Check(InvMoves(s, fu).SetEquals(new[] { (4, 4), (5, 4) }), "無敵: 歩は前へ 2 マスまで");
        SnapshotPiece kei = Inv(Put(s, PieceType.Knight, P1, 1, 4));
        Check(InvMoves(s, kei).SetEquals(new[] { (3, 3), (3, 5), (5, 2), (5, 6) }), "無敵: 桂は 2 回跳んだ先にも行ける");
        SnapshotPiece fuP2 = Inv(Put(s, PieceType.Pawn, P2, 6, 1));
        Check(InvMoves(s, fuP2).SetEquals(new[] { (5, 1), (4, 1) }), "無敵: 後手の歩は逆向き");

        // 自分の駒・盾の駒・破壊マスは通り抜けられない（盾の駒のマスへは攻撃できる）
        s = Known(Basic());
        SnapshotPiece hi = Inv(Put(s, PieceType.Rook, P1, 4, 4));
        Put(s, PieceType.Pawn, P1, 6, 4);
        Put(s, PieceType.Pawn, P2, 4, 6).shield = true;
        s.Cell(4, 2).state = CellState.Broken;
        HashSet<(int, int)> m = InvMoves(s, hi);
        Check(m.Contains((5, 4)) && !m.Contains((6, 4)) && !m.Contains((7, 4)), "無敵: 自分の駒は通れない");
        Check(m.Contains((4, 6)) && !m.Contains((4, 7)), "無敵: 盾の駒は攻撃できるが、通り抜けられない");
        Check(m.Contains((4, 3)) && !m.Contains((4, 2)) && !m.Contains((4, 1)), "無敵: 破壊マスは通れない");
    }

    static void TestInvinciblePath()
    {
        // 飛車が 2 枚を貫いて、奥の駒も取る
        BoardSnapshot s = Known(Basic());
        SnapshotPiece hi = Inv(Put(s, PieceType.Rook, P1, 2, 4));
        Put(s, PieceType.Pawn, P2, 4, 4);
        Put(s, PieceType.SilverGeneral, P2, 5, 4);
        Put(s, PieceType.GoldGeneral, P2, 7, 4);
        Check(BoardSimulator.Apply(s, Mv(2, 4, 7, 4, true)), "無敵（貫通）: apply");
        Check(s.At(7, 4) == hi && hi.promoted && hi.moveCount == 1 && Hand(s, P1, PieceType.Pawn) == 1 && Hand(s, P1, PieceType.SilverGeneral) == 1 && Hand(s, P1, PieceType.GoldGeneral) == 1,
            "無敵（貫通）: 通ったマスの駒を全部取って、移動先で成る");

        // 桂の 1 回目の着地点の駒も取る。飛び越えた駒には当たらない
        s = Known(Basic());
        SnapshotPiece kei = Inv(Put(s, PieceType.Knight, P1, 1, 4));
        Put(s, PieceType.Pawn, P2, 3, 5);
        SnapshotPiece jumped = Put(s, PieceType.Pawn, P2, 2, 4);
        BoardSimulator.Apply(s, Mv(1, 4, 5, 6));
        Check(s.At(5, 6) == kei && s.At(3, 5) == null && s.Contains(jumped), "無敵（桂）: 着地点の駒だけ取る");

        // 火薬：通ると爆発し、自分は無傷。まわりの駒は消える
        s = Known(Basic());
        SnapshotPiece fu = Inv(Put(s, PieceType.Pawn, P1, 3, 4));
        Put(s, PieceType.Gunpowder, P2, 4, 4);
        SnapshotPiece near = Put(s, PieceType.GoldGeneral, P2, 4, 5);
        BoardSimulator.Apply(s, Mv(3, 4, 5, 4));
        Check(s.At(5, 4) == fu && s.At(4, 4) == null && !s.Contains(near), "無敵（火薬）: 爆発させて通り抜ける");

        // 移動先で盾に防がれたら、元のマスへ跳ね返る（通ったマスの駒は取ったまま）
        s = Known(Basic());
        hi = Inv(Put(s, PieceType.Rook, P1, 2, 4));
        Put(s, PieceType.Pawn, P2, 4, 4);
        SnapshotPiece ki = Put(s, PieceType.GoldGeneral, P2, 6, 4); ki.shield = true;
        BoardSimulator.Apply(s, Mv(2, 4, 6, 4));
        Check(s.At(2, 4) == hi && s.At(4, 4) == null && s.At(6, 4) == ki && !ki.shield, "無敵: 盾に防がれたら跳ね返る");

        // 通ったマスの王将を取れば勝ち
        s = Known(Empty());
        Put(s, PieceType.King, P1, 0, 0);
        Put(s, PieceType.King, P2, 5, 4);
        Inv(Put(s, PieceType.Rook, P1, 2, 4));
        BoardSimulator.Apply(s, Mv(2, 4, 8, 4, true));
        Check(s.gameOver && s.winner == (int)P1, "無敵（貫通）: 通ったマスの王将を取って勝つ");
    }

    static void SetWallAt(BoardSnapshot s, int x, int y, int owner)
    {
        SnapshotCell c = s.Cell(x, y);
        c.state = CellState.Wall; c.wall = owner; c.wallHp = MatchConfig.WallHp;
    }

    static void TestInvincibleObstacles()
    {
        // 壁：一撃で壊して、通り抜ける・入る。炎上・落とし穴は消す
        BoardSnapshot s = Known(Basic());
        SnapshotPiece hi = Inv(Put(s, PieceType.Rook, P1, 1, 4));
        SetWallAt(s, 2, 4, 1);
        s.Cell(3, 4).state = CellState.Burning; s.Cell(3, 4).burnUntil = 99;
        s.Cell(4, 4).trap = 1;
        SetWallAt(s, 5, 4, 0);
        Check(BoardSimulator.Apply(s, Mv(1, 4, 5, 4)) && s.At(5, 4) == hi, "無敵（障害物）: 壁のマスまで進んで入る");
        for (int x = 2; x <= 5; x++) Check(s.Cell(x, 4).state == CellState.Normal && !s.Cell(x, 4).HasTrap, $"無敵（障害物）: ({x}, 4) が通常のマスに戻る");

        s = Known(Basic());
        SnapshotPiece ou = Inv(s.At(0, 0));
        s.Cell(1, 1).trap = 1;
        Check(BoardSimulator.Apply(s, Mv(0, 0, 1, 1)) && s.At(1, 1) == ou && !s.Cell(1, 1).HasTrap && !s.gameOver, "無敵（王将）: 落とし穴に落ちない");

        // 壁が壊れない決まりの対局（版 7 まで）では通れない
        s = Known(Basic());
        s.unbreakableWalls = true;
        hi = Inv(Put(s, PieceType.Rook, P1, 1, 4));
        SetWallAt(s, 3, 4, 1);
        Check(!BoardSimulator.CanMoveTo(s, hi, 3, 4) && !BoardSimulator.CanMoveTo(s, hi, 4, 4), "無敵: 壊れない壁は通れない");
    }

    static void TestInvincibleBlackHole()
    {
        // 範囲に入ると消える
        BoardSnapshot s = Known(Basic());
        s.blackHoles.Add(BlackHoleField.Open(1, 5, 4, P2, false));
        SnapshotPiece hi = Inv(Put(s, PieceType.Rook, P1, 1, 4));
        Check(BoardSimulator.Apply(s, Mv(1, 4, 4, 4)) && s.At(4, 4) == hi && s.blackHoles.Count == 0, "無敵: 入ったブラックホールを消す");
        // 通り抜けても消える
        s = Known(Basic());
        s.blackHoles.Add(BlackHoleField.Open(1, 4, 4, P2, false));
        hi = Inv(Put(s, PieceType.Rook, P1, 0, 4));
        BoardSimulator.Apply(s, Mv(0, 4, 8, 4));
        Check(s.At(8, 4) == hi && s.blackHoles.Count == 0, "無敵: 通ったブラックホールを消す");
        // 範囲の外なら残る
        s = Known(Basic());
        s.blackHoles.Add(BlackHoleField.Open(1, 4, 4, P2, false));
        Inv(Put(s, PieceType.Rook, P1, 1, 0));
        BoardSimulator.Apply(s, Mv(1, 0, 1, 5));
        Check(s.blackHoles.Count == 1, "無敵: 触れていないブラックホールは残る");
        // 無敵の駒の上に開くと、何も飲み込まずに消える
        s = ReadyHole(Known(Basic(), new[] { "BlackHole" }));
        SnapshotPiece ki = Inv(Put(s, PieceType.GoldGeneral, P2, 4, 4));
        SnapshotPiece fu = Put(s, PieceType.Pawn, P2, 5, 5);
        BoardSimulator.Apply(s, Mg("BlackHole", (4, 4)));
        Check(s.Contains(ki) && s.Contains(fu) && s.blackHoles.Count == 0 && s.players[0].transcendentUsed, "無敵: 上に開いたブラックホールは何も飲み込まずに消える");
        // 範囲にいる王将が無敵になっても消える
        s = ReadyInvincible();
        s.blackHoles.Add(BlackHoleField.Open(1, 1, 1, P2, false));
        BoardSimulator.Apply(s, Mg("Invincible", (0, 0)));
        Check(s.blackHoles.Count == 0, "無敵: 範囲で発動するとブラックホールが消える");
    }

    static void TestInvincibleSkills()
    {
        // 香「貫通槍」が無敵の駒に当たると、香が取られる
        BoardSnapshot s = Known(Basic());
        SnapshotPiece kyo = Put(s, PieceType.Lance, P1, 2, 4); kyo.moveCount = 2;
        SnapshotPiece ki = Inv(Put(s, PieceType.GoldGeneral, P2, 5, 4));
        BoardSimulator.Apply(s, Spc(2, 4));
        Check(s.Contains(ki) && !s.Contains(kyo) && Hand(s, P2, PieceType.Lance) == 1, "無敵: 貫通槍を反射する");
        // 金「金剛衝」では押されない
        s = Known(Basic());
        SnapshotPiece kin = Put(s, PieceType.GoldGeneral, P1, 4, 4); kin.moveCount = 2;
        SnapshotPiece gi = Inv(Put(s, PieceType.SilverGeneral, P2, 5, 4));
        BoardSimulator.Apply(s, Spc(4, 4));
        Check(s.At(5, 4) == gi && s.Contains(kin), "無敵: 金剛衝で押されない");
        // 剣も反射する
        s = ReadyHole(Known(Basic(), new[] { "Sword" }));
        kin = Put(s, PieceType.GoldGeneral, P1, 4, 4);
        Inv(Put(s, PieceType.SilverGeneral, P2, 5, 4));
        BoardSimulator.Apply(s, Mg("Sword", (4, 4)));
        Check(!s.Contains(kin), "無敵: 剣を振るった駒に返る");
        // 無敵の駒の突進は、壁を壊して進む
        s = Known(Basic());
        kyo = Inv(Put(s, PieceType.Lance, P1, 2, 4)); kyo.moveCount = 2;
        SetWallAt(s, 4, 4, 1);
        BoardSimulator.Apply(s, Spc(2, 4));
        Check(s.At(4, 4) == kyo && !s.IsWall(4, 4), "無敵: 突進で壁を壊して入る");
        // 炎上・落とし穴では止まらず、消しながら突き抜ける（本編の SpecialKit.ChargePath と同じ）
        s = Known(Basic());
        SnapshotPiece fu = Inv(Put(s, PieceType.Pawn, P1, 2, 4)); fu.moveCount = 2;
        s.Cell(3, 4).trap = (int)P2;
        SnapshotPiece foe = Put(s, PieceType.SilverGeneral, P2, 5, 4);
        BoardSimulator.Apply(s, Spc(2, 4));
        Check(s.At(5, 4) == fu && !s.Contains(foe) && !s.IsHazard(3, 4), "無敵: 突撃は落とし穴を消して突き抜ける");
        // 破壊マスに残っている無敵の駒にも、剣・光線は届く（はね返る）
        s = ReadyHole(Known(Basic(), new[] { "Sword" }));
        kin = Put(s, PieceType.GoldGeneral, P1, 4, 4);
        Inv(Put(s, PieceType.SilverGeneral, P2, 5, 4));
        s.Cell(5, 4).state = CellState.Broken;
        Check(BoardSimulator.Apply(s, Mg("Sword", (4, 4))) && !s.Contains(kin), "無敵: 破壊マスの上の無敵の駒にも剣が届いて返る");
        s = Known(Basic());
        SnapshotPiece kaku = Put(s, PieceType.Bishop, P1, 3, 2); kaku.moveCount = 9;
        Inv(Put(s, PieceType.SilverGeneral, P2, 5, 4));
        s.Cell(5, 4).state = CellState.Broken;
        Check(BoardSimulator.Apply(s, Spc(3, 2)) && !s.Contains(kaku), "無敵: 破壊マスの上の無敵の駒にも光線が届いて返る");
    }

    static void TestInvincibleCheck()
    {
        BoardSnapshot s = Empty();
        SnapshotPiece king = Put(s, PieceType.King, P1, 0, 4);
        Put(s, PieceType.King, P2, 8, 0);
        SnapshotPiece hi = Put(s, PieceType.Rook, P2, 6, 4);
        Check(SnapshotRules.IsInCheck(s, P1), "無敵（王手）: 前提は王手");
        Inv(king);
        Check(!SnapshotRules.IsInCheck(s, P1), "無敵（王手）: 無敵の王将は王手にならない");
        king.invincibleUntil = 0;
        SnapshotPiece fu = Put(s, PieceType.Pawn, P1, 3, 4);
        Check(!SnapshotRules.IsInCheck(s, P1), "無敵（王手）: 間に駒があれば王手ではない");
        Inv(hi);
        Check(SnapshotRules.IsInCheck(s, P1), "無敵（王手）: 無敵の飛車は間の駒を貫いて王手になる");
        fu.shield = true;
        Check(!SnapshotRules.IsInCheck(s, P1), "無敵（王手）: 盾の駒は貫けない");
    }

    static void TestInvincibleKassen()
    {
        BoardSnapshot s = Kassen(1, new[] { "Shield" }, new string[0]);
        s.players[0].skills = new List<SnapshotSkill> { Skills["Invincible"] };
        ReadyHole(s);
        SnapshotPiece king = KingOf(s);
        Check(BoardSimulator.Apply(s, Own(Mg("Invincible", (king.x, king.y)), P1)) && king.IsInvincible, "無敵（合戦）: 発動");
        BoardSimulator.Advance(s, 199);
        Check(king.IsInvincible, "無敵（合戦）: 9.95 秒はまだ無敵");
        BoardSimulator.Advance(s, 1);
        Check(!king.IsInvincible, "無敵（合戦）: 10 秒で切れる");
    }

    static void TestInvincibleRaid()
    {
        // ボスの攻撃は効かず、被弾の数も増えない。盾も割れない
        BoardSnapshot s = HoleRaid();
        s.players[0].skills = new List<SnapshotSkill> { Skills["Invincible"] };
        SnapshotPiece king = KingOf(s);
        SnapshotPiece fu = s.pieces.Find(p => p.Owner == P1 && p.type != PieceType.King);
        if (fu != null) Check(!BoardSimulator.CanApply(s, Own(Mg("Invincible", (fu.x, fu.y)), P1)), "無敵（討伐）: 王将だけにかけられる");
        Check(BoardSimulator.Apply(s, Own(Mg("Invincible", (king.x, king.y)), P1)) && king.IsInvincible, "無敵（討伐）: 王将にかける");
        king.shield = true;
        string r = BossEngine<SnapshotPiece>.HitPiece(Host(s), king, "charge");
        Check(r == BossEvent.Invincible && s.raid.kingHits == 0 && king.shield, "無敵（討伐）: ボスの攻撃が効かない");

        // 手下が襲ってくると、手下に返る
        SnapshotPiece oni = BossEngine<SnapshotPiece>.Spawn(Host(s), PieceType.Kooni, 1, 1);
        Check(oni != null, "無敵（討伐）: 手下を置ける");
        BossEngine<SnapshotPiece>.HitPiece(Host(s), king, "charge", oni);
        Check(!s.Contains(oni) && s.raid.kingHits == 0, "無敵（討伐）: 手下の攻撃は手下に返る");

        // 2 マス先のボスへ体当たりできる（跳ね返る）
        s = HoleRaid();
        king = Inv(KingOf(s));
        foreach (SnapshotPiece p in s.pieces.ToList()) if (p != king) s.Remove(p);
        s.MovePiece(king, 2, 4);
        SetBoss(s, 4, 3);
        int hp = s.boss.hp;
        Check(BoardSimulator.Apply(s, KMv(P1, 2, 4, 4, 4)) && s.boss.hp < hp && s.At(2, 4) == king, "無敵（討伐）: 2 マス先のボスを攻撃して跳ね返る");

        // 防壁を一撃で崩して入る
        s = HoleRaid(BossDefs.Daishogun);
        king = Inv(KingOf(s));
        SnapshotPiece wall = s.pieces.Find(p => p.IsWallPiece && s.At(p.x - 1, p.y) == null);
        Check(wall != null, "無敵（討伐）: 防壁がある");
        if (wall != null)
        {
            int wx = wall.x, wy = wall.y;
            s.MovePiece(king, wx - 1, wy);
            Check(BoardSimulator.Apply(s, KMv(P1, wx - 1, wy, wx, wy)) && !s.Contains(wall) && s.At(wx, wy) == king, "無敵（討伐）: 防壁を一撃で崩して入る");
        }
    }

    // 攻撃のダメージ 2 倍・王将の攻撃の間隔が半分（版 23 までの棋譜は、強くならない）
    static void TestInvinciblePower()
    {
        (int damage, int cooldown) HitBoss(bool invincible, bool phalanx, bool old)
        {
            BoardSnapshot b = RaidWith((PieceType.King, 4, 3));
            FreezeAi(b);
            b.oldInvincible = old;
            SnapshotPiece k = KingOf(b, P1);
            if (invincible) Inv(k);
            k.shield = k.phalanx = phalanx;
            int before = b.boss.hp, now = b.clockTick;
            Check(BoardSimulator.Apply(b, PMove(b, 4, 3, 4, 2)) && PAt(b, 4, 3) == k, "無敵（威力）: ボスを攻撃して跳ね返る");
            return (before - b.boss.hp, k.cooldownUntil - now);
        }
        (int damage, int cooldown) normal = HitBoss(false, false, false), inv = HitBoss(true, false, false), both = HitBoss(true, true, false), past = HitBoss(true, false, true);
        Check(normal == (1, 10), $"無敵（威力）: 前提は 1 ダメージ・10 tick（{normal}）");
        Check(inv == (2, 5), $"無敵（威力）: ボスに 2 倍・間隔は半分（{inv}）");
        Check(both == (4, 5), $"無敵（威力）: ファランクスとは、ダメージだけ重なる（{both}）");
        Check(past == normal, $"無敵（威力）: 版 23 までの棋譜は強くならない（{past}）");

        // HP のある巨人にも 2 倍（どちらの戦闘型でも）。盾は、1 回の攻撃を防いで割れるだけ
        foreach (bool realtime in new[] { true, false })
        {
            string label = realtime ? "合戦将棋型" : "本将棋型";
            foreach (bool old in new[] { false, true })
            {
                BoardSnapshot s = BattleBoard(realtime);
                s.oldInvincible = old;
                SnapshotPiece king = Inv(KingOf(s, P1));
                SnapshotPiece g = Put(s, PieceType.Giant, P2, 3, 4);
                g.hp = GiantRules.MaxHpOf(g.type);
                int hp = g.hp, want = old ? 1 : 2;
                Check(BoardSimulator.Apply(s, KMv(P1, 1, 4, 2, 4)) && hp - g.hp == want && king.x == 1, $"無敵（威力・{label}）: 巨人に {want} ダメージ（HP {hp} → {g.hp}）");
            }
            BoardSnapshot d = BattleBoard(realtime);
            Inv(KingOf(d, P1));
            SnapshotPiece gold = Put(d, PieceType.GoldGeneral, P2, 2, 4); gold.shield = true;
            BoardSimulator.Apply(d, KMv(P1, 1, 4, 2, 4));
            Check(d.Contains(gold) && !gold.shield, $"無敵（威力・{label}）: 盾は割れるだけ");
        }

        // 攻撃でない移動の間隔は変わらない。決まりは JSON に残る
        BoardSnapshot w = BattleBoard(true);
        SnapshotPiece walker = Inv(KingOf(w, P1));
        BoardSimulator.Apply(w, KMv(P1, 1, 4, 2, 4));
        Check(walker.cooldownUntil - w.clockTick == 6, $"無敵（威力）: ふつうの移動の間隔はそのまま（{walker.cooldownUntil - w.clockTick}）");
        w.oldInvincible = true;
        Check(BoardSnapshot.FromJson(w.ToJson()).oldInvincible, "無敵（威力）: 局面の JSON に決まりが残る");
    }

    static void TestInvincibleState()
    {
        BoardSnapshot s = Known(Basic());
        SnapshotPiece ki = Put(s, PieceType.GoldGeneral, P1, 4, 4);
        BoardSnapshot plain = s.Clone();
        ki.invincibleUntil = 7;
        BoardSnapshot back = BoardSnapshot.FromJson(s.ToJson());
        Check(back.Diff(s, true).Count == 0 && back.At(4, 4).invincibleUntil == 7, "無敵: JSON で往復する");
        Check(s.Diff(plain).Count > 0, "無敵: 無敵かどうかの違いが比べられる");
    }

    // ランダムな局面で、今のルール（GameRules.cs）とスナップショットの判定が同じか（合法手・王手・打ち歩詰め・王手を防げる手か）
    static void TestInvincibleRandomRules(int n, System.Random r)
    {
        int through = 0;
        for (int i = 0; i < n; i++)
        {
            BoardSnapshot s = RandomPos(r).Snap;
            foreach (SnapshotPiece p in s.pieces)
            {
                if (p.IsGiant || p.undead || PieceRules.IsExplosive(p.type)) continue;
                if (r.NextDouble() < 0.35) p.invincibleUntil = 1 + r.Next(30);
                if (r.NextDouble() < 0.1) p.counter = true;
            }
            Pos pos = Build(s);
            CompareRules(pos, $"無敵の局面 {i}");
            foreach (SnapshotPiece p in s.pieces.ToList())
            {
                for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++)
                {
                    if (!BoardSimulator.CanMoveTo(s, p, x, y)) continue;
                    if (p.IsInvincible && !PieceMoves.CanMoveByPattern(p.type, p.Owner, p.promoted, x - p.x, y - p.y)) through++;
                    bool a = CheckRules.IsMoveSafe(pos.Board, pos.Map[p], x, y), b = SnapshotRules.IsMoveSafe(s, p, x, y);
                    if (a != b) Check(false, $"無敵の局面 {i} moveSafe {p.Describe()} ({p.x},{p.y})->({x},{y}) rules={a} snap={b}");
                }
                if (!PieceRules.IsSniper(p.type)) continue;
                foreach (MatchSquare t in BoardSimulator.SnipeTargets(s, p))
                {
                    bool a = CheckRules.IsSnipeSafe(pos.Board, pos.Map[p], t.x, t.y), b = SnapshotRules.IsSnipeSafe(s, p, t.x, t.y);
                    if (a != b) Check(false, $"無敵の局面 {i} snipeSafe {p.Describe()} -> {t} rules={a} snap={b}");
                }
            }
            if (i % 50 == 49) TestBoards.ReleaseAll();
        }
        Check(through > 1000, $"無敵の局面: 2 倍の動きが十分に出ている（{through}）");
        Log($"invincible random: {n} 局面・2 倍の動き {through}");
    }

    // ランダムに指し続ける：無敵の駒は、期限が切れるまで盤から消えない・盤のデータが壊れない
    static void TestInvinciblePlayouts(int n, System.Random r)
    {
        int moves = 0;
        for (int g = 0; g < n; g++)
        {
            Pos pos = RandomPos(r);
            BoardSnapshot s = ReadyHole(Known(pos.Snap, new[] { "Invincible", "Sword", "Bomb" }, new[] { "Cannon", "Sword", "Counter" }, (uint)(g + 1)));
            if (s.KingCount(P1) == 0 || s.KingCount(P2) == 0) continue;
            s.players[1].energy = 50;
            foreach (SnapshotPiece p in s.pieces)
                if (!p.IsGiant && !p.undead && !PieceRules.IsExplosive(p.type) && r.NextDouble() < 0.3) p.invincibleUntil = s.turnNumber + r.Next(6);
            for (int k = 0; k < 40 && !s.gameOver; k++)
            {
                List<MatchAction> acts = BoardSimulator.LegalActions(s, s.Current);
                if (acts.Count == 0) break;
                MatchAction a = acts[r.Next(acts.Count)];
                List<SnapshotPiece> inv = s.pieces.FindAll(p => p.IsInvincible);
                if (!BoardSimulator.Apply(s, a, out string reason)) { Check(false, $"無敵（乱数の対局）: {a} を当てはめられない（{reason}）"); break; }
                moves++;
                bool ok = inv.All(p => s.Contains(p)) && s.pieces.All(p => s.At(p.x, p.y) == p)
                    && !s.blackHoles.Exists(h => s.pieces.Exists(p => p.IsInvincible && h.Covers(p.x, p.y)));
                if (!ok) { Check(false, $"無敵（乱数の対局）: {g} 局 {k} 手目 {a} で盤が壊れた"); break; }
            }
        }
        Check(moves > 500, $"無敵（乱数の対局）: 十分に指している（{moves} 手）");
        Log($"invincible playouts: {moves} 手");
    }
}

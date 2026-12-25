// 錬成駒「ボスの駒」（赤鬼王・大将軍・大魔王・飛竜。GiantRules・PieceRules.IsBossPiece）のテスト。Unity 版だけの駒なので、Prototype に元のテストはない。
// 巨人と同じ処理（3×3・HP・跳ね返り・マスの効果）は GiantTests.cs で確かめているので、ここでは違うところ
// （HP 5・動ける向き・突進・追撃・王手の扱い・討伐任務のダメージ）と、本編のルール（CheckRules）との照合を確かめる
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

static partial class SnapshotSuite
{
    static readonly PieceType[] BossPieces = { PieceType.BossAkaoni, PieceType.BossDaishogun, PieceType.BossMaou, PieceType.BossHiryu };

    static SnapshotPiece PutBossPiece(BoardSnapshot s, PieceType type, PlayerType o, int x, int y)
    {
        SnapshotPiece g = new SnapshotPiece { type = type, owner = (int)o, x = x, y = y };
        s.Place(g);
        return g;
    }

    static void TestBossPiece()
    {
        // 錬成 → 打つ：コスト・HP 5・9 マス。成らない・取ると持ち駒になる
        foreach (PieceType t in BossPieces)
        {
            string n = PieceNames.Full(t);
            int cost = RaidRules.OriginalForgeCost(t);
            BoardSnapshot s = GiantBoard();
            s.recipes.Add(new SnapshotRecipe { piece = t, cost = cost });
            Check(cost >= 20 && cost > 2 * RaidRules.RegularForgeCost(PieceType.Rook) - 1, $"{n}: コストは飛車の 2 倍以上（{cost}）");
            Check(BoardSimulator.Apply(s, MatchAction.Forge(t)) && Hand(s, P1, t) == 1 && s.players[0].energy == 50 - cost, $"{n}: 錬成できる");
            s.current = (int)P1;
            Check(BoardSimulator.CanDropTo(s, P1, t, 2, 2) && !BoardSimulator.CanDropTo(s, P1, t, 1, 4) && !BoardSimulator.CanDropTo(s, P1, t, 0, 2), $"{n}（打つ）: 3×3 が空いているところだけ");
            Check(!BoardSimulator.CanDropTo(s, P1, t, 7, 1), $"{n}（打つ）: 序盤は敵陣に打てない");
            s.turnNumber = 20;
            Check(BoardSimulator.CanDropTo(s, P1, t, 7, 1), $"{n}（打つ）: 横や後ろへ動けるので、奥にも打てる");
            Check(BoardSimulator.Apply(s, MatchAction.Drop(t, new Vector2Int(2, 2))), $"{n}（打つ）: apply");
            SnapshotPiece g = s.At(2, 2);
            Check(g.type == t && g.hp == 5 && CellsOf(s, g).Count == 9, $"{n}（打つ）: HP 5 で 9 マスを占める");
            Check(PieceRules.IsGiant(t) && !PieceRules.CanPromote(t) && RaidRules.TeamCost(t) < 0, $"{n}: 成らない・初期配置には置けない");
            Invariants(s, $"{n}（打つ）");

            // 5 回目の攻撃で倒れて、相手の持ち駒になる
            SnapshotPiece hi = Put(s, PieceType.Rook, P2, 7, 2);
            for (int hp = 4; hp >= 1; hp--)
            {
                s.current = (int)P2;
                BoardSimulator.Apply(s, Mv(7, 2, 3, 2));
                Check(g.hp == hp && s.At(7, 2) == hi, $"{n}（HP {hp}）: 残って、攻撃した駒は跳ね返る");
            }
            s.current = (int)P2;
            BoardSimulator.Apply(s, Mv(7, 2, 3, 2));
            Check(!s.pieces.Contains(g) && s.At(3, 2) == hi && Hand(s, P2, t) == 1, $"{n}（HP 0）: 倒れて相手の持ち駒になる");

            // 時間停止中は動けない・盾にできない
            BoardSnapshot k = GiantBoard();
            g = PutBossPiece(k, t, P1, 3, 4);
            Check(MovesOf(k, g).Count > 0 && !BoardSimulator.CanApply(k, Mg("Shield", (3, 4))), $"{n}: 盾にできない");
            k.timeStopped = true;
            Check(MovesOf(k, g).Count == 0, $"{n}: 時間停止中は動けない");
        }

        // 動ける向きとマス数（何もない盤）。1 マス動くと、移動先のマスは中央の 2 つ先
        foreach ((PieceType t, string moves) c in new[]
        {
            (PieceType.BossAkaoni, "1,1 1,4 2,1 2,3 4,3 4,4 6,1 6,3 7,1 7,4"),     // 8 方向へ 1〜2 マス
            (PieceType.BossDaishogun, "0,1 1,1 2,1 4,3 4,4 4,5 6,1 7,1 8,1"),      // 前後左右へ 1〜3 マス
            (PieceType.BossMaou, "0,1 1,1 1,4 2,1 2,3 4,3 4,4 4,5 6,1 6,3 7,1 7,4 8,1 8,5 0,5"), // 8 方向へ 1〜3 マス
        })
        {
            BoardSnapshot s = Empty(3, P1);
            Put(s, PieceType.King, P1, 0, 8);
            Put(s, PieceType.King, P2, 8, 8);
            SnapshotPiece g = PutBossPiece(s, c.t, P1, 4, 1);
            List<string> got = MovesOf(s, g);
            Check(new HashSet<string>(c.moves.Split(' ')).SetEquals(got), $"{PieceNames.Full(c.t)}（移動）: {string.Join(" ", got)}");
        }

        // 斜めに動くと、新しく入る 5 マスの相手を全部取る（赤鬼王）。そのあと回転薙ぎ払いで、まわり 16 マスの相手も取る。王将・自分の駒には当たらない
        {
            BoardSnapshot s = Empty(3, P1);
            Put(s, PieceType.King, P1, 0, 8);
            SnapshotPiece king = Put(s, PieceType.King, P2, 6, 5);
            SnapshotPiece g = PutBossPiece(s, PieceType.BossAkaoni, P1, 2, 2);
            Put(s, PieceType.Pawn, P2, 4, 3);           // 斜め右前の L 字（(4,2)(4,3)(4,4)(2,4)(3,4)）
            Put(s, PieceType.SilverGeneral, P2, 2, 4);
            Put(s, PieceType.GoldGeneral, P2, 5, 1);    // 動いたあとの (3,3) のまわり 16 マス
            SnapshotPiece shield = Put(s, PieceType.Rook, P2, 5, 5); shield.shield = true;
            SnapshotPiece bomb = Put(s, PieceType.Gunpowder, P2, 1, 5);
            SnapshotPiece own = Put(s, PieceType.Pawn, P1, 5, 2);
            SnapshotPiece far = Put(s, PieceType.Lance, P2, 6, 3);
            Check(BoardSimulator.Apply(s, Mv(2, 2, 4, 4)), "赤鬼王（斜め）: apply");
            Check(g.x == 3 && g.y == 3, $"赤鬼王（斜め）: 中央は (3, 3)（{g.x}, {g.y}）");
            Check(Hand(s, P1, PieceType.Pawn) == 1 && Hand(s, P1, PieceType.SilverGeneral) == 1, "赤鬼王（斜め）: 新しく入るマスの相手を全部取る");
            Check(Hand(s, P1, PieceType.GoldGeneral) == 1, "赤鬼王（薙ぎ払い）: まわりの相手を取る");
            Check(s.pieces.Contains(shield) && !shield.shield, "赤鬼王（薙ぎ払い）: 盾は 1 回防いで割れる");
            Check(s.pieces.Contains(bomb) && s.pieces.Contains(own) && s.pieces.Contains(far) && s.pieces.Contains(king), "赤鬼王（薙ぎ払い）: 火薬・自分の駒・届かない駒には当たらない");
            Check(!s.gameOver, "赤鬼王（薙ぎ払い）: 終わらない");
            Invariants(s, "赤鬼王（薙ぎ払い）");
        }

        // 追撃は王将に当たらない・王手にもならない
        {
            BoardSnapshot s = Empty(3, P1);
            Put(s, PieceType.King, P1, 0, 8);
            SnapshotPiece king = Put(s, PieceType.King, P2, 6, 4);
            SnapshotPiece g = PutBossPiece(s, PieceType.BossDaishogun, P1, 2, 2);
            Check(BoardSimulator.Apply(s, Mv(2, 2, 4, 2)) && g.x == 3, "大将軍: 前へ 1 マス");
            Check(s.pieces.Contains(king) && !s.gameOver, "大将軍（大剣斬り）: 範囲（前方 5×2）の王将には当たらない");
            Check(!SnapshotRules.IsInCheck(s, P2), "大将軍（大剣斬り）: 追撃だけが届く王将は王手ではない");
        }

        // 大剣斬りの範囲（前方 横 5 × 奥行き 2）。後手は逆向き。跳ね返ったときは追撃しない
        foreach (PlayerType o in new[] { P1, P2 })
        {
            Func<int, int> fx = x => o == P1 ? x : 8 - x;
            PlayerType e = BoardZones.Opponent(o);
            BoardSnapshot s = Empty(3, o);
            Put(s, PieceType.King, P1, 0, 8);
            Put(s, PieceType.King, P2, 8, 8);
            SnapshotPiece g = PutBossPiece(s, PieceType.BossDaishogun, o, fx(2), 3);
            Put(s, PieceType.Pawn, e, fx(5), 1);
            Put(s, PieceType.Lance, e, fx(6), 5);
            SnapshotPiece side = Put(s, PieceType.Knight, e, fx(5), 6);
            SnapshotPiece far = Put(s, PieceType.SilverGeneral, e, fx(7), 3);
            Check(BoardSimulator.Apply(s, Mv(fx(2), 3, fx(4), 3)), "大剣斬り: apply");
            Check(Hand(s, o, PieceType.Pawn) == 1 && Hand(s, o, PieceType.Lance) == 1 && s.pieces.Contains(side) && s.pieces.Contains(far), $"大剣斬り: 前方 5×2 だけ（{o}）");

            s.current = (int)o;
            SnapshotPiece wall = Put(s, PieceType.GoldGeneral, e, fx(5), 3); wall.shield = true;
            BoardSimulator.Apply(s, Mv(fx(3), 3, fx(5), 3));
            Check(g.x == fx(3) && !wall.shield && s.pieces.Contains(far), "大剣斬り: 盾に防がれて跳ね返ったら、追撃しない");
        }

        // 突進（飛竜）：通ったマスの相手を全部取り、自分の駒と火薬は飛び越える。自分の駒の上には止まれない
        {
            BoardSnapshot s = Empty(3, P1);
            Put(s, PieceType.King, P1, 0, 8);
            Put(s, PieceType.King, P2, 8, 8);
            SnapshotPiece g = PutBossPiece(s, PieceType.BossHiryu, P1, 1, 2);
            Put(s, PieceType.Pawn, P2, 3, 1);
            Put(s, PieceType.GoldGeneral, P2, 5, 3);
            SnapshotPiece own = Put(s, PieceType.Pawn, P1, 4, 2);
            SnapshotPiece bomb = Put(s, PieceType.Gunpowder, P2, 4, 1);
            List<string> m = MovesOf(s, g);
            Check(m.Contains("3,2") && !m.Contains("4,2") && !m.Contains("5,2") && !m.Contains("6,2") && m.Contains("7,2") && m.Contains("8,2"), $"突進: 自分の駒の上には止まれない（{string.Join(" ", m)}）");
            Check(BoardSimulator.Apply(s, Mv(1, 2, 8, 2)), "突進: apply");
            Check(g.x == 7 && g.y == 2 && g.hp == 5, "突進: 奥まで進む");
            Check(Hand(s, P1, PieceType.Pawn) == 1 && Hand(s, P1, PieceType.GoldGeneral) == 1, "突進: 通ったマスの相手を全部取る");
            Check(s.At(4, 2) == own && s.At(4, 1) == bomb, "突進: 自分の駒と火薬は残る");
            Invariants(s, "突進");
        }

        // 突進：途中の落とし穴・炎上は飛び越え、止まったマスのものだけ受ける。破壊マス・壁は越えられない
        {
            BoardSnapshot s = Empty(3, P1);
            Put(s, PieceType.King, P1, 0, 8);
            Put(s, PieceType.King, P2, 8, 8);
            SnapshotPiece g = PutBossPiece(s, PieceType.BossHiryu, P1, 1, 2);
            s.Cell(3, 2).trap = 1;
            Check(MovesOf(s, g).Contains("8,2"), "突進（落とし穴）: 止まらない");
            BoardSnapshot over = BoardSnapshot.FromJson(s.ToJson());
            BoardSimulator.Apply(over, Mv(1, 2, 6, 2));
            Check(over.At(5, 2).hp == 5 && over.Cell(3, 2).HasTrap, "突進（落とし穴）: 飛び越えたら受けない");
            BoardSimulator.Apply(s, Mv(1, 2, 4, 2));
            Check(g.x == 3 && g.hp == 4 && !s.Cell(3, 2).HasTrap, "突進（落とし穴）: 止まったら HP -1");
            s.Cell(6, 1).state = CellState.Broken;
            Check(!MovesOf(s, g).Contains("6,2") && !MovesOf(s, g).Contains("7,2") && MovesOf(s, g).Contains("5,2"), "突進（破壊マス）: 越えられない");
        }

        // 突進と王将：間に駒がなければ王手で、取れる。間に駒を置けば王手でなくなる
        foreach (PieceType t in new[] { PieceType.BossHiryu, PieceType.BossMaou })
        {
            string n = PieceNames.Full(t);
            BoardSnapshot s = Empty(20, P1);
            Put(s, PieceType.King, P1, 0, 8);
            SnapshotPiece king = Put(s, PieceType.King, P2, 5, 2);
            SnapshotPiece g = PutBossPiece(s, t, P1, 1, 2);
            Check(MovesOf(s, g).Contains("5,2") && !MovesOf(s, g).Contains("6,2") && SnapshotRules.IsInCheck(s, P2), $"{n}（王手）: 王将まで届く（その先へは行けない）");
            Check(SnapshotRules.IsDropSafe(s, P2, PieceType.GoldGeneral, 3, 2) && !SnapshotRules.IsDropSafe(s, P2, PieceType.GoldGeneral, 3, 5), $"{n}（王手）: 間に打てば防げる");
            BoardSnapshot guarded = BoardSnapshot.FromJson(s.ToJson());
            Put(guarded, PieceType.Pawn, P2, 3, 1);
            Check(!SnapshotRules.IsInCheck(guarded, P2) && !MovesOf(guarded, guarded.At(1, 2)).Contains("5,2"), $"{n}（王手）: 間に駒があれば届かない");
            Check(BoardSimulator.Apply(s, Mv(1, 2, 5, 2)) && s.gameOver && s.winner == (int)P1 && !s.pieces.Contains(king), $"{n}（王手）: 王将を取って勝ち");
        }

        // 突進で通った相手が盾なら、元の位置へ跳ね返る（取れた駒は取る）
        {
            BoardSnapshot s = Empty(3, P1);
            Put(s, PieceType.King, P1, 0, 8);
            Put(s, PieceType.King, P2, 8, 8);
            SnapshotPiece g = PutBossPiece(s, PieceType.BossMaou, P1, 1, 2);
            Put(s, PieceType.Pawn, P2, 3, 1);
            SnapshotPiece shield = Put(s, PieceType.GoldGeneral, P2, 4, 3); shield.shield = true;
            BoardSimulator.Apply(s, Mv(1, 2, 5, 2));
            Check(g.x == 1 && Hand(s, P1, PieceType.Pawn) == 1 && !shield.shield && s.pieces.Contains(shield) && g.moveCount == 1, "大魔王（突進）: 盾に防がれたら跳ね返る");
        }

        // 魔法「壁」は一撃で崩して跳ね返る
        foreach (PieceType t in BossPieces)
        {
            BoardSnapshot s = GiantBoard();
            SnapshotPiece g = PutBossPiece(s, t, P1, 3, 4);
            s.Cell(5, 4).state = CellState.Wall;
            s.Cell(5, 4).wall = (int)P2;
            s.Cell(5, 4).wallHp = MatchConfig.WallHp;
            Check(BoardSimulator.Apply(s, Mv(3, 4, 5, 4)) && !s.Cell(5, 4).IsWall && g.x == 3 && g.moveCount == 1, $"{PieceNames.Full(t)}（壁）: 一撃で崩して跳ね返る");
        }

        // 討伐任務：1 回の攻撃で 5 ダメージ。赤鬼王の「味方の駒は 1 まで」の上限を受けない
        foreach (PieceType t in BossPieces)
        {
            Check(RaidRules.PieceBossDamage(t, false) == 5, $"{PieceNames.Full(t)}: ボスへのダメージ 5");
            BossDef capped = BossDefs.Akaoni;
            int keep = capped.AllyPieceDamageCap;
            capped.AllyPieceDamageCap = 1;
            Check(RaidRules.BossDamage(capped, BossHit.OfPiece(t, false)) == 5 && RaidRules.BossDamage(capped, BossHit.OfPiece(PieceType.Giant, false)) == 1, $"{PieceNames.Full(t)}: 赤鬼王のダメージの上限を受けない");
            capped.AllyPieceDamageCap = keep;
        }
        {
            // 体当たり（跳ね返る）と、動いたあとの追撃（1 回だけ）
            BoardSnapshot s = Raid(KingOnly(), 1);
            BossState boss = s.boss;
            SnapshotPiece g = PutBossPiece(s, PieceType.BossDaishogun, P1, 2, boss.y + 1); // 赤鬼王は 6〜8 段目
            int hp = boss.hp;
            Check(BoardSimulator.Apply(s, Own(Mv(2, g.y, 2, g.y - 2), P1)), "討伐任務: 大将軍を横へ動かす");
            Check(boss.hp == hp, $"討伐任務: 追撃が届かなければ当たらない（{hp} → {boss.hp}）");
            g.cooldownUntil = 0;
            Check(BoardSimulator.Apply(s, Own(Mv(g.x, g.y, g.x + 2, g.y), P1), out string why), $"討伐任務: もう一度動かす（{why}）");
            Check(boss.hp == hp - 5, $"討伐任務: 大剣斬りは何マス重なっても 1 回（{hp} → {boss.hp}）");
        }

        // ハッシュ・JSON：持っていなければハッシュに入らない（今までの棋譜と同じ値）。HP 5 が往復で戻る
        {
            BoardSnapshot s = GiantBoard();
            SnapshotPiece g = PutBossPiece(s, PieceType.BossMaou, P1, 3, 4);
            BoardSnapshot t = BoardSnapshot.FromJson(s.ToJson());
            Check(t.Diff(s).Count == 0 && t.At(4, 5).hp == 5, "ボスの駒（JSON）: 往復で同じ");
        }

        // CPU：合法な手を選ぶ。飛竜で取れる王将は取る
        foreach (PieceType t in BossPieces)
        {
            BoardSnapshot s = GiantBoard();
            PutBossPiece(s, t, P1, 2, 2);
            s.players[0].hand[BoardSnapshot.HandIndex(t)] = 1;
            MatchAction a = CpuSearch.Choose(s, Opt(1, 300));
            Check(a != null && BoardSimulator.CanApply(s, a), $"{PieceNames.Full(t)}（CPU）: 合法な手 {a}");
        }

        BossPieceRandomRules();
        BossPiecePlayouts();
    }

    // ランダムな局面で、本編のルール（CheckRules・BaseMoveRule など）とシミュレーションが同じか
    static void BossPieceRandomRules()
    {
        System.Random r = new System.Random(41);
        for (int i = 0; i < 250; i++)
        {
            BoardSnapshot s = RandomPos(r).Snap;
            for (int n = 0; n < 2; n++)
            {
                PieceType t = BossPieces[r.Next(BossPieces.Length)];
                for (int tries = 0; tries < 60; tries++)
                {
                    int x = 1 + r.Next(7), y = 1 + r.Next(7);
                    List<MatchSquare> cells = GiantRules.Cells(x, y);
                    if (cells.Any(c => (s.At(c.x, c.y) != null && (s.At(c.x, c.y).type == PieceType.King || s.At(c.x, c.y).IsGiant)) || s.Cell(c.x, c.y).IsWall || s.Cell(c.x, c.y).IsBroken || s.Cell(c.x, c.y).HasTrap)) continue;
                    s.Place(new SnapshotPiece { type = t, owner = r.Next(2), x = x, y = y, hp = 1 + r.Next(5) });
                    break;
                }
            }
            CompareRules(Build(s), $"ボスの駒 random#{i}");
            TestBoards.ReleaseAll();
        }
    }

    // ランダムに指し続けても壊れない
    static void BossPiecePlayouts()
    {
        int plies = 0, moves = 0, ends = 0;
        System.Random r = new System.Random(8);
        for (int game = 0; game < 48; game++)
        {
            BoardSnapshot s = Known(Initial(), new[] { "Shield", "Sword", "Meteor", "Explosion", "Cannon" }, new[] { "Shield", "Counter", "Meteor", "Bomb", "Invincible" }, (uint)(300 + game));
            foreach (PieceType t in BossPieces) s.recipes.Add(new SnapshotRecipe { piece = t, cost = 5 });
            s.players[0].energy = s.players[1].energy = 40;
            for (int ply = 0; ply < 120 && !s.gameOver; ply++)
            {
                List<MatchAction> legal = BoardSimulator.LegalActions(s, s.Current);
                if (legal.Count == 0) break;
                MatchAction a = legal[r.Next(legal.Count)];
                List<MatchAction> acts = legal.Where(x => (x.type == MatchActionType.Forge || x.type == MatchActionType.Drop) && PieceRules.IsBossPiece(x.piece)
                    || (x.type == MatchActionType.Move && s.At(x.from.x, x.from.y).IsGiant)).ToList();
                if (acts.Count > 0 && r.NextDouble() < 0.5) a = acts[r.Next(acts.Count)];
                if (a.type == MatchActionType.Move && s.At(a.from.x, a.from.y).IsGiant) moves++;
                if (!BoardSimulator.Apply(s, a, out string reason)) { Check(false, $"ボスの駒の playout {game}/{ply}: 当てはめられない {a} {reason}"); break; }
                plies++;
                Invariants(s, $"ボスの駒の playout {game}/{ply}");
                if (ply % 15 == 0) { CompareRules(Build(s), $"ボスの駒の playout {game}/{ply}"); TestBoards.ReleaseAll(); }
            }
            if (s.gameOver) ends++;
        }
        Log($"boss piece playouts: 48 局・{plies} 手（ボスの駒の移動 {moves}・決着 {ends}）");
    }
}

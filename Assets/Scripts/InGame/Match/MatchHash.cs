using System.Collections.Generic;
using System.Text;

// 盤面のハッシュ（Prototype の src/core/hash.js の hashState と同じ考え方）。
// 行動（GameSystem.ActionHistory）ごとに「その行動の処理が終わった時点」のハッシュを MatchAction.hash に残し、
// 棋譜の再生・オンライン対戦で盤面がずれていないかを確かめるのに使う。
//
// 局面（MatchSnapshot）から、次の項目を JSON の配列の形の文字列にして、FNV-1a 32bit の 16 進 8 桁にする：
//   手番・ターン数・手数・勝敗が決まったか・エナジー・持ち駒（PieceRules.HandOrder の順）・
//   盤の駒（[種類, 持ち主, 成り, 移動回数, 盾, ファランクス, アンデッド]。翼・カウンターの駒は [.., 翼] と [.., 翼, 1] を足す。
//   時間停止の予定の駒は入れない）・
//   マス（[状態, 炎上が終わるターン, 落とし穴の持ち主]）・超常魔法の使用・解放・世界の終わり・倒された初期配置の駒の種類・
//   時間停止（[発動したプレイヤー, 残り回数, 予定の [種類, x, y, 処理済み]]）・
//   合戦将棋型（本将棋型でない戦闘型）だけ、時間停止の次に [対局の設定] [tick, 対局の時間] [連打の間隔 [[x, y, 終わる tick], …]（段 → 筋の順）]
//   （Prototype の hash.js の extraParts の [mode, ruleset, bossId]・clock・cds）・
//   討伐任務だけ、その次に [ボスの Id, x, y, HP, 向き x, 向き y, フェーズ, 期限, 攻撃, 前回の攻撃] [王将の被弾の数]、
//   手下がいるときだけ [[x, y, 次に動く時刻, 行き先 [x, y] か null], …]（段 → 筋の順）（Prototype の extraParts の boss・raid・mins。
//   防壁・軍銃兵・弓の照準のどれかがあるときだけ、さらに [[防壁 [x, y, HP]…], [軍銃兵 [x, y, 次に撃つ時刻, 照準]…], 弓の照準 [照準, 範囲] か null]
//   （照準 = [追う駒の番号, [x, y], 固まったか]。Prototype の raidExtraParts。赤鬼王の棋譜のハッシュは変わらない）
//   基本対戦のハッシュは変えない）・
//   巨人の HP（盤上に巨人がいるときだけ、[[x, y, HP], …]（段 → 筋の順）。Prototype の hash.js の giantPart）・
//   着火の予定（合戦将棋型の隕石が着弾するまでの間だけ、["ignite", [x, y, 着火の時刻, 炎上の期限], …]（段 → 筋の順）。Unity 版だけ）・
//   落下中の隕石（合戦将棋型。あるときだけ、["meteor", [x, y, 着弾の時刻, 発動したプレイヤー], …]（発動した順）。Unity 版だけ）・
//   これから当たる攻撃（合戦将棋型。あるときだけ、いちばん最後に ["strike", [種類, x, y, 起点の x, 起点の y, 向き, 当たる時刻, 攻撃したプレイヤー], …]（発動した順）。Unity 版だけ）
// 巨人は盤の駒の 9 マス全部に同じ駒の値が入る（Prototype の board と同じ）。持ち駒の巨人は、持っているプレイヤーの分だけ入れる
// （Prototype の handPart。巨人がいない局面のハッシュは、巨人を足す前と同じ）
// 盤は Prototype と同じく「段ごとに筋を並べた」9×9 の配列にする。本編の座標は x = 段・y = 筋で、Prototype（x = 筋・y = 段）とは
// x と y が逆なので、外側を x（段）、内側を y（筋）で回す。
// 乱数・魔法の編成・千日手の記録・2回行動の続きは Prototype と同じく入れない。王将の盾の張り直しの制限（棋士戦）も、今までのハッシュを変えないように入れない。
// 今までに残したハッシュと比べられるよう、入れる項目と並びは変えないこと（変えるなら MatchSnapshot.CurrentVersion も上げる）
public static class MatchHash
{
    public static string Compute(MatchSnapshot s)
    {
        if (s == null) return "";
        return Fnv1a(BuildText(s));
    }

    // FNV-1a 32bit の 16 進 8 桁（Prototype と同じく、文字列の UTF-16 の 1 文字ずつ）
    public static string Fnv1a(string text)
    {
        unchecked
        {
            uint h = 0x811c9dc5u;
            foreach (char c in text)
            {
                h ^= c;
                h *= 0x01000193u;
            }
            return h.ToString("x8");
        }
    }

    // ハッシュにする文字列（テスト・ずれの調査用に公開）
    public static string BuildText(MatchSnapshot s)
    {
        PlayerSnapshot p1 = s.Player(PlayerType.Player1) ?? new PlayerSnapshot { owner = 0 };
        PlayerSnapshot p2 = s.Player(PlayerType.Player2) ?? new PlayerSnapshot { owner = 1 };
        PlayerSnapshot[] players = { p1, p2 };

        PieceSnapshot[] board = new PieceSnapshot[BoardCells.Size * BoardCells.Size];
        List<PieceSnapshot> giants = new List<PieceSnapshot>();
        if (s.pieces != null)
        {
            foreach (PieceSnapshot p in s.pieces)
            {
                if (p == null || p.held || !BoardCells.InBounds(p.x, p.y)) continue;
                if (!PieceRules.IsGiant(p.type))
                {
                    board[GameHelper.CalcPanelNum(p.x, p.y)] = p;
                    continue;
                }
                giants.Add(p);
                foreach (MatchSquare c in GiantRules.Cells(p.x, p.y))
                {
                    if (BoardCells.InBounds(c.x, c.y)) board[GameHelper.CalcPanelNum(c.x, c.y)] = p;
                }
            }
        }
        giants.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
        CellSnapshot?[] cells = new CellSnapshot?[BoardCells.Size * BoardCells.Size];
        if (s.cells != null)
        {
            foreach (CellSnapshot c in s.cells)
            {
                if (BoardCells.InBounds(c.x, c.y)) cells[GameHelper.CalcPanelNum(c.x, c.y)] = c;
            }
        }

        StringBuilder sb = new StringBuilder(2048);
        sb.Append('[');
        sb.Append(s.current).Append(',').Append(s.turnNumber).Append(',').Append(s.moveNumber).Append(',').Append(Bool(s.gameOver)).Append(',');

        // エナジー
        sb.Append('[').Append(p1.energy).Append(',').Append(p2.energy).Append("],");

        // 持ち駒
        sb.Append('[');
        for (int i = 0; i < players.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append('{');
            bool first = true;
            for (int k = 0; k < PieceRules.HandOrder.Length; k++)
            {
                PieceType type = PieceRules.HandOrder[k];
                int count = players[i].HandCountOf(type);
                if (PieceRules.IsGiant(type) && count <= 0) continue; // あとから足した巨人・ボスの駒は、持っているときだけ入れる
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(type).Append("\":").Append(count);
            }
            sb.Append('}');
        }
        sb.Append("],");

        // 盤の駒（外側 = 段 x、内側 = 筋 y）
        sb.Append('[');
        for (int x = 0; x < BoardCells.Size; x++)
        {
            if (x > 0) sb.Append(',');
            sb.Append('[');
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (y > 0) sb.Append(',');
                PieceSnapshot p = board[GameHelper.CalcPanelNum(x, y)];
                if (p == null)
                {
                    sb.Append("null");
                    continue;
                }
                sb.Append("[\"").Append(p.type).Append("\",").Append(p.owner).Append(',').Append(Flag(p.promoted)).Append(',')
                  .Append(p.moveCount).Append(',').Append(Flag(p.shield)).Append(',').Append(Flag(p.phalanx)).Append(',').Append(Flag(p.undead));
                // 翼・カウンターは その状態のときだけ足す（Prototype の hash.js と同じ。今までのハッシュを変えない）：
                // 翼かカウンターなら翼の値、カウンターならさらに 1
                if (p.wing || p.counter) sb.Append(',').Append(Flag(p.wing));
                if (p.counter) sb.Append(',').Append(Flag(true));
                // 無敵（Unity 版だけの魔法）も、その状態のときだけ足す。上の 1・0 と区別できるように "i期限" の文字列にする
                if (p.invincibleUntil > 0) sb.Append(",\"i").Append(p.invincibleUntil).Append('"');
                if (p.counterUntil > 0) sb.Append(",\"c").Append(p.counterUntil).Append('"'); // 今の決まりのカウンター
                if (p.stuckUntil > 0) sb.Append(",\"s").Append(p.stuckUntil).Append('"');     // 落とし穴にはまっている
                sb.Append(']');
            }
            sb.Append(']');
        }
        sb.Append("],");

        // マス
        sb.Append('[');
        for (int x = 0; x < BoardCells.Size; x++)
        {
            if (x > 0) sb.Append(',');
            sb.Append('[');
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (y > 0) sb.Append(',');
                CellSnapshot? c = cells[GameHelper.CalcPanelNum(x, y)];
                CellState state = c.HasValue ? c.Value.state : CellState.Normal;
                int burnUntil = c.HasValue && state == CellState.Burning ? c.Value.burnUntil : -1;
                if (state == CellState.Wall)
                {
                    // 壁は [状態, 建てた側]（Prototype の hash.js と同じ）。攻撃されて傷ついた壁だけ、残りの耐久を足す（Unity 版だけの決まり）
                    sb.Append("[\"").Append(state).Append("\",").Append(Player(c.Value.wall));
                    if (c.Value.WallHpLeft < MatchConfig.WallHp) sb.Append(',').Append(c.Value.WallHpLeft);
                    sb.Append(']');
                    continue;
                }
                int trap = c.HasValue && state != CellState.Broken ? c.Value.trap : -1;
                sb.Append("[\"").Append(state).Append("\",").Append(Int(burnUntil)).Append(',').Append(Player(trap)).Append(']');
            }
            sb.Append(']');
        }
        sb.Append("],");

        // 超常魔法の使用・解放・世界の終わり・倒された初期配置の駒の種類
        sb.Append('[').Append(Bool(p1.transcendentUsed)).Append(',').Append(Bool(p2.transcendentUsed)).Append("],");
        sb.Append('[').Append(Bool(p1.transcendentUnlocked)).Append(',').Append(Bool(p2.transcendentUnlocked)).Append("],");
        sb.Append('[').Append(Int(p1.worldEndSince)).Append(',').Append(Int(p2.worldEndSince)).Append("],");
        sb.Append('[');
        for (int i = 0; i < players.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append('[');
            if (players[i].fallenInitial != null)
            {
                for (int k = 0; k < players[i].fallenInitial.Count; k++)
                {
                    if (k > 0) sb.Append(',');
                    sb.Append('"').Append(players[i].fallenInitial[k].type).Append('"');
                }
            }
            sb.Append(']');
        }
        sb.Append("],");

        // 時間停止
        TimeStopSnapshot ts = s.timeStop;
        if (ts == null || !ts.active)
        {
            sb.Append("null");
        }
        else
        {
            sb.Append('[').Append(ts.owner).Append(',').Append(ts.remaining).Append(",[");
            if (ts.pending != null)
            {
                for (int i = 0; i < ts.pending.Count; i++)
                {
                    TimeStopPendingSnapshot e = ts.pending[i];
                    if (i > 0) sb.Append(',');
                    sb.Append("[\"").Append(e.kind).Append("\",").Append(e.at.x).Append(',').Append(e.at.y).Append(',').Append(Flag(e.done)).Append(']');
                }
            }
            sb.Append("]]");
        }

        // 合戦将棋型：対局の設定・時間・駒の連打の間隔（本将棋型のハッシュは変えない）
        BattleRuleset ruleset = s.Ruleset ?? BattleRulesets.Honshogi;
        bool raidMode = s.Mode.BossSeat && s.HasBoss;
        if (ruleset.Id != BattleRulesets.Honshogi.Id)
        {
            // 基本対戦は ["versus", 戦闘型, null]（今までと同じ）。討伐任務は ["bossRaid", 戦闘型, ボスの Id]
            sb.Append(",[\"").Append(raidMode ? s.Mode.Id : GameModes.Versus.Id).Append("\",\"").Append(ruleset.Id).Append("\",")
              .Append(raidMode ? Str(BossDefs.HashIdOf(s.boss.id)) : "null").Append(']');
            if (s.clock != null && s.clock.active) sb.Append(",[").Append(s.clock.tick).Append(',').Append(s.clock.time).Append(']');
            else sb.Append(",null");
            List<PieceSnapshot> cds = new List<PieceSnapshot>();
            if (s.pieces != null)
            {
                foreach (PieceSnapshot p in s.pieces)
                {
                    if (p != null && !p.held && p.cooldownUntil > 0) cds.Add(p);
                }
            }
            cds.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            sb.Append(",[");
            for (int i = 0; i < cds.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append('[').Append(cds[i].x).Append(',').Append(cds[i].y).Append(',').Append(cds[i].cooldownUntil).Append(']');
            }
            sb.Append(']');

            // 討伐任務：ボス・王将の被弾の数・手下の動き（基本対戦には足さない）
            if (raidMode)
            {
                BossState b = s.boss;
                BossAiState ai = b.ai ?? new BossAiState();
                sb.Append(",[").Append(Str(b.id)).Append(',').Append(b.x).Append(',').Append(b.y).Append(',').Append(b.hp).Append(',')
                  .Append(b.facingX).Append(',').Append(b.facingY).Append(',').Append(Str(ai.phase)).Append(',').Append(ai.until).Append(',')
                  .Append(Str(ai.attack)).Append(',').Append(Str(ai.last)).Append(']');
                sb.Append(",[").Append(s.IsRaid ? s.raid.kingHits : 0).Append(']');
                List<PieceSnapshot> mins = new List<PieceSnapshot>();
                if (s.pieces != null)
                {
                    foreach (PieceSnapshot p in s.pieces)
                    {
                        if (p != null && !p.held && p.minion) mins.Add(p);
                    }
                }
                if (mins.Count > 0)
                {
                    mins.Sort((a, c) => a.x != c.x ? a.x.CompareTo(c.x) : a.y.CompareTo(c.y));
                    sb.Append(",[");
                    for (int i = 0; i < mins.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        PieceSnapshot m = mins[i];
                        sb.Append('[').Append(m.x).Append(',').Append(m.y).Append(',').Append(m.minionNext).Append(',');
                        if (m.minionHasTo) sb.Append('[').Append(m.minionToX).Append(',').Append(m.minionToY).Append(']');
                        else sb.Append("null");
                        sb.Append(']');
                    }
                    sb.Append(']');
                }

                // 防壁の HP・軍銃兵の照準と次に撃つ時刻・ボスの攻撃（弓）の照準（Prototype の hash.js の raidExtraParts）。
                // どれもなければ何も足さない（赤鬼王の今までの棋譜のハッシュを変えない）。
                //  [[防壁 [x, y, HP], …], [軍銃兵 [x, y, 次に撃つ時刻, 照準], …], ボスの照準 [照準, [範囲のマス…]] か null]
                //  照準 = [追う駒の番号か null, [x, y] か null, 固まったか 0/1]（照準がなければ null）
                List<PieceSnapshot> walls = new List<PieceSnapshot>();
                List<PieceSnapshot> guns = new List<PieceSnapshot>();
                if (s.pieces != null)
                {
                    foreach (PieceSnapshot p in s.pieces)
                    {
                        if (p == null || p.held) continue;
                        if (PieceRules.IsWallPiece(p.type)) walls.Add(p);
                        if (p.gunner) guns.Add(p);
                    }
                }
                bool bossAim = ai.aim.active;
                if (walls.Count > 0 || guns.Count > 0 || bossAim)
                {
                    System.Comparison<PieceSnapshot> byPos = (a, c) => a.x != c.x ? a.x.CompareTo(c.x) : a.y.CompareTo(c.y);
                    walls.Sort(byPos);
                    guns.Sort(byPos);
                    sb.Append(",[[");
                    for (int i = 0; i < walls.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append('[').Append(walls[i].x).Append(',').Append(walls[i].y).Append(',').Append(walls[i].hp).Append(']');
                    }
                    sb.Append("],[");
                    for (int i = 0; i < guns.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append('[').Append(guns[i].x).Append(',').Append(guns[i].y).Append(',').Append(guns[i].gunNext).Append(',');
                        AppendAim(sb, guns[i].aim);
                        sb.Append(']');
                    }
                    sb.Append("],");
                    if (bossAim)
                    {
                        sb.Append('[');
                        AppendAim(sb, ai.aim);
                        sb.Append(',');
                        if (ai.hasCells && ai.cells != null)
                        {
                            sb.Append('[');
                            for (int i = 0; i < ai.cells.Count; i++)
                            {
                                if (i > 0) sb.Append(',');
                                sb.Append('[').Append(ai.cells[i].x).Append(',').Append(ai.cells[i].y).Append(']');
                            }
                            sb.Append(']');
                        }
                        else sb.Append("null");
                        sb.Append(']');
                    }
                    else sb.Append("null");
                    sb.Append(']');
                }

                // 飛竜：攻撃の範囲・突進の行き先・炎の息が当たった駒（飛竜のときだけ足す）
                //  ["hiryu", [範囲 [x, y], …], 行き先 [x, y] か null, [炎の息が当たった駒 [番号, いつまで], …]]
                if (b.Def != null && b.Def.BreathSec > 0f)
                {
                    sb.Append(",[\"hiryu\",[");
                    for (int i = 0; i < ai.cells.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append('[').Append(ai.cells[i].x).Append(',').Append(ai.cells[i].y).Append(']');
                    }
                    sb.Append("],");
                    if (ai.hasNext) sb.Append('[').Append(ai.next.x).Append(',').Append(ai.next.y).Append(']');
                    else sb.Append("null");
                    sb.Append(",[");
                    for (int i = 0; i < ai.breathHits.Count; i++)
                    {
                        if (i > 0) sb.Append(',');
                        sb.Append('[').Append(ai.breathHits[i].serial).Append(',').Append(ai.breathHits[i].until).Append(']');
                    }
                    sb.Append("]]");
                }

                // 要塞（Match/FortressEngine.cs）：階層の進み具合と、ボスが眠っているか・進撃と跳躍の行き先（要塞のときだけ足す）
                //  ["fortress", 階層, 倒した数, 現れた数, 前の tick の番兵の数, スイッチ, 門, 眠っている 0/1, 行き先 [x, y] か null]
                if (s.IsRaid && s.raid.floor > 0 && b.Def != null && b.Def.IsFortress)
                {
                    RaidState r = s.raid;
                    sb.Append(",[\"fortress\",").Append(r.floor).Append(',').Append(r.floorKills).Append(',').Append(r.floorSpawned).Append(',')
                      .Append(r.floorAlive).Append(',').Append(r.switches).Append(',').Append(Flag(r.gateOpen)).Append(',').Append(Flag(b.dormant)).Append(',');
                    if (ai.hasNext) sb.Append('[').Append(ai.next.x).Append(',').Append(ai.next.y).Append(']');
                    else sb.Append("null");
                    sb.Append(']');
                    // 月面要塞（Match/MoonFortressEngine.cs）：盤の上のボス・大きさと、ビットや予告などの状態
                    if (r.moon) sb.Append(",[\"moon\",").Append(Str(b.id)).Append(',').Append(Str(b.MoonKey())).Append(']');
                }
            }
        }

        // 巨人の HP（盤上にいるときだけ）
        if (giants.Count > 0)
        {
            sb.Append(",[");
            for (int i = 0; i < giants.Count; i++)
            {
                if (i > 0) sb.Append(',');
                PieceSnapshot g = giants[i];
                sb.Append('[').Append(g.x).Append(',').Append(g.y).Append(',').Append(g.hp > 0 ? g.hp : GiantRules.MaxHpOf(g.type)).Append(']');
            }
            sb.Append(']');
        }

        // 着火の予定（あるときだけ）
        bool anyIgnite = false;
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                CellSnapshot? c = cells[GameHelper.CalcPanelNum(x, y)];
                if (!c.HasValue || c.Value.igniteAt <= 0) continue;
                if (!anyIgnite) sb.Append(",[\"ignite\"");
                anyIgnite = true;
                sb.Append(",[").Append(x).Append(',').Append(y).Append(',').Append(c.Value.igniteAt).Append(',').Append(c.Value.igniteUntil).Append(']');
            }
        }
        if (anyIgnite) sb.Append(']');

        // 落下中の隕石（あるときだけ）
        if (s.meteors != null && s.meteors.Count > 0)
        {
            sb.Append(",[\"meteor\"");
            foreach (MeteorStrike m in s.meteors)
            {
                sb.Append(",[").Append(m.x).Append(',').Append(m.y).Append(',').Append(m.at).Append(',').Append(m.owner).Append(']');
            }
            sb.Append(']');
        }

        // 開いているブラックホール（あるときだけ）
        if (s.blackHoles != null && s.blackHoles.Count > 0)
        {
            sb.Append(",[\"blackHole\"");
            foreach (BlackHoleField f in s.blackHoles)
            {
                sb.Append(",[").Append(f.x).Append(',').Append(f.y).Append(',').Append(f.since).Append(',').Append(f.until).Append(',')
                  .Append(f.owner).Append(',').Append(f.caught ? '1' : '0').Append(']');
            }
            sb.Append(']');
        }

        // これから当たる攻撃（あるときだけ）
        if (s.strikes != null && s.strikes.Count > 0)
        {
            sb.Append(",[\"strike\"");
            foreach (MagicStrike m in s.strikes)
            {
                sb.Append(",[").Append((int)m.kind).Append(',').Append(m.x).Append(',').Append(m.y).Append(',').Append(m.fromX).Append(',').Append(m.fromY).Append(',')
                  .Append(m.orient).Append(',').Append(m.at).Append(',').Append(m.owner).Append(']');
            }
            sb.Append(']');
        }
        sb.Append(']');
        return sb.ToString();
    }

    // 照準（AimData）をハッシュの値にする：[追う駒の番号か null, [x, y] か null, 固まったか]（照準がなければ null）
    static void AppendAim(StringBuilder sb, AimData a)
    {
        if (!a.active)
        {
            sb.Append("null");
            return;
        }
        sb.Append('[').Append(a.target > 0 ? a.target.ToString() : "null").Append(',');
        if (a.hasCell) sb.Append('[').Append(a.x).Append(',').Append(a.y).Append(']');
        else sb.Append("null");
        sb.Append(',').Append(a.locked ? '1' : '0').Append(']');
    }

    static string Bool(bool b) => b ? "true" : "false";
    static string Str(string v) => string.IsNullOrEmpty(v) ? "null" : "\"" + v + "\"";
    static char Flag(bool b) => b ? '1' : '0';
    static string Int(int v) => v >= 0 ? v.ToString() : "null";
    static string Player(int v) => v == (int)PlayerType.Player1 || v == (int)PlayerType.Player2 ? v.ToString() : "null";
}

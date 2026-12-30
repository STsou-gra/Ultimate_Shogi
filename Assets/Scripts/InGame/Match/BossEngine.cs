using System.Collections.Generic;

// ボスの AI と攻撃（Prototype の src/core/boss/ai.js・attack.js・effects.js・minions.js と src/defs/bossAttacks/*.js）。
// 対局（GameSystem.Boss.cs。駒は GamePiece）と盤面のシミュレーション（BoardSimulator.Boss.cs。駒は SnapshotPiece）の両方が、
// 同じこのエンジンを使う（ルールは 1 か所。盤の読み書きだけを IBossHost で受け持つ）。MonoBehaviour に依存しない。
//
//  AI の状態機械（BossState.ai。毎 tick、対局の時間で進める。乱数は対局の乱数）
//    cooldown（行動ペース）└ 期限 → 攻撃を選ぶ → 向きを決める（王将の方。向きを固定するボスはその向き）→ 範囲を確定 → telegraph
//                            （予告の秒数が 0 の攻撃（守備）は予告なしで、すぐ下の「期限」の処理へ）
//    telegraph（予告）     ├ 照準が駒を追う攻撃（弓）：期限の LockSecBefore 秒前まで毎 tick 範囲を直し、そこで固める
//                          ├ 一発の攻撃：期限 → 当てる → cooldown
//                          └ 続く行動（暴れ回り・守備）：期限 → acting
//                          └ 炎の息も続く行動：吐いている間、予告した範囲に当たり判定が出続け、終わると範囲が炎上する
//    acting（毎 tick）→ 期限 → resting（休憩。行動ペースを数えない。休憩のない行動は cooldown）→ 期限 → cooldown
//    stunned（気絶。Stun）→ 期限 → cooldown。空を落ちてきた隕石が当たると、どの状態からでも今の予告・行動を取り消してここへ移る
//  手下（ボスの席の駒）も、毎 tick ボスの AI の前に進める（現れた順）。動き方は駒の種類で決まる（MinionRules.PatternOf）：
//    小赤鬼＝周り 8 マスで襲う・王将へ近づく ／ 軍歩兵＝前へ 1 マスずつ ／ 軍銃兵＝照準で追った駒のマスを撃つ ／ 防壁＝動かない。
//  停止世界の間・勝敗がついたあとは進めない（呼ぶ側と Tick が見る）。ボスの HP が 0 になったあとは、手下が残っていると勝てないボス
//  （BossDef.MinionsOutliveBoss：大将軍）だけ、手下が動き続ける（ボスの AI は止まる）
//
// 座標：状態（BossState・MinionData・通知のマス）は GamePiece と同じ（x = 段、y = 筋）。
// ただし、マスを調べる順・並べる順は Prototype と同じにしている（乱数で選ぶ候補の並び・駒に当てる順が変わると、Prototype の棋譜と盤面がずれる）。
// Prototype のマス (px, py) は Unity の (8 − py, px)。Prototype の「上の段から、各段は左から」は「段の大きい方から、筋の小さい方から」
public interface IBossHost<TPiece> where TPiece : class
{
    BossState Boss { get; }
    RaidState Raid { get; }
    int Now { get; }                           // 対局の時間（tick）
    bool IsOver { get; }                       // 勝敗がついている
    double NextRandom();                       // 対局の乱数（0 以上 1 未満）
    bool DashHitsLandingOnly { get; }          // 飛竜の突進が、行き先の 3×3 だけに当たる決まりか（版 8 までの棋譜の再生。MatchPolicy.DashHitsLandingOnly）
    bool OldBossTelegraph { get; }             // 攻撃の予告が、短くする前の長さか（版 10 までの棋譜の再生。MatchPolicy.OldBossTelegraph）
    bool OldBossAim { get; }                   // 行き先・範囲を、駒を見ずに選ぶ決まりか（版 11 までの棋譜の再生。MatchPolicy.OldBossAim）
    bool OldSkyFloor3 { get; }                 // 天空要塞の第 3 階層が、「工」の字の床と巨天使 1 体の決まりか（版 19 までの棋譜の再生。MatchPolicy.OldSkyFloor3）
    bool OldMoonSpin { get; }                  // 旋回突撃が、踏んだ駒に同じ 1 歩で 2 回当たる決まりか（版 15 までの棋譜の再生。MatchPolicy.OldMoonSpin）

    // ---- 盤を読む
    bool IsBlocked(int x, int y);              // 入れないマス（破壊・壁）
    bool CanHitWall(int x, int y);             // 攻撃できる魔法「壁」のマス（BoardCells.CanHitWall）
    bool IsHazard(int x, int y);               // 入った駒が消失するマス（炎上・落とし穴）
    bool IsPlainCell(int x, int y);            // 通常状態で、落とし穴もないマス
    TPiece PieceAt(int x, int y);
    bool IsAlive(TPiece p);                    // 盤上にいるか
    PieceType TypeOf(TPiece p);
    PlayerType OwnerOf(TPiece p);
    int XOf(TPiece p);
    int YOf(TPiece p);
    bool HasShield(TPiece p);
    bool HasWing(TPiece p);                    // 翼状態か（鳥・魔法「翼」。空（BossState.IsSky）に入れる）
    bool IsInvincible(TPiece p);               // 無敵状態か（超常魔法「無敵」）
    bool IsUndead(TPiece p);
    bool UsesBattleMagicRules { get; }         // 落とし穴・カウンター・ファランクスが今の決まりか（BattleMagicRules.cs）
    bool HasTrap(int x, int y);                // 落とし穴のマスか
    void SpringTrap(int x, int y);             // 落とし穴を閉じる
    bool IsStuck(TPiece p);                    // 落とし穴にはまって動けないか（巨大な駒）
    bool IsCountering(TPiece p);               // カウンター状態か
    void CounterTo(TPiece attacker, TPiece p); // カウンター状態の p が攻撃を無効化する。attacker がいれば反撃する
    int HpOf(TPiece p);                        // 巨人の残りの HP
    int SerialOf(TPiece p);                    // 駒の番号（作った順。照準が駒を選ぶ順・追う駒を指す。Prototype の駒の id）
    MinionData GetMinion(TPiece p);
    void SetMinion(TPiece p, MinionData d);

    // ---- 盤を変える
    void HitWallCell(int x, int y, string by); // 魔法「壁」を 1 回攻撃する（耐久 -1、0 で崩れる。攻撃できる壁でなければ何もしない）
    void Explode(TPiece bomb);                 // 火薬が爆発する（範囲がボスに重なればボスにも当たる）
    void BreakShield(TPiece p);                // 盾が割れる（駒は残る）
    void ReflectTo(TPiece attacker, TPiece p); // 無敵の駒 p への攻撃を、攻撃した駒 attacker に返す（attacker が取られる）
    void VanishUndead(TPiece p);               // アンデッドが成仏する
    bool DamageGiant(TPiece p, string by);     // 巨人の HP -1。0 になったら true
    void Smash(TPiece p);                      // 撃破：盤から消え、持ち主が駒の価値ぶんのエナジーを得る（誰の持ち駒にもならない）
    void Destroy(TPiece p);                    // 駒を盤から消す（押し出す先がないとき。エナジーなし）
    void Relocate(TPiece p, int x, int y);     // 駒を (x, y) へ動かし、入ったマスの効果を受けさせる（押し出し・手下の 1 歩。巨人は中央のマス）
    bool Ignite(int x, int y, int ticks);      // マスを今から ticks のあいだ炎上させる（すでにいる駒には影響しない。破壊マス・壁・空は炎上しない）。炎上したら true
    TPiece SpawnMinion(PieceType type, int x, int y);   // ボスの席（後手）の駒を (x, y) に置く（防壁なら HP を WallRules.MaxHp にする）

    // ---- 要塞（Match/FortressEngine.cs）
    void SetFloorCells(bool[] open);           // 盤のマスを階層の形にする（open[GameHelper.CalcPanelNum] が true のマスは通常・それ以外は破壊。炎上・落とし穴・壁は消す）
    int HandCount(PlayerType owner, PieceType type);
    void AddToHand(PlayerType owner, PieceType type);  // 持ち駒に 1 枚加える（番兵を倒したときの歩など）
    void ReturnToHand(TPiece p);               // 盤上の駒を持ち駒に戻す（成りは元に戻る。階層を進むとき）

    // ---- 月面要塞（Match/MoonFortressEngine.cs）
    void Immobilize(TPiece p, int ticks);      // 駒を今から ticks のあいだ動けなくする（氷漬け・麻痺。連打の間隔と同じ扱い。魔法は使える）
    void RaiseShield(TPiece p);                // 駒に盾を張る（盾の守護プログラム）
    bool BuildWall(int x, int y);              // ボスの席の壁を建てる（空いた通常のマスだけ）。建てたら true
    void ShiftCells(List<MatchSquare> from, List<MatchSquare> to); // from[i] のマスの状態と駒を to[i] へ移す（from と to は同じマスの集まり。回り続ける床。マスの効果は発動しない）
    void RestoreTranscendent();                // 先手の超常魔法を、もう一度使えるようにする（回復アイテム）

    // ---- 天空要塞（Match/SkyFortressEngine.cs）
    bool SetWing(TPiece p, bool on);           // 翼状態にする・翼状態をなくす（鳥の翼はなくならない）。変わったら true

    // ---- 通知（演出）
    void Emit(BossEvent e);
}

public static class BossEngine<TPiece> where TPiece : class
{
    internal static int Ticks(float sec) => MatchPolicy.SecToTicks(sec);

    // 周り 8 方向（Prototype の DIRS = [-1,-1],[0,-1],[1,-1],[-1,0],[1,0],[-1,1],[0,1],[1,1] を Unity の（段, 筋）に直したもの。この順で候補を並べる）
    internal static readonly int[][] Dirs =
    {
        new[] { 1, -1 }, new[] { 1, 0 }, new[] { 1, 1 }, new[] { 0, -1 }, new[] { 0, 1 }, new[] { -1, -1 }, new[] { -1, 0 }, new[] { -1, 1 },
    };

    // ------------------------------------------------------------
    //  参照
    // ------------------------------------------------------------

    // ボスが (bx, by) にいるときに占めるマス（Prototype の bossCells の順：段の大きい方から、各段は筋の小さい方から）
    public static List<MatchSquare> BossCells(BossState b, int bx, int by)
    {
        List<MatchSquare> res = new List<MatchSquare>(b.w * b.h);
        for (int x = bx + b.h - 1; x >= bx; x--)
        {
            for (int y = by; y < by + b.w; y++) res.Add(new MatchSquare(x, y));
        }
        return res;
    }

    public static List<MatchSquare> BossCells(BossState b) => BossCells(b, b.x, b.y);

    // 盤の上のボスのマス全部（巨天使は、残っている体ぜんぶ）
    public static List<MatchSquare> AllBossCells(BossState b)
    {
        List<MatchSquare> res = BossCells(b);
        foreach (SkyBody o in b.moon.bodies) if (o.hp > 0) res.AddRange(BossCells(b, o.x, o.y));
        return res;
    }

    // ------------------------------------------------------------
    //  体が 2 つ以上あるボス（天空要塞の第 3 階層の巨天使。BossState.SwapBody）
    // ------------------------------------------------------------

    // 添字 i の体を h.Boss に入れて act を行い、元に戻す。いちばん外の入れ替えが終わったとき、h.Boss の体が倒れていれば、残っている体に替える
    internal static void AsBody(IBossHost<TPiece> h, int i, System.Action act)
    {
        BossState b = h.Boss;
        b.bodyDepth++;
        if (i >= 0) b.SwapBody(i);
        try
        {
            act();
        }
        finally
        {
            if (i >= 0) b.SwapBody(i);
            b.bodyDepth--;
        }
        if (b.bodyDepth == 0) b.SettleBody();
    }

    // 残っている体のそれぞれ（番号の順）について act を行う。1 体だけのボスは、そのまま 1 回
    internal static void ForEachBody(IBossHost<TPiece> h, System.Action act)
    {
        BossState b = h.Boss;
        if (b.moon.bodyNo == 0)
        {
            act();
            return;
        }
        for (int no = 1; no <= b.moon.bodyMax && !h.IsOver; no++)
        {
            int i = b.IndexOfBody(no);
            if (i != BossState.NoBody && (i == BossState.MainBody ? b.hp : b.moon.bodies[i].hp) > 0) AsBody(h, i, act);
        }
    }

    // ボスが今の位置から (tx, ty) へまっすぐ動くときに、体が通るマス（飛竜の突進の範囲。手前から行き先の順）。
    // 長い方の軸に 1 マスずつ進め、もう一方の軸は四捨五入した位置を通る（整数だけで計算する）。
    // 今いるマスは、行き先と重なるところだけ入れる
    public static List<MatchSquare> DashCells(BossState b, int tx, int ty)
    {
        int dx = tx - b.x, dy = ty - b.y;
        int n = System.Math.Max(System.Math.Abs(dx), System.Math.Abs(dy));
        List<MatchSquare> res = new List<MatchSquare>();
        for (int k = 1; k <= n; k++)
        {
            foreach (MatchSquare c in BossCells(b, b.x + RoundDiv(dx * k, n), b.y + RoundDiv(dy * k, n)))
            {
                if (k < n && b.CoversOwn(c.x, c.y)) continue;
                if (!res.Contains(c)) res.Add(c);
            }
        }
        return res;
    }

    // a ÷ n（n > 0）の四捨五入（0.5 は 0 から遠い方。左右・前後で対称になる）
    internal static int RoundDiv(int a, int n) => System.Math.Sign(a) * ((2 * System.Math.Abs(a) + n) / (2 * n));

    // 盤の全マス（Prototype の「y = 0 から、各段は x = 0 から」の順）
    internal static IEnumerable<MatchSquare> BoardOrder(int margin = 0)
    {
        for (int x = BoardCells.Size - 1 - margin; x >= margin; x--)
        {
            for (int y = margin; y < BoardCells.Size - margin; y++) yield return new MatchSquare(x, y);
        }
    }

    // owner の王将（盤の順で最初に見つかったもの。いなければ null）
    public static TPiece FindKing(IBossHost<TPiece> h, PlayerType owner)
    {
        foreach (MatchSquare c in BoardOrder())
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (q != null && h.TypeOf(q) == PieceType.King && h.OwnerOf(q) == owner) return q;
        }
        return null;
    }

    // マスの一覧にいる駒（巨人は何マス重なっても 1 つ。先に出たほうの順）
    static List<TPiece> PiecesIn(IBossHost<TPiece> h, List<MatchSquare> cells)
    {
        List<TPiece> res = new List<TPiece>();
        foreach (MatchSquare c in cells)
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (q != null && !res.Contains(q)) res.Add(q);
        }
        return res;
    }

    static bool IsMinion(IBossHost<TPiece> h, TPiece p) => p != null && PieceRules.IsMinion(h.TypeOf(p));

    // 盤上の手下（現れた順）
    public static List<TPiece> Minions(IBossHost<TPiece> h)
    {
        List<TPiece> res = new List<TPiece>();
        foreach (MatchSquare c in BoardOrder())
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (IsMinion(h, q) && !res.Contains(q)) res.Add(q);
        }
        res.Sort((a, b) => h.GetMinion(a).Serial.CompareTo(h.GetMinion(b).Serial));
        return res;
    }

    internal static int Pick(IBossHost<TPiece> h, int count)
    {
        int i = (int)(h.NextRandom() * count);
        return i < count ? i : count - 1;
    }

    // 攻撃の範囲の候補の重み：1 ＋ 範囲にいるプレイヤーの駒ごとの重み（王将は大きい。巨人は何マス重なっても 1 枚）。
    // 誰もいない候補も 1 なので、ときどき選ばれる（狙いを読み切れないように）
    static int AimWeight(IBossHost<TPiece> h, List<MatchSquare> cells)
    {
        int weight = 1;
        foreach (TPiece q in PiecesIn(h, cells))
        {
            if (h.OwnerOf(q) != PlayerType.Player1) continue;
            weight += h.TypeOf(q) == PieceType.King ? BossAttacks.AimKingWeight : BossAttacks.AimPieceWeight;
        }
        return weight;
    }

    // 候補から 1 つ選ぶ（添字）：範囲（cellsOf）にプレイヤーの駒がいる候補ほど選ばれやすい。
    // 乱数を引くのは 1 回で、どの候補にも駒がいなければ Pick と同じ（どれも同じ確率）
    internal static int PickAimed<T>(IBossHost<TPiece> h, List<T> options, System.Func<T, List<MatchSquare>> cellsOf)
    {
        if (h.OldBossAim) return Pick(h, options.Count);
        List<int> weights = new List<int>(options.Count);
        int total = 0;
        foreach (T o in options)
        {
            int w = AimWeight(h, cellsOf(o));
            weights.Add(w);
            total += w;
        }
        int r = Pick(h, total);
        for (int i = 0; i < weights.Count; i++)
        {
            r -= weights[i];
            if (r < 0) return i;
        }
        return weights.Count - 1;
    }

    // ------------------------------------------------------------
    //  1 tick 進める（Prototype の tickBoss）
    // ------------------------------------------------------------

    public static void Tick(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        if (b == null || !b.active || h.IsOver) return;
        // 月面要塞：階層・ビット・守護プログラムの動きは専用のエンジン（盤上のボスの AI は、そこから TickAi を呼ぶ）
        if (h.Raid != null && h.Raid.moon)
        {
            MoonEngine<TPiece>.Tick(h);
            return;
        }
        // 要塞：ボス（大魔王）が眠っている階層は、番兵と階層の進行だけ（FortressEngine）
        if (b.dormant)
        {
            TickMinions(h);
            if (!h.IsOver) FortressEngine<TPiece>.Tick(h);
            return;
        }
        // ボスの HP が 0 になったあとも手下が残っていると勝てないボス（大将軍）は、手下だけ動き続ける
        if (b.hp <= 0 && !MinionsOutliveBoss(b)) return;
        TickMinions(h);
        TickAi(h);
        SpringTraps(h);
    }

    // ボスが落とし穴のマスに入っていれば、はまる：穴は閉じ、1 ダメージを受けて、しばらく動けない（宙に浮いているボスには効かない）。
    // ボスの駒でない大きなもの（動かないもの）も含めて、毎 tick の終わりに見る（押し出し・引き寄せで入ったときも同じ）
    internal static void SpringTraps(IBossHost<TPiece> h)
    {
        BossState all = h.Boss;
        if (!h.UsesBattleMagicRules || all == null || !all.active || all.dormant || h.IsOver) return;
        ForEachBody(h, () =>
        {
            BossState b = h.Boss;
            if (b.hp <= 0 || b.moon.airborne || b.Def == null || b.Def.Floats) return;
            bool fell = false;
            for (int x = b.x; x < b.x + b.h; x++)
            {
                for (int y = b.y; y < b.y + b.w; y++)
                {
                    if (!In(x, y) || !h.HasTrap(x, y)) continue;
                    h.SpringTrap(x, y);
                    fell = true;
                }
            }
            if (!fell) return;
            DamageBody(h, BossHit.Pitfall, BodyCenter(b));
            if (b.hp > 0) Stun(h, PitfallRules.StuckSec, PitfallRules.StuckText);
        });
    }

    static MatchSquare BodyCenter(BossState b) => new MatchSquare(b.x + b.h / 2, b.y + b.w / 2);

    // 手下が避けるマスか：炎上。今の決まりでは、落とし穴は避けずに踏む
    internal static bool Avoids(IBossHost<TPiece> h, int x, int y) => h.IsHazard(x, y) && !(h.UsesBattleMagicRules && h.HasTrap(x, y));

    // ボスの AI の状態機械を 1 tick 進める
    internal static void TickAi(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        if (b.hp <= 0 || h.IsOver) return;
        if (b.ai.phase == BossAiState.Telegraph) TelegraphTick(h);
        else if (b.ai.phase == BossAiState.Acting) ActingTick(h);
        if (b.hp <= 0 || h.IsOver) return;
        if (h.Now >= b.ai.until) Expire(h);
    }

    // ボスの HP が 0 になっても手下が動き続けるか（勝つのに手下を全部倒す必要があるボス。Prototype の minionsOutliveBoss）
    public static bool MinionsOutliveBoss(BossState b)
    {
        BossDef def = b != null ? b.Def : null;
        return def != null && def.MinionsOutliveBoss;
    }

    // ボスの勝ちの条件で、まだ盤上に残っていてはいけない手下の数（Prototype の remainingRequiredMinions）
    public static int RequiredMinionsLeft(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossDef def = b != null ? b.Def : null;
        if (def == null || !def.MinionsOutliveBoss) return 0;
        int n = 0;
        List<TPiece> seen = new List<TPiece>();
        foreach (MatchSquare c in BoardOrder())
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (q == null || seen.Contains(q)) continue;
            seen.Add(q);
            if (h.OwnerOf(q) == PlayerType.Player2 && def.IsRequiredMinion(h.TypeOf(q))) n++;
        }
        return n;
    }

    // 防壁の後ろの守り（WallRules.IsShielded）：(x, y) のボスの席の駒が、同じ筋で手前にある防壁に守られているか
    public static bool IsShieldedByWall(IBossHost<TPiece> h, int x, int y)
    {
        return WallRules.IsShielded((px, py) =>
        {
            TPiece q = h.PieceAt(px, py);
            return q != null ? h.TypeOf(q) : (PieceType?)null;
        }, x, y);
    }

    // フェーズを変える
    internal static void Enter(IBossHost<TPiece> h, string phase, float sec)
    {
        BossAiState ai = h.Boss.ai;
        ai.phase = phase;
        ai.until = h.Now + Ticks(sec);
        h.Emit(new BossEvent { Type = BossEventType.Phase, Phase = phase, Until = ai.until, Attack = ai.attack });
    }

    static void ClearAttack(BossAiState ai, bool keepAttack)
    {
        if (!keepAttack) ai.attack = "";
        ai.hasCells = false;
        ai.cells = new List<MatchSquare>();
        ClearData(ai);
    }

    static void ClearData(BossAiState ai)
    {
        ai.hasData = false;
        ai.nextAt = -1;
        ai.hasNext = false;
        ai.next = MatchSquare.None;
        ai.aim = default;
        ai.breathHits = new List<BreathHit>();
    }

    // 期限になった
    static void Expire(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossAiState ai = b.ai;
        BossDef def = b.Def;
        switch (ai.phase)
        {
            case BossAiState.Cooldown:
            {
                string id = b.moon.forced.Length > 0 ? b.moon.forced : ChooseAttack(h); // 月面要塞：続けて出すと決まっている技
                b.moon.forced = "";
                BossAttackDef atk = BossAttacks.ById(id);
                if (atk == null) { Enter(h, BossAiState.Cooldown, def != null ? def.CooldownSec : 5f); return; }
                DecideFacing(h);
                ClearData(ai); // 範囲を決めるとき（AttackCells）に、攻撃が途中のデータ（照準）を入れられる
                List<MatchSquare> cells = AttackCells(h, atk);
                ai.attack = id;
                ai.hasCells = cells != null;
                ai.cells = cells ?? new List<MatchSquare>();
                float telegraphSec = def.TelegraphOf(atk, h.OldBossTelegraph); // 難易度で短くなる
                if (!(telegraphSec > 0f))
                {
                    Fire(h); // 予告なし：すぐ始める
                    return;
                }
                Enter(h, BossAiState.Telegraph, telegraphSec);
                h.Emit(new BossEvent
                {
                    Type = BossEventType.Telegraph, Attack = id, Cells = cells != null ? new List<MatchSquare>(cells) : null,
                    Sec = telegraphSec, Until = ai.until, Text = atk.TelegraphText,
                });
                return;
            }
            case BossAiState.Telegraph:
                h.Emit(new BossEvent { Type = BossEventType.TelegraphEnd });
                Fire(h);
                return;
            case BossAiState.Acting:
            {
                BossAttackDef atk = BossAttacks.ById(ai.attack);
                // 続く行動の終わり（暴れ回り：次の 1 歩の表示を消す ／ 守備：構えを解く）
                ClearData(ai);
                if (atk != null && atk.IsBreath) EndBreath(h, atk);
                else if (atk != null && atk.Invulnerable) h.Emit(new BossEvent { Type = BossEventType.GuardEnd, Attack = atk.Id });
                if (atk != null && atk.IsMoon) MoonEngine<TPiece>.EndLasting(h, atk);
                else if (atk == null || !atk.IsBreath && !atk.Invulnerable) h.Emit(new BossEvent { Type = BossEventType.StepWarn, Cells = new List<MatchSquare>(), Sec = 0f });
                ai.last = ai.attack;
                if (atk != null && atk.RestSec > 0f)
                {
                    ClearAttack(ai, true); // 休憩の間は攻撃の Id を残す（Prototype と同じ）
                    Enter(h, BossAiState.Resting, atk.RestSec);
                }
                else
                {
                    ClearAttack(ai, false);
                    Enter(h, BossAiState.Cooldown, CooldownOf(b));
                }
                return;
            }
            default: // Resting・Stunned
                ClearAttack(ai, false);
                Enter(h, BossAiState.Cooldown, def.CooldownSec);
                return;
        }
    }

    // 次の攻撃を選ぶまでの秒数（続けて出す技が決まっていれば、すぐ）
    static float CooldownOf(BossState b) => b.moon.forced.Length > 0 ? 0f : b.Def.CooldownSec;

    // 予告が終わった（予告のない攻撃は選んだ直後）：一発の攻撃は当てて cooldown へ、続く行動は acting へ
    static void Fire(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossAiState ai = b.ai;
        BossAttackDef atk = BossAttacks.ById(ai.attack);
        if (atk.IsLasting)
        {
            float sec = b.Def.DurationOf(atk);
            Enter(h, BossAiState.Acting, sec);
            // 続く行動の始め（暴れ回り：最初の 1 歩を決めて表示する ／ 守備：構える）
            if (atk.IsBreath)
            {
                h.Emit(new BossEvent { Type = BossEventType.BreathStart, Attack = atk.Id, Cells = new List<MatchSquare>(ai.cells), Sec = sec, Until = ai.until });
                HitWalls(h, ai.cells, atk.Id); // 壁に当たるのは、吐き始めの 1 回だけ
                BreathTick(h, atk);
            }
            else if (atk.Invulnerable) h.Emit(new BossEvent { Type = BossEventType.GuardStart, Attack = atk.Id, Sec = sec, Until = ai.until });
            else if (atk.IsMoon) MoonEngine<TPiece>.BeginLasting(h, atk);
            else PlanRampageStep(h, atk);
            return;
        }
        ApplyAttack(h, atk, ai.cells ?? new List<MatchSquare>());
        ai.last = ai.attack;
        ClearAttack(ai, false);
        Enter(h, BossAiState.Cooldown, CooldownOf(b));
    }

    // 次の攻撃を選ぶ：ボスの ChooseAttack があればそれ。なければ重み付きの抽選（NoRepeat の攻撃は前回と同じなら外す）
    public static string ChooseAttack(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossDef def = b.Def;
        if (def.ChooseAttack != null) return def.ChooseAttack(b, h.Now);
        List<BossAttackEntry> list = new List<BossAttackEntry>();
        foreach (BossAttackEntry a in def.Attacks)
        {
            if (a.NoRepeat && a.Id == b.ai.last) continue;
            if (a.NeedsPrey && !HasPrey(h, BossAttacks.ById(a.Id))) continue;
            if (def.IsMoon && !MoonEngine<TPiece>.CanUse(h, a.Id)) continue; // 月面要塞：届く相手がいないときの剣などは選ばない
            list.Add(a);
        }
        if (list.Count == 0) list.AddRange(def.Attacks);
        if (list.Count == 0) return null;
        int total = 0;
        foreach (BossAttackEntry a in list) total += a.Weight;
        double r = h.NextRandom() * total;
        foreach (BossAttackEntry a in list)
        {
            r -= a.Weight;
            if (r < 0) return a.Id;
        }
        return list[list.Count - 1].Id;
    }

    // 今の位置から王将の方を向いて atk を出したら、範囲にプレイヤーの駒がいるか（乱数を引かずに範囲の決まる攻撃だけに使う）
    static bool HasPrey(IBossHost<TPiece> h, BossAttackDef atk)
    {
        if (atk == null) return false;
        DecideFacing(h); // このあと攻撃を選んだときの向きと同じ（同じ tick に選ぶので、向きは変わらない）
        List<MatchSquare> cells = AttackCells(h, atk);
        return cells != null && cells.Exists(c =>
        {
            TPiece q = h.PieceAt(c.x, c.y);
            return q != null && h.OwnerOf(q) == PlayerType.Player1;
        });
    }

    // 攻撃を選んだときの向き：向きを固定するボス（BossDef.HasFixedFacing。動かない・向きを変えないボス）はその向き。それ以外は王将の方
    static void DecideFacing(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossDef def = b.Def;
        if (def != null && def.HasFixedFacing)
        {
            b.facingX = def.FixedFacingX;
            b.facingY = def.FixedFacingY;
            return;
        }
        FaceToward(h, FindKing(h, PlayerType.Player1));
    }

    // 予告の毎 tick：照準が駒を追う攻撃（弓）は、期限の LockSecBefore 秒前まで範囲を直し、そこで固める（Prototype の PHASES.telegraph.onTick）
    static void TelegraphTick(IBossHost<TPiece> h)
    {
        BossAiState ai = h.Boss.ai;
        BossAttackDef atk = BossAttacks.ById(ai.attack);
        if (atk == null || !atk.Retarget || ai.aim.locked) return;
        if (h.Now >= ai.until - Ticks(h.Boss.Def.LockSecOf(atk, h.OldBossTelegraph)))
        {
            ai.aim.locked = true;
            h.Emit(new BossEvent { Type = BossEventType.TelegraphUpdate, Attack = ai.attack, Cells = new List<MatchSquare>(ai.cells), Locked = true });
            return;
        }
        if (!ai.aim.active || !FollowAim(h, ref ai.aim)) return;
        ai.hasCells = true;
        ai.cells = new List<MatchSquare> { ai.aim.Cell };
        h.Emit(new BossEvent { Type = BossEventType.TelegraphUpdate, Attack = ai.attack, Cells = new List<MatchSquare>(ai.cells), Locked = false });
    }

    // ------------------------------------------------------------
    //  照準（Prototype の src/core/boss/aim.js）。乱数は対局の乱数。追っていた駒が消えたら、残っている駒からまた選ぶ
    // ------------------------------------------------------------

    // 照準の候補：盤上のプレイヤーの駒（王将も含む。駒の番号の順）
    public static List<TPiece> AimCandidates(IBossHost<TPiece> h)
    {
        List<TPiece> res = new List<TPiece>();
        foreach (MatchSquare c in BoardOrder())
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (q != null && h.OwnerOf(q) == PlayerType.Player1 && !res.Contains(q)) res.Add(q);
        }
        // 番号の順（同じ番号は盤の順のまま：List.Sort は安定でないので、添字も比べる）
        List<int> order = new List<int>();
        for (int i = 0; i < res.Count; i++) order.Add(i);
        order.Sort((a, c) =>
        {
            int d = h.SerialOf(res[a]).CompareTo(h.SerialOf(res[c]));
            return d != 0 ? d : a.CompareTo(c);
        });
        List<TPiece> sorted = new List<TPiece>(res.Count);
        foreach (int i in order) sorted.Add(res[i]);
        return sorted;
    }

    // 駒を 1 枚ランダムに選ぶ（いなければ null。そのときは乱数を引かない）
    static TPiece PickAimTarget(IBossHost<TPiece> h)
    {
        List<TPiece> list = AimCandidates(h);
        return list.Count > 0 ? list[Pick(h, list.Count)] : null;
    }

    // 新しい照準（駒を 1 枚選んで、その駒のマスを狙う）
    public static AimData CreateAim(IBossHost<TPiece> h)
    {
        TPiece t = PickAimTarget(h);
        AimData aim = new AimData { active = true };
        if (t != null)
        {
            aim.target = h.SerialOf(t);
            aim.hasCell = true;
            aim.x = h.XOf(t);
            aim.y = h.YOf(t);
        }
        return aim;
    }

    // 番号 serial のプレイヤーの駒（盤上にいなければ null）
    internal static TPiece FindBySerial(IBossHost<TPiece> h, int serial)
    {
        if (serial <= 0) return null;
        foreach (MatchSquare c in BoardOrder())
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (q != null && h.SerialOf(q) == serial && h.IsAlive(q)) return q;
        }
        return null;
    }

    // 照準を追わせる（固まっていれば何もしない）。追っていた駒が消えたら選び直す。照準のマスが変わったら true
    public static bool FollowAim(IBossHost<TPiece> h, ref AimData aim)
    {
        if (aim.locked) return false;
        TPiece t = FindBySerial(h, aim.target);
        if (t == null)
        {
            t = PickAimTarget(h);
            aim.target = t != null ? h.SerialOf(t) : 0;
        }
        if (t == null) return false; // 選べる駒がない（照準のマスはそのまま）
        int tx = h.XOf(t), ty = h.YOf(t);
        if (aim.hasCell && aim.x == tx && aim.y == ty) return false;
        aim.hasCell = true;
        aim.x = tx;
        aim.y = ty;
        return true;
    }

    // ボスを王将の方へ向ける：ボスの中心から王将への差の大きい軸（同じなら段の方向）の上下左右。王将がいなければプレイヤー側（Prototype の faceToward）
    public static void FaceToward(IBossHost<TPiece> h, TPiece king)
    {
        BossState b = h.Boss;
        if (king == null)
        {
            b.facingX = -1;
            b.facingY = 0;
            return;
        }
        FaceToward(b, h.XOf(king), h.YOf(king));
    }

    public static void FaceToward(BossState b, int kingX, int kingY)
    {
        // 中心との差を 2 倍して整数で比べる
        int dx = 2 * kingX - (2 * b.x + b.h - 1);   // 段の方向
        int dy = 2 * kingY - (2 * b.y + b.w - 1);   // 筋の方向
        if (System.Math.Abs(dx) >= System.Math.Abs(dy))
        {
            // Prototype は「段の差が 0 以上なら下（プレイヤー側）」：Unity の段は逆向きなので、dx <= 0 がプレイヤー側
            b.facingX = dx > 0 ? 1 : -1;
            b.facingY = 0;
        }
        else
        {
            b.facingX = 0;
            b.facingY = dy < 0 ? -1 : 1;
        }
    }

    // ------------------------------------------------------------
    //  攻撃の範囲（予告を始めるときに確定する。盤の外は切る）
    // ------------------------------------------------------------

    static bool In(int x, int y) => BoardCells.InBounds(x, y);

    // 向き (fx, fy) から見た 前・後ろ・右・左（Prototype の relativeDirs。下向きのボスの右手は盤の左）
    static int[][] RelativeDirs(BossState b)
    {
        int fx = b.facingX, fy = b.facingY;
        return new[]
        {
            new[] { fx, fy },      // 前
            new[] { -fx, -fy },    // 後ろ
            new[] { -fy, fx },     // 右（Prototype の { dx: -dy, dy: dx } を（段, 筋）に直したもの）
            new[] { fy, -fx },     // 左
        };
    }

    // ボスの dir の側に接する 1 列（ボスの辺の長さ ＋ 両端 1 マスずつ。3×3 のボスなら 5 マス）
    static List<MatchSquare> BandCells(BossState b, int[] dir)
    {
        List<MatchSquare> res = new List<MatchSquare>();
        if (dir[0] != 0)
        {
            // 段の方向の側：横の 1 列（筋の小さい方から）
            int x = dir[0] > 0 ? b.x + b.h : b.x - 1;
            for (int y = b.y - 1; y <= b.y + b.w; y++)
            {
                if (In(x, y)) res.Add(new MatchSquare(x, y));
            }
        }
        else
        {
            // 筋の方向の側：縦の 1 列（段の大きい方から）
            int y = dir[1] > 0 ? b.y + b.w : b.y - 1;
            for (int x = b.x + b.h; x >= b.x - 1; x--)
            {
                if (In(x, y)) res.Add(new MatchSquare(x, y));
            }
        }
        return res;
    }

    // 攻撃 atk の範囲（範囲を出さない攻撃は null）
    public static List<MatchSquare> AttackCells(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        switch (atk.Id)
        {
            case "sweep":
            {
                // 側ごとの重み付きの抽選（正面・右・左・裏の順。範囲が 1 マスもない側は外す）。プレイヤーの駒がいる側ほど選ばれやすい（AimWeight を掛ける）
                int[][] dirs = RelativeDirs(b);
                int[] order = { 0, 2, 3, 1 }; // 正面 → 右 → 左 → 裏（Prototype の sides の並び）
                List<List<MatchSquare>> cells = new List<List<MatchSquare>>();
                List<int> weights = new List<int>();
                for (int i = 0; i < order.Length; i++)
                {
                    int w = BossAttacks.SweepSideWeights[i];
                    List<MatchSquare> band = BandCells(b, dirs[order[i]]);
                    if (band.Count == 0 || w <= 0) continue;
                    cells.Add(band);
                    weights.Add(h.OldBossAim ? w : w * AimWeight(h, band));
                }
                if (cells.Count == 0) return new List<MatchSquare>();
                int total = 0;
                foreach (int w in weights) total += w;
                double r = h.NextRandom() * total;
                for (int i = 0; i < cells.Count; i++)
                {
                    r -= weights[i];
                    if (r < 0) return cells[i];
                }
                return cells[cells.Count - 1];
            }
            case "smash":
            {
                List<MatchSquare> res = new List<MatchSquare>();
                for (int k = 0; k < BossAttacks.SmashDepth; k++)
                {
                    int x, y;
                    if (b.facingX != 0)
                    {
                        x = b.facingX > 0 ? b.x + b.h + k : b.x - 1 - k;
                        y = b.y + b.w / 2;
                    }
                    else
                    {
                        // Prototype の y = b.y + floor(h / 2)（上から数えた中央の段）。3×3 なら中央
                        x = b.x + b.h - 1 - b.h / 2;
                        y = b.facingY > 0 ? b.y + b.w + k : b.y - 1 - k;
                    }
                    if (In(x, y)) res.Add(new MatchSquare(x, y));
                }
                return res;
            }
            case "spin":
            {
                int[][] d = RelativeDirs(b);
                List<MatchSquare> res = new List<MatchSquare>();
                foreach (int i in new[] { 0, 1, 2, 3 }) // 正面 → 裏 → 右 → 左（角のマスは先に出たほうを残す）
                {
                    foreach (MatchSquare c in BandCells(b, d[i]))
                    {
                        if (!res.Contains(c)) res.Add(c);
                    }
                }
                return res;
            }
            case "summon":
            {
                List<MatchSquare> res = new List<MatchSquare>();
                foreach (MatchSquare c in BossAttacks.SummonSquares)
                {
                    if (!In(c.x, c.y) || h.IsBlocked(c.x, c.y) || b.Covers(c.x, c.y)) continue;
                    if (IsMinion(h, h.PieceAt(c.x, c.y))) continue;
                    res.Add(c);
                }
                return res;
            }
            case "bow":
            {
                // 弓：駒を 1 枚選んで照準を合わせる（照準は ai.aim に入れ、予告の間その駒を追う）
                b.ai.aim = CreateAim(h);
                List<MatchSquare> res = new List<MatchSquare>();
                if (b.ai.aim.hasCell) res.Add(b.ai.aim.Cell);
                return res;
            }
            case "greatsword":
            {
                // 大剣斬り：正面に接する 横（ボスの幅 ＋ 左右 1 マス）× 奥行き GreatswordDepth マス（手前の列から。各列は Prototype の並び）
                List<MatchSquare> res = new List<MatchSquare>();
                for (int k = 0; k < BossAttacks.GreatswordDepth; k++)
                {
                    if (b.facingX != 0)
                    {
                        int x = b.facingX > 0 ? b.x + b.h + k : b.x - 1 - k;
                        for (int y = b.y - 1; y <= b.y + b.w; y++)
                        {
                            if (In(x, y)) res.Add(new MatchSquare(x, y));
                        }
                    }
                    else
                    {
                        int y = b.facingY > 0 ? b.y + b.w + k : b.y - 1 - k;
                        for (int x = b.x + b.h; x >= b.x - 1; x--)
                        {
                            if (In(x, y)) res.Add(new MatchSquare(x, y));
                        }
                    }
                }
                return res;
            }
            case "deploy":
            {
                // 出陣命令：正面に接する 1 列（盤の端から端まで）
                List<MatchSquare> res = new List<MatchSquare>();
                if (b.facingX != 0)
                {
                    int x = b.facingX > 0 ? b.x + b.h : b.x - 1;
                    for (int y = 0; y < BoardCells.Size; y++)
                    {
                        if (In(x, y)) res.Add(new MatchSquare(x, y));
                    }
                }
                else
                {
                    int y = b.facingY > 0 ? b.y + b.w : b.y - 1;
                    for (int x = BoardCells.Size - 1; x >= 0; x--)
                    {
                        if (In(x, y)) res.Add(new MatchSquare(x, y));
                    }
                }
                return res;
            }
            case "maouStep":
            {
                // 進撃：立てる方向を 1 つ選ぶ（プレイヤーの駒を踏む方向ほど選ばれやすい。行き先は ai.next）。範囲は進んだあとに新しく踏むマス
                List<int[]> ok = new List<int[]>();
                foreach (int[] d in Dirs)
                {
                    if (CanBossStand(h, b.x + d[0], b.y + d[1])) ok.Add(d);
                }
                List<MatchSquare> res = new List<MatchSquare>();
                if (ok.Count == 0) return res;
                int[] dir = ok[PickAimed(h, ok, d => BossCells(b, b.x + d[0], b.y + d[1]))];
                b.ai.hasData = true;
                b.ai.hasNext = true;
                b.ai.next = new MatchSquare(b.x + dir[0], b.y + dir[1]);
                foreach (MatchSquare c in BossCells(b, b.ai.next.x, b.ai.next.y))
                {
                    if (!b.CoversOwn(c.x, c.y)) res.Add(c);
                }
                return res;
            }
            case "maouJump":
            {
                // 跳躍：王将のマスを中心にした着地点（立てなければ、近い順に立てる位置）。範囲は着地点の 3×3（行き先は ai.next）
                List<MatchSquare> res = new List<MatchSquare>();
                MatchSquare? to = JumpTarget(h);
                if (!to.HasValue) return res;
                b.ai.hasData = true;
                b.ai.hasNext = true;
                b.ai.next = to.Value;
                return BossCells(b, to.Value.x, to.Value.y);
            }
            case "maouSlash":
            {
                // 斬り払い：正面に接する 横（ボスの幅）× 縦 1 ／ 正面の中央の筋の 縦 MaouSlashDepth × 横 1（半々）
                bool wide = h.NextRandom() < 0.5;
                List<MatchSquare> res = new List<MatchSquare>();
                if (wide)
                {
                    if (b.facingX != 0)
                    {
                        int x = b.facingX > 0 ? b.x + b.h : b.x - 1;
                        for (int y = b.y; y < b.y + b.w; y++)
                        {
                            if (In(x, y)) res.Add(new MatchSquare(x, y));
                        }
                    }
                    else
                    {
                        int y = b.facingY > 0 ? b.y + b.w : b.y - 1;
                        for (int x = b.x + b.h - 1; x >= b.x; x--)
                        {
                            if (In(x, y)) res.Add(new MatchSquare(x, y));
                        }
                    }
                    return res;
                }
                for (int k = 0; k < BossAttacks.MaouSlashDepth; k++)
                {
                    int x, y;
                    if (b.facingX != 0)
                    {
                        x = b.facingX > 0 ? b.x + b.h + k : b.x - 1 - k;
                        y = b.y + b.w / 2;
                    }
                    else
                    {
                        x = b.x + b.h / 2;
                        y = b.facingY > 0 ? b.y + b.w + k : b.y - 1 - k;
                    }
                    if (In(x, y)) res.Add(new MatchSquare(x, y));
                }
                return res;
            }
            case "hiryuDash":
            {
                // 突進：盤の中の立てる位置（今いるところは除く）から 1 つ（通り道と行き先にプレイヤーの駒がいるほど選ばれやすい。行き先は ai.next）。範囲は行き先までに体が通るマスすべて
                List<MatchSquare> ok = new List<MatchSquare>();
                foreach (MatchSquare c in BoardOrder())
                {
                    if ((c.x != b.x || c.y != b.y) && CanBossStand(h, c.x, c.y)) ok.Add(c);
                }
                if (ok.Count == 0) return new List<MatchSquare>();
                b.ai.hasData = true;
                b.ai.hasNext = true;
                b.ai.next = ok[PickAimed(h, ok, c => DashCells(b, c.x, c.y))];
                return h.DashHitsLandingOnly ? BossCells(b, b.ai.next.x, b.ai.next.y) : DashCells(b, b.ai.next.x, b.ai.next.y);
            }
            case "hiryuBreath":
                return BreathCells(h);
            case "hiryuTail":
            {
                // しっぽ：正面に接する ボスの辺の長さ × 1
                List<MatchSquare> res = new List<MatchSquare>();
                if (b.facingX != 0)
                {
                    int x = b.facingX > 0 ? b.x + b.h : b.x - 1;
                    for (int y = b.y; y < b.y + b.w; y++)
                    {
                        if (In(x, y)) res.Add(new MatchSquare(x, y));
                    }
                }
                else
                {
                    int y = b.facingY > 0 ? b.y + b.w : b.y - 1;
                    for (int x = b.x + b.h - 1; x >= b.x; x--)
                    {
                        if (In(x, y)) res.Add(new MatchSquare(x, y));
                    }
                }
                return res;
            }
            default:
                return atk.IsMoon ? MoonEngine<TPiece>.AttackCells(h, atk) : null; // 暴れ回り・守備：範囲を出さない
        }
    }

    // ------------------------------------------------------------
    //  炎の息（続く行動）
    // ------------------------------------------------------------

    // 炎の息の範囲：飛竜に接する段から、段の方向へ BreathDepth 段・幅 BreathWidth（盤の外は切る）。手前の段から並べる。
    // 段の方向は王将のいる側（王将が飛竜と同じ段にいれば、盤の広い側）。その側にマスがなければ反対側。
    // まっすぐ・斜め左・斜め右のうち、範囲が 1 マス以上あるものから選ぶ（プレイヤーの駒がいる範囲ほど選ばれやすい。対局の乱数）
    static List<MatchSquare> BreathCells(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        int below = b.x, above = BoardCells.Size - (b.x + b.h); // プレイヤー側・奥側に残っている段の数
        TPiece king = FindKing(h, PlayerType.Player1);
        int kx = king != null ? h.XOf(king) : -1;
        int dir = kx < b.x ? -1 : kx >= b.x + b.h ? 1 : below >= above ? -1 : 1;
        List<List<MatchSquare>> plans = BreathPlans(b, dir);
        if (plans.Count == 0) plans = BreathPlans(b, -dir);
        return plans.Count > 0 ? plans[PickAimed(h, plans, p => p)] : new List<MatchSquare>();
    }

    // 段の方向 dir へ吐くときの範囲の候補（まっすぐ・筋の小さい方へ斜め・大きい方へ斜め）
    static List<List<MatchSquare>> BreathPlans(BossState b, int dir)
    {
        List<List<MatchSquare>> res = new List<List<MatchSquare>>();
        int left = b.y + (b.w - BossAttacks.BreathWidth) / 2;
        foreach (int slant in new[] { 0, -1, 1 })
        {
            List<MatchSquare> cells = new List<MatchSquare>();
            for (int k = 1; k <= BossAttacks.BreathDepth; k++)
            {
                int x = dir > 0 ? b.x + b.h - 1 + k : b.x - k;
                for (int i = 0; i < BossAttacks.BreathWidth; i++)
                {
                    int y = left + slant * k + i;
                    if (In(x, y)) cells.Add(new MatchSquare(x, y));
                }
            }
            if (cells.Count > 0) res.Add(cells);
        }
        return res;
    }

    // 吐いている間の毎 tick：範囲にいる駒すべてに当てる。残った駒（盾が割れた・王将・巨人）には BreathHitSec 秒たつまで当てない
    static void BreathTick(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossAiState ai = h.Boss.ai;
        ai.breathHits.RemoveAll(r => r.until <= h.Now);
        foreach (TPiece q in PiecesIn(h, ai.cells))
        {
            if (!h.IsAlive(q) || IsMinion(h, q)) continue; // 前の駒の火薬の爆発で消えた
            int serial = h.SerialOf(q);
            if (ai.breathHits.Exists(r => r.serial == serial)) continue;
            ai.breathHits.Add(new BreathHit { serial = serial, until = h.Now + Ticks(BossAttacks.BreathHitSec) });
            string result = HitPiece(h, q, atk.Id);
            // 天空要塞のめった斬り：防げなかった駒は、翼を失う
            if (atk.StripsWing && (result == BossEvent.King || result == BossEvent.Endured)) MoonEngine<TPiece>.StripWing(h, q);
            if (h.Boss.hp <= 0) return; // 火薬の爆発でボスが倒れた
        }
    }

    // 吐き終わった：範囲のマス（空を除く）を、吐いた時間と同じだけ炎上させる（その場にいる駒には影響せず、あとから入った駒が消失する）
    static void EndBreath(IBossHost<TPiece> h, BossAttackDef atk)
    {
        float sec = h.Boss.Def.DurationOf(atk);
        List<MatchSquare> lit = new List<MatchSquare>();
        if (atk.NoEmbers) sec = 0f; // 月王のレーザー：炎上しない
        else
        foreach (MatchSquare c in h.Boss.ai.cells)
        {
            if (h.Ignite(c.x, c.y, Ticks(sec))) lit.Add(c);
        }
        h.Emit(new BossEvent { Type = BossEventType.BreathEnd, Attack = atk.Id, Cells = lit, Sec = sec });
    }

    // 跳躍の着地点（ボスの (x, y)）：王将のマスを中心にした位置（盤に収める）。立てなければ、そこから近い順に立てる位置。どこにも立てなければ null
    static MatchSquare? JumpTarget(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        TPiece king = FindKing(h, PlayerType.Player1);
        int kx = king != null ? h.XOf(king) : b.x + b.h / 2;
        int ky = king != null ? h.YOf(king) : b.y + b.w / 2;
        int cx = System.Math.Max(0, System.Math.Min(BoardCells.Size - b.h, kx - b.h / 2));
        int cy = System.Math.Max(0, System.Math.Min(BoardCells.Size - b.w, ky - b.w / 2));
        MatchSquare? best = null;
        int bestD = int.MaxValue;
        for (int x = 0; x + b.h <= BoardCells.Size; x++)
        {
            for (int y = 0; y + b.w <= BoardCells.Size; y++)
            {
                if (!CanBossStand(h, x, y)) continue;
                int d = ShoveDistance(x, y, cx, cy);
                if (d < bestD)
                {
                    bestD = d;
                    best = new MatchSquare(x, y);
                }
            }
        }
        return best;
    }

    // 一発の攻撃を当てる
    static void ApplyAttack(IBossHost<TPiece> h, BossAttackDef atk, List<MatchSquare> cells)
    {
        BossAiState ai = h.Boss.ai;
        if (atk.IsMoon)
        {
            MoonEngine<TPiece>.Apply(h, atk, cells);
            return;
        }
        if (atk.Id == "maouStep")
        {
            // 進撃：予告で選んだ方向へ 1 マス（その間に立てなくなっていたら動かない）
            if (ai.hasNext) MoveBoss(h, ai.next.x - h.Boss.x, ai.next.y - h.Boss.y, atk.Id);
            return;
        }
        if (atk.Id == "maouJump")
        {
            if (ai.hasNext) JumpBoss(h, ai.next.x, ai.next.y, atk.Id);
            return;
        }
        if (atk.Id == "hiryuDash")
        {
            // 突進：予告した範囲（通り道と行き先）に当てて移る。予告の間にブラックホールで引き寄せられていても、範囲は予告のまま
            if (ai.hasNext) JumpBoss(h, ai.next.x, ai.next.y, atk.Id, cells);
            return;
        }
        if (atk.Id == "deploy")
        {
            // 出陣命令：駒に攻撃は当てない。列の空いたマス（駒・ボス・破壊マス・壁がない）に兵を置く
            List<MatchSquare> spawned = new List<MatchSquare>();
            foreach (MatchSquare c in cells)
            {
                if (h.PieceAt(c.x, c.y) != null || h.IsBlocked(c.x, c.y) || h.Boss.Covers(c.x, c.y)) continue;
                if (Spawn(h, BossAttacks.DeployPiece, c.x, c.y, atk.Id) != null) spawned.Add(c);
            }
            h.Emit(new BossEvent { Type = BossEventType.Deployed, Attack = atk.Id, Cells = spawned });
            return;
        }
        HitCells(h, cells, atk.Id);
        if (atk.Id != "summon") return;

        // 小赤鬼号令：呼び出すマスにいた駒は攻撃を受けた。空いたマスに呼び出す（盾・王将で残ったマスには出さない。盤上は SummonMax 体まで）
        int room = BossAttacks.SummonMax;
        foreach (TPiece m in Minions(h))
        {
            if (h.TypeOf(m) == BossAttacks.SummonPiece) room--;
        }
        BossState b = h.Boss;
        foreach (MatchSquare c in cells)
        {
            if (room <= 0) break;
            if (h.PieceAt(c.x, c.y) != null || h.IsBlocked(c.x, c.y) || b.Covers(c.x, c.y)) continue;
            Spawn(h, BossAttacks.SummonPiece, c.x, c.y, atk.Id);
            room--;
        }
    }

    // マスの一覧にある魔法「壁」を 1 回ずつ攻撃する（討伐任務のボスの攻撃も、壁の耐久を減らす）
    static void HitWalls(IBossHost<TPiece> h, List<MatchSquare> cells, string attack)
    {
        foreach (MatchSquare c in cells)
        {
            if (h.CanHitWall(c.x, c.y)) h.HitWallCell(c.x, c.y, AttackName(attack));
        }
    }

    // マスの一覧にいる駒すべて（ボスの手下は除く）にボスの攻撃を当てる（Prototype の ctx.hitCells）。当たった駒の数。
    // spared には当てない（同じ攻撃をもう受けた駒。なければ null）。striker は攻撃した手下（カウンターの反撃の相手。ボス本体なら null）
    public static int HitCells(IBossHost<TPiece> h, List<MatchSquare> cells, string attack, TPiece spared = null, TPiece striker = null)
    {
        List<TPiece> hits = new List<TPiece>();
        foreach (MatchSquare c in cells)
        {
            TPiece q = h.PieceAt(c.x, c.y);
            if (q == null || q == spared || IsMinion(h, q) || hits.Contains(q)) continue; // 巨人は何マス重なっても 1 回
            hits.Add(q);
            HitPiece(h, q, attack, null, striker);
        }
        HitWalls(h, cells, attack);
        h.Emit(new BossEvent { Type = BossEventType.Attack, Attack = attack, Cells = new List<MatchSquare>(cells), Hits = hits.Count });
        return hits.Count;
    }

    // ------------------------------------------------------------
    //  ボスの攻撃が駒に当たった（Prototype の effects.js の hitPiece）
    // ------------------------------------------------------------

    // 火薬は爆発（ボスにも当たる）。盾があれば盾が割れて残る。王将は被弾の数が増える（Raid.kingHits）。巨人は HP -1。
    // それ以外は「撃破」：盤から消え、持ち主が駒の価値ぶんのエナジーを得る（誰の持ち駒にもならない）。アンデッドは成仏。
    // 無敵の駒には効かない（王将の被弾も増えず、盾も割れない）。攻撃したのが手下（minion）なら、その手下に返る。ボス本体には返らない
    // カウンター状態の駒にも効かない。近くからの攻撃なら、攻撃した手下（minion・striker）か、いなければボスに反撃する
    // 戻り値：結果（BossEvent.Guarded など。盤上にいなければ null）
    public static string HitPiece(IBossHost<TPiece> h, TPiece q, string attack, TPiece minion = null, TPiece striker = null)
    {
        if (q == null || !h.IsAlive(q)) return null;
        PieceType type = h.TypeOf(q);
        RaidState raid = h.Raid;
        string result;
        if (PieceRules.IsExplosive(type)) result = BossEvent.Exploded;
        else if (h.IsInvincible(q)) result = BossEvent.Invincible;
        else if (h.IsCountering(q) && !BossAttacks.IsSelfInflicted(attack)) result = BossEvent.Countered; // 炎上・踏んだ火薬は攻撃ではないので、受ける
        else if (h.HasShield(q) && !BossAttacks.IsSelfInflicted(attack)) result = BossEvent.Guarded; // 炎上・踏んだ火薬は盾では防げない
        else if (PieceRules.IsGiant(type)) result = h.HpOf(q) > 1 ? BossEvent.Endured : BossEvent.Smashed;
        else if (type == PieceType.King && raid != null && raid.active) result = BossEvent.King;
        else result = BossEvent.Smashed;
        h.Emit(new BossEvent { Type = BossEventType.HitPiece, Piece = q, At = new MatchSquare(h.XOf(q), h.YOf(q)), Attack = attack, Result = result });

        if (result == BossEvent.Exploded) { h.Explode(q); return result; }
        if (result == BossEvent.Invincible)
        {
            if (minion != null) h.ReflectTo(minion, q);
            return result;
        }
        if (result == BossEvent.Countered)
        {
            TPiece by = minion != null ? minion : striker;
            bool back = CounterRules.CanStrikeBack(attack, minion != null);
            h.CounterTo(back ? by : null, q);
            if (back && by == null && h.Boss != null) DamageBody(h, BossHit.Counter, BodyCenter(h.Boss));
            return result;
        }
        if (result == BossEvent.Guarded) { h.BreakShield(q); return result; }
        if (result == BossEvent.King)
        {
            raid.kingHits++;
            BossDef def = h.Boss != null ? h.Boss.Def : null;
            h.Emit(new BossEvent { Type = BossEventType.KingHit, Piece = q, At = new MatchSquare(h.XOf(q), h.YOf(q)), Attack = attack, Hits = raid.kingHits, Max = def != null ? def.KingMaxHits : 3 });
            return result;
        }
        if (h.IsUndead(q)) { h.VanishUndead(q); return result; }
        if (PieceRules.IsGiant(type))
        {
            if (h.DamageGiant(q, AttackName(attack))) h.Smash(q); // 巨人：1 回の攻撃（HP が 0 になったら撃破）
            return result;
        }
        h.Smash(q);
        return result;
    }

    // 討伐任務の王将 q が炎上マスに入った：消失せず、HP が 1 減る（盾では防げず、盾は割れずに残る。無敵なら受けない）。
    // fromFire：炎上マスから隣の炎上マスへ動いた（すでに炎の中にいるので、受けない。炎の弾の真ん中からも歩いて出られる）
    public static void BurnKing(IBossHost<TPiece> h, TPiece q, bool fromFire)
    {
        if (!fromFire) HitPiece(h, q, BossAttacks.BurnId);
    }

    // 討伐任務の王将 q が自分から火薬のマスに入って爆発させた：消失せず、HP が 1 減る（盾では防げず、盾は割れずに残る。無敵なら受けない）。
    // ほかの駒が踏んだ・狙撃などで起きた爆発に巻き込まれただけなら呼ばない（今までどおり無傷）
    public static void BlastKing(IBossHost<TPiece> h, TPiece q)
    {
        HitPiece(h, q, BossAttacks.BlastId);
    }

    // 攻撃の名前（ボスの攻撃は BossAttacks、手下の攻撃は MinionRules。なければ「ボスの攻撃」）
    public static string AttackName(string attack)
    {
        return MinionRules.AttackName(attack) ?? BossAttacks.NameOf(attack);
    }

    // ------------------------------------------------------------
    //  暴れ回り（続く行動）
    // ------------------------------------------------------------

    // ボスが (x, y) に立てるか：盤内で、破壊マス・壁のマスがない（巨天使は、ほかの巨天使とも重ならない）
    public static bool CanBossStand(IBossHost<TPiece> h, int x, int y)
    {
        BossState b = h.Boss;
        if (b == null || !b.active) return false;
        for (int cx = x; cx < x + b.h; cx++)
        {
            for (int cy = y; cy < y + b.w; cy++)
            {
                if (!In(cx, cy) || h.IsBlocked(cx, cy) || b.CoversOther(cx, cy)) return false;
            }
        }
        return true;
    }

    // 次の 1 歩を決めて表示する（プレイヤーの駒を踏む方向ほど選ばれやすい。行ける方向がなければ、その場にとどまる）
    static void PlanRampageStep(IBossHost<TPiece> h, BossAttackDef atk)
    {
        BossState b = h.Boss;
        BossAiState ai = b.ai;
        List<int[]> ok = new List<int[]>();
        foreach (int[] d in Dirs)
        {
            if (CanBossStand(h, b.x + d[0], b.y + d[1])) ok.Add(d);
        }
        int[] dir = ok.Count > 0 ? ok[PickAimed(h, ok, d => BossCells(b, b.x + d[0], b.y + d[1]))] : null;
        ai.hasData = true;
        ai.nextAt = h.Now + Ticks(atk.StepSec);
        ai.hasNext = dir != null;
        ai.next = dir != null ? new MatchSquare(b.x + dir[0], b.y + dir[1]) : MatchSquare.None;
        h.Emit(new BossEvent
        {
            Type = BossEventType.StepWarn, Sec = atk.StepSec, HasTo = ai.hasNext, To = ai.next,
            Cells = ai.hasNext ? BossCells(b, ai.next.x, ai.next.y) : new List<MatchSquare>(),
        });
    }

    // 続く行動の毎 tick（暴れ回り：時刻になったら 1 歩動き、次の 1 歩を決める）
    static void ActingTick(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        BossAiState ai = b.ai;
        BossAttackDef atk = BossAttacks.ById(ai.attack);
        if (atk == null || atk.Invulnerable) return; // 守備：毎 tick の処理はない
        if (atk.IsBreath)
        {
            if (h.Now < ai.until) BreathTick(h, atk);
            return;
        }
        if (atk.IsMoon)
        {
            MoonEngine<TPiece>.LastingTick(h, atk);
            return;
        }
        if (!ai.hasData || ai.nextAt < 0 || h.Now < ai.nextAt) return;
        if (ai.hasNext && CanBossStand(h, ai.next.x, ai.next.y)) MoveBoss(h, ai.next.x - b.x, ai.next.y - b.y, atk.Id);
        if (h.Now + Ticks(atk.StepSec) <= ai.until) PlanRampageStep(h, atk);
        else
        {
            // 最後の 1 歩のあとは動かない
            ai.hasData = true;
            ai.nextAt = -1;
            ai.hasNext = false;
            ai.next = MatchSquare.None;
        }
    }

    // ボスを (dx, dy) 動かす（Prototype の moveBoss）。新しい範囲にいる駒は踏まれる（攻撃を受けたのと同じ）。
    // 生き残った駒（盾・王将）とボスの手下は移動方向へ押し出す（塞がっていれば、いちばん近い空きマス）
    public static bool MoveBoss(IBossHost<TPiece> h, int dx, int dy, string attack)
    {
        BossState b = h.Boss;
        if (b == null || !b.active || (dx == 0 && dy == 0) || !CanBossStand(h, b.x + dx, b.y + dy)) return false;
        MatchSquare from = new MatchSquare(b.x, b.y);
        b.x += dx;
        b.y += dy;
        h.Emit(new BossEvent { Type = BossEventType.Step, From = from, To = new MatchSquare(b.x, b.y), Attack = attack });
        List<TPiece> trampled = PiecesIn(h, BossCells(b)); // 巨人は 1 回だけ踏まれる
        foreach (TPiece q in trampled)
        {
            if (!IsMinion(h, q)) HitPiece(h, q, attack); // 手下は踏まれず、押し出されるだけ
        }
        foreach (TPiece q in trampled)
        {
            if (h.IsAlive(q) && OverlapsBoss(h, q)) Shove(h, q, System.Math.Sign(dx), System.Math.Sign(dy)); // 引き寄せられたあとの 1 歩は 2 マス以上動くことがある
        }
        return true;
    }

    // ボスを (x, y) へ跳ばして着地させる（跳躍）。着地点にいる駒は踏まれる（攻撃を受けたのと同じ）。生き残った駒（盾・王将）とボスの手下は、
    // ボスの中心から離れる向きへはじき飛ばす（ノックバック。塞がっていれば、いちばん近い空きマス）。着地点に立てなければ跳ばない。
    // cells：当てる範囲（飛竜の突進：着地点と通り道。壁にも当たる）。null なら着地点だけ。通り道で生き残った駒は、範囲の外へはじき飛ばす（KnockAside）
    public static bool JumpBoss(IBossHost<TPiece> h, int x, int y, string attack, List<MatchSquare> cells = null)
    {
        BossState b = h.Boss;
        if (b == null || !b.active || !CanBossStand(h, x, y)) return false;
        MatchSquare from = new MatchSquare(b.x, b.y);
        b.x = x;
        b.y = y;
        h.Emit(new BossEvent
        {
            Type = BossEventType.Step, From = from, To = new MatchSquare(b.x, b.y), Attack = attack,
            Cells = cells != null ? new List<MatchSquare>(cells) : null,
        });
        List<TPiece> trampled = PiecesIn(h, cells ?? BossCells(b)); // 巨人は何マス重なっても 1 回
        foreach (TPiece q in trampled)
        {
            if (!IsMinion(h, q)) HitPiece(h, q, attack);
        }
        if (cells != null) HitWalls(h, cells, attack);
        List<TPiece> shoved = new List<TPiece>();
        foreach (TPiece q in trampled)
        {
            if (!h.IsAlive(q) || !OverlapsBoss(h, q)) continue;
            shoved.Add(q);
            // ボスの中心から駒への向き（中心のマスにいた駒は、プレイヤー側へ）
            int dx = 2 * h.XOf(q) - (2 * b.x + b.h - 1);
            int dy = 2 * h.YOf(q) - (2 * b.y + b.w - 1);
            int sx = System.Math.Sign(dx), sy = System.Math.Sign(dy);
            if (sx == 0 && sy == 0) sx = -1;
            Shove(h, q, sx, sy);
        }
        if (cells == null) return true;
        // 通り道の駒は、着地点の駒の行き先が決まってから動かす（着地点の駒は必ずどかすので、先に空きマスを使う）
        foreach (TPiece q in trampled)
        {
            if (h.IsAlive(q) && !IsMinion(h, q) && !shoved.Contains(q)) KnockAside(h, q, from, cells);
        }
        return true;
    }

    // 突進（from から今のボスの位置まで。範囲は path）の通り道で生き残った駒 q を、進む向きに直角な横（駒のいる側）へ、範囲の外まではじき飛ばす。
    // ちょうど中央の線にいた駒は、近く出られる側へ。塞がっていれば、範囲の外でいちばん近い空きマス → 範囲の中の空きマス → なければその場に残る。
    // ボスの下にはいないので、炎上・落とし穴のマスへは飛ばさない
    static void KnockAside(IBossHost<TPiece> h, TPiece q, MatchSquare from, List<MatchSquare> path)
    {
        BossState b = h.Boss;
        int vx = b.x - from.x, vy = b.y - from.y;
        int qx = h.XOf(q), qy = h.YOf(q);
        // 進む向きの線のどちら側にいるか（外積の符号。中心どうしの差を 2 倍して整数で比べる）
        int side = System.Math.Sign(vx * (2 * qy - (2 * from.y + b.w - 1)) - vy * (2 * qx - (2 * from.x + b.h - 1)));
        MatchSquare? to = null;
        int bestD = int.MaxValue;
        foreach (int s in side != 0 ? new[] { side } : new[] { 1, -1 })
        {
            MatchSquare? c = KnockTarget(h, q, -vy * s, vx * s, path);
            if (!c.HasValue) continue;
            int d = ShoveDistance(c.Value.x, c.Value.y, qx, qy);
            if (d >= bestD) continue;
            bestD = d;
            to = c;
        }
        foreach (List<MatchSquare> avoid in new[] { path, null })
        {
            if (to.HasValue) break;
            foreach (MatchSquare c in BoardOrder(PieceRules.IsGiant(h.TypeOf(q)) ? 1 : 0))
            {
                int d = ShoveDistance(c.x, c.y, qx, qy);
                if (d == 0 || d >= bestD || !CanKnockTo(h, q, c.x, c.y, avoid)) continue;
                bestD = d;
                to = c;
            }
        }
        if (!to.HasValue) return;
        h.Emit(new BossEvent { Type = BossEventType.Shove, Piece = q, From = new MatchSquare(qx, qy), To = to.Value });
        h.Relocate(q, to.Value.x, to.Value.y);
    }

    // 駒 q を (px, py) の向き（8 方向に丸める）へ飛ばしたとき、範囲 path を出て最初のマス。そこに入れなければ null
    static MatchSquare? KnockTarget(IBossHost<TPiece> h, TPiece q, int px, int py, List<MatchSquare> path)
    {
        int ax = System.Math.Abs(px), ay = System.Math.Abs(py);
        int dx = 2 * ax >= ay ? System.Math.Sign(px) : 0, dy = 2 * ay >= ax ? System.Math.Sign(py) : 0;
        for (int k = 1; k < BoardCells.Size; k++)
        {
            int x = h.XOf(q) + dx * k, y = h.YOf(q) + dy * k;
            if (!In(x, y)) return null;
            if (Footprint(h, q, x, y).Exists(c => path.Contains(c))) continue;
            return CanKnockTo(h, q, x, y, path) ? new MatchSquare(x, y) : (MatchSquare?)null;
        }
        return null;
    }

    // 駒 q を (x, y) へはじき飛ばせるか（空いた通常のマス。avoid があれば、その範囲にかからないこと）
    static bool CanKnockTo(IBossHost<TPiece> h, TPiece q, int x, int y, List<MatchSquare> avoid)
    {
        if (!(PieceRules.IsGiant(h.TypeOf(q)) ? GiantFits(h, q, x, y, true) : IsFree(h, q, x, y, true))) return false;
        return avoid == null || !Footprint(h, q, x, y).Exists(c => avoid.Contains(c));
    }

    // ------------------------------------------------------------
    //  ブラックホール（超常魔法。対局は GameSystem.BlackHole.cs、シミュレーションは BoardSimulator.Skills.cs から毎 tick 呼ぶ。Unity 版だけの魔法）
    // ------------------------------------------------------------

    // 開いているブラックホールの、ボスの分の 1 tick（駒・壁を飲み込むのは呼ぶ側）。ボスの AI より先に呼ぶ。
    //  ・ボスが 5×5 に触れたら捕らえる（caught）。捕らえたら、技で遠くへ動いても消えるまで中心へ引き寄せ続ける
    //  ・BlackHoleHitSec ごとに、5×5 に重なっていればダメージを与えて、中心へ 1 歩引き寄せる。守備の間はダメージを受けない（引き寄せられはする）
    //  ・ボスの技は止めない：進撃・跳躍・突進などは予告した範囲へ動いて攻撃し、そのあとまた引き寄せられる
    //  ・巨天使は 1 体ずつ。5×5 に重なっている間だけ引き寄せる（全員を捕らえ続けることはない）
    public static void BlackHoleTick(IBossHost<TPiece> h, BlackHoleField hole)
    {
        if (h.Boss != null && h.Boss.active) ForEachBody(h, () => BlackHoleBody(h, hole));
    }

    static void BlackHoleBody(IBossHost<TPiece> h, BlackHoleField hole)
    {
        BossState b = h.Boss;
        if (b == null || !b.active || b.dormant || b.hp <= 0 || h.IsOver || b.moon.airborne) return;
        bool inside = OverlapsBlackHole(b, hole);
        if (inside) hole.caught = true;
        if (!(b.moon.bodyNo > 0 ? inside : hole.caught) || (h.Now - hole.since) % Ticks(MatchConfig.BlackHoleHitSec) != 0) return;
        if (inside && !IsInvulnerable(b)) Damage(h, BossHit.OfMagic(RaidRules.BlackHoleId), new MatchSquare(b.x + b.h / 2, b.y + b.w / 2));
        if (b.hp > 0 && !h.IsOver && !(b.Def != null && b.Def.Anchored)) DragBoss(h, hole.x, hole.y);
    }

    static bool OverlapsBlackHole(BossState b, BlackHoleField hole)
    {
        int r = MatchConfig.BlackHoleRadius;
        return b.x <= hole.x + r && b.x + b.h - 1 >= hole.x - r && b.y <= hole.y + r && b.y + b.w - 1 >= hole.y - r;
    }

    // ボスの中心を (cx, cy) へ 1 歩引き寄せる（盤からはみ出さない位置まで）。動いたら true。
    // 今より近くて立てる位置のうち、いちばん手前へ動く（破壊マス・壁に阻まれたら、その先の立てる位置へ飛び越える）。
    // 攻撃ではないので、行き先の駒は傷つかずに押し出される
    public static bool DragBoss(IBossHost<TPiece> h, int cx, int cy)
    {
        BossState b = h.Boss;
        if (b == null || !b.active) return false;
        int tx = System.Math.Max(0, System.Math.Min(BoardCells.Size - b.h, cx - b.h / 2));
        int ty = System.Math.Max(0, System.Math.Min(BoardCells.Size - b.w, cy - b.w / 2));
        int now = ShoveDistance(b.x, b.y, tx, ty);
        MatchSquare? best = null;
        int bestStep = int.MaxValue, bestLeft = int.MaxValue;
        foreach (MatchSquare c in BoardOrder())
        {
            int left = ShoveDistance(c.x, c.y, tx, ty);
            if (left >= now || !CanBossStand(h, c.x, c.y)) continue;
            int step = System.Math.Max(System.Math.Abs(c.x - b.x), System.Math.Abs(c.y - b.y));
            if (step > bestStep || (step == bestStep && left >= bestLeft)) continue;
            bestStep = step;
            bestLeft = left;
            best = c;
        }
        if (!best.HasValue) return false;

        MatchSquare from = new MatchSquare(b.x, b.y);
        b.x = best.Value.x;
        b.y = best.Value.y;
        h.Emit(new BossEvent { Type = BossEventType.Dragged, From = from, To = best.Value });
        foreach (TPiece q in PiecesIn(h, BossCells(b)))
        {
            if (h.IsAlive(q) && OverlapsBoss(h, q)) Shove(h, q, System.Math.Sign(b.x - from.x), System.Math.Sign(b.y - from.y));
        }
        return true;
    }

    static List<MatchSquare> Footprint(IBossHost<TPiece> h, TPiece q, int x, int y)
    {
        return PieceRules.IsGiant(h.TypeOf(q)) ? GiantRules.Cells(x, y) : new List<MatchSquare> { new MatchSquare(x, y) };
    }

    static bool OverlapsBoss(IBossHost<TPiece> h, TPiece q)
    {
        foreach (MatchSquare c in Footprint(h, q, h.XOf(q), h.YOf(q)))
        {
            if (h.Boss.Covers(c.x, c.y)) return true;
        }
        return false;
    }

    // 駒 q にとって (x, y) が入れない空か（翼状態の駒は入れる）
    static bool IsSkyFor(IBossHost<TPiece> h, TPiece q, int x, int y) => h.Boss.IsSky(x, y) && !h.HasWing(q);

    // 駒 q の押し出し先になる空きマスか（駒・ボス・破壊マス・壁がない。翼のない駒は空にも出さない）。safe なら炎上・落とし穴も避ける
    internal static bool IsFree(IBossHost<TPiece> h, TPiece q, int x, int y, bool safe)
    {
        if (!In(x, y) || h.IsBlocked(x, y) || h.PieceAt(x, y) != null || h.Boss.Covers(x, y) || IsSkyFor(h, q, x, y) || h.Boss.IsIced(x, y)) return false;
        return !safe || h.IsPlainCell(x, y);
    }

    // 巨人 q が中央のマス (x, y) に立てるか：占めるマスが全部、空き（q 自身は除く）・ボスでない・破壊マス・壁のマスでない
    internal static bool GiantFits(IBossHost<TPiece> h, TPiece q, int x, int y, bool safe)
    {
        foreach (MatchSquare c in GiantRules.Cells(x, y))
        {
            if (!In(c.x, c.y) || h.IsBlocked(c.x, c.y) || h.Boss.Covers(c.x, c.y) || IsSkyFor(h, q, c.x, c.y) || h.Boss.IsIced(c.x, c.y)) return false;
            TPiece o = h.PieceAt(c.x, c.y);
            if (o != null && o != q) return false;
            if (safe && !h.IsPlainCell(c.x, c.y)) return false;
        }
        return true;
    }

    internal static int ShoveDistance(int x, int y, int qx, int qy)
    {
        int ax = System.Math.Abs(x - qx), ay = System.Math.Abs(y - qy);
        return System.Math.Max(ax, ay) * 100 + ax + ay;
    }

    // 踏まれて生き残った駒 q を、ボスの外へ押し出す（移動方向 → なければいちばん近い空きマス。Prototype の shove・shoveGiant）
    public static void Shove(IBossHost<TPiece> h, TPiece q, int dx, int dy)
    {
        int qx = h.XOf(q), qy = h.YOf(q);
        bool giant = PieceRules.IsGiant(h.TypeOf(q));
        MatchSquare? to = null;
        if (giant)
        {
            for (int k = 1; k <= 4 && !to.HasValue; k++)
            {
                if (GiantFits(h, q, qx + dx * k, qy + dy * k, true)) to = new MatchSquare(qx + dx * k, qy + dy * k);
            }
        }
        else
        {
            for (int k = 1; k <= 3 && !to.HasValue; k++)
            {
                int x = qx + dx * k, y = qy + dy * k;
                if (!In(x, y)) break;
                if (h.Boss.Covers(x, y)) continue;
                if (IsFree(h, q, x, y, true)) to = new MatchSquare(x, y);
                break;
            }
        }
        foreach (bool safe in new[] { true, false })
        {
            if (to.HasValue) break;
            int bestD = int.MaxValue;
            foreach (MatchSquare c in BoardOrder(giant ? 1 : 0))
            {
                if (giant ? !GiantFits(h, q, c.x, c.y, safe) : !IsFree(h, q, c.x, c.y, safe)) continue;
                int d = ShoveDistance(c.x, c.y, qx, qy);
                if (d < bestD)
                {
                    bestD = d;
                    to = c;
                }
            }
        }
        if (!to.HasValue)
        {
            if (!h.IsInvincible(q)) h.Destroy(q); // 盤が埋まっていて押し出せない（実際には起こらない）
            return;
        }
        h.Emit(new BossEvent { Type = BossEventType.Shove, Piece = q, From = new MatchSquare(qx, qy), To = to.Value });
        h.Relocate(q, to.Value.x, to.Value.y);
    }

    // ------------------------------------------------------------
    //  手下（ボスの席の駒。Prototype の minions.js）。動き方は MinionRules.PatternOf
    // ------------------------------------------------------------

    // ボスの席の駒を (x, y) に置く（通知なし。討伐任務の初期配置・呼び出しの共通部分。Prototype の placeMinion）。動き方ごとの状態を作る：
    // 一定の間隔で動く手下の最初の 1 歩は StepSec 秒後。軍銃兵は置いたときに照準を選ぶ（対局の乱数）。防壁は番号だけ
    public static TPiece PlaceMinion(IBossHost<TPiece> h, PieceType type, int x, int y)
    {
        TPiece q = h.SpawnMinion(type, x, y);
        if (q == null) return null;
        RaidState raid = h.Raid;
        MinionData d = new MinionData { Serial = raid != null ? raid.minionSerial++ : 0 };
        switch (MinionRules.PatternOf(type))
        {
            case MinionPattern.Chase:
            case MinionPattern.Cross:
            case MinionPattern.Forward:
                d.Active = true;
                d.Next = h.Now + Ticks(MinionRules.StepSec);
                break;
            case MinionPattern.Gunner:
                d.Gunner = true;
                d.GunNext = h.Now + Ticks(MinionRules.GunnerOffsetSec + MinionRules.GunnerIntervalSec);
                d.Aim = CreateAim(h);
                break;
        }
        h.SetMinion(q, d);
        return q;
    }

    // 手下を (x, y) に呼び出す（通知つき。小赤鬼号令・出陣命令）
    public static TPiece Spawn(IBossHost<TPiece> h, PieceType type, int x, int y, string attack = null)
    {
        TPiece q = PlaceMinion(h, type, x, y);
        if (q == null) return null;
        h.Emit(new BossEvent { Type = BossEventType.MinionSpawned, Piece = q, At = new MatchSquare(x, y), Attack = attack });
        return q;
    }

    // ボスの定義の初期配置の駒（陣）を置く（討伐任務の準備。定義の順：乱数を引く順になる）
    public static void PlaceEnemies(IBossHost<TPiece> h, BossDef def)
    {
        if (def == null || def.Enemies == null) return;
        foreach (BossEnemy e in def.Enemies) PlaceMinion(h, e.Type, e.X, e.Y);
    }

    // 手下が動いている途中で止めるか（勝敗がついた・ボスが倒れた。ボスが倒れても手下が残っていると勝てないボスは続ける）
    static bool ShouldStop(IBossHost<TPiece> h)
    {
        BossState b = h.Boss;
        return h.IsOver || (b.hp <= 0 && !MinionsOutliveBoss(b));
    }

    // 手下を 1 tick 進める（現れた順）
    static void TickMinions(IBossHost<TPiece> h)
    {
        foreach (TPiece m in Minions(h))
        {
            if (!h.IsAlive(m) || h.IsStuck(m)) continue;
            switch (MinionRules.PatternOf(h.TypeOf(m)))
            {
                case MinionPattern.Chase: TickStepper(h, m, false); break;
                case MinionPattern.Cross: TickStepper(h, m, false, true); break;
                case MinionPattern.Forward: TickStepper(h, m, true); break;
                case MinionPattern.Gunner: TickGunner(h, m); break;
                default: continue; // 防壁：動かない
            }
            if (ShouldStop(h)) return;
        }
    }

    // 一定の間隔で動く手下：行き先を WarnSec 秒前に決め、StepSec 秒ごとに動く（forward なら前へ、そうでなければ周り 8 マス）
    static void TickStepper(IBossHost<TPiece> h, TPiece m, bool forward, bool cross = false)
    {
        MinionData st = h.GetMinion(m);
        if (!st.Active) return;
        int now = h.Now;
        if (!st.Planned && now >= st.Next - Ticks(MinionRules.WarnSec))
        {
            MatchSquare? to = forward ? PlanForwardStep(h, m) : PlanMinionStep(h, m, cross);
            st.Planned = true;
            st.HasTo = to.HasValue;
            st.ToX = to.HasValue ? to.Value.x : -1;
            st.ToY = to.HasValue ? to.Value.y : -1;
            h.SetMinion(m, st);
            h.Emit(new BossEvent
            {
                Type = BossEventType.MinionPlanned, Piece = m, From = new MatchSquare(h.XOf(m), h.YOf(m)),
                HasTo = st.HasTo, To = to ?? MatchSquare.None, Sec = MinionRules.WarnSec,
            });
        }
        if (now >= st.Next)
        {
            MatchSquare? to = st.HasTo ? new MatchSquare(st.ToX, st.ToY) : (MatchSquare?)null;
            st.Next = now + Ticks(MinionRules.StepSec);
            st.Planned = false;
            st.HasTo = false;
            st.ToX = -1;
            st.ToY = -1;
            h.SetMinion(m, st);
            StepMinion(h, m, to, forward);
        }
    }

    // 前へ進む手下が (x, y) へ進めるか：盤内・破壊マス・壁でない・ボスでない・ボスの席の駒（防壁・兵）がいない（プレイヤーの駒は「攻撃」として進める）
    static bool CanAdvance(IBossHost<TPiece> h, int x, int y)
    {
        if (!In(x, y) || h.IsBlocked(x, y) || h.Boss.Covers(x, y)) return false;
        TPiece q = h.PieceAt(x, y);
        return q == null || h.OwnerOf(q) == PlayerType.Player1;
    }

    // 前へ進む手下の次のマス（プレイヤー側へ 1 マス。魔法「壁」があれば、進まずに攻撃する。進めなければ null。いちばん手前の段にいれば盤の外なので止まる）
    public static MatchSquare? PlanForwardStep(IBossHost<TPiece> h, TPiece m)
    {
        int x = h.XOf(m) - 1, y = h.YOf(m);
        return CanAdvance(h, x, y) || h.CanHitWall(x, y) ? new MatchSquare(x, y) : (MatchSquare?)null;
    }

    // 軍銃兵を 1 tick 進める：撃つ時刻なら撃って次の周期（新しい照準）、撃つ LockSecBefore 秒前で照準を固め、それまでは駒を追う
    static void TickGunner(IBossHost<TPiece> h, TPiece m)
    {
        MinionData g = h.GetMinion(m);
        if (!g.Gunner) return;
        int now = h.Now;
        if (now >= g.GunNext)
        {
            FireGunner(h, m, g);
            if (!h.IsAlive(m)) return; // 撃った先の火薬の爆発に巻き込まれた
            g.GunNext = now + Ticks(MinionRules.GunnerIntervalSec);
            g.Aim = CreateAim(h);
            h.SetMinion(m, g);
            EmitGunnerAim(h, m, g.Aim);
            return;
        }
        if (!g.Aim.active)
        {
            g.Aim = CreateAim(h);
            h.SetMinion(m, g);
            EmitGunnerAim(h, m, g.Aim);
            return;
        }
        if (!g.Aim.locked && now >= g.GunNext - Ticks(MinionRules.GunnerLockSecBefore))
        {
            g.Aim.locked = true;
            h.SetMinion(m, g);
            EmitGunnerAim(h, m, g.Aim);
            return;
        }
        if (FollowAim(h, ref g.Aim))
        {
            h.SetMinion(m, g);
            EmitGunnerAim(h, m, g.Aim);
        }
        else h.SetMinion(m, g); // 追う駒を選び直しただけ（マスは同じ）でも、選んだ駒は残す
    }

    internal static void EmitGunnerAim(IBossHost<TPiece> h, TPiece m, AimData aim)
    {
        h.Emit(new BossEvent
        {
            Type = BossEventType.GunnerAim, Piece = m, From = new MatchSquare(h.XOf(m), h.YOf(m)),
            HasTo = aim.hasCell, To = aim.Cell, Locked = aim.locked,
        });
    }

    // 軍銃兵の照準のマスを撃つ：プレイヤーの駒がいれば、ボスの攻撃を受ける（防壁・ほかの駒にはさえぎられない。ボスの席の駒には当たらない）
    static void FireGunner(IBossHost<TPiece> h, TPiece m, MinionData g)
    {
        if (!g.Aim.active || !g.Aim.hasCell) return;
        MatchSquare cell = g.Aim.Cell;
        TPiece q = h.PieceAt(cell.x, cell.y);
        bool hit = q != null && h.OwnerOf(q) == PlayerType.Player1;
        h.Emit(new BossEvent
        {
            Type = BossEventType.GunnerShot, Piece = m, From = new MatchSquare(h.XOf(m), h.YOf(m)), At = cell,
            Target = hit ? q : null, Hits = hit ? 1 : 0, Attack = MinionRules.GunshotAttackId,
        });
        if (hit) HitPiece(h, q, MinionRules.GunshotAttackId, m);
        else if (h.CanHitWall(cell.x, cell.y)) h.HitWallCell(cell.x, cell.y, AttackName(MinionRules.GunshotAttackId));
    }

    // 手下が (x, y) へ動けるか（プレイヤーの駒のマスは「襲う」として動ける）
    static bool CanStep(IBossHost<TPiece> h, int x, int y, bool safe)
    {
        if (!In(x, y) || h.IsBlocked(x, y) || h.Boss.Covers(x, y)) return false;
        TPiece q = h.PieceAt(x, y);
        if (q != null && h.OwnerOf(q) != PlayerType.Player1) return false;
        return !(safe && q == null && Avoids(h, x, y));
    }

    // 手下 m の次の行き先を決める（動けなければ null）：周り 8 マスのうち、プレイヤーの駒が隣にいればそのどれか（襲う）。
    // いなければ王将に近づくマス（縦横斜めの歩数、同じならまっすぐなほう。それでも同じなら対局の乱数）
    // cross（番兵）なら上下左右の 4 マスだけで、王将への近さは縦横の歩数の和で比べる
    public static MatchSquare? PlanMinionStep(IBossHost<TPiece> h, TPiece m, bool cross = false)
    {
        int mx = h.XOf(m), my = h.YOf(m);
        List<MatchSquare> ok = new List<MatchSquare>();
        foreach (int[] d in Dirs)
        {
            if (cross && d[0] != 0 && d[1] != 0) continue;
            if (CanStep(h, mx + d[0], my + d[1], true)) ok.Add(new MatchSquare(mx + d[0], my + d[1]));
        }
        if (ok.Count == 0) return null;
        List<MatchSquare> prey = ok.FindAll(c => h.PieceAt(c.x, c.y) != null);
        if (prey.Count > 0) return prey[Pick(h, prey.Count)];
        TPiece king = FindKing(h, PlayerType.Player1);
        if (king == null) return ok[Pick(h, ok.Count)];
        int kx = h.XOf(king), ky = h.YOf(king);
        int Dist(MatchSquare c) => cross ? System.Math.Abs(c.x - kx) + System.Math.Abs(c.y - ky) : ShoveDistance(c.x, c.y, kx, ky);
        int best = int.MaxValue;
        foreach (MatchSquare c in ok) best = System.Math.Min(best, Dist(c));
        List<MatchSquare> closest = ok.FindAll(c => Dist(c) == best);
        return closest[Pick(h, closest.Count)];
    }

    // 手下 m を行き先へ動かす。プレイヤーの駒がいれば襲い、消えたら進む（行き先を決めたあとに押し出されて隣でなくなったら動かない）。
    // forward（軍歩兵）は、行き先の判定が CanAdvance（炎上・落とし穴のマスへも進む）
    static void StepMinion(IBossHost<TPiece> h, TPiece m, MatchSquare? target, bool forward)
    {
        if (!target.HasValue) return;
        MatchSquare to = target.Value;
        int mx = h.XOf(m), my = h.YOf(m);
        bool CanGo() => forward ? CanAdvance(h, to.x, to.y) : CanStep(h, to.x, to.y, false);
        if (System.Math.Max(System.Math.Abs(to.x - mx), System.Math.Abs(to.y - my)) != 1) return;
        if (forward && h.CanHitWall(to.x, to.y))
        {
            // 前へ進む手下（軍歩兵）は、前の壁を攻撃する（崩しても、進むのは次から）
            h.Emit(new BossEvent { Type = BossEventType.MinionStrike, Piece = m, At = to });
            h.HitWallCell(to.x, to.y, AttackName(MinionRules.AttackIdOf(h.TypeOf(m))));
            return;
        }
        if (!CanGo()) return;
        TPiece q = h.PieceAt(to.x, to.y);
        if (q != null)
        {
            h.Emit(new BossEvent { Type = BossEventType.MinionStrike, Piece = m, Target = q, At = to });
            HitPiece(h, q, MinionRules.AttackIdOf(h.TypeOf(m)), m);
            if (!h.IsAlive(m) || h.PieceAt(to.x, to.y) != null || !CanGo()) return; // 爆発に巻き込まれた・駒が残った
        }
        h.Emit(new BossEvent { Type = BossEventType.MinionStep, Piece = m, From = new MatchSquare(mx, my), To = to });
        h.Relocate(m, to.x, to.y);
    }

    // ------------------------------------------------------------
    //  ボスへのダメージ（Prototype の damage.js の damageBoss のうち、時間停止の予定でない分）
    // ------------------------------------------------------------

    // ボスが今ダメージを受けないか：続く行動（acting）の攻撃が Invulnerable（守備）のあいだ（Prototype の isBossInvulnerable）
    public static bool IsInvulnerable(BossState b)
    {
        if (b == null || !b.active || b.ai == null || b.ai.phase != BossAiState.Acting) return false;
        BossAttackDef atk = BossAttacks.ById(b.ai.attack);
        return atk != null && atk.Invulnerable;
    }

    // ボスにダメージを与える（HP を減らして通知する）。与えたダメージを返す（守りの間は 0：ここ 1 か所で止める）。
    // 巨天使は、at のマスにいる体に当たる（倒れたあとなどで、だれもいなければ 0）
    public static int Damage(IBossHost<TPiece> h, BossHit hit, MatchSquare at)
    {
        BossState b = h.Boss;
        if (b == null || !b.active || b.dormant) return 0;
        if (b.moon.bodyNo == 0) return DamageBody(h, hit, at);
        int i = b.BodyIndexAt(at.x, at.y), dealt = 0;
        if (i != BossState.NoBody) AsBody(h, i, () => dealt = DamageBody(h, hit, at));
        return dealt;
    }

    static int DamageBody(IBossHost<TPiece> h, BossHit hit, MatchSquare at)
    {
        BossState b = h.Boss;
        if (b == null || !b.active || b.hp <= 0 || b.dormant || b.moon.airborne) return 0;
        if (IsInvulnerable(b))
        {
            h.Emit(new BossEvent { Type = BossEventType.Guarded, Source = hit, At = at });
            return 0;
        }
        if (b.moon.barrierHp > 0) return MoonEngine<TPiece>.HitBarrier(h, RaidRules.BossDamage(b.Def, hit), hit, at); // 月王のバリア：HP の代わりにバリアが減る
        int amount = System.Math.Min(b.hp, RaidRules.BossDamage(b.Def, hit));
        if (amount <= 0) return 0;
        b.hp -= amount;
        h.Emit(new BossEvent { Type = BossEventType.Damaged, Amount = amount, Hp = b.hp, MaxHp = b.maxHp, Source = hit, At = at });
        if (b.hp <= 0) h.Emit(new BossEvent { Type = BossEventType.Defeated });
        else if (hit.skyfall) Stun(h, RaidRules.SkyfallStunSec);
        return amount;
    }

    // ボスが体勢を崩して、sec 秒間気絶する：今の予告・行動は取り消し（炎の息は途中で止まり、範囲は炎上しない）、
    // 気絶が終わったら行動ペースから数え直す。気絶の間にまた当たれば、そこから sec 秒
    // cause は原因（落とし穴だけ。通知の Text に入る）。もっと長く動けない間は、短くしない
    static void Stun(IBossHost<TPiece> h, float sec, string cause = null)
    {
        BossState b = h.Boss;
        BossAiState ai = b.ai;
        if (ai.phase == BossAiState.Stunned && ai.until > h.Now + Ticks(sec)) return;
        if (ai.phase == BossAiState.Telegraph) h.Emit(new BossEvent { Type = BossEventType.TelegraphEnd });
        else if (ai.phase == BossAiState.Acting) ai.last = ai.attack;
        MoonEngine<TPiece>.CancelBossShots(b);
        ClearAttack(ai, false);
        Enter(h, BossAiState.Stunned, sec);
        h.Emit(new BossEvent { Type = BossEventType.Stunned, At = BodyCenter(b), Sec = sec, Until = ai.until, Text = cause });
    }
}

// 討伐任務の勝敗（Prototype の formation.js の raidResult）
public enum RaidOutcome
{
    None,       // まだ決まっていない
    Cleared,    // ボスの HP 0（大将軍は兵の全滅も）：討伐成功（先手の勝ち）
    KingLost,   // 王将が倒れた：討伐失敗
    KingHits,   // 王将の被弾がボスの上限に達した：討伐失敗
}

public static class RaidResults
{
    // ボスの HP 0（手下を全滅させる必要があるボスは、その種類の手下も盤上に 1 体もいない：requiredMinionsLeft = 0）→ 討伐成功 ／
    // 王将が倒れた・王将の被弾が上限 → 討伐失敗（この順に見る）
    public static RaidOutcome Of(BossState boss, RaidState raid, bool kingAlive, int requiredMinionsLeft = 0)
    {
        // 月面要塞の途中のボス（動力源・守護プログラム・番人）を倒しても、討伐成功にはならない（次の階層への出口が開く）
        bool body = boss != null && boss.Def != null && boss.Def.IsMoonBody;
        if (boss != null && boss.active && boss.hp <= 0 && !body && requiredMinionsLeft <= 0) return RaidOutcome.Cleared;
        if (!kingAlive) return RaidOutcome.KingLost;
        BossDef def = boss != null ? boss.Def : null;
        int max = def != null ? def.KingMaxHits : 3;
        if (raid != null && raid.active && raid.kingHits >= max) return RaidOutcome.KingHits;
        return RaidOutcome.None;
    }

    public static bool IsCleared(RaidOutcome o) => o == RaidOutcome.Cleared;

    // クリアタイムなどの表示（m:ss.s）
    public static string TimeLabel(int ticks)
    {
        float sec = MatchPolicy.TicksToSec(ticks);
        int m = (int)(sec / 60f);
        return $"{m}:{sec - m * 60:00.0}";
    }
}

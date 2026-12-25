using System.Collections.Generic;
using UnityEngine;

// マスの状態（Prototype の src/core/state.js の cells / board.js の cellAt・isBroken・isHazard /
// effects.js の breakCell・setBurning・setTrap・setWall のうち、データを書き換える部分）
//
// GameBoard の駒の配列（GamePiece[81]）とは別に、マスごとの状態を持つプレーンなクラス。
// 添字は駒の配列と同じ GameHelper.CalcPanelNum(x, y)（x = 段、y = 筋）。
// ここではマスのデータだけを書き換える。そこにいる駒を消すなどの処理は GameSystem の
// BreakCell / SetBurning / SetTrap / SetWall / EnterCell を通すこと（盤上の駒の消失は GameSystem.VanishPiece が受け持つ）
public enum CellState
{
    Normal,  // 通常
    Broken,  // 破壊：移動先にも通過にもできない・持ち駒も打てない。対局終了まで戻らない
    Burning, // 炎上：入った駒は消失する。BurnUntil のターンの終わりに通常に戻る
    Wall,    // 壁（通常魔法「壁」。Prototype の state 'wall'）：敵味方問わず移動先にも通過にもできない・持ち駒も打てない。
             // 敵味方問わず 5 回（MatchConfig.WallHp）攻撃されると崩れて、通常のマスに戻る（HitWall。巨人の移動なら一撃。炎上では減らない）。
             // マスが破壊されると壁ごと崩れる。天変地異ではマスと一緒に動く。
             // ブラックホールには飲み込まれて、通常のマスに戻る
}

// マスの状態が変わったときの種類（見た目の更新・演出に使う）
public enum CellChange
{
    Broken,        // 破壊された
    Burning,       // 炎上した（炎上中のマスの期限が延びたときも）
    Extinguished,  // 炎上が終わって通常に戻った
    TrapSet,       // 落とし穴が仕掛けられた
    TrapSprung,    // 駒が落とし穴に落ちて、穴が消えた
    WallSet,       // 壁が建った
    Cleared,       // デバッグ用に通常へ戻した
    WallRemoved,   // 壁だけがなくなって通常に戻った（ブラックホール）
    FireSwallowed, // 炎上がブラックホールに吸い込まれて通常に戻った
    TrapSwallowed, // 落とし穴がブラックホールに吸い込まれて通常に戻った
    WallHit,       // 壁が攻撃されて、耐久が減った（まだ残っている）
    WallBroken,    // 壁が攻撃されて、崩れて通常に戻った
}

// 1マスの状態
public class BoardCell
{
    public CellState State { get; internal set; } = CellState.Normal;

    // 炎上が終わるターン（このターンの終わりに鎮火する）。炎上中でなければ null
    public int? BurnUntil { get; internal set; }

    // 着火の予定（合戦将棋型の隕石：着弾するまでは炎上マスではない）。IgniteAt は炎上し始める対局の時間（tick。予定がなければ 0）、
    // IgniteUntil はそのときの炎上の期限（BurnUntil になる）。予定があるだけのマスは、移動・打ち込みでは通常のマスと同じ
    public int IgniteAt { get; internal set; }
    public int IgniteUntil { get; internal set; }
    public bool WillIgnite => IgniteAt > 0;

    // 落とし穴の持ち主（仕掛けたプレイヤー）。落とし穴がなければ null。
    // 穴は両プレイヤーに見え、敵味方に関係なく入った駒が落ちる
    public PlayerType? Trap { get; internal set; }

    // 壁を建てたプレイヤー（Prototype の cell.wall.owner）。壁のマス（State == Wall）だけ値がある
    public PlayerType? WallOwner { get; internal set; }

    // 壁の残りの耐久（建てたときは MatchConfig.WallHp。壁でなければ 0）
    public int WallHp { get; internal set; }

    public bool IsBroken => State == CellState.Broken;
    public bool IsBurning => State == CellState.Burning;
    public bool HasTrap => Trap.HasValue;
    public bool IsWall => State == CellState.Wall;

    // 駒が入れない・通れないマス（破壊マス・壁。Prototype の isBlocked）。走り駒は手前で止まり、持ち駒も打てない
    public bool IsBlocked => IsBroken || IsWall;

    // 入った駒が消失するマス（炎上・落とし穴）。移動先には選べるが、走り駒はここで止まる
    public bool IsHazard => IsBurning || HasTrap;

    internal void ClearIgnite()
    {
        IgniteAt = 0;
        IgniteUntil = 0;
    }

    internal void Reset()
    {
        State = CellState.Normal;
        BurnUntil = null;
        ClearIgnite();
        Trap = null;
        ClearWall();
    }

    internal void ClearWall()
    {
        WallOwner = null;
        WallHp = 0;
    }
}

public class BoardCells
{
    public const int Size = 9;

    // 消失の理由（PieceDefeat.Reason。演出で見分けるのに使う）
    public const string ReasonBroken = "マス破壊";
    public const string ReasonBurning = "炎上";
    public const string ReasonTrap = "落とし穴";

    private readonly BoardCell[] cells = new BoardCell[Size * Size];

    // 空の始まる段（討伐任務の飛竜。BossState.skyFrom。空のない盤は Size）。盤の決まりで、マスの状態（炎上など）とは別に持つ。
    // 翼状態でない駒は空に入れない・通れない・打てない（PieceRules.IsBlockedFor）。GameBoard.Boss を入れたときに合わせる
    public int SkyFrom { get; set; } = Size;

    // 盤にいるボス（GameBoard.Boss を入れたときに合わせる。いなければ null）。月面要塞の「空」（回り続ける床の外）と氷漬けのマスは、ボスの状態が持つ
    public BossState Boss { get; set; }

    public bool IsSky(int x, int y) => (x >= SkyFrom && InBounds(x, y)) || (Boss != null && Boss.IsSky(x, y));

    // 氷漬けのマスか（月面要塞の番人の氷。溶けるまで、翼状態の駒も入れない・通れない・打てない）
    public bool IsIced(int x, int y) => Boss != null && Boss.IsIced(x, y);

    // 駒も壁も落とし穴も置けないマスか（月面要塞の、床の外の空洞と氷漬けのマス）
    public bool NoPlace(int x, int y) => Boss != null && Boss.NoPlace(x, y);

    // 空も地上のマスと同じく炎上し、隕石が激突する決まりか（版 9 までの棋譜の再生。MatchPolicy.SkyActsAsGround）
    public bool SkyActsAsGround { get; set; }

    // 炎上しないマスか（空。燃えるものがない）
    public bool NeverBurns(int x, int y) => !SkyActsAsGround && IsSky(x, y);

    // 範囲 area に落ちた隕石が、激突せずに空へ落ちていくか：地上のマス（空でも破壊マスでもないマス）が 1 つもない。
    // BoardSnapshot.FallsIntoSky と同じ
    public bool FallsIntoSky(IEnumerable<Vector2Int> area)
    {
        if (SkyActsAsGround) return false;
        bool sky = false;
        foreach (Vector2Int c in area)
        {
            if (IsSky(c.x, c.y)) sky = true;
            else if (InBounds(c.x, c.y) && !IsBroken(c.x, c.y)) return false;
        }
        return sky;
    }

    // 壁が攻撃では壊れない決まりか（版 7 までの棋譜の再生。MatchPolicy.UnbreakableWalls）。盤の決まりで、マスの状態とは別に持つ
    public bool WallsUnbreakable { get; set; }

    // 開いているブラックホール（MatchState.BlackHoles と同じリスト。詰みの判定で、入った駒が残らないマスを知るのに使う）
    public List<BlackHoleField> BlackHoles { get; set; }

    // (x, y) に入った駒が、開いているブラックホールに飲み込まれるか（王将は飲み込まれない）
    public bool InBlackHole(int x, int y) => BlackHoles != null && BlackHoles.Exists(f => f.Covers(x, y));

    // マスの状態が変わった（x = 段, y = 筋, 変化の種類）
    public event System.Action<int, int, CellChange> Changed;

    // マスの状態が入れ替わった（Rearrange。from[i] にあった状態が to[i] へ移った）。見た目もマスごと付け替える
    public event System.Action<IReadOnlyList<Vector2Int>, IReadOnlyList<Vector2Int>> Rearranged;

    // 局面を読み込んでマスの状態を丸ごと置き換えた（Restore。見た目は全部のマスを描き直す）
    public event System.Action Reloaded;

    public BoardCells()
    {
        for (int i = 0; i < cells.Length; i++) cells[i] = new BoardCell();
    }

    public static bool InBounds(int x, int y)
    {
        return x >= 0 && x < Size && y >= 0 && y < Size;
    }

    // (x, y) のマス。盤の外なら null
    public BoardCell At(int x, int y)
    {
        int index = GameHelper.CalcPanelNum(x, y);
        return index < 0 ? null : cells[index];
    }

    public bool IsBroken(int x, int y)
    {
        BoardCell cell = At(x, y);
        return cell != null && cell.IsBroken;
    }

    public bool IsWall(int x, int y)
    {
        BoardCell cell = At(x, y);
        return cell != null && cell.IsWall;
    }

    // 駒が入れない・通れないマスか（破壊マス・壁）。盤の外は false（盤の外かどうかは呼び出し側で調べる）
    public bool IsBlocked(int x, int y)
    {
        BoardCell cell = At(x, y);
        return cell != null && cell.IsBlocked;
    }

    public bool IsBurning(int x, int y)
    {
        BoardCell cell = At(x, y);
        return cell != null && cell.IsBurning;
    }

    public bool IsHazard(int x, int y)
    {
        BoardCell cell = At(x, y);
        return cell != null && cell.IsHazard;
    }

    // 炎上の残りターン数（発動したターンを含めて数える）。炎上中でなければ 0
    public int BurnRemaining(int x, int y, int turnNumber)
    {
        BoardCell cell = At(x, y);
        if (cell == null || !cell.IsBurning || !cell.BurnUntil.HasValue) return 0;
        return cell.BurnUntil.Value - turnNumber + 1;
    }

    // マスを破壊する（対局終了まで戻らない）。炎上・落とし穴は消え、壁は崩れる。破壊したら true
    public bool Break(int x, int y)
    {
        BoardCell cell = At(x, y);
        if (cell == null || cell.IsBroken) return false;
        cell.State = CellState.Broken;
        cell.BurnUntil = null;
        cell.ClearIgnite();
        cell.Trap = null;
        cell.ClearWall();
        Changed?.Invoke(x, y, CellChange.Broken);
        return true;
    }

    // マスを turns ターンのあいだ炎上させる（turnNumber を 1 ターン目として数え、BurnUntil のターンの終わりに鎮火）。
    // すでに炎上中なら、終わるターンの遅い方を残す。破壊マス・壁のマスは炎上しない。炎上させたら true
    public bool SetBurning(int x, int y, int turns, int turnNumber)
    {
        if (turns <= 0) return false;
        return SetBurningUntil(x, y, turnNumber + turns - 1);
    }

    // マスを炎上させる（BurnUntil = until。期限が ExtinguishExpired の now 以下になったら鎮火する）。
    // 期限は戦闘型で単位が違う（本将棋型：ターン数 ／ 合戦将棋型：対局の時間の tick。MatchPolicy.BurnUntilFor が計算する）。
    // すでに炎上中なら、終わるのが遅い方を残す。破壊マス・壁のマス・空は炎上しない。炎上させたら true
    public bool SetBurningUntil(int x, int y, int until)
    {
        BoardCell cell = At(x, y);
        if (cell == null || cell.IsBlocked || NeverBurns(x, y)) return false; // 破壊マス・壁・空は炎上しない
        cell.BurnUntil = cell.IsBurning && cell.BurnUntil.HasValue ? Mathf.Max(cell.BurnUntil.Value, until) : until;
        cell.State = CellState.Burning;
        Changed?.Invoke(x, y, CellChange.Burning);
        return true;
    }

    // at になったらマスを炎上させる予定を入れる（期限は until。合戦将棋型の隕石。IgniteDue が着火する）。破壊マス・壁・空には入れない。
    // すでに予定があれば、着火は早い方・期限は遅い方にする。入れたら true（マスの状態はまだ変わらないので Changed は出さない）
    public bool ScheduleBurning(int x, int y, int at, int until)
    {
        BoardCell cell = At(x, y);
        if (cell == null || cell.IsBlocked || NeverBurns(x, y) || at <= 0) return false;
        cell.IgniteAt = cell.WillIgnite ? Mathf.Min(cell.IgniteAt, at) : at;
        cell.IgniteUntil = Mathf.Max(cell.IgniteUntil, until);
        return true;
    }

    // 着火の時刻（IgniteAt）が now 以下になったマスを炎上させる。すでにいる駒には影響しない。
    // 待つ間に壁が建ったマスは炎上しない（予定は消える）。炎上させたマスを返す
    public List<Vector2Int> IgniteDue(int now)
    {
        List<Vector2Int> lit = new List<Vector2Int>();
        for (int x = 0; x < Size; x++)
        {
            for (int y = 0; y < Size; y++)
            {
                BoardCell cell = At(x, y);
                if (!cell.WillIgnite || cell.IgniteAt > now) continue;
                int until = cell.IgniteUntil;
                cell.ClearIgnite();
                if (SetBurningUntil(x, y, until)) lit.Add(new Vector2Int(x, y));
            }
        }
        return lit;
    }

    // 落とし穴を仕掛ける。通常のマス（破壊・炎上でない）で、まだ穴がないときだけ。仕掛けたら true。
    // 駒がいるマスには置けない（駒の有無は GameSystem.SetTrap が調べる）
    public bool SetTrap(int x, int y, PlayerType owner)
    {
        BoardCell cell = At(x, y);
        if (cell == null || cell.State != CellState.Normal || cell.HasTrap) return false;
        cell.Trap = owner;
        Changed?.Invoke(x, y, CellChange.TrapSet);
        return true;
    }

    // 壁を建てる（owner は建てたプレイヤー）。通常のマス（破壊・炎上・壁でない）で、落とし穴がないときだけ。建てたら true。
    // 駒がいるマスには建てられない（駒の有無は GameSystem.SetWall が調べる）
    public bool SetWall(int x, int y, PlayerType owner)
    {
        BoardCell cell = At(x, y);
        if (cell == null || cell.State != CellState.Normal || cell.HasTrap) return false;
        cell.State = CellState.Wall;
        cell.BurnUntil = null;
        cell.WallOwner = owner;
        cell.WallHp = MatchConfig.WallHp;
        Changed?.Invoke(x, y, CellChange.WallSet);
        return true;
    }

    // 超常魔法「ブラックホール」が、マスの炎上（着火の予定も）・落とし穴・壁を飲み込んで、通常のマスに戻す。
    // 破壊マスは、飲み込むものがないので変わらない。飲み込んだら true
    public bool Swallow(int x, int y)
    {
        BoardCell cell = At(x, y);
        if (cell == null || cell.IsBroken || (cell.State == CellState.Normal && !cell.HasTrap && !cell.WillIgnite)) return false;
        CellChange change = cell.IsWall ? CellChange.WallRemoved : cell.IsBurning ? CellChange.FireSwallowed : cell.HasTrap ? CellChange.TrapSwallowed : CellChange.Cleared;
        cell.Reset();
        Changed?.Invoke(x, y, change);
        return true;
    }

    // 攻撃できる壁か（壁のマスで、壁が壊れる決まりの対局）。駒は壁のマスへ「動く」ことで攻撃できる（入れずに跳ね返る）
    public bool CanHitWall(int x, int y)
    {
        return !WallsUnbreakable && IsWall(x, y);
    }

    // 壁を 1 回攻撃する（敵味方問わず耐久 -damage。0 になると崩れて通常のマスに戻る）。崩れたら true
    public bool HitWall(int x, int y, int damage = 1)
    {
        if (!CanHitWall(x, y)) return false;
        BoardCell cell = At(x, y);
        cell.WallHp -= damage;
        if (cell.WallHp > 0)
        {
            Changed?.Invoke(x, y, CellChange.WallHit);
            return false;
        }
        cell.State = CellState.Normal;
        cell.ClearWall();
        Changed?.Invoke(x, y, CellChange.WallBroken);
        return true;
    }

    // 駒が落とし穴に落ちた：穴を消す。穴があったら true
    public bool SpringTrap(int x, int y)
    {
        BoardCell cell = At(x, y);
        if (cell == null || !cell.HasTrap) return false;
        cell.Trap = null;
        Changed?.Invoke(x, y, CellChange.TrapSprung);
        return true;
    }

    // 期限切れの炎上を鎮火する：BurnUntil が turnNumber（MatchPolicy.Now）以下の炎上。鎮火したマスを返す。
    // 本将棋型は 1 ターンの終わり、合戦将棋型は毎 tick に呼ぶ
    public List<Vector2Int> ExtinguishExpired(int turnNumber)
    {
        List<Vector2Int> ended = new List<Vector2Int>();
        for (int x = 0; x < Size; x++)
        {
            for (int y = 0; y < Size; y++)
            {
                BoardCell cell = At(x, y);
                if (!cell.IsBurning || (cell.BurnUntil.HasValue && cell.BurnUntil.Value > turnNumber)) continue;
                cell.State = CellState.Normal;
                cell.BurnUntil = null;
                ended.Add(new Vector2Int(x, y));
                Changed?.Invoke(x, y, CellChange.Extinguished);
            }
        }
        return ended;
    }

    // マスの状態（炎上と終わるターン・落とし穴・壁）を丸ごと入れ替える（超常魔法「天変地異」。Prototype の effects.js の shuffleCells）。
    // from[i] のマスの状態が to[i] へ移る（from と to は同じマスの集まりを並べ替えたもの）。
    // マスごと動くので、炎上・落とし穴は発動しない（壁もマスと一緒に動く）（そこにいる駒は GameBoard.RearrangePieces で一緒に動かす）
    public void Rearrange(IReadOnlyList<Vector2Int> from, IReadOnlyList<Vector2Int> to)
    {
        if (from == null || to == null || from.Count != to.Count) return;
        BoardCell[] before = (BoardCell[])cells.Clone();
        for (int i = 0; i < from.Count; i++)
        {
            int src = GameHelper.CalcPanelNum(from[i].x, from[i].y);
            int dst = GameHelper.CalcPanelNum(to[i].x, to[i].y);
            if (src < 0 || dst < 0) continue;
            cells[dst] = before[src];
        }
        Rearranged?.Invoke(from, to);
    }

    // デバッグ用：マスを通常に戻す（破壊マスも戻る。対局のルールでは使わない）。変わったら true
    public bool ClearForDebug(int x, int y)
    {
        BoardCell cell = At(x, y);
        if (cell == null || (cell.State == CellState.Normal && !cell.HasTrap && !cell.WillIgnite)) return false;
        cell.Reset();
        Changed?.Invoke(x, y, CellChange.Cleared);
        return true;
    }

    // ------------------------------------------------------------
    //  局面の書き出し・読み込み（MatchSnapshot.cells。GameSystem.ExportState / ImportState）
    // ------------------------------------------------------------

    // 通常でないマス（破壊・炎上・落とし穴・壁）と着火の予定があるマスを、添字の順に書き出す
    public List<CellSnapshot> Capture()
    {
        List<CellSnapshot> list = new List<CellSnapshot>();
        for (int i = 0; i < cells.Length; i++)
        {
            BoardCell cell = cells[i];
            if (cell.State == CellState.Normal && !cell.HasTrap && !cell.WillIgnite) continue;
            int x, y;
            GameHelper.CalcPanelPosition(out x, out y, i);
            list.Add(new CellSnapshot
            {
                x = x,
                y = y,
                state = cell.State,
                burnUntil = cell.BurnUntil ?? -1,
                trap = cell.Trap.HasValue ? (int)cell.Trap.Value : -1,
                wall = cell.WallOwner.HasValue ? (int)cell.WallOwner.Value : -1,
                igniteAt = cell.IgniteAt,
                igniteUntil = cell.IgniteUntil,
                wallHp = cell.WallHp,
            });
        }
        return list;
    }

    // 書き出したマスの状態に置き換える（list にないマスは通常に戻す）。Changed は出さず、最後に Reloaded を出す。
    // 破壊マスには炎上・落とし穴を残さず、炎上でないマスには終わるターンを残さない（Break・SetBurning と同じ形にそろえる）
    public void Restore(IEnumerable<CellSnapshot> list)
    {
        foreach (BoardCell cell in cells) cell.Reset();
        if (list != null)
        {
            foreach (CellSnapshot c in list)
            {
                BoardCell cell = At(c.x, c.y);
                if (cell == null) continue;
                cell.State = c.state;
                cell.BurnUntil = c.state == CellState.Burning && c.burnUntil >= 0 ? c.burnUntil : (int?)null;
                bool hasTrap = c.state != CellState.Broken && (c.trap == (int)PlayerType.Player1 || c.trap == (int)PlayerType.Player2);
                cell.Trap = hasTrap ? (PlayerType)c.trap : (PlayerType?)null;
                bool hasWall = c.state == CellState.Wall && (c.wall == (int)PlayerType.Player1 || c.wall == (int)PlayerType.Player2);
                cell.WallOwner = hasWall ? (PlayerType)c.wall : (PlayerType?)null;
                cell.WallHp = c.state == CellState.Wall ? c.WallHpLeft : 0;
                if (c.state != CellState.Broken && c.igniteAt > 0)
                {
                    cell.IgniteAt = c.igniteAt;
                    cell.IgniteUntil = c.igniteUntil;
                }
            }
        }
        Reloaded?.Invoke();
    }

    // 千日手の「同じ局面」の判定用に、マスの状態を文字列にする（Prototype の hash.js と同じく、状態・終わるターン・穴の持ち主・壁の持ち主。傷ついた壁は残りの耐久も）
    public void AppendKey(System.Text.StringBuilder sb)
    {
        sb.Append('#');
        foreach (BoardCell cell in cells)
        {
            switch (cell.State)
            {
                case CellState.Broken: sb.Append('x'); break;
                case CellState.Burning: sb.Append('f').Append(cell.BurnUntil ?? 0); break;
                case CellState.Wall:
                    sb.Append(cell.WallOwner == PlayerType.Player2 ? 'W' : 'w');
                    if (cell.WallHp < MatchConfig.WallHp) sb.Append(cell.WallHp);
                    break;
                default: sb.Append('.'); break;
            }
            if (cell.HasTrap) sb.Append(cell.Trap.Value == PlayerType.Player1 ? 'p' : 'q');
        }
    }
}

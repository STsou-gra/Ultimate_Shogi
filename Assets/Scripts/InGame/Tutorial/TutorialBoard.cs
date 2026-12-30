using System.Collections.Generic;
using UnityEngine;

// チュートリアルの 1 つの局面（駒・持ち駒・エナジー・魔法の編成）。TutorialLessons が組み立てて、GameSystem.LoadTutorialBoard が並べる。
// 座標は GamePiece の X・Y と同じ（x = 段。0 がプレイヤーの手前、8 が相手の奥 ／ y = 筋。0 が画面の左）
public class TutorialBoard
{
    // 魔法の編成を決めない局面の編成（枠の順：通常 3・必殺 1・超常 1）
    public static readonly string[] DefaultDeck = { "Shield", "Sword", "Bomb", "Meteor", "TimeStop" };

    public readonly List<PieceSnapshot> Pieces = new List<PieceSnapshot>();
    public readonly Dictionary<PieceType, int> Hand = new Dictionary<PieceType, int>(); // プレイヤーの持ち駒
    public int Energy;                                                                  // プレイヤーのエナジー
    public List<string> Deck = new List<string>(DefaultDeck);
    public bool TranscendentUnlocked;
    public bool AllUsable;         // 自由練習：編成の数に関係なく、錬成駒は全種類・超常魔法は何度でも使える（GameSystem.TutorialAllUsable）
    public readonly List<PieceType> Fallen = new List<PieceType>(); // もう倒されている、自分の初期配置の駒（アンデッド・パラダイスで復活する）
    public Vector2Int? Cursor;     // カーソルを置くマス

    // 自由練習の盤（PracticeConfig.EmptyBoard。課題の局面では、どれも初期値のまま）
    public string BossId = "";                // ボスの種類（"" なら、チュートリアルの入口のボス）
    public int SkyFrom = -1;                  // 空の始まる段（-1 なら、ボスの定義のまま）
    public int FieldFloor;                    // 要塞の階層の形（1〜4。0 なら 9×9 の全部）
    public BossDef Stage;                     // 床の色を借りる要塞の定義（なければ null）
    public bool Foeless;                      // 相手がいない（討伐任務の盤ではボスを眠らせる）
    public bool BossEndless, KingEndless;     // ボス・自分の王将の HP が減らない

    // 討伐任務（赤鬼王）：ボスの HP（0 なら満タン）と、始めから予告している攻撃（BossAttacks の Id。なければ ""）・範囲・当たるまでの秒数
    public int BossHp;
    public int BossMaxHp;
    public string BossAttack = "";
    public List<MatchSquare> BossCells = new List<MatchSquare>();
    public float BossAttackSec;

    // 両方の王将（どちらかがいないと、その場で勝敗がついてしまう）だけの盤。超常魔法は、本番と同じく最初から使える
    public static TutorialBoard Kings()
    {
        return new TutorialBoard { TranscendentUnlocked = true }.Mine(PieceType.King, 0, 4).Enemy(PieceType.King, 8, 4);
    }

    // 討伐任務（赤鬼王）：王将 1 枚だけの盤。ボスは開始位置で止まっている（WriteTo が置き直す）。超常魔法は、本番と同じく最初から使える
    public static TutorialBoard Raid(int kingX, int kingY)
    {
        return new TutorialBoard { TranscendentUnlocked = true }.Mine(PieceType.King, kingX, kingY);
    }

    // 棋士戦・通常対局：両方の王将だけの盤（自分の王将の場所を決める）
    public static TutorialBoard Kishi(int kingX, int kingY)
    {
        return new TutorialBoard { TranscendentUnlocked = true }.Mine(PieceType.King, kingX, kingY).Enemy(PieceType.King, 8, 4).CursorAt(kingX, kingY);
    }

    // 本将棋の初期配置（両軍 40 枚）
    public static TutorialBoard Initial(GameBoard board)
    {
        TutorialBoard b = new TutorialBoard();
        foreach (PieceSpawnData p in board.CreateLayout()) b.Add(p.type, p.player, p.X, p.Y, q => q.initial = true);
        return b;
    }

    public TutorialBoard Mine(PieceType type, int x, int y, System.Action<PieceSnapshot> set = null) => Add(type, PlayerType.Player1, x, y, set);
    public TutorialBoard Enemy(PieceType type, int x, int y, System.Action<PieceSnapshot> set = null) => Add(type, PlayerType.Player2, x, y, set);

    public TutorialBoard Add(PieceType type, PlayerType owner, int x, int y, System.Action<PieceSnapshot> set = null)
    {
        PieceSnapshot p = new PieceSnapshot { type = type, owner = (int)owner, x = x, y = y };
        if (PieceRules.IsGiant(type)) p.hp = GiantRules.MaxHpOf(type);
        set?.Invoke(p);
        Pieces.Add(p);
        return this;
    }

    public TutorialBoard WithEnergy(int energy)
    {
        Energy = energy;
        return this;
    }

    public TutorialBoard WithHand(PieceType type, int count = 1)
    {
        Hand[type] = count;
        return this;
    }

    public TutorialBoard WithDeck(params string[] ids)
    {
        Deck = new List<string>(ids);
        return this;
    }

    // 自由練習：全部の魔法 ids を持ち、錬成駒も全種類使える。アンデッド・パラダイスも始めから試せるように、
    // もう倒された駒 fallen がある設定にする（棋士戦は王将 1 枚で始まるので、こうしないと使える場面がない）
    public TutorialBoard WithEverything(IEnumerable<string> ids, params PieceType[] fallen)
    {
        Deck = new List<string>(ids);
        AllUsable = true;
        TranscendentUnlocked = true;
        Fallen.AddRange(fallen);
        return this;
    }

    public TutorialBoard CursorAt(int x, int y)
    {
        Cursor = new Vector2Int(x, y);
        return this;
    }

    // ボスの残り HP（max は HP のバーの長さ。0 なら本番の HP）
    public TutorialBoard WithBossHp(int hp, int max = 0)
    {
        BossHp = hp;
        BossMaxHp = max;
        return this;
    }

    // ボスが attack を予告しているところから始める（sec 秒後に cells へ当たる）
    public TutorialBoard BossTelegraphs(string attack, float sec, params Vector2Int[] cells)
    {
        BossAttack = attack;
        BossAttackSec = sec;
        BossCells = new List<MatchSquare>();
        foreach (Vector2Int c in cells) BossCells.Add(new MatchSquare(c.x, c.y));
        return this;
    }

    // (x, y) に駒（巨人は 3×3 のどこか）があるか。床のないマスも true
    public bool IsOccupied(int x, int y)
    {
        if (!FortressRules.IsOpen(FieldFloor, x, y)) return true;
        foreach (PieceSnapshot p in Pieces)
        {
            int r = PieceRules.IsGiant(p.type) ? GiantRules.Radius : 0;
            if (Mathf.Abs(p.x - x) <= r && Mathf.Abs(p.y - y) <= r) return true;
        }
        return false;
    }

    // s（今の対局を書き出したもの）を、この局面に書き換える。乱数と、合戦将棋型の時計だけは s のまま続ける
    public void WriteTo(MatchSnapshot s)
    {
        s.current = (int)PlayerType.Player1;
        s.turnNumber = 1;
        s.moveNumber = 1;
        s.extraTurn = false;
        s.gameOver = false;
        s.draw = false;
        s.winner = -1;
        s.timeStop = new TimeStopSnapshot();
        s.positions = new List<PositionSnapshot>();
        s.meteors = new List<MeteorStrike>();
        s.strikes = new List<MagicStrike>();
        s.blackHoles = new List<BlackHoleField>();
        s.cells = new List<CellSnapshot>();
        for (int x = 0; x < BoardCells.Size; x++)
        {
            for (int y = 0; y < BoardCells.Size; y++)
            {
                if (!FortressRules.IsOpen(FieldFloor, x, y)) s.cells.Add(new CellSnapshot { x = x, y = y, state = CellState.Broken, burnUntil = -1, trap = -1, wall = -1 });
            }
        }
        s.pieces = new List<PieceSnapshot>();
        int id = 0;
        foreach (PieceSnapshot p in Pieces)
        {
            if (PieceRules.IsMinion(p.type)) continue; // ボスの手下は、並べたあとに GameSystem.LoadTutorialBoard が出す（動く時刻・照準を作るため）
            p.id = ++id;
            p.held = false;
            s.pieces.Add(p);
        }
        foreach (PlayerSnapshot p in s.players)
        {
            bool mine = p.owner == (int)PlayerType.Player1;
            p.energy = mine ? Energy : 0;
            p.hand = new List<HandCount>();
            if (mine)
            {
                foreach (KeyValuePair<PieceType, int> h in Hand) p.hand.Add(new HandCount { piece = h.Key, count = h.Value });
            }
            p.loadout = mine ? new List<string>(Deck) : new List<string>();
            // 通常対局の錬成駒：課題は既定の編成（本番のはじめの 8 種）、自由練習は全部の種類
            p.hasForgePicks = mine && !AllUsable;
            p.forgePicks = p.hasForgePicks ? new List<PieceType>(RaidRules.VersusDefaultForge) : new List<PieceType>();
            p.transcendentUnlocked = mine && TranscendentUnlocked;
            p.transcendentUsed = false;
            p.worldEndSince = -1;
            p.kingShieldReadyTurn = 0;
            p.fallenInitial = new List<FallenSnapshot>();
            if (!mine) continue;
            foreach (PieceType t in Fallen) p.fallenInitial.Add(new FallenSnapshot { type = t, kind = DefeatKind.Vanish });
        }
        if (s.boss != null && s.boss.active) WriteBossTo(s, id);
    }

    // 討伐任務：ボスを開始位置に戻し、王将の被弾を 0 にする。駒の番号は 1 から振り直す
    void WriteBossTo(MatchSnapshot s, int pieceCount)
    {
        BossDef def = BossDefs.ById(BossId) ?? MatchSetup.TutorialBoss ?? s.boss.Def; // 自由練習でボスを替えたあとも、課題は入口のボスで
        BossState b = BossState.Create(def);
        b.dormant = Foeless;
        if (SkyFrom >= 0) b.skyFrom = SkyFrom;
        if (BossMaxHp > 0) b.maxHp = b.hp = BossMaxHp;
        if (BossHp > 0) b.hp = BossHp;
        b.ai.until += s.clock.time; // 時計は進んだまま続けるので、今から数える
        if (!string.IsNullOrEmpty(BossAttack))
        {
            b.ai.phase = BossAiState.Telegraph;
            b.ai.attack = BossAttack;
            b.ai.hasCells = true;
            b.ai.cells = new List<MatchSquare>(BossCells);
            b.ai.until = s.clock.time + MatchPolicy.SecToTicks(BossAttackSec);
        }
        s.boss = b;
        s.raid = new RaidState { active = true, nextPieceId = pieceCount + 1 };
        if (def.IsFortress)
        {
            // 要塞のボス：第 5 階層で、目を覚ましたところから
            s.raid.floor = FortressRules.BossFloor;
            s.raid.floorStarted = s.clock.time;
            s.raid.moon = def.IsMoon; // 月王・天空王（Match/MoonFortressEngine.cs・SkyFortressEngine.cs）
            if (def.IsSkyFort) b.moon.skyFort = FortressRules.BossFloor;
            b.ai.until = s.clock.time + MatchPolicy.SecToTicks(FortressRules.WakeSec);
        }
        foreach (PieceSnapshot p in s.pieces) p.serial = p.id;
    }
}

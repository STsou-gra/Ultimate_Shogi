// 実行できるテスト用の、UnityEngine の最小限の代わり（Unity の外で動かすため）
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace UnityEngine
{
    public struct Vector2Int : IEquatable<Vector2Int>
    {
        public int x, y;
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
        public bool Equals(Vector2Int o) => x == o.x && y == o.y;
        public override bool Equals(object o) => o is Vector2Int v && Equals(v);
        public override int GetHashCode() => x * 31 + y;
        public static bool operator ==(Vector2Int a, Vector2Int b) => a.Equals(b);
        public static bool operator !=(Vector2Int a, Vector2Int b) => !a.Equals(b);
        public static Vector2Int operator +(Vector2Int a, Vector2Int b) => new Vector2Int(a.x + b.x, a.y + b.y);
        public static Vector2Int zero => new Vector2Int(0, 0);
        public override string ToString() => $"({x}, {y})";
    }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Color { public float r, g, b, a; public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; } }
    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public static float Sin(float v) => (float)Math.Sin(v);
        public static float Cos(float v) => (float)Math.Cos(v);
        public static int RoundToInt(float v) => (int)Math.Round(v);
        public static int Abs(int v) => Math.Abs(v);
        public static float Abs(float v) => Math.Abs(v);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static int Min(int a, int b) => Math.Min(a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
    }
    public static class Debug
    {
        public static void Log(object m) { }
        public static void LogWarning(object m) => Console.WriteLine("WARN " + m);
    }
    // JsonUtility と同じく public なフィールドだけを書き出す（プロパティは書き出さない）
    public static class JsonUtility
    {
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            IncludeFields = true,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { FieldsOnly } },
        };
        static void FieldsOnly(JsonTypeInfo info)
        {
            if (info.Kind != JsonTypeInfoKind.Object) return;
            for (int i = info.Properties.Count - 1; i >= 0; i--)
            {
                if (!(info.Properties[i].AttributeProvider is FieldInfo f) || f.IsNotSerialized) info.Properties.RemoveAt(i);
            }
        }
        public static string ToJson(object o, bool pretty = false) => JsonSerializer.Serialize(o, o.GetType(), Options);
        public static T FromJson<T>(string json) { try { return JsonSerializer.Deserialize<T>(json, Options); } catch (JsonException e) { throw new ArgumentException("JSON parse error: " + e.Message); } } // Unity も ArgumentException
    }
}

public enum PieceType { King, Rook, Bishop, GoldGeneral, SilverGeneral, Knight, Lance, Pawn, Gunpowder, Sniper, Bird, Giant, Kooni, GunFu, GunJu, Bouheki, Banpei, BossAkaoni, BossDaishogun, BossMaou, BossHiryu, MoonGiant, MoonSword, MoonSniper, MoonShield, MoonSpear, MoonRyuou, MoonRyuma, MoonBit, MoonAkaoni, MoonDaishogun, MoonMaou, MoonHiryu, SkyAngel, SkySniper, SkyWarrior, SkyHisha, SkyKaku, SkyCherub }
public enum PlayerType { Player1, Player2 }
// RingMenu.cs が使う列挙（本体は InputSeat.cs。InputSystem に依存するので複製している。値を変えたらこちらも合わせる）
public enum SeatAction { Up, Down, Left, Right, Ok, Cancel, Hand, Special, Release, Orient, NoPromote, ForgeMenu, MagicMenu, MenuPrev, MenuNext, ForgeRing, MagicRing, Attack }
// MatchSnapshot.cs が使う列挙（本体は Match/TimeStopState.cs。Unity の型に依存するので複製している。値を変えたらこちらも合わせる。DefeatKind は MatchState.cs をそのまま使う）

// GameObject の駒の代わり：動きの形は main の各駒のクラス（oracle）で判定する
public class GamePiece
{
    public PieceType type;
    public PlayerType player;
    public int X { get; set; }
    public int Y { get; set; }
    public bool isPromoted, isUndead, hasShield, hasPhalanx, hasWing, IsInitial;
    public int cooldownUntilTick; // 合戦将棋型の連打の間隔（MatchPolicy が読む）
    public int moveCount;
    public bool hasCounter;
    public int invincibleUntil; // 無敵の期限（0 = 無敵でない）
    public int counterUntil;
    public int stuckUntil;
    public int hp; // 巨人の HP
    public BoardCells Cells { get; set; }
    public bool CanMove(int toX, int toY)
    {
        if (PieceRules.IsBlockedFor(Cells, this, toX, toY)) return false; // 本体の GamePiece.CanMove と同じ（破壊マス・壁。翼の駒は破壊マスに入れる）
        return CanMoveByReach(toX, toY);
    }
    // 本体の GamePiece.CanAttackWall と同じ
    public bool CanAttackWall(int toX, int toY)
    {
        return PieceRules.CanAttackWall(Cells, this, toX, toY) && CanMoveByReach(toX, toY);
    }
    // 本体の GamePiece.CanMoveByReach と同じ（無敵なら 2 回分の動きも）
    bool CanMoveByReach(int toX, int toY)
    {
        if (CanMoveByPattern(toX, toY)) return true;
        int dx = toX - X, dy = toY - Y;
        if (invincibleUntil <= 0 || (dx == 0 && dy == 0) || dx % 2 != 0 || dy % 2 != 0) return false;
        return CanMoveByPattern(X + dx / 2, Y + dy / 2);
    }
    bool CanMoveByPattern(int toX, int toY)
    {
        OracleBase o = Oracles.Make(type);
        o.X = X; o.Y = Y; o.player = player; o.isPromoted = isPromoted;
        return o.CanMoveByPattern(toX, toY);
    }
}

// GameBoard の代わり（ルールの判定が読む分だけ）
public class GameBoard
{
    readonly GamePiece[] boardData = new GamePiece[81];
    public BoardCells Cells { get; } = new BoardCells();
    public TimeStopState TimeStop { get; set; }
    // 本体の GameBoard.Boss と同じ（空のあるボスなら、盤のマスの情報に空の範囲を入れる）
    public BossState Boss
    {
        get => boss;
        set
        {
            boss = value;
            Cells.SkyFrom = value != null ? value.skyFrom : BoardCells.Size;
            Cells.Boss = value;
        }
    }
    BossState boss;
    public bool BossAt(int x, int y) => Boss != null && Boss.Covers(x, y);
    // 本体の GameBoard.IsShieldedByWall・IsShieldedTarget と同じ（防壁に守られた相手の駒のマスには入れない）
    public bool IsShieldedByWall(int x, int y)
    {
        if (Boss == null) return false;
        return WallRules.IsShielded((px, py) => { GamePiece q = GetPieceAt(px, py); return q != null ? q.type : (PieceType?)null; }, x, y);
    }
    public bool IsShieldedTarget(GamePiece mover, int x, int y)
    {
        GamePiece target = GetPieceAt(x, y);
        return target != null && mover != null && target.player != mover.player && !PieceRules.Detonates(mover, target) && IsShieldedByWall(x, y);
    }
    public bool PathCrossesBoss(int fromX, int fromY, int toX, int toY)
    {
        if (Boss == null || !Boss.IsAlive) return false;
        int dx = toX - fromX, dy = toY - fromY;
        if (System.Math.Abs(dx) <= 1 && System.Math.Abs(dy) <= 1) return false;
        int stepX = System.Math.Sign(dx), stepY = System.Math.Sign(dy);
        int x = fromX + stepX, y = fromY + stepY;
        for (int n = 0; n < 10 && (x != toX || y != toY); n++)
        {
            if (Boss.Covers(x, y)) return true;
            x += stepX;
            y += stepY;
        }
        return false;
    }
    public GamePiece[] GetBoardData() => boardData;
    public GamePiece GetPieceAt(int x, int y) { int i = GameHelper.CalcPanelNum(x, y); return i < 0 ? null : boardData[i]; }
    public bool HasPieceAt(int x, int y) => GetPieceAt(x, y) != null;
    public void Put(GamePiece p)
    {
        p.Cells = Cells;
        if (!PieceRules.IsGiant(p.type)) { boardData[GameHelper.CalcPanelNum(p.X, p.Y)] = p; return; }
        foreach (MatchSquare c in GiantRules.Cells(p.X, p.Y)) boardData[GameHelper.CalcPanelNum(c.x, c.y)] = p; // 巨人は 3×3（本体の GameBoard と同じ）
    }
}

// テストが盤と駒を作る入口（SnapshotSuite.Build）。Unity の Test Runner では Assets/Editor/SnapshotSuiteUnity.cs が本物の GameObject で作る
public static class TestBoards
{
    public static GameBoard NewBoard() => new GameBoard();

    public static GamePiece NewPiece(GameBoard board, PieceType type, PlayerType owner, int x, int y)
    {
        GamePiece p = new GamePiece { type = type, player = owner, X = x, Y = y };
        board.Put(p);
        return p;
    }

    public static void ReleaseAll() { } // 片付けるものはない（Unity の版は GameObject を消す）
}

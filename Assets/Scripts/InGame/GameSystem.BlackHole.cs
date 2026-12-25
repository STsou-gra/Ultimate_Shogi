using System.Collections.Generic;
using UnityEngine;

// 超常魔法「ブラックホール」の盤面の処理。GameSystem の続き（partial）。BoardSimulator.Skills.cs の SwallowByBlackHole・SwallowOpenHoles・TickBlackHoles と同じ
//
//  ・穴が開ききったときに、5×5（MatchConfig.BlackHoleRadius）の駒と、炎上・落とし穴・壁を飲み込む
//    （合戦将棋型は発動から BlackHoleOpenSec 秒後の TickBlackHoles。本将棋型・時間停止中・版 13 までの棋譜は、発動したときに BlackHoleEffect から）
//  ・そのまま対局が終わるまで開き続け、あとから範囲に入った駒・できた炎上なども飲み込む：
//    本将棋型は行動・自動行動のたび（SwallowOpenHoles）、合戦将棋型は RealtimeTick から毎 tick（TickBlackHoles）。停止世界の間は止まる
//  ・討伐任務（盤上にボスがいる対局）だけは BlackHoleSec 秒（対局の時間）で消える。その間、ボスへ BlackHoleHitSec ごとにダメージを与えて
//    中心へ引き寄せる（ボスの分は BossEngine.BlackHoleTick）
// ここを変えたら、BoardSimulator.Skills.cs も同じように変えること
public partial class GameSystem
{
    // 今飲み込んでいるブラックホールの中心（PieceDefeated・Cells.Changed の中で、吸い込まれる演出が読む）
    public Vector2Int SwallowCenter { get; private set; }

    // ブラックホールを開いたままにする。討伐任務の停止世界の間は、1 回飲み込んで消える（null）。
    // 合戦将棋型は、穴が開ききってから飲み込み始める（opening = true。呼び出し側は飲み込まない）
    public BlackHoleField OpenBlackHole(int x, int y, PlayerType owner, out bool opening)
    {
        int ticks = timeStop != null ? 0 : Policy.BlackHoleOpenTicks;
        opening = ticks > 0;
        if (IsRaid && timeStop != null) return null;
        BlackHoleField hole = BlackHoleField.Open(Policy.Now + ticks, x, y, owner, IsRaid);
        match.BlackHoles.Add(hole);
        return hole;
    }

    // 開いているブラックホールを 1 tick 進める（合戦将棋型）。1 つでも開いていたら true
    bool TickBlackHoles()
    {
        EraseBlackHolesNearInvincible();
        if (match.BlackHoles.Count == 0) return false;
        for (int i = 0; i < match.BlackHoles.Count;)
        {
            BlackHoleField hole = match.BlackHoles[i];
            if (Policy.Now < hole.since) // まだ開ききっていない
            {
                i++;
                continue;
            }
            SwallowPieces(hole.x, hole.y);
            SwallowCells(hole.x, hole.y);
            if (bossHost != null && Policy.Now > hole.since) BossEngine<GamePiece>.BlackHoleTick(bossHost, hole);
            if (Policy.Now >= hole.until) match.BlackHoles.RemoveAt(i);
            else i++;
        }
        return true;
    }

    // 本将棋型：開いているブラックホールが、範囲に入った駒・マスの状態を飲み込む（行動・自動行動のたびに呼ぶ）。
    // 何か飲み込んだら true（呼び出し側は、吸い込まれる演出 MagicFx.BlackHolePullTime を待つ）
    bool SwallowOpenHoles()
    {
        if (match == null || IsRealtime || timeStop != null || !IsInTurn) return false;
        EraseBlackHolesNearInvincible();
        int n = 0;
        foreach (BlackHoleField hole in match.BlackHoles) n += SwallowPieces(hole.x, hole.y) + SwallowCells(hole.x, hole.y);
        if (n > 0) Debug.Log($"ブラックホールが {n} つ飲み込んだ");
        return n > 0;
    }

    // (x, y) を中心とした 5×5 の駒を、敵味方問わず飲み込む（王将は残る）。飲み込んだ数を返す。
    // 攻撃ではなく丸ごと飲み込むので、盾・巨人と防壁の HP・防壁の後ろの守りは効かず、火薬も爆発しない。手下はほかの倒し方と同じくエナジーになる
    public int SwallowPieces(int x, int y)
    {
        SwallowCenter = new Vector2Int(x, y);
        int n = 0;
        foreach (GamePiece q in MagicKit.PiecesIn(gameBoard, MagicKit.SquareArea(x, y, MatchConfig.BlackHoleRadius)))
        {
            if (q.type == PieceType.King || !IsOnBoard(q)) continue;
            PieceDefeat defeat = new PieceDefeat(q, DefeatKind.Vanish, null, BlackHoleEffect.Reason);
            if (IsDefeatIntercepted(defeat)) continue;
            GainMinionEnergy(defeat);
            RemoveDefeatedPiece(defeat);
            n++;
        }
        if (n > 0) boardChangedThisStep = true;
        return n;
    }

    // (x, y) を中心とした 5×5 の炎上・落とし穴・壁を飲み込む（通常のマスに戻る。破壊マスは変わらない）。飲み込んだ数を返す
    public int SwallowCells(int x, int y)
    {
        if (Cells == null) return 0;
        SwallowCenter = new Vector2Int(x, y);
        int n = 0;
        foreach (Vector2Int c in MagicKit.SquareArea(x, y, MatchConfig.BlackHoleRadius))
        {
            if (Cells.Swallow(c.x, c.y)) n++;
        }
        if (n > 0) boardChangedThisStep = true;
        return n;
    }

    // ブラックホールがまだ開いているか（時間が来た・階層の移動や局面の読み込みで消えたら false）
    public bool IsBlackHoleOpen(BlackHoleField hole) => match != null && match.BlackHoles.Contains(hole);
}

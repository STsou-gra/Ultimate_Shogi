using System.Collections;
using UnityEngine;

// 通常対局・棋士戦の決着：最後の王将が取られた瞬間のスローモーション。GameSystem の続き（partial）。
//
//  ・相手の最後の王将を取った（取られた）ら、駒が当たる少し前から KingFallSlowmoSec 秒（実時間）時間をゆっくりにし、
//    終わってから結果画面へ移る（勝ち・負けどちらでも、移動・必殺技・狙撃・時間停止の予定のどの取り方でも同じ）
//  ・見た目（叩いた光 → 王将が震える → 弾き飛ばされて取られる）は BasicMoveFx.KingFall。時間は Time.timeScale に従う
//  ・棋士戦（討伐任務の本将棋型のボス）でも、勝ち（討伐成功）・負け（討伐失敗）どちらでも同じ演出を出す
//  ・盤上のボスと戦う討伐任務では使わない（討伐成功のスローモーションは GameSystem.Boss.cs）。詰み・千日手など、王将を取らない決着でも使わない
//  ・盤面・勝敗のデータは今までどおりすぐ変わる（ここは結果画面へ移る時期と、時間の速さだけを変える）
public partial class GameSystem
{
    // スローモーションの長さ（実時間の秒）と、その間の時間の速さ
    public const float KingFallSlowmoSec = 5f;
    const float KingFallTimeScale = 0.25f;
    // 駒が当たる何秒前（ゲーム内の秒）からゆっくりにするか
    const float KingFallLeadSec = 0.25f;

    private KingFallInfo kingFall;     // 決着の取り（まだなければ null）
    private bool kingFallPlaying;      // 演出の途中か（始まるのを待っている間も含む）
    private bool kingFallSlowed;       // 時間をゆっくりにしている間か

    // 決着になった王将の取りなら、その情報（違えば null）。演出（BasicMoveFx・SpecialMoveFx・NewPieceFx）が PieceDefeated の中で見る
    public KingFallInfo KingFallOf(PieceDefeat defeat)
    {
        return kingFall != null && kingFall.Defeat == defeat ? kingFall : null;
    }

    // 取りの直前（CapturePiece から）：最後の王将が取られるなら、スローモーションを予約する
    void BeginKingFall(PieceDefeat defeat, GamePiece attacker)
    {
        if (kingFall != null || defeat.Type != PieceType.King) return;
        if (IsTutorial) return; // チュートリアル：何度も王将を取るので、決着の演出は出さない
        if (match == null || match.Policy.IsRaid) return; // 盤上のボスと戦う討伐任務（棋士戦は IsRaid ではない）
        if (HasOtherKing(defeat.Piece)) return; // 王将が 2 枚以上ある：対局は続く

        // 駒が当たる時刻：必殺技などの時間軸 ／ 狙撃の着弾 ／ 移動して着くころ
        float hit = ActiveSpecial != null ? Mathf.Max(0f, ActiveSpecial.HitTime)
            : isSnipeCapture || attacker == null ? captureFxDelay
            : MoveArrivalDelay(attacker) * 0.9f;

        // 叩かれて押される向き（盤のローカル座標）
        Vector2 push = Vector2.zero;
        if (ActiveSpecial != null) push = new Vector2(ActiveSpecial.HitDirection.y, ActiveSpecial.HitDirection.x);
        else if (attacker != null) push = GameHelper.CalcPanelLocation(defeat.X, defeat.Y) - GameHelper.CalcPanelLocation(attacker.X, attacker.Y);

        kingFall = new KingFallInfo(defeat, hit, push.normalized);
        kingFallPlaying = true;
        StartCoroutine(KingFallSlowmo(hit - KingFallLeadSec));
    }

    bool HasOtherKing(GamePiece king)
    {
        foreach (GamePiece p in gameBoard.GetBoardData())
        {
            if (p != null && p != king && p.player == king.player && p.type == PieceType.King) return true;
        }
        return false;
    }

    IEnumerator KingFallSlowmo(float wait)
    {
        if (wait > 0f) yield return new WaitForSeconds(wait);
        kingFallSlowed = true;
        // 棋譜の再生の終わり（EndReplay）などで速さが戻されても続くよう、毎フレーム設定する。処理落ちの 1 フレームで演出を飛ばさないよう上限を付ける
        for (float t = 0f; t < KingFallSlowmoSec; t += Mathf.Min(Time.unscaledDeltaTime, 0.1f))
        {
            while (userPaused && !IsRealtime) yield return null; // 本将棋型の一時停止中は、時間を止めたまま待つ
            Time.timeScale = KingFallTimeScale;
            yield return null;
        }
        EndKingFallSlowmo();
        kingFallPlaying = false;
    }

    void EndKingFallSlowmo()
    {
        if (!kingFallSlowed) return;
        kingFallSlowed = false;
        Time.timeScale = replay != null ? replay.Speed : 1f;
    }

    // 対局が終わった：決着の演出を見せ終わってから結果画面へ
    IEnumerator ResultAfterKingFall()
    {
        ClearSelectionForKingFall();
        while (kingFallPlaying) yield return null;
        sceneManager.GameOver();
    }

    // 選んでいた駒の光・暗転・持ち駒のパネルを片付ける（演出の間、残って見えないように）
    void ClearSelectionForKingFall()
    {
        if (IsRealtime)
        {
            foreach (InputSeat s in realtimeSeats) ResetSeatSelection(s.Owner.Value, "", true);
            return;
        }
        ResetSelectionState();
        ResetDirectMenus(); // 棋士戦：錬成・魔法のメニュー（王将の近くのリング）も閉じる
    }

    // シーンを離れる（GameSystem.OnDestroy から）：途中なら速さを戻す
    void OnDestroyKingFall()
    {
        if (!kingFallSlowed) return;
        kingFallSlowed = false;
        Time.timeScale = 1f;
    }
}

// 決着になった王将の取り
public class KingFallInfo
{
    public PieceDefeat Defeat { get; }
    public float HitDelay { get; }  // 駒が当たるまでの秒（Time.timeScale に従う）
    public Vector2 Push { get; }    // 叩かれて押される向き（盤のローカル座標。分からなければ (0, 0)）

    public KingFallInfo(PieceDefeat defeat, float hitDelay, Vector2 push)
    {
        Defeat = defeat;
        HitDelay = hitDelay;
        Push = push;
    }
}

using UnityEngine;

// 対局開始の演出（CutInEffect.PlayOpeningAsync の「対局開始！」）。GameSystem の続き（partial）。
//
//  ・どの戦闘型・モードでも、対局の最初に 1 回だけ出す
//  ・演出の間は操作を受け付けない（IsBusy・CanSeatOperate）。合戦将棋型は時間も進めない（AdvanceRealtime）
//  ・例外：討伐任務（合戦将棋型）は、「対局開始！」が出ている間も王将だけ動かせる（UpdateOpeningKing）。
//    時間は 0 のままなので、エナジーは増えず、ボス・味方の CPU も動かない。攻撃・錬成・魔法はできない（IsOpeningKingMove だけを通す）。
//    移動は tick 0 の行動として棋譜に残る。tick 0 の王将の移動には連打の間隔を付けず（MatchPolicy.WaivesKingCooldown）、
//    代わりに入力の側で実時間の間隔を空ける（MoveKingByInput の openingKingReadyAt）
//  ・ロード中の画面（SceneTransition）が明けてから始める。棋士戦の説明（KishiTutorialView）が開いていれば、閉じてから出す
//  ・討伐任務：「対局開始！」の前に、ボスの登場演出（BossIntroView）を流す。この間は王将も動かせない。
//    要塞は、最上階に着いてボスが現れたとき（FloorStart）に流す（対局の途中なので「対局開始！」は出さない）。
//    見た目だけで、対局の時間も乱数も進まない。棋譜の再生とチュートリアルでは流さない
//  ・一時停止・ルール説明・棋譜メニューの間は、どの戦闘型でも演出をその場で止める（UpdateOpeningHold）
public partial class GameSystem
{
    private bool isShowingOpening = false;
    public bool IsShowingOpening => isShowingOpening;

    private bool isOpeningCutInVisible = false; // 「対局開始！」の文字が出ている間（ロード中の画面が明けるのを待っている間は違う）
    private float openingKingReadyAt = 0f;       // tick 0 で動いた王将が、次に動けるようになる時刻（Time.unscaledTime）

    // 演出を止めているか。演出は Time.timeScale に従うので、止めている間は 0 にする
    // （合戦将棋型の一時停止は、ふだんは時間（tick）だけを止めて、Time.timeScale は変えない）
    private bool isOpeningHeld = false;
    public bool IsOpeningHeld => isOpeningHeld;

    // 対局中の毎フレームと、一時停止・再開したとき（SetPaused）に呼ぶ
    void UpdateOpeningHold()
    {
        bool hold = isShowingOpening && CanPause
            && (userPaused || RulesOverlayView.IsBlockingInput || KifuMenuView.IsBlockingInput || (IsRealtime && !Application.isFocused));
        if (hold == isOpeningHeld) return;
        isOpeningHeld = hold;
        Time.timeScale = hold ? 0f : replay != null ? replay.Speed : 1f;
    }

    // 今、対局開始の演出の間に王将を動かせるか（版 12 までの棋譜の決まりで進めている対局は動かせない）
    bool CanMoveKingInOpening => isOpeningCutInVisible && IsInTurn && IsRaid && IsRealtime && !Policy.NoOpeningMoves
        && !IsReplaying && !IsRealtimePaused && !KifuMenuView.IsBlockingInput && !KishiTutorialView.IsBlockingInput;

    // a が、対局開始の演出の間でもできる行動か：プレイヤーの王将の、攻撃にならない移動だけ（PlanAction から）
    bool IsOpeningKingMove(MatchAction a)
    {
        if (!CanMoveKingInOpening || a.type != MatchActionType.Move || !a.from.IsOnBoard || !a.to.IsOnBoard) return false;
        GamePiece p = gameBoard.GetPieceAt(a.from.x, a.from.y);
        return p != null && p.type == PieceType.King && Policy.IsPlayerSeat(p.player) && !IsKingAttack(p, a.to.x, a.to.y);
    }

    // 対局開始の演出の間の毎フレーム（HandleRealtimeUpdate から）：王将の移動だけを受け付け、時間を進めずにその場で実行する
    void UpdateOpeningKing()
    {
        if (!CanMoveKingInOpening) return;
        InputSeat s = SeatOf(PlayerType.Player1);
        if (!UsesDirectKing(s)) return;
        UseSeat(PlayerType.Player1);
        SetDirectCursorVisible(s, false);
        MoveKingByInput(s);
        RunRealtimeQueue();
    }

    // ボスの登場演出を流す対局か
    public bool WantsBossIntro => !IsReplaying && !IsTutorial && (IsRaid || IsShogiBoss);

    BossIntroView PrepareBossIntro()
    {
        BossDef def = IsShogiBoss ? shogiBoss : BossDefinition;
        return BossIntroView.Prepare(this, gameBoard, def, IsShogiBoss ? Policy.KishiLevel : def.Level);
    }

    // 要塞の最上階に着いた：時間を止めて、ボスの登場演出を流す（OnBossEvent の FloorStart から）
    async void PlayFortressBossIntro()
    {
        if (!WantsBossIntro || isShowingOpening) return;
        isShowingOpening = true;
        try
        {
            await PrepareBossIntro().PlayAsync(destroyCancellationToken);
        }
        catch (System.OperationCanceledException)
        {
            // シーンを離れた
        }
        finally
        {
            isShowingOpening = false;
        }
    }

    async void PlayOpening()
    {
        if (IsTutorial) return; // チュートリアル：対局は始まらないので出さない（説明から始まる）
        isShowingOpening = true;
        try
        {
            BossIntroView intro = WantsBossIntro && !IsFortress ? PrepareBossIntro() : null; // ロード中の画面が明ける前に、ボスを隠しておく
            // シーンを読み込んだ直後の重いフレームで演出が飛ばないように、少し待つ（棋士戦の説明もこの間に開く）
            for (int i = 0; i < 3; i++) await Awaitable.NextFrameAsync(destroyCancellationToken);
            while (SceneTransition.IsBusy || KishiTutorialView.IsBlockingInput) await Awaitable.NextFrameAsync(destroyCancellationToken);
            if (intro != null) await intro.PlayAsync(destroyCancellationToken);
            isOpeningCutInVisible = true;
            await CutInEffect.Instance.PlayOpeningAsync("対局開始！", destroyCancellationToken);
        }
        catch (System.OperationCanceledException)
        {
            // シーンを離れた
        }
        finally
        {
            isOpeningCutInVisible = false;
            isShowingOpening = false;
        }
    }
}

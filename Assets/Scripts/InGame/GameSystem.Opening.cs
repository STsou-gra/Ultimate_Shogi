using UnityEngine;

// 対局開始の演出（CutInEffect.PlayOpeningAsync の「対局開始！」）。GameSystem の続き（partial）。
//
//  ・どの戦闘型・モードでも、対局の最初に 1 回だけ出す
//  ・演出の間は操作を受け付けない（IsBusy・CanSeatOperate）。合戦将棋型は時間も進めない（AdvanceRealtime）
//  ・ロード中の画面（SceneTransition）が明けてから始める。棋士戦の説明（KishiTutorialView）が開いていれば、閉じてから出す
public partial class GameSystem
{
    private bool isShowingOpening = false;
    public bool IsShowingOpening => isShowingOpening;

    async void PlayOpening()
    {
        isShowingOpening = true;
        try
        {
            // シーンを読み込んだ直後の重いフレームで演出が飛ばないように、少し待つ（棋士戦の説明もこの間に開く）
            for (int i = 0; i < 3; i++) await Awaitable.NextFrameAsync(destroyCancellationToken);
            while (SceneTransition.IsBusy || KishiTutorialView.IsBlockingInput) await Awaitable.NextFrameAsync(destroyCancellationToken);
            await CutInEffect.Instance.PlayOpeningAsync("対局開始！", destroyCancellationToken);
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
}

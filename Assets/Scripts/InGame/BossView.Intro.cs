using UnityEngine;

// ボスの登場演出（BossIntroView）の間の、ボスの体の動き（BossView の続き。partial）。
//  ・BeginIntro：演出が始まるまで絵を隠す → SetIntroDrop：上から落ちてくる → LandIntro：着地してつぶれる → RoarIntro：膨らんで震える → EndIntro
// 見た目だけで、ボスのいるマスは変えない
public partial class BossView
{
    private const float IntroRise = 9f;     // 落ち始める高さ（マス。画面の上の外）
    private const float IntroLift = 0.55f;  // 落ち始めの浮き（近くに見えるぶんの大きさ・影の薄さ。跳躍の頂点 = 1）

    private bool introHidden;               // まだ現れていない
    private float introDrop;                // 落ちてくる途中の高さ（1 = 画面の上の外・0 = 地面）
    private float roarTime, roarSec;        // 雄たけびの残り・長さ（秒）

    public bool IsMain => !IsExtra;

    public void BeginIntro()
    {
        introHidden = true;
        introDrop = 1f;
    }

    public void SetIntroDrop(float drop)
    {
        introHidden = false;
        introDrop = Mathf.Clamp01(drop);
    }

    public void LandIntro()
    {
        SetIntroDrop(0f);
        bossLift = 0f;
        squashTime = SquashSec;
    }

    public void RoarIntro(float sec)
    {
        roarTime = roarSec = sec;
    }

    public void EndIntro()
    {
        introHidden = false;
        introDrop = 0f;
        roarTime = 0f;
        auraEntered = true; // 登場の落雷は、この演出の中で見せた
    }

    // 雄たけびで膨らむ倍率（吸い込んでから一気に膨らみ、戻る）
    float UpdateRoar(float dt)
    {
        if (roarTime <= 0f) return 1f;
        roarTime = Mathf.Max(0f, roarTime - dt);
        shakeTime = Mathf.Max(shakeTime, 0.28f); // 震え続ける
        float k = 1f - roarTime / roarSec;
        return 1f + 0.16f * Mathf.Clamp01(k * 8f) * Mathf.Clamp01((1f - k) * 4f);
    }
}

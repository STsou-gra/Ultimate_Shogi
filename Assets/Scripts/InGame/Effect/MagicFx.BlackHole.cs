using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DG.Tweening;

// 超常魔法「ブラックホール」の演出。MagicFx の続き（partial）
//
//  穴が開く（光を吸い込みながら広がる）→ 3×3 の黒い穴のまわりを光の渦（降着円盤）が回り、5×5 から塵が渦を巻いて吸い込まれ続ける
//  飲み込まれた駒（写し）は、渦を巻きながら中心へ引き込まれて縮んで消える
//  開いている間（GameSystem.IsBlackHoleOpen）ずっと出し、消えたらしぼむ。一時停止・停止世界の間は渦も止まる。
//  基本対戦・棋士戦では対局が終わるまで残るので、中に入った王将や選択中のマスが見えるように駒より奥に出し、塵も控えめにする
public partial class MagicFx
{
    public const float BlackHoleOpenTime = 0.6f;   // 開くまで（このあと駒を飲み込む）
    public const float BlackHolePullTime = 0.75f;  // 駒が中心へ引き込まれる時間
    public const float BlackHoleCloseTime = 0.45f; // しぼんで消える時間

    public static readonly Color BlackHoleColor = Hex(0x9c4dff);
    private static readonly Color[] BlackHoleDust = { Hex(0xd1a6ff), Hex(0x9c4dff), Hex(0xffb74d), Color.white };

    // 描画順：残り続ける穴と範囲の色は、マスのハイライト（2）・カーソル（5）・駒（10）より奥（ずっと残るので、移動先の印を隠さない）。
    // 5 枚とも同じ描画順にして、重なりは z でつける。討伐任務の範囲の色も駒より奥。
    // 討伐任務の穴は駒・ボスより手前で、ボスの技の名前と残り秒（BossView の 40）・ダメージの数字（45）より奥。
    // 討伐任務では 5 秒出し続けるので、よけるための表示を隠さない
    private const int BlackHoleZoneOrder = 4;
    private const int BlackHoleUnderOrder = 1;
    private const float BlackHoleLayerZ = -0.002f;
    private const int BlackHoleOrder = 30;

    // 開いている間の渦の速さ（度 / 秒）・塵を出す間隔（秒）
    private const float BlackHoleSpin = 230f;
    private const float BlackHoleDustEvery = 0.03f;
    private const float BlackHoleCalmDustEvery = 0.12f; // 残り続ける穴の、開ききったあと

    // time 秒後に center へブラックホールを出す。hole は開いている穴（消えるまで出し続ける）。null なら 1 回飲み込んで閉じる
    public void BlackHole(Vector2Int center, float time, BlackHoleField hole = null)
    {
        At(time, () => StartCoroutine(BlackHoleRoutine(center, hole)));
    }

    IEnumerator BlackHoleRoutine(Vector2Int center, BlackHoleField hole)
    {
        if (gameBoard == null) yield break;
        List<Vector2Int> area = MagicKit.SquareArea(center.x, center.y, MatchConfig.BlackHoleRadius);
        Vector3 pos = CellWorld(center.x, center.y);
        bool stays = hole != null && hole.IsForever;
        int order = stays ? BlackHoleUnderOrder : BlackHoleOrder, step = stays ? 0 : 1;
        float core = MatchConfig.BlackHoleCoreRadius * 2 + 1;   // 穴の大きさ（マス）
        float reach = MatchConfig.BlackHoleRadius + 0.5f;       // 吸い込む範囲（中心からのマス）

        // 吸い込む範囲（5×5）を薄い紫で塗る
        Transform zone = AreaCells(area, BlackHoleColor, 0f, out SpriteRenderer[] zoneCells);
        foreach (SpriteRenderer sr in zoneCells) sr.sortingOrder = stays ? BlackHoleUnderOrder : BlackHoleZoneOrder;

        // 穴：外側の光 → 渦（2 枚を違う速さで回す）→ 黒い穴 → 縁の光
        Transform root = new GameObject("BlackHole").transform;
        root.SetParent(gameBoard.transform, false);
        Vector2 p = GameHelper.CalcPanelLocation(center.x, center.y);
        root.localPosition = new Vector3(p.x, p.y, -0.1f);
        SpriteRenderer halo = CreateChild(root, MagicSprites.Glow, WithAlpha(BlackHoleColor, 0.4f), order);
        SpriteRenderer outer = CreateChild(root, MagicSprites.BlackHoleSwirl, WithAlpha(BlackHoleColor, 0.75f), order + step);
        SpriteRenderer inner = CreateChild(root, MagicSprites.BlackHoleSwirl, Hex(0xffcc80), order + step * 2);
        SpriteRenderer disc = CreateChild(root, MagicSprites.BlackHoleCore, Color.white, order + step * 3);
        outer.transform.localPosition = new Vector3(0f, 0f, BlackHoleLayerZ);
        inner.transform.localPosition = new Vector3(0f, 0f, BlackHoleLayerZ * 2f);
        disc.transform.localPosition = new Vector3(0f, 0f, BlackHoleLayerZ * 3f);
        FitTo(halo, core * 1.9f);
        FitTo(outer, core * 1.45f);
        FitTo(inner, core * 1.12f);
        FitTo(disc, core * 0.72f);
        root.localScale = Vector3.zero;

        fx.Shake(16f, BlackHoleOpenTime);
        if (newPieceFx != null) newPieceFx.Flash(Hex(0x12002b), 0.55f, 0.9f);
        Implode(pos, 46, reach * 1.25f * BoardUnit, BlackHoleDust, BlackHoleOpenTime, 0.26f);

        float age = 0f, dust = 0f, angle = 0f;
        float life = BlackHoleOpenTime + BlackHolePullTime; // 1 回だけ飲み込む穴が閉じ始めるまで
        while (hole != null ? IsShowing(hole) : age < life)
        {
            yield return null;
            float dt = hole != null && IsBoardStill() ? 0f : Time.deltaTime; // 停止世界・一時停止の間は渦も止まる
            age += dt;
            angle += dt * BlackHoleSpin;
            float open = Mathf.Clamp01(age / BlackHoleOpenTime);
            float scale = 1f - (1f - open) * (1f - open);
            float pulse = 1f + 0.05f * Mathf.Sin(age * 9f);
            root.localScale = Vector3.one * (scale * pulse);
            outer.transform.localRotation = Quaternion.Euler(0f, 0f, -angle * 0.55f);
            inner.transform.localRotation = Quaternion.Euler(0f, 0f, -angle);
            foreach (SpriteRenderer sr in zoneCells) sr.color = WithAlpha(BlackHoleColor, open * (0.2f + 0.06f * Mathf.Sin(age * 6f)));

            float every = stays && age > life ? BlackHoleCalmDustEvery : BlackHoleDustEvery;
            for (dust += dt; dust >= every; dust -= every) SpiralDust(pos, reach * BoardUnit);
        }

        // しぼんで消える
        Vector3 from = root.localScale;
        for (float t = 0f; t < 1f;)
        {
            yield return null;
            t = Mathf.Min(1f, t + Time.deltaTime / BlackHoleCloseTime);
            root.localScale = from * (1f - t * t);
            root.localRotation = Quaternion.Euler(0f, 0f, -t * 240f);
            foreach (SpriteRenderer sr in zoneCells) sr.color = WithAlpha(BlackHoleColor, 0.2f * (1f - t));
        }
        fx.Shockwave(pos, BlackHoleColor, 5f, 0.45f);
        PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
        burst.count = 26; burst.colors = BlackHoleDust; burst.speed = 260f * PX; burst.life = 0.5f; burst.size = 0.2f;
        fx.Burst(pos, burst);
        Destroy(root.gameObject);
        if (zone != null) Destroy(zone.gameObject);
    }

    // 開いている穴をまだ出しておくか（勝敗がついたら、穴のデータは残っていても閉じる）
    bool IsShowing(BlackHoleField hole) => gameSystem != null && gameSystem.IsInTurn && gameSystem.IsBlackHoleOpen(hole);

    // 対局の時間が止まっているか（停止世界・一時停止）
    bool IsBoardStill() => gameSystem != null && (gameSystem.IsTimeStopped || gameSystem.IsRealtimePaused);

    // 盤の 1 マスのワールドでの大きさ
    float BoardUnit => gameBoard != null ? BoardWorldVector(Vector2.right).magnitude : 1f;

    // スプライトを、盤の size マスの大きさにする
    static void FitTo(SpriteRenderer sr, float size)
    {
        float w = sr.sprite.bounds.size.x;
        sr.transform.localScale = Vector3.one * (w > 0f ? size / w : 1f);
    }

    // 範囲の縁から、斜めに渦を巻く向きで吸い込まれる塵 1 粒
    void SpiralDust(Vector3 pos, float radius)
    {
        float a = Random.value * Mathf.PI * 2f;
        float life = Random.Range(0.35f, 0.6f);
        Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        Vector2 side = new Vector2(dir.y, -dir.x);
        float d = radius * Random.Range(0.7f, 1.1f);
        PieceFx.ParticleOptions o = PieceFx.ParticleOptions.Default;
        o.color = BlackHoleDust[Random.Range(0, BlackHoleDust.Length)];
        o.velocity = (-dir * d + side * (d * 0.35f)) / life;
        o.drag = 1f;
        o.life = life;
        o.size = Random.Range(0.1f, 0.24f);
        fx.Particle(pos + (Vector3)(dir * d - side * (d * 0.35f)), o);
    }

    // 飲み込まれた駒の写しが、delay 秒後から渦を巻いて中心 GameSystem.SwallowCenter へ引き込まれ、縮んで消える
    void SwallowGhost(PieceDefeat defeat, float delay)
    {
        if (defeat.Piece == null || newPieceFx == null || gameSystem == null) return;
        GameObject ghost = newPieceFx.CreateGhost(defeat.Piece, true);
        if (ghost == null) return;
        Transform gt = ghost.transform;
        foreach (SpriteRenderer sr in ghost.GetComponentsInChildren<SpriteRenderer>(true)) sr.sortingOrder += fxOrder; // 穴より手前で吸い込まれる
        Vector2 center = GameHelper.CalcPanelLocation(gameSystem.SwallowCenter.x, gameSystem.SwallowCenter.y);
        Vector3 from = gt.localPosition, scale = gt.localScale;
        Vector2 home = GameHelper.CalcPanelLocation(defeat.X, defeat.Y);
        Vector3 start = new Vector3(home.x, home.y, from.z); // 動いて入った駒は、入ったマスまで動いてから吸い込まれる
        Quaternion rot = gt.localRotation;
        Vector2 arm = (Vector2)start - center;
        float turn = Random.Range(200f, 300f);
        Sequence seq = DOTween.Sequence().SetLink(ghost);
        if (delay > 0f) seq.AppendInterval(delay);
        if ((from - start).sqrMagnitude > 0.01f) seq.Append(gt.DOLocalMove(start, 0.18f).SetEase(Ease.OutQuad));
        seq.Append(DOVirtual.Float(0f, 1f, BlackHolePullTime, t =>
        {
            if (gt == null) return;
            float k = t * t; // はじめはゆっくり、中心に近いほど速い
            Vector2 at = center + (Vector2)(Quaternion.Euler(0f, 0f, -turn * k) * (arm * (1f - k)));
            gt.localPosition = new Vector3(at.x, at.y, start.z);
            gt.localRotation = rot * Quaternion.Euler(0f, 0f, -turn * 1.5f * k);
            gt.localScale = scale * Mathf.Lerp(1f, 0.05f, k);
        }).SetEase(Ease.Linear));
        seq.OnComplete(() => { if (ghost != null) Destroy(ghost); });
    }
}

public static partial class MagicSprites
{
    private static Sprite blackHoleCore, blackHoleSwirl;

    // 黒い穴（縁だけ細く光る）
    public static Sprite BlackHoleCore => blackHoleCore != null ? blackHoleCore : (blackHoleCore = Make(256, 0.5f, (ux, uy) =>
    {
        float r = Mathf.Sqrt(ux * ux + uy * uy); // 0 = 中心 〜 1 = 画像の縁
        float rim = Mathf.Exp(-Mathf.Pow((r - 0.88f) / 0.035f, 2f));
        float body = Mathf.Clamp01((0.9f - r) / 0.03f);
        Color c = Color.Lerp(new Color(0.01f, 0f, 0.03f), new Color(1f, 0.86f, 0.62f), rim);
        c.a = Mathf.Clamp01(Mathf.Max(body, rim));
        return c;
    }, FilterMode.Bilinear));

    // 渦（3 本の腕が外へほどけていく。白。色は SpriteRenderer で付ける）
    public static Sprite BlackHoleSwirl => blackHoleSwirl != null ? blackHoleSwirl : (blackHoleSwirl = Make(256, 0.5f, (ux, uy) =>
    {
        float r = Mathf.Sqrt(ux * ux + uy * uy);
        if (r >= 1f || r < 0.001f) return new Color(1f, 1f, 1f, 0f);
        float a = Mathf.Atan2(uy, ux);
        float arm = 0.5f + 0.5f * Mathf.Cos(3f * (a + 2.6f * Mathf.Log(r)));
        float fade = Mathf.Clamp01((1f - r) / 0.45f) * Mathf.Clamp01((r - 0.25f) / 0.2f);
        return new Color(1f, 1f, 1f, Mathf.Clamp01(fade * (0.18f + 0.82f * arm * arm)));
    }, FilterMode.Bilinear));
}

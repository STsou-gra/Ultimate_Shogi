using System.Collections.Generic;
using System.Threading;
using UnityEngine;

// 鬼王シリーズ（赤鬼王・黄鬼王・黒鬼王）だけの登場演出（BossIntroView の続き。partial）。
//  1. 小鬼 6 体が、逆ハの字（＼ ／。先頭が手前の中央・後ろほど外側）の隊列で、盤の奥から砂ぼこりを上げて走ってくる
//  2. 隊列が止まると、その真ん中に鬼王が降ってくる（DropBoss）。小鬼は衝撃で外へはね飛ばされる
//  3. 雄たけびに合わせて、小鬼も跳ねて騒ぐ
//  4. 名前の帯が閉じる前に、左右へ走り去る（盤には残らない）
//  ・EX-HARD：走る足もとに黄緑の電流が散り、隊列と一緒に背景へ雷が落ちる。着地の瞬間、鬼王から小鬼へ電流が走る
// 小鬼は絵だけ（対局の駒ではない。GamePiece を作らないので、盤のデータも対局の乱数も変わらない）。色はボスの難易度に合わせる
public partial class BossIntroView
{
    private const int PackOrder = 11;           // 駒（10）のすぐ上。手前の小鬼ほど上に描く
    private const float RunSec = 1.05f;         // 走り込んで止まるまで
    private const float RunFar = 7.5f;          // 走り始めの位置（止まる位置から盤の奥へ何マスか。先頭も画面の外から出てくる）
    private const float StepSec = 0.15f;        // 1 歩の秒数
    private const float KnockSec = 0.42f;       // 衝撃ではね飛んでから着地するまで
    private const float LeaveAt = 1.3f;         // 名前の帯が開き始めてから走り去るまで（帯は 2.05 秒で閉じ始める）
    private const float LeaveSec = 0.7f;

    // 隊列の左半分の位置（鬼王の中心から。先頭から順。右半分は左右を反転する）。鬼王の体（3×3 マス）の外側に並べる
    private static readonly Vector2[] PackSlots = { new Vector2(-1.3f, -2.6f), new Vector2(-2.4f, -1.1f), new Vector2(-3.5f, 0.4f) };

    private enum PackState { None, Run, Stand, Leave }

    private class Runner
    {
        public Transform Root;
        public SpriteRenderer Body, Shadow;
        public Vector2 Home;                    // 隊列の位置（はね飛ばされると、少し外へずれる）
        public float Side;                      // -1 = 左・1 = 右
        public float Phase;                     // 足並みのずれ（歩）
        public int Step;
        public float Hop, HopSec, HopHeight;    // 跳ねている残り・長さ・高さ
        public Vector2 Push;                    // 跳ねている間に外へずれる量
        public Vector2 Ground;                  // 今の足もと
    }
    private readonly List<Runner> pack = new List<Runner>();
    private PackState packState;
    private float packTime;

    private bool HasPack => !string.IsNullOrEmpty(def.KooniName); // 小鬼を連れているボス（鬼王シリーズ）

    void BuildPack(Vector2 center)
    {
        Sprite sprite = MagicSprites.MinionSprite(PieceType.Kooni, level);
        for (int i = 0; i < PackSlots.Length * 2; i++)
        {
            int row = i / 2;
            Runner r = new Runner { Side = i % 2 == 0 ? -1f : 1f, Phase = Random.value };
            r.Home = r.Ground = center + new Vector2(PackSlots[row].x * -r.Side, PackSlots[row].y);
            r.Shadow = NewSprite("KooniShadow", MagicSprites.Glow, PackOrder - 2);
            r.Shadow.transform.localScale = new Vector3(1.15f, 0.6f, 1f);
            r.Body = NewSprite("Kooni", sprite, PackOrder + PackSlots.Length - row);
            r.Root = r.Body.transform;
            r.Root.localScale = Vector3.one * PieceKooni.BoardScale;
            pack.Add(r);
        }
    }

    // 小鬼が走ってくる。隊列が止まる少し前に戻る（すぐに鬼王が降ってくる）
    async Awaitable RunPack(Vector2 center, CancellationToken token)
    {
        BuildPack(center);
        SetPack(PackState.Run);
        UpdatePack(0f); // 作った位置（隊列の位置）のまま 1 フレーム描かれないように
        fx.Shake(Ex ? 9f : 5f, RunSec);
        if (Ex)
        {
            for (int i = 0; i < 3; i++) fx.After(0.1f + i * 0.3f, BackgroundStrike);
        }
        await Awaitable.WaitForSecondsAsync(RunSec - 0.1f, token);
    }

    void SetPack(PackState state)
    {
        packState = state;
        packTime = 0f;
    }

    // 鬼王が着地した：外へはね飛ばされる
    void KnockPack(Vector2 center)
    {
        if (pack.Count == 0) return;
        SetPack(PackState.Stand);
        foreach (Runner r in pack)
        {
            Vector2 d = (r.Home - center).normalized;
            Hop(r, KnockSec * Random.Range(0.85f, 1.1f), Random.Range(0.75f, 1.1f), d * 0.35f);
            if (Ex) AddBolt(center + d * 1.3f, r.Home, Random.Range(0.35f, 0.5f), 0.08f, 0.22f, FrontOrder - 10);
        }
    }

    // 雄たけびの衝撃 1 回ごと：交互に跳ねる
    void CheerPack(int wave)
    {
        for (int i = 0; i < pack.Count; i++)
        {
            if ((i / 2 + wave) % 2 == 0 && pack[i].Hop <= 0f) Hop(pack[i], 0.2f, Ex ? 0.42f : 0.3f, Vector2.zero);
        }
    }

    void LeavePack()
    {
        if (packState == PackState.Stand) SetPack(PackState.Leave);
    }

    void HidePack()
    {
        packState = PackState.None;
        foreach (Runner r in pack) r.Body.enabled = r.Shadow.enabled = false;
    }

    static void Hop(Runner r, float sec, float height, Vector2 push)
    {
        r.Hop = r.HopSec = sec;
        r.HopHeight = height;
        r.Push = push;
    }

    void UpdatePack(float dt)
    {
        if (packState == PackState.None) return;
        packTime += dt;
        if (packState == PackState.Leave && packTime >= LeaveSec)
        {
            HidePack();
            return;
        }
        foreach (Runner r in pack)
        {
            float lift = 0f, tilt = 0f, alpha = 1f;
            bool running = packState == PackState.Leave || (packState == PackState.Run && packTime < RunSec);
            r.Ground = r.Home;
            if (packState == PackState.Run)
            {
                float k = Mathf.Clamp01(packTime / RunSec);
                r.Ground += new Vector2(0f, RunFar * (1f - Mathf.Sin(k * Mathf.PI * 0.5f)));  // 最後は踏ん張って止まる
            }
            else if (packState == PackState.Leave)
            {
                float k = packTime / LeaveSec;
                r.Ground += new Vector2(r.Side * 7f, 1.6f) * (k * k);
                alpha = Mathf.Clamp01((1f - k) * 3.5f);
            }

            if (running)
            {
                float step = packTime / StepSec + r.Phase;
                lift = Mathf.Abs(Mathf.Sin(step * Mathf.PI)) * 0.2f;
                tilt = Mathf.Sin(step * Mathf.PI) * 11f - (packState == PackState.Leave ? r.Side * 14f : 0f);
                if ((int)step != r.Step)
                {
                    r.Step = (int)step;
                    Footstep(r.Ground, packState == PackState.Run ? 0.35f : -0.3f); // 走ってくる間は、後ろ（盤の奥）へ残す
                }
            }
            if (r.Hop > 0f)
            {
                r.Hop = Mathf.Max(0f, r.Hop - dt);
                float k = 1f - r.Hop / r.HopSec;
                lift += 4f * k * (1f - k) * r.HopHeight;
                r.Ground += r.Push * k;
                tilt += r.Push == Vector2.zero ? 0f : -r.Side * 26f * Mathf.Sin(k * Mathf.PI);
                if (r.Hop <= 0f)
                {
                    r.Home += r.Push;
                    if (r.Push != Vector2.zero) fx.Dust(r.Home + new Vector2(0f, -0.35f), 3, 0.3f);
                }
            }

            PlaceRunner(r, lift, tilt, alpha);
        }
    }

    // 絵と影を、足もと（Ground）と跳ねている高さ（lift）に合わせて置く
    static void PlaceRunner(Runner r, float lift, float tilt, float alpha)
    {
        r.Root.localPosition = new Vector3(r.Ground.x, r.Ground.y + lift, -0.05f);
        r.Root.localRotation = Quaternion.Euler(0f, 0f, 180f + tilt); // 後手の駒と同じく、プレイヤー側へ向ける
        r.Body.color = new Color(1f, 1f, 1f, alpha);
        r.Shadow.transform.localPosition = new Vector3(r.Ground.x, r.Ground.y - 0.38f, -0.04f);
        r.Shadow.color = new Color(0f, 0f, 0f, 0.6f * alpha * (1f - 0.5f * Mathf.Clamp01(lift)));
    }

    // 1 歩ごとの砂ぼこり（足もとから奥へ behind マスずらす。EX-HARD は足もとに短い電流も散る）
    void Footstep(Vector2 ground, float behind)
    {
        fx.Dust(ground + new Vector2(0f, behind), Ex ? 3 : 2, 0.38f);
        if (!Ex) return;
        for (int i = 0; i < 2; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            AddBolt(ground, ground + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(0.6f, 1.1f), 0.2f, 0.045f, 0.16f, BoltOrder);
        }
    }
}

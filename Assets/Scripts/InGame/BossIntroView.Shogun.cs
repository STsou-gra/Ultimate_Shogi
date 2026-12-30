using System.Collections.Generic;
using System.Threading;
using UnityEngine;

// 大将軍だけの登場演出（BossIntroView の続き。partial）。
//  1. 防壁と軍銃兵は、はじめから陣にいる。その間（盤の奥の中央の 3 筋）から、軍歩兵の大群が砂ぼこりを上げて駆け込み、左右へ広がって四段の定位置に並ぶ
//  2. その間に、大将軍が盤の奥から 1 歩ずつゆっくり歩いてきて、定位置に着く
//  3. 大剣を振って大号令：衝撃の輪をまき散らし（Roar）、軍歩兵が跳ねて応える
//  4. 名前の帯が開いたら、走ってきた絵を本物の駒に入れ替える
//  ・EX-HARD：電流と落雷はオーラと同じ紫。兵の足もとに電流が散り、大将軍の 1 歩ごとに背景へ雷が落ち、大号令で大将軍から兵へ電流が走る
// 走っているのは絵だけ（本物の軍歩兵は、入れ替えるまで隠しておく。盤のデータも対局の乱数も変わらない）
public partial class BossIntroView
{
    private const float MarchSpeed = 4.9f;      // 軍歩兵の速さ（マス／秒）
    private const float MarchTop = 6.4f;        // 先頭の列が走り始める高さ（盤の中心から。画面の外）
    private const float MarchRowGap = 0.95f;    // 前後の列の間
    private const float MarchTurn = 2.3f;       // 防壁の間を抜けて、左右へ広がり始める高さ
    private const float ShogunDelay = 0.55f;    // 軍歩兵が走り始めてから、大将軍が歩き始めるまで
    private const float ShogunFar = 4.8f;       // 大将軍が歩き始める位置（定位置から盤の奥へ何マスか。画面の外）
    private const int ShogunSteps = 5;
    private const float ShogunStepSec = 0.46f;

    private class Trooper
    {
        public Runner Look = new Runner();
        public HiddenPiece Piece;
        public Vector2 Start, Turn;             // 走り始め・左右へ曲がる所（定位置は Look.Home）
        public float Length;                    // 定位置までの道のり
        public bool Arrived;
    }
    private readonly List<Trooper> troops = new List<Trooper>();
    private float marchTime = -1f;              // 走り始めてからの秒（-1 = 走っていない）

    private bool HasTroops => def.GroupId == BossDefs.Daishogun.Id;

    // 走ってくる軍歩兵を、本物の駒の位置に合わせて用意し、本物は隠す
    void BuildTroops()
    {
        List<HiddenPiece> list = new List<HiddenPiece>();
        foreach (GamePiece p in gameBoard.Pieces())
        {
            if (p == null || p.type != PieceType.GunFu) continue;
            HiddenPiece h = new HiddenPiece { Piece = p };
            Hide(h);
            pieces.Add(h);
            list.Add(h);
        }
        list.Sort((a, b) => a.Piece.transform.localPosition.x.CompareTo(b.Piece.transform.localPosition.x));

        Sprite sprite = MagicSprites.MinionSprite(PieceType.GunFu, level);
        int perLane = Mathf.Max(1, Mathf.CeilToInt(list.Count / 3f));
        for (int i = 0; i < list.Count; i++)
        {
            // 左の兵は左の列・中央は中央・右は右の列。端の兵ほど前を走る（道のりがそろい、ほぼ同時に並ぶ）
            int lane = i / perLane - 1, n = i % perLane;
            int row = lane > 0 ? perLane - 1 - n : n;
            Trooper t = new Trooper { Piece = list[i] };
            Runner r = t.Look;
            r.Home = list[i].Piece.transform.localPosition;
            r.Phase = Random.value;
            r.Side = Mathf.Sign(r.Home.x);
            t.Turn = new Vector2(lane * 0.95f, MarchTurn);
            t.Start = new Vector2(t.Turn.x + Random.Range(-0.12f, 0.12f), MarchTop + row * MarchRowGap);
            t.Length = Vector2.Distance(t.Start, t.Turn) + Vector2.Distance(t.Turn, r.Home);
            r.Ground = t.Start;
            r.Shadow = NewSprite("SoldierShadow", MagicSprites.Glow, PackOrder - 2);
            r.Shadow.transform.localScale = new Vector3(1.15f, 0.6f, 1f);
            r.Body = NewSprite("Soldier", sprite, PackOrder + perLane - row);
            r.Root = r.Body.transform;
            r.Root.localScale = Vector3.one * PieceKooni.BoardScale;
            r.Body.enabled = r.Shadow.enabled = false;
            troops.Add(t);
        }
    }

    // 軍歩兵が駆け込み、大将軍が歩いてくる。大将軍が定位置に着いたら戻る（大将軍の中心を返す）
    async Awaitable<Vector2> MarchIn(CancellationToken token)
    {
        BossState b = gameSystem.Boss;
        Vector2 center = CenterOf(b);
        float half = Mathf.Max(b.w, b.h) * 0.5f;
        marchTime = 0f;
        foreach (Trooper t in troops) t.Look.Body.enabled = t.Look.Shadow.enabled = true;
        UpdateTroops(0f);
        fx.Shake(Ex ? 8f : 5f, 1.4f);
        await Awaitable.WaitForSecondsAsync(ShogunDelay, token);
        if (bossView == null) return center;

        for (int i = 0; i < ShogunSteps; i++)
        {
            for (float t = 0f; t < ShogunStepSec; t += Time.deltaTime)
            {
                // 1 歩ごとに、踏み出して（少し伸び上がる）踏みしめる
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / (ShogunStepSec * 0.78f)));
                bossView.SetIntroWalk(ShogunFar * (1f - (i + k) / ShogunSteps) + 0.13f * Mathf.Sin(k * Mathf.PI));
                await Awaitable.NextFrameAsync(token);
            }
            ShogunFootfall(center + new Vector2(0f, ShogunFar * (1f - (i + 1f) / ShogunSteps)), half, i == ShogunSteps - 1);
        }
        bossView.LandIntro();
        return center;
    }

    // 大将軍が踏みしめた：砂ぼこりと重い揺れ。last は定位置に着いた 1 歩
    void ShogunFootfall(Vector2 at, float half, bool last)
    {
        fx.DustRing(at, half * 0.9f, last ? 26 : 10, last ? 6f : 3f);
        fx.Shake(last ? 20f : 9f, last ? 0.45f : 0.22f);
        if (last)
        {
            fx.Crack(at, half * 1.7f, 2.2f);
            Ring(at, Color.white, 5f, 0.45f);
        }
        if (Ex) BackgroundStrike();
    }

    // 大号令：大剣を振り下ろす。EX-HARD は雷が落ち、大将軍から兵へ電流が走る（衝撃の輪は、このあとの Roar）
    void Command(Vector2 center)
    {
        if (bossView != null) bossView.CommandIntro(Ex ? BoltColor : Color.white);
        fx.Flash(Ex ? Color.Lerp(BoltColor, Color.white, 0.5f) : Color.white, 0.32f, 0.3f);
        if (!Ex) return;
        LandingStrikes(center, 1.5f);
        foreach (Trooper t in troops)
            AddBolt(center + (t.Look.Home - center).normalized * 1.3f, t.Look.Home, Random.Range(0.35f, 0.55f), 0.07f, 0.2f, FrontOrder - 10);
    }

    // 大号令の衝撃 1 回ごと：軍歩兵が交互に跳ねて応える
    void CheerTroops(int wave)
    {
        for (int i = 0; i < troops.Count; i++)
        {
            Runner r = troops[i].Look;
            if ((i + wave) % 2 == 0 && r.Hop <= 0f) Hop(r, 0.2f, Ex ? 0.36f : 0.26f, Vector2.zero);
        }
    }

    // 走ってきた絵を、本物の駒に入れ替える
    void HideTroops()
    {
        marchTime = -1f;
        foreach (Trooper t in troops)
        {
            t.Look.Body.enabled = t.Look.Shadow.enabled = false;
            if (!t.Piece.Shown) Show(t.Piece);
        }
    }

    void UpdateTroops(float dt)
    {
        if (marchTime < 0f) return;
        marchTime += dt;
        foreach (Trooper t in troops)
        {
            Runner r = t.Look;
            float lift = 0f, tilt = 0f, gone = marchTime * MarchSpeed;
            if (gone < t.Length)
            {
                r.Ground = PathPoint(t, gone);
                float step = marchTime / StepSec + r.Phase;
                lift = Mathf.Abs(Mathf.Sin(step * Mathf.PI)) * 0.16f;
                tilt = Mathf.Sin(step * Mathf.PI) * 9f;
                if ((int)step != r.Step)
                {
                    r.Step = (int)step;
                    Footstep(r.Ground, 0.35f);
                }
            }
            else
            {
                r.Ground = r.Home;
                if (!t.Arrived)
                {
                    t.Arrived = true;
                    Hop(r, 0.16f, 0.14f, Vector2.zero); // 定位置に着いて、ぴたりと構える
                    fx.Dust(r.Home + new Vector2(0f, -0.3f), 3, 0.3f);
                }
            }
            if (r.Hop > 0f)
            {
                r.Hop = Mathf.Max(0f, r.Hop - dt);
                float k = 1f - r.Hop / r.HopSec;
                lift += 4f * k * (1f - k) * r.HopHeight;
            }
            PlaceRunner(r, lift, tilt, 1f);
        }
    }

    // 道のり dist の位置。曲がり角は、前後の位置をならして丸く曲がる
    static Vector2 PathPoint(Trooper t, float dist)
    {
        const float round = 0.7f;
        return (Along(t, dist - round) + Along(t, dist) * 2f + Along(t, dist + round)) * 0.25f;
    }

    static Vector2 Along(Trooper t, float dist)
    {
        float first = Vector2.Distance(t.Start, t.Turn);
        if (dist <= first) return Vector2.LerpUnclamped(t.Start, t.Turn, dist / first); // 走り始める前は、さらに奥
        return Vector2.Lerp(t.Turn, t.Look.Home, (dist - first) / Mathf.Max(0.01f, t.Length - first));
    }
}

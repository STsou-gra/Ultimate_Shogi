using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

// 落とし穴・カウンター・ファランクスの、今の決まりの演出（GameSystem.BattleMagic.cs）。MagicFx の続き（partial）
//
//  シールドバッシュ … 王将が前へ踏み込み、盾の面が横 3 マスを押し出す → 閃光・火花・シェイク
//  落とし穴　　　　 … 巨大な駒がはまると、紫の衝撃波と土煙。はまっている間の輪は GameTickEffects が出す
//  カウンターの反撃 … 攻撃してきた駒へ、赤橙の斬撃
//  切れた・終わった … 小さな輪が広がって消える
public partial class MagicFx
{
    void ListenBattleMagic(bool on)
    {
        if (on)
        {
            gameSystem.PitfallCaught += OnPitfallCaught;
            gameSystem.PitfallEscaped += OnPitfallEscaped;
            gameSystem.CounterEnded += OnCounterEnded;
            gameSystem.PhalanxEnded += OnPhalanxEnded;
        }
        else
        {
            gameSystem.PitfallCaught -= OnPitfallCaught;
            gameSystem.PitfallEscaped -= OnPitfallEscaped;
            gameSystem.CounterEnded -= OnCounterEnded;
            gameSystem.PhalanxEnded -= OnPhalanxEnded;
        }
    }

    // シールドバッシュ：time 秒後に始まり、reach 秒で当たる。cells は攻撃する 3 マス
    public void PhalanxBash(GamePiece piece, List<Vector2Int> cells, float time, float reach)
    {
        if (piece == null || gameBoard == null || cells == null || cells.Count == 0) return;
        Vector2 from = GameHelper.CalcPanelLocation(piece.X, piece.Y);
        Vector2 center = Vector2.zero;
        List<Vector2> spots = new List<Vector2>();
        foreach (Vector2Int c in cells)
        {
            if (!BoardCells.InBounds(c.x, c.y)) continue;
            spots.Add(GameHelper.CalcPanelLocation(c.x, c.y));
            center += spots[spots.Count - 1];
        }
        if (spots.Count == 0) return;
        center /= spots.Count;
        At(time, () =>
        {
            if (piece != null) piece.spearPulseAt = Time.time;
            ShieldWave(from, spots, Mathf.Max(0.05f, reach));
        });
        At(time + reach, () =>
        {
            foreach (Vector2 at in spots)
            {
                PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
                burst.count = 8; burst.colors = new[] { PhalanxColor, ShieldLightColor, Color.white };
                burst.speed = 200f * PX; burst.life = 0.35f; burst.size = 0.17f;
                fx.Burst(BoardWorld(at), burst);
            }
            fx.Shockwave(BoardWorld(center), PhalanxColor, 2.2f, 0.3f);
            fx.Shake(5f, 0.15f);
        });
    }

    // 盾の面：王将の前から 3 マスへ、reach 秒で押し出されて消える
    void ShieldWave(Vector2 from, List<Vector2> spots, float reach)
    {
        Transform root = new GameObject("ShieldBash").transform;
        root.SetParent(gameBoard.transform, false);
        root.localPosition = new Vector3(0f, 0f, -0.1f);
        List<SpriteRenderer> plates = new List<SpriteRenderer>();
        List<Color> baseColors = new List<Color>();
        foreach (Vector2 to in spots)
        {
            plates.Add(CreateChild(root, MagicSprites.Square, WithAlpha(PhalanxColor, 0.45f), fxOrder));
            plates.Add(CreateChild(root, MagicSprites.BarrierFace, Color.white, fxOrder + 1));
        }
        foreach (SpriteRenderer p in plates) baseColors.Add(p.color);
        System.Action<float> place = k =>
        {
            for (int i = 0; i < spots.Count; i++)
            {
                Vector2 at = Vector2.Lerp(from, spots[i], k);
                float size = Mathf.Lerp(0.5f, 1f, k);
                plates[i * 2].transform.localPosition = at;
                plates[i * 2].transform.localScale = new Vector3(0.94f * size, 0.94f * size, 1f);
                plates[i * 2 + 1].transform.localPosition = new Vector3(at.x, at.y, -0.001f);
                plates[i * 2 + 1].transform.localScale = Vector3.one * size;
            }
        };
        place(0f);
        Sequence seq = DOTween.Sequence().SetLink(root.gameObject);
        seq.Append(DOVirtual.Float(0f, 1f, reach, k => place(k)).SetEase(Ease.OutCubic));
        seq.Append(DOVirtual.Float(1f, 0f, 0.25f, a =>
        {
            for (int i = 0; i < plates.Count; i++) plates[i].color = WithAlpha(baseColors[i], baseColors[i].a * a);
        }));
        seq.OnComplete(() => { if (root != null) Destroy(root.gameObject); });
    }

    // カウンターの反撃：攻撃してきた駒へ赤橙の斬撃（OnCounterGuarded から。from・to は盤のローカル座標）
    void CounterSlash(Vector2 from, Vector2 to)
    {
        Vector2 d = to - from;
        if (d.sqrMagnitude < 0.0001f) return;
        Slash(from, Mathf.Atan2(d.y, d.x), CounterColor, 0.12f);
        PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
        burst.count = 16; burst.colors = new[] { CounterColor, CounterLightColor, Color.white };
        burst.speed = 240f * PX; burst.life = 0.4f; burst.size = 0.18f;
        fx.Burst(BoardWorld(to), burst);
    }

    // 巨大な駒が落とし穴にはまった
    void OnPitfallCaught(GamePiece piece)
    {
        if (piece == null) return;
        Vector3 pos = piece.transform.position;
        fx.Shockwave(pos, PitfallColor, 3.6f, 0.45f);
        PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
        burst.count = 30; burst.colors = DirtColors;
        burst.speed = 220f * PX; burst.life = 0.7f; burst.size = 0.24f;
        fx.Burst(pos, burst);
        fx.Shake(10f, 0.35f);
    }

    void OnPitfallEscaped(GamePiece piece) => FadeRing(piece, PitfallColor, 2.6f);
    void OnCounterEnded(GamePiece piece) => FadeRing(piece, CounterLightColor, 1.6f);
    void OnPhalanxEnded(GamePiece piece) => FadeRing(piece, PhalanxColor, 1.6f);

    void FadeRing(GamePiece piece, Color color, float scale)
    {
        if (piece != null) fx.Shockwave(piece.transform.position, WithAlpha(color, 0.7f), scale, 0.35f);
    }
}

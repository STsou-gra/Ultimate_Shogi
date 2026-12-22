using UnityEngine;
using DG.Tweening;

// 普段の指し手の演出（Prototype の view/events.js の captured・toHand・dropped・promoted・check）
//  取り     … 攻撃が届いた瞬間に光の粒・攻撃側の色の衝撃波・画面の揺れ。取られた駒は回転しながら取った側の画面端へ飛んで消える
//  打つ     … 駒が上から落ちてきて、衝撃波・土ぼこり・画面の揺れ
//  成り     … 金色の衝撃波と光の粒、駒が弾んで「成！」
//  王手     … 画面中央に大きな「王手！」と画面の揺れ
//  王将を取った … 「王 討ち取り！」（王将が2枚以上あって対局が続くときも出る）
//  決着     … 通常対局・棋士戦で最後の王将を取った：スローモーションの中で、叩いた光 → 王将が震える → 弾き飛ばされて取られる（KingFall）
//  手番     … 対局の最初に「対局開始」、2手目からは手番の始まりに「☗ 先手の番」「☖ 後手の番」
//  打ち込み解禁 … 「敵陣への打ち込み 解禁！」
//  エナジー … 増減のたびに、そのプレイヤーの側の盤の縁（自陣の奥の辺）に「+N エナジー」「-N エナジー」（討伐任務・棋士戦は「-N」だけ）
// 必殺技・魔法の中の取りは SpecialMoveFx、狙撃は NewPieceFx が演出するので、ここでは扱わない。
// シーンに置かなくても GameSystem が自動で追加する
public class BasicMoveFx : MonoBehaviour
{
    private const float PX = 1f / 66f;
    private static readonly Color Player1Color = Hex(0x4fc3ff);
    private static readonly Color Player2Color = Hex(0xff5277);
    private static readonly Color Gold = Hex(0xffd54a);

    private GameSystem gameSystem;
    private GameBoard gameBoard;
    private PieceFx fx;
    private NewPieceFx newPieceFx;
    private Camera cam;

    void Start()
    {
        gameSystem = FindAnyObjectByType<GameSystem>();
        gameBoard = FindAnyObjectByType<GameBoard>();
        fx = FindAnyObjectByType<PieceFx>();
        if (fx == null) fx = new GameObject("PieceFx").AddComponent<PieceFx>();
        newPieceFx = FindAnyObjectByType<NewPieceFx>();
        cam = Camera.main;
        if (gameSystem != null) gameSystem.PieceDefeated += OnPieceDefeated;
    }

    void OnDestroy()
    {
        if (gameSystem != null) gameSystem.PieceDefeated -= OnPieceDefeated;
    }

    Vector3 ScreenUp => cam != null ? cam.transform.up : Vector3.up;

    // ------------------------------------------------------------
    //  取り
    // ------------------------------------------------------------
    void OnPieceDefeated(PieceDefeat defeat)
    {
        if (defeat.MinionEnergy > 0) MinionEnergy(defeat);
        if (defeat.Kind != DefeatKind.Capture || !defeat.By.HasValue || defeat.Piece == null) return;
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        if (newPieceFx == null) return;
        KingFallInfo fall = gameSystem.KingFallOf(defeat);
        if (fall != null)
        {
            KingFall(fall); // 決着の取り（必殺技・狙撃の取りでも、ここで演出する）
            return;
        }
        CaptureEnergy(defeat); // 取ったマスに「+N」（必殺技・狙撃の取りでも出す）
        if (gameSystem.ActiveSpecial != null || gameSystem.IsSnipeCapture) return;

        if (defeat.Type == PieceType.King)
        {
            Vector3 kp = CellWorld(defeat.X, defeat.Y);
            DOVirtual.DelayedCall(Mathf.Max(0.15f, gameSystem.CaptureFxDelay), () =>
                newPieceFx.PopText("王 討ち取り！", kp - ScreenUp * (20f * PX), 50f, Color.white, Hex(0xff1744), Hex(0x2a0000), 40f, 1.4f), false).SetLink(gameObject);
        }

        PlayerType by = defeat.By.Value;
        float delay = Mathf.Max(0.15f, gameSystem.CaptureFxDelay);
        GameObject ghost = newPieceFx.CreateGhost(defeat.Piece, false);
        if (ghost == null) return;
        Transform gt = ghost.transform;

        // 取った側の画面端（盤の外）へ
        Vector2 edge = GameHelper.CalcPanelLocation(defeat.X, defeat.Y - SpecialContext.Forward(by) * 12);
        Vector3 end = new Vector3(edge.x, edge.y, gt.localPosition.z);

        Sequence seq = DOTween.Sequence().SetLink(ghost);
        seq.AppendInterval(delay);
        seq.AppendCallback(() =>
        {
            if (ghost == null) return;
            Vector3 pos = gt.position;
            Color color = by == PlayerType.Player1 ? Player1Color : Player2Color;
            PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
            burst.count = 26; burst.colors = new[] { Color.white, color, Hex(0xffe082) }; burst.speed = 280f * PX; burst.life = 0.6f;
            fx.Burst(pos, burst);
            fx.Shockwave(pos, color, 2.6f, 0.5f);
            fx.Shake(6f, 0.2f);
            foreach (SpriteRenderer sr in ghost.GetComponentsInChildren<SpriteRenderer>(true)) sr.sortingOrder += 100;
        });
        seq.Append(gt.DOLocalMove(end, 0.55f).SetEase(Ease.InQuad));
        seq.Join(gt.DOLocalRotate(new Vector3(0f, 0f, 720f), 0.55f, RotateMode.LocalAxisAdd));
        seq.Join(gt.DOScale(gt.localScale * 0.85f, 0.55f));
        seq.OnComplete(() => Destroy(ghost));
    }

    // 決着（通常対局・棋士戦で最後の王将を取った）。時間は Time.timeScale に従う：GameSystem.KingFall.cs のスローモーション（0.25 倍・実時間 5 秒）で
    // 見せるので、当たってから 1 秒（実時間 4 秒）に収める。
    //  0 秒 叩いた光・王将が押されて浮き上がる → 震えながら小さな光が 2 回 → KingLaunchAt 秒 もう一度強く光り、
    //  いつもの取りと同じく、回転しながら取った側の画面端へ飛ばされる →「王 討ち取り！」
    private const float KingLaunchAt = 0.22f;
    private const float KingFlyTime = 0.6f;

    void KingFall(KingFallInfo fall)
    {
        PieceDefeat defeat = fall.Defeat;
        PlayerType by = defeat.By.Value;
        Color color = by == PlayerType.Player1 ? Player1Color : Player2Color;
        Vector3 cellPos = CellWorld(defeat.X, defeat.Y);

        // 文字は王将のいたマスに出す（端の筋では画面の端に切れないよう、内側へ寄せる）
        Vector3 textPos = CellWorld(defeat.X, Mathf.Clamp(defeat.Y, 2, 6));
        DOVirtual.DelayedCall(fall.HitDelay + KingLaunchAt + 0.3f, () =>
            newPieceFx.PopText("王 討ち取り！", textPos, 72f, Color.white, Hex(0xff1744), Hex(0x2a0000), 24f, 1.2f), false).SetLink(gameObject);

        GameObject ghost = newPieceFx.CreateGhost(defeat.Piece, gameSystem.ActiveSpecial != null);
        if (ghost == null) return;
        Transform gt = ghost.transform;
        Vector2 cell = GameHelper.CalcPanelLocation(defeat.X, defeat.Y);
        Vector3 home = new Vector3(cell.x, cell.y, gt.localPosition.z);
        Vector3 pushed = home + (Vector3)(fall.Push * 0.4f);
        Vector3 baseScale = gt.localScale;
        Vector2 edge = GameHelper.CalcPanelLocation(defeat.X, defeat.Y - SpecialContext.Forward(by) * 12); // いつもの取りと同じ
        Vector3 end = new Vector3(edge.x, edge.y, home.z);

        Sequence seq = DOTween.Sequence().SetLink(ghost);
        if ((gt.localPosition - home).sqrMagnitude > 0.0001f && fall.HitDelay > 0f) seq.Append(gt.DOLocalMove(home, fall.HitDelay).SetEase(Ease.Linear));
        else seq.AppendInterval(fall.HitDelay);
        float hit = fall.HitDelay;

        // 叩いた瞬間
        seq.InsertCallback(hit, () =>
        {
            if (ghost == null) return;
            foreach (SpriteRenderer sr in ghost.GetComponentsInChildren<SpriteRenderer>(true)) sr.sortingOrder += 250; // 取った駒（移動中は +100）と光（NewPieceFx の 210〜211）より手前：光を背に王将が見える
            newPieceFx.Flash(Hex(0xfffbe6), 0.45f, 0.1f);
            newPieceFx.StrikeLight(cellPos, Gold, 1f);
            fx.Shake(12f, 0.2f);
        });
        // 押されて、震える
        seq.Insert(hit, DOVirtual.Float(0f, 1f, KingLaunchAt, k =>
        {
            if (gt == null) return;
            float shake = 0.09f * (1f - 0.4f * k);
            Vector3 tremble = new Vector3(Mathf.Sin(Time.time * 190f), Mathf.Cos(Time.time * 155f), 0f) * shake;
            gt.localPosition = Vector3.Lerp(home, pushed, 1f - (1f - k) * (1f - k) * (1f - k)) + tremble;
            gt.localScale = baseScale * (1f + 0.3f * Mathf.Sin(Mathf.PI * 0.5f * Mathf.Min(1f, k * 2f)));
        }).SetEase(Ease.Linear));
        for (int i = 0; i < 2; i++)
        {
            Vector3 offset = Quaternion.Euler(0f, 0f, i * 180f + 35f) * Vector3.right * 0.4f;
            seq.InsertCallback(hit + 0.08f + 0.07f * i, () =>
            {
                if (ghost != null) newPieceFx.StrikeLight(gt.position + offset, color, 0.35f);
            });
        }
        // 弾き飛ばされて取られる
        float launch = hit + KingLaunchAt;
        seq.InsertCallback(launch, () =>
        {
            if (ghost == null) return;
            newPieceFx.Flash(Color.white, 0.25f, 0.08f);
            newPieceFx.StrikeLight(gt.position, color, 0.8f);
            fx.Shake(9f, 0.2f);
        });
        seq.Insert(launch, gt.DOLocalMove(end, KingFlyTime).SetEase(Ease.InQuad));
        seq.Insert(launch, gt.DOLocalRotate(new Vector3(0f, 0f, 720f), KingFlyTime, RotateMode.LocalAxisAdd).SetEase(Ease.InQuad));
        seq.Insert(launch, gt.DOScale(baseScale * 0.85f, KingFlyTime));
        seq.OnComplete(() => Destroy(ghost));
    }

    // 取りのエナジー（3章：取られた側が駒の価値の全額、取った側が半分。棋士戦のプレイヤーは取った側でも全額）を、取ったマスから浮かせて見せる。
    // 盤の縁の「+N エナジー」（Energy）は今までどおり。こちらは「どこで・誰が・いくつ」得たかを盤の上で分かるようにするもの。
    // エナジーを使わない席（討伐任務のボス・棋士戦の棋士）の分は出さない
    void CaptureEnergy(PieceDefeat defeat)
    {
        if (defeat.Type == PieceType.King || gameSystem == null || gameSystem.IsTimeStopped) return;
        PlayerType by = defeat.By.Value;
        MatchPolicy policy = gameSystem.Match.Policy;
        int byGain = policy.UsesEnergy(by) ? policy.CaptureEnergy(by, defeat.Type) : 0;
        int ownerGain = policy.UsesEnergy(defeat.Owner) ? PieceValues.CapturedSideGain(defeat.Type) : 0;
        string ownerLabel = policy.UsesEnergy(by) ? "取られた側も" : "取られた"; // 取った側の分を出さないなら「も」は付けない
        if (byGain <= 0 && ownerGain <= 0) return;
        Vector3 at = CellWorld(defeat.X, defeat.Y);
        Color byColor = by == PlayerType.Player1 ? Player1Color : Player2Color;
        Color ownerColor = defeat.Owner == PlayerType.Player1 ? Player1Color : Player2Color;
        float delay = Mathf.Max(0.15f, gameSystem.CaptureFxDelay) + 0.1f;
        DOVirtual.DelayedCall(delay, () =>
        {
            if (newPieceFx == null) return;
            if (byGain > 0) newPieceFx.PopText($"取った +{byGain}", at + ScreenUp * (12f * PX), 34f, Color.white, byColor, Hex(0x0a0a1a), 34f, 1.3f);
            if (ownerGain > 0) newPieceFx.PopText($"{ownerLabel} +{ownerGain}", at - ScreenUp * (22f * PX), 24f, Color.white, ownerColor, Hex(0x0a0a1a), 26f, 1.3f);
        }, false).SetLink(gameObject);
    }

    // 討伐任務：手下を魔法・爆発などの消失で倒した・防壁を崩したエナジーを、そのマスから浮かせて見せる（取りの分は CaptureEnergy）
    void MinionEnergy(PieceDefeat defeat)
    {
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        if (newPieceFx == null || gameSystem.IsTimeStopped) return;
        Vector3 at = CellWorld(defeat.X, defeat.Y) + ScreenUp * (12f * PX);
        float hit = gameSystem.ActiveSpecial != null ? gameSystem.ActiveSpecial.HitTime : gameSystem.CaptureFxDelay;
        int gain = defeat.MinionEnergy;
        DOVirtual.DelayedCall(Mathf.Max(0.15f, hit) + 0.1f, () =>
        {
            if (newPieceFx != null) newPieceFx.PopText($"撃破 +{gain}", at, 34f, Color.white, Player1Color, Hex(0x0a0a1a), 34f, 1.3f);
        }, false).SetLink(gameObject);
    }

    // ------------------------------------------------------------
    //  打つ（駒が置かれた直後に呼ぶ）
    // ------------------------------------------------------------
    public void Dropped(GamePiece piece)
    {
        if (piece == null) return;
        Transform t = piece.transform;
        Vector3 basePos = t.localPosition;
        Vector3 baseScale = t.localScale;
        Vector3 up = t.parent != null ? t.parent.InverseTransformDirection(ScreenUp) : ScreenUp;
        up.z = 0f;
        t.localPosition = basePos + up.normalized * (30f * PX);
        t.localScale = baseScale * 2.2f;

        Sequence seq = DOTween.Sequence().SetId(t).SetLink(piece.gameObject);
        seq.Insert(0f, t.DOLocalMove(basePos, 0.25f).SetEase(Ease.InCubic));
        seq.Insert(0f, t.DOScale(baseScale, 0.25f).SetEase(Ease.InCubic));
        seq.AppendCallback(() =>
        {
            if (t == null) return;
            Vector3 pos = t.position;
            fx.Shockwave(pos, piece.type == PieceType.Gunpowder ? Hex(0xff6d00) : Color.white, 2f, 0.5f);
            PieceFx.BurstOptions dust = PieceFx.BurstOptions.Default;
            dust.count = 14; dust.colors = new[] { Hex(0xd7ccc8), Hex(0xbcaaa4) }; dust.speed = 140f * PX; dust.life = 0.5f;
            dust.size = 0.3f; dust.alpha = 0.6f;
            fx.Burst(pos - ScreenUp * (20f * PX), dust);
            fx.Shake(4f, 0.15f);
        });
        seq.OnKill(() =>
        {
            if (t == null) return;
            t.localPosition = basePos;
            t.localScale = baseScale;
        });
    }

    // ------------------------------------------------------------
    //  成り（移動の見た目が終わってから）
    // ------------------------------------------------------------
    public void Promoted(GamePiece piece)
    {
        if (piece == null) return;
        DOVirtual.DelayedCall(0.3f, () =>
        {
            if (piece == null) return;
            Transform t = piece.transform;
            Vector3 pos = t.position;
            fx.Shockwave(pos, Gold, 3f, 0.5f);
            PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
            burst.count = 30; burst.colors = new[] { Gold, Hex(0xff5252), Color.white }; burst.speed = 220f * PX; burst.life = 0.6f;
            fx.Burst(pos, burst);
            if (!DOTween.IsTweening(t))
            {
                Vector3 baseScale = t.localScale;
                t.localScale = baseScale * 1.7f;
                t.DOScale(baseScale, 0.45f).SetEase(Ease.OutBack, 3f).SetId(t)
                    .OnKill(() => { if (t != null) t.localScale = baseScale; }).SetLink(piece.gameObject);
            }
            if (newPieceFx != null) newPieceFx.PopText("成！", pos + ScreenUp * (36f * PX), 44f, Color.white, Hex(0xff5252), Hex(0x2a0000), 40f, 0.9f);
        }, false).SetLink(gameObject);
    }

    // ------------------------------------------------------------
    //  王手（画面中央）
    // ------------------------------------------------------------
    // headline を渡すと「王手！」の代わりにそれを出し、「でも駒は自由に動かせる！」は添えない（棋士戦の「相手の王手！」など）
    public void Check(string headline = null)
    {
        DOVirtual.DelayedCall(0.3f, () =>
        {
            Vector3 center = cam != null ? new Vector3(cam.transform.position.x, cam.transform.position.y, 0f) : Vector3.zero;
            if (newPieceFx != null && headline != null)
            {
                newPieceFx.PopText(headline, center, 80f, Color.white, Hex(0xff1744), Hex(0x2a0000), 20f, 1.1f);
            }
            else if (newPieceFx != null)
            {
                newPieceFx.PopText("王手！", center, 96f, Color.white, Hex(0xff1744), Hex(0x2a0000), 20f, 1.1f);
                // このゲームは王手放置を禁止していない：王手中でも普段どおり動かせることを、文字を読まなくても分かるように添える
                newPieceFx.PopText("でも駒は自由に動かせる！", center - ScreenUp * (70f * PX), 40f, Color.white, Gold, Hex(0x2a1a00), 20f, 1.6f);
            }
            fx.Shake(6f, 0.25f);
        }, false).SetLink(gameObject);
    }

    // ------------------------------------------------------------
    //  手番・エナジー・お知らせ
    // ------------------------------------------------------------
    Vector3 ScreenCenter => cam != null ? new Vector3(cam.transform.position.x, cam.transform.position.y, 0f) : Vector3.zero;

    Vector3 CellWorld(int x, int y)
    {
        Vector2 l = GameHelper.CalcPanelLocation(x, y);
        return gameBoard != null ? gameBoard.transform.TransformPoint(new Vector3(l.x, l.y, 0f)) : (Vector3)l;
    }

    public void GameStart()
    {
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        if (newPieceFx != null) newPieceFx.PopText("対局開始", ScreenCenter, 80f, Hex(0xffd54a), Hex(0xff6f00), Hex(0x2a0a00), 20f, 1.2f);
    }

    public void TurnStarted(PlayerType side)
    {
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        if (newPieceFx == null) return;
        bool p1 = side == PlayerType.Player1;
        string text = p1 ? "☗ 先手の番" : "☖ 後手の番";
        // カメラが回り終わる頃に出す
        DOVirtual.DelayedCall(0.35f, () => newPieceFx.PopText(text, ScreenCenter, 46f, Color.white, p1 ? Player1Color : Player2Color, Hex(0x0a0a1a), 10f, 0.6f), false).SetLink(gameObject);
    }

    public void DropUnlocked()
    {
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        if (newPieceFx == null) return;
        DOVirtual.DelayedCall(1f, () => newPieceFx.PopText("敵陣への打ち込み 解禁！", ScreenCenter + ScreenUp * 1.2f, 40f, Color.white, Gold, Hex(0x2a1a00), 10f, 1.2f), false).SetLink(gameObject);
    }

    // 棋士戦の千日手の手前：「あと 1 回で千日手！」を画面の中央に出す
    public void RepetitionWarning()
    {
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        if (newPieceFx == null) return;
        DOVirtual.DelayedCall(0.5f, () => newPieceFx.PopText("あと 1 回で千日手！", ScreenCenter + ScreenUp * 1.2f, 44f, Color.white, Hex(0xff6d00), Hex(0x2a0f00), 10f, 1.4f), false).SetLink(gameObject);
    }

    // 棋士戦 EX-HARD の援軍：「棋士の援軍：〇〇」を画面の中央に出す
    public void Reinforcement(string text)
    {
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        if (newPieceFx == null) return;
        DOVirtual.DelayedCall(0.5f, () => newPieceFx.PopText(text, ScreenCenter + ScreenUp * 1.2f, 48f, Color.white, Hex(0x7c4dff), Hex(0x14002a), 10f, 1.4f), false).SetLink(gameObject);
    }

    // エナジーの増減：そのプレイヤーの側の盤の縁（自陣の奥の辺の真ん中）に出す。CellWorld は (段, 筋) の順。
    //  ふつうは盤の外（盤の上・下の余白）から縁へ寄せる
    //  合戦将棋型で自陣が画面の上：盤の上の外は経過時間の帯（RealtimeHudView）に隠れるので、縁のすぐ内側から盤の内側へ沈ませる
    // 盤の左右の外には出さない（左右の列の UI に隠れる）
    public void Energy(PlayerType player, int delta)
    {
        if (delta == 0) return;
        if (newPieceFx == null) newPieceFx = FindAnyObjectByType<NewPieceFx>();
        if (newPieceFx == null) return;
        bool forward = SpecialContext.Forward(player) > 0;
        Vector3 outside = CellWorld(forward ? -1 : 9, 4); // 自陣の奥の、盤の外の 1 マス
        Vector3 inside = CellWorld(forward ? 0 : 8, 4);   // 自陣のいちばん奥の段
        Vector3 edge = (outside + inside) * 0.5f;
        float inward = Vector3.Dot(inside - outside, ScreenUp) >= 0f ? 1f : -1f; // 縁から盤が画面の上へ続くなら +1（自陣が画面の下）
        bool underTopBar = inward < 0f && gameSystem != null && gameSystem.IsRealtime;
        Vector3 pos = underTopBar ? edge + ScreenUp * (inward * 16f * PX)   // 縁のすぐ内側
                                  : edge - ScreenUp * (inward * 22f * PX);  // 盤の外の余白（画面の端との間は 55px ほどしかない）
        float rise = underTopBar ? 30f * inward : 16f * inward;             // 盤の内側の向きへ動かす
        Color color = player == PlayerType.Player1 ? Player1Color : Player2Color;
        if (delta > 0)
        {
            newPieceFx.PopText($"+{delta} エナジー", pos, 26f, Color.white, color, Hex(0x0a0a1a), rise, 0.9f);
            PieceFx.BurstOptions burst = PieceFx.BurstOptions.Default;
            burst.count = 10; burst.colors = new[] { color, Color.white }; burst.speed = 120f * PX; burst.life = 0.5f; burst.size = 0.18f;
            if (fx != null) fx.Burst(pos, burst);
        }
        else
        {
            newPieceFx.PopText($"-{-delta} エナジー", pos, 26f, Color.white, Hex(0xb388ff), Hex(0x0a0a1a), rise, 0.9f);
        }
    }

    static Color Hex(int rgb)
    {
        return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
    }
}

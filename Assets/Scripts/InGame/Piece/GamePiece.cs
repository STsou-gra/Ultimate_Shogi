using UnityEngine;

// 末尾に足していく（シーン・プレハブ・通信では数値で保存しているため、途中に入れると既存の値がずれる）
// Gunpowder（火薬）・Sniper（狙撃手）・Bird（鳥）・Giant（巨人）は錬成で作るオリジナル駒（Prototype の src/defs/pieces.js の KAYAKU・SNIPER・TORI・KYOJIN）
// Kooni（小赤鬼）は討伐任務のボスの手下（Prototype の KOONI。ボスの席＝後手の駒。編成・錬成・持ち駒にはならない。PieceRules.IsMinion）
// GunFu（軍歩兵）・GunJu（軍銃兵）・Bouheki（防壁）は大将軍の陣の駒（Prototype の GUNFU・GUNJU・BOUHEKI。ボスの席の駒。PieceRules.IsMinion・IsWallPiece）
// Banpei（番兵）は要塞の各階層の敵（ボスの席の駒。十字方向に動いて襲う・一撃で倒れる。Match/FortressEngine.cs）
// BossAkaoni（赤鬼王）・BossDaishogun（大将軍）・BossMaou（大魔王）・BossHiryu（飛竜）は、討伐任務のボスを錬成駒にしたもの（巨人と同じ 3×3 の駒。HP 5。GiantRules・PieceRules.IsBossPiece）
public enum PieceType { King, Rook, Bishop, GoldGeneral, SilverGeneral, Knight, Lance, Pawn, Gunpowder, Sniper, Bird, Giant, Kooni, GunFu, GunJu, Bouheki, Banpei, BossAkaoni, BossDaishogun, BossMaou, BossHiryu, MoonGiant, MoonSword, MoonSniper, MoonShield, MoonSpear, MoonRyuou, MoonRyuma, MoonBit, MoonAkaoni, MoonDaishogun, MoonMaou, MoonHiryu, SkyAngel, SkySniper, SkyWarrior, SkyHisha, SkyKaku, SkyCherub }
public enum PlayerType { Player1, Player2 }
public abstract class GamePiece : MonoBehaviour
{
    public PieceType type;
    public PlayerType player;
    public int piecePoint; // 今は使っていない（駒の価値・エナジー配分は Match/PieceValues.cs）

    public int X { get; set; }
    public int Y { get; set; }

    // 初期配置の駒か（打った駒・スキルで出した駒は false）。倒されると MatchState.FallenInitial に記録される
    public bool IsInitial { get; set; }

    [Header("Promotion Visuals")]
    [SerializeField] protected GameObject normalVisual;
    [SerializeField] protected GameObject promotedVisual;
    public bool isPromoted = false;

    // 盤上で動いた回数（必殺技のチャージ。Prototype の moveCount）。
    // 駒ごとに数え、通常の移動のたびに +1（GameSystem.ApplyMove）。必殺技を使うと 0 に戻る。
    // 打った駒は 0 から。成っても数え直さない（成った駒も同じ必殺技を使える）
    public int moveCount = 0;

    // 合戦将棋型：この tick（MatchState.Clock.Tick）になるまで次の行動ができない（動いた駒の連打の間隔。Prototype の p.cd）。
    // 判定は MatchPolicy.IsCoolingDown。本将棋型では使わない
    [System.NonSerialized] public int cooldownUntilTick = 0;

    // 巨人（Giant）の残りの HP（Prototype の p.hp。巨人以外は 0 のまま）。攻撃を受けるたびに 1 減り、0 になる攻撃で倒れる（GameSystem.HitGiant）。
    // 巨人は 3×3 マスを占め、X・Y は中央のマス（GameBoard は占めるマス全部に同じ駒を入れる。GiantRules）
    // 防壁（Bouheki）も同じ項目に残りの HP を持つ（置いたときは WallRules.MaxHp。プレイヤーの攻撃 1 回につき 1 減り、0 で崩れる。GameSystem.HitWall）
    [System.NonSerialized] public int hp = 0;

    // 討伐任務：ボスの席の駒（手下）の状態（次に動く時刻・決めた行き先・軍銃兵の照準。Prototype の p.minion・p.gunner）。手下でない駒は初期値のまま。
    // 進めるのは Match/BossEngine.cs（GameSystem.Boss.cs から）
    [System.NonSerialized] public MinionData minion;

    // 討伐任務：駒の番号（作った順に 1 から。RaidState.nextPieceId から GameBoard.SpawnPiece が振る。Prototype の駒の id）。
    // ボスの弓・軍銃兵の照準が、駒を選ぶ順と追う駒を指すのに使う。討伐任務でなければ 0 のまま
    [System.NonSerialized] public int serial = 0;

    [Header("Tick Effects")]
    public bool isSpecialReady = false; // 必殺技を発動できる（オーラが光り、光の粒が立ち上る）。moveCount から GameSystem が設定する
    public bool hasFuse = false;        // 火薬の導火線（先端で火花が散る）
    public Vector2 fuseOffset = new Vector2(0.06f, 0.6f); // 導火線の先端の位置（駒のローカル座標）
    public bool hasScope = false;       // 狙撃手のスコープ（赤い光が明滅する）
    public Vector2 scopeOffset = new Vector2(0f, 0.55f);  // スコープの光の位置（駒のローカル座標）

    // 盾状態（魔法「盾」。Prototype の shield）。相手の「取り」を1回だけ防ぎ、防ぐと割れる（GameSystem.CapturePiece）。
    // 消失（爆発・炎上・落とし穴など）は防げない。盾状態の間は水色のバリアが出る（GameTickEffects）
    public bool hasShield = false;
    // 盾が割れても、攻撃が届くこの時刻（Time.time）まではバリアを出しておく（MagicFx が設定する。見た目だけ）
    [System.NonSerialized] public float barrierHoldUntil = 0f;

    // カウンター状態（通常魔法「カウンター」。Prototype の p.counter）。相手の「取り」を1回だけ無効にし（盾より先に効く）、
    // 攻撃した駒を元のマスへ戻して、その駒が前方 1×3 にいれば反撃して取る（GameSystem.CapturePiece・ResolveCounters）。
    // 消失（爆発・隕石・破壊砲など）と、停止世界の中での取りには効かない。取られて持ち駒になると駒の GameObject ごと消えるので解除される。
    // カウンター状態の間は、駒を囲んで回る赤橙の輪が出る（GameTickEffects）
    public bool hasCounter = false;
    // カウンターが効いても、攻撃が届くこの時刻（Time.time）までは輪を出しておく（MagicFx が設定する。見た目だけ）
    [System.NonSerialized] public float counterHoldUntil = 0f;

    // 無敵状態（超常魔法「無敵」）の期限（炎上と同じ数え方。MatchPolicy.BurnUntilFor。0 = 無敵でない）。
    // 取り・消失を受けず、攻撃した駒に返す。移動の形が 2 倍になり、通ったマスにも攻撃が当たる（Match/InvincibleRules.cs・GameSystem.Invincible.cs）。
    // 無敵の間は、虹色に輝く光をまとう（GameTickEffects）
    [System.NonSerialized] public int invincibleUntil = 0;

    // 今の決まりのカウンター状態の期限（CounterRules。MatchPolicy.StateUntil。0 = カウンター状態でない）。
    // 攻撃を無効化し、近くから攻撃した相手に反撃する。攻撃を受けても、期限までは続く（GameSystem.BattleMagic.cs）
    [System.NonSerialized] public int counterUntil = 0;
    // 落とし穴にはまって動けない期限（PitfallRules。巨人・ボスの駒だけ。0 = はまっていない）
    [System.NonSerialized] public int stuckUntil = 0;
    // カウンターが効いた時刻（Time.time。輪が弾む。見た目だけ）
    [System.NonSerialized] public float counterPulseAt = -10f;
    // 盾・カウンターにぶつかって跳ね返っている途中か（MagicFx.Bounce が設定する。見た目だけ）。
    // 跳ね返った駒がそのままカウンターの反撃で取られたとき、取られた駒の写しが跳ね返りの続きを演じるのに使う（MagicFx.ContinueBounce）
    [System.NonSerialized] public float bounceStartAt = -10f;
    [System.NonSerialized] public float bounceReach = 0f;
    [System.NonSerialized] public Vector3 bounceBase;
    [System.NonSerialized] public Vector3 bounceHit;

    // ファランクス状態（必殺魔法「ファランクス」。Prototype の phalanx）。盾状態の駒にだけ付けられる（盾が割れても続く）。
    // 持ち主の手番の行動のあと・手番交代の前に自動で 1 マス前進し、前方 1×3 の相手の駒を取る（PhalanxAdvance）。
    // 取られて持ち駒になると駒の GameObject ごと消えるので、打ち直した駒は普通の駒に戻る。金色の槍のマーカーが出る（GameTickEffects）
    public bool hasPhalanx = false;
    // 槍のマーカーが弾む演出を始めた時刻（Time.time。MagicFx が自動行動のときに設定する。見た目だけ）
    [System.NonSerialized] public float spearPulseAt = -10f;

    // 翼状態（通常魔法「翼」。Prototype の p.wing）。鳥（Bird）は駒の種類として常に翼状態なので、この値は使わない（PieceRules.HasWing）。
    // 翼状態の駒はマスの効果を受けない：破壊マスにも入れて通り抜けられ、炎上・落とし穴のマスに入っても消失しない（落とし穴も閉じない）。
    // 魔法「翼」の駒は、いるマスが破壊されても消失しない（PieceRules.HasMagicWing。鳥は消失する）。火薬のマスに止まれば通常どおり爆発する。
    // 取られて持ち駒になると駒の GameObject ごと消えるので、打ち直した駒は普通の駒に戻る（＝解除）。両脇に白い翼が出る（GameTickEffects）
    public bool hasWing = false;

    // アンデッド（超常魔法「アンデッド・パラダイス」で復活した駒。Prototype の undead）。
    // 持ち主は操作できず、必殺技も使えず、自分の魔法の対象にも選べない。持ち主の手番の終わりに自動で 1 手動く（UndeadMarch）。
    // 相手の攻撃は通常どおり受け、倒されると消失する（「成仏」。持ち駒にもエナジーにもならない）。
    // 紫がかった半透明の駒になり（MakeUndead）、紫の瘴気と緑の鬼火をまとう（GameTickEffects）
    public bool isUndead = false;

    // アンデッドの駒の色（本体のスプライトに掛ける。紫がかった半透明）
    public static readonly Color UndeadTint = new Color(0.8f, 0.62f, 1f, 0.6f);

    // アンデッドにする（駒の本体を紫がかった半透明にする。倒された駒の残像などもこの色を写す）
    public void MakeUndead()
    {
        isUndead = true;
        IsInitial = false;
        isSpecialReady = false;
        foreach (GameObject visual in new[] { normalVisual, promotedVisual })
        {
            if (visual == null) continue;
            foreach (SpriteRenderer sr in visual.GetComponentsInChildren<SpriteRenderer>(true)) sr.color = UndeadTint;
        }
    }

    // マスの状態（破壊・炎上・落とし穴・壁）。GameBoard が駒を置くときに設定する
    public BoardCells Cells { get; set; }

    // 駒の動きで (toX, toY) へ行けるか。破壊マス・壁のマスには行けない（翼状態の駒は破壊マスには行ける。壁は不可。PieceRules.IsBlockedFor）。
    // 途中のマス（走り駒の通り道）は BaseMoveRule / CheckRules が GameHelper.IsPathBlocked で調べる（桂馬は通り道を見ないので、壁を飛び越せる）
    public bool CanMove(int toX, int toY)
    {
        if (PieceRules.IsBlockedFor(Cells, this, toX, toY)) return false;
        return CanMoveByReach(toX, toY);
    }

    // 駒の動きで (toX, toY) の壁を攻撃できるか（入れずに跳ね返り、壁の耐久が 1 減る。途中のマスは CanMove と同じく呼び出し側で調べる）
    public bool CanAttackWall(int toX, int toY)
    {
        return PieceRules.CanAttackWall(Cells, this, toX, toY) && CanMoveByReach(toX, toY);
    }

    // 動きの形（無敵状態なら、同じ動きを 2 回続けた先も。InvincibleRules.IsDoubleMove・SnapshotPiece.CanMoveByReach と同じ）
    bool CanMoveByReach(int toX, int toY)
    {
        if (CanMoveByPattern(toX, toY)) return true;
        int dx = toX - X, dy = toY - Y;
        if (invincibleUntil <= 0 || (dx == 0 && dy == 0) || dx % 2 != 0 || dy % 2 != 0) return false;
        return CanMoveByPattern(X + dx / 2, Y + dy / 2);
    }

    // 駒ごとの動きの形（向き・距離だけ。マスの状態や途中の駒は見ない）
    protected abstract bool CanMoveByPattern(int toX, int toY);

    // 駒を移動させるメソッド
    public void MoveTo(Vector2 targetLocation)
    {
        transform.localPosition = targetLocation;
    }

    public void Promote()
    {
        isPromoted = true;
        UpdateVisual();
    }

    public void Unpromote()
    {
        isPromoted = false;
        UpdateVisual();
    }

    public void UpdateVisual()
    {
        if (normalVisual != null) normalVisual.SetActive(!isPromoted);
        if (promotedVisual != null) promotedVisual.SetActive(isPromoted);
    }

    [Header("Highlight Settings")]
    [SerializeField] private Material highlightMaterial;   // 光る（Emission等）ハイライト用マテリアル
    private Material originalNormalMaterial;
    private Material originalPromotedMaterial;

    public void SetHighlight(bool highlight)
    {
        if (highlightMaterial == null) return;

        // 表示されている方のビジュアルオブジェクトのRendererを差し替える
        GameObject activeVisual = isPromoted ? promotedVisual : normalVisual;
        if (activeVisual == null) return;

        Renderer rend = activeVisual.GetComponentInChildren<Renderer>();
        if (rend == null) return;

        if (highlight)
        {
            if (isPromoted)
            {
                if (originalPromotedMaterial == null) originalPromotedMaterial = rend.sharedMaterial;
            }
            else
            {
                if (originalNormalMaterial == null) originalNormalMaterial = rend.sharedMaterial;
            }
            rend.material = highlightMaterial;
        }
        else
        {
            if (isPromoted && originalPromotedMaterial != null)
            {
                rend.material = originalPromotedMaterial;
                originalPromotedMaterial = null;
            }
            else if (!isPromoted && originalNormalMaterial != null)
            {
                rend.material = originalNormalMaterial;
                originalNormalMaterial = null;
            }
        }
    }

    protected void Start()
    {
        UpdateVisual();
    }
}

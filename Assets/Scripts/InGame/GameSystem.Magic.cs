using UnityEngine;
using System.Collections.Generic;
using TMPro;

// 魔法スキルの発動・対象の選択・スキルボタン（Prototype の play.js の castMagic・skills.js の magicStatus）。GameSystem の続き（partial）。
//
//  ・スキルボタン → 対象を選ぶスキルなら対象選択 → 魔法陣 → カットイン → 効果。
//  ・SkillDefinition.EndsTurn が true のスキル（盾・剣・落とし穴など）は手番を消費する（MatchConfig.MagicEndsTurn）。
//    2回行動・駒入替・爆発・王将複製は今までどおり手番を消費しない
//  ・盤のマスを選ぶモード（TargetSelection）は、必殺技の対象選択（GameSystem.Special.cs）でも使う
//  ・スキルボタンの参照（skillSlotUIs）は GameSystem.cs にある（インスペクターで設定）
public partial class GameSystem
{
    // 盤のマスを選ぶモード（スキルの対象：爆発の中心・駒入替の駒・盾をかける駒など／必殺技の対象：天馬跳躍の跳ぶ先）。
    // スキルと必殺技で同じ操作（カーソル＋F で決定・Space で取消・R で範囲の向きの切り替え）を使う
    private class TargetSelection
    {
        public string Title;                                       // 案内文の【】に出す名前
        public int Count;                                          // 選ぶマスの数
        public List<Vector2Int> Chosen;                            // 選んだマス
        public System.Func<Vector2Int, bool> IsValid;              // そのマスを次に選べるか
        public System.Func<int, string> Prompt;                    // 何個目を選んでいるときの案内文
        public System.Func<Vector2Int, SkillPreview> Preview;      // カーソル位置で光らせるマス・塗る範囲
        public System.Action OnComplete;                           // 選び終わった
        public GamePiece Caster;                                   // 必殺技を使う駒（スキルなら null）

        // 範囲の表示（スキルのみ。SkillEffect の GetAreaCells など）
        public Color AreaColor = Color.white;                      // 範囲を塗る色（選べない範囲は赤）
        public string BlockedText = "その範囲は選べません";         // 選べない範囲の説明
        public int OrientCount = 1;                                // 向きの数（2つ以上なら R キーで切り替え）
        public int Orient;                                         // 今の向き
        public System.Action<int> SetOrient;                       // 向きを変えた
        public System.Func<int, string> OrientLabel;               // 向きの名前

        // 2 段階で選ぶ（スキルのみ。SkillEffect.UsesDestination。ワープの「駒 → 行き先」）。
        // Count 個の対象を選び終わったら行き先を 1 つ選び、OnCompleteTo を呼ぶ（OnComplete は呼ばない）
        public System.Func<Vector2Int, bool> IsValidDestination;   // その行き先を選べるか（null なら行き先を選ばない）
        public System.Func<string> DestinationPrompt;              // 行き先を選んでいるときの案内文
        public System.Func<Vector2Int, string> DestinationActionLabel; // 行き先を選んでいるときのカーソルの札
        public System.Action<Vector2Int> OnCompleteTo;             // 行き先まで選び終わった

        // 対象が王将に決まっていて、行き先・向きだけを選ぶ（討伐任務のワープ・ボム・剣）。対象の選び直しはできない
        public bool FixedToKing;

        // 発動する向きを選ぶ（スキルのみ。SkillEffect.AimsDirection。剣・ボム）。
        // Count 個の対象を選び終わったら、最後の対象から見た向き Orient を十字キーで選び、決定で OnComplete を呼ぶ（HandleAim）。
        // 向きで行き先が決まる魔法（ボム。AimDestination）は OnCompleteTo を呼ぶ
        public bool AimsDirection;
        public string AimPrompt;                                   // 向きを選んでいるときの案内文
        public System.Func<Vector2Int> AimDestination;             // 今の向きの行き先（null なら行き先はない）
        public bool AimHasSteps;                                   // 十字キーの 8 方向の間の向きもある（ボム。LB・RB・R で 1 つずつずらす）
        public System.Func<Vector2Int, int> OrientOfDirection;     // 盤の上での向き（段 x・筋 y）→ 向きの番号（なければ -1）
        public Vector2Int AimHeldDir;                              // 今倒している向き（画面の右 +x・上 +y）
        public bool AimPending;                                    // 倒した向きをまだ反映していない
        public float AimApplyAt;                                   // 反映する時刻（Time.unscaledTime）

        // 向きを選んでいる段階か
        public bool IsAiming => AimsDirection && Chosen.Count >= Count;

        // 行き先を選んでいる段階か
        public bool IsChoosingDestination => IsValidDestination != null && !AimsDirection && Chosen.Count >= Count;
    }
    private TargetSelection targetSelection { get => Seat.TargetSelection as TargetSelection; set => Seat.TargetSelection = value; }
    private Vector2Int lastPreviewCursor { get => Seat.LastPreviewCursor; set => Seat.LastPreviewCursor = value; }
    private SkillAreaView skillAreaView; // 範囲の表示（盤を塗る）

    public bool IsSelectingSkillTarget => targetSelection != null;
    // 魔法の発動する向きを選んでいるか（十字キーは向きに使うので、カーソルは動かない）
    public bool IsAimingSkill(InputSeat s) => s != null && s.TargetSelection is TargetSelection t && t.IsAiming;
    public bool IsAimingDirection => IsAimingSkill(Seat);
    public bool IsSelectingSpecialTarget => targetSelection != null && targetSelection.Caster != null;

    [System.Serializable]
    public struct SkillButtonUI
    {
        public UnityEngine.UI.Button button;
        public TextMeshProUGUI nameText;
        public TextMeshProUGUI costText;
        public UnityEngine.UI.Image icon;   // 左の四角：スキルの画像があれば画像、なければ黄色の地に名前の 1 文字目
        public TextMeshProUGUI iconText;
        public UnityEngine.UI.Image costBadge; // コストの札（押せないときは薄くする）
    }

    // ふつうのスキルボタンを隠すか（討伐任務は魔法を左の列の一覧に出す。RaidLoadoutView が対局の始めに設定する）
    public bool HidesSkillSlots { get; set; }

    // 毎フレーム演出（GameTickEffects）用
    public IEnumerable<UnityEngine.UI.Button> SkillSlotButtons
    {
        get
        {
            if (skillSlotUIs == null) yield break;
            foreach (var slot in skillSlotUIs) yield return slot.button;
        }
    }
    // スキルボタンの左の四角と、押せないときに文字を薄くする
    static void ShowSkillIcon(SkillButtonUI ui, SkillDefinition skill, bool usable)
    {
        float alpha = usable ? 1f : 0.45f;
        if (ui.nameText != null) ui.nameText.alpha = alpha;
        if (ui.costText != null) ui.costText.alpha = alpha;
        if (ui.costBadge != null) ui.costBadge.color = new Color(ui.costBadge.color.r, ui.costBadge.color.g, ui.costBadge.color.b, usable ? 1f : 0.35f);
        if (ui.icon != null)
        {
            ui.icon.sprite = skill.icon;
            Color c = skill.icon != null ? Color.white : RuntimeUi.ArcadeYellow;
            c.a = alpha;
            ui.icon.color = c;
        }
        if (ui.iconText != null)
        {
            ui.iconText.text = skill.icon == null && !string.IsNullOrEmpty(skill.skillName) ? skill.skillName.Substring(0, 1) : "";
        }
    }

    // スキルを今の盤面で使えるか（エナジー・オンライン・効果の対象。手番中の操作の状態は UseSkill が見る）。スキルボタンの押せる／押せないにも使う
    public bool CanUseSkill(PlayerType player, SkillDefinition skill)
    {
        return SkillBlockReason(player, skill) == null;
    }

    // スキルを使えない理由（使えるなら null）。Prototype の magicStatus の reason
    string SkillBlockReason(PlayerType player, SkillDefinition skill)
    {
        if (skill == null || skill.effect == null) return "効果が設定されていません";
        Player owner = PlayerOf(player);
        if (owner == null) return "プレイヤーがいません";
        // 討伐任務：使える魔法は決まっている（相手の駒・王将を前提にした魔法は使えない。RaidRules.IsMagicUsable）
        if (match != null && match.Policy.RestrictsMagic && !RaidRules.IsMagicUsable(skill.Id)) return RaidRules.MagicBlockedText;
        // 要塞：魔法は第 4 階層で剣・ワープだけ、第 5 階層ですべて（FortressRules.MagicBlockReason）
        string sealedMagic = FortressRules.MagicBlockReason(FortressFloor, skill.Id);
        if (sealedMagic != null) return sealedMagic;
        // チュートリアル：課題で使う魔法だけ（GameSystem.Tutorial.cs）
        string lesson = TutorialMagicBlock(player, skill);
        if (lesson != null) return lesson;
        if (skill.rank == SkillRank.Transcendent && match != null)
        {
            // 超常魔法：1 対局に 1 回だけ・解放条件を満たすまで使えない
            if (match.IsTranscendentUsed(player)) return "使用済み";
            if (!match.IsTranscendentUnlocked(player)) return "未解放：相手の駒が自陣にいて、盤上の駒数が相手より少ないときに解放";
        }
        if (!owner.HasEnoughPoint(skill.cost)) return $"エナジーが {skill.cost - owner.Energy} 足りない";
        // 手番を使う魔法・剣などの演出は、まだオンライン対戦の通信に乗せていない
        if (skill.EndsTurn && IsOnlineMatch) return "オンライン対戦ではまだ使えません";
        if (timeStop != null && skill.effect is DoubleTurnEffect) return "時間停止中は使えません";
        if (!Policy.HasTurns && skill.effect is DoubleTurnEffect) return $"{Policy.Ruleset.Name}では使えません（手番がない）";
        if (!skill.effect.CanUse(new SkillContext(this, gameBoard, player)))
        {
            int wait = skill.effect is ShieldEffect ? KingShieldWait(player) : 0;
            if (wait > 0) return $"王将の盾が割れたので、あと {wait} ターン張り直せない";
            return MagicTargetsKingOnly ? KingMagicBlockReason(skill.effect, DirectKingOf(player)) : "今は使えない";
        }
        return null;
    }

    // 討伐任務で、王将にかける魔法を今かけられない理由（対象の駒を選ばないので、何が足りないのかを文で出す）
    static string KingMagicBlockReason(SkillEffect effect, GamePiece king)
    {
        if (effect is SwordEffect) return "王将のまわり1マスに敵がいない";
        if (effect is ShieldEffect) return "王将はもう盾状態";
        if (effect is WingEffect) return "王将はもう翼状態";
        if (effect is CounterEffect) return "王将はもうカウンター状態";
        if (effect is PhalanxEffect) return king != null && king.hasPhalanx ? "王将はもうファランクス状態" : "先に王将を盾状態にする";
        if (effect is BombEffect) return "王将から狙えるマスがない";
        if (effect is BowEffect) return "王将の横・前方に射れる敵がいない";
        return "今は使えない";
    }

    // 自分の駒にかける魔法を、王将だけにかけられる対局か（討伐任務。GameModeDef.MagicTargetsKingOnly）
    public bool MagicTargetsKingOnly => match != null && match.Policy.MagicTargetsKingOnly;

    // skill が、対象の駒を選ばずに王将へかかる魔法か（討伐任務の盾・剣・翼・ワープ・ボム・弓矢。ワープ・ボム・弓矢は行き先だけ選ぶ）
    public bool AutoTargetsKing(SkillDefinition skill)
    {
        return MagicTargetsKingOnly && skill != null && skill.effect != null && skill.effect.PicksOwnPiece && skill.effect.TargetCount == 1;
    }

    // player が王将に盾を張れるまで、あと何ターンか（棋士戦。0 なら張れる。割れた直後の棋士の手番は、制限のターン数のまま）
    public int KingShieldWait(PlayerType player) => match != null ? match.KingShieldWait(player) : 0;

    public void UseSkill(PlayerType player, int slotIndex)
    {
        // 成りの選択中・スキルや狙撃の対象選択中・演出中は使えない
        if (isWaitingForPromoteChoice || IsSelectingSkillTarget || isSelectingSnipeTarget || IsBusy) return;
        if (!IsInTurn || IsCpuTurn || IsReplaying || IsPauseHeld || IsRealtimePaused) return;

        // 自分のターンであるかチェック
        PlayerType activePlayer = ActiveSide;
        if (player != activePlayer)
        {
            Debug.LogWarning("相手のターンにはスキルを使用できません。");
            return;
        }
        Player targetPlayer = PlayerOf(player);
        if (targetPlayer == null || targetPlayer.SkillDeck == null)
        {
            return;
        }
        SkillDeck deck = targetPlayer.SkillDeck;
        if (slotIndex < 0 || slotIndex >= deck.skills.Count)
        {
            return;
        }

        SkillDefinition skill = deck.skills[slotIndex];
        if (skill == null)
        {
            return;
        }

        // コスト・盤面の条件
        string reason = SkillBlockReason(player, skill);
        if (reason != null)
        {
            Debug.LogWarning($"スキル「{skill.skillName}」は使えません：{reason}");
            ShowStatus($"【{skill.skillName}】 {reason}");
            return;
        }

        // 対象を選ぶスキルは、選び終わってから発動する（ポイントもその時に消費）
        if (skill.effect.TargetCount > 0)
        {
            SkillContext context = new SkillContext(this, gameBoard, player);
            if (AutoTargetsKing(skill))
            {
                // 討伐任務：対象は王将に決まっているので選ばない（かけられるかは上の SkillBlockReason で確かめてある）
                GamePiece king = DirectKingOf(player);
                if (king == null) return;
                context.Targets.Add(new Vector2Int(king.X, king.Y));
                if (!skill.effect.UsesDestination && !skill.effect.AimsDirection)
                {
                    Dispatch(MatchAction.Magic(skill.Id, context.Targets, context.Orient));
                    return;
                }
            }
            BeginSkillTargetSelection(skill, context); // 王将に決まっている魔法は、行き先（ワープ・弓矢）・向き（剣・ボム）を選ぶところから
            return;
        }
        Dispatch(MatchAction.Magic(skill.Id)); // 対象を選ばない魔法はすぐ発動
    }

    // 発動（Dispatch の ExecutePlan から）：エナジー消費 → 魔法陣 → カットイン → 効果 →（手番を使うスキルは）演出を待って手番交代
    async void ExecuteSkill(SkillDefinition skill, SkillContext context)
    {
        if (!Policy.AwaitsEffects)
        {
            ExecuteSkillNow(skill, context); // 合戦将棋型：カットインなし・その場で効果
            return;
        }
        PlayerType player = context.Player;
        Player targetPlayer = PlayerOf(player);
        bool endsTurn = skill.EndsTurn;
        string rankLabel = SkillRanks.Label(skill.rank);
        Vector2Int? focus = context.Targets.Count > 0 ? context.Targets[0] : (Vector2Int?)null;

        // 選択状態を解除し、演出のあいだは操作できないようにする
        ResetSelectionState();
        isResolvingAction = true;

        // コスト消費（発動の時点で払う。対象選択を取り消したときは払わない）
        targetPlayer.ConsumePoint(skill.cost);
        if (skill.rank == SkillRank.Transcendent && !TutorialAllUsable) match.MarkTranscendentUsed(player); // 超常魔法は 1 対局に 1 回（自由練習は何度でも）
        UpdateActivePlayerSkillUI();
        Debug.Log($"プレイヤー {(player == PlayerType.Player1 ? "1" : "2")} が{rankLabel}「{skill.skillName}」を発動！（エナジー -{skill.cost}）");
        ShowStatus($"【{rankLabel}】 {skill.skillName}！");

        try
        {
            if (magicFx != null) magicFx.PlayCast(skill, focus);
            await Awaitable.WaitForSecondsAsync(0.25f, destroyCancellationToken);
            string side = player == PlayerType.Player1 ? "先手" : "後手";
            await CutInEffect.Instance.PlayAsync(skill.skillName, $"{side}・{rankLabel}", skill.color, destroyCancellationToken);
        }
        catch (System.OperationCanceledException)
        {
            return; // シーンを離れた
        }

        if (!IsInTurn)
        {
            isResolvingAction = false;
            return;
        }

        // 効果（盤面はすぐ変わり、演出は Timeline の時刻どおりに再生される）
        context.Timeline = new SpecialContext(this, gameBoard, player, specialFx);
        context.Fx = magicFx;
        pendingActionFxTime = 0f;
        ActiveSpecial = context.Timeline;
        try
        {
            skill.Use(context);
        }
        catch (System.Exception e)
        {
            Debug.LogException(e);
        }
        finally
        {
            ActiveSpecial = null;
        }
        RunCounters(context.Timeline); // 剣などの取りがカウンターに無効にされたら反撃される（Prototype の castMagic の resolveCounters）

        if (!endsTurn && IsOnlineMatch)
        {
            // オンライン対戦時はサーバーへ通知（手番を使わない今までのスキルのみ）
            NetworkManager.Instance.SendUseSkillRequest();
        }

        if (endsTurn)
        {
            // 演出を見せ終わってから、勝敗の判定と手番の交代
            float wait = Mathf.Max(pendingActionFxTime, context.Timeline.Time + 0.3f);
            pendingActionFxTime = 0f;
            try
            {
                await Awaitable.WaitForSecondsAsync(wait, destroyCancellationToken);
            }
            catch (System.OperationCanceledException)
            {
                return;
            }
            FlushScheduledFx();
            isResolvingAction = false;
            UpdateActivePlayerSkillUI();
            if (ResolveKingLoss()) return;
            if (IsInTurn) NextState();
            return;
        }

        // 手番を使わないスキル：演出は待たずに、続けて操作できる
        // （演出の時刻に合わせた盤面の変更があれば、ここで済ませる。次の行動と順番が前後しないように）
        FlushScheduledFx();
        pendingActionFxTime = 0f;
        isResolvingAction = false;
        UpdateActivePlayerSkillUI();
        if (ResolveKingLoss()) return; // スキルで王将が全部いなくなった（爆発では王将は倒せないので、今のスキルでは起きない）
        if (TimeStopAfterAction(false)) return; // 時間停止中は 1 回に数える（使い切ったら予定を処理して、手番を続ける）
        SwallowOpenHoles(); // 開いているブラックホールの範囲に入った駒を飲み込む
        isActivePlayerInCheck = CheckRules.IsInCheck(gameBoard, player);
        ShowStatus($"【{rankLabel}】 {skill.skillName} 発動！" +
            (string.IsNullOrEmpty(IdleStatusText) ? "" : "\n" + IdleStatusText));
        CheckTranscendentUnlock(); // 手番を続ける行動のあとも解放を判定する（Prototype の afterAction）
    }

    void BeginSkillTargetSelection(SkillDefinition skill, SkillContext context)
    {
        SkillEffect effect = skill.effect;
        BeginTargetSelection(new TargetSelection
        {
            Title = skill.skillName,
            Count = effect.TargetCount,
            Chosen = context.Targets,
            IsValid = pos => effect.AimsDirection ? effect.CanAimFrom(context, pos) : effect.IsValidTarget(context, pos),
            Prompt = index => effect.GetTargetPrompt(index),
            Preview = cursor => effect.GetPreview(context, cursor),
            // 選び終わった：「魔法」行動を Dispatch（ポイントは発動するときに消費する）
            OnComplete = () => Dispatch(MatchAction.Magic(skill.Id, context.Targets, context.Orient)),
            AreaColor = skill.color,
            BlockedText = effect.BlockedText,
            OrientCount = Mathf.Max(1, effect.AimsDirection ? effect.AimCount : effect.OrientCount),
            Orient = context.Orient,
            SetOrient = orient => context.Orient = orient,
            OrientLabel = effect.GetOrientLabel,
            AimsDirection = effect.AimsDirection,
            AimPrompt = effect.AimPrompt,
            AimDestination = effect.AimsDirection && effect.UsesDestination ? (System.Func<Vector2Int>)(() => effect.GetAimDestination(context)) : null,
            AimHasSteps = effect.AimsDirection && effect.AimCount > 8,
            OrientOfDirection = dir => effect.OrientOfDirection(context, dir),
            // 2 段階で選ぶ魔法（ワープ・ボム・弓矢）：対象のあとに行き先 →「魔法」行動に行き先 to を付けて Dispatch
            IsValidDestination = effect.UsesDestination ? (System.Func<Vector2Int, bool>)(pos => effect.IsValidDestination(context, pos)) : null,
            DestinationPrompt = effect.GetDestinationPrompt,
            DestinationActionLabel = cursor => effect.GetDestinationActionLabel(context, cursor),
            FixedToKing = context.Targets.Count > 0,
            OnCompleteTo = to =>
            {
                context.Destination = to;
                // 向きで行き先を選ぶ魔法（ボム）は、行き先だけを行動に入れる（向きは入れない）
                Dispatch(MatchAction.Magic(skill.Id, context.Targets, effect.AimsDirection ? 0 : context.Orient, to));
            },
        });
    }

    // マスを選ぶモードに入る（スキル・必殺技の共通）
    void BeginTargetSelection(TargetSelection selection)
    {
        // 駒の選択・持ち駒の選択を解除してから対象選択に入る
        selectedPiece = null;
        isSelectingHand = false;
        isDroppingHand = false;
        currentMovablePositions.Clear();
        ClearBoardHighlight();
        SetDarkOverlayActive(false);
        HideHandPanel();

        targetSelection = selection;
        lastPreviewCursor = new Vector2Int(-1, -1);

        // 必殺技：画面を暗くし、使う駒と、選べるマスにいる駒を光らせる
        if (selection.Caster != null)
        {
            SetDarkOverlayActive(true);
            selection.Caster.SetHighlight(true);
            highlightedPieces.Add(selection.Caster);
            foreach (Vector2Int pos in selection.Preview(new Vector2Int(-1, -1)).Panels)
            {
                GamePiece q = gameBoard.GetPieceAt(pos.x, pos.y);
                if (q != null && q != selection.Caster)
                {
                    q.SetHighlight(true);
                    highlightedPieces.Add(q);
                }
            }
        }
        if (selection.IsAiming) BeginAim(selection);
        else if (selection.FixedToKing) HighlightTargetOrigin(selection);
        UpdateTargetPrompt(null);
        UpdateActivePlayerSkillUI();
    }

    // 対象が王将に決まっている魔法の行き先を選んでいる間に、王将が動いた（ボスの攻撃に押し出された など）：今のマスから選び直す
    void FollowFixedKing(TargetSelection selection)
    {
        GamePiece king = DirectKingOf(ActiveSide);
        if (king == null) return;
        Vector2Int pos = new Vector2Int(king.X, king.Y);
        if (selection.Chosen[0] == pos) return;
        selection.Chosen[0] = pos;
        HighlightTargetOrigin(selection);
        lastPreviewCursor = new Vector2Int(-1, -1); // 行き先の候補を光らせ直す
    }

    // 案内文（範囲を選べないときはその理由、向きを切り替えられるときは今の向きも出す）
    void UpdateTargetPrompt(SkillPreview preview)
    {
        if (Hud == null || targetSelection == null) return;
        TargetSelection selection = targetSelection;
        string prompt = selection.IsChoosingDestination
            ? selection.DestinationPrompt() + (selection.FixedToKing ? "" : "（同じ駒で F：選び直し）")
            : selection.IsAiming ? selection.AimPrompt : selection.Prompt(selection.Chosen.Count);
        string orient = "";
        if (selection.IsAiming)
        {
            orient = $"\n向き: {selection.OrientLabel(selection.Orient)}（{Seat.Keys.MoveLabel} で変更・斜めも可" +
                (selection.AimHasSteps ? $"／{(Seat.Keys.ShowsPad ? Seat.Keys.MenuCycleLabel : Seat.Keys.LabelOf(SeatAction.Orient))} で1マスずつ" : "") + "）";
        }
        else if (selection.OrientCount > 1 && !selection.AimsDirection)
        {
            string label = selection.OrientLabel != null ? selection.OrientLabel(selection.Orient) : "";
            orient = $"\n向き: {(string.IsNullOrEmpty(label) ? (selection.Orient + 1).ToString() : label)}（R で切り替え）";
        }
        string blocked = preview != null && (preview.IsBlocked || (selection.IsAiming && preview.Area.Count == 0)) ? $"\n× {selection.BlockedText}" : "";
        // 王将の直接操作（討伐任務）：魔法のボタン（X）で魔法のリングごと閉じる。範囲の向きは LB・RB
        string close = UsesDirectKing(Seat) && selection.Caster == null ? $" / 閉じる: {Seat.Keys.LabelOf(SeatAction.MagicMenu)}" : "";
        if (close.Length > 0 && orient.Length > 0 && Seat.Keys.ShowsPad) orient =orient.Replace("（R で切り替え）", $"（{Seat.Keys.MenuCycleLabel} で切り替え）");
        Hud.SetStatusText($"【{selection.Title}】 {prompt} (決定: F / 取消: Space{close}){orient}{blocked}");
    }

    // 範囲の向きを次へ（R キー。step が -1 なら前へ）。向きが1つしかなければ何もしない
    public void RotateTargetOrient(int step = 1)
    {
        TargetSelection selection = targetSelection;
        if (selection == null || selection.OrientCount <= 1) return;
        if (selection.AimsDirection && !selection.IsAiming) return; // 剣・ボム：向きは駒を選んだあとに選ぶ
        SetTargetOrient(selection, (selection.Orient + step + selection.OrientCount) % selection.OrientCount);
    }

    void SetTargetOrient(TargetSelection selection, int orient)
    {
        selection.Orient = orient;
        if (selection.SetOrient != null) selection.SetOrient(orient);
        lastPreviewCursor = new Vector2Int(-1, -1); // 光らせ直す
    }

    // ------------------------------------------------------------
    //  発動する向きを選ぶ（剣・ボム。SkillEffect.AimsDirection）
    // ------------------------------------------------------------

    // 斜めから上下左右へ変わったとき、反映を待つ秒数。斜めの 2 つのキーを離すとき、
    // 先に片方だけ離れても斜めのままにする（押し続ければ、この秒数のあとで上下左右に変わる）
    const float AimReleaseSec = 0.12f;

    // 向きを選ぶ段階に入った：最初の向き（前）から始める。メニューの操作で倒したままの向きは、倒し直すまで使わない
    void BeginAim(TargetSelection selection)
    {
        SetTargetOrient(selection, 0);
        selection.AimHeldDir = Seat.Keys.HeldDir8();
        selection.AimPending = false;
        HighlightTargetOrigin(selection);
    }

    // 向きを選んでいる間：十字キー・左スティック（斜めも）で向き、決定で発動、取消で駒の選び直し（王将に決まっていれば、やめる）
    void HandleAim(TargetSelection selection)
    {
        Vector2Int origin = selection.Chosen[selection.Chosen.Count - 1];
        GamePiece piece = gameBoard.GetPieceAt(origin.x, origin.y);
        if (piece == null || piece.player != ActiveSide)
        {
            CancelTargetSelection(); // 選んだ駒がいなくなった（合戦将棋型で、選んでいる間に取られた など）
            return;
        }
        if (gameCursor.X != origin.x || gameCursor.Y != origin.y) gameCursor.SetPosition(origin.x, origin.y);

        ReadAimDirection(selection);
        // LB：左回り、RB・R キー：右回りに 1 つずつ
        if (Seat.Keys.IsPressed(SeatAction.MenuPrev)) RotateTargetOrient(-1);
        else if (Seat.Keys.IsPressed(SeatAction.MenuNext) || SeatKeys.Pressed(Seat.Keys.Orient)) RotateTargetOrient();
        if (lastPreviewCursor != origin)
        {
            lastPreviewCursor = origin;
            ShowTargetPreview(selection, origin);
        }

        if (OkPressed())
        {
            SkillPreview preview = selection.Preview(origin);
            if (preview.IsBlocked || preview.Area.Count == 0)
            {
                Debug.Log(selection.BlockedText);
                if (skillAreaView != null) skillAreaView.Shake();
                return;
            }
            EndTargetSelection();
            if (selection.AimDestination != null) selection.OnCompleteTo(selection.AimDestination());
            else selection.OnComplete();
        }
        else if (CancelPressed())
        {
            if (selection.FixedToKing)
            {
                CancelTargetSelection();
                return;
            }
            selection.Chosen.RemoveAt(selection.Chosen.Count - 1);
            ClearBoardHighlight();
            lastPreviewCursor = new Vector2Int(-1, -1);
            UpdateTargetPrompt(null);
        }
    }

    // 倒した向きを、発動する向きにする（離しても、最後に倒した向きのまま）
    void ReadAimDirection(TargetSelection selection)
    {
        Vector2Int dir = Seat.Keys.HeldDir8();
        Vector2Int prev = selection.AimHeldDir;
        if (dir != prev)
        {
            bool releasing = prev.x != 0 && prev.y != 0 && (dir == new Vector2Int(prev.x, 0) || dir == new Vector2Int(0, prev.y));
            selection.AimHeldDir = dir;
            selection.AimPending = dir != Vector2Int.zero;
            selection.AimApplyAt = Time.unscaledTime + (releasing ? AimReleaseSec : 0f);
        }
        if (!selection.AimPending || Time.unscaledTime < selection.AimApplyAt) return;
        selection.AimPending = false;

        // 画面の向き（右 +x・上 +y）→ 盤の向き（段 x・筋 y）。本将棋型の後手の手番は盤が回っているので逆
        Vector2Int boardDir = new Vector2Int(dir.y, dir.x);
        if (IsCursorFlipped(Seat)) boardDir = -boardDir;
        int orient = selection.OrientOfDirection(boardDir);
        if (orient >= 0 && orient != selection.Orient) SetTargetOrient(selection, orient);
    }

    // 光らせるマス・塗る範囲・カーソルの札・案内文を、カーソル cursor（向きを選んでいる間は選んだ駒のマス）に合わせる
    void ShowTargetPreview(TargetSelection selection, Vector2Int cursor)
    {
        SkillPreview preview = selection.Preview(cursor);
        gameBoard.AllDeactivePanel();
        Seat.PreviewPanels.Clear();
        foreach (Vector2Int pos in preview.Panels)
        {
            gameBoard.ActivePanel(GameHelper.CalcPanelNum(pos.x, pos.y));
            Seat.PreviewPanels.Add(pos);
        }
        MarkSelectionsDirty();
        if (skillAreaView != null) skillAreaView.Show(preview.Area, preview.Blockers, selection.AreaColor);
        if (ruleHints != null)
        {
            // 選べるマスの外枠とカーソルの札（「ここに発動」／「× 選べない」）
            bool ok;
            string action;
            if (selection.IsAiming)
            {
                ok = !preview.IsBlocked && preview.Area.Count > 0;
                action = $"{selection.OrientLabel(selection.Orient)}に発動";
            }
            else if (selection.IsChoosingDestination)
            {
                ok = !preview.IsBlocked && selection.IsValidDestination(cursor);
                action = ok ? selection.DestinationActionLabel(cursor) : "";
            }
            else
            {
                ok = !preview.IsBlocked && selection.IsValid(cursor);
                bool more = selection.Chosen.Count + 1 < selection.Count || selection.IsValidDestination != null || selection.AimsDirection;
                action = more ? "ここを選ぶ" : "ここに発動";
            }
            ruleHints.ShowTargeting(Seat, preview.Panels, cursor, ok, selection.AreaColor, action);
        }
        UpdateTargetPrompt(preview);
    }

    void HandleTargetSelection()
    {
        TargetSelection selection = targetSelection;
        Vector2Int cursor = new Vector2Int(gameCursor.X, gameCursor.Y);
        if (selection.FixedToKing) FollowFixedKing(selection);
        if (selection.IsAiming)
        {
            HandleAim(selection);
            return;
        }

        if (Seat.Keys.IsPressed(SeatAction.Orient))
        {
            RotateTargetOrient();
        }

        // カーソルが動いたら（向きを変えたら）、光らせるマス・塗る範囲を更新する
        if (cursor != lastPreviewCursor)
        {
            lastPreviewCursor = cursor;
            ShowTargetPreview(selection, cursor);
        }

        if (OkPressed())
        {
            if (selection.IsChoosingDestination)
            {
                ChooseTargetDestination(selection, cursor);
                return;
            }
            SkillPreview preview = selection.Preview(cursor);
            if (preview.IsBlocked)
            {
                Debug.Log(selection.BlockedText);
                if (skillAreaView != null) skillAreaView.Shake();
                return;
            }
            if (!selection.IsValid(cursor))
            {
                Debug.Log("そのマスは選べません");
                return;
            }

            selection.Chosen.Add(cursor);
            lastPreviewCursor = new Vector2Int(-1, -1); // 選択状態が変わったので光らせ直す
            if (selection.IsChoosingDestination)
            {
                HighlightTargetOrigin(selection); // 2 段階で選ぶ魔法：次は行き先
                UpdateTargetPrompt(null);
                return;
            }
            if (selection.IsAiming)
            {
                BeginAim(selection); // 剣・ボム：次は発動する向き
                UpdateTargetPrompt(null);
                return;
            }
            if (selection.Chosen.Count < selection.Count)
            {
                UpdateTargetPrompt(null);
                return;
            }

            EndTargetSelection();
            selection.OnComplete();
        }
        else if (CancelPressed())
        {
            CancelTargetSelection();
        }
    }

    // 2 段階で選ぶ魔法の行き先を選んでいる段階で F（Prototype の HumanController.tap・pickOrigin）：
    //  最後に選んだ対象と同じマス … 対象選びに戻る
    //  行き先に選べるマス          … 発動（OnCompleteTo）
    //  ほかの選べる対象            … その対象で選び直す
    //  それ以外                    … 何もしない（Unity の対象選択は、選べないマスを押しても解除しない）
    // 対象が王将に決まっている魔法（FixedToKing）は、行き先に選べるマスで発動するだけ（対象の選び直しはない）
    void ChooseTargetDestination(TargetSelection selection, Vector2Int cursor)
    {
        if (selection.FixedToKing && !selection.IsValidDestination(cursor))
        {
            Debug.Log("そのマスは選べません");
            return;
        }
        int last = selection.Chosen.Count - 1;
        Vector2Int origin = selection.Chosen[last];
        if (cursor == origin)
        {
            selection.Chosen.RemoveAt(last);
            ClearBoardHighlight();
            lastPreviewCursor = new Vector2Int(-1, -1);
            UpdateTargetPrompt(null);
            return;
        }
        if (selection.IsValidDestination(cursor))
        {
            EndTargetSelection();
            selection.OnCompleteTo(cursor);
            return;
        }
        selection.Chosen.RemoveAt(last);
        if (!selection.Preview(cursor).IsBlocked && selection.IsValid(cursor))
        {
            selection.Chosen.Add(cursor);
            HighlightTargetOrigin(selection);
        }
        else
        {
            selection.Chosen.Add(origin);
            Debug.Log("そのマスは選べません");
        }
        lastPreviewCursor = new Vector2Int(-1, -1);
        UpdateTargetPrompt(null);
    }

    // 行き先を選ぶ段階に入った：選んだ対象の駒を光らせる（選び直したら光らせ直す）
    void HighlightTargetOrigin(TargetSelection selection)
    {
        ClearBoardHighlight();
        Vector2Int origin = selection.Chosen[selection.Chosen.Count - 1];
        GamePiece piece = gameBoard.GetPieceAt(origin.x, origin.y);
        if (piece == null) return;
        piece.SetHighlight(true);
        highlightedPieces.Add(piece);
    }

    // 対象選択をやめる（スキルのポイント・必殺技のチャージは減らない）。「必殺技をやめる」ボタン・Space
    public void CancelTargetSelection()
    {
        if (targetSelection == null) return;
        EndTargetSelection();
        ShowIdleStatus();
    }

    void EndTargetSelection()
    {
        if (ruleHints != null) ruleHints.HideTargeting(Seat);
        targetSelection = null;
        Seat.PreviewPanels.Clear();
        selectedPiece = null;
        gameBoard.AllDeactivePanel();
        if (skillAreaView != null) skillAreaView.Hide();
        ClearBoardHighlight();
        SetDarkOverlayActive(false);
        UpdateActivePlayerSkillUI();
    }

    public void OnServerUseSkill(PlayerType activePlayer)
    {
        Debug.Log($"プレイヤー {(activePlayer == PlayerType.Player1 ? "1" : "2")} がスキルを使用しました！");
        ShowStatus(NetworkManager.Instance != null && activePlayer == NetworkManager.Instance.MyPlayerType ? "魔法を使った！" : "相手の魔法！");
    }

    public void UpdateActivePlayerSkillUI()
    {
        Player activePlayer = CurrentPlayer;
        if (activePlayer == null) return;

        // エナジーのゲージ：手番のプレイヤーの枠を目立たせる
        foreach (Player p in new[] { player1, player2 })
        {
            if (p != null && p.PointManager != null) p.PointManager.SetActivePlayer(p == activePlayer);
        }

        // チュートリアル：練習相手は魔法を持たないので、相手の番でも自分の魔法を出したままにする（押せるのは自分の番だけ）
        Player deckOwner = IsTutorial && player1 != null ? player1 : activePlayer;
        SkillDeck activeDeck = deckOwner.SkillDeck;

        if (activeDeck == null || skillSlotUIs == null) return;

        // 討伐任務：魔法は左の列の一覧（RaidLoadoutView）に出すので、ふつうのスキルボタンは隠す
        if (HidesSkillSlots)
        {
            foreach (SkillButtonUI ui in skillSlotUIs)
            {
                if (ui.button != null && ui.button.gameObject.activeSelf) ui.button.gameObject.SetActive(false);
            }
            return;
        }

        // 王将の直接操作（討伐任務）：魔法のリングで選んでいる枠は、名前を黄色にして少し大きくし、キーは「決定」のボタン
        int menuPick = FocusSkillMenuIndex;
        for (int i = 0; i < skillSlotUIs.Length; i++)
        {
            bool picked = i == menuPick;
            if (skillSlotUIs[i].button != null) skillSlotUIs[i].button.transform.localScale = picked ? Vector3.one * 1.1f : Vector3.one;
            if (i < activeDeck.skills.Count)
            {
                SkillDefinition skill = activeDeck.skills[i];
                if (skill != null)
                {
                    skillSlotUIs[i].button.gameObject.SetActive(true);
                    string key = picked ? Seat.Keys.LabelOf(SeatAction.Ok) : Seat.Keys.SkillLabel(i);
                    string name = picked ? $"<color=#FFE14D>{skill.skillName}</color>" : skill.skillName;
                    skillSlotUIs[i].nameText.text = string.IsNullOrEmpty(key) ? name : $"{name} [{key}]";
                    skillSlotUIs[i].costText.text = RaidLoadoutView.CostText(skill.cost);
                    // エナジーが足りていて、今の盤面で効果の対象がある（盾をかけられる駒がある など）ときだけ押せる
                    // CPU の手番は、CPU の魔法を見せるだけで押せない
                    bool usable = deckOwner == activePlayer && !IsCpuSide(activePlayer.PlayerType) && CanUseSkill(activePlayer.PlayerType, skill);
                    skillSlotUIs[i].button.interactable = usable;
                    ShowSkillIcon(skillSlotUIs[i], skill, usable);
                }
                else
                {
                    skillSlotUIs[i].button.gameObject.SetActive(false);
                }
            }
            else
            {
                skillSlotUIs[i].button.gameObject.SetActive(false);
            }
        }
    }

    public void OnSkillSlotClicked(int slotIndex)
    {
        PlayerType activePlayer = ActiveSide;
        UseSkill(activePlayer, slotIndex);
        UpdateActivePlayerSkillUI();
    }
}

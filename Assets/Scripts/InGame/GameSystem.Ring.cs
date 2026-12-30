using System.Collections.Generic;
using UnityEngine;

// 錬成・魔法のリングメニュー（どのモードでも。入力の判定は RingMenu.cs、見た目は RingMenuView.cs）。GameSystem の続き（partial）。
//
//  ・LB（魔法）・RB（錬成）：押している間だけ開く。左スティック・十字キーで選び、離すと決定。何も選ばずに離すか B で閉じる
//  ・X（魔法）・Y（錬成）、キーボードの E・H：短く押すと開いたままになり、方向で選んで A（F）で決定。押したまま選んで離しても決定になる
//  ・リングの場所は対局の間ずっと同じ（上から時計回りに、コストの安い順。8 つを超えたら 2 ページ目）。今使えないものも、詰めずに暗く出す
//  ・使えないものを離して決定しようとしたら、閉じて理由を王将の近くの札にも出す。A なら開いたまま理由を出す
//  ・対象を選ばない超常魔法は 1 対局に 1 回だけなので、離しただけでは発動せず、A で決定する
//  ・ページが複数あるとき（自由練習・通常対局で編成にない駒を持ち駒にしているとき）は、LB・RB で切り替える（押したままのときは、押していないほう）
public partial class GameSystem
{
    // ------------------------------------------------------------
    //  見た目（RingMenuView）が読むもの
    // ------------------------------------------------------------

    // side のリングに並べる番号（錬成：ForgeRecipes の番号・魔法：編成の枠の番号・-1 = 空き）。場所は RingMenu.SlotOf。対局の間は変わらない
    public void GetRingOrder(PlayerType side, bool forge, List<int> into)
    {
        if (!forge)
        {
            GetSkillMenuOrder(side, into);
            return;
        }
        GetForgeMenuOrder(side, into);
        // 通常対局：1 ページ目は編成で選んだ駒だけにして、持ち駒からだけ置ける駒は 2 ページ目（「持ち駒」）から並べる（間は -1）
        int picked = 0;
        while (picked < into.Count && IsForgePicked(side, ForgeRecipes[into[picked]])) picked++;
        if (picked == into.Count) return;
        for (; picked % RingMenu.Slots != 0; picked++) into.Insert(picked, -1);
    }

    // リングに出すか（錬成：編成で選んでいない駒は、持ち駒にあるときだけ）
    public bool IsRingItemShown(PlayerType side, bool forge, int item) => item >= 0 && (!forge || IsForgeShown(side, ForgeRecipes[item]));

    // 錬成のリングの page ページが、編成で選んでいない「持ち駒」のページか
    public bool IsHandPage(PlayerType side, int page)
    {
        GetRingOrder(side, true, ringBuffer);
        int first = page * RingMenu.Slots;
        return first < ringBuffer.Count && ringBuffer[first] >= 0 && !IsForgePicked(side, ForgeRecipes[ringBuffer[first]]);
    }

    public RingMenu RingOf(PlayerType side) => MenuSeatOf(side)?.Ring;

    // リングのページの数（出すもののある、いちばん後ろのページまで）
    public int RingPagesOf(PlayerType side, bool forge)
    {
        GetRingOrder(side, forge, ringBuffer);
        for (int i = ringBuffer.Count - 1; i >= RingMenu.Slots; i--)
        {
            if (IsRingItemShown(side, forge, ringBuffer[i])) return RingMenu.PageOf(i) + 1;
        }
        return 1;
    }

    // 決定に A が要る魔法か（離しただけでは発動しない）：対象を選ばずにすぐ発動する超常魔法
    public bool NeedsRingConfirm(SkillDefinition skill) => skill != null && skill.rank == SkillRank.Transcendent && FiresAtOnce(skill);

    // 決定するとすぐ発動する魔法か（対象・行き先・向きを選ばない）
    bool FiresAtOnce(SkillDefinition skill) =>
        skill.effect.TargetCount == 0 || (AutoTargetsKing(skill) && !skill.effect.UsesDestination && !skill.effect.AimsDirection);

    static readonly List<int> ringBuffer = new List<int>(); // 作業用（メインスレッドだけで使う）

    // ------------------------------------------------------------
    //  開く
    // ------------------------------------------------------------

    // このフレームに押されたボタンでリングを開く。開いたら true
    bool TryOpenRing(InputSeat s)
    {
        SeatKeys k = s.Keys;
        if (k.IsPressed(SeatAction.MagicRing)) OpenRing(s, false, SeatAction.MagicRing);
        else if (k.IsPressed(SeatAction.ForgeRing)) OpenRing(s, true, SeatAction.ForgeRing);
        else if (k.IsPressed(SeatAction.ForgeMenu)) OpenRing(s, true, SeatAction.ForgeMenu);
        else if (k.IsPressed(SeatAction.MagicMenu)) OpenRing(s, false, SeatAction.MagicMenu);
        else return false;
        return true;
    }

    void OpenRing(InputSeat s, bool forge, SeatAction button)
    {
        if (!UsesDirectKing(s)) DeselectForRaidMenu();
        PlayerType me = MenuOwner(s);
        GetRingOrder(me, forge, ringBuffer);
        if (ringBuffer.Count == 0)
        {
            if (s.Menu != DirectMenu.None) CloseDirectMenu(s);
            ShowStatus(!forge ? "【魔法】 編成した魔法がありません"
                : IsShogiBoss ? "【錬成】 棋士戦では使えない。王将と魔法で戦おう" : "【錬成】 錬成できる駒がありません");
            return;
        }
        s.MenuForgeIndex = -1;
        s.MenuSkillIndex = -1;
        bool tapStays = button == SeatAction.ForgeMenu || button == SeatAction.MagicMenu;
        s.Ring.Open(true, button, tapStays, s.Keys.RawDir8(), Time.unscaledTime, Time.frameCount);
        ShowRing(s, forge);
    }

    // 置くマス・対象の選択から B で戻った：選んでいたものを選んだまま、開いたままのリングにする
    void ReopenRing(InputSeat s, bool forge)
    {
        s.Ring.Open(false, forge ? SeatAction.ForgeMenu : SeatAction.MagicMenu, true, s.Keys.RawDir8(), Time.unscaledTime, Time.frameCount);
        GetRingOrder(MenuOwner(s), forge, ringBuffer);
        int pick = RingPick(s, forge);
        s.Ring.Page = pick >= 0 ? RingMenu.PageOf(ringBuffer.IndexOf(pick)) : 0;
        ShowRing(s, forge);
    }

    void ShowRing(InputSeat s, bool forge)
    {
        s.Menu = forge ? DirectMenu.Forge : DirectMenu.Magic;
        s.PlacingRecipe = null;
        ClearDirectPlacement(s);
        SetDirectCursorVisible(s, false);
        ShowRingPrompt(s);
        UpdateActivePlayerSkillUI();
    }

    // ------------------------------------------------------------
    //  開いている間
    // ------------------------------------------------------------

    void HandleRing(InputSeat s)
    {
        SeatKeys k = s.Keys;
        RingMenu ring = s.Ring;
        PlayerType me = MenuOwner(s);
        bool forge = s.Menu == DirectMenu.Forge;
        SetDirectCursorVisible(s, false);
        if (CancelPressed())
        {
            CloseDirectMenu(s);
            return;
        }

        int pages = RingPagesOf(me, forge);
        bool toMagic = k.IsPressed(SeatAction.MagicRing), toForge = k.IsPressed(SeatAction.ForgeRing);
        if (toMagic || toForge)
        {
            if (pages <= 1)
            {
                OpenRing(s, toForge, toForge ? SeatAction.ForgeRing : SeatAction.MagicRing); // そのボタンのリングを開き直す
                return;
            }
            // ページの切り替え（LB：前・RB：次）。選んでいたものは外す
            ring.Page = (ring.Page + (toForge ? 1 : pages - 1)) % pages;
            SetRingPick(s, forge, -1);
            ShowRingPrompt(s);
        }
        else if (pages > 1 && SeatKeys.Pressed(k.Orient)) // キーボード：R で次のページ
        {
            ring.Page = (ring.Page + 1) % pages;
            SetRingPick(s, forge, -1);
            ShowRingPrompt(s);
        }
        else if (!ring.Holding && k.IsPressed(forge ? SeatAction.ForgeMenu : SeatAction.MagicMenu))
        {
            CloseDirectMenu(s); // 同じボタンをもう一度：閉じる
            return;
        }
        else if (k.IsPressed(forge ? SeatAction.MagicMenu : SeatAction.ForgeMenu))
        {
            OpenRing(s, !forge, forge ? SeatAction.MagicMenu : SeatAction.ForgeMenu); // もう片方へ切り替え
            return;
        }

        int pick = RingPick(s, forge);
        if (pick >= 0 && !IsRingItemShown(me, forge, pick)) // 選んでいた持ち駒がなくなった
        {
            SetRingPick(s, forge, pick = -1);
            ShowRingPrompt(s);
        }
        if (ring.Steer(k.RawDir8(), Time.unscaledTime, out Vector2Int dir))
        {
            GetRingOrder(me, forge, ringBuffer);
            int at = RingMenu.IndexAt(dir, ringBuffer.Count, ring.Page, pick >= 0 ? ringBuffer.IndexOf(pick) : -1);
            int item = at >= 0 && IsRingItemShown(me, forge, ringBuffer[at]) ? ringBuffer[at] : -1;
            if (item != pick)
            {
                SetRingPick(s, forge, pick = item);
                ShowRingPrompt(s);
                UpdateActivePlayerSkillUI();
            }
        }

        bool wasHolding = ring.Holding;
        if (ring.Released(k.IsHeld(ring.Button), Time.unscaledTime, Time.frameCount))
        {
            if (pick < 0) CloseDirectMenu(s, ring.SteeredDir ? null : $"【{(forge ? "錬成" : "魔法")}】 {k.LabelOf(ring.Button)} を押したまま {k.RingPickLabel} で選び、離すと決定");
            else ConfirmRing(s, true);
            return;
        }
        if (wasHolding && !ring.Holding) ShowRingPrompt(s); // 開いたままに変わった：操作の案内を書き直す
        if (OkPressed())
        {
            if (pick >= 0) ConfirmRing(s, false);
            else ShowRingPrompt(s);
        }
    }

    static int RingPick(InputSeat s, bool forge) => forge ? s.MenuForgeIndex : s.MenuSkillIndex;

    static void SetRingPick(InputSeat s, bool forge, int item)
    {
        if (forge) s.MenuForgeIndex = item;
        else s.MenuSkillIndex = item;
    }

    // 選んでいるものに決定する。released：ボタンを離して決定した（使えないものなら閉じる）。false なら A で決定した（使えないものなら開いたまま）
    void ConfirmRing(InputSeat s, bool released)
    {
        PlayerType me = MenuOwner(s);
        bool forge = s.Menu == DirectMenu.Forge;
        ForgeRecipe recipe = forge ? ForgeRecipes[s.MenuForgeIndex] : null;
        SkillDefinition skill = forge ? null : GetSkillDeck(me).skills[s.MenuSkillIndex];
        string reason = forge ? PlaceBlockReason(me, recipe) : SkillBlockReason(me, skill);
        if (reason != null)
        {
            if (released) CloseDirectMenu(s, $"【{(forge ? recipe.label : skill.skillName)}】 {reason}");
            else ShowRingPrompt(s);
            GamePiece king = DirectKingOf(me);
            if (king != null && ruleHints != null && released)
            {
                attackNoticeSide = me;
                ruleHints.ShowNotice(king.X, king.Y, reason);
            }
            return;
        }
        if (forge)
        {
            BeginForgePlacement(s, recipe);
            return;
        }
        if (released && NeedsRingConfirm(skill))
        {
            ShowRingPrompt(s); // 開いたままにして、A を待つ
            return;
        }
        LeaveRing(s);
        UseSkill(me, s.MenuSkillIndex);
        if (targetSelection != null) BeginDirectTargeting(s); // 対象を選ぶ（B で魔法の選び直し）
        else CloseDirectMenu(s, $"【{SkillRanks.Label(skill.rank)}】 {skill.skillName} 発動！");
    }

    // リングを出るとき：選ぶのに倒した方向を、中央に戻るまで王将・カーソルの操作に使わない
    static void LeaveRing(InputSeat s)
    {
        if (!s.Ring.SteeredDir) return;
        s.Ring.ClearSteered();
        s.Keys.BlockDirUntilNeutral();
    }

    // 案内文：選んでいるもの（使えないときは理由）と、操作
    void ShowRingPrompt(InputSeat s)
    {
        PlayerType me = MenuOwner(s);
        SeatKeys k = s.Keys;
        bool forge = s.Menu == DirectMenu.Forge;
        int pick = RingPick(s, forge);
        string head = forge ? "【錬成：駒を選ぶ】" : "【魔法を選ぶ】";
        bool confirm = false;
        if (pick >= 0)
        {
            string name, price, reason;
            if (forge)
            {
                ForgeRecipe r = ForgeRecipes[pick];
                int hand = PlaceableHandOf(me, r);
                name = r.label;
                price = hand > 0 ? $"持ち駒 ×{hand}" : $"{r.cost} エナジー";
                reason = PlaceBlockReason(me, r);
            }
            else
            {
                SkillDefinition skill = GetSkillDeck(me).skills[pick];
                name = skill.skillName;
                price = $"{skill.cost} エナジー";
                reason = SkillBlockReason(me, skill);
                confirm = NeedsRingConfirm(skill);
            }
            head += $" {name}（{price}）{(reason != null ? $"　× {reason}" : "")}";
        }
        string decide = s.Ring.Holding && !confirm ? $"{k.LabelOf(s.Ring.Button)} を離す" : k.LabelOf(SeatAction.Ok);
        ShowStatus($"{head}\n{k.RingPickLabel}：選ぶ ／ {decide}：決定 ／ {k.LabelOf(SeatAction.Cancel)}：閉じる");
    }
}

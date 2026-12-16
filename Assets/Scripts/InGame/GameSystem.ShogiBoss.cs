using System.Collections.Generic;
using UnityEngine;

// 討伐任務の棋士戦（本将棋型のボス。GameModes.ShogiRaid・BossDef.IsShogiBoss）。GameSystem の続き（partial）。
//
//  ・戦闘型は本将棋型（手番制）。ルールはふつうの将棋（本将棋型）と同じで、勝ち負けも詰み・王将を取る・千日手
//  ・後手の席は盤上の 3×3 のボスではなく、ふつうの将棋の席。棋士の CPU（CpuPlayer ＋ Cpu/KishiSearch.cs）が本将棋の初期配置の駒で、
//    移動と打つだけ（魔法・錬成・必殺技・狙撃は使わない）のふつうの将棋を指す
//  ・先手（プレイヤー）は王将 1 枚だけ（5九）。錬成できず（レシピがない・ForgeBlockReason）、取った駒は持ち駒にならない（AddPieceToHand）。
//    魔法スキルは討伐任務で使えるものを編成して使える（超常魔法は最初から解放済み）。手番の始めのエナジーは多め（GameModeDef.PlayerTurnEnergy）
//  ・魔法スキルのチュートリアルを兼ねる：対局の始めに説明を出し、対局中も場面に合わせて短い助言を出す（KishiTutorialView）
//  ・結果は討伐任務の結果（GameResult.Raid）として結果画面へ渡す（勝てば討伐成功・負け／引き分けは討伐失敗）
public partial class GameSystem
{
    private BossDef shogiBoss;   // 棋士戦のボス（棋士戦でなければ null）

    // 棋士戦の対局か
    public bool IsShogiBoss => shogiBoss != null && match != null && match.Policy.IsShogiBoss;
    // 棋士戦のボスの定義（棋士戦でなければ null）
    public BossDef ShogiBossDefinition => IsShogiBoss ? shogiBoss : null;

    // 棋士戦の準備：本将棋の初期配置から、先手は王将だけを残して並べる。錬成はなく、後手（棋士）は魔法を持たない
    void SetupShogiBoss(BossDef def)
    {
        shogiBoss = def;
        List<PieceSpawnData> layout = gameBoard.CreateLayout().FindAll(p => p.player == PlayerType.Player2 || p.type == PieceType.King);
        gameBoard.UseLayout(layout);
        raidRecipes = new List<ForgeRecipe>(); // 錬成できる駒はない（錬成の一覧も空になる）
        if (player2 != null) player2.SetSkillDeck(EmptyDeck("Kishi Seat Deck"));
        match.UnlockTranscendentFromStart(PlayerType.Player1);

        if (!IsReplaying && FindAnyObjectByType<KishiTutorialView>() == null) gameObject.AddComponent<KishiTutorialView>().Bind(this, def);
        Debug.Log($"討伐任務（棋士戦）：{def.Name}。プレイヤーは王将 1 枚と魔法だけ（錬成なし・取った駒は持ち駒にならない）。" +
                  $"手番の始めのエナジー +{Policy.TurnEnergy(PlayerType.Player1)}");
    }

    // 棋士の CPU を後手の席に付ける（対局の始め。棋譜の再生中は CanCpuAct が止める）
    void SetupShogiBossCpu()
    {
        if (IsOnlineMatch) return;
        cpuSide = PlayerType.Player2;
        Cpu = gameObject.AddComponent<CpuPlayer>();
        Cpu.Init(this, PlayerType.Player2, CpuLevels.Max);
        Cpu.UseKishiEngine(shogiBoss);
        Debug.Log($"[CPU] {shogiBoss.Name}：ふつうの将棋だけを指す（1 手 {shogiBoss.ThinkMs / 1000.0:0.0} 秒まで考える）");
    }

    // 結果画面へ渡す棋士戦の結果（勝てば討伐成功。負け・引き分けは討伐失敗）
    RaidResultInfo ShogiBossResult()
    {
        bool cleared = !isDraw && winner == PlayerType.Player1;
        string reason;
        if (cleared) reason = $"{shogiBoss.Name}の王将を討ち取った";
        else if (isDraw) reason = "千日手で引き分け";
        else reason = IsKingAlive(PlayerType.Player1) ? "詰まされた" : "王将を取られた";
        return new RaidResultInfo
        {
            BossId = shogiBoss.Id,
            BossName = shogiBoss.Name,
            Outcome = cleared ? RaidOutcome.Cleared : RaidOutcome.KingLost,
            Shogi = true,
            Turns = match != null ? match.Turn.TurnNumber : 0,
            Reason = reason,
        };
    }
}

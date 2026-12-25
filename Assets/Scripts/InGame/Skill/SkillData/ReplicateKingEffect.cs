using UnityEngine;

[CreateAssetMenu(menuName = "UltimateShogi/Skill Effect/Replicate King")]
public class ReplicateKingEffect : SkillEffect
{
    public override void Execute(SkillContext context)
    {
        GameBoard board = context.GameBoard;
        PlayerType self = context.Player;

        // 例：自陣の特定の空いているマス（例: x=0, y=4 など）に2枚目の王将をスポーンさせる
        // (本来は空いているマスを検索して配置するロジックにするのが安全です)
        int targetX = (self == PlayerType.Player1) ? 0 : 8;
        int targetY = 4;

        // 空いていて、破壊・壁・炎上・落とし穴でないマスにだけ出す（入れないマス・入ると消失するマスには出さない）
        BoardCell cell = board.Cells.At(targetX, targetY);
        if (board.GetPieceAt(targetX, targetY) == null && cell != null && !cell.IsBlocked && !cell.IsHazard && !board.Cells.IsIced(targetX, targetY) && !board.Cells.IsSky(targetX, targetY))
        {
            board.SpawnPiece(PieceType.King, self, targetX, targetY);
            Debug.Log($"{self} はスキルによって2枚目の王将を召喚した！");
        }
    }
}

namespace Tetris.Core;

// 仅保存棋盘数据，不依赖传输协议。
public sealed record BoardFrame(byte[] Cells, Piece Active, Shape Next, int Lines, int Locked,
    int Sent, bool Over, bool Paused)
{
    // 按行展开格子，0 表示空格，形状编号加 1 后存储，减少消息结构的复杂度。
    public static BoardFrame Capture(Match match, int side)
    {
        var game = match[side];
        var cells = new byte[Board.Width * Board.Height];
        for (int i = 0; i < cells.Length; i++)
            if (game.Board[i % Board.Width, i / Board.Width] is { } shape)
                cells[i] = (byte)(1 + (int)shape);
        return new(cells, game.Active, game.Next, game.Lines, game.PiecesLocked,
            match.Sent(side), game.IsOver, game.IsPaused);
    }

    // 验证快照再重建显示状态，避免非法形状和坐标触发绘制异常。
    public GameState Restore()
    {
        // 先检查网络数据，再用形状编号查表、计算投影，防止非法坐标进入绘制循环。
        if (Cells is null || Cells.Length != Board.Width * Board.Height ||
            Cells.Any(c => c > 8) || (uint)Active.Shape >= 7 || (uint)Next >= 7 ||
            (uint)Active.Rotation > 3 || Active.X is < -4 or > 12 || Active.Y is < -4 or > 16 ||
            Locked < 0 || Sent < 0 || Lines < Sent || Lines > 4L * Locked)
            throw new InvalidDataException();
        var board = Board.FromCells(Enumerable.Range(0, Cells.Length).Where(i => Cells[i] != 0)
            .Select(i => (new Cell(i % Board.Width, i / Board.Width), (Shape)(Cells[i] - 1))));
        if (!Over && !board.CanPlace(Active)) throw new InvalidDataException();
        return GameState.FromFrame(board, this);
    }
}

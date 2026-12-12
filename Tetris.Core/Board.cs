namespace Tetris.Core;

// 保存固定格子的棋盘。活动方块由 GameState 单独管理，避免移动时反复擦写数组。

public sealed class Board
{
    public const int Width = 12;
    public const int Height = 16;
    private readonly Shape?[,] cells;

    public Board() : this(new Shape?[Height, Width]) { }
    private Board(Shape?[,] cells) => this.cells = cells;

    public Shape? this[int x, int y] => cells[y, x];

    // 指定预置格子可复现测试场景，外部数组不会和棋盘共享。
    public static Board FromCells(IEnumerable<(Cell Position, Shape Shape)> occupied)
    {
        var board = new Board();
        foreach (var (position, shape) in occupied)
            board.cells[position.Y, position.X] = shape;
        return board;
    }

    // 克隆格子数组，使模拟棋盘的修改不会传回原棋盘。
    public Board Copy() => new((Shape?[,])cells.Clone());

    // 顶部有固定格时判定顶出，否则上移一行并在底部留下指定列的缺口。
    internal bool RaiseGarbage(int gap)
    {
        // 先检查会被挤出棋盘的格子，再从上往下搬行，避免覆盖尚未读取的内容。
        for (int x = 0; x < Width; x++)
            if (cells[0, x].HasValue)
                return false;

        for (int y = 0; y < Height - 1; y++)
            for (int x = 0; x < Width; x++)
                cells[y, x] = cells[y + 1, x];
        for (int x = 0; x < Width; x++)
            cells[Height - 1, x] = x == gap ? null : Shape.Garbage;
        return true;
    }

    // 同时检查四个格子的边界与占用情况，是移动、旋转和出生判定的共同入口。
    public bool CanPlace(Piece piece)
    {
        for (int i = 0; i < 4; i++)
        {
            var (x, y) = piece.GetCell(i);
            if (x < 0 || x >= Width || y < 0 || y >= Height || cells[y, x].HasValue)
                return false;
        }
        return true;
    }

    // 固定方块后压缩非满行，返回本次消行数，供计分和攻击逻辑使用。
    internal int PlaceAndClear(Piece piece)
    {
        for (int i = 0; i < 4; i++)
        {
            var (x, y) = piece.GetCell(i);
            cells[y, x] = piece.Shape;
        }

        // 从底向上，把每个非满行搬到当前可写位置。连续满行也只需扫描一次。
        int write = Height - 1;
        for (int read = Height - 1; read >= 0; read--)
        {
            bool full = true;
            for (int x = 0; x < Width && full; x++)
                full = cells[read, x].HasValue;
            if (full)
                continue;

            if (write != read)
                for (int x = 0; x < Width; x++)
                    cells[write, x] = cells[read, x];
            write--;
        }

        int cleared = write + 1;
        for (int y = write; y >= 0; y--)
            for (int x = 0; x < Width; x++)
                cells[y, x] = null;

        return cleared;
    }
}

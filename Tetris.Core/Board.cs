namespace Tetris.Core;

/// <summary>保存已固定的格子。活动块由 <see cref="GameState.Active"/> 单独持有，避免碰撞检测命中自身。</summary>
public sealed class Board
{
    /// <summary>每行格数。有效横坐标从零到宽度减一。</summary>
    public const int Width = 12;
    /// <summary>棋盘行数。纵坐标由上向下递增。</summary>
    public const int Height = 16;
    private readonly Shape?[,] cells;

    /// <summary>创建所有格子均为空的棋盘。</summary>
    public Board() : this(new Shape?[Height, Width]) { }
    private Board(Shape?[,] cells) => this.cells = cells;

    /// <summary>按列、行读取固定格，空格返回 <c>null</c>。</summary>
    /// <exception cref="IndexOutOfRangeException">坐标超出棋盘范围。</exception>
    public Shape? this[int x, int y] => cells[y, x];

    /// <summary>按给定坐标构建独立棋盘，重复坐标以最后写入的形状为准。</summary>
    /// <param name="occupied">仅包含固定格，坐标原点位于左上角。</param>
    /// <exception cref="IndexOutOfRangeException">任一坐标超出棋盘范围。</exception>
    public static Board FromCells(IEnumerable<(Cell Position, Shape Shape)> occupied)
    {
        var board = new Board();
        foreach (var (position, shape) in occupied)
            board.cells[position.Y, position.X] = shape;
        return board;
    }

    /// <summary>复制格子数组。元素是可空枚举，复制后两张棋盘可独立写入。</summary>
    public Board Copy() => new((Shape?[,])cells.Clone());

    /// <summary>将固定格整体上移，在底行指定列留空。</summary>
    /// <param name="gap">缺口列，由对局层保证在棋盘内。</param>
    /// <returns>顶行已有固定格时返回 false，棋盘保持原样。</returns>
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

    /// <summary>只检查占用和边界，不写入棋盘。</summary>
    /// <param name="piece">由可下落形状构成的候选姿态。</param>
    /// <returns>四个格子都在界内且为空时返回 true。</returns>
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

    /// <summary>写入已通过碰撞检测的方块，并由底向上压缩非满行。</summary>
    /// <returns>本次消除的行数，供计分和攻击结算共用。</returns>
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

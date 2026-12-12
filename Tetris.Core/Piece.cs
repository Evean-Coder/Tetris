namespace Tetris.Core;

// 方块形状与坐标定义。棋盘坐标以左上角为原点，向右和向下递增。

public enum Shape { I, O, T, S, Z, J, L, Garbage }

public readonly record struct Cell(int X, int Y);

public readonly record struct Piece(Shape Shape, int X, int Y, int Rotation = 0)
{
    // 每行是方块在局部坐标里的四个格子，左上角为原点。
    private static readonly Cell[][] Shapes =
    [
        [new(0, 1), new(1, 1), new(2, 1), new(3, 1)],
        [new(0, 0), new(1, 0), new(0, 1), new(1, 1)],
        [new(1, 0), new(0, 1), new(1, 1), new(2, 1)],
        [new(1, 0), new(2, 0), new(0, 1), new(1, 1)],
        [new(0, 0), new(1, 0), new(1, 1), new(2, 1)],
        [new(0, 0), new(0, 1), new(1, 1), new(2, 1)],
        [new(2, 0), new(0, 1), new(1, 1), new(2, 1)]
    ];

    // 将可下落形状放到出生区，垃圾格不允许作为活动方块生成。
    public static Piece Spawn(Shape shape)
    {
        if ((uint)shape >= Shapes.Length)
            throw new ArgumentOutOfRangeException(nameof(shape));
        return new(shape, Board.Width / 2 - 2, 0);
    }

    // 把形状局部坐标旋转后平移到棋盘；I 使用四格边长，其余用三格，O 不旋转。
    public Cell GetCell(int index)
    {
        var (x, y) = Shapes[(int)Shape][index];
        int edge = Shape == Shape.I ? 3 : 2;
        if (Shape != Shape.O)
        {
            for (int turn = 0; turn < Rotation; turn++)
                (x, y) = (edge - y, x);
        }

        return new Cell(X + x, Y + y);
    }
}

namespace Tetris.Core;

/// <summary>格子的形状标识。Garbage 只用于固定格，不能作为活动块生成。</summary>
public enum Shape
{
    /// <summary>直线形，使用四格旋转框。</summary>
    I,
    /// <summary>正方形，旋转不改变占用格。</summary>
    O,
    /// <summary>T形，初始凸起朝上。</summary>
    T,
    /// <summary>上排向右错开的折形。</summary>
    S,
    /// <summary>上排向左错开的折形。</summary>
    Z,
    /// <summary>左上角凸起的折角形。</summary>
    J,
    /// <summary>右上角凸起的折角形。</summary>
    L,
    /// <summary>垃圾行的固定格，不参与出块。</summary>
    Garbage
}

/// <summary>以格为单位的坐标值。X 向右递增，Y 向下递增。</summary>
public readonly record struct Cell(int X, int Y);

/// <summary>不可变方块姿态。X、Y 表示旋转框原点，合法性由四个实际格子决定。</summary>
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

    /// <summary>按默认方向创建出生姿态，调用方仍需检查棋盘占用。</summary>
    /// <param name="shape">七种可下落形状之一。</param>
    /// <exception cref="ArgumentOutOfRangeException">输入为垃圾格或未定义的形状。</exception>
    public static Piece Spawn(Shape shape)
    {
        if ((uint)shape >= Shapes.Length)
            throw new ArgumentOutOfRangeException(nameof(shape));
        return new(shape, Board.Width / 2 - 2, 0);
    }

    /// <summary>先在局部旋转框内顺时针旋转，再平移至棋盘坐标。O 型保持原状。</summary>
    /// <param name="index">形状内格子的编号，范围为 0 到 3。</param>
    /// <returns>未经边界裁剪的格子坐标。</returns>
    /// <exception cref="IndexOutOfRangeException">格子编号或形状索引无效。</exception>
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

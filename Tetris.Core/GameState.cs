namespace Tetris.Core;

/// <summary>单步操作。Down 尝试下降一格，Drop 直接落到最低合法位置并固定。</summary>
public enum Move
{
    /// <summary>左移一格。</summary>
    Left,
    /// <summary>右移一格。</summary>
    Right,
    /// <summary>顺时针旋转并尝试水平补偿。</summary>
    Rotate,
    /// <summary>下降一格，受阻时固定。</summary>
    Down,
    /// <summary>直接落至最低可达位置并固定。</summary>
    Drop
}

/// <summary>管理一个席位的可变规则状态。跨线程规划前应在游戏线程调用 <see cref="Copy"/>。</summary>
public sealed class GameState
{
    private static readonly int[] RotationOffsets = [0, -1, 1, -2, 2];
    private readonly PieceBag bag;

    /// <summary>当前固定格，不含活动块或落点投影。</summary>
    public Board Board { get; }
    /// <summary>当前方块姿态。结束时出生位置可能已被占用。</summary>
    public Piece Active { get; private set; }
    /// <summary>下次固定后将在出生区生成的形状。</summary>
    public Shape Next { get; private set; }
    /// <summary>本局累计分值，十六进制格式由显示层处理。</summary>
    public long Score { get; private set; }
    /// <summary>本局累计消行数，攻击结算使用单次操作前后的差值。</summary>
    public int Lines { get; private set; }
    /// <summary>从一级开始，每累计消除十行提升一级。</summary>
    public int Level => 1 + Lines / 10;
    /// <summary>真人席位自动下降一格的间隔，单位为毫秒。</summary>
    public int FallMilliseconds => Math.Max(90, 760 - (Level - 1) * 65);
    /// <summary>已固定的方块数，可用于识别没有消行的落地事件。</summary>
    public int PiecesLocked { get; private set; }
    /// <summary>暂停期间拒绝移动和自动下落。</summary>
    public bool IsPaused { get; private set; }
    /// <summary>出生受阻或垃圾行导致顶出后结束，后续操作无效。</summary>
    public bool IsOver { get; private set; }

    private GameState(Board board, PieceBag bag)
    {
        Board = board;
        this.bag = bag;
    }

    /// <summary>创建独立对局状态并立即检查出生位置。</summary>
    /// <param name="seed">控制后续出块顺序的随机种子。</param>
    /// <param name="initialBoard">可选的固定格布局，初始化时复制。</param>
    /// <param name="first">指定首块时不消耗随机袋。</param>
    /// <param name="next">指定预览块时不消耗随机袋。</param>
    /// <returns>即使出生受阻也返回实例，此时 IsOver 为 true。</returns>
    public static GameState New(int seed, Board? initialBoard = null, Shape? first = null, Shape? next = null)
    {
        var state = new GameState(initialBoard?.Copy() ?? new Board(), new PieceBag(seed));
        state.Active = Piece.Spawn(first ?? state.bag.Take());
        state.Next = next ?? state.bag.Take();
        state.IsOver = !state.Board.CanPlace(state.Active);
        return state;
    }

    /// <summary>复制棋盘、出块序列和统计值。副本上的操作不会消耗原局的随机数。</summary>
    public GameState Copy()
    {
        // 连随机袋的位置和随机数状态一起复制，AI 模拟不会改变真实出块顺序。
        return new GameState(Board.Copy(), bag.Copy())
        {
            Active = Active, Next = Next, Score = Score, Lines = Lines,
            PiecesLocked = PiecesLocked, IsPaused = IsPaused, IsOver = IsOver
        };
    }

    /// <summary>切换暂停状态，已结束的棋盘保持不变。</summary>
    public void TogglePause()
    {
        if (!IsOver)
            IsPaused = !IsPaused;
    }

    // 接收一行攻击，必要时抬高活动块，无法安放时结束本方游戏。
    internal void ReceiveGarbage(int gap)
    {
        if (!Board.RaiseGarbage(gap))
        {
            IsOver = true;
            return;
        }
        // 空中方块保留高度。若堆叠已经碰到它，则一起上推一格。
        if (!Board.CanPlace(Active))
        {
            var lifted = Active with { Y = Active.Y - 1 };
            if (Board.CanPlace(lifted))
                Active = lifted;
            else
                IsOver = true;
        }
    }

    // 只计算并验证候选位置，不修改棋盘；返回 null 表示动作被阻挡。
    internal static Piece? TryStep(Board board, Piece piece, Move move)
    {
        if (move == Move.Rotate)
        {
            // 贴边旋转时先试原地，再尝试有限横移。全部受阻就拒绝动作。
            foreach (int offset in RotationOffsets)
            {
                var rotated = piece with { Rotation = (piece.Rotation + 1) % 4, X = piece.X + offset };
                if (board.CanPlace(rotated))
                    return rotated;
            }
            return null;
        }

        var target = move switch
        {
            Move.Left => piece with { X = piece.X - 1 },
            Move.Right => piece with { X = piece.X + 1 },
            Move.Down => piece with { Y = piece.Y + 1 },
            _ => piece
        };
        return board.CanPlace(target) ? target : null;
    }

    /// <summary>从合法起点向下试探，仅计算最终姿态，不固定方块。</summary>
    /// <param name="board">提供固定格的棋盘。</param>
    /// <param name="piece">已经能放置的起始姿态。</param>
    /// <returns>与起点同列、同方向的最低连续可达位置。</returns>
    public static Piece Landing(Board board, Piece piece)
    {
        while (TryStep(board, piece, Move.Down) is { } next)
            piece = next;
        return piece;
    }

    /// <summary>执行一次动作。下降受阻时固定，横移或旋转受阻时保持原状。</summary>
    /// <param name="move">玩家、重力或 AI 提交的操作。</param>
    /// <returns>状态推进时返回 true，包括方块固定后触发结束的情况。</returns>
    public bool Apply(Move move)
    {
        if (IsOver || IsPaused || !Enum.IsDefined(move))
            return false;

        if (move == Move.Drop)
        {
            Active = Landing(Board, Active);
            Lock();
        }
        else if (TryStep(Board, Active, move) is { } next)
        {
            Active = next;
        }
        else if (move == Move.Down)
        {
            Lock();
        }
        else
        {
            return false;
        }

        return true;
    }

    // 按固定、消行、计分、生成下一块的顺序结算，最后检测出生冲突。
    private void Lock()
    {
        int cleared = Board.PlaceAndClear(Active);
        Lines += cleared;
        Score += 100L * cleared;
        PiecesLocked++;
        Active = Piece.Spawn(Next);
        Next = bag.Take();
        IsOver = !Board.CanPlace(Active);
    }
}

namespace Tetris.Core;

// 单个玩家的完整规则状态，不引用窗口，可独立创建、复制和测试。

public enum Move { Left, Right, Rotate, Down, Drop }

public sealed class GameState
{
    private static readonly int[] RotationOffsets = [0, -1, 1, -2, 2];
    private readonly PieceBag bag;

    public Board Board { get; }
    public Piece Active { get; private set; }
    public Shape Next { get; private set; }
    public long Score { get; private set; }
    public int Lines { get; private set; }
    public int Level => 1 + Lines / 10;
    public int FallMilliseconds => Math.Max(90, 760 - (Level - 1) * 65);
    public int PiecesLocked { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsOver { get; private set; }

    private GameState(Board board, PieceBag bag)
    {
        Board = board;
        this.bag = bag;
    }

    // 创建独立游戏，可传入棋盘及前两块，便于精确复现测试场景。
    public static GameState New(int seed, Board? initialBoard = null, Shape? first = null, Shape? next = null)
    {
        var state = new GameState(initialBoard?.Copy() ?? new Board(), new PieceBag(seed));
        state.Active = Piece.Spawn(first ?? state.bag.Take());
        state.Next = next ?? state.bag.Take();
        state.IsOver = !state.Board.CanPlace(state.Active);
        return state;
    }

    // 网络快照只供绘制，下一块之后的随机袋仍保留在房主进程。
    internal static GameState FromFrame(Board board, BoardFrame frame) => new(board, new PieceBag(1))
    {
        Active = frame.Active, Next = frame.Next, Score = 100L * frame.Lines,
        Lines = frame.Lines, PiecesLocked = frame.Locked, IsOver = frame.Over, IsPaused = frame.Paused
    };

    // 复制棋盘、活动块、成绩和随机袋，使搜索副本与真实游戏独立。
    public GameState Copy()
    {
        // 连随机袋的位置和随机数状态一起复制，AI 模拟不会改变真实出块顺序。
        return new GameState(Board.Copy(), bag.Copy())
        {
            Active = Active, Next = Next, Score = Score, Lines = Lines,
            PiecesLocked = PiecesLocked, IsPaused = IsPaused, IsOver = IsOver
        };
    }

    // 已结束的游戏保持原状态，暂停只影响仍在进行的游戏。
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

    // 沿当前列向下试探最低合法位置，供硬降、投影及 AI 共用。
    public static Piece Landing(Board board, Piece piece)
    {
        while (TryStep(board, piece, Move.Down) is { } next)
            piece = next;
        return piece;
    }

    // 统一处理玩家动作，暂停、结束或非法枚举值都不会推进游戏。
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

namespace Tetris.Core;

/// <summary>规定棋盘数量与控制权。观战模式的两个席位均由电脑操作。</summary>
public enum GameMode
{
    /// <summary>单人挑战。</summary>
    Solo,
    /// <summary>同屏双人对战。</summary>
    Local,
    /// <summary>左侧真人对战右侧电脑。</summary>
    VersusAI,
    /// <summary>由两名电脑玩家对战。</summary>
    Spectate
}

/// <summary>协调各席位的状态、攻击和胜负。席位 0 对应左侧或单人，1 对应右侧。</summary>
public sealed class Match
{
    private readonly Random gaps;
    private readonly GameState[] boards;
    private readonly int[] sent = new int[2];

    /// <summary>本局选定的控制模式。</summary>
    public GameMode Mode { get; }
    /// <summary>参与本局的棋盘数量，包含电脑席位。</summary>
    public int Count => boards.Length;
    /// <summary>读取席位的实时状态。实际操作应通过 Match.Apply 提交，以便结算攻击。</summary>
    public GameState this[int side] => boards[side];
    /// <summary>返回本局该席位累计发出的垃圾行数。</summary>
    public int Sent(int side) => sent[side];
    /// <summary>以首个棋盘为准读取整局暂停状态。</summary>
    public bool IsPaused => boards[0].IsPaused;
    /// <summary>任意参与者结束时，整局停止接受操作。</summary>
    public bool IsOver => boards[0].IsOver || (Count == 2 && boards[1].IsOver);
    /// <summary>对战结束后返回获胜席位，单人或未结束时返回 null。</summary>
    public int? Winner => Count == 2 && IsOver ? (boards[0].IsOver ? 1 : 0) : null;
    /// <summary>判断控制权，越界席位返回 false。</summary>
    public bool IsCpu(int side) => (uint)side < Count &&
        (Mode == GameMode.Spectate || (Mode == GameMode.VersusAI && side == 1));

    /// <summary>创建一局比赛。默认双方使用同种子、独立推进的随机袋。</summary>
    /// <param name="mode">决定席位数和操作来源。</param>
    /// <param name="seed">初始化出块和垃圾行缺口序列。</param>
    /// <param name="left">可选的首席状态，传入后复制。</param>
    /// <param name="right">可选的第二席状态，单人模式忽略。</param>
    public Match(GameMode mode, int seed, GameState? left = null, GameState? right = null)
    {
        Mode = mode;
        gaps = new Random(seed);
        // 每人一份独立随机袋。相同种子保证双方拿到相同顺序，快慢互不影响。
        var first = left?.Copy() ?? GameState.New(seed);
        boards = mode != GameMode.Solo
            ? [first, right?.Copy() ?? GameState.New(seed)] : [first];
    }

    /// <summary>同步切换所有参与棋盘的暂停状态。</summary>
    public void TogglePause()
    {
        if (IsOver) return;
        foreach (var board in boards)
            board.TogglePause();
    }

    /// <summary>执行动作并按本次消行增量结算攻击。</summary>
    /// <param name="side">从零开始的操作席位。</param>
    /// <param name="move">已由调度层确认控制权的动作。</param>
    /// <returns>动作被接受时返回 true，与是否发出攻击无关。</returns>
    public bool Apply(int side, Move move)
    {
        if ((uint)side >= Count || IsPaused || IsOver)
            return false;
        var player = boards[side];
        int before = player.Lines;
        if (!player.Apply(move))
            return false;

        // 一次消 k 行，发出 k−1 行。只看本次增量，防止下一个按键重复发出攻击。
        int attack = player.Lines - before - 1;
        if (Count == 2 && attack > 0 && !player.IsOver)
        {
            var rival = boards[1 - side];
            int gap = gaps.Next(Board.Width);
            for (int i = 0; i < attack && !rival.IsOver; i++)
            {
                rival.ReceiveGarbage(gap);
                sent[side]++;
            }
        }
        return true;
    }
}

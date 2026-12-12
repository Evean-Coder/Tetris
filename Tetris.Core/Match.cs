namespace Tetris.Core;

// 管理一局比赛中的玩家、暂停、攻击和胜负，所有模式复用同一套规则。

public enum GameMode { Solo, Local, VersusAI, Spectate, Lan }

public sealed class Match
{
    private readonly Random gaps;
    private readonly GameState[] boards;
    private readonly int[] sent = new int[2];

    public GameMode Mode { get; }
    public int Count => boards.Length;
    public GameState this[int side] => boards[side];
    public int Sent(int side) => sent[side];
    public bool IsPaused => boards[0].IsPaused;
    public bool IsOver => boards[0].IsOver || (Count == 2 && boards[1].IsOver);
    public int? Winner => Count == 2 && IsOver ? (boards[0].IsOver ? 1 : 0) : null;
    // 观战双方均由电脑控制，人机模式仅第二方由电脑控制。
    public bool IsCpu(int side) => (uint)side < Count &&
        (Mode == GameMode.Spectate || (Mode == GameMode.VersusAI && side == 1));

    public Match(GameMode mode, int seed, GameState? left = null, GameState? right = null)
    {
        Mode = mode;
        gaps = new Random(seed);
        // 每人一份独立随机袋。相同种子保证双方拿到相同顺序，快慢互不影响。
        var first = left?.Copy() ?? GameState.New(seed);
        boards = mode != GameMode.Solo
            ? [first, right?.Copy() ?? GameState.New(seed)] : [first];
    }

    // 加入方总在左边看自己的棋盘。只有房主可以推进这局游戏。
    internal static Match Mirror(BoardFrame host, BoardFrame guest)
    {
        var view = new Match(GameMode.Lan, 1, guest.Restore(), host.Restore());
        view.sent[0] = guest.Sent;
        view.sent[1] = host.Sent;
        return view;
    }

    // 同步切换所有棋盘，避免同屏比赛中只有一方暂停。
    public void TogglePause()
    {
        if (IsOver) return;
        foreach (var board in boards)
            board.TogglePause();
    }

    // 先执行一方动作，再按本次消行增量向另一方发送垃圾行。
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

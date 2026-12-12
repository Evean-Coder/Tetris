namespace Tetris.Core;

// 每种对战模式各有一对不可变记录，保存快照时不会与当前游戏共享可变数组。
public readonly record struct ScorePair(long Left, long Right)
{
    public ScorePair Merge(ScorePair other) => new(Math.Max(Left, other.Left), Math.Max(Right, other.Right));
}

public readonly record struct HighScores(long Manual, long Auto, long Solo = 0, long Lan = 0,
    ScorePair Local = default, ScorePair VersusAI = default, ScorePair Spectate = default)
{
    // Manual 和 Auto 仅用于保留旧版汇总，棋盘只读取对应模式和席位。
    public long Best(GameMode mode, int side) => (mode, side) switch
    {
        (GameMode.Solo, 0) => Solo,
        (GameMode.Lan, 0) => Lan,
        (GameMode.Local, 0) => Local.Left,
        (GameMode.Local, 1) => Local.Right,
        (GameMode.VersusAI, 0) => VersusAI.Left,
        (GameMode.VersusAI, 1) => VersusAI.Right,
        (GameMode.Spectate, 0) => Spectate.Left,
        (GameMode.Spectate, 1) => Spectate.Right,
        _ => 0
    };

    // 联机时只记录本机。双人按左右席位区分，交换座位不会交换历史记录。
    public HighScores Record(GameMode mode, int side, long score)
    {
        if (score <= Best(mode, side) || side is not (0 or 1)) return this;
        var pair = side == 0 ? new ScorePair(score, 0) : new ScorePair(0, score);
        var result = mode switch
        {
            GameMode.Solo when side == 0 => this with { Solo = score },
            GameMode.Lan when side == 0 => this with { Lan = score },
            GameMode.Local => this with { Local = Local.Merge(pair) },
            GameMode.VersusAI => this with { VersusAI = VersusAI.Merge(pair) },
            GameMode.Spectate => this with { Spectate = Spectate.Merge(pair) },
            _ => this
        };
        if (result == this) return this;
        return mode == GameMode.Spectate || (mode == GameMode.VersusAI && side == 1)
            ? result with { Auto = Math.Max(Auto, score) }
            : result with { Manual = Math.Max(Manual, score) };
    }

    public HighScores Merge(HighScores other) => new(Math.Max(Manual, other.Manual), Math.Max(Auto, other.Auto),
        Math.Max(Solo, other.Solo), Math.Max(Lan, other.Lan), Local.Merge(other.Local),
        VersusAI.Merge(other.VersusAI), Spectate.Merge(other.Spectate));
}

namespace Tetris.Core;

/// <summary>同一模式左右席位的最高分，随席位保存，不跟随玩家身份。</summary>
public readonly record struct ScorePair(long Left, long Right)
{
    /// <summary>分别取左右席位的较大值，避免一侧的更新覆盖另一侧。</summary>
    public ScorePair Merge(ScorePair other) => new(Math.Max(Left, other.Left), Math.Max(Right, other.Right));
}

/// <summary>不可变成绩快照。Manual 和 Auto 为汇总记录，各棋盘按模式与席位查询。</summary>
public readonly record struct HighScores(long Manual, long Auto, long Solo = 0,
    ScorePair Local = default, ScorePair VersusAI = default, ScorePair Spectate = default)
{
    /// <summary>读取指定模式和席位的纪录，未知组合返回零。</summary>
    public long Best(GameMode mode, int side) => (mode, side) switch
    {
        (GameMode.Solo, 0) => Solo,
        (GameMode.Local, 0) => Local.Left,
        (GameMode.Local, 1) => Local.Right,
        (GameMode.VersusAI, 0) => VersusAI.Left,
        (GameMode.VersusAI, 1) => VersusAI.Right,
        (GameMode.Spectate, 0) => Spectate.Left,
        (GameMode.Spectate, 1) => Spectate.Right,
        _ => 0
    };

    /// <summary>只接受刷新纪录的分数，并同步更新对应的真人或电脑汇总值。</summary>
    /// <returns>无有效更新时返回原值。</returns>
    public HighScores Record(GameMode mode, int side, long score)
    {
        if (score <= Best(mode, side) || side is not (0 or 1)) return this;
        var pair = side == 0 ? new ScorePair(score, 0) : new ScorePair(0, score);
        var result = mode switch
        {
            GameMode.Solo when side == 0 => this with { Solo = score },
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

    /// <summary>逐项取最大值，使较早完成的存档快照不会降低已有纪录。</summary>
    public HighScores Merge(HighScores other) => new(Math.Max(Manual, other.Manual), Math.Max(Auto, other.Auto),
        Math.Max(Solo, other.Solo), Local.Merge(other.Local),
        VersusAI.Merge(other.VersusAI), Spectate.Merge(other.Spectate));
}

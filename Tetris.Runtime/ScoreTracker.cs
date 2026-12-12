using Tetris.Core;

namespace Tetris.Runtime;

// 存储接口允许用内存替身验证自动保存时序，窗口不依赖 XML 实现。
public interface IScoreStore
{
    (HighScores Scores, string? Warning) Load();
    (HighScores Scores, string? Warning) Save(HighScores scores);
}

// 由游戏循环串行访问。后台任务只接收不可变快照，不修改窗口或当前成绩。
public sealed class ScoreTracker
{
    private readonly IScoreStore store;
    private Task<(HighScores Scores, string? Warning)>? pending;
    private bool dirty;
    private long due;
    public HighScores Scores { get; private set; }
    public string? Warning { get; private set; }

    public ScoreTracker(IScoreStore store)
    {
        this.store = store;
        (Scores, Warning) = store.Load();
    }

    public void Record(GameMode mode, int side, long score, long now)
    {
        var updated = Scores.Record(mode, side, score);
        if (Scores == updated) return;
        Scores = updated;
        if (!dirty || due == long.MaxValue) due = now + 750;
        dirty = true;
    }

    public void Tick(long now)
    {
        if (pending is { IsCompleted: true }) Complete(pending.Result);
        if (pending == null && dirty && now >= due) BeginSave();
    }

    private void BeginSave()
    {
        dirty = false;
        var snapshot = Scores;
        pending = Task.Run(() => store.Save(snapshot));
    }

    private void Complete((HighScores Scores, string? Warning) result)
    {
        pending = null;
        Scores = Scores.Merge(result.Scores);
        Warning = result.Warning;
        // 保存失败后避免逐帧重试；若期间已出现新成绩，仍按它的截止时间保存。
        if (Warning != null && !dirty)
        {
            dirty = true;
            due = long.MaxValue;
        }
    }

    // 停止游戏循环后调用。先等当前写入完成，再补写期间产生的成绩。
    public async Task FlushAsync()
    {
        if (pending != null) Complete(await pending);
        if (!dirty) return;
        BeginSave();
        Complete(await pending!);
    }
}

using Tetris.Core;

namespace Tetris.Runtime;

/// <summary>定义同步存储边界。实现应将可恢复的文件错误转换成警告，让调用方继续使用内存成绩。</summary>
public interface IScoreStore
{
    /// <summary>返回初始纪录及可选提示。首次运行没有存档属于正常情况。</summary>
    (HighScores Scores, string? Warning) Load();
    /// <summary>保存快照并返回可合并的成绩。调用可能发生在后台线程，不应访问窗口控件。</summary>
    (HighScores Scores, string? Warning) Save(HighScores scores);
}

/// <summary>由游戏线程串行维护成绩与保存期限。允许至多一个写任务在途，后台任务只接收不可变快照。</summary>
public sealed class ScoreTracker
{
    private readonly IScoreStore store;
    private Task<(HighScores Scores, string? Warning)>? pending;
    private bool dirty;
    private long due;
    /// <summary>当前内存纪录，可能包含尚未落盘的更新。</summary>
    public HighScores Scores { get; private set; }
    /// <summary>最近完成的读写操作产生的提示，成功时为空。</summary>
    public string? Warning { get; private set; }

    /// <summary>同步读取一次历史纪录，以便首页首次绘制时显示。</summary>
    public ScoreTracker(IScoreStore store)
    {
        this.store = store;
        (Scores, Warning) = store.Load();
    }

    /// <summary>首次刷新纪录后等待 750 毫秒再保存，期间的更新合并进同一批次。</summary>
    /// <param name="mode">当前比赛模式。</param>
    /// <param name="side">对应棋盘的席位编号。</param>
    /// <param name="score">当前累计分数。</param>
    /// <param name="now">与 Tick 共用的毫秒时间戳。</param>
    public void Record(GameMode mode, int side, long score, long now)
    {
        var updated = Scores.Record(mode, side, score);
        if (Scores == updated) return;
        Scores = updated;
        if (!dirty || due == long.MaxValue) due = now + 750;
        dirty = true;
    }

    /// <summary>先合并已完成的写入结果，再检查下一批是否到期，不等待未完成任务。</summary>
    public void Tick(long now)
    {
        if (pending is { IsCompleted: true }) Complete(pending.Result);
        if (pending == null && dirty && now >= due) BeginSave();
    }

    /// <summary>提交快照前清除待写标记，使写入期间的新纪录能独立安排下一批保存。</summary>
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

    /// <summary>停止调度后等待在途写入，必要时补写最新快照。调用方应等待返回的任务并检查 Warning。</summary>
    public async Task FlushAsync()
    {
        if (pending != null) Complete(await pending);
        if (!dirty) return;
        BeginSave();
        Complete(await pending!);
    }
}

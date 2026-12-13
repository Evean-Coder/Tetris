using Tetris.Core;

namespace Tetris.Runtime;

/// <summary>维护单个电脑席位的搜索任务与动作队列。只有快照交给工作线程，队列由游戏线程消费。</summary>
internal sealed class AiTurn
{
    private readonly Queue<Move> moves = new();
    private Task<Move[]>? search;
    private CancellationTokenSource? cancellation;
    /// <summary>下一次允许取动作的毫秒时间戳，与对局调度器共用时钟。</summary>
    public long Due { get; set; }

    /// <summary>优先消费已规划动作，否则启动或检查后台搜索。</summary>
    /// <param name="state">当前席位状态，启动搜索时复制。</param>
    /// <param name="aggressive">是否采用进攻策略。</param>
    /// <returns>暂无可执行动作时返回 null，调用方应在后续更新中重试。</returns>
    public Move? Next(GameState state, bool aggressive)
    {
        if (moves.TryDequeue(out var next)) return next;
        if (search == null)
        {
            var snapshot = state.Copy();
            cancellation = new CancellationTokenSource();
            var token = cancellation.Token;
            search = Task.Run(() => AutoPlayer.Plan(snapshot, token, aggressive), token);
        }
        else if (search.IsCompleted)
        {
            if (search.IsCompletedSuccessfully)
                foreach (var move in search.Result) moves.Enqueue(move);
            else
            {
                _ = search.Exception;
                moves.Enqueue(Move.Drop);
            }
            search = null;
            cancellation?.Dispose();
            cancellation = null;
        }
        return null;
    }

    /// <summary>使旧路径失效。受击后固定格可能改变，原先可达的位置必须重新验证。</summary>
    public void Reset()
    {
        cancellation?.Cancel();
        cancellation?.Dispose();
        cancellation = null;
        if (search is { } task)
            _ = task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        search = null;
        moves.Clear();
    }
}

using Tetris.Core;

namespace Tetris.Runtime;

// 一方的 AI 规划器。搜索只读取棋盘副本，计划的消费和取消均在游戏循环中完成。
internal sealed class AiTurn
{
    private readonly Queue<Move> moves = new();
    private Task<Move[]>? search;
    private CancellationTokenSource? cancellation;
    public long Due { get; set; }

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

    // 地形改变、换局或退出时，未完成的旧任务即使返回也不会被再次采用。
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

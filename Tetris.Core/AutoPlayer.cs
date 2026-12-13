namespace Tetris.Core;

/// <summary>以可达动作路径为约束，结合当前落点和下一块的局面评价规划操作。</summary>
public static class AutoPlayer
{
    private static readonly Move[] Steps = [Move.Left, Move.Right, Move.Rotate, Move.Down];
    private const int PreviewCandidates = 6;

    /// <summary>为当前活动块规划一次落地。只对首轮排名靠前的落点继续搜索下一块。</summary>
    /// <param name="state">搜索期间保持不变的状态快照。</param>
    /// <param name="cancellation">在遍历搜索节点时检查的取消令牌。</param>
    /// <param name="aggressive">是否启用进攻策略的额外奖励。</param>
    /// <returns>已结束时返回空数组，否则计划以硬降结束。</returns>
    /// <exception cref="OperationCanceledException">搜索过程中检测到取消请求。</exception>
    public static Move[] Plan(GameState state, CancellationToken cancellation = default, bool aggressive = false)
    {
        if (state.IsOver)
            return [];

        var candidates = Search(state.Board, state.Active, cancellation, aggressive);
        Candidate? best = null;
        double bestValue = double.NegativeInfinity;
        // 先按当前落点筛选，再尝试下一块。限制候选数能控制每次搜索的耗时。
        foreach (var candidate in candidates.OrderByDescending(c => c.Value).Take(PreviewCandidates))
        {
            var preview = Piece.Spawn(state.Next);
            double value = candidate.Value - 1000;
            if (candidate.Board.CanPlace(preview))
            {
                double nextValue = Search(candidate.Board, preview, cancellation, aggressive).Max(c => c.Value);
                value = candidate.Value + 0.7 * nextValue;
            }

            if (value > bestValue)
            {
                best = candidate;
                bestValue = value;
            }
        }

        if (best is null)
            return [Move.Drop];

        var path = new List<Move> { Move.Drop };
        // 搜索节点只保存前驱。选定落点后，再从终点沿前驱还原按键。
        for (Node node = best.Node; node.Parent is not null; node = node.Parent)
            path.Add(node.Move);
        path.Reverse();
        return path.ToArray();
    }

    // 用广度优先搜索枚举可达位置，同一最终落点只评估一次。
    private static List<Candidate> Search(Board board, Piece start, CancellationToken cancellation, bool aggressive)
    {
        var queue = new Queue<Node>();
        var visited = new HashSet<Piece> { start };
        var landings = new HashSet<Piece>();
        var candidates = new List<Candidate>();
        queue.Enqueue(new Node(start, null, default));

        // 广度优先遍历真正能走到的状态，避免让 AI 把方块穿过墙或已固定的格子。
        while (queue.TryDequeue(out var node))
        {
            cancellation.ThrowIfCancellationRequested();
            var landing = GameState.Landing(board, node.Piece);
            if (landings.Add(landing))
            {
                var copy = board.Copy();
                int cleared = copy.PlaceAndClear(landing);
                candidates.Add(new Candidate(copy, node, Evaluate(copy, cleared, aggressive)));
            }

            foreach (var move in Steps)
                if (GameState.TryStep(board, node.Piece, move) is { } next && visited.Add(next))
                    queue.Enqueue(new Node(next, node, move));
        }

        return candidates;
    }

    // 奖励消行，惩罚总高度、最高列、空洞和表面凹凸，分数越高越优先。
    private static double Evaluate(Board board, int cleared, bool aggressive)
    {
        int totalHeight = 0, holes = 0, roughness = 0, previousHeight = 0, maximumHeight = 0;
        for (int x = 0; x < Board.Width; x++)
        {
            int height = 0;
            for (int y = 0; y < Board.Height; y++)
            {
                if (board[x, y].HasValue)
                {
                    if (height == 0)
                        height = Board.Height - y;
                }
                else if (height > 0)
                {
                    // 上面被堵住的空格很难补上，因此单独扣分。
                    holes++;
                }
            }

            if (x > 0)
                roughness += Math.Abs(height - previousHeight);
            previousHeight = height;
            maximumHeight = Math.Max(height, maximumHeight);
            totalHeight += height;
        }

        // 进攻型愿意暂缓单消，争取一次消多行。奖励只用于选择落点，不改变实际计分。
        double bonus = aggressive ? 14 * Math.Max(0, cleared - 1) - 10 * cleared : 0;
        return bonus + 9 * cleared - 0.6 * totalHeight - 5 * holes - 0.7 * roughness - 0.4 * maximumHeight;
    }

    private sealed record Node(Piece Piece, Node? Parent, Move Move);
    private sealed record Candidate(Board Board, Node Node, double Value);
}

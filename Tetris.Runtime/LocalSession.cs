using Tetris.Core;

namespace Tetris.Runtime;

/// <summary>一次有效动作完成后的通知。LinesBefore 是动作前的累计行数，Time 为调用方时钟的毫秒值。</summary>
public readonly record struct TurnResult(int Side, Move Move, bool Gravity, bool Repeating,
    bool Locked, int LinesBefore, bool Attacked, long Time);

/// <summary>在游戏线程串行调度真人重力、电脑操作和结算通知。所有时间戳必须来自同一单调时钟。</summary>
public sealed class LocalSession : IDisposable
{
    private readonly AiTurn[] bots = [new(), new()];
    private readonly long[] fallAt = new long[2];
    /// <summary>当前对局实例。外部输入经 Input 提交，避免绕过重力重置和事件通知。</summary>
    public Match Game { get; }
    /// <summary>在状态结算后同步触发。订阅者应快速返回，避免阻塞游戏循环。</summary>
    public event Action<TurnResult>? Played;

    /// <summary>接管给定对局的调度并从当前时刻安排首次动作。</summary>
    /// <param name="game">直接使用的对局实例。</param>
    /// <param name="now">当前时钟读数，单位为毫秒。</param>
    public LocalSession(Match game, long now)
    {
        Game = game;
        ResetClock(now);
    }

    /// <summary>从当前时刻重新计算双方的下一次动作时间，避免恢复时补算暂停时长。</summary>
    public void ResetClock(long now)
    {
        for (int i = 0; i < Game.Count; i++)
        {
            fallAt[i] = now + Game[i].FallMilliseconds;
            bots[i].Due = now + 240;
        }
    }

    /// <summary>提交真人操作，越界席位和电脑席位直接拒绝。</summary>
    /// <param name="side">从零开始的席位。</param>
    /// <param name="move">已完成按键映射的动作。</param>
    /// <param name="now">当前毫秒时间戳。</param>
    /// <param name="repeating">是否由持续按住按键触发。</param>
    /// <returns>仅在规则层接受动作时返回 true。</returns>
    public bool Input(int side, Move move, long now, bool repeating = false)
    {
        if ((uint)side >= Game.Count || Game.IsCpu(side)) return false;
        return Apply(side, move, now, false, repeating);
    }

    /// <summary>按截止时间推进每个席位，每次调用每席至多执行一步，避免卡顿后连续补落。</summary>
    /// <param name="now">当前毫秒时间戳。</param>
    /// <param name="speed">仅观战模式使用，倍速限制在 1 到 4 之间。</param>
    public void Tick(long now, int speed = 1)
    {
        if (Game.IsPaused || Game.IsOver) return;
        for (int i = 0; i < Game.Count && !Game.IsOver; i++)
        {
            if (!Game.IsCpu(i))
            {
                if (now >= fallAt[i])
                {
                    fallAt[i] = now + Game[i].FallMilliseconds;
                    Apply(i, Move.Down, now, true, false);
                }
                continue;
            }

            var bot = bots[i];
            if (now < bot.Due) continue;
            bool watch = Game.Mode == GameMode.Spectate;
            if (bot.Next(Game[i], watch && i == 1) is not { } next) continue;
            int delay = watch ? (next == Move.Drop ? 180 : 62) : (next == Move.Drop ? 610 : 105);
            bot.Due = now + delay / (watch ? Math.Clamp(speed, 1, 4) : 1);
            Apply(i, next, now, false, false);
        }
    }

    private bool Apply(int side, Move move, long now, bool gravity, bool repeating)
    {
        var board = Game[side];
        int lines = board.Lines, locked = board.PiecesLocked, sent = Game.Sent(side);
        if (!Game.Apply(side, move)) return false;
        bool attacked = Game.Sent(side) > sent;
        bool landed = board.PiecesLocked > locked;
        if (attacked && Game.IsCpu(1 - side)) bots[1 - side].Reset();
        if (landed) fallAt[side] = now + board.FallMilliseconds;
        if (Game.IsOver) CancelSearch();
        Played?.Invoke(new(side, move, gravity, repeating, landed, lines, attacked, now));
        return true;
    }

    /// <summary>丢弃各席位的待执行计划，并请求取消后台搜索。</summary>
    public void CancelSearch()
    {
        foreach (var bot in bots) bot.Reset();
    }

    /// <summary>请求取消搜索并解除事件订阅，不在界面线程等待搜索完成。</summary>
    public void Dispose()
    {
        CancelSearch();
        Played = null;
    }
}

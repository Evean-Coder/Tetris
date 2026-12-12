using Tetris.Core;

namespace Tetris.Runtime;

// 每次有效动作的结果。界面按此播放音效和动画，无需自行推断落地或攻击。
public readonly record struct TurnResult(int Side, Move Move, bool Gravity, bool Repeating,
    bool Locked, int LinesBefore, bool Attacked, long Time);

// 离线对局使用调用者传入的毫秒时钟，测试可手动推进时间，不需要窗口或真实计时器。
public sealed class LocalSession : IDisposable
{
    private readonly AiTurn[] bots = [new(), new()];
    private readonly long[] fallAt = new long[2];
    public Match Game { get; }
    public event Action<TurnResult>? Played;

    public LocalSession(Match game, long now)
    {
        Game = game;
        ResetClock(now);
    }

    public void ResetClock(long now)
    {
        for (int i = 0; i < Game.Count; i++)
        {
            fallAt[i] = now + Game[i].FallMilliseconds;
            bots[i].Due = now + 240;
        }
    }

    public bool Input(int side, Move move, long now, bool repeating = false)
    {
        if ((uint)side >= Game.Count || Game.IsCpu(side) || Game.Mode == GameMode.Lan) return false;
        return Apply(side, move, now, false, repeating);
    }

    public void Tick(long now, int speed = 1)
    {
        if (Game.IsPaused || Game.IsOver || Game.Mode == GameMode.Lan) return;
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

    public void CancelSearch()
    {
        foreach (var bot in bots) bot.Reset();
    }

    public void Dispose()
    {
        CancelSearch();
        Played = null;
    }
}

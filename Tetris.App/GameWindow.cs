using System.Diagnostics;
using Tetris.Core;
using ActionKey = Tetris.Core.Move;

namespace Tetris.App;

// 主窗口的生命周期、输入和游戏循环。partial 将同一个类的不同职责分到多个文件。

public sealed partial class GameWindow : Form, IMessageFilter
{
    private readonly ScoreStore store;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Dictionary<Keys, long> held = new();
    private readonly long[] fallAt = new long[2];
    private readonly long[] flashUntil = new long[2];
    private readonly long[] hitUntil = new long[2];
    private readonly int[] justCleared = new int[2];
    private readonly SoundEffects sounds = new();
    private readonly BackgroundMusic music = new();
    private readonly Bitmap sunset = Sunset.Paint();
    // 两侧独立计时与搜索，收到攻击时只废弃受击方的计划。
    private sealed class AiTurn
    {
        public readonly Queue<ActionKey> Moves = new();
        public long Due;
        public Task<ActionKey[]>? Search;
        public CancellationTokenSource? Cancellation;

        public void Reset()
        {
            Cancellation?.Cancel();
            Cancellation?.Dispose();
            Cancellation = null;
            if (Search is { } task)
                _ = task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            Search = null;
            Moves.Clear();
        }
    }
    private readonly AiTurn[] bots = [new(), new()];
    private Match match = new(GameMode.Solo, 1);
    private bool menu = true, closing, closeRequested, dirty, retryLater;
    private int selection = -1, speed = 1;
    private HighScores scores;
    private string? warning;
    private long saveAt, lastFrame;
    private Task? saving;
    private Rectangle previousBounds;
    private FormWindowState previousState;

    private static readonly Keys[] RepeatKeys = [Keys.A, Keys.D, Keys.S, Keys.Left, Keys.Right, Keys.Down];
    private static readonly string[] Titles = ["单人挑战", "双人对战", "人机对战", "AI 观战", "局域网对战"];

    public GameWindow(ScoreStore store)
    {
        this.store = store;
        (scores, warning) = store.Load();
        Text = "俄罗斯方块";
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        var area = Screen.PrimaryScreen!.WorkingArea;
        float scale = Math.Min(1, Math.Min(area.Width / 1360f, area.Height / 818f));
        ClientSize = new Size((int)(1280*scale), (int)(720*scale));
        MinimumSize = Size.Empty;
        BackColor = Color.FromArgb(20, 15, 42);
        DoubleBuffered = ResizeRedraw = true;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        timer.Tick += (_, _) => Tick();
    }

    // 窗口显示后注册按键过滤器并启动定时器，避免构造阶段提前推进游戏。
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Application.AddMessageFilter(this);
        music.Start();
        timer.Start();
    }

    // 清除长按状态。离线自动暂停，联机交由双方的暂停操作控制。
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        audioOpen = false;
        held.Clear();
        if (!menu && !Online && !match.IsPaused && !match.IsOver)
            Pause();
    }

    // 记录原窗口位置和状态，在无边框全屏与原窗口之间切换。
    private void FullScreen()
    {
        if (FormBorderStyle == FormBorderStyle.None)
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            Bounds = previousBounds;
            WindowState = previousState;
        }
        else
        {
            var screen = Screen.FromControl(this);
            previousState = WindowState;
            previousBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            Bounds = screen.Bounds;
        }
    }

    // 取消旧搜索与联机房间，建立新状态，清空输入和上局视觉特效。
    private void StartGame(GameMode mode)
    {
        CancelSearch();
        CloseRoom();
        match = new Match(mode, Random.Shared.Next());
        if (mode == GameMode.Lan) OpenLan();

        menu = false;
        speed = 1;
        Array.Clear(flashUntil);
        Array.Clear(hitUntil);
        ResetInput();
        sounds.Play(Cue.Start);
    }

    // 关闭联机与 AI 任务后返回菜单，防止后台继续推进旧对局。
    private void ReturnToMenu()
    {
        CancelSearch();
        CloseRoom();
        menu = true;
        ResetInput();
        sounds.Play(Cue.Confirm);
    }

    // 离线直接暂停，联机通过房主同步处理，随后释放所有长按键。
    private void Pause()
    {
        if (menu || match.IsOver || closeRequested) return;
        if (Online) room?.Pause(clock.ElapsedMilliseconds);
        else
        {
            match.TogglePause();
            sounds.Play(match.IsPaused ? Cue.Pause : Cue.Resume);
        }
        ResetInput();
    }

    // 清除按住和悬停状态，重置重力及 AI 的下一次动作时间。
    private void ResetInput()
    {
        held.Clear();
        audioOpen = false;
        selection = -1;
        hover = null;
        Cursor = Cursors.Default;
        long now = clock.ElapsedMilliseconds;
        for (int i = 0; i < match.Count; i++)
            fallAt[i] = now + match[i].FallMilliseconds;
        foreach (var bot in bots) bot.Due = now + 240;
        Invalidate();
    }

    // 统一接收游戏按键并过滤系统自动连发，房间输入与对局操作分开处理。
    public bool PreFilterMessage(ref Message message)
    {
        if (!ContainsFocus || closeRequested || message.Msg is not (0x100 or 0x101)) return false;
        var key = (Keys)message.WParam.ToInt32();
        if (message.Msg == 0x101) return held.Remove(key);
        if ((ModifierKeys & (Keys.Control | Keys.Alt)) != 0) return false;
        // Esc 优先收起声音菜单，避免退出首页或离开房间。
        if (audioOpen && key == Keys.Escape)
        {
            Run(Command.Audio);
            return true;
        }
        if (InLobby && key is not (Keys.F2 or Keys.F3 or Keys.F11))
        {
            if (((long)message.LParam & (1L << 30)) == 0 || key == Keys.Back) LobbyKey(key);
            Invalidate();
            return true;
        }
        if (key is not (Keys.A or Keys.D or Keys.W or Keys.S or Keys.Space or Keys.Enter or
            Keys.Up or Keys.Left or Keys.Right or Keys.Down or Keys.P or Keys.R or Keys.M or
            Keys.Escape or Keys.F11 or Keys.F2 or Keys.F3 or Keys.Tab or Keys.D1 or Keys.D2 or Keys.D3 or Keys.D4 or Keys.D5))
            return false;

        // 忽略系统产生的自动重复，旋转、暂停和硬降每次按下只生效一次。
        if (((long)message.LParam & (1L << 30)) != 0 || !held.TryAdd(key, clock.ElapsedMilliseconds + 155))
            return true;
        if (key == Keys.F11) Run(Command.Full);
        else if (key == Keys.F2) Run(Command.Sound);
        else if (key == Keys.F3) Run(Command.Music);
        else if (menu)
        {
            if (key is Keys.Up or Keys.Down or Keys.Tab or Keys.W or Keys.S)
            {
                // 没有选择时向上从末项开始，向下从首项开始。
                bool up = key is Keys.Up or Keys.W;
                selection = selection < 0 ? (up ? Titles.Length - 1 : 0)
                    : (selection + (up ? -1 : 1) + Titles.Length) % Titles.Length;
                sounds.Play(Cue.Select);
            }
            else if (selection >= 0 && key is (Keys.Enter or Keys.Space)) StartGame((GameMode)selection);
            else if (key is >= Keys.D1 and <= Keys.D5) StartGame((GameMode)(key - Keys.D1));
            else if (key == Keys.Escape) Close();
        }
        else if (key == Keys.M) ReturnToMenu();
        else if (key == Keys.R) Restart();
        else if (key == Keys.Escape && (match.IsOver || match.IsPaused)) ReturnToMenu();
        else if (key is Keys.Escape or Keys.P) Pause();
        else if (!match.IsPaused && !match.IsOver)
        {
            if (match.Mode == GameMode.Spectate && key == Keys.Tab) Run(Command.Speed);
            else HandleMove(key);
        }
        return true;
    }

    // 离线重新开局，联机结算时提交再战准备，等待对手确认。
    private void Restart()
    {
        if (Online) room?.Confirm();
        else StartGame(match.Mode);
    }

    // 将两套键位映射到玩家动作，联机模式只上传本机玩家的输入。
    private void HandleMove(Keys key, bool repeating = false)
    {
        bool local = match.Mode == GameMode.Local;
        int side = local && key is (Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter) ? 1 : 0;
        if (match.IsCpu(side)) return;
        ActionKey? move = key switch
        {
            Keys.A or Keys.Left => ActionKey.Left,
            Keys.D or Keys.Right => ActionKey.Right,
            Keys.W or Keys.Up => ActionKey.Rotate,
            Keys.S or Keys.Down => ActionKey.Down,
            Keys.Space or Keys.Enter => ActionKey.Drop,
            _ => null
        };
        if (!move.HasValue) return;
        if (Online)
        {
            // 联机按本机输入即时反馈，落地和消行则等待房主的棋盘快照。
            room?.Play(move.Value, clock.ElapsedMilliseconds);
            sounds.Movement(move.Value, repeating);
            if (move == ActionKey.Drop) pendingHardDrop = true;
        }
        else Play(side, move.Value, repeating: repeating);
    }

    // 周期检查存档、网络、长按和重力。按截止时刻执行，避免每帧速度不同。
    private void Tick()
    {
        long now = clock.ElapsedMilliseconds;
        music.SetVolume(menu || InLobby ? .32f : match.IsPaused ? .08f : .22f);
        if (dirty && saving is not { IsCompleted: false } && !retryLater && now >= saveAt)
            saving = SaveAsync();
        if (Online) TickLan(now);
        if (!menu && !InLobby && !match.IsPaused && !match.IsOver)
        {
            foreach (var key in RepeatKeys)
            {
                if (!held.TryGetValue(key, out long due) || due > now) continue;
                if ((key is Keys.Left or Keys.Right && held.ContainsKey(Keys.Left) && held.ContainsKey(Keys.Right)) ||
                    (key is Keys.A or Keys.D && held.ContainsKey(Keys.A) && held.ContainsKey(Keys.D))) continue;
                held[key] = now + (key is Keys.S or Keys.Down ? 44 : 63);
                HandleMove(key, repeating: true);
            }

            for (int i = 0; !Online && i < match.Count && !match.IsOver; i++)
            {
                if (match.IsCpu(i)) AdvanceAi(i, now);
                else if (now >= fallAt[i])
                {
                    fallAt[i] = now + match[i].FallMilliseconds;
                    Play(i, ActionKey.Down, gravity: true);
                }
            }
        }
        // 风景只需低频刷新，按键与消行会额外请求立即重绘。
        if (now - lastFrame >= 40 && WindowState != FormWindowState.Minimized)
        {
            lastFrame = now;
            Invalidate();
        }
    }

    // 执行离线动作并触发消行、受击、音效和高分更新，规则本身由核心模块处理。
    private void Play(int side, ActionKey move, bool gravity = false, bool repeating = false)
    {
        var board = match[side];
        int lines = board.Lines, locked = board.PiecesLocked, sent = match.Sent(side);
        if (!match.Apply(side, move))
        {
            // 手动撞墙或旋转受阻只反馈一次，长按到边界时不连续敲击。
            if (!repeating && !gravity && !match.IsCpu(side)) sounds.Play(Cue.Blocked);
            return;
        }
        long now = clock.ElapsedMilliseconds;
        if (match.Sent(side) > sent)
        {
            hitUntil[1-side] = now + 760;
            // 垃圾行改变了地形，旧路径和仍在运行的旧搜索都要作废。
            if (match.IsCpu(1-side)) bots[1-side].Reset();
        }

        if (board.PiecesLocked > locked)
        {
            fallAt[side] = now + board.FallMilliseconds;
            // 落地与消行是两个事件，同一次硬降可以同时触发。
            sounds.Play(match.IsCpu(side) ? Cue.CpuLand : move == ActionKey.Drop ? Cue.HardDrop : Cue.Land);
            if (board.Lines > lines)
            {
                justCleared[side] = board.Lines - lines;
                flashUntil[side] = now + 720;
                sounds.Clear(lines, board.Lines, match.Sent(side) > sent);
                var result = match.IsCpu(side) ? new HighScores(0, board.Score) : new HighScores(board.Score, 0);
                UpdateBest(result, now);
            }
        }
        // 自动重力和电脑搜索不发按键音，观战加速时也不会连续鸣响。
        else if (!gravity && !match.IsCpu(side)) sounds.Movement(move, repeating);
        if (match.IsOver)
        {
            CancelSearch();
            held.Clear();
            sounds.Play(Cue.End);
        }
        Invalidate();
    }

    // 分步执行已规划路径，空闲时在后台搜索副本，避免界面被搜索阻塞。
    private void AdvanceAi(int side, long now)
    {
        var bot = bots[side];
        if (now < bot.Due) return;
        if (bot.Moves.TryDequeue(out var next))
        {
            Play(side, next);
            // 人机对局给真人留出反应时间，观战可随时改变演示速度。
            int delay = match.Mode == GameMode.VersusAI
                ? (next == ActionKey.Drop ? 610 : 105)
                : (next == ActionKey.Drop ? 180 : 62);
            bot.Due = now + delay / speed;
        }
        else if (bot.Search is null)
        {
            var snapshot = match[side].Copy();
            bot.Cancellation = new CancellationTokenSource();
            var token = bot.Cancellation.Token;
            bool aggressive = match.Mode == GameMode.Spectate && side == 1;
            bot.Search = Task.Run(() => AutoPlayer.Plan(snapshot, token, aggressive), token);
        }
        else if (bot.Search.IsCompleted)
        {
            if (bot.Search.IsCompletedSuccessfully)
                foreach (var move in bot.Search.Result) bot.Moves.Enqueue(move);
            else
            {
                _ = bot.Search.Exception;
                bot.Moves.Enqueue(ActionKey.Drop);
            }
            bot.Search = null;
            bot.Cancellation?.Dispose();
            bot.Cancellation = null;
        }
    }

    // 废弃双方 AI 计划，菜单切换和关窗后不能继续应用旧路径。
    private void CancelSearch()
    {
        foreach (var bot in bots) bot.Reset();
    }

    // 只在记录提高时标记待保存，延迟写入以合并短时间内的多次更新。
    private void UpdateBest(HighScores result, long now)
    {
        var updated = scores.Merge(result);
        if (scores == updated) return;
        scores = updated;
        if (!dirty) saveAt = now + 750;
        dirty = true;
        retryLater = false;
    }

    // 后台保存快照，完成后合并新成绩，防止保存期间获得的高分被旧值覆盖。
    private async Task SaveAsync()
    {
        dirty = false;
        var snapshot = scores;
        var result = await Task.Run(() => store.Save(snapshot));
        scores = scores.Merge(result.Scores);
        warning = result.Warning;
        retryLater = warning is not null;
        dirty |= retryLater;
        Invalidate();
    }

    // 首次关窗先等待必要保存，再发起真正关闭，避免中途退出破坏存档。
    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (closing) { base.OnFormClosing(e); return; }
        e.Cancel = true;
        if (closeRequested) return;
        closeRequested = true;
        timer.Stop();
        CloseRoom();
        CancelSearch();
        if (saving is not null) await saving;
        if (dirty) await SaveAsync();
        closing = true;
        BeginInvoke(Close);
    }

    // 释放定时器、输入过滤器、搜索、网络、位图和音效资源。
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseRoom();
            timer.Dispose();
            Application.RemoveMessageFilter(this);
            CancelSearch();
            sunset.Dispose();
            sounds.Dispose();
            music.Dispose();
        }
        base.Dispose(disposing);
    }
}

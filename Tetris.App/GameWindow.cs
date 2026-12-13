using System.Diagnostics;
using Tetris.Core;
using Tetris.Runtime;
using ActionKey = Tetris.Core.Move;

namespace Tetris.App;

/// <summary>管理 WinForms 窗口、输入和帧更新。可变游戏状态由界面线程持有，绘制与命令处理分文件实现。</summary>
public sealed partial class GameWindow : Form, IMessageFilter
{
    private readonly ScoreTracker records;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Dictionary<Keys, long> held = new();
    private readonly long[] flashUntil = new long[2];
    private readonly long[] hitUntil = new long[2];
    private readonly int[] justCleared = new int[2];
    private readonly SoundEffects sounds = new();
    private readonly BackgroundMusic music = new();
    private readonly Bitmap sunset = Sunset.Paint();
    private LocalSession localSession = new(new Match(GameMode.Solo, 1), 0);
    private Match match => localSession.Game;
    private bool menu = true, closing, closeRequested;
    private bool showingGuide;
    private int selection = -1, speed = 1;
    private long lastFrame;
    private Rectangle previousBounds;
    private FormWindowState previousState;

    private static readonly Keys[] RepeatKeys = [Keys.A, Keys.D, Keys.S, Keys.Left, Keys.Right, Keys.Down];
    private static readonly string[] Titles = ["单人挑战", "双人对战", "人机对战", "AI 观战"];

    /// <summary>初始化窗口并加载本地成绩。</summary>
    /// <param name="store">高分读写服务，构造时同步读取，保存时由后台任务调用。</param>
    public GameWindow(IScoreStore store)
    {
        records = new ScoreTracker(store);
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

    /// <summary>窗口显示后注册按键过滤器并启动定时器，避免构造阶段提前推进游戏。</summary>
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Application.AddMessageFilter(this);
        music.Start();
        timer.Start();
    }

    /// <summary>清除长按状态。窗口失焦自动暂停。</summary>
    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        audioOpen = false;
        held.Clear();
        if (!menu && !match.IsPaused && !match.IsOver)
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

    // 取消旧搜索，建立新状态，清空输入和上局视觉特效。
    private void StartGame(GameMode mode)
    {
        localSession.Dispose();
        localSession = new LocalSession(new Match(mode, Random.Shared.Next()), clock.ElapsedMilliseconds);
        localSession.Played += OnPlayed;

        menu = false;
        speed = 1;
        Array.Clear(flashUntil);
        Array.Clear(hitUntil);
        ResetInput();
        sounds.Play(Cue.Start);
    }

    // 关闭AI 任务后返回菜单，防止后台继续推进旧对局。
    private void ReturnToMenu()
    {
        localSession.CancelSearch();
        menu = true;
        ResetInput();
        sounds.Play(Cue.Confirm);
    }

    // 切换暂停状态，随后释放所有长按键。
    private void Pause()
    {
        if (menu || match.IsOver || closeRequested) return;
        match.TogglePause();
        sounds.Play(match.IsPaused ? Cue.Pause : Cue.Resume);
        ResetInput();
    }

    // 清除按住和悬停状态，重置重力及 AI 的下一次动作时间。
    private void ResetInput()
    {
        held.Clear();
        audioOpen = false;
        showingGuide = false;
        buttons.Clear();
        selection = -1;
        hover = null;
        Cursor = Cursors.Default;
        localSession.ResetClock(clock.ElapsedMilliseconds);
        Invalidate();
    }

    /// <summary>过滤键盘消息，按住时的重复动作由游戏时钟控制。</summary>
    /// <param name="message">Windows 消息，键盘消息中的按键码用于查找操作。</param>
    /// <returns>返回 true 表示消息已消费，否则交回窗口继续分派。</returns>
    public bool PreFilterMessage(ref Message message)
    {
        if (!ContainsFocus || closeRequested || message.Msg is not (0x100 or 0x101)) return false;
        var key = (Keys)message.WParam.ToInt32();
        if (message.Msg == 0x101) return held.Remove(key);
        if ((ModifierKeys & (Keys.Control | Keys.Alt)) != 0) return false;
        // Esc 优先收起声音菜单，避免退出首页。
        if (audioOpen && key == Keys.Escape)
        {
            Run(Command.Audio);
            return true;
        }
        if (key is not (Keys.A or Keys.D or Keys.W or Keys.S or Keys.Space or Keys.Enter or
            Keys.Up or Keys.Left or Keys.Right or Keys.Down or Keys.P or Keys.R or Keys.M or
            Keys.Escape or Keys.F11 or Keys.F2 or Keys.F3 or Keys.Tab or Keys.D1 or Keys.D2 or Keys.D3 or Keys.D4))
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
            else if (key is >= Keys.D1 and <= Keys.D4) StartGame((GameMode)(key - Keys.D1));
            else if (key == Keys.Escape) Close();
        }
        // 说明页只允许逐层返回，避免查看按键时误触重开或移动方块。
        else if (showingGuide)
        {
            if (key is Keys.Escape or Keys.M) Run(Command.Back);
        }
        else if (key is Keys.M or Keys.Escape)
        {
            if (match.IsOver) ReturnToMenu();
            else Pause();
        }
        else if (key == Keys.R) Restart();
        else if (key == Keys.P) Pause();
        else if (!match.IsPaused && !match.IsOver)
        {
            if (match.Mode == GameMode.Spectate && key == Keys.Tab) Run(Command.Speed);
            else HandleMove(key);
        }
        return true;
    }

    private void Restart() => StartGame(match.Mode);

    // 将两套键位映射到各自的玩家动作。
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
        if (!localSession.Input(side, move.Value, clock.ElapsedMilliseconds, repeating) && !repeating)
            sounds.Play(Cue.Blocked);
    }

    /// <summary>使用实际经过的毫秒数调度输入与对局，定时器间隔不作为物理下落步长。</summary>
    private void Tick()
    {
        long now = clock.ElapsedMilliseconds;
        music.SetVolume(menu ? .32f : match.IsPaused ? .08f : .22f);
        records.Tick(now);
        if (!menu && !match.IsPaused && !match.IsOver)
        {
            foreach (var key in RepeatKeys)
            {
                if (!held.TryGetValue(key, out long due) || due > now) continue;
                if ((key is Keys.Left or Keys.Right && held.ContainsKey(Keys.Left) && held.ContainsKey(Keys.Right)) ||
                    (key is Keys.A or Keys.D && held.ContainsKey(Keys.A) && held.ContainsKey(Keys.D))) continue;
                held[key] = now + (key is Keys.S or Keys.Down ? 44 : 63);
                HandleMove(key, repeating: true);
            }

            localSession.Tick(now, speed);
        }
        // 风景只需低频刷新，按键与消行会额外请求立即重绘。
        if (now - lastFrame >= 40 && WindowState != FormWindowState.Minimized)
        {
            lastFrame = now;
            Invalidate();
        }
    }

    // 规则和调度已在运行层完成，窗口只响应动作结果。
    private void OnPlayed(TurnResult turn)
    {
        int side = turn.Side;
        var board = match[side];
        if (turn.Attacked) hitUntil[1-side] = turn.Time + 760;
        if (turn.Locked)
        {
            sounds.Play(match.IsCpu(side) ? Cue.CpuLand : turn.Move == ActionKey.Drop ? Cue.HardDrop : Cue.Land);
            if (board.Lines > turn.LinesBefore)
                ShowClear(side, turn.LinesBefore, turn.Attacked, turn.Time);
        }
        else if (!turn.Gravity && !match.IsCpu(side)) sounds.Movement(turn.Move, turn.Repeating);
        if (match.IsOver)
        {
            held.Clear();
            sounds.Play(Cue.End);
        }
        Invalidate();
    }

    // 处理消行反馈和对应席位的成绩。
    private void ShowClear(int side, int previous, bool attacked, long now)
    {
        var board = match[side];
        justCleared[side] = board.Lines - previous;
        flashUntil[side] = now + 720;
        sounds.Clear(previous, board.Lines, attacked);
        records.Record(match.Mode, side, board.Score, now);
    }

    /// <summary>首次关窗先等待必要保存，再发起真正关闭，避免中途退出破坏存档。</summary>
    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        if (closing) { base.OnFormClosing(e); return; }
        e.Cancel = true;
        if (closeRequested) return;
        closeRequested = true;
        timer.Stop();
        localSession.CancelSearch();
        await records.FlushAsync();
        closing = true;
        BeginInvoke(Close);
    }

    /// <summary>释放定时器、输入过滤器、搜索、位图和音效资源。</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            Application.RemoveMessageFilter(this);
            localSession.Dispose();
            sunset.Dispose();
            sounds.Dispose();
            music.Dispose();
        }
        base.Dispose(disposing);
    }
}

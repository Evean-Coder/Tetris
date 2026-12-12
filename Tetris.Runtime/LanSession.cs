using Tetris.Core;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Tetris.Runtime;

// 房间状态机。等待连接、准备、倒计时、比赛和重连按阶段依次处理。

public enum LanPhase { Waiting, Connecting, Lobby, Countdown, Playing, Reconnecting, Ended }

/// <summary>只在游戏循环中改变房间和棋盘。后台收发线程只处理独立消息。</summary>
public sealed class LanSession : IDisposable
{
    private readonly TcpListener? listener;
    private readonly List<(LanPeer Peer, long Deadline)> pending = [];
    private TcpClient? dialing;
    private Task? connect;
    private Task<TcpClient>? accepting;
    private LanPeer? peer;
    private string? ticket;
    private bool joined, acknowledged, disposed;
    private long lastHeard, nextPing, nextFrame, deadline, retryAt, startAt, dialUntil;
    private long outgoing, received, handshakeUntil;
    private readonly long[] fallAt = new long[2];
    private int round;

    public IPEndPoint Endpoint { get; }
    public string Code { get; }
    public bool IsHost => listener != null;
    public LanPhase Phase { get; private set; }
    public string Error { get; private set; } = "";
    public bool Ready { get; private set; }
    public bool RivalReady { get; private set; }
    public int Seconds { get; private set; }
    public Match Game { get; private set; } = new(GameMode.Lan, 1);
    public int Round => round;

    private LanSession(IPEndPoint address, string code, TcpListener? server)
    {
        Endpoint = address;
        Code = code;
        listener = server;
        Phase = IsHost ? LanPhase.Waiting : LanPhase.Connecting;
    }

    // 绑定所选网卡并生成房间码，端口 0 可由系统分配，供自动测试使用。
    public static LanSession Host(IPAddress address, int port = 8888)
    {
        var server = new TcpListener(address, port);
        server.Start(8);
        return new((IPEndPoint)server.LocalEndpoint, RandomNumberGenerator.GetInt32(100000, 1000000).ToString(), server);
    }

    // 创建加入方会话，实际建立连接在 Tick 中异步推进。
    public static LanSession Join(IPEndPoint address, string code) => new(address, code, null);

    // 只在大厅或结算阶段接收准备，下一局需要双方都确认。
    public void Confirm()
    {
        if (Ready || !(Phase == LanPhase.Lobby || Phase == LanPhase.Playing && Game.IsOver)) return;
        if (IsHost) Ready = true;
        else SendInput("ready");
        nextFrame = 0;
    }

    // 房主直接切换暂停，加入方发送请求，由房主统一决定状态。
    public void Pause(long now)
    {
        if (Phase != LanPhase.Playing || Game.IsOver) return;
        if (IsHost) Toggle(now);
        else SendInput(Game.IsPaused ? "resume" : "pause");
    }

    // 改变暂停时重设重力时间，恢复后不会补执行暂停期间的下落。
    private void Toggle(long now)
    {
        Game.TogglePause();
        ResetFall(now);
        nextFrame = 0;
    }

    // 房主执行本机动作，加入方上传动作；无效阶段和非法动作直接忽略。
    public void Play(Move move, long now)
    {
        if (Phase != LanPhase.Playing || Game.IsPaused || Game.IsOver || !Enum.IsDefined(move)) return;
        if (IsHost) Apply(0, move, now);
        else SendInput("move", move);
    }

    private void SendInput(string kind, Move move = default) =>
        peer?.Send(new Packet(kind, round, ++outgoing, move));

    // 通过比赛对象推进规则，落地时重置重力并触发下一帧状态同步。
    private void Apply(int side, Move move, long now)
    {
        int before = Game[side].PiecesLocked;
        if (Game.Apply(side, move) && Game[side].PiecesLocked != before)
        {
            fallAt[side] = now + Game[side].FallMilliseconds;
            nextFrame = 0;
        }
    }

    // now 使用单调毫秒时钟，系统时间调整不会改变倒计时或重连期限。
    public void Tick(long now)
    {
        if (disposed || Phase == LanPhase.Ended) return;
        try
        {
            if (Phase == LanPhase.Reconnecting)
            {
                if (now >= deadline) { End("重连超时，本局已结束"); return; }
                Seconds = (int)((deadline - now + 999) / 1000);
            }
            if (IsHost) Accept(now);
            else if (peer == null && now >= retryAt) Dial(now);
            if (peer == null) return;
            for (int i = 0; i < 64 && peer.Read(out var packet); i++)
            {
                lastHeard = now;
                if (packet.Kind == "leave") { End("对方已离开房间"); return; }
                if (packet.Kind == "ping") continue;
                if (IsHost) HandleInput(packet, now);
                else HandleHost(packet, now);
                if (peer == null) return;
            }
            if (peer.Closed || now - lastHeard >= 3000 || !acknowledged && now >= handshakeUntil) { Lost(now); return; }
            if (now >= nextPing)
            {
                peer.Send(new Packet("ping"));
                nextPing = now + 1000;
            }
            if (IsHost && acknowledged) Advance(now);
        }
        catch (Exception ex) when (ex is SocketException or IOException or InvalidDataException
            or ObjectDisposedException or OperationCanceledException)
        {
            if (ex is InvalidDataException) End("收到无效的对局数据");
            else if (!IsHost || peer != null) Lost(now);
            else End("无法继续监听，请重新建房");
        }
    }

    // 限制等待握手的连接数量及时间，已加入的玩家不必等待其他人的握手。
    private void Accept(long now)
    {
        if (pending.Count < 8)
        {
            accepting ??= listener!.AcceptTcpClientAsync();
            if (accepting.IsCompleted)
            {
                var completed = accepting;
                accepting = null;
                pending.Add((new LanPeer(completed.GetAwaiter().GetResult()), now + 3000));
            }
        }
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            var (candidate, limit) = pending[i];
            if (candidate.Closed || now >= limit)
            {
                candidate.Dispose();
                pending.RemoveAt(i);
                continue;
            }
            if (!candidate.Read(out var hello)) continue;
            pending.RemoveAt(i);
            string? refusal = hello.Kind != "hello" || hello.Version != 1 ? "version"
                : hello.Code != Code ? "code"
                : peer != null || ticket != null && hello.Ticket != ticket ? "busy" : null;
            if (refusal != null) { candidate.Finish(new Packet(refusal)); continue; }
            ticket ??= Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            peer = candidate;
            lastHeard = now;
            acknowledged = false;
            handshakeUntil = now + 3000;
            peer.Send(new Packet("welcome", Ticket: ticket));
        }
    }

    // 启动连接后轮询任务结果，不在界面线程等待网络连接完成。
    private void Dial(long now)
    {
        if (connect == null)
        {
            dialing = new TcpClient(AddressFamily.InterNetwork);
            connect = dialing.ConnectAsync(Endpoint.Address, Endpoint.Port);
            dialUntil = now + 3000;
        }
        if (!connect.IsCompleted && now < dialUntil) return;
        if (!connect.IsCompletedSuccessfully) { Lost(now); return; }
        peer = new LanPeer(dialing!);
        dialing = null;
        connect = null;
        lastHeard = now;
        acknowledged = false;
        handshakeUntil = now + 3000;
        peer.Send(new Packet("hello", Code: Code, Ticket: ticket));
    }

    // 房主校验握手和操作序号，只在允许的阶段执行加入方请求。
    private void HandleInput(Packet p, long now)
    {
        if (!acknowledged)
        {
            if (p.Kind != "ack" || p.Ticket != ticket) { Lost(now); return; }
            acknowledged = true;
            joined = true;
            nextFrame = 0;
            if (round == 0) Phase = LanPhase.Lobby;
            else if (Game.IsOver) Phase = LanPhase.Playing;
            else Countdown(now);
            return;
        }

        // 局号阻止旧局按键进入再战，序号阻止重复执行硬降。
        if (p.Round != round || p.Id <= received) return;
        received = p.Id;
        if (p.Kind == "ready" && (Phase == LanPhase.Lobby || Game.IsOver))
        {
            RivalReady = true;
            nextFrame = 0;
        }
        else if (Phase == LanPhase.Playing && !Game.IsOver)
        {
            if (p.Kind == "move" && !Game.IsPaused && Enum.IsDefined(p.Action)) Apply(1, p.Action, now);
            if (p.Kind == (Game.IsPaused ? "resume" : "pause")) Toggle(now);
        }
    }

    // 加入方处理拒绝消息、会话身份与完整快照，并交换双方显示位置。
    private void HandleHost(Packet p, long now)
    {
        switch (p.Kind)
        {
            case "version": End("版本不一致，请使用同一发布包"); return;
            case "code": End("房间码错误，请核对后重试"); return;
            case "busy":
                if (joined) Lost(now);
                else End("房间已满或正在等待原玩家重连");
                return;
            case "welcome":
                if (p.Ticket?.Length != 32 || ticket != null && p.Ticket != ticket) throw new InvalidDataException();
                ticket = p.Ticket;
                peer!.Send(new Packet("ack", Ticket: ticket));
                joined = true;
                return;
            case "state" when joined && p.Id > received && p.Round >= round:
                if (p.Host == null || p.Guest == null || p.Seconds is < 0 or > 3 ||
                    p.Host.Paused != p.Guest.Paused) throw new InvalidDataException();
                acknowledged = true;
                Game = Match.Mirror(p.Host, p.Guest);
                round = p.Round;
                received = p.Id;
                Ready = p.GuestReady;
                RivalReady = p.HostReady;
                Seconds = p.Seconds;
                Phase = round == 0 ? LanPhase.Lobby : Seconds > 0 ? LanPhase.Countdown : LanPhase.Playing;
                break;
        }
    }

    // 重连和新局共用三秒倒计时，给双方留出恢复操作的时间。
    private void Countdown(long now)
    {
        startAt = now + 3000;
        Phase = LanPhase.Countdown;
        Seconds = 3;
    }

    // 让每方从当前时刻重新等待一次下落间隔。
    private void ResetFall(long now)
    {
        for (int side = 0; side < 2; side++) fallAt[side] = now + Game[side].FallMilliseconds;
    }

    // 仅房主负责开局、重力和状态广播，每五十毫秒最多发送一次周期快照。
    private void Advance(long now)
    {
        if (Ready && RivalReady && (Phase == LanPhase.Lobby || Game.IsOver))
        {
            Game = new Match(GameMode.Lan, Random.Shared.Next());
            round++;
            Ready = RivalReady = false;
            Countdown(now);
            nextFrame = 0;
        }
        if (Phase == LanPhase.Countdown)
        {
            Seconds = Math.Max(0, (int)((startAt - now + 999) / 1000));
            if (now >= startAt)
            {
                Seconds = 0;
                Phase = LanPhase.Playing;
                ResetFall(now);
                nextFrame = 0;
            }
        }
        else Seconds = 0;
        if (Phase == LanPhase.Playing && !Game.IsPaused && !Game.IsOver)
        {
            for (int side = 0; side < 2 && !Game.IsOver; side++)
                if (now >= fallAt[side])
                {
                    fallAt[side] = now + Game[side].FallMilliseconds;
                    Apply(side, Move.Down, now);
                }
        }
        if (now < nextFrame) return;
        peer!.Send(new Packet("state", round, ++outgoing,
            Host: BoardFrame.Capture(Game, 0), Guest: BoardFrame.Capture(Game, 1),
            HostReady: Ready, GuestReady: RivalReady, Seconds: Seconds));
        nextFrame = now + 50;
    }

    // 保留棋盘和原玩家身份，断线冻结后在统一截止时间内尝试重连。
    private void Lost(long now)
    {
        Disconnect();
        if (!joined)
        {
            ticket = null;
            if (!IsHost) End("连接失败，请检查 IP、端口和网络");
            return;
        }
        // 多次失败共享同一个截止时间，不能因重试而无限延长等待。
        if (Phase != LanPhase.Reconnecting) deadline = now + 30000;
        Phase = LanPhase.Reconnecting;
        Seconds = Math.Max(0, (int)((deadline - now + 999) / 1000));
        retryAt = now + 800;
    }

    // 供测试主动中断传输，以验证真实的掉线和恢复流程。
    internal void InterruptConnection() => peer?.Dispose();

    // 清理当前连接与未完成的连接任务，保留房间身份供重试使用。
    private void Disconnect()
    {
        peer?.Dispose();
        peer = null;
        dialing?.Dispose();
        dialing = null;
        if (connect != null)
            _ = connect.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        connect = null;
    }

    // 记录终止原因并释放资源，界面读取原因后返回房间设置。
    private void End(string message)
    {
        Error = message;
        Phase = LanPhase.Ended;
        Dispose();
    }

    // 停止监听、处理迟到的接入连接，并通知已连接对手离开房间。
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        listener?.Stop();
        if (accepting != null)
            _ = accepting.ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully) t.Result.Dispose();
                else _ = t.Exception;
            });
        foreach (var item in pending) item.Peer.Dispose();
        pending.Clear();
        peer?.Finish(new Packet("leave"));
        peer = null;
        Disconnect();
    }
}

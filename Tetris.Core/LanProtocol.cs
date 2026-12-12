using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tetris.Tests")]

namespace Tetris.Core;

// 联机数据格式和异步传输。快照用于显示，房主负责实际游戏规则的推进。

internal sealed record BoardFrame(byte[] Cells, Piece Active, Shape Next, int Lines, int Locked,
    int Sent, bool Over, bool Paused)
{
    // 按行展开格子，0 表示空格，形状编号加 1 后存储，减少消息结构的复杂度。
    public static BoardFrame Capture(Match match, int side)
    {
        var game = match[side];
        var cells = new byte[Board.Width * Board.Height];
        for (int i = 0; i < cells.Length; i++)
            if (game.Board[i % Board.Width, i / Board.Width] is { } shape)
                cells[i] = (byte)(1 + (int)shape);
        return new(cells, game.Active, game.Next, game.Lines, game.PiecesLocked,
            match.Sent(side), game.IsOver, game.IsPaused);
    }

    // 验证快照再重建显示状态，避免非法形状和坐标触发绘制异常。
    public GameState Restore()
    {
        // 先检查网络数据，再用形状编号查表、计算投影，防止非法坐标进入绘制循环。
        if (Cells is null || Cells.Length != Board.Width * Board.Height ||
            Cells.Any(c => c > 8) || (uint)Active.Shape >= 7 || (uint)Next >= 7 ||
            (uint)Active.Rotation > 3 || Active.X is < -4 or > 12 || Active.Y is < -4 or > 16 ||
            Locked < 0 || Sent < 0 || Lines < Sent || Lines > 4L * Locked)
            throw new InvalidDataException();
        var board = Board.FromCells(Enumerable.Range(0, Cells.Length).Where(i => Cells[i] != 0)
            .Select(i => (new Cell(i % Board.Width, i / Board.Width), (Shape)(Cells[i] - 1))));
        if (!Over && !board.CanPlace(Active)) throw new InvalidDataException();
        return GameState.FromFrame(board, this);
    }
}

internal sealed record Packet(string Kind, int Round = 0, long Id = 0, Move Action = default,
    string? Code = null, string? Ticket = null, BoardFrame? Host = null, BoardFrame? Guest = null,
    bool HostReady = false, bool GuestReady = false, int Seconds = 0, int Version = 1);

// TCP 没有消息边界。四字节大端长度和 ReadExactlyAsync 同时处理拆包与粘包。
internal sealed class LanPeer : IDisposable
{
    private readonly TcpClient client;
    private readonly Channel<Packet> input = Channel.CreateBounded<Packet>(128);
    private readonly Channel<Packet> output = Channel.CreateBounded<Packet>(64);
    private readonly CancellationTokenSource stop = new();
    private int closed;
    public bool Closed => Volatile.Read(ref closed) != 0;

    public LanPeer(TcpClient client)
    {
        this.client = client;
        client.NoDelay = true;
        var stream = client.GetStream();
        _ = Task.Run(() => Transfer(stream, true));
        _ = Task.Run(() => Transfer(stream, false));
    }

    public bool Read(out Packet packet) => input.Reader.TryRead(out packet!);

    public void Send(Packet packet)
    {
        // 对端长时间不读时断开并进入重连，避免内存无限增长。
        if (!output.Writer.TryWrite(packet)) Dispose();
    }

    // 尝试发出最后一条消息，给发送队列留出短暂收尾时间后断开。
    public void Finish(Packet last)
    {
        Send(last);
        output.Writer.TryComplete();
        if (!Closed) stop.CancelAfter(500);
    }

    // 完整读取长度和正文，限制单包大小，再将 JSON 还原成协议消息。
    internal static async Task<Packet> Receive(Stream stream, CancellationToken token)
    {
        byte[] header = new byte[4];
        await stream.ReadExactlyAsync(header, token);
        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is < 1 or > 8192) throw new InvalidDataException();
        var data = new byte[length];
        await stream.ReadExactlyAsync(data, token);
        return JsonSerializer.Deserialize<Packet>(data) ?? throw new InvalidDataException();
    }

    // 读、写各在后台独立执行，异常和正常结束都汇合到连接释放逻辑。
    private async Task Transfer(NetworkStream stream, bool reading)
    {
        try
        {
            if (reading)
            {
                while (!stop.IsCancellationRequested)
                {
                    var message = await Receive(stream, stop.Token);
                    if (!input.Writer.TryWrite(message)) break;
                }
            }
            else
            {
                await foreach (var packet in output.Reader.ReadAllAsync(stop.Token))
                {
                    byte[] data = JsonSerializer.SerializeToUtf8Bytes(packet);
                    byte[] frame = new byte[data.Length + 4];
                    BinaryPrimitives.WriteInt32BigEndian(frame, data.Length);
                    data.CopyTo(frame, 4);
                    await stream.WriteAsync(frame, stop.Token);
                }
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException
            or SocketException or OperationCanceledException or ObjectDisposedException) { }
        finally { Dispose(); }
    }

    // 用原子操作保证只关闭一次，读写任务同时结束也不会重复释放连接。
    public void Dispose()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        stop.Cancel();
        output.Writer.TryComplete();
        client.Dispose();
    }
}

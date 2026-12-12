using Tetris.Core;
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;

namespace Tetris.Runtime;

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

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Tetris.App;

// 使用独立 waveOut 设备播放 BGM。SoundPlayer 的音效不会覆盖这条音乐流。
internal sealed class BackgroundMusic : IDisposable
{
    private const string Resource = "Tetris.App.Assets.Korobeiniki.wav";
    private IntPtr device, samples, header;
    private bool prepared, disposed;
    private float volume = .32f;
    public bool Enabled { get; private set; } = true;
    public bool Available { get; private set; } = true;

    // UI 线程首次显示窗口时调用。音轨嵌入程序集，移动发布目录也不会丢失音乐。
    public void Start()
    {
        if (disposed || !Available || device != IntPtr.Zero) return;
        try
        {
            using var source = typeof(BackgroundMusic).Assembly.GetManifestResourceStream(Resource)
                ?? throw new InvalidDataException("Missing embedded music");
            var (format, data) = ReadWave(source);
            Check(waveOutOpen(out device, uint.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0));
            samples = Marshal.AllocHGlobal(data.Length);
            Marshal.Copy(data, 0, samples, data.Length);
            var buffer = new WaveHeader
            {
                Data = samples, Length = (uint)data.Length,
                // 一个缓冲区同时作为循环首尾，由音频驱动循环，不靠界面定时器重播。
                Flags = 4 | 8, Loops = uint.MaxValue
            };
            header = Marshal.AllocHGlobal(Marshal.SizeOf<WaveHeader>());
            Marshal.StructureToPtr(buffer, header, false);
            Check(waveOutPrepareHeader(device, header, (uint)Marshal.SizeOf<WaveHeader>()));
            prepared = true;
            if (!ApplyVolume()) throw new ExternalException("Cannot set music volume");
            Check(waveOutWrite(device, header, (uint)Marshal.SizeOf<WaveHeader>()));
            if (!Enabled) Check(waveOutPause(device));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ExternalException
            or DllNotFoundException or EntryPointNotFoundException)
        {
            // 没有音频设备或设备异常只关闭 BGM，不影响玩法、网络或存档。
            Available = Enabled = false;
            Release();
        }
    }

    // 暂停设备保持播放位置，重新开启从原位置继续，不切换系统音量或系统静音。
    public void Toggle()
    {
        if (disposed || !Available) return;
        Enabled = !Enabled;
        if (device == IntPtr.Zero) Start();
        if (device == IntPtr.Zero) return;
        if ((Enabled ? waveOutRestart(device) : waveOutPause(device)) != 0) Fail();
    }

    // 只设置本音乐流的音量，暂停游戏时降低背景声，提示音仍可独立播放。
    public void SetVolume(float value)
    {
        value = Math.Clamp(value, 0, 1);
        if (Math.Abs(value - volume) < .001f) return;
        volume = value;
        if (device != IntPtr.Zero && !ApplyVolume()) Fail();
    }

    private bool ApplyVolume()
    {
        uint channel = (uint)(volume * ushort.MaxValue);
        return waveOutSetVolume(device, channel | channel << 16) == 0;
    }

    private void Fail()
    {
        Available = Enabled = false;
        Release();
    }

    private static void Check(uint result)
    {
        if (result != 0) throw new ExternalException("Audio device error", (int)result);
    }

    // RIFF 子块可能带填充字节，逐块读取而不依赖固定 44 字节的 WAV 文件头。
    private static (WaveFormat Format, byte[] Data) ReadWave(Stream stream)
    {
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != 0x46464952) throw new InvalidDataException();
        _ = reader.ReadUInt32();
        if (reader.ReadUInt32() != 0x45564157) throw new InvalidDataException();
        WaveFormat format = default;
        while (stream.Position + 8 <= stream.Length)
        {
            uint kind = reader.ReadUInt32(), size = reader.ReadUInt32();
            if (size > 16 * 1024 * 1024 || size > stream.Length - stream.Position) throw new InvalidDataException();
            byte[] bytes = reader.ReadBytes((int)size);
            if ((size & 1) != 0) _ = reader.ReadByte();
            if (kind == 0x20746d66)
            {
                if (size < 16) throw new InvalidDataException();
                format = new WaveFormat
                {
                    Tag = BinaryPrimitives.ReadUInt16LittleEndian(bytes),
                    Channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)),
                    SamplesPerSecond = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)),
                    BytesPerSecond = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)),
                    BlockAlign = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(12)),
                    BitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(14))
                };
            }
            if (kind == 0x61746164)
            {
                if (format.Tag != 1 || format.Channels != 2 || format.SamplesPerSecond != 22050 ||
                    format.BitsPerSample != 16 || format.BlockAlign != 4 || format.BytesPerSecond != 88200 ||
                    size == 0 || size % format.BlockAlign != 0) throw new InvalidDataException();
                return (format, bytes);
            }
        }
        throw new InvalidDataException();
    }

    private void Release()
    {
        if (device != IntPtr.Zero)
        {
            _ = waveOutReset(device);
            if (prepared) _ = waveOutUnprepareHeader(device, header, (uint)Marshal.SizeOf<WaveHeader>());
            _ = waveOutClose(device);
            device = IntPtr.Zero;
        }
        prepared = false;
        if (header != IntPtr.Zero) { Marshal.FreeHGlobal(header); header = IntPtr.Zero; }
        if (samples != IntPtr.Zero) { Marshal.FreeHGlobal(samples); samples = IntPtr.Zero; }
    }

    // 先让设备归还缓冲区，再释放非托管内存，避免关闭窗口时仍在访问已释放音频。
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Release();
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint SamplesPerSecond, BytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHeader
    {
        public IntPtr Data;
        public uint Length, Recorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }

    [DllImport("winmm.dll")] private static extern uint waveOutOpen(out IntPtr device, uint id, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutWrite(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutPause(IntPtr device);
    [DllImport("winmm.dll")] private static extern uint waveOutRestart(IntPtr device);
    [DllImport("winmm.dll")] private static extern uint waveOutSetVolume(IntPtr device, uint volume);
    [DllImport("winmm.dll")] private static extern uint waveOutReset(IntPtr device);
    [DllImport("winmm.dll")] private static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern uint waveOutClose(IntPtr device);
}

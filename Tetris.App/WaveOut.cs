using System.Runtime.InteropServices;

namespace Tetris.App;

/// <summary>声明 Windows PCM 输出接口。结构体字段顺序与对齐须与原生接口一致，驱动归还缓冲区前不得释放其内存。</summary>
internal static class WaveOut
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    internal struct WaveFormat
    {
        public ushort Tag, Channels;
        public uint SamplesPerSecond, BytesPerSecond;
        public ushort BlockAlign, BitsPerSample, ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WaveHeader
    {
        public IntPtr Data;
        public uint Length, Recorded;
        public UIntPtr User;
        public uint Flags, Loops;
        public IntPtr Next;
        public UIntPtr Reserved;
    }

    [DllImport("winmm.dll")] internal static extern uint waveOutOpen(out IntPtr device, uint id, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] internal static extern uint waveOutPrepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] internal static extern uint waveOutWrite(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] internal static extern uint waveOutPause(IntPtr device);
    [DllImport("winmm.dll")] internal static extern uint waveOutRestart(IntPtr device);
    [DllImport("winmm.dll")] internal static extern uint waveOutSetVolume(IntPtr device, uint volume);
    [DllImport("winmm.dll")] internal static extern uint waveOutReset(IntPtr device);
    [DllImport("winmm.dll")] internal static extern uint waveOutUnprepareHeader(IntPtr device, IntPtr header, uint size);
    [DllImport("winmm.dll")] internal static extern uint waveOutClose(IntPtr device);
}

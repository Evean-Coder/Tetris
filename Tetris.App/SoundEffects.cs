using System.Runtime.InteropServices;
using static Tetris.App.WaveOut;
using Tetris.Core;

namespace Tetris.App;

internal enum Cue
{
    Select, Confirm, Start, Shift, Rotate, SoftDrop, HardDrop, Land, CpuLand, Blocked,
    Single, Double, Triple, Four, Attack, LevelUp, Pause, Resume, End
}

// 界面只提交事件。音频线程把不同事件叠在同一条 PCM 流中，不打断仍在衰减的声音。
internal sealed class SoundEffects : IDisposable
{
    private sealed class Voice(short[] samples, int delay)
    {
        public readonly short[] Samples = samples;
        public int Position = -delay;
    }

    private readonly List<Voice> voices = new(32);
    private readonly AutoResetEvent wake = new(false);
    private readonly Thread worker;
    private volatile bool stopping, failed;
    private bool enabled = true;
    private long nextCpuLand;
    public bool Enabled => enabled && !failed && !stopping;

    public SoundEffects()
    {
        worker = new Thread(Output) { IsBackground = true, Name = "Game audio" };
        worker.Start();
    }

    public void Toggle()
    {
        enabled = !enabled;
        if (Enabled) Play(Cue.Confirm);
        else lock (voices) voices.Clear();
    }

    public void Movement(Move move, bool repeating)
    {
        if (move == Move.Drop) return;
        Play(move switch
        {
            Move.Rotate => Cue.Rotate,
            Move.Down => Cue.SoftDrop,
            _ => Cue.Shift
        }, repeating);
    }

    public void Clear(int before, int after, bool attack)
    {
        // 留出冲击音的起音时间，再依次引入旋律、攻击低鼓和升级和弦。
        var cue = (after - before) switch
        {
            1 => Cue.Single, 2 => Cue.Double, 3 => Cue.Triple, _ => Cue.Four
        };
        Play(cue, delayMs: 42);
        if (attack) Play(Cue.Attack, delayMs: 105);
        if (after / 10 > before / 10) Play(Cue.LevelUp, delayMs: 255);
    }

    public void Play(Cue cue, bool repeating = false, int delayMs = 0)
    {
        if (!Enabled) return;
        // 只给高速观战的电脑落地限频，玩家按键无共享冷却时间。
        if (cue == Cue.CpuLand)
        {
            long now = Environment.TickCount64;
            if (now < nextCpuLand) return;
            nextCpuLand = now + 140;
        }
        var samples = SoundBank.Get(cue, repeating);
        lock (voices)
        {
            if (voices.Count == 32) voices.RemoveAt(0);
            voices.Add(new Voice(samples, delayMs * SoundBank.Rate / 1000));
        }
        wake.Set();
    }

    // 约 10 毫秒一块。用整数累加，再平滑限制叠加峰值，避免削波失真。
    private bool Mix(short[] output, int[] sum)
    {
        Array.Clear(sum);
        lock (voices)
        {
            if (voices.Count == 0) return false;
            for (int v = voices.Count - 1; v >= 0; v--)
            {
                var voice = voices[v];
                for (int i = 0; i < sum.Length && voice.Position < voice.Samples.Length; i++, voice.Position++)
                    if (voice.Position >= 0) sum[i] += voice.Samples[voice.Position];
                if (voice.Position >= voice.Samples.Length) voices.RemoveAt(v);
            }
        }
        for (int i = 0; i < sum.Length; i++)
            output[i] = (short)(sum[i] / (1 + Math.Abs(sum[i]) / 32000.0));
        return true;
    }

    private static void Check(uint status)
    {
        if (status != 0) throw new ExternalException("waveOut", (int)status);
    }

    private void Output()
    {
        const int frames = 220, bytes = frames * 2;
        var output = new short[frames];
        var sum = new int[frames];
        var headers = new IntPtr[3];
        uint size = (uint)Marshal.SizeOf<WaveHeader>();
        int prepared = 0;
        IntPtr device = IntPtr.Zero;
        try
        {
            var format = new WaveFormat { Tag = 1, Channels = 1, SamplesPerSecond = SoundBank.Rate,
                BytesPerSecond = SoundBank.Rate * 2, BlockAlign = 2, BitsPerSample = 16 };
            // CALLBACK_EVENT 在缓冲区归还时唤醒线程；没有声音时不轮询。
            Check(waveOutOpen(out device, uint.MaxValue, ref format,
                wake.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000));
            for (int i = 0; i < headers.Length; i++)
            {
                var pointer = headers[i] = Marshal.AllocHGlobal((int)size + bytes);
                Marshal.StructureToPtr(new WaveHeader { Data = pointer + (int)size, Length = bytes }, pointer, false);
                Check(waveOutPrepareHeader(device, pointer, size));
                prepared++;
            }
            int next = 0;
            while (!stopping)
            {
                var pointer = headers[next];
                // WHDR_INQUEUE 表示驱动仍在使用这块内存，不能覆盖。
                if ((Marshal.PtrToStructure<WaveHeader>(pointer).Flags & 16) != 0 || !Mix(output, sum))
                {
                    wake.WaitOne();
                    continue;
                }
                Marshal.Copy(output, 0, pointer + (int)size, frames);
                Check(waveOutWrite(device, pointer, size));
                next = (next + 1) % headers.Length;
            }
        }
        catch (Exception ex) when (ex is ExternalException or DllNotFoundException or EntryPointNotFoundException)
        {
            failed = true;
        }
        finally
        {
            if (device != IntPtr.Zero)
            {
                waveOutReset(device);
                for (int i = 0; i < prepared; i++) waveOutUnprepareHeader(device, headers[i], size);
                waveOutClose(device);
            }
            foreach (var pointer in headers) Marshal.FreeHGlobal(pointer);
        }
    }

    public void Dispose()
    {
        if (stopping) return;
        stopping = true;
        wake.Set();
        worker.Join();
        wake.Dispose();
    }
}

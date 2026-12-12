using System.Media;

namespace Tetris.App;

// 按需合成并缓存事件音效，声音播放失败时关闭音效以保持游戏可用。

internal enum Cue
{
    Select, Confirm, Start, Shift, Rotate, SoftDrop, HardDrop, Land,
    Single, Double, Triple, Four, Pause, Resume, End
}

internal sealed class SoundEffects : IDisposable
{
    // 同一落块可能同时消行、攻击和升级。将其合成为一段，避免 SoundPlayer 互相打断。
    private readonly record struct Clip(Cue Cue, bool Attack, bool LevelUp);
    private readonly Dictionary<Clip, SoundPlayer> clips = new();
    private long quietUntil, nextRepeat;
    private int priority;
    public bool Enabled { get; private set; } = true;

    public void Toggle()
    {
        Enabled = !Enabled;
        quietUntil = nextRepeat = 0;
        if (Enabled) Play(Cue.Confirm);
        else foreach (var clip in clips.Values) clip.Stop();
    }

    public void Movement(Tetris.Core.Move move)
    {
        if (move == Tetris.Core.Move.Drop) return;
        Play(move switch
        {
            Tetris.Core.Move.Rotate => Cue.Rotate,
            Tetris.Core.Move.Down => Cue.SoftDrop,
            _ => Cue.Shift
        });
    }

    public void Clear(int before, int after, bool attack)
    {
        var cue = (after - before) switch
        {
            1 => Cue.Single, 2 => Cue.Double, 3 => Cue.Triple, _ => Cue.Four
        };
        Play(cue, attack, after / 10 > before / 10);
    }

    public void Play(Cue cue, bool attack = false, bool levelUp = false)
    {
        if (!Enabled) return;
        long now = Environment.TickCount64;
        // 按住方向键时限制提示频率。普通操作不能截断消行和升级旋律。
        bool repeat = cue is Cue.Shift or Cue.SoftDrop or Cue.Select;
        int rank = cue switch
        {
            Cue.Pause or Cue.Resume or Cue.End or Cue.Start or Cue.Confirm => 5,
            Cue.Single or Cue.Double or Cue.Triple or Cue.Four => levelUp ? 4 : 3,
            Cue.Land or Cue.HardDrop => 2,
            _ => 1
        };
        if ((repeat && now < nextRepeat) || (rank < priority && now < quietUntil)) return;
        try
        {
            var key = new Clip(cue, attack, levelUp);
            if (!clips.TryGetValue(key, out var clip))
            {
                clips[key] = clip = new SoundPlayer(Synthesize(key));
                clip.Load();
            }
            clip.Play();
            priority = rank;
            quietUntil = now + (clip.Stream!.Length - 44) * 1000 / 44100;
            if (repeat) nextRepeat = now + 85;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            Enabled = false;
        }
    }

    // 每组参数依次为音高序列、单音毫秒数和振幅。频繁的移动音更短、更轻。
    private static MemoryStream Synthesize(Clip key)
    {
        (int[] notes, int milliseconds, int volume) = key.Cue switch
        {
            Cue.Select => (new[] { 660 }, 35, 2600),
            Cue.Confirm => (new[] { 523, 784 }, 42, 3600),
            Cue.Start => (new[] { 392, 523, 784 }, 57, 4100),
            Cue.Shift => (new[] { 330 }, 26, 2000),
            Cue.Rotate => (new[] { 494, 740 }, 32, 3000),
            Cue.SoftDrop => (new[] { 247, 196 }, 19, 1900),
            Cue.HardDrop => (new[] { 392, 247, 147, 82 }, 24, 4600),
            Cue.Land => (new[] { 165, 110 }, 38, 3700),
            Cue.Single => (new[] { 659, 988 }, 65, 4200),
            Cue.Double => (new[] { 523, 659, 1047 }, 63, 4300),
            Cue.Triple => (new[] { 523, 659, 784, 1175 }, 60, 4400),
            Cue.Four => (new[] { 523, 659, 784, 1047, 1319, 1568 }, 58, 4500),
            Cue.Pause => (new[] { 659, 440 }, 72, 3600),
            Cue.Resume => (new[] { 440, 659 }, 72, 3600),
            _ => (new[] { 440, 370, 294, 220 }, 110, 4400)
        };
        if (key.Attack) notes = [.. notes, 196, 98];
        if (key.LevelUp) notes = [.. notes, 784, 988, 1175, 1568];
        const int rate = 22050;
        int samples = rate * milliseconds / 1000;
        int bytes = notes.Length * samples * 2;
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, true);
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        foreach (int frequency in notes)
            for (int i = 0; i < samples; i++)
            {
                double phase = 2 * Math.PI * frequency * i / rate;
                double envelope = Math.Min(1, i / 50.0) * (1 - (double)i / samples);
                writer.Write((short)(volume * envelope * (Math.Sin(phase) + .23 * Math.Sin(2 * phase))));
            }
        stream.Position = 0;
        return stream;
    }

    // 释放所有缓存播放器，使关闭窗口后不再持有音频资源。
    public void Dispose()
    {
        foreach (var clip in clips.Values)
        {
            var stream = clip.Stream;
            clip.Dispose();
            stream?.Dispose();
        }
        clips.Clear();
    }
}

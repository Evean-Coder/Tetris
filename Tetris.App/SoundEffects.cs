using System.Media;

namespace Tetris.App;

// 按需合成并缓存事件音效，声音播放失败时关闭音效以保持游戏可用。

internal enum Cue { Select, Start, Drop, Clear, End }

internal sealed class SoundEffects : IDisposable
{
    private readonly Dictionary<Cue, SoundPlayer> clips = new();
    public bool Enabled { get; private set; } = true;

    // 切换音效开关，关闭时同时停止已播放的提示音。
    public void Toggle()
    {
        Enabled = !Enabled;
        if (Enabled) Play(Cue.Select);
        else foreach (var clip in clips.Values) clip.Stop();
    }

    // 首次使用时生成音频，后续复用缓存，声音异常时只关闭音效功能。
    public void Play(Cue cue)
    {
        if (!Enabled) return;
        try
        {
            if (!clips.TryGetValue(cue, out var clip))
            {
                int[] tones = cue switch
                {
                    Cue.Start => [392, 523, 784],
                    Cue.Drop => [150, 95],
                    Cue.Clear => [659, 784, 988, 1319],
                    Cue.End => [440, 370, 294, 220],
                    _ => [660]
                };
                clips[cue] = clip = new SoundPlayer(Synthesize(tones, cue == Cue.Drop ? 30 : 72));
                clip.Load();
            }
            clip.Play();
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            Enabled = false;
        }
    }

    // 合成短促的双谐波提示音，首尾淡入淡出，避免播放时产生爆音。
    private static MemoryStream Synthesize(int[] notes, int milliseconds)
    {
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
                writer.Write((short)(4600 * envelope * (Math.Sin(phase) + .23 * Math.Sin(2 * phase))));
            }
        stream.Position = 0;
        return stream;
    }

    // 释放所有缓存播放器，使关闭窗口后不再持有音频资源。
    public void Dispose()
    {
        foreach (var clip in clips.Values) clip.Dispose();
    }
}

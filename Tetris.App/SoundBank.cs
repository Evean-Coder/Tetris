namespace Tetris.App;

/// <summary>缓存内嵌单声道音效及其连按版本，避免每次输入都读取和解码资源。</summary>
internal static class SoundBank
{
    /// <summary>每秒采样数。素材与输出设备的采样率需要一致。</summary>
    public const int Rate = 22050;
    private static readonly Dictionary<Cue, short[]> Clips = Enum.GetValues<Cue>().ToDictionary(c => c, Load);
    private static readonly Dictionary<Cue, short[]> Repeats = Clips.ToDictionary(
        pair => pair.Key, pair => Array.ConvertAll(pair.Value, sample => (short)(sample * .48)));

    /// <summary>返回共享的 PCM 样本。调用方只读访问，播放进度由每个声部单独保存。</summary>
    public static short[] Get(Cue cue, bool repeating) => (repeating ? Repeats : Clips)[cue];

    // 素材统一导出为标准 44 字节头、16 位 PCM。单个文件损坏时仅跳过该音效。
    private static short[] Load(Cue cue)
    {
        using var stream = typeof(SoundBank).Assembly.GetManifestResourceStream($"Tetris.App.Sfx.{cue}.wav");
        if (stream == null || stream.Length <= 44 || stream.Length > 44 + Rate * 4) return [];
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt32() != 0x46464952 || reader.ReadUInt32() != stream.Length - 8 ||
            reader.ReadUInt32() != 0x45564157 || reader.ReadUInt32() != 0x20746D66 ||
            reader.ReadInt32() != 16 || reader.ReadUInt16() != 1 || reader.ReadUInt16() != 1 ||
            reader.ReadInt32() != Rate || reader.ReadInt32() != Rate * 2 ||
            reader.ReadUInt16() != 2 || reader.ReadUInt16() != 16 ||
            reader.ReadUInt32() != 0x61746164) return [];
        int bytes = reader.ReadInt32();
        if (bytes != stream.Length - 44 || bytes % 2 != 0) return [];
        var samples = new short[bytes / 2];
        Buffer.BlockCopy(reader.ReadBytes(bytes), 0, samples, 0, bytes);
        return samples;
    }
}

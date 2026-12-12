namespace Tetris.App;

// 所有音效来自内嵌的单声道 WAV，切换场景或移动安装目录时不依赖外部路径。
internal static class SoundBank
{
    public const int Rate = 22050;
    private static readonly Dictionary<Cue, short[]> Clips = Enum.GetValues<Cue>().ToDictionary(c => c, Load);
    private static readonly Dictionary<Cue, short[]> Repeats = Clips.ToDictionary(
        pair => pair.Key, pair => Array.ConvertAll(pair.Value, sample => (short)(sample * .48)));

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

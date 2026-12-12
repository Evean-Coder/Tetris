namespace Tetris.App;

// 预先合成音色，运行中只复用采样。音高单位为 Hz，时长单位为毫秒。
internal static class SoundBank
{
    public const int Rate = 22050;
    private static readonly Dictionary<Cue, short[]> Clips = Enum.GetValues<Cue>().ToDictionary(c => c, Create);
    private static readonly Dictionary<Cue, short[]> Repeats = Clips.ToDictionary(
        pair => pair.Key, pair => Array.ConvertAll(pair.Value, sample => (short)(sample * .48)));

    public static short[] Get(Cue cue, bool repeating) => (repeating ? Repeats : Clips)[cue];

    private static short[] Create(Cue cue)
    {
        var mix = new double[Rate];
        int length = 0;
        var random = new Random(73 + (int)cue);

        // 基音从 start 滑到 end。低通噪声只出现在敲击前段，尾音淡出至零。
        void Layer(int offset, int duration, double start, double end, double gain, double texture = 0)
        {
            int first = offset * Rate / 1000, count = duration * Rate / 1000;
            length = Math.Max(length, first + count);
            double phase = 0, noise = 0;
            for (int i = 0; i < count; i++)
            {
                double t = i / (double)Rate, progress = i / (double)(count - 1);
                double hz = end + (start - end) * Math.Exp(-6 * progress);
                phase += Math.Tau * hz / Rate;
                double envelope = Math.Min(1, t / .003) * Math.Exp(-3.8 * progress)
                    * Math.Min(1, (count - 1 - i) / (.008 * Rate));
                noise += .28 * (random.NextDouble() * 2 - 1 - noise);
                double body = Math.Sin(phase) + .12 * Math.Sin(phase * 2);
                mix[first+i] += gain * envelope * (body + texture * noise * Math.Exp(-55 * t));
            }
        }

        void Chime(int step, double gain, params int[] notes)
        {
            for (int i = 0; i < notes.Length; i++)
                Layer(i * step, 185, notes[i], notes[i], gain);
        }

        switch (cue)
        {
            case Cue.Select: Layer(0, 65, 360, 277, .10); break;
            case Cue.Confirm: Chime(45, .12, 262, 392); break;
            case Cue.Start: Chime(65, .14, 196, 294, 392); break;
            case Cue.Shift: Layer(0, 54, 310, 185, .12, .65); break;
            case Cue.Rotate:
                Layer(0, 92, 185, 349, .14, .25);
                Layer(32, 96, 392, 370, .08);
                break;
            case Cue.SoftDrop: Layer(0, 58, 210, 117, .105, .45); break;
            case Cue.Blocked: Layer(0, 75, 154, 122, .12, 1.1); break;
            case Cue.HardDrop:
                // 下坠风声、低鼓和短木击分层，补一个稍迟的回弹，笔记本扬声器也有中频落点。
                Layer(0, 62, 420, 135, .105, 1.2);
                Layer(29, 248, 215, 72, .44, .24);
                Layer(30, 95, 365, 174, .24, 1.1);
                Layer(82, 130, 165, 103, .115);
                break;
            case Cue.Land:
            case Cue.CpuLand:
                double gain = cue == Cue.Land ? .27 : .09;
                Layer(0, 165, 182, 91, gain, .35);
                Layer(5, 78, 294, 180, gain * .65, .65);
                break;
            case Cue.Single: Chime(60, .16, 294, 392); break;
            case Cue.Double: Chime(57, .16, 262, 330, 440); break;
            case Cue.Triple: Chime(55, .16, 247, 330, 392, 494); break;
            case Cue.Four: Chime(48, .17, 196, 262, 330, 392, 494, 587); break;
            case Cue.Attack:
                Layer(0, 190, 155, 68, .28, .6);
                Layer(49, 128, 230, 120, .16, .8);
                break;
            case Cue.LevelUp: Chime(78, .15, 294, 370, 440, 587); break;
            case Cue.Pause: Chime(81, .13, 349, 233); break;
            case Cue.Resume: Chime(81, .13, 233, 349); break;
            case Cue.End: Chime(136, .16, 330, 277, 220, 147); break;
        }
        // 两级低通衰减噪声尖峰，所有音色在缓存前统一处理。
        var samples = new short[length];
        double a = 0, b = 0;
        for (int i = 0; i < length; i++)
        {
            a += .4 * (mix[i] - a);
            b += .4 * (a - b);
            samples[i] = (short)(Math.Clamp(b, -1, 1) * 32767);
        }
        return samples;
    }
}

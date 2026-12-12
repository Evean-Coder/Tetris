using System.Xml;
using System.Xml.Linq;

namespace Tetris.Core;

// 读取和保存本地 XML 高分，文件异常通过返回提示交给界面展示。

// 每种对战模式各有一对不可变记录，保存快照时不会与当前游戏共享可变数组。
public readonly record struct ScorePair(long Left, long Right)
{
    public ScorePair Merge(ScorePair other) => new(Math.Max(Left, other.Left), Math.Max(Right, other.Right));
}

public readonly record struct HighScores(long Manual, long Auto, long Solo = 0, long Lan = 0,
    ScorePair Local = default, ScorePair VersusAI = default, ScorePair Spectate = default)
{
    // Manual 和 Auto 仅用于保留旧版汇总，棋盘只读取对应模式和席位。
    public long Best(GameMode mode, int side) => (mode, side) switch
    {
        (GameMode.Solo, 0) => Solo,
        (GameMode.Lan, 0) => Lan,
        (GameMode.Local, 0) => Local.Left,
        (GameMode.Local, 1) => Local.Right,
        (GameMode.VersusAI, 0) => VersusAI.Left,
        (GameMode.VersusAI, 1) => VersusAI.Right,
        (GameMode.Spectate, 0) => Spectate.Left,
        (GameMode.Spectate, 1) => Spectate.Right,
        _ => 0
    };

    // 联机时只记录本机。双人按左右席位区分，交换座位不会交换历史记录。
    public HighScores Record(GameMode mode, int side, long score)
    {
        if (score <= Best(mode, side) || side is not (0 or 1)) return this;
        var pair = side == 0 ? new ScorePair(score, 0) : new ScorePair(0, score);
        var result = mode switch
        {
            GameMode.Solo when side == 0 => this with { Solo = score },
            GameMode.Lan when side == 0 => this with { Lan = score },
            GameMode.Local => this with { Local = Local.Merge(pair) },
            GameMode.VersusAI => this with { VersusAI = VersusAI.Merge(pair) },
            GameMode.Spectate => this with { Spectate = Spectate.Merge(pair) },
            _ => this
        };
        if (result == this) return this;
        return mode == GameMode.Spectate || (mode == GameMode.VersusAI && side == 1)
            ? result with { Auto = Math.Max(Auto, score) }
            : result with { Manual = Math.Max(Manual, score) };
    }

    public HighScores Merge(HighScores other) => new(Math.Max(Manual, other.Manual), Math.Max(Auto, other.Auto),
        Math.Max(Solo, other.Solo), Math.Max(Lan, other.Lan), Local.Merge(other.Local),
        VersusAI.Merge(other.VersusAI), Spectate.Merge(other.Spectate));
}

public sealed class ScoreStore(string path)
{
    public string FilePath { get; } = Path.GetFullPath(path);

    // 优先使用测试用环境变量路径，否则将成绩存到当前用户的本地应用目录。
    public static ScoreStore OpenDefault()
    {
        string? overridePath = Environment.GetEnvironmentVariable("TETRIS_SCORE_PATH");
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new ScoreStore(string.IsNullOrWhiteSpace(overridePath)
            ? Path.Combine(root, "CSharpTetris", "highscore.xml") : overridePath);
    }

    // 缺失存档按零分开始，损坏或无法读取时返回提示，允许继续游戏。
    public (HighScores Scores, string? Warning) Load()
    {
        try
        {
            return (Read(), null);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return (default, null);
        }
        catch (XmlException)
        {
            return (default, "高分文件格式损坏，本局使用内存记录。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (default, "无法读取高分文件，请检查权限或文件占用。");
        }
    }

    // 先写完整临时文件再替换存档，发生异常时返回内存成绩与错误提示。
    public (HighScores Scores, string? Warning) Save(HighScores scores)
    {
        string directory = Path.GetDirectoryName(FilePath)!;
        string temporary = Path.Combine(directory, $".{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(directory);
            // 锁文件避免两个窗口同时替换成绩。保存前合并磁盘纪录。
            using var saveLock = new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            try { scores = scores.Merge(Read()); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or XmlException) { }

            var xml = new XDocument(new XElement("HighScores",
                new XElement("Manual", scores.Manual), new XElement("Auto", scores.Auto),
                new XElement("Solo", scores.Solo), new XElement("Lan", scores.Lan),
                Pair("Local", scores.Local), Pair("VersusAI", scores.VersusAI), Pair("Spectate", scores.Spectate)));

            static XElement Pair(string name, ScorePair pair) => new(name,
                new XElement("Left", pair.Left), new XElement("Right", pair.Right));
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                xml.Save(stream);
                stream.Flush(flushToDisk: true);
            }

            // 只有完整写入的 XML 才替换旧文件。写入失败时旧成绩仍可使用。
            File.Move(temporary, FilePath, overwrite: true);
            return (scores, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (scores, "高分保存失败，本次成绩仍保留在窗口中。");
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // 限制 XML 大小并禁止 DTD，同时检查根节点和非负整数成绩。
    private HighScores Read()
    {
        using var stream = File.OpenRead(FilePath);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            MaxCharactersInDocument = 4096
        });
        var root = XDocument.Load(reader).Root;
        if (root?.Name != "HighScores" ||
            !long.TryParse(root.Element("Manual")?.Value, out long manual) ||
            !long.TryParse(root.Element("Auto")?.Value, out long auto) ||
            manual < 0 || auto < 0)
            throw new XmlException("Invalid high-score data.");

        // 旧版只有汇总值，无法还原席位。缺失的新字段从零开始，已有字段仍需校验。
        static long ReadScore(XElement? element)
        {
            if (element == null) return 0;
            if (long.TryParse(element.Value, out long value) && value >= 0) return value;
            throw new XmlException("Invalid score.");
        }
        ScorePair Pair(string name) => new(ReadScore(root.Element(name)?.Element("Left")),
            ReadScore(root.Element(name)?.Element("Right")));

        return new HighScores(manual, auto, ReadScore(root.Element("Solo")), ReadScore(root.Element("Lan")),
            Pair("Local"), Pair("VersusAI"), Pair("Spectate"));
    }
}

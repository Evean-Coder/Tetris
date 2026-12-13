using Tetris.Core;
using System.Xml;
using System.Xml.Linq;

namespace Tetris.Runtime;

/// <summary>基于 XML 的本地高分存储。文件操作为同步调用，可恢复的读写错误通过 Warning 返回。</summary>
/// <param name="path">目标文件路径，构造时解析为绝对路径。</param>
public sealed class ScoreStore(string path) : IScoreStore
{
    /// <summary>当前实例实际使用的存档绝对路径。</summary>
    public string FilePath { get; } = Path.GetFullPath(path);

    /// <summary>优先读取 TETRIS_SCORE_PATH，未设置时使用当前用户的本地应用数据目录。</summary>
    public static ScoreStore OpenDefault()
    {
        string? overridePath = Environment.GetEnvironmentVariable("TETRIS_SCORE_PATH");
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new ScoreStore(string.IsNullOrWhiteSpace(overridePath)
            ? Path.Combine(root, "CSharpTetris", "highscore.xml") : overridePath);
    }

    /// <summary>读取各模式纪录。文件缺失视为首次启动，格式损坏或无法访问时返回默认成绩和提示。</summary>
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

    /// <summary>在独占锁内合并磁盘纪录，写完同目录临时文件后再替换目标。</summary>
    /// <param name="scores">调用方提交的不可变快照。</param>
    /// <returns>返回可保留的成绩及可选警告。有警告时不能假定本次数据已写入磁盘。</returns>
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
                new XElement("Solo", scores.Solo),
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

        return new HighScores(manual, auto, ReadScore(root.Element("Solo")),
            Pair("Local"), Pair("VersusAI"), Pair("Spectate"));
    }
}

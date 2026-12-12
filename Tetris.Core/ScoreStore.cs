using System.Xml;
using System.Xml.Linq;

namespace Tetris.Core;

// 读取和保存本地 XML 高分，文件异常通过返回提示交给界面展示。

public readonly record struct HighScores(long Manual, long Auto)
{
    // 手动和自动模式分别取最大值，合并时不会用较小成绩覆盖已有记录。
    public HighScores Merge(HighScores other) => new(Math.Max(Manual, other.Manual), Math.Max(Auto, other.Auto));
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
                new XElement("Manual", scores.Manual), new XElement("Auto", scores.Auto)));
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

        return new HighScores(manual, auto);
    }
}

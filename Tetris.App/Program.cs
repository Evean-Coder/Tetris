using Tetris.Runtime;

namespace Tetris.App;

// Windows Forms 程序入口，初始化桌面环境和高分存储后启动主窗口。

internal static class Program
{
    [STAThread]
    // 单线程单元适配桌面组件；路径配置无效时回退到用户本地存档位置。
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        ScoreStore store;
        try { store = ScoreStore.OpenDefault(); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            store = new ScoreStore(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CSharpTetris", "highscore.xml"));
        }
        Application.Run(new GameWindow(store));
    }
}

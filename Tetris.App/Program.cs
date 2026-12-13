using Tetris.Runtime;

namespace Tetris.App;

/// <summary>在桌面主线程创建存储服务并启动消息循环，窗口通过接口接收存储实现。</summary>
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

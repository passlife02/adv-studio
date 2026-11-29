using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace AdvStudio;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            Log(args.Exception);
            MessageBox.Show("启动失败：\n" + args.Exception.Message, "ADV Studio",
                MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
            Shutdown(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex) Log(ex);
        };
        try
        {
            AppState.Initialize();
            base.OnStartup(e);
        }
        catch (Exception ex)
        {
            Log(ex);
            MessageBox.Show("启动失败：\n" + ex.Message, "ADV Studio",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // 屏幕外的 Live2D 渲染器是子进程，主程序关闭时要一起收掉。
        Live2DRenderer.KillAllRenderers();
        base.OnExit(e);
    }

    private static void Log(Exception ex)
    {
        try
        {
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "crash.log"), ex.ToString());
        }
        catch { }
    }
}


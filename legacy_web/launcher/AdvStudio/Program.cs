using System.Diagnostics;
using System.Windows.Forms;

namespace AdvStudioLauncher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        string root = AppContext.BaseDirectory;
        string embedded = Path.Combine(root, "runtime", "python", "pythonw.exe");
        string python = File.Exists(embedded) ? embedded : "pythonw.exe";

        var info = new ProcessStartInfo(python)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
        };
        info.ArgumentList.Add("-m");
        info.ArgumentList.Add("advstudio");
        info.Environment["PYTHONUTF8"] = "1";

        try
        {
            Process.Start(info);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "无法启动 ADV Studio。\n\n" +
                "请确认 runtime\\python\\pythonw.exe 存在，或系统已安装 Python 3.10+。\n\n" +
                ex.Message,
                "ADV Studio",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}

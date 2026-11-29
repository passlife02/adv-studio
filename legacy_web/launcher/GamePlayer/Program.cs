using System.Diagnostics;
using System.Windows.Forms;

namespace GamePlayer;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        string dir = AppContext.BaseDirectory;
        string index = Path.Combine(dir, "index.html");
        if (!File.Exists(index))
        {
            MessageBox.Show("找不到 index.html，请把本程序放在游戏目录中运行。", "ADV Studio",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string? edge = FindEdge();
        try
        {
            if (edge != null)
            {
                var info = new ProcessStartInfo(edge)
                {
                    UseShellExecute = false,
                };
                info.ArgumentList.Add("--app=" + new Uri(index).AbsoluteUri);
                info.ArgumentList.Add("--window-size=1600,900");
                info.ArgumentList.Add("--no-first-run");
                info.ArgumentList.Add("--disable-features=Translate");
                Process.Start(info);
            }
            else
            {
                Process.Start(new ProcessStartInfo(index) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("启动游戏失败：" + ex.Message, "ADV Studio",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string? FindEdge()
    {
        string[] candidates =
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Microsoft", "Edge", "Application", "msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "Edge", "Application", "msedge.exe"),
        };
        foreach (string path in candidates)
        {
            if (File.Exists(path)) return path;
        }
        return null;
    }
}

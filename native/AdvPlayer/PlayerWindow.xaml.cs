using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using AdvCore;

namespace AdvPlayer;

public partial class PlayerWindow : Window
{
    public PlayerWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += (_, _) => Player.FlushState();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var dir = AppContext.BaseDirectory;
        var gamePath = Path.Combine(dir, "game.json");
        if (!File.Exists(gamePath))
        {
            MessageBox.Show("找不到 game.json，请把本程序放在游戏目录中运行。", "ADV Player",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Close();
            return;
        }
        try
        {
            var data = JsonSerializer.Deserialize<GameData>(File.ReadAllText(gamePath), ProjectStore.JsonOptions);
            if (data == null) throw new InvalidOperationException("game.json 为空");
            Title = data.Meta.Title;
            var live2dDir = Path.Combine(dir, "live2d");
            var forceNormal = Environment.GetCommandLineArgs().Any(a => a.Equals("--normal", StringComparison.OrdinalIgnoreCase));
            if (!forceNormal && File.Exists(Path.Combine(live2dDir, "Demo.exe")))
            {
                var window = new Live2DPlayerWindow(data, live2dDir);
                Application.Current.MainWindow = window;
                window.Show();
                Close();
                return;
            }
            Player.Load(data, Path.Combine(dir, "assets"));
            Player.Focus();
        }
        catch (Exception ex)
        {
            MessageBox.Show("载入游戏失败：" + ex.Message, "ADV Player",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Close();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Player.HandleEscape();
            e.Handled = true;
        }
        else if (e.Key == Key.F11)
        {
            WindowStyle = WindowStyle == WindowStyle.None ? WindowStyle.SingleBorderWindow : WindowStyle.None;
            WindowState = WindowStyle == WindowStyle.None ? WindowState.Maximized : WindowState.Normal;
        }
    }
}

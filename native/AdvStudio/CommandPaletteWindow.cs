using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AdvStudio;

public sealed class CommandPaletteWindow : Window
{
    private sealed class Command
    {
        public string Key = "";
        public string Title = "";
        public string Hint = "";
    }

    private readonly MainWindow _main;
    private readonly TextBox _search;
    private readonly ListBox _list;
    private readonly List<Command> _commands = new();

    public CommandPaletteWindow(MainWindow main)
    {
        _main = main;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        Width = 680;
        Height = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Owner = main;

        _commands.AddRange(new[]
        {
            new Command { Key = "dashboard", Title = "工作台", Hint = "Dashboard" },
            new Command { Key = "workspace", Title = "创作台", Hint = "素材 / 剧本 / 构建" },
            new Command { Key = "ai", Title = "AI 编剧", Hint = "生成剧本" },
            new Command { Key = "storyboard", Title = "场景可视化", Hint = "按标签查看分支" },
            new Command { Key = "stage", Title = "舞台站位", Hint = "拖动立绘" },
            new Command { Key = "animation", Title = "帧动画时间轴", Hint = "clip.json / FPS / 循环" },
            new Command { Key = "mcp", Title = "MCP 工具", Hint = "AI 自动调用工具" },
            new Command { Key = "themes", Title = "外观插件", Hint = "主题 / 组件包" },
            new Command { Key = "toolbox", Title = "工具箱", Hint = "JSON / 时间戳 / 颜色 / 编码" },
            new Command { Key = "live2d", Title = "Live2D 预览", Hint = "Cubism 模型 / 全屏舞台" },
        });

        var panel = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF5, 0x0C, 0x13, 0x1D)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(18),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 32,
                ShadowDepth = 0,
                Opacity = 0.55,
                Color = Colors.Black,
            },
        };
        var stack = new StackPanel();
        _search = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            FontSize = 20,
            Height = 52,
            Padding = new Thickness(14, 0, 14, 0),
            Text = "",
            Margin = new Thickness(0, 0, 0, 12),
        };
        _search.TextChanged += (_, _) => Filter();
        _search.KeyDown += Search_KeyDown;
        stack.Children.Add(_search);
        _list = new ListBox { Height = 310, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        _list.MouseDoubleClick += (_, _) => Run();
        stack.Children.Add(_list);
        panel.Child = stack;
        Content = panel;

        Loaded += (_, _) =>
        {
            _search.Focus();
            Filter();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; }
        };
    }

    private void Filter()
    {
        var query = _search.Text.Trim();
        _list.Items.Clear();
        foreach (var command in _commands)
        {
            if (query.Length > 0 &&
                !command.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !command.Hint.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !command.Key.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;
            _list.Items.Add($"{command.Title}    ·    {command.Hint}");
        }
        if (_list.Items.Count > 0) _list.SelectedIndex = 0;
    }

    private void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Run();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && _list.Items.Count > 0)
        {
            _list.SelectedIndex = Math.Min(_list.SelectedIndex + 1, _list.Items.Count - 1);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && _list.Items.Count > 0)
        {
            _list.SelectedIndex = Math.Max(_list.SelectedIndex - 1, 0);
            e.Handled = true;
        }
    }

    private void Run()
    {
        var index = _list.SelectedIndex;
        var query = _search.Text.Trim();
        var matches = _commands.Where(c =>
            query.Length == 0 ||
            c.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            c.Hint.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            c.Key.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        if (index < 0 || index >= matches.Count) return;
        _main.Navigate(matches[index].Key);
        Close();
    }
}

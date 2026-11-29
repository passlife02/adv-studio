using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AdvCore;

namespace AdvPlayer;

public sealed class Live2DPlayerWindow : Window
{
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const long WS_POPUP = 0x80000000L;
    private const long WS_VISIBLE = 0x10000000L;
    private const long WS_EX_TRANSPARENT = 0x00000020L;
    private const long WS_EX_NOACTIVATE = 0x08000000L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const int HWND_BOTTOM = 1;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);

    private sealed class SaveState
    {
        public int Ip { get; set; }
        public Dictionary<string, object?> Flags { get; set; } = new();
        public List<string> History { get; set; } = new();
    }

    private readonly GameData _data;
    private readonly Process? _process;
    private readonly DispatcherTimer _timer;
    private readonly TextBlock _speaker = new();
    private readonly TextBlock _dialog = new();
    private readonly TextBlock _status = new();
    private readonly StackPanel _choices = new();
    private readonly Border _historyPanel;
    private readonly TextBlock _historyText = new();
    private readonly Dictionary<string, object?> _flags = new();
    private readonly List<string> _history = new();
    private readonly string _saveDir;
    private int _ip;
    private int _current;
    private int _attachTries;

    public Live2DPlayerWindow(GameData data, string rendererDir)
    {
        _data = data;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        WindowState = WindowState.Maximized;
        Topmost = true;
        ShowInTaskbar = false;
        Title = data.Meta.Title;
        _saveDir = Path.Combine(AppContext.BaseDirectory, "saves");
        Directory.CreateDirectory(_saveDir);

        var root = new Grid();
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.VerticalAlignment = VerticalAlignment.Top;
        _status.Margin = new Thickness(0, 24, 0, 0);
        _status.Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4));
        _status.FontFamily = new FontFamily("Microsoft YaHei UI");
        root.Children.Add(_status);

        var panel = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x08, 0x0D, 0x14)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(26, 18, 26, 16),
            Width = 980,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 34),
            Cursor = Cursors.Hand,
        };
        var stack = new StackPanel();
        _speaker.FontFamily = new FontFamily("Microsoft YaHei UI");
        _speaker.FontSize = 20;
        _speaker.FontWeight = FontWeights.SemiBold;
        _speaker.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87));
        _speaker.Margin = new Thickness(0, 0, 0, 8);
        stack.Children.Add(_speaker);
        _dialog.FontFamily = new FontFamily("Microsoft YaHei UI");
        _dialog.FontSize = 24;
        _dialog.LineHeight = 38;
        _dialog.TextWrapping = TextWrapping.Wrap;
        _dialog.Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF));
        _dialog.MinHeight = 76;
        stack.Children.Add(_dialog);
        _choices.Margin = new Thickness(0, 10, 0, 0);
        stack.Children.Add(_choices);
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0),
        };
        controls.Children.Add(MakeButton("记录", (_, _) => ShowHistory()));
        controls.Children.Add(MakeButton("存档", (_, _) => Save()));
        controls.Children.Add(MakeButton("读档", (_, _) => Load()));
        controls.Children.Add(MakeButton("关闭 (Esc)", (_, _) => Close()));
        stack.Children.Add(controls);
        panel.Child = stack;
        panel.MouseLeftButtonUp += (_, _) => Advance();
        root.Children.Add(panel);

        var historyBox = new StackPanel();
        historyBox.Children.Add(new TextBlock
        {
            Text = "对话记录",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Margin = new Thickness(0, 0, 0, 12),
        });
        _historyText.FontFamily = new FontFamily("Microsoft YaHei UI");
        _historyText.FontSize = 20;
        _historyText.LineHeight = 32;
        _historyText.TextWrapping = TextWrapping.Wrap;
        _historyText.Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA));
        var scroll = new ScrollViewer { Height = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _historyText };
        historyBox.Children.Add(scroll);
        var closeHistory = MakeButton("关闭记录", (_, _) => _historyPanel.Visibility = Visibility.Collapsed);
        closeHistory.HorizontalAlignment = HorizontalAlignment.Right;
        historyBox.Children.Add(closeHistory);
        _historyPanel = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x0C, 0x13, 0x1D)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(26),
            Width = 980,
            MaxHeight = 620,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = historyBox,
        };
        root.Children.Add(_historyPanel);

        Content = root;
        _ip = data.Labels.TryGetValue("start", out var start) ? start : 0;
        ShowNext();
        _process = StartRenderer(rendererDir);
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _timer.Tick += (_, _) => AttachRendererWindow();
        _timer.Start();
        Loaded += (_, _) => { Activate(); Keyboard.Focus(this); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key is Key.Space or Key.Enter) Advance();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            try { if (_process is { HasExited: false }) _process.Kill(true); } catch { }
        };
    }

    private static Button MakeButton(string text, RoutedEventHandler handler)
    {
        var button = new Button
        {
            Content = text,
            Margin = new Thickness(8, 0, 0, 0),
            Padding = new Thickness(16, 8, 16, 8),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x24, 0x33)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            Cursor = Cursors.Hand,
        };
        button.Click += handler;
        return button;
    }

    private void ShowNext()
    {
        _choices.Children.Clear();
        while (_ip >= 0 && _ip < _data.Nodes.Count)
        {
            _current = _ip;
            var node = _data.Nodes[_ip++];
            switch (node.T)
            {
                case "say":
                    _speaker.Text = node.Who ?? "";
                    _dialog.Text = node.Text ?? "";
                    _history.Add(string.IsNullOrWhiteSpace(node.Who) ? node.Text ?? "" : $"{node.Who}：{node.Text}");
                    Status();
                    return;
                case "choice":
                    _speaker.Text = "";
                    _dialog.Text = "选择：";
                    foreach (var option in node.Options)
                    {
                        var target = option.Target;
                        var button = MakeButton(option.Text, (_, _) =>
                        {
                            _ip = target;
                            ShowNext();
                        });
                        button.HorizontalAlignment = HorizontalAlignment.Left;
                        button.Foreground = Brushes.White;
                        button.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x24, 0x33));
                        button.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 255, 255, 255));
                        button.FontSize = 20;
                        button.Height = 46;
                        _choices.Children.Add(button);
                    }
                    Status();
                    return;
                case "jump":
                    _ip = node.Target;
                    break;
                case "if":
                    if (node.Cond != null && !Evaluate(node.Cond)) _ip = node.Target;
                    break;
                case "set":
                    ApplySet(node);
                    break;
                case "pause":
                    _speaker.Text = "";
                    _dialog.Text = "……";
                    Status();
                    return;
                case "end":
                    _speaker.Text = "";
                    _dialog.Text = "— 结束 —";
                    _status.Text = "Live2D 原生渲染 · END";
                    return;
            }
        }
    }

    private void Status()
    {
        _status.Text = $"Live2D 原生渲染 · {_history.Count} 句 · 点击推进";
    }

    private void Advance()
    {
        if (_choices.Children.Count > 0) return;
        if (_dialog.Text == "— 结束 —") return;
        ShowNext();
    }

    private void ShowHistory()
    {
        _historyText.Text = _history.Count == 0 ? "还没有对话。" : string.Join("\n\n", _history.TakeLast(80));
        _historyPanel.Visibility = Visibility.Visible;
    }

    private void Save()
    {
        var state = new SaveState
        {
            Ip = _current,
            Flags = new Dictionary<string, object?>(_flags),
            History = new List<string>(_history),
        };
        File.WriteAllText(Path.Combine(_saveDir, "live2d.json"),
            JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        _status.Text = "已存档 · saves/live2d.json";
    }

    private void Load()
    {
        var path = Path.Combine(_saveDir, "live2d.json");
        if (!File.Exists(path))
        {
            _status.Text = "还没有 Live2D 存档";
            return;
        }
        var state = JsonSerializer.Deserialize<SaveState>(File.ReadAllText(path));
        if (state == null) return;
        _flags.Clear();
        foreach (var (key, value) in state.Flags) _flags[key] = value;
        _history.Clear();
        _history.AddRange(state.History);
        _ip = Math.Clamp(state.Ip, 0, Math.Max(0, _data.Nodes.Count - 1));
        ShowNext();
        _status.Text = "已读档";
    }

    private void ApplySet(GameNode node)
    {
        if (node.Var == null) return;
        var current = _flags.GetValueOrDefault(node.Var);
        var value = Unwrap(node.Value);
        _flags[node.Var] = node.Op switch
        {
            "+=" => Number(current) + Number(value),
            "-=" => Number(current) - Number(value),
            _ => value,
        };
    }

    private static double Number(object? value) => Unwrap(value) switch
    {
        double d => d,
        int i => i,
        float f => f,
        string s when double.TryParse(s, out var d) => d,
        _ => 0,
    };

    private static object? Unwrap(object? value)
    {
        if (value is not JsonElement element) return value;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    private bool Evaluate(AdvCore.Condition condition)
    {
        var left = Unwrap(_flags.GetValueOrDefault(condition.Var));
        var right = Unwrap(condition.Value);
        return condition.Op switch
        {
            "==" => EqualsValue(left, right),
            "!=" => !EqualsValue(left, right),
            ">" => Number(left) > Number(right),
            "<" => Number(left) < Number(right),
            ">=" => Number(left) >= Number(right),
            "<=" => Number(left) <= Number(right),
            _ => false,
        };
    }

    private static bool EqualsValue(object? a, object? b)
    {
        a = Unwrap(a);
        b = Unwrap(b);
        if (a == null || b == null) return a == b;
        if (a is string || b is string) return string.Equals(a.ToString(), b.ToString(), StringComparison.Ordinal);
        return Math.Abs(Number(a) - Number(b)) < 0.0001;
    }

    private Process? StartRenderer(string rendererDir)
    {
        var exe = Path.Combine(rendererDir, "Demo.exe");
        if (!File.Exists(exe))
        {
            _status.Text = "找不到 live2d/Demo.exe";
            return null;
        }
        try
        {
            return Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = rendererDir,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _status.Text = "Live2D 启动失败：" + ex.Message;
            return null;
        }
    }

    private void AttachRendererWindow()
    {
        if (_process == null) return;
        _process.Refresh();
        if (_process.HasExited)
        {
            _status.Text = "Live2D 渲染器已退出，文字剧情继续";
            _timer.Stop();
            return;
        }
        if (++_attachTries > 80) { _status.Text = "Live2D 窗口未就绪，文字剧情继续"; _timer.Stop(); return; }
        var hwnd = _process.MainWindowHandle;
        if (hwnd == IntPtr.Zero) return;
        var style = (long)GetWindowLong(hwnd, GWL_STYLE);
        style &= ~0x00C00000L;
        style |= WS_POPUP | WS_VISIBLE;
        SetWindowLong(hwnd, GWL_STYLE, (int)style);
        var exStyle = (long)GetWindowLong(hwnd, GWL_EXSTYLE);
        exStyle |= WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        SetWindowLong(hwnd, GWL_EXSTYLE, (int)exStyle);
        var area = SystemParameters.WorkArea;
        SetWindowPos(hwnd, (IntPtr)HWND_BOTTOM, (int)area.Left, (int)area.Top,
            (int)area.Width, (int)area.Height, SWP_SHOWWINDOW | SWP_NOACTIVATE);
        SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        _timer.Stop();
    }
}

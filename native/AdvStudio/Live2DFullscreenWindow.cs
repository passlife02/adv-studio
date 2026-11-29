using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace AdvStudio;

/// <summary>
/// 全屏 Live2D 舞台：复用页面里的共享帧，再叠一层对话 UI。
/// 用来验证“Live2D + 对白 + 点击推进”的游戏表现，不启动第二个渲染进程。
/// </summary>
public sealed class Live2DFullscreenWindow : Window
{
    private readonly Live2DRenderer _renderer;
    private readonly List<(string Who, string Text)> _lines = new();
    private readonly TextBlock _speaker;
    private readonly TextBlock _dialog;
    private readonly TextBlock _counter;
    private readonly TextBlock _fps;
    private readonly TextBlock _status;
    private readonly DispatcherTimer _timer;
    private int _index;

    public Live2DFullscreenWindow(Live2DRenderer renderer)
    {
        _renderer = renderer;
        WindowStyle = WindowStyle.None;
        WindowState = WindowState.Maximized;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(0x05, 0x07, 0x0D));
        ShowInTaskbar = true;

        LoadLines();

        var root = new Grid();
        root.Children.Add(BuildBackdrop());

        var stage = new Grid { Margin = new Thickness(0) };
        var viewbox = new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 0) };
        var canvas = new Grid { Width = 960, Height = 960 };
        var floor = new System.Windows.Shapes.Ellipse
        {
            Width = 620,
            Height = 130,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 34),
            IsHitTestVisible = false,
            Fill = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(120, 0, 0, 0), 0),
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
                },
            },
        };
        canvas.Children.Add(floor);
        var image = new Image
        {
            Source = renderer.Bitmap,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
        };
        canvas.Children.Add(image);
        viewbox.Child = canvas;
        stage.Children.Add(viewbox);
        root.Children.Add(stage);

        // ---- top bar ----
        var top = new Grid { Margin = new Thickness(28, 22, 28, 0), VerticalAlignment = VerticalAlignment.Top };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(Ui.Badge("LIVE2D STAGE", "Brand2Brush"));
        var name = new TextBlock
        {
            Text = "  " + renderer.Model,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.FromArgb(200, 238, 241, 255)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.Children.Add(name);
        var statusWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        statusWrap.Children.Add(title);
        _status = new TextBlock
        {
            Text = "ESC 退出",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromArgb(160, 142, 155, 196)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(14, 0, 0, 0),
        };
        statusWrap.Children.Add(_status);
        top.Children.Add(statusWrap);

        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        _fps = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromArgb(180, 142, 155, 196)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 14, 0),
            Text = "…",
        };
        right.Children.Add(_fps);
        var close = new Button
        {
            Content = "✕",
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 13,
            Width = 34,
            Height = 34,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromArgb(210, 238, 241, 255)),
            Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)),
            BorderThickness = new Thickness(1),
        };
        close.Click += (_, _) => Close();
        right.Children.Add(close);
        Grid.SetColumn(right, 1);
        top.Children.Add(right);
        root.Children.Add(top);

        // ---- dialogue ----
        var dialogPanel = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x08, 0x0D, 0x14)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(30, 20, 30, 18),
            Width = 1000,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 34),
            Cursor = Cursors.Hand,
        };
        var dialogStack = new StackPanel();
        var speakerRow = new Grid();
        speakerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        speakerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _speaker = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 19,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87)),
        };
        speakerRow.Children.Add(_speaker);
        _counter = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromArgb(160, 142, 155, 196)),
        };
        Grid.SetColumn(_counter, 1);
        speakerRow.Children.Add(_counter);
        dialogStack.Children.Add(speakerRow);
        _dialog = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 23,
            LineHeight = 36,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            MinHeight = 72,
            Margin = new Thickness(0, 8, 0, 0),
        };
        dialogStack.Children.Add(_dialog);
        var footer = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var hint = new TextBlock
        {
            Text = "点击画面 / 空格：下一句",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromArgb(130, 142, 155, 196)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        footer.Children.Add(hint);
        var next = new Button
        {
            Content = "下一句 ›",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 13,
            Padding = new Thickness(16, 7, 16, 7),
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Background = new SolidColorBrush(Color.FromRgb(0x7C, 0x5C, 0xFF)),
            BorderThickness = new Thickness(0),
        };
        next.Click += (_, _) => Advance();
        Grid.SetColumn(next, 1);
        footer.Children.Add(next);
        dialogStack.Children.Add(footer);
        dialogPanel.Child = dialogStack;
        dialogPanel.MouseLeftButtonUp += (_, e) => { Advance(); e.Handled = true; };
        root.Children.Add(dialogPanel);

        Content = root;

        // fade in the dialogue
        dialogPanel.Opacity = 0;
        dialogPanel.RenderTransform = new TranslateTransform(0, 18);
        Loaded += (_, _) =>
        {
            dialogPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(420)));
            ((TranslateTransform)dialogPanel.RenderTransform)
                .BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(420))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                });
            Activate();
            Keyboard.Focus(this);
        };
        MouseLeftButtonUp += (_, _) => Advance();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key is Key.Space or Key.Enter or Key.Right) Advance();
        };

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            if (!_renderer.Running)
            {
                _status.Text = "渲染器已停止 · ESC 退出";
                _fps.Text = "";
                return;
            }
            _fps.Text = $"{_renderer.FrameWidth}×{_renderer.FrameHeight} · {_renderer.Fps:0} fps";
        };
        _timer.Start();
        Closed += (_, _) => _timer.Stop();
        ShowLine();
        _fps.Text = $"{_renderer.FrameWidth}×{_renderer.FrameHeight}";
    }

    private static UIElement BuildBackdrop()
    {
        var grid = new Grid();
        var baseBrush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.42),
            GradientOrigin = new Point(0.5, 0.42),
            RadiusX = 0.75,
            RadiusY = 0.75,
        };
        baseBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x12, 0x18, 0x30), 0));
        baseBrush.GradientStops.Add(new GradientStop(Color.FromRgb(0x05, 0x07, 0x0D), 1));
        grid.Children.Add(new System.Windows.Shapes.Rectangle { Fill = baseBrush });

        var glow = new System.Windows.Shapes.Ellipse
        {
            Width = 1000,
            Height = 700,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.35,
            Effect = new BlurEffect { Radius = 90 },
            IsHitTestVisible = false,
        };
        var glowBrush = new RadialGradientBrush();
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(120, 0x7C, 0x5C, 0xFF), 0));
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0x7C, 0x5C, 0xFF), 1));
        glow.Fill = glowBrush;
        grid.Children.Add(glow);

        var floorLight = new System.Windows.Shapes.Rectangle
        {
            Height = 260,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
        };
        var floorBrush = new LinearGradientBrush { StartPoint = new Point(0.5, 1), EndPoint = new Point(0.5, 0) };
        floorBrush.GradientStops.Add(new GradientStop(Color.FromArgb(90, 0x38, 0xBD, 0xF8), 0));
        floorBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0x38, 0xBD, 0xF8), 1));
        floorLight.Fill = floorBrush;
        grid.Children.Add(floorLight);
        return grid;
    }

    private void LoadLines()
    {
        try
        {
            var buildDir = AppState.Current?.BuildDir;
            var path = buildDir == null ? null : Path.Combine(buildDir, "game.json");
            if (path != null && File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("nodes", out var nodes))
                {
                    foreach (var node in nodes.EnumerateArray())
                    {
                        if (!node.TryGetProperty("t", out var kind) || kind.GetString() != "say") continue;
                        var who = node.TryGetProperty("who", out var w) ? w.GetString() ?? "" : "";
                        var text = node.TryGetProperty("text", out var tx) ? tx.GetString() ?? "" : "";
                        if (text.Length > 0) _lines.Add((who, text));
                    }
                }
            }
        }
        catch { }

        if (_lines.Count == 0)
        {
            _lines.Add(("旁白", "这是原生 Cubism 渲染出来的角色，不是 PNG 差分。"));
            _lines.Add(("凛", "共享帧会直接叠进 WPF，所以对话、按钮、主题都能盖在角色上。"));
            _lines.Add(("旁白", "把工程构建一次，这里会自动读取 build-native/game.json 的台词。"));
            _lines.Add(("凛", "按 Esc 回到创作台继续写故事吧。"));
        }
    }

    private void Advance()
    {
        if (_lines.Count == 0) return;
        if (_index >= _lines.Count - 1)
        {
            _dialog.Text = "— 本段结束 —";
            _counter.Text = "";
            return;
        }
        _index++;
        ShowLine();
    }

    private void ShowLine()
    {
        if (_lines.Count == 0) return;
        _index = Math.Clamp(_index, 0, _lines.Count - 1);
        var line = _lines[_index];
        _speaker.Text = string.IsNullOrWhiteSpace(line.Who) ? "" : line.Who;
        _dialog.Text = line.Text;
        _counter.Text = $"{_index + 1} / {_lines.Count}";
    }
}

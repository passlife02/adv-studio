using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AdvStudio;

public sealed class OnboardingWindow : Window
{
    private sealed class Step
    {
        public string Icon = "";
        public string Title = "";
        public string Body = "";
        public string Hint = "";
    }

    private readonly Step[] _steps =
    {
        new()
        {
            Icon = "✦", Title = "欢迎来到 ADV Studio",
            Body = "不用写代码，30 分钟做出自己的视觉小说。\n这一页会介绍 5 个关键区域，之后可以按 Ctrl+Shift+H 再看。",
            Hint = "点「下一步」开始 · 随时可以跳过",
        },
        new()
        {
            Icon = "▦", Title = "工作台：从这里开始",
            Body = "「新建项目」会生成一个能直接运行的空工程。\n「最近项目」可以继续上次的故事。",
            Hint = "建议先新建一个项目，名字随时能改",
        },
        new()
        {
            Icon = "✎", Title = "创作台：素材 + 剧本",
            Body = "左边拖入背景/立绘/音乐；中间写剧情；右边点「构建」。\n流程是：导入素材 → 写台词 → 构建 → 预览 → 导出。",
            Hint = "首次使用可先打开示例工程，照着改",
        },
        new()
        {
            Icon = "⌁", Title = "可视化：场景、舞台、帧动画",
            Body = "「场景」按标签看分支；「舞台」拖动立绘改位置；\n「帧动画」把 PNG 序列合成为呼吸/眨眼等小动作。",
            Hint = "帧动画需要先有 assets/chara/角色/动作/frame_*.png",
        },
        new()
        {
            Icon = "◎", Title = "进阶：AI / MCP / Live2D",
            Body = "AI 编剧可以生成剧本；MCP 可以接生图/配音工具；\nLive2D 页面用于本地原生模型预览。",
            Hint = "发布前请确认素材与 Live2D/Spine 授权",
        },
    };

    private readonly StackPanel _content;
    private readonly TextBlock _stepText;
    private readonly Button _back;
    private readonly Button _next;
    private int _index;

    public OnboardingWindow(Window owner)
    {
        Owner = owner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = new SolidColorBrush(Color.FromArgb(0xC8, 0, 0, 0));
        WindowState = WindowState.Maximized;
        ShowInTaskbar = false;
        Topmost = true;

        var card = new Border
        {
            Width = 860,
            Background = new SolidColorBrush(Color.FromArgb(0xF7, 0x0B, 0x11, 0x19)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(34, 28, 34, 24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var stack = new StackPanel();
        _stepText = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        stack.Children.Add(_stepText);
        _content = new StackPanel { Margin = new Thickness(0, 6, 0, 20) };
        stack.Children.Add(_content);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var skip = MakeButton("跳过", "Ghost", (_, _) => Close());
        _back = MakeButton("上一步", "Ghost", (_, _) => { if (_index > 0) { _index--; Render(); } });
        _next = MakeButton("下一步", "Primary", (_, _) =>
        {
            if (_index >= _steps.Length - 1) { MarkDone(); Close(); return; }
            _index++;
            Render();
        });
        buttons.Children.Add(skip);
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);
        stack.Children.Add(buttons);
        card.Child = stack;
        Content = card;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Right) _next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else if (e.Key == Key.Left && _index > 0) { _index--; Render(); }
        };
        Render();
    }

    protected override void OnClosed(EventArgs e)
    {
        MarkDone();
        base.OnClosed(e);
    }

    private static Button MakeButton(string text, string kind, RoutedEventHandler handler)
    {
        var button = new Button
        {
            Content = text,
            Margin = new Thickness(10, 0, 0, 0),
            Padding = new Thickness(22, 10, 22, 10),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 15,
            Cursor = Cursors.Hand,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Background = kind == "Primary"
                ? new SolidColorBrush(Color.FromRgb(0x7C, 0x5C, 0xFF))
                : new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
        };
        button.Click += handler;
        return button;
    }

    private void Render()
    {
        var step = _steps[_index];
        _stepText.Text = $"{_index + 1} / {_steps.Length}";
        _content.Children.Clear();
        _content.Children.Add(new TextBlock
        {
            Text = step.Icon,
            FontFamily = new FontFamily("Segoe UI Symbol"),
            FontSize = 46,
            Foreground = new SolidColorBrush(Color.FromRgb(0x7C, 0x5C, 0xFF)),
            Margin = new Thickness(0, 0, 0, 6),
        });
        _content.Children.Add(new TextBlock
        {
            Text = step.Title,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 34,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
        });
        _content.Children.Add(new TextBlock
        {
            Text = step.Body,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            LineHeight = 32,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xE6)),
            Margin = new Thickness(0, 12, 0, 10),
        });
        _content.Children.Add(new TextBlock
        {
            Text = "· " + step.Hint,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
        });
        _back.Visibility = _index == 0 ? Visibility.Collapsed : Visibility.Visible;
        _next.Content = _index == _steps.Length - 1 ? "开始创作" : "下一步";
    }

    private static void MarkDone()
    {
        try
        {
            var path = Path.Combine(AppState.Store.Root, "native", ".onboarded");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, DateTime.Now.ToString("O"));
        }
        catch { }
    }
}

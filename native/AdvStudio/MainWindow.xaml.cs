using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation;
using AdvStudio.Pages;

namespace AdvStudio;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, UserControl> _pages = new();
    private readonly List<(Button Button, TextBlock Text, TextBlock Icon, string Key)> _nav = new();
    private bool _collapsed;
    private double _expandedWidth = 232;
    private double _collapsedWidth = 64;
    private string _currentKey = "dashboard";

    public MainWindow()
    {
        InitializeComponent();
        NavScroll.PreviewMouseWheel += (_, e) =>
        {
            if (NavScroll.ScrollableHeight <= 0) return;
            var target = Math.Clamp(NavScroll.VerticalOffset - e.Delta * 0.75, 0, NavScroll.ScrollableHeight);
            NavScroll.ScrollToVerticalOffset(target);
            e.Handled = true;
        };
        BuildNav();
        AppState.ProjectChanged += UpdateProjectTitle;
        AppState.Themes.Apply(AppState.Themes.Current);
        ThemeNameText.Text = AppState.Themes.Current.Name;
        RefreshThemeVisuals();
        UpdateProjectTitle();
        Navigate("dashboard");
        Loaded += (_, _) =>
        {
            Focus();
            var marker = System.IO.Path.Combine(AppState.Store.Root, "native", ".onboarded");
            if (!System.IO.File.Exists(marker))
                new OnboardingWindow(this).ShowDialog();
        };
    }

    public void SetStatus(string text) => StatusText.Text = text;

    public void ReloadPage(string key)
    {
        _pages.Remove(key);
        if (_currentKey == key) Navigate(key);
    }

    public void ApplyTheme(Theme theme)
    {
        AppState.Themes.Apply(theme);
        RefreshThemeVisuals();
        _pages.Clear();
        Navigate(_currentKey);
    }

    public void RefreshThemeVisuals()
    {
        var brand = ((SolidColorBrush)Ui.Brush("BrandBrush")).Color;
        var brand2 = ((SolidColorBrush)Ui.Brush("Brand2Brush")).Color;
        GlowPurple.Fill = Radial(brand);
        GlowCyan.Fill = Radial(brand2);
        var theme = AppState.Themes.Current;
        _expandedWidth = Math.Clamp(theme.Layout.SidebarWidth, 180, 320);
        _collapsedWidth = Math.Clamp(theme.Layout.SidebarCollapsed, 52, 90);
        Sidebar.Width = _collapsed ? _collapsedWidth : _expandedWidth;
        ThemeNameText.Text = theme.Name;
    }

    private static RadialGradientBrush Radial(Color color)
    {
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
        };
        brush.GradientStops.Add(new GradientStop(color, 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        return brush;
    }

    public void Navigate(string key)
    {
        _currentKey = key;
        if (!_pages.TryGetValue(key, out var page))
        {
            page = key switch
            {
                "workspace" => new WorkspacePage(),
                "assets" => new AssetsPage(),
                "vision" => new VisionPage(),
                "ai" => new AiPage(),
                "themes" => new ThemesPage(),
                "mcp" => new McpPage(),
                "storyboard" => new StoryboardPage(),
                "stage" => new StagePage(),
                "animation" => new AnimationPage(),
                "performance" => new PerformancePage(),
                "toolbox" => new ToolboxPage(),
                "live2d" => new Live2DPage(),
                _ => new DashboardPage(),
            };
            _pages[key] = page;
        }
        PageHost.Content = page;
        foreach (var item in _nav)
        {
            var active = item.Key == key;
            var brand = ((SolidColorBrush)Ui.Brush("BrandBrush")).Color;
            item.Button.Background = active
                ? new SolidColorBrush(Color.FromArgb(38, brand.R, brand.G, brand.B))
                : Brushes.Transparent;
            item.Button.Foreground = active ? Ui.Brush("TextBrush") : Ui.Brush("DimBrush");
            item.Icon.Foreground = active ? Ui.Brush("Brand2Brush") : Ui.Brush("DimBrush");
        }
        SetStatus(key switch
        {
            "dashboard" => "工作台",
            "workspace" => "创作台",
            "assets" => "素材管理",
            "vision" => "识图与场景解析",
            "ai" => "AI 编剧",
            "themes" => "外观插件",
            "mcp" => "MCP 工具",
            "storyboard" => "场景可视化",
            "stage" => "舞台站位",
            "animation" => "帧动画时间轴",
            "performance" => "演出时间轴",
            "toolbox" => "工具箱",
            "live2d" => "Live2D 原生预览",
            _ => "就绪 · Ctrl+K 命令面板",
        });
    }

    private void BuildNav()
    {
        AddNav("dashboard", "\uE80F", "工作台");
        AddNav("workspace", "\uE70F", "创作台");
        AddNav("assets", "\uE8B7", "素材");
        AddNav("vision", "\uE91B", "识图");
        AddNav("ai", "\uE945", "AI 编剧");
        AddNav("themes", "\uE790", "外观插件");
        AddNav("mcp", "\uE71D", "MCP 工具");
        AddNav("storyboard", "\uE700", "场景");
        AddNav("stage", "\uE7F4", "舞台");
        AddNav("animation", "\uE916", "帧动画");
        AddNav("performance", "\uE7C8", "演出");
        AddNav("toolbox", "\uE8F1", "工具箱");
        AddNav("live2d", "\uE8B8", "Live2D");
    }

    private void AddNav(string key, string glyph, string label)
    {
        var icon = Ui.Icon(glyph, 17);
        icon.Margin = new Thickness(0, 0, 12, 0);
        var text = Ui.Text(label, "Body");
        text.MaxWidth = 160;
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(icon);
        panel.Children.Add(text);
        var button = new Button { Content = panel, Style = (Style)Application.Current.Resources["NavButton"] };
        button.Click += (_, _) => Navigate(key);
        button.ToolTip = label;
        AutomationProperties.SetName(button, label);
        AutomationProperties.SetAutomationId(button, key);
        NavStack.Children.Add(button);
        _nav.Add((button, text, icon, key));
    }

    private void UpdateProjectTitle()
    {
        TitleProject.Text = AppState.Current?.Title ?? "未打开项目";
    }

    private void BtnCollapse_Click(object sender, RoutedEventArgs e)
    {
        _collapsed = !_collapsed;
        var width = _collapsed ? _collapsedWidth : _expandedWidth;
        var duration = TimeSpan.FromMilliseconds(320);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Sidebar.BeginAnimation(WidthProperty, new DoubleAnimation(width, duration) { EasingFunction = ease });

        foreach (var item in _nav)
        {
            item.Text.BeginAnimation(OpacityProperty, new DoubleAnimation(_collapsed ? 0 : 1, TimeSpan.FromMilliseconds(200)));
            item.Text.BeginAnimation(MaxWidthProperty, new DoubleAnimation(_collapsed ? 0 : 160, TimeSpan.FromMilliseconds(200)));
        }
        BrandText.BeginAnimation(OpacityProperty, new DoubleAnimation(_collapsed ? 0 : 1, TimeSpan.FromMilliseconds(200)));
        BrandSub.BeginAnimation(OpacityProperty, new DoubleAnimation(_collapsed ? 0 : 1, TimeSpan.FromMilliseconds(200)));
        BrandTextBox.BeginAnimation(MaxWidthProperty, new DoubleAnimation(_collapsed ? 0 : 200, TimeSpan.FromMilliseconds(200)));
        BrandLogo.BeginAnimation(OpacityProperty, new DoubleAnimation(_collapsed ? 0 : 1, TimeSpan.FromMilliseconds(200)));
        BtnCollapse.ToolTip = _collapsed ? "展开侧栏" : "折叠侧栏";
        _ = duration;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            BtnMax_Click(sender, e);
            return;
        }
        try { DragMove(); } catch { }
    }

    private void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void BtnMax_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    private void VersionText_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        MessageBox.Show(this,
            "ADV Studio v0.1 · native\n\n" +
            "原生 WPF / .NET 8，不依赖 Edge 或浏览器内核。\n\n" +
            "第三方组件：\n" +
            "• Spine Runtimes 未随仓库分发；使用其数据/运行时的用户需要自己的 Spine 许可证。\n" +
            "• Live2D Cubism SDK/Core 未随 public 仓库分发；本地 SDK 与模型仅用于开发。\n" +
            "• 发布 Live2D 模型前请确认角色与出版授权。\n\n" +
            "详见 THIRD_PARTY_NOTICES.md。",
            "关于 ADV Studio", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            new CommandPaletteWindow(this).ShowDialog();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.H && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) ==
            (ModifierKeys.Control | ModifierKeys.Shift))
        {
            new OnboardingWindow(this).ShowDialog();
            e.Handled = true;
            return;
        }
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            var keys = new[] { "dashboard", "workspace", "ai", "storyboard", "stage", "animation", "mcp", "themes", "toolbox", "live2d" };
            var index = e.Key switch
            {
                >= Key.D1 and <= Key.D9 => (int)e.Key - (int)Key.D1,
                Key.D0 => 9,
                _ => -1,
            };
            if (index >= 0 && index < keys.Length)
            {
                Navigate(keys[index]);
                e.Handled = true;
                return;
            }
        }
        base.OnPreviewKeyDown(e);
    }
}

using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AdvStudio.Pages;

public sealed class Live2DPage : UserControl
{
    private static readonly string[] PreferredModels = { "Haru", "Hiyori", "Mao", "Mark", "Ren", "Natori", "Rice", "Wanko" };

    private readonly Image _image = new() { Stretch = Stretch.Uniform, Visibility = Visibility.Collapsed };
    private readonly Grid _stageCanvas = new() { Width = 960, Height = 960 };
    private readonly WrapPanel _chips = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBlock _status;
    private readonly TextBlock _fpsText;
    private readonly TextBlock _modelName;
    private readonly Border _statusDot;
    private readonly Border _loading;
    private readonly TextBlock _loadingTitle;
    private readonly TextBlock _loadingSub;
    private readonly Button _startButton;
    private readonly Button _stopButton;
    private readonly Button _fullscreenButton;
    private readonly Button _backgroundButton;
    private readonly Button _qualityButton;
    private readonly Button _expressionButton;
    private readonly Button _motionButton;
    private readonly string _rendererDir;
    private readonly List<(Button Chip, string Name)> _chipButtons = new();

    private Live2DRenderer? _renderer;
    private string _selectedModel = "";
    private bool _transparent = true;
    private int _size = Live2DRenderer.DefaultSize;
    private bool _dragging;
    private bool _starting;
    private TextBlock? _stageHint;
    private StackPanel? _placeholder;
    private StackPanel? _topLeft;
    private DispatcherTimer? _fpsTimer;
    private Point _lastPointer;

    public Live2DPage()
    {
        _rendererDir = Live2DRenderer.ResolveRendererDir();

        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // header
        var header = new Grid { Margin = new Thickness(2, 0, 0, 14) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var headerText = new StackPanel();
        headerText.Children.Add(Ui.Text("Live2D 原生预览", "H1", 28));
        headerText.Children.Add(Ui.Text("Cubism 渲染器在屏幕外绘制，共享帧直接叠进 WPF 页面 · 可拖动、可点击", "DimText"));
        header.Children.Add(headerText);
        var headerBadge = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
        };
        headerBadge.Children.Add(Ui.Badge("NATIVE CUBISM", "Brand2Brush"));
        var sharedBadge = Ui.Badge("共享内存帧", "OkBrush");
        sharedBadge.Margin = new Thickness(8, 0, 0, 0);
        headerBadge.Children.Add(sharedBadge);
        Grid.SetColumn(headerBadge, 1);
        header.Children.Add(headerBadge);
        root.Children.Add(header);

        // body
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(326) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var leftScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 12, 0),
        };
        var left = new StackPanel();
        left.Children.Add(Ui.Text("预览控制", "H2", 18));
        left.Children.Add(Ui.Text("第一次启动要编译 shader，约 10–20 秒。\n启动后可以拖动角色、单击触发动作。", "DimText"));

        left.Children.Add(SectionLabel("模型"));
        left.Children.Add(_chips);
        var importRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        var import = Ui.MakeButton("＋ 导入模型", "GhostButton", (_, _) => ImportModel());
        import.Padding = new Thickness(12, 6, 12, 6);
        var openDir = Ui.MakeButton("模型目录", "GhostButton", (_, _) => OpenModelDir());
        openDir.Padding = new Thickness(12, 6, 12, 6);
        openDir.Margin = new Thickness(8, 0, 0, 0);
        importRow.Children.Add(import);
        importRow.Children.Add(openDir);
        left.Children.Add(importRow);

        left.Children.Add(Ui.Divider(14));

        var startRow = new StackPanel { Orientation = Orientation.Horizontal };
        _startButton = Ui.MakeButton("▶ 启动预览", "PrimaryButton", (_, _) => StartRenderer());
        _startButton.Padding = new Thickness(18, 9, 18, 9);
        _stopButton = Ui.MakeButton("停止", "GhostButton", (_, _) => StopRenderer(true));
        _stopButton.Margin = new Thickness(8, 0, 0, 0);
        _stopButton.IsEnabled = false;
        startRow.Children.Add(_startButton);
        startRow.Children.Add(_stopButton);
        left.Children.Add(startRow);

        var actionRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        _expressionButton = Ui.MakeButton("随机表情", "GhostButton", (_, _) => _renderer?.SendExpression());
        _motionButton = Ui.MakeButton("随机动作", "GhostButton", (_, _) => _renderer?.SendMotion());
        _motionButton.Margin = new Thickness(8, 0, 0, 0);
        actionRow.Children.Add(_expressionButton);
        actionRow.Children.Add(_motionButton);
        left.Children.Add(actionRow);

        var viewRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        _fullscreenButton = Ui.MakeButton("全屏舞台", "GhostButton", (_, _) => OpenFullscreen());
        _backgroundButton = Ui.MakeButton("背景：透明", "GhostButton", (_, _) => ToggleBackground());
        _backgroundButton.Margin = new Thickness(8, 0, 0, 0);
        _qualityButton = Ui.MakeButton("清晰度：800", "GhostButton", (_, _) => CycleQuality());
        _qualityButton.Margin = new Thickness(8, 0, 0, 0);
        viewRow.Children.Add(_fullscreenButton);
        viewRow.Children.Add(_backgroundButton);
        viewRow.Children.Add(_qualityButton);
        left.Children.Add(viewRow);

        left.Children.Add(Ui.Divider(14));
        left.Children.Add(SectionLabel("状态"));
        var statusRow = new Grid { Margin = new Thickness(0, 2, 0, 0) };
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _statusDot = new Border
        {
            Width = 8,
            Height = 8,
            CornerRadius = new CornerRadius(4),
            Background = Ui.Brush("DimBrush"),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(1, 6, 8, 0),
        };
        statusRow.Children.Add(_statusDot);
        _status = Ui.Text("未启动", "DimText");
        _status.FontSize = 12;
        _status.LineHeight = 19;
        Grid.SetColumn(_status, 1);
        statusRow.Children.Add(_status);
        left.Children.Add(statusRow);

        foreach (var line in new[]
                 {
                     "· 模型与 Cubism Core 只在本地 third_party，不随仓库分发。",
                     "· 发布游戏前请确认模型与 Live2D 授权。",
                     "· 共享帧只在本机进程间使用，不经过网络。",
                 })
        {
            var note = Ui.Text(line, "DimText");
            note.FontSize = 11;
            note.Margin = new Thickness(0, 4, 0, 0);
            left.Children.Add(note);
        }

        var leftCard = Ui.Glass(left, 20);
        leftCard.VerticalAlignment = VerticalAlignment.Top;
        leftScroll.Content = leftCard;
        body.Children.Add(leftScroll);

        // stage
        var stageHost = new Grid();
        Grid.SetColumn(stageHost, 1);
        body.Children.Add(stageHost);

        var stage = new Border
        {
            CornerRadius = new CornerRadius(18),
            BorderThickness = new Thickness(1),
            BorderBrush = Ui.Brush("BorderBrush"),
            ClipToBounds = true,
            Background = StageBackground(),
        };
        stageHost.Children.Add(stage);

        var stageInner = new Grid();
        stage.Child = stageInner;

        var viewport = new Viewbox { Stretch = Stretch.Uniform };
        stageInner.Children.Add(viewport);
        viewport.Child = _stageCanvas;

        var brand = ((SolidColorBrush)Ui.Brush("BrandBrush")).Color;
        var glow = new System.Windows.Shapes.Ellipse
        {
            Width = 760,
            Height = 560,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 120, 0, 0),
            Opacity = 0.22,
            IsHitTestVisible = false,
        };
        var glowBrush = new RadialGradientBrush();
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(180, brand.R, brand.G, brand.B), 0));
        glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, brand.R, brand.G, brand.B), 1));
        glow.Fill = glowBrush;
        glow.Effect = new BlurEffect { Radius = 60 };
        _stageCanvas.Children.Add(glow);

        var floor = new System.Windows.Shapes.Ellipse
        {
            Width = 560,
            Height = 110,
            Fill = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(55, 0, 0, 0), 0),
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
                },
            },
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 22),
            IsHitTestVisible = false,
        };
        _stageCanvas.Children.Add(floor);
        _stageCanvas.Children.Add(_image);

        var placeholder = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        _placeholder = placeholder;
        placeholder.Children.Add(new TextBlock
        {
            Text = "\uE8B8",
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            FontSize = 46,
            Foreground = new SolidColorBrush(Color.FromArgb(190, brand.R, brand.G, brand.B)),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        placeholder.Children.Add(new TextBlock
        {
            Text = "Live2D 舞台",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ui.Brush("TextBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 12, 0, 0),
        });
        placeholder.Children.Add(new TextBlock
        {
            Text = "点左侧「启动预览」把原生模型放进这个场景",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 13,
            Foreground = Ui.Brush("DimBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        });
        stageInner.Children.Add(placeholder);

        // loading overlay
        _loading = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(72, 6, 9, 16)),
            Visibility = Visibility.Collapsed,
        };
        var loadingStack = new StackPanel
        {
            Width = 390,
        };
        var loadingCard = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(238, 10, 15, 26)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(28, 22, 28, 22),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = loadingStack,
        };
        _loadingTitle = new TextBlock
        {
            Text = "正在启动 Cubism 渲染器…",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xF2, 0xF5, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        loadingStack.Children.Add(_loadingTitle);
        _loadingSub = new TextBlock
        {
            Text = "首次编译 shader 约 10–20 秒，之后会快很多",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xAA, 0xB4, 0xCC)),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 18),
        };
        loadingStack.Children.Add(_loadingSub);
        var track = new Border
        {
            Height = 4,
            CornerRadius = new CornerRadius(2),
            Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            ClipToBounds = true,
        };
        var bar = new System.Windows.Shapes.Rectangle
        {
            Width = 150,
            Height = 4,
            HorizontalAlignment = HorizontalAlignment.Left,
            RadiusX = 2,
            RadiusY = 2,
        };
        var barBrush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
        barBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, brand.R, brand.G, brand.B), 0));
        barBrush.GradientStops.Add(new GradientStop(brand, 0.5));
        barBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, brand.R, brand.G, brand.B), 1));
        bar.Fill = barBrush;
        var barTransform = new TranslateTransform(-160, 0);
        bar.RenderTransform = barTransform;
        barTransform.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-160, 620, TimeSpan.FromMilliseconds(1400))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
        track.Child = bar;
        loadingStack.Children.Add(track);
        _loading.Child = loadingCard;
        stageInner.Children.Add(_loading);

        // badges
        var topLeft = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(18, 14, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false,
        };
        topLeft.Children.Add(Ui.Badge("LIVE2D", "Brand2Brush"));
        _modelName = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = Ui.Brush("TextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
            Text = "未选择模型",
        };
        topLeft.Children.Add(_modelName);
        _topLeft = topLeft;
        stageInner.Children.Add(topLeft);

        _fpsText = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = Ui.Brush("DimBrush"),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 18, 18, 0),
            Text = "未启动",
            IsHitTestVisible = false,
        };
        stageInner.Children.Add(_fpsText);

        _stageHint = new TextBlock
        {
            Text = "拖动角色 · 单击触发动作",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = Ui.Brush("DimBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 14),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        stageInner.Children.Add(_stageHint);

        _stageCanvas.Cursor = Cursors.Hand;
        _stageCanvas.MouseLeftButtonDown += (_, e) => PointerDown(e);
        _stageCanvas.MouseMove += (_, e) => PointerMove(e);
        _stageCanvas.MouseLeftButtonUp += (_, e) => PointerUp(e);
        _stageCanvas.MouseLeave += (_, _) => PointerUp(null);

        Content = root;
        Loaded += (_, _) => RefreshModels();
        Unloaded += (_, _) => StopRenderer(false);
    }

    private static TextBlock SectionLabel(string text)
    {
        var label = Ui.Text(text, "DimText");
        label.FontSize = 11;
        label.Margin = new Thickness(0, 12, 0, 2);
        return label;
    }

    private static Brush StageBackground()
    {
        var surface = ((SolidColorBrush)Ui.Brush("SurfaceBrush")).Color;
        var bg = ((SolidColorBrush)Ui.Brush("BgBrush")).Color;
        var brush = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, surface.R, surface.G, surface.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, bg.R, bg.G, bg.B), 1));
        return brush;
    }

    private void RefreshModels()
    {
        _chips.Children.Clear();
        _chipButtons.Clear();
        var models = Live2DRenderer.ListModels(_rendererDir);
        if (models.Count == 0)
        {
            var empty = Ui.Text("没有找到模型。把包含 model3.json 的文件夹放进：\n" +
                                Path.Combine(_rendererDir, "Resources"), "DimText");
            empty.FontSize = 11;
            _chips.Children.Add(empty);
            SetStatus("未找到本地 Cubism 渲染器或模型。", "WarnBrush");
            return;
        }

        models = models.OrderBy(m =>
        {
            var preferred = Array.IndexOf(PreferredModels, m);
            return preferred >= 0 ? preferred : 100;
        }).ThenBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();

        var previous = _selectedModel;
        foreach (var model in models)
        {
            var chip = new Button
            {
                Content = model,
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(11, 5, 11, 5),
                FontSize = 12,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                BorderBrush = Ui.Brush("BorderBrush"),
                BorderThickness = new Thickness(1),
                Foreground = Ui.Brush("DimBrush"),
            };
            chip.Click += (_, _) => SelectModel(model);
            _chips.Children.Add(chip);
            _chipButtons.Add((chip, model));
        }

        _selectedModel = models.Contains(previous) ? previous : models[0];
        UpdateChipVisuals();
        _modelName.Text = _selectedModel;
        if (_renderer == null)
            SetStatus($"已就绪 · 找到 {models.Count} 个模型。", "OkBrush");
    }

    private void SelectModel(string model)
    {
        if (_selectedModel == model) return;
        _selectedModel = model;
        _modelName.Text = model;
        UpdateChipVisuals();
        if (_renderer != null) StartRenderer();
        else if (!_starting) SetStatus($"已选择 {model}，点「启动预览」。", "OkBrush");
    }

    private void UpdateChipVisuals()
    {
        var brand = ((SolidColorBrush)Ui.Brush("BrandBrush")).Color;
        var brand2 = ((SolidColorBrush)Ui.Brush("Brand2Brush")).Color;
        foreach (var (chip, name) in _chipButtons)
        {
            var selected = name == _selectedModel;
            chip.Background = selected
                ? new SolidColorBrush(Color.FromArgb(42, brand.R, brand.G, brand.B))
                : Brushes.Transparent;
            chip.BorderBrush = selected
                ? new SolidColorBrush(Color.FromArgb(150, brand2.R, brand2.G, brand2.B))
                : Ui.Brush("BorderBrush");
            chip.Foreground = selected ? Ui.Brush("TextBrush") : Ui.Brush("DimBrush");
            chip.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void StartRenderer()
    {
        if (string.IsNullOrWhiteSpace(_selectedModel))
        {
            SetStatus("先选一个模型。", "WarnBrush");
            return;
        }

        StopRenderer(false);
        _starting = true;
        _loading.Visibility = Visibility.Visible;
        if (_placeholder != null) _placeholder.Visibility = Visibility.Collapsed;
        if (_topLeft != null) _topLeft.Visibility = Visibility.Collapsed;
        _fpsText.Visibility = Visibility.Collapsed;
        _loadingTitle.Text = "正在启动 Cubism 渲染器…";
        _loadingSub.Text = "首次编译 shader 约 10–20 秒，之后会快很多";
        _fpsText.Text = "启动中";
        _startButton.IsEnabled = false;
        _stopButton.IsEnabled = true;
        _backgroundButton.IsEnabled = false;
        _qualityButton.IsEnabled = false;
        SetStatus($"正在启动 {_selectedModel}…", "WarnBrush");

        var renderer = new Live2DRenderer(_rendererDir, _image, _selectedModel, _transparent, _size);
        renderer.StatusChanged += OnStatus;
        renderer.FirstFrame += OnFirstFrame;
        _renderer = renderer;
        if (!renderer.Start())
        {
            renderer.StatusChanged -= OnStatus;
            renderer.FirstFrame -= OnFirstFrame;
            renderer.Dispose();
            _renderer = null;
            _starting = false;
            _loading.Visibility = Visibility.Collapsed;
            if (_placeholder != null) _placeholder.Visibility = Visibility.Visible;
            if (_topLeft != null) _topLeft.Visibility = Visibility.Visible;
            _fpsText.Visibility = Visibility.Visible;
            _startButton.IsEnabled = true;
            _stopButton.IsEnabled = false;
            _backgroundButton.IsEnabled = true;
            _qualityButton.IsEnabled = true;
        }
    }

    private void OnStatus(string message)
    {
        Dispatcher.Invoke(() =>
        {
            if (message.StartsWith("渲染中"))
            {
                SetStatus(message, "OkBrush");
            }
            else if (message.Contains("退出") || message.Contains("超时") || message.Contains("失败") || message.Contains("未找到"))
            {
                SetStatus(message, "BadBrush");
            }
            else
            {
                SetStatus(message, "WarnBrush");
            }
        });
    }

    private void OnFirstFrame()
    {
        Dispatcher.Invoke(() =>
        {
            _starting = false;
            _loading.Visibility = Visibility.Collapsed;
            _startButton.IsEnabled = true;
            _stopButton.IsEnabled = true;
            _backgroundButton.IsEnabled = true;
            _qualityButton.IsEnabled = true;
            if (_stageHint != null) _stageHint.Visibility = Visibility.Visible;
            if (_topLeft != null) _topLeft.Visibility = Visibility.Visible;
            _fpsText.Visibility = Visibility.Visible;
            if (_placeholder != null) _placeholder.Visibility = Visibility.Collapsed;
            _modelName.Text = _renderer?.Model ?? _selectedModel;
            _statusDot.Background = Ui.Brush("OkBrush");
            SetStatus($"渲染中 · {_renderer?.FrameWidth}×{_renderer?.FrameHeight} · {_selectedModel}", "OkBrush");
        });
        StartFpsTimer();
    }

    private void StartFpsTimer()
    {
        _fpsTimer?.Stop();
        _fpsTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
        _fpsTimer.Tick += (_, _) =>
        {
            var renderer = _renderer;
            if (renderer == null || !renderer.Running)
            {
                _fpsTimer?.Stop();
                _fpsText.Text = "未运行";
                return;
            }
            _fpsText.Text = $"{renderer.FrameWidth}×{renderer.FrameHeight} · {renderer.Fps:0} fps";
            _status.Text = $"渲染中 · {renderer.FrameWidth}×{renderer.FrameHeight} · {renderer.Fps:0} fps · {_selectedModel}";
        };
        _fpsTimer.Start();
    }

    private void StopRenderer(bool updateStatus)
    {
        _fpsTimer?.Stop();
        _fpsTimer = null;
        if (_renderer != null)
        {
            _renderer.StatusChanged -= OnStatus;
            _renderer.FirstFrame -= OnFirstFrame;
            _renderer.Dispose();
            _renderer = null;
        }
        _starting = false;
        _dragging = false;
        _loading.Visibility = Visibility.Collapsed;
        if (_placeholder != null) _placeholder.Visibility = Visibility.Visible;
        if (_stageHint != null) _stageHint.Visibility = Visibility.Collapsed;
        if (_topLeft != null) _topLeft.Visibility = Visibility.Visible;
        _fpsText.Visibility = Visibility.Visible;
        _startButton.IsEnabled = true;
        _stopButton.IsEnabled = false;
        _backgroundButton.IsEnabled = true;
        _qualityButton.IsEnabled = true;
        _fpsText.Text = "未启动";
        if (updateStatus) SetStatus("已停止。", "DimBrush");
    }

    private void ToggleBackground()
    {
        _transparent = !_transparent;
        _backgroundButton.Content = _transparent ? "背景：透明" : "背景：教室";
        if (_renderer != null) StartRenderer();
    }

    private void CycleQuality()
    {
        _size = _size switch { 640 => 800, 800 => 960, _ => 640 };
        _qualityButton.Content = $"清晰度：{_size}";
        if (_renderer != null) StartRenderer();
    }

    private void OpenFullscreen()
    {
        if (_renderer == null || !_renderer.Running)
        {
            SetStatus("先启动预览，再打开全屏舞台。", "WarnBrush");
            return;
        }
        new Live2DFullscreenWindow(_renderer).Show();
    }

    private void PointerDown(MouseButtonEventArgs e)
    {
        if (_renderer == null || !_renderer.Running) return;
        _dragging = true;
        _lastPointer = e.GetPosition(_image);
        _stageCanvas.CaptureMouse();
        _renderer.PostPointer(_lastPointer, new Size(_image.ActualWidth, _image.ActualHeight), Live2DPointerAction.Down);
    }

    private void PointerMove(MouseEventArgs e)
    {
        if (_renderer == null || !_renderer.Running) return;
        _lastPointer = e.GetPosition(_image);
        _renderer.PostPointer(_lastPointer, new Size(_image.ActualWidth, _image.ActualHeight), Live2DPointerAction.Move);
    }

    private void PointerUp(MouseEventArgs? e)
    {
        if (!_dragging || _renderer == null) return;
        _dragging = false;
        if (e != null) _lastPointer = e.GetPosition(_image);
        _renderer.PostPointer(_lastPointer, new Size(_image.ActualWidth, _image.ActualHeight), Live2DPointerAction.Up);
        _stageCanvas.ReleaseMouseCapture();
    }

    private void SetStatus(string text, string dotKey)
    {
        _status.Text = text;
        _statusDot.Background = Ui.Brush(dotKey);
    }

    private void ImportModel()
    {
        var dialog = new OpenFolderDialog { Title = "选择包含 *.model3.json 的 Live2D 模型文件夹" };
        if (dialog.ShowDialog() != true) return;
        var files = Directory.GetFiles(dialog.FolderName, "*.model3.json", SearchOption.TopDirectoryOnly);
        if (files.Length == 0)
        {
            SetStatus("这个文件夹里没有 *.model3.json。", "WarnBrush");
            return;
        }

        var name = Path.GetFileName(files[0]).Replace(".model3.json", "");
        var target = Path.Combine(_rendererDir, "Resources", name);
        try
        {
            if (Directory.Exists(target)) Directory.Delete(target, true);
            Directory.CreateDirectory(target);
            foreach (var file in Directory.GetFiles(dialog.FolderName, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(dialog.FolderName, file);
                var dest = Path.Combine(target, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, true);
            }
        }
        catch (Exception ex)
        {
            SetStatus("导入失败：" + ex.Message, "BadBrush");
            return;
        }

        _selectedModel = name;
        RefreshModels();
        SetStatus($"已导入 {name}，点「启动预览」。", "OkBrush");
    }

    private void OpenModelDir()
    {
        var dir = Path.Combine(_rendererDir, "Resources");
        Directory.CreateDirectory(dir);
        try { Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true }); }
        catch (Exception ex) { SetStatus(ex.Message, "BadBrush"); }
    }
}

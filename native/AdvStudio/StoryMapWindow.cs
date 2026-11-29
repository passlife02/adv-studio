using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AdvCore;

namespace AdvStudio;

/// <summary>创作台的剧情地图：幕为列、场景为卡，画选项/跳转连线，点卡片回到剧本。</summary>
public sealed class StoryMapWindow : Window
{
    private readonly Canvas _canvas = new();
    private readonly TextBlock _stats;
    private readonly TextBlock _insight;
    private readonly TextBlock _current;
    private readonly ScrollViewer _scroll;
    private readonly StackPanel _diagList = new();
    private readonly Border _diagPanel;
    private readonly Button _diagButton;
    private readonly TextBlock _aiResult;
    private readonly Button _aiButton;
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly Dictionary<string, Border> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string From, string To, Path Path, Ellipse Dot)> _edges = new();
    private readonly int _caretLine;
    private ScriptStructure _structure = new();
    private double _zoom = 1;
    private Point _panOrigin;
    private double _panH;
    private double _panV;
    private bool _panning;

    public StoryMapWindow(int caretLine)
    {
        _caretLine = caretLine;
        Title = "剧情地图";
        Width = 1120;
        Height = 740;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Ui.Brush("BgBrush");

        var root = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
        };
        Content = root;
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Child = grid;

        var header = new Grid { Margin = new Thickness(22, 16, 22, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel();
        title.Children.Add(Ui.Text("剧情地图", "H1", 26));
        title.Children.Add(Ui.Text("幕 → 场景 → 选项 / 跳转 → 结局；点场景卡片回到剧本对应行", "DimText"));
        _stats = Ui.Text("", "DimText");
        _stats.Margin = new Thickness(0, 4, 0, 0);
        title.Children.Add(_stats);
        _insight = Ui.Text("", "DimText");
        _insight.Margin = new Thickness(0, 2, 0, 0);
        title.Children.Add(_insight);
        header.Children.Add(title);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Top,
        };
        Button Small(string text, string tip, Action action)
        {
            var button = Ui.MakeButton(text, "GhostButton", (_, _) => action());
            button.Width = 38;
            button.Height = 34;
            button.Padding = new Thickness(0);
            button.Margin = new Thickness(0, 0, 6, 0);
            button.ToolTip = tip;
            return button;
        }
        var zoomOut = Small("−", "缩小", () => ApplyZoom(_zoom / 1.12));
        var zoomIn = Small("+", "放大", () => ApplyZoom(_zoom * 1.12));
        var fit = Small("⤢", "适应窗口", FitToWindow);
        fit.Width = 42;
        _diagButton = Ui.MakeButton("收起", "GhostButton", (_, _) => ToggleDiagnostics());
        _diagButton.Margin = new Thickness(2, 0, 8, 0);
        _diagButton.Height = 34;
        _diagButton.Padding = new Thickness(10, 0, 10, 0);
        var refresh = Ui.MakeButton("刷新", "GhostButton", (_, _) => Rebuild());
        refresh.Margin = new Thickness(0, 0, 8, 0);
        var close = Ui.MakeButton("关闭", "GhostButton", (_, _) => Close());
        actions.Children.Add(zoomOut);
        actions.Children.Add(zoomIn);
        actions.Children.Add(fit);
        actions.Children.Add(_diagButton);
        actions.Children.Add(refresh);
        actions.Children.Add(close);
        Grid.SetColumn(actions, 1);
        header.Children.Add(actions);
        grid.Children.Add(header);

        _current = Ui.Text("", "DimText");
        _current.Margin = new Thickness(22, 0, 22, 10);
        Grid.SetRow(_current, 2);
        grid.Children.Add(_current);

        _canvas.Background = Brushes.Transparent;
        _canvas.LayoutTransform = _scale;
        _canvas.MouseLeftButtonDown += Canvas_MouseDown;
        _canvas.MouseMove += Canvas_MouseMove;
        _canvas.MouseLeftButtonUp += Canvas_MouseUp;
        _scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(8),
        };
        _scroll.Content = _canvas;
        _scroll.PreviewMouseWheel += Scroll_PreviewMouseWheel;

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _scroll.Padding = new Thickness(8);
        body.Children.Add(_scroll);

        var diagStack = new StackPanel();
        var diagHeader = new Grid();
        diagHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        diagHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        diagHeader.Children.Add(Ui.Text("结构诊断", "H2", 16));
        var diagBadge = new Border
        {
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(99),
            Padding = new Thickness(8, 2, 8, 2),
            Child = new TextBlock
            {
                Text = "自动",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 9,
                Foreground = Ui.Brush("DimBrush"),
            },
        };
        Grid.SetColumn(diagBadge, 1);
        diagHeader.Children.Add(diagBadge);
        diagStack.Children.Add(diagHeader);
        var diagHint = Ui.Text("从 start 出发检查可达、死路、长段落。点问题跳到对应场景。", "DimText", 10);
        diagHint.Margin = new Thickness(0, 4, 0, 10);
        diagStack.Children.Add(diagHint);
        _diagList.Margin = new Thickness(0, 0, 0, 4);
        var diagScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _diagList,
        };
        diagStack.Children.Add(diagScroll);
        _aiButton = Ui.MakeButton("AI 检查结构", "GhostButton", (_, _) => RunAiCheck());
        _aiButton.Height = 32;
        _aiButton.Margin = new Thickness(0, 10, 0, 6);
        _aiButton.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(_aiButton, "AI 检查结构");
        diagStack.Children.Add(_aiButton);
        _aiResult = Ui.Text("", "DimText", 10);
        _aiResult.TextWrapping = TextWrapping.Wrap;
        var aiScroll = new ScrollViewer
        {
            MaxHeight = 150,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _aiResult,
        };
        diagStack.Children.Add(aiScroll);
        _diagPanel = new Border
        {
            Width = 272,
            Margin = new Thickness(0, 0, 16, 0),
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14),
            Child = diagStack,
        };
        Grid.SetColumn(_diagPanel, 1);
        body.Children.Add(_diagPanel);
        Grid.SetRow(body, 1);
        grid.Children.Add(body);

        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Loaded += (_, _) =>
        {
            Rebuild();
            FitToWindow();
        };
        Rebuild();
    }

    private void Rebuild()
    {
        _canvas.Children.Clear();
        _cards.Clear();
        _edges.Clear();
        _structure = ScriptStructure.Parse(AppState.Current?.Script);
        var acts = _structure.Acts;
        var maxScenes = Math.Max(1, acts.Count == 0 ? 1 : acts.Max(act => act.Scenes.Count));
        const double columnWidth = 300;
        const double cardWidth = 250;
        const double cardHeight = 88;
        const double sceneGap = 112;
        const double actTop = 64;
        _canvas.Width = Math.Max(980, 48 + Math.Max(1, acts.Count) * columnWidth);
        _canvas.Height = Math.Max(560, actTop + maxScenes * sceneGap + 40);

        var currentScene = _structure.Scenes
            .Where(scene => scene.Line <= _caretLine)
            .OrderBy(scene => scene.Line)
            .LastOrDefault() ?? _structure.Scenes.FirstOrDefault();
        var branchCount = _structure.BranchCount;
        _stats.Text = $"{acts.Count} 幕 · {_structure.SceneCount} 场景 · {branchCount} 分支 · {_structure.EndingCount} 结局";
        _current.Text = currentScene == null
            ? "当前没有选中场景。"
            : $"当前光标：第 {_caretLine} 行 · #{currentScene.Label}";

        if (_structure.SceneCount == 0)
        {
            _canvas.Children.Add(new TextBlock
            {
                Text = "剧本里还没有场景。先在创作台写一个 #start。",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 16,
                Foreground = Ui.Brush("DimBrush"),
                Margin = new Thickness(40, 80, 0, 0),
            });
            return;
        }

        var positions = new Dictionary<string, Rect>(StringComparer.OrdinalIgnoreCase);
        for (var a = 0; a < acts.Count; a++)
        {
            var act = acts[a];
            var x = 24 + a * columnWidth;
            var brand = a % 2 == 0 ? Ui.Brush("BrandBrush") : Ui.Brush("Brand2Brush");
            var actLabel = new TextBlock
            {
                Text = act.Name,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = brand,
            };
            Canvas.SetLeft(actLabel, x);
            Canvas.SetTop(actLabel, 16);
            _canvas.Children.Add(actLabel);
            var count = new TextBlock
            {
                Text = $"{act.Scenes.Count} 场景",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 10,
                Foreground = Ui.Brush("DimBrush"),
            };
            Canvas.SetLeft(count, x + 4);
            Canvas.SetTop(count, 38);
            _canvas.Children.Add(count);

            for (var s = 0; s < act.Scenes.Count; s++)
            {
                var scene = act.Scenes[s];
                var rect = new Rect(x, actTop + s * sceneGap, cardWidth, cardHeight);
                positions[scene.Label] = rect;
            }
        }

        // edges below cards
        foreach (var act in acts)
        {
            foreach (var scene in act.Scenes)
            {
                if (!positions.TryGetValue(scene.Label, out var from)) continue;
                var hasOutgoing = scene.Choices.Count > 0 || scene.Jumps.Count > 0 || scene.HasEnding;
                var lane = 0;
                foreach (var choice in scene.Choices)
                {
                    if (positions.TryGetValue(choice.Target, out var to))
                        DrawEdge(from, to, Ui.Brush("BrandBrush"), false, lane++, scene.Label, choice.Target);
                }
                foreach (var jump in scene.Jumps)
                {
                    if (positions.TryGetValue(jump, out var to))
                        DrawEdge(from, to, Ui.Brush("DimBrush"), true, lane++, scene.Label, jump);
                }
                if (!hasOutgoing)
                {
                    var sceneIndex = act.Scenes.IndexOf(scene);
                    if (sceneIndex + 1 < act.Scenes.Count)
                    {
                        var next = act.Scenes[sceneIndex + 1];
                        DrawEdge(from, positions[next.Label], Ui.Brush("BorderBrush"), true, 0, scene.Label, next.Label);
                    }
                }
            }
        }

        foreach (var act in acts)
        {
            foreach (var scene in act.Scenes)
            {
                if (!positions.TryGetValue(scene.Label, out var rect)) continue;
                var card = BuildCard(scene, rect, currentScene?.Label);
                _cards[scene.Label] = card;
                _canvas.Children.Add(card);
            }
        }
        UpdateInsights();
    }

    private void UpdateInsights()
    {
        var analysis = Analyze();
        _insight.Text = $"可达 {analysis.Reachable}/{analysis.Total} · 死路 {analysis.Dead} · 最长路线 {analysis.Longest} 场景";
        _insight.Foreground = analysis.Unreachable.Count > 0 || analysis.DeadScenes.Count > 0
            ? Ui.Brush("WarnBrush")
            : Ui.Brush("DimBrush");
        PopulateDiagnostics(analysis);
    }

    private StoryAnalysis Analyze()
    {
        var scenes = _structure.Scenes.ToList();
        if (scenes.Count == 0)
            return new StoryAnalysis(0, 0, 0, 0, new List<ScriptScene>(), new List<ScriptScene>(), new List<ScriptScene>());
        var byLabel = scenes.ToDictionary(scene => scene.Label, StringComparer.OrdinalIgnoreCase);
        var nextByLabel = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var act in _structure.Acts)
        {
            for (var i = 0; i < act.Scenes.Count; i++)
                nextByLabel[act.Scenes[i].Label] = i + 1 < act.Scenes.Count ? act.Scenes[i + 1].Label : null;
        }
        var adjacency = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var scene in scenes)
        {
            var targets = new List<string>();
            foreach (var choice in scene.Choices)
                if (byLabel.ContainsKey(choice.Target)) targets.Add(choice.Target);
            foreach (var jump in scene.Jumps)
                if (byLabel.ContainsKey(jump)) targets.Add(jump);
            if (targets.Count == 0 && !scene.HasEnding &&
                nextByLabel.TryGetValue(scene.Label, out var next) && next != null)
                targets.Add(next);
            adjacency[scene.Label] = targets;
        }
        var start = byLabel.ContainsKey("start") ? "start" : scenes[0].Label;
        var reached = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { start };
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!adjacency.TryGetValue(current, out var nexts)) continue;
            foreach (var next in nexts)
                if (reached.Add(next)) queue.Enqueue(next);
        }
        var deadScenes = scenes.Where(scene =>
            !scene.HasEnding && scene.Choices.Count == 0 && scene.Jumps.Count == 0 &&
            (!nextByLabel.TryGetValue(scene.Label, out var next) || next == null)).ToList();
        var unreachableScenes = scenes.Where(scene => !reached.Contains(scene.Label)).ToList();
        var longScenes = scenes.Where(scene => scene.DialogueCount >= 18 && scene.Choices.Count == 0).ToList();
        int Walk(string label, HashSet<string> stack)
        {
            if (!stack.Add(label)) return 0;
            var best = 1;
            if (adjacency.TryGetValue(label, out var nexts))
                foreach (var next in nexts.Distinct(StringComparer.OrdinalIgnoreCase))
                    best = Math.Max(best, 1 + Walk(next, stack));
            stack.Remove(label);
            return best;
        }
        var longest = Walk(start, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        return new StoryAnalysis(reached.Count, scenes.Count, deadScenes.Count, longest,
            unreachableScenes, deadScenes, longScenes);
    }

    private void PopulateDiagnostics(StoryAnalysis analysis)
    {
        _diagList.Children.Clear();
        AddMetric("可达场景", $"{analysis.Reachable} / {analysis.Total}",
            analysis.Reachable == analysis.Total ? "OkBrush" : "BadBrush");
        AddMetric("死路", analysis.Dead.ToString(), analysis.Dead == 0 ? "OkBrush" : "BadBrush");
        AddMetric("最长路线", $"{analysis.Longest} 场景", "Brand2Brush");
        AddMetric("结局", _structure.EndingCount.ToString(),
            _structure.EndingCount > 0 ? "OkBrush" : "WarnBrush");

        if (analysis.Unreachable.Count == 0 && analysis.DeadScenes.Count == 0 && analysis.LongScenes.Count == 0)
        {
            var ok = Ui.Text("没有发现结构问题。", "DimText", 11);
            ok.Margin = new Thickness(0, 10, 0, 0);
            _diagList.Children.Add(ok);
            return;
        }

        var issueTitle = Ui.Text("需要处理", "DimText", 10);
        issueTitle.Margin = new Thickness(0, 12, 0, 4);
        _diagList.Children.Add(issueTitle);
        foreach (var scene in analysis.Unreachable)
            AddIssue("未连接", scene, "从 start 沿选项/跳转走不到");
        foreach (var scene in analysis.DeadScenes)
            AddIssue("死路", scene, "没有选项、跳转或结局");
        foreach (var scene in analysis.LongScenes)
            AddIssue("长段落", scene, $"{scene.DialogueCount} 句台词无选项");
    }

    private void AddMetric(string label, string value, string colorKey)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = Ui.Text(label, "DimText", 11);
        text.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(text);
        var valueText = new TextBlock
        {
            Text = value,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ui.Brush(colorKey),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(valueText, 1);
        row.Children.Add(valueText);
        _diagList.Children.Add(row);
    }

    private void AddIssue(string kind, ScriptScene scene, string reason)
    {
        var button = new Button
        {
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 4, 0, 4),
            Cursor = Cursors.Hand,
            ToolTip = $"跳到 #{scene.Label}（第 {scene.Line} 行）",
        };
        var stack = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        var tag = new Border
        {
            Background = Ui.Brush("WarnBrush"),
            CornerRadius = new CornerRadius(99),
            Padding = new Thickness(6, 1, 6, 1),
            Margin = new Thickness(0, 0, 6, 0),
            Child = new TextBlock
            {
                Text = kind,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 8.5,
                Foreground = Brushes.White,
            },
        };
        top.Children.Add(tag);
        top.Children.Add(new TextBlock
        {
            Text = "#" + scene.Label,
            FontFamily = new FontFamily("Cascadia Code, Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = Ui.Brush("TextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        stack.Children.Add(top);
        stack.Children.Add(new TextBlock
        {
            Text = reason,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 9.5,
            Foreground = Ui.Brush("DimBrush"),
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap,
        });
        button.Content = stack;
        button.Click += (_, _) =>
        {
            AppState.RequestJump(scene.Line);
            Close();
        };
        _diagList.Children.Add(button);
    }

    private void ApplyZoom(double zoom)
    {
        _zoom = Math.Clamp(zoom, 0.5, 1.6);
        _scale.ScaleX = _zoom;
        _scale.ScaleY = _zoom;
    }

    private void FitToWindow()
    {
        if (_canvas.Width <= 0 || _scroll.ViewportWidth <= 0) return;
        var fit = Math.Min(
            (_scroll.ViewportWidth - 24) / _canvas.Width,
            (_scroll.ViewportHeight - 24) / _canvas.Height);
        ApplyZoom(Math.Clamp(fit, 0.55, 1.15));
        _scroll.ScrollToHome();
    }

    private void Scroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        ApplyZoom(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1));
        e.Handled = true;
    }

    private void Canvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, _canvas)) return;
        _panning = true;
        _panOrigin = e.GetPosition(_scroll);
        _panH = _scroll.HorizontalOffset;
        _panV = _scroll.VerticalOffset;
        _canvas.CaptureMouse();
        _canvas.Cursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void Canvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_panning) return;
        var point = e.GetPosition(_scroll);
        _scroll.ScrollToHorizontalOffset(_panH - (point.X - _panOrigin.X));
        _scroll.ScrollToVerticalOffset(_panV - (point.Y - _panOrigin.Y));
    }

    private void Canvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_panning) return;
        _panning = false;
        _canvas.ReleaseMouseCapture();
        _canvas.Cursor = Cursors.Arrow;
    }

    private void DrawEdge(Rect from, Rect to, Brush brush, bool dashed, int lane = 0,
        string fromLabel = "", string toLabel = "")
    {
        var sameColumn = Math.Abs(from.Left - to.Left) < 1;
        Point start;
        Point end;
        if (sameColumn)
        {
            start = new Point(from.Left, from.Top + from.Height / 2);
            end = new Point(to.Left, to.Top + to.Height / 2);
        }
        else
        {
            start = new Point(from.Right, from.Top + from.Height / 2);
            end = new Point(to.Left, to.Top + to.Height / 2);
        }
        var path = new Path
        {
            Stroke = brush,
            StrokeThickness = 1.4,
            Opacity = 0.65,
            IsHitTestVisible = false,
        };
        if (dashed) path.StrokeDashArray = new DoubleCollection { 3, 3 };
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, false, false);
            if (sameColumn)
            {
                var laneX = Math.Max(4, from.Left - 18 - Math.Min(lane, 4) * 6);
                context.LineTo(new Point(laneX, start.Y), true, false);
                context.LineTo(new Point(laneX, end.Y), true, false);
                context.LineTo(end, true, false);
            }
            else
            {
                var midX = (start.X + end.X) / 2;
                context.BezierTo(new Point(midX, start.Y), new Point(midX, end.Y), end, true, false);
            }
        }
        path.Data = geometry;
        _canvas.Children.Add(path);

        var dot = new Ellipse
        {
            Width = 5,
            Height = 5,
            Fill = brush,
            IsHitTestVisible = false,
            Opacity = 0.8,
        };
        Canvas.SetLeft(dot, end.X - 2.5);
        Canvas.SetTop(dot, end.Y - 2.5);
        _canvas.Children.Add(dot);
        _edges.Add((fromLabel, toLabel, path, dot));
    }

    private void Highlight(string label)
    {
        var neighbors = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { label };
        foreach (var edge in _edges)
        {
            if (string.Equals(edge.From, label, StringComparison.OrdinalIgnoreCase)) neighbors.Add(edge.To);
            if (string.Equals(edge.To, label, StringComparison.OrdinalIgnoreCase)) neighbors.Add(edge.From);
        }
        foreach (var (key, card) in _cards)
        {
            card.Opacity = neighbors.Contains(key) ? 1 : 0.18;
            Panel.SetZIndex(card, neighbors.Contains(key) ? 10 : 0);
        }
        foreach (var edge in _edges)
        {
            var incident = string.Equals(edge.From, label, StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(edge.To, label, StringComparison.OrdinalIgnoreCase);
            edge.Path.Opacity = incident ? 0.95 : 0.06;
            edge.Path.StrokeThickness = incident ? 2 : 1.2;
            edge.Dot.Opacity = incident ? 1 : 0.1;
        }
    }

    private void ClearHighlight()
    {
        foreach (var card in _cards.Values)
        {
            card.Opacity = 1;
            Panel.SetZIndex(card, 0);
        }
        foreach (var edge in _edges)
        {
            edge.Path.Opacity = 0.65;
            edge.Path.StrokeThickness = 1.4;
            edge.Dot.Opacity = 0.8;
        }
    }

    private Border BuildCard(ScriptScene scene, Rect rect, string? currentLabel)
    {
        var isCurrent = string.Equals(scene.Label, currentLabel, StringComparison.OrdinalIgnoreCase);
        var card = new Border
        {
            Width = rect.Width,
            Height = rect.Height,
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = isCurrent ? Ui.Brush("BrandBrush") : Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(isCurrent ? 2 : 1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 9, 12, 9),
            Cursor = Cursors.Hand,
            ToolTip = $"跳到 #{scene.Label}（第 {scene.Line} 行）",
        };
        AutomationProperties.SetName(card, "场景 " + scene.Label);
        card.MouseLeftButtonUp += (_, _) =>
        {
            AppState.RequestJump(scene.Line);
            Close();
        };
        card.MouseEnter += (_, _) => Highlight(scene.Label);
        card.MouseLeave += (_, _) => ClearHighlight();

        var stack = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new TextBlock
        {
            Text = "#" + scene.Label,
            FontFamily = new FontFamily("Cascadia Code, Microsoft YaHei UI"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = isCurrent ? Ui.Brush("BrandBrush") : Ui.Brush("TextBrush"),
        };
        top.Children.Add(label);
        if (scene.HasEnding)
        {
            var ending = new Border
            {
                Background = Ui.Brush("BadBrush"),
                CornerRadius = new CornerRadius(99),
                Padding = new Thickness(6, 1, 6, 1),
                Child = new TextBlock { Text = "END", FontSize = 8, Foreground = Brushes.White },
            };
            Grid.SetColumn(ending, 1);
            top.Children.Add(ending);
        }
        stack.Children.Add(top);

        var meta = new TextBlock
        {
            Text = $"{scene.DialogueCount} 句 · {scene.Choices.Count} 选项 · {scene.Jumps.Count} 跳转",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 10,
            Foreground = Ui.Brush("DimBrush"),
            Margin = new Thickness(0, 3, 0, 0),
        };
        stack.Children.Add(meta);
        var preview = scene.DialoguePreview.FirstOrDefault() ?? "";
        preview = TextTags.Strip(preview);
        if (preview.Length > 30) preview = preview[..30] + "…";
        stack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(preview) ? "（没有台词）" : preview,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 10.5,
            Foreground = Ui.Brush("DimBrush"),
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        card.Child = stack;
        Canvas.SetLeft(card, rect.Left);
        Canvas.SetTop(card, rect.Top);
        return card;
    }

    private async void RunAiCheck()
    {
        if (_structure.SceneCount == 0)
        {
            _aiResult.Text = "先写至少一个场景，再让 AI 检查。";
            return;
        }
        _aiButton.IsEnabled = false;
        _aiButton.Content = "检查中…";
        _aiResult.Text = "正在请求模型…";
        try
        {
            var summary = BuildAiSummary();
            var system = "你是专业的视觉小说结构编辑。根据用户给出的幕、场景、选项、结局和结构诊断，"
                         + "给出 3 条最具体、可执行的修改建议，每条一行，不要泛泛而谈，不要 Markdown。";
            _aiResult.Text = await AiClient.ChatAsync(AppState.Ai, system, summary);
        }
        catch (Exception ex)
        {
            _aiResult.Text = "AI 检查失败：" + ex.Message + "\n请到「AI 编剧」页配置模型接口。";
        }
        finally
        {
            _aiButton.IsEnabled = true;
            _aiButton.Content = "AI 检查结构";
        }
    }

    private string BuildAiSummary()
    {
        var analysis = Analyze();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("项目：" + (AppState.Current?.Title ?? "未命名"));
        sb.AppendLine($"结构：{_structure.Acts.Count} 幕 / {_structure.SceneCount} 场景 / {_structure.BranchCount} 分支 / {_structure.EndingCount} 结局");
        sb.AppendLine($"诊断：可达 {analysis.Reachable}/{analysis.Total}，死路 {analysis.Dead}，最长路线 {analysis.Longest}，未连接 {analysis.Unreachable.Count}，长段落 {analysis.LongScenes.Count}");
        sb.AppendLine("场景：");
        var count = 0;
        foreach (var act in _structure.Acts)
        {
            foreach (var scene in act.Scenes)
            {
                if (count++ >= 40)
                {
                    sb.AppendLine("…（更多场景省略）");
                    break;
                }
                var targets = scene.Choices.Select(choice => choice.Target)
                    .Concat(scene.Jumps)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var targetText = targets.Count == 0 ? "无出边" : string.Join(" / ", targets);
                sb.AppendLine($"- {act.Name} #{scene.Label}：{scene.DialogueCount} 句，选项 {scene.Choices.Count}，出边 {targetText}，{(scene.HasEnding ? "结局" : "")}");
            }
        }
        if (analysis.DeadScenes.Count > 0)
            sb.AppendLine("死路：" + string.Join("、", analysis.DeadScenes.Select(scene => "#" + scene.Label)));
        if (analysis.Unreachable.Count > 0)
            sb.AppendLine("未连接：" + string.Join("、", analysis.Unreachable.Select(scene => "#" + scene.Label)));
        return sb.ToString();
    }

    private void ToggleDiagnostics()
    {
        var show = _diagPanel.Visibility != Visibility.Visible;
        _diagPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _diagButton.Content = show ? "收起" : "诊断";
        Dispatcher.BeginInvoke(FitToWindow, DispatcherPriority.Loaded);
    }

    private sealed record StoryAnalysis(
        int Reachable,
        int Total,
        int Dead,
        int Longest,
        List<ScriptScene> Unreachable,
        List<ScriptScene> DeadScenes,
        List<ScriptScene> LongScenes);
}

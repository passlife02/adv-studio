using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AdvCore;
using ShapePath = System.Windows.Shapes.Path;
using IOPath = System.IO.Path;

namespace AdvStudio;

/// <summary>可增删、拖动、连线的剧情规划板；保存为 plot-plan.json，可生成 .adv 草案。</summary>
public sealed class PlotPlannerWindow : Window
{
    private readonly Canvas _canvas = new();
    private readonly ScrollViewer _scroll;
    private readonly StackPanel _inspector = new();
    private readonly TextBlock _stats;
    private readonly TextBlock _status;
    private readonly Dictionary<string, Border> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBlock> _cardTitles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TextBlock> _cardNotes = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _undo = new();
    private readonly List<string> _redo = new();
    private PlotPlan _plan = new();
    private string? _selectedId;
    private bool _connecting;
    private bool _loadingInspector;
    private bool _restoring;
    private bool _snap = true;
    private bool _textUndoPushed;
    private bool _dragPushed;
    private Button _undoButton = null!;
    private Button _redoButton = null!;
    private Button _snapButton = null!;
    private PlotBlock? _dragBlock;
    private Point _dragStart;
    private double _dragX;
    private double _dragY;
    private bool _dragged;

    public PlotPlannerWindow()
    {
        Title = "剧情规划";
        Width = 1220;
        Height = 800;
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
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Child = grid;

        var header = new Grid { Margin = new Thickness(22, 16, 22, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel();
        title.Children.Add(Ui.Text("剧情规划", "H1", 26));
        title.Children.Add(Ui.Text("用块描述事件和分支：拖动布局，选中后右侧编辑，点「连接」再点目标块建立路径", "DimText"));
        _stats = Ui.Text("", "DimText");
        _stats.Margin = new Thickness(0, 4, 0, 0);
        title.Children.Add(_stats);
        header.Children.Add(title);
        var close = Ui.MakeButton("关闭", "GhostButton", (_, _) => Close());
        close.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(close, 1);
        header.Children.Add(close);
        grid.Children.Add(header);

        var toolbar = new WrapPanel { Margin = new Thickness(18, 0, 18, 8) };
        Button Tool(string text, Action action, string? tip = null)
        {
            var button = Ui.MakeButton(text, "GhostButton", (_, _) => action());
            button.Height = 34;
            button.Padding = new Thickness(11, 0, 11, 0);
            button.Margin = new Thickness(0, 0, 6, 0);
            button.ToolTip = tip;
            return button;
        }
        toolbar.Children.Add(Tool("+ 事件", () => AddBlock("event"), "普通事件/场景"));
        toolbar.Children.Add(Tool("+ 选项", () => AddBlock("choice"), "选项分叉，可连多个目标"));
        toolbar.Children.Add(Tool("+ 结局", () => AddBlock("ending"), "END 结局"));
        toolbar.Children.Add(Tool("+ 演出", () => AddBlock("cg"), "CG / 演出节点"));
        var divider = new Border { Width = 1, Height = 26, Background = Ui.Brush("BorderBrush"), Margin = new Thickness(2, 4, 10, 0) };
        toolbar.Children.Add(divider);
        toolbar.Children.Add(Tool("连接", StartConnecting, "选中起点后点目标块"));
        toolbar.Children.Add(Tool("删除", DeleteSelected, "删除选中的块"));
        _undoButton = Tool("撤销", Undo, "Ctrl+Z");
        _redoButton = Tool("重做", Redo, "Ctrl+Y");
        toolbar.Children.Add(_undoButton);
        toolbar.Children.Add(_redoButton);
        _snapButton = Tool("吸附：开", ToggleSnap, "拖动时对齐 20px 网格");
        toolbar.Children.Add(_snapButton);
        toolbar.Children.Add(Tool("整理", AutoLayout, "按依赖深度重新排布块"));
        var divider2 = new Border { Width = 1, Height = 26, Background = Ui.Brush("BorderBrush"), Margin = new Thickness(2, 4, 10, 0) };
        toolbar.Children.Add(divider2);
        toolbar.Children.Add(Tool("从剧本导入", ImportFromScript, "用当前剧本重新生成规划块"));
        toolbar.Children.Add(Tool("生成草案", GenerateDraft, "生成 plot-plan.adv，不改 story.adv"));
        toolbar.Children.Add(Tool("保存", SavePlan, "Ctrl+S"));
        Grid.SetRow(toolbar, 1);
        grid.Children.Add(toolbar);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        _canvas.Background = GridBrush();
        _canvas.Width = 1800;
        _canvas.Height = 1100;
        _scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(8),
            Content = _canvas,
        };
        body.Children.Add(_scroll);

        var inspectorCard = new Border
        {
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(0, 0, 16, 0),
            Padding = new Thickness(14),
            VerticalAlignment = VerticalAlignment.Top,
            MaxHeight = 620,
        };
        var inspectorScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _inspector,
        };
        inspectorCard.Child = inspectorScroll;
        Grid.SetColumn(inspectorCard, 1);
        body.Children.Add(inspectorCard);
        Grid.SetRow(body, 2);
        grid.Children.Add(body);

        _status = Ui.Text("", "DimText", 11);
        _status.Margin = new Thickness(22, 4, 22, 10);
        Grid.SetRow(_status, 3);
        grid.Children.Add(_status);

        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (_connecting) { _connecting = false; SetStatus("已取消连接"); }
                else Close();
            }
            else if (e.Key == Key.Delete) DeleteSelected();
            else if (e.Key == Key.Z && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) Undo();
            else if (e.Key == Key.Y && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) Redo();
            else if (e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) SavePlan();
        };
        Loaded += (_, _) =>
        {
            LoadPlan();
            _undo.Clear();
            _redo.Clear();
            RebuildCanvas();
            RebuildInspector();
            UpdateHistoryButtons();
            SetStatus("拖动块布局；选中块后右侧编辑；先选起点再点「连接」，再点目标块。");
        };
    }

    private void LoadPlan()
    {
        if (AppState.Current == null) return;
        _plan = PlotPlanStore.Load(AppState.Current);
        PlotPlanStore.Save(AppState.Current, _plan);
    }

    private void SavePlan()
    {
        if (AppState.Current == null) return;
        PlotPlanStore.Save(AppState.Current, _plan);
        SetStatus("已保存 plot-plan.json");
        UpdateStats();
    }

    private void UpdateStats()
    {
        var links = _plan.Blocks.Sum(block => block.Targets.Count);
        var endings = _plan.Blocks.Count(block => block.Type == "ending");
        _stats.Text = $"{_plan.Blocks.Count} 块 · {links} 连接 · {endings} 结局";
    }

    private void SetStatus(string text) => _status.Text = text;

    private string Snapshot() => JsonSerializer.Serialize(_plan, ProjectStore.JsonOptions);

    private void PushUndo()
    {
        if (_restoring) return;
        var json = Snapshot();
        if (_undo.Count > 0 && _undo[^1] == json) return;
        _undo.Add(json);
        if (_undo.Count > 80) _undo.RemoveAt(0);
        _redo.Clear();
        UpdateHistoryButtons();
    }

    private void UpdateHistoryButtons()
    {
        if (_undoButton == null) return;
        _undoButton.IsEnabled = _undo.Count > 0;
        _redoButton.IsEnabled = _redo.Count > 0;
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        var current = Snapshot();
        var previous = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(current);
        Restore(previous);
        SetStatus("已撤销");
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        var current = Snapshot();
        var next = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(current);
        Restore(next);
        SetStatus("已重做");
    }

    private void Restore(string json)
    {
        _restoring = true;
        try
        {
            _plan = JsonSerializer.Deserialize<PlotPlan>(json, ProjectStore.JsonOptions) ?? new PlotPlan();
        }
        finally
        {
            _restoring = false;
        }
        if (_selectedId != null && _plan.Blocks.All(block => block.Id != _selectedId)) _selectedId = null;
        if (AppState.Current != null) PlotPlanStore.Save(AppState.Current, _plan);
        RebuildCanvas();
        RebuildInspector();
        UpdateHistoryButtons();
    }

    private void ToggleSnap()
    {
        _snap = !_snap;
        _snapButton.Content = _snap ? "吸附：开" : "吸附：关";
        SetStatus(_snap ? "吸附已开启：拖动会对齐到 20px 网格" : "吸附已关闭");
    }

    private static DrawingBrush GridBrush()
    {
        var group = new GeometryGroup();
        group.Children.Add(new LineGeometry(new Point(0, 20), new Point(20, 20)));
        group.Children.Add(new LineGeometry(new Point(20, 0), new Point(20, 20)));
        var drawing = new GeometryDrawing(null, new Pen(Ui.Brush("BorderBrush"), 1), group);
        return new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 20, 20),
            ViewportUnits = BrushMappingMode.Absolute,
        };
    }

    private void AutoLayout()
    {
        if (_plan.Blocks.Count == 0) return;
        PushUndo();
        var incoming = _plan.Blocks.ToDictionary(block => block.Id, _ => 0);
        foreach (var block in _plan.Blocks)
            foreach (var target in block.Targets)
                if (incoming.ContainsKey(target)) incoming[target]++;
        var roots = _plan.Blocks.Where(block => incoming[block.Id] == 0).ToList();
        if (roots.Count == 0) roots.Add(_plan.Blocks[0]);
        var layers = _plan.Blocks.ToDictionary(block => block.Id, _ => 0);
        for (var pass = 0; pass <= _plan.Blocks.Count; pass++)
        {
            foreach (var block in _plan.Blocks)
            {
                if (roots.Any(root => root.Id == block.Id)) layers[block.Id] = 0;
                foreach (var target in block.Targets)
                    if (layers.ContainsKey(target))
                        layers[target] = Math.Max(layers[target], Math.Min(_plan.Blocks.Count, layers[block.Id] + 1));
            }
        }
        var groups = _plan.Blocks
            .GroupBy(block => layers[block.Id])
            .OrderBy(group => group.Key)
            .ToList();
        foreach (var group in groups)
        {
            var row = 0;
            foreach (var block in group.OrderBy(item => item.Y).ThenBy(item => item.Title))
            {
                block.X = 40 + group.Key * 260;
                block.Y = 60 + row * 112;
                row++;
            }
        }
        SavePlan();
        RebuildCanvas();
        SetStatus("已按依赖深度整理布局");
    }

    private void AddBlock(string type)
    {
        var source = _plan.Blocks.FirstOrDefault(block => block.Id == _selectedId);
        var index = _plan.Blocks.Count;
        var title = type switch { "choice" => "新选项", "ending" => "新结局", "cg" => "新演出", _ => "新事件" };
        var block = new PlotBlock
        {
            Type = type,
            Title = title,
            Note = "",
            X = source == null ? 40 + index % 5 * 250 : source.X + 250,
            Y = source == null ? 60 + index / 5 * 112 : source.Y,
        };
        PushUndo();
        _plan.Blocks.Add(block);
        if (source != null && source.Type != "ending" && !source.Targets.Contains(block.Id))
            source.Targets.Add(block.Id);
        _selectedId = block.Id;
        SavePlan();
        RebuildCanvas();
        RebuildInspector();
        SetStatus($"已添加「{title}」" + (source == null ? "" : $"，并从「{source.Title}」连入"));
    }

    private void StartConnecting()
    {
        if (_selectedId == null)
        {
            SetStatus("先选中一个起点块。");
            return;
        }
        _connecting = true;
        SetStatus("连接模式：点目标块建立路径（Esc 取消）。");
        RebuildCanvas();
    }

    private void DeleteSelected()
    {
        if (_selectedId == null) return;
        var block = _plan.Blocks.FirstOrDefault(item => item.Id == _selectedId);
        if (block == null) return;
        PushUndo();
        _plan.Blocks.Remove(block);
        foreach (var other in _plan.Blocks) other.Targets.RemoveAll(id => id == block.Id);
        _plan.Blocks.RemoveAll(item => item.Id == block.Id);
        _selectedId = null;
        SavePlan();
        RebuildCanvas();
        RebuildInspector();
        SetStatus($"已删除「{block.Title}」");
    }

    private void ImportFromScript()
    {
        if (AppState.Current == null) return;
        if (_plan.Blocks.Count > 0)
        {
            var confirm = new ConfirmDialog("从剧本重新导入？",
                "会用当前 story.adv 重新生成规划块，覆盖现有的剧情规划（不会修改剧本）。",
                "重新导入")
            {
                Owner = this,
            };
            if (confirm.ShowDialog() != true) return;
        }
        PushUndo();
        _plan = PlotPlanStore.Import(AppState.Current);
        _selectedId = null;
        SavePlan();
        RebuildCanvas();
        RebuildInspector();
        SetStatus("已从剧本导入规划块。");
    }

    private void GenerateDraft()
    {
        if (AppState.Current == null) return;
        SavePlan();
        var path = IOPath.Combine(AppState.Current.Dir, PlotPlanStore.DraftFileName);
        File.WriteAllText(path, PlotPlanStore.GenerateAdv(_plan), Encoding.UTF8);
        SetStatus("已生成草案：" + PlotPlanStore.DraftFileName);
        MessageBox.Show("剧情草案已生成：\n" + path + "\n\n不会修改 story.adv。", "剧情规划",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void SelectBlock(PlotBlock block)
    {
        if (_connecting && _selectedId != null && _selectedId != block.Id)
        {
            var source = _plan.Blocks.FirstOrDefault(item => item.Id == _selectedId);
            if (source != null && !source.Targets.Contains(block.Id))
            {
                PushUndo();
                source.Targets.Add(block.Id);
                SavePlan();
                SetStatus($"已连接「{source.Title}」→「{block.Title}」");
            }
            _connecting = false;
            RebuildCanvas();
            RebuildInspector();
            return;
        }
        _selectedId = block.Id;
        RebuildCanvas();
        RebuildInspector();
    }

    private void RebuildCanvas()
    {
        _canvas.Children.Clear();
        _cards.Clear();
        _cardTitles.Clear();
        _cardNotes.Clear();
        if (_plan.Blocks.Count == 0)
        {
            _canvas.Children.Add(new TextBlock
            {
                Text = "还没有规划块。点上方「+ 事件」开始，或「从剧本导入」。",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 15,
                Foreground = Ui.Brush("DimBrush"),
                Margin = new Thickness(40, 60, 0, 0),
            });
            UpdateStats();
            return;
        }
        var maxX = _plan.Blocks.Max(block => block.X + 250);
        var maxY = _plan.Blocks.Max(block => block.Y + 140);
        _canvas.Width = Math.Max(1800, maxX + 100);
        _canvas.Height = Math.Max(1100, maxY + 100);

        var byId = _plan.Blocks.ToDictionary(block => block.Id);
        foreach (var block in _plan.Blocks)
        {
            foreach (var targetId in block.Targets.Distinct())
            {
                if (byId.TryGetValue(targetId, out var target))
                    DrawEdge(block, target);
            }
        }
        foreach (var block in _plan.Blocks)
        {
            var card = BuildCard(block);
            _cards[block.Id] = card;
            _canvas.Children.Add(card);
        }
        UpdateStats();
    }

    private void DrawEdge(PlotBlock from, PlotBlock to)
    {
        var start = new Point(from.X + 210, from.Y + 42);
        var end = new Point(to.X, to.Y + 42);
        var brush = TypeBrush(from.Type);
        var path = new ShapePath
        {
            Stroke = brush,
            StrokeThickness = 1.5,
            Opacity = 0.55,
            IsHitTestVisible = false,
        };
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, false, false);
            if (Math.Abs(start.X - end.X) < 1)
            {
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
        var dot = new Ellipse { Width = 5, Height = 5, Fill = brush, Opacity = 0.8, IsHitTestVisible = false };
        Canvas.SetLeft(dot, end.X - 2.5);
        Canvas.SetTop(dot, end.Y - 2.5);
        _canvas.Children.Add(dot);
    }

    private Border BuildCard(PlotBlock block)
    {
        var selected = block.Id == _selectedId;
        var color = TypeBrush(block.Type);
        var card = new Border
        {
            Width = 210,
            Height = 84,
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = selected ? Ui.Brush("Brand2Brush") : color,
            BorderThickness = new Thickness(selected ? 2 : 1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8, 12, 8),
            Cursor = Cursors.SizeAll,
            Tag = block,
            ToolTip = block.Note,
        };
        AutomationProperties.SetName(card, $"{TypeName(block.Type)} {block.Title}");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var stripe = new Border
        {
            Background = color,
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(0, 0, 8, 0),
        };
        grid.Children.Add(stripe);
        var stack = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(block.Title) ? "未命名" : block.Title,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = Ui.Brush("TextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _cardTitles[block.Id] = title;
        top.Children.Add(title);
        var type = new TextBlock
        {
            Text = TypeName(block.Type),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 9,
            Foreground = color,
        };
        Grid.SetColumn(type, 1);
        top.Children.Add(type);
        stack.Children.Add(top);
        var note = (block.Note ?? "").Replace("\r", " ").Replace("\n", " ");
        if (note.Length > 26) note = note[..26] + "…";
        var noteBlock = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(note) ? "（没有说明）" : note,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 10,
            Foreground = Ui.Brush("DimBrush"),
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _cardNotes[block.Id] = noteBlock;
        stack.Children.Add(noteBlock);
        stack.Children.Add(new TextBlock
        {
            Text = $"{block.Targets.Count} 条路径",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 9,
            Foreground = Ui.Brush("DimBrush"),
            Margin = new Thickness(0, 2, 0, 0),
        });
        Grid.SetColumn(stack, 1);
        grid.Children.Add(stack);
        card.Child = grid;
        Canvas.SetLeft(card, block.X);
        Canvas.SetTop(card, block.Y);
        card.MouseLeftButtonDown += Card_MouseDown;
        card.MouseMove += Card_MouseMove;
        card.MouseLeftButtonUp += Card_MouseUp;
        return card;
    }

    private void Card_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border card || card.Tag is not PlotBlock block) return;
        _dragBlock = block;
        _dragStart = e.GetPosition(_canvas);
        _dragX = block.X;
        _dragY = block.Y;
        _dragged = false;
        _dragPushed = false;
        card.CaptureMouse();
        e.Handled = true;
    }

    private void Card_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragBlock == null || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(_canvas);
        var dx = point.X - _dragStart.X;
        var dy = point.Y - _dragStart.Y;
        if (Math.Abs(dx) + Math.Abs(dy) < 4) return;
        if (!_dragPushed)
        {
            PushUndo();
            _dragPushed = true;
        }
        _dragged = true;
        var x = Math.Max(0, _dragX + dx);
        var y = Math.Max(0, _dragY + dy);
        if (_snap)
        {
            x = Math.Round(x / 20) * 20;
            y = Math.Round(y / 20) * 20;
        }
        _dragBlock.X = x;
        _dragBlock.Y = y;
        if (sender is Border card)
        {
            Canvas.SetLeft(card, _dragBlock.X);
            Canvas.SetTop(card, _dragBlock.Y);
        }
    }

    private void Card_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragBlock == null) return;
        var block = _dragBlock;
        _dragBlock = null;
        if (sender is Border card) card.ReleaseMouseCapture();
        if (_dragged)
        {
            SavePlan();
            RebuildCanvas();
            SetStatus($"已移动「{block.Title}」");
        }
        else
        {
            SelectBlock(block);
        }
        e.Handled = true;
    }

    private void RebuildInspector()
    {
        _loadingInspector = true;
        _textUndoPushed = false;
        _inspector.Children.Clear();
        var block = _plan.Blocks.FirstOrDefault(item => item.Id == _selectedId);
        if (block == null)
        {
            _inspector.Children.Add(Ui.Text("未选择块", "H2", 17));
            _inspector.Children.Add(Ui.Text("点画布上的块进行编辑；选中后可以连接、删除或修改类型。", "DimText", 11));
            _loadingInspector = false;
            return;
        }

        _inspector.Children.Add(Ui.Text("编辑块", "H2", 17));
        _inspector.Children.Add(Ui.Text("类型", "DimText", 10));
        var typeCombo = new ComboBox { Margin = new Thickness(0, 4, 0, 10), Height = 32 };
        foreach (var (value, label) in new[] { ("event", "事件 / 场景"), ("choice", "选项分支"), ("ending", "结局"), ("cg", "CG / 演出") })
            typeCombo.Items.Add(new ComboBoxItem { Content = label, Tag = value });
        typeCombo.SelectedIndex = block.Type switch { "choice" => 1, "ending" => 2, "cg" => 3, _ => 0 };
        typeCombo.SelectionChanged += (_, _) =>
        {
            if (_loadingInspector) return;
            if (typeCombo.SelectedItem is ComboBoxItem item && item.Tag is string value)
            {
                PushUndo();
                block.Type = value;
                SavePlan();
                RebuildCanvas();
            }
        };
        _inspector.Children.Add(typeCombo);

        _inspector.Children.Add(Ui.Text("标题", "DimText", 10));
        var titleBox = new TextBox
        {
            Text = block.Title,
            Style = (Style)Application.Current.Resources["InputBox"],
            Margin = new Thickness(0, 4, 0, 10),
        };
        titleBox.TextChanged += (_, _) =>
        {
            if (_loadingInspector) return;
            if (!_textUndoPushed)
            {
                PushUndo();
                _textUndoPushed = true;
            }
            block.Title = titleBox.Text;
            if (_cardTitles.TryGetValue(block.Id, out var cardTitle))
                cardTitle.Text = string.IsNullOrWhiteSpace(block.Title) ? "未命名" : block.Title;
            SavePlan();
        };
        _inspector.Children.Add(titleBox);

        _inspector.Children.Add(Ui.Text("说明 / 台词 / 备注", "DimText", 10));
        var noteBox = new TextBox
        {
            Text = block.Note,
            Style = (Style)Application.Current.Resources["InputBox"],
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            Height = 100,
            Margin = new Thickness(0, 4, 0, 10),
        };
        noteBox.TextChanged += (_, _) =>
        {
            if (_loadingInspector) return;
            if (!_textUndoPushed)
            {
                PushUndo();
                _textUndoPushed = true;
            }
            block.Note = noteBox.Text;
            if (_cardNotes.TryGetValue(block.Id, out var cardNote))
            {
                var preview = (block.Note ?? "").Replace("\r", " ").Replace("\n", " ");
                cardNote.Text = string.IsNullOrWhiteSpace(preview) ? "（没有说明）" : preview;
            }
            SavePlan();
        };
        _inspector.Children.Add(noteBox);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 10) };
        var connect = Ui.MakeButton("连接目标", "GhostButton", (_, _) => StartConnecting());
        connect.Margin = new Thickness(0, 0, 6, 0);
        connect.Height = 32;
        actions.Children.Add(connect);
        var delete = Ui.MakeButton("删除块", "GhostButton", (_, _) => DeleteSelected());
        delete.Height = 32;
        actions.Children.Add(delete);
        _inspector.Children.Add(actions);

        _inspector.Children.Add(Ui.Text($"出边（{block.Targets.Count}）", "DimText", 10));
        if (block.Targets.Count == 0)
            _inspector.Children.Add(Ui.Text("还没有连接。点「连接目标」，再点画布上的目标块。", "DimText", 10));
        foreach (var targetId in block.Targets.ToList())
        {
            var target = _plan.Blocks.FirstOrDefault(item => item.Id == targetId);
            var row = new Grid { Margin = new Thickness(0, 3, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock
            {
                Text = "→ " + (target?.Title ?? "（已删除）"),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 11,
                Foreground = Ui.Brush("Brand2Brush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            });
            var remove = new Button
            {
                Content = "×",
                Width = 24,
                Height = 22,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Ui.Brush("DimBrush"),
                Cursor = Cursors.Hand,
            };
            remove.Click += (_, _) =>
            {
                block.Targets.Remove(targetId);
                SavePlan();
                RebuildCanvas();
                RebuildInspector();
            };
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            _inspector.Children.Add(row);
        }
        _loadingInspector = false;
    }

    private static string TypeName(string type) => type switch
    {
        "choice" => "选项",
        "ending" => "结局",
        "cg" => "演出",
        _ => "事件",
    };

    private Brush TypeBrush(string type) => type switch
    {
        "choice" => Ui.Brush("Brand2Brush"),
        "ending" => Ui.Brush("BadBrush"),
        "cg" => Ui.Brush("OkBrush"),
        _ => Ui.Brush("BrandBrush"),
    };
}

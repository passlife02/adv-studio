using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using AdvCore;
using IOPath = System.IO.Path;

namespace AdvStudio.Pages;

/// <summary>演出时间轴：背景、角色、音效、特效的时间点排列，带实时预览和 .adv 片段生成。</summary>
public sealed class PerformancePage : UserControl
{
    private const double LabelWidth = 86;
    private const double SecondsWidth = 64;
    private const double RowHeight = 40;
    private const double RulerHeight = 30;

    private sealed class PreviewActor
    {
        public string Asset = "";
        public double FromPos = 0.5;
        public double ToPos = 0.5;
        public double MoveStart = -1;
        public double MoveDuration;
        public double ShowStart = -1;
        public double ShowDuration;
        public double AlphaFrom = 1;
        public double AlphaTo = 1;
        public double AlphaStart = -1;
        public double AlphaDuration = 1;
        public string AlphaEasing = "easeOut";
        public string Easing = "easeOut";
    }

    private readonly Canvas _timeline = new();
    private readonly Canvas _previewSprites = new() { Width = 356, Height = 200, IsHitTestVisible = false };
    private readonly Canvas _previewWorld = new() { Width = 356, Height = 200 };
    private readonly ScaleTransform _previewScale = new();
    private readonly TranslateTransform _previewTranslate = new();
    private readonly Canvas _previewStage = new();
    private readonly Image _previewBg = new() { Width = 356, Height = 200, Stretch = Stretch.UniformToFill };
    private readonly Border _previewDialogue;
    private readonly TextBlock _previewName;
    private readonly TextBlock _previewLine;
    private readonly Border _previewFlash = new()
    {
        Width = 356,
        Height = 200,
        Background = Brushes.White,
        Opacity = 0,
        IsHitTestVisible = false,
    };
    private readonly StackPanel _inspector = new();
    private readonly TextBlock _status;
    private readonly TextBlock _timeText;
    private readonly Slider _timeSlider;
    private readonly ComboBox _sceneCombo = new();
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<string, BitmapImage?> _imageCache = new(StringComparer.OrdinalIgnoreCase);
    private PerformanceTimeline _timelineData = new();
    private PerformanceEvent? _selected;
    private PerformanceEvent? _dragEvent;
    private Border? _playheadLine;
    private Point _dragOrigin;
    private double _dragTime;
    private bool _dragged;
    private double _playhead;
    private bool _playing;
    private bool _updatingSlider;
    private List<AssetInfo> _assets = new();

    public PerformancePage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel { Margin = new Thickness(2, 0, 0, 10) };
        header.Children.Add(Ui.Text("演出时间轴", "H1", 28));
        header.Children.Add(Ui.Text("把背景、角色、音效、闪光/震动排到时间线上；右侧实时预览，导出 performance.adv 片段", "DimText"));
        root.Children.Add(header);

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        Button Tool(string text, Action action, string? tip = null)
        {
            var button = Ui.MakeButton(text, "GhostButton", (_, _) => action());
            button.Height = 34;
            button.Padding = new Thickness(10, 0, 10, 0);
            button.Margin = new Thickness(0, 0, 6, 0);
            button.ToolTip = tip;
            return button;
        }
        toolbar.Children.Add(new TextBlock
        {
            Text = "场景",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = Ui.Brush("DimBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        });
        _sceneCombo.Width = 150;
        _sceneCombo.Height = 34;
        _sceneCombo.Margin = new Thickness(0, 0, 6, 0);
        _sceneCombo.FontSize = 11;
        AutomationProperties.SetName(_sceneCombo, "导入场景");
        toolbar.Children.Add(_sceneCombo);
        toolbar.Children.Add(Tool("导入场景", ImportScene, "把场景里的背景/立绘/音效/特效转成时间轴事件（覆盖当前时间轴）"));
        var importDivider = new Border { Width = 1, Height = 26, Background = Ui.Brush("BorderBrush"), Margin = new Thickness(2, 4, 8, 0) };
        toolbar.Children.Add(importDivider);
        toolbar.Children.Add(Tool("+ 背景", () => AddEvent("bg"), "在播放头添加背景"));
        toolbar.Children.Add(Tool("+ 角色", () => AddEvent("show"), "添加立绘"));
        toolbar.Children.Add(Tool("+ 隐藏", () => AddEvent("hide"), "隐藏立绘"));
        toolbar.Children.Add(Tool("+ 移动", () => AddEvent("move"), "移动立绘"));
        toolbar.Children.Add(Tool("+ 音效", () => AddEvent("se"), "添加音效"));
        toolbar.Children.Add(Tool("+ BGM", () => AddEvent("bgm"), "添加背景音乐"));
        toolbar.Children.Add(Tool("+ 台词", () => AddEvent("say"), "添加台词/旁白"));
        toolbar.Children.Add(Tool("+ 镜头", () => AddEvent("camera"), "添加镜头缩放/平移"));
        toolbar.Children.Add(Tool("+ 透明", () => AddEvent("alpha"), "添加透明度变化"));
        toolbar.Children.Add(Tool("+ 闪光", () => AddEvent("flash"), "添加闪白"));
        toolbar.Children.Add(Tool("+ 震动", () => AddEvent("shake"), "添加屏幕震动"));
        toolbar.Children.Add(Tool("+ 等待", () => AddEvent("wait"), "添加等待"));
        var divider = new Border { Width = 1, Height = 26, Background = Ui.Brush("BorderBrush"), Margin = new Thickness(2, 4, 8, 0) };
        toolbar.Children.Add(divider);
        var play = Tool("▶ 播放", TogglePlay, "空格播放/暂停");
        toolbar.Children.Add(play);
        toolbar.Children.Add(Tool("生成片段", GenerateDraft, "输出 performance.adv，不改 story.adv"));
        toolbar.Children.Add(Tool("清空", Clear, "清空当前时间轴"));
        Grid.SetRow(toolbar, 1);
        root.Children.Add(toolbar);

        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(380) });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var bottom = new Grid();
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });

        var timelineCard = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 0, 10),
        };
        _timeline.Background = Brushes.Transparent;
        _timeline.MouseLeftButtonDown += Timeline_MouseDown;
        var timelineScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _timeline,
        };
        timelineCard.Child = timelineScroll;
        Grid.SetRow(timelineCard, 0);
        body.Children.Add(timelineCard);

        var previewCard = new Border
        {
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 12, 0),
        };
        var previewStack = new StackPanel();
        var stage = new Border
        {
            Width = 356,
            Height = 200,
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _previewStage.Width = 356;
        _previewStage.Height = 200;
        _previewStage.Background = Brushes.Black;
        _previewStage.RenderTransform = new TranslateTransform();
        var previewTransform = new TransformGroup();
        previewTransform.Children.Add(_previewScale);
        previewTransform.Children.Add(_previewTranslate);
        _previewWorld.RenderTransformOrigin = new Point(0.5, 0.5);
        _previewWorld.RenderTransform = previewTransform;
        _previewWorld.Children.Add(_previewBg);
        _previewWorld.Children.Add(_previewSprites);
        _previewStage.Children.Add(_previewWorld);
        _previewName = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD9, 0xA0)),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        _previewLine = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 34,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var dialogueStack = new StackPanel();
        dialogueStack.Children.Add(_previewName);
        dialogueStack.Children.Add(_previewLine);
        _previewDialogue = new Border
        {
            Width = 332,
            Height = 60,
            Background = new SolidColorBrush(Color.FromArgb(210, 8, 12, 20)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Child = dialogueStack,
        };
        Canvas.SetLeft(_previewDialogue, 12);
        Canvas.SetTop(_previewDialogue, 130);
        _previewStage.Children.Add(_previewDialogue);
        _previewStage.Children.Add(_previewFlash);
        stage.Child = _previewStage;
        previewStack.Children.Add(stage);
        var timeRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        timeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        timeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _timeSlider = new Slider { Minimum = 0, Maximum = 12, Value = 0, IsMoveToPointEnabled = true };
        _timeSlider.ValueChanged += (_, _) =>
        {
            if (_updatingSlider) return;
            _playhead = _timeSlider.Value;
            UpdatePreview();
            UpdatePlayheadLine();
            UpdateTimeText();
        };
        timeRow.Children.Add(_timeSlider);
        _timeText = Ui.Text("0.00s", "DimText", 11);
        _timeText.Margin = new Thickness(10, 0, 0, 0);
        Grid.SetColumn(_timeText, 1);
        timeRow.Children.Add(_timeText);
        previewStack.Children.Add(timeRow);
        previewStack.Children.Add(Ui.Text("音频事件只显示在时间线上，预览不播放声音。", "DimText", 10));
        previewCard.Child = previewStack;
        bottom.Children.Add(previewCard);

        var inspectorCard = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            VerticalAlignment = VerticalAlignment.Top,
            MaxHeight = 286,
        };
        var inspectorScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _inspector,
        };
        inspectorCard.Child = inspectorScroll;
        Grid.SetColumn(inspectorCard, 1);
        bottom.Children.Add(inspectorCard);
        Grid.SetRow(bottom, 1);
        body.Children.Add(bottom);
        Grid.SetRow(body, 2);
        root.Children.Add(body);

        _status = Ui.Text("", "DimText", 11);
        _status.Margin = new Thickness(2, 6, 0, 0);
        Grid.SetRow(_status, 3);
        root.Children.Add(_status);
        Content = root;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => TickPlayback();

        Loaded += (_, _) =>
        {
            Reload();
            Focusable = true;
            Focus();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Space)
            {
                TogglePlay();
                e.Handled = true;
            }
            else if (e.Key == Key.Delete)
            {
                DeleteSelected();
                e.Handled = true;
            }
        };
    }

    private void Reload()
    {
        if (AppState.Current == null) return;
        _assets = AppState.Store.ListAssets(AppState.Current).ToList();
        _sceneCombo.Items.Clear();
        var structure = ScriptStructure.Parse(AppState.Current.Script);
        foreach (var scene in structure.Scenes) _sceneCombo.Items.Add(scene.Label);
        if (_sceneCombo.Items.Count > 0) _sceneCombo.SelectedIndex = 0;
        _timelineData = PerformanceStore.Load(AppState.Current);
        _playhead = 0;
        _timeSlider.Maximum = Math.Max(4, _timelineData.Length);
        RedrawTimeline();
        RebuildInspector();
        UpdatePreview();
        UpdateTimeText();
        SetStatus($"{_timelineData.Events.Count} 个事件 · 选中事件后可改时间/资源；拖动事件改时间；空格试听动画。");
    }

    private void ImportScene()
    {
        if (AppState.Current == null || _sceneCombo.SelectedItem is not string label) return;
        var structure = ScriptStructure.Parse(AppState.Current.Script);
        var scene = structure.Find(label);
        if (scene == null) return;
        if (_timelineData.Events.Count > 0)
        {
            var confirm = new ConfirmDialog("替换当前时间轴？",
                $"会把当前 {_timelineData.Events.Count} 个事件替换为场景 #{label} 的演出事件。",
                "导入")
            {
                Owner = Window.GetWindow(this),
            };
            if (confirm.ShowDialog() != true) return;
        }
        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n');
        var scenes = structure.Scenes.OrderBy(item => item.Line).ToList();
        var index = scenes.IndexOf(scene);
        var endLine = index + 1 < scenes.Count ? scenes[index + 1].Line - 1 : lines.Length;
        var events = new List<PerformanceEvent>();
        var time = 0.0;
        for (var i = scene.Line - 1; i < Math.Min(endLine, lines.Length); i++)
        {
            var raw = lines[i].Trim();
            if (raw.Length == 0 || raw.StartsWith('#') || raw.StartsWith("[")) continue;
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var kind = parts[0].ToLowerInvariant();
            string? Arg(int at) => parts.Length > at ? parts[at].Trim('"') : null;
            string? Kw(string key) => parts.FirstOrDefault(part =>
                part.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))?[(key.Length + 1)..].Trim('"');
            var fade = ParseDouble(Kw("fade"), 0.4);
            switch (kind)
            {
                case "@bg":
                {
                    var asset = ResolveAsset("bg", Arg(1) ?? "");
                    if (asset.Length > 0)
                        events.Add(new PerformanceEvent { Kind = "bg", Time = time, Duration = fade, Asset = asset });
                    time += 0.45;
                    break;
                }
                case "@show":
                {
                    var role = Arg(1) ?? "";
                    var castStem = structure.Cast.TryGetValue(role, out var cast) ? cast : role;
                    var expression = parts.Skip(2).FirstOrDefault(part => !part.Contains('='));
                    var asset = expression == null ? "" : ResolveAsset("chara", expression);
                    if (asset.Length == 0 && expression != null)
                        asset = ResolveAsset("chara", castStem + "_" + expression);
                    if (asset.Length == 0) asset = ResolveAsset("chara", castStem);
                    events.Add(new PerformanceEvent
                    {
                        Kind = "show",
                        Time = time,
                        Duration = fade,
                        Asset = asset.Length > 0 ? asset : castStem,
                        Character = role,
                        Position = Kw("pos") ?? "center",
                        Easing = Kw("ease") ?? "easeOut",
                    });
                    time += 0.35;
                    break;
                }
                case "@hide":
                {
                    events.Add(new PerformanceEvent
                    {
                        Kind = "hide",
                        Time = time,
                        Duration = fade,
                        Character = Arg(1) ?? "",
                        Easing = Kw("ease") ?? "easeOut",
                    });
                    time += 0.25;
                    break;
                }
                case "@move":
                {
                    var moveDuration = ParseDouble(Kw("dur"), fade);
                    events.Add(new PerformanceEvent
                    {
                        Kind = "move",
                        Time = time,
                        Duration = moveDuration,
                        Character = Arg(1) ?? "",
                        Position = Kw("pos") ?? "center",
                        Easing = Kw("ease") ?? "easeOut",
                    });
                    time += 0.3;
                    break;
                }
                case "@bgm":
                {
                    var asset = ResolveAsset("bgm", Arg(1) ?? "");
                    if (asset.Length > 0)
                        events.Add(new PerformanceEvent { Kind = "bgm", Time = time, Duration = fade, Asset = asset });
                    time += 0.2;
                    break;
                }
                case "@se":
                {
                    var asset = ResolveAsset("se", Arg(1) ?? "");
                    if (asset.Length > 0)
                        events.Add(new PerformanceEvent { Kind = "se", Time = time, Duration = 0.2, Asset = asset });
                    time += 0.15;
                    break;
                }
                case "@flash":
                {
                    var duration = ParseDouble(Arg(1) ?? Kw("sec"), 0.25);
                    events.Add(new PerformanceEvent { Kind = "flash", Time = time, Duration = duration });
                    time += duration;
                    break;
                }
                case "@shake":
                {
                    var duration = ParseDouble(Arg(1) ?? Kw("sec"), 0.25);
                    events.Add(new PerformanceEvent { Kind = "shake", Time = time, Duration = duration });
                    time += duration;
                    break;
                }
                case "@alpha":
                {
                    events.Add(new PerformanceEvent
                    {
                        Kind = "alpha",
                        Time = time,
                        Duration = fade,
                        Character = Arg(1) ?? "world",
                        Opacity = ParseDouble(Arg(2), 1),
                        Easing = Kw("ease") ?? "easeOut",
                    });
                    time += 0.2;
                    break;
                }
                case "@camera":
                {
                    var cameraDuration = ParseDouble(Kw("dur"), 0.8);
                    events.Add(new PerformanceEvent
                    {
                        Kind = "camera",
                        Time = time,
                        Duration = cameraDuration,
                        Zoom = ParseDouble(Kw("zoom"), 1),
                        PanX = ParseDouble(Kw("x"), 0),
                        PanY = ParseDouble(Kw("y"), 0),
                        Easing = Kw("ease") ?? "easeOut",
                    });
                    time += 0.4;
                    break;
                }
                case "@wait":
                {
                    var duration = ParseDouble(Arg(1), 0.5);
                    events.Add(new PerformanceEvent { Kind = "wait", Time = time, Duration = duration });
                    time += duration;
                    break;
                }
                default:
                    if (!kind.StartsWith('@') && !raw.StartsWith('-'))
                    {
                        var split = raw.IndexOfAny(new[] { '：', ':' });
                        var role = split > 0 ? raw[..split].Trim() : "";
                        var text = split > 0 ? raw[(split + 1)..].Trim()
                            : split == 0 ? raw[1..].Trim()
                            : raw;
                        if (text.Length > 0)
                        {
                            var duration = Math.Clamp(0.9 + text.Length * 0.055, 1.2, 4.5);
                            events.Add(new PerformanceEvent
                            {
                                Kind = "say",
                                Time = time,
                                Duration = duration,
                                Character = role,
                                Text = text,
                            });
                            time += duration;
                        }
                    }
                    break;
            }
        }
        _timelineData = new PerformanceTimeline
        {
            Length = Math.Max(12, time + 2),
            Events = events,
        };
        _selected = null;
        _playhead = 0;
        _timeSlider.Maximum = Math.Max(4, _timelineData.Length);
        Save();
        RedrawTimeline();
        RebuildInspector();
        UpdatePreview();
        UpdateTimeText();
        SetStatus($"已从 #{label} 导入 {events.Count} 个演出事件");
    }

    private string ResolveAsset(string kind, string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var name = IOPath.GetFileNameWithoutExtension(raw.Trim('"'));
        var asset = _assets.FirstOrDefault(item => item.Kind == kind &&
            (item.Rel.Equals(raw, StringComparison.OrdinalIgnoreCase) ||
             item.Name.Equals(raw, StringComparison.OrdinalIgnoreCase) ||
             item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        return asset?.Rel ?? "";
    }

    private static double ParseDouble(string? text, double fallback)
        => double.TryParse(text, out var value) ? value : fallback;

    private void AddEvent(string kind)
    {
        if (AppState.Current == null) return;
        var ev = new PerformanceEvent
        {
            Kind = kind,
            Time = Math.Round(Math.Clamp(_playhead, 0, _timelineData.Length), 2),
            Duration = kind is "flash" or "shake" ? 0.3 : kind == "wait" ? 1 : 0.5,
        };
        if (kind == "bg") ev.Asset = FirstAsset("bg");
        else if (kind is "show" or "hide" or "move")
        {
            ev.Asset = FirstAsset("chara");
            ev.Character = AssetName(ev.Asset);
        }
        else if (kind == "se") ev.Asset = FirstAsset("se");
        else if (kind == "bgm") ev.Asset = FirstAsset("bgm");
        else if (kind == "say")
        {
            ev.Text = "新台词";
            ev.Duration = 2;
        }
        else if (kind == "camera")
        {
            ev.Zoom = 1.15;
            ev.Duration = 1;
        }
        else if (kind == "alpha")
        {
            ev.Character = "world";
            ev.Opacity = 0.3;
            ev.Duration = 0.5;
        }
        _timelineData.Events.Add(ev);
        _timelineData.Length = Math.Max(_timelineData.Length, ev.Time + 3);
        _selected = ev;
        _timeSlider.Maximum = Math.Max(4, _timelineData.Length);
        Save();
        RedrawTimeline();
        RebuildInspector();
        UpdatePreview();
        SetStatus($"已添加 {KindName(kind)} @ {ev.Time:0.00}s");
    }

    private void TogglePlay()
    {
        _playing = !_playing;
        if (_playing)
        {
            if (_playhead >= _timelineData.Length) _playhead = 0;
            _timer.Start();
            SetStatus("播放中…空格暂停");
        }
        else
        {
            _timer.Stop();
            SetStatus("已暂停");
        }
    }

    private void TickPlayback()
    {
        _playhead += 0.033;
        if (_playhead >= _timelineData.Length)
        {
            _playhead = _timelineData.Length;
            _playing = false;
            _timer.Stop();
        }
        UpdatePreview();
        UpdatePlayheadLine();
        UpdateTimeText();
    }

    private void UpdateTimeText()
    {
        _timeText.Text = $"{_playhead:0.00}s / {_timelineData.Length:0.0}s";
        _updatingSlider = true;
        _timeSlider.Value = Math.Clamp(_playhead, 0, _timeSlider.Maximum);
        _updatingSlider = false;
    }

    private void UpdatePlayheadLine()
    {
        if (_playheadLine == null) return;
        Canvas.SetLeft(_playheadLine, LabelWidth + _playhead * SecondsWidth);
    }

    private void RedrawTimeline()
    {
        _timeline.Children.Clear();
        _playheadLine = null;
        _timeline.Width = Math.Max(720, LabelWidth + _timelineData.Length * SecondsWidth + 50);
        _timeline.Height = RulerHeight + RowHeight * 7 + 20;
        var gridBrush = Ui.Brush("BorderBrush");
        for (var second = 0; second <= Math.Ceiling(_timelineData.Length); second++)
        {
            var x = LabelWidth + second * SecondsWidth;
            _timeline.Children.Add(new Line
            {
                X1 = x, Y1 = 18, X2 = x, Y2 = _timeline.Height - 10,
                Stroke = gridBrush,
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 2, 4 },
            });
            _timeline.Children.Add(new TextBlock
            {
                Text = second + "s",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 9,
                Foreground = Ui.Brush("DimBrush"),
                Margin = new Thickness(x + 3, 2, 0, 0),
            });
        }
        var tracks = new[] { "背景", "角色", "特效", "音频", "台词", "镜头", "透明" };
        for (var row = 0; row < tracks.Length; row++)
        {
            var y = RulerHeight + row * RowHeight;
            _timeline.Children.Add(new TextBlock
            {
                Text = tracks[row],
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Ui.Brush("DimBrush"),
                Margin = new Thickness(8, y + 17, 0, 0),
            });
            _timeline.Children.Add(new Line
            {
                X1 = 0, Y1 = y + RowHeight - 1, X2 = _timeline.Width, Y2 = y + RowHeight - 1,
                Stroke = gridBrush,
                StrokeThickness = 1,
            });
        }
        foreach (var ev in _timelineData.Events)
        {
            var row = TrackOf(ev.Kind);
            var chip = BuildChip(ev);
            Canvas.SetLeft(chip, LabelWidth + ev.Time * SecondsWidth);
            Canvas.SetTop(chip, RulerHeight + row * RowHeight + 12);
            _timeline.Children.Add(chip);
        }
        _playheadLine = new Border
        {
            Width = 2,
            Height = _timeline.Height - 20,
            Background = Ui.Brush("Brand2Brush"),
            IsHitTestVisible = false,
        };
        Canvas.SetTop(_playheadLine, 10);
        _timeline.Children.Add(_playheadLine);
        UpdatePlayheadLine();
    }

    private Border BuildChip(PerformanceEvent ev)
    {
        var selected = ReferenceEquals(ev, _selected);
        var color = KindBrush(ev.Kind);
        var chip = new Border
        {
            Width = Math.Max(86, Math.Min(160, 38 + ev.Duration * SecondsWidth)),
            Height = 32,
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = selected ? Ui.Brush("BrandBrush") : color,
            BorderThickness = new Thickness(selected ? 2 : 1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(7, 0, 7, 0),
            Cursor = Cursors.SizeWE,
            Tag = ev,
            ToolTip = ChipText(ev),
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new TextBlock
        {
            Text = KindName(ev.Kind),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 9,
            FontWeight = FontWeights.SemiBold,
            Foreground = color,
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        row.Children.Add(new TextBlock
        {
            Text = ChipText(ev),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 10,
            Foreground = Ui.Brush("TextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });
        chip.Child = row;
        chip.MouseLeftButtonDown += Chip_MouseDown;
        chip.MouseMove += Chip_MouseMove;
        chip.MouseLeftButtonUp += Chip_MouseUp;
        return chip;
    }

    private void Chip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border chip || chip.Tag is not PerformanceEvent ev) return;
        _selected = ev;
        _dragEvent = ev;
        _dragged = false;
        _dragOrigin = e.GetPosition(_timeline);
        _dragTime = ev.Time;
        chip.CaptureMouse();
        RebuildInspector();
        e.Handled = true;
    }

    private void Chip_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragEvent == null || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(_timeline);
        var dx = point.X - _dragOrigin.X;
        if (Math.Abs(dx) < 3) return;
        _dragged = true;
        _dragEvent.Time = Math.Clamp(Math.Round((_dragTime + dx / SecondsWidth) * 10) / 10, 0, _timelineData.Length);
        if (sender is Border chip) Canvas.SetLeft(chip, LabelWidth + _dragEvent.Time * SecondsWidth);
    }

    private void Chip_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragEvent == null) return;
        var ev = _dragEvent;
        _dragEvent = null;
        if (sender is Border chip) chip.ReleaseMouseCapture();
        if (_dragged)
        {
            Save();
            RedrawTimeline();
            RebuildInspector();
            UpdatePreview();
            SetStatus($"已移动 {KindName(ev.Kind)} 到 {ev.Time:0.00}s");
        }
        e.Handled = true;
    }

    private void Timeline_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, _timeline)) return;
        var point = e.GetPosition(_timeline);
        if (point.X < LabelWidth) return;
        _playhead = Math.Clamp((point.X - LabelWidth) / SecondsWidth, 0, _timelineData.Length);
        _selected = null;
        UpdatePreview();
        UpdatePlayheadLine();
        UpdateTimeText();
        RebuildInspector();
        RedrawTimeline();
    }

    private void RebuildInspector()
    {
        _inspector.Children.Clear();
        if (_selected == null)
        {
            _inspector.Children.Add(Ui.Text("未选择事件", "H2", 16));
            _inspector.Children.Add(Ui.Text("点时间线上的事件块编辑；拖动块改变发生时间。", "DimText", 10));
            return;
        }
        var ev = _selected;
        _inspector.Children.Add(Ui.Text("编辑事件", "H2", 16));
        _inspector.Children.Add(Ui.Text(KindName(ev.Kind), "DimText", 11));
        _inspector.Children.Add(Ui.Text("时间（秒）", "DimText", 10));
        var timeBox = InspectorBox(ev.Time.ToString("0.00"));
        timeBox.LostFocus += (_, _) =>
        {
            if (double.TryParse(timeBox.Text, out var value))
            {
                ev.Time = Math.Clamp(value, 0, _timelineData.Length);
                Save();
                RedrawTimeline();
                UpdatePreview();
            }
        };
        _inspector.Children.Add(timeBox);
        _inspector.Children.Add(Ui.Text("时长 / 淡入秒数", "DimText", 10));
        var durationBox = InspectorBox(ev.Duration.ToString("0.00"));
        durationBox.LostFocus += (_, _) =>
        {
            if (double.TryParse(durationBox.Text, out var value))
            {
                ev.Duration = Math.Clamp(value, 0.05, 10);
                Save();
                RedrawTimeline();
                UpdatePreview();
            }
        };
        _inspector.Children.Add(durationBox);

        if (ev.Kind is "show" or "hide" or "move" or "say" or "alpha")
        {
            _inspector.Children.Add(Ui.Text("角色名", "DimText", 10));
            var characterBox = InspectorBox(ev.Character);
            characterBox.TextChanged += (_, _) => { ev.Character = characterBox.Text.Trim(); Save(); };
            _inspector.Children.Add(characterBox);
        }
        if (ev.Kind == "say")
        {
            _inspector.Children.Add(Ui.Text("台词 / 旁白", "DimText", 10));
            var textBox = new TextBox
            {
                Text = ev.Text,
                Style = (Style)Application.Current.Resources["InputBox"],
                FontSize = 11,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                Height = 86,
                Margin = new Thickness(0, 4, 0, 10),
                VerticalContentAlignment = VerticalAlignment.Top,
                Padding = new Thickness(10, 7, 10, 7),
            };
            textBox.TextChanged += (_, _) => { ev.Text = textBox.Text; Save(); };
            textBox.LostFocus += (_, _) => { RedrawTimeline(); UpdatePreview(); };
            _inspector.Children.Add(textBox);
        }
        if (ev.Kind == "alpha")
        {
            _inspector.Children.Add(Ui.Text("透明度 0–1", "DimText", 10));
            var opacityBox = InspectorBox(ev.Opacity.ToString("0.##"));
            opacityBox.LostFocus += (_, _) =>
            {
                if (double.TryParse(opacityBox.Text, out var value))
                {
                    ev.Opacity = Math.Clamp(value, 0, 1);
                    Save();
                    UpdatePreview();
                    RedrawTimeline();
                }
            };
            _inspector.Children.Add(opacityBox);
        }
        var assetKind = ev.Kind switch
        {
            "bg" => "bg",
            "show" or "hide" or "move" => "chara",
            "se" => "se",
            "bgm" => "bgm",
            _ => null,
        };
        if (assetKind != null)
        {
            _inspector.Children.Add(Ui.Text("资源", "DimText", 10));
            var combo = new ComboBox { Height = 32, Margin = new Thickness(0, 4, 0, 10), FontSize = 11 };
            var options = _assets.Where(asset => asset.Kind == assetKind).ToList();
            foreach (var asset in options) combo.Items.Add(asset.Rel);
            combo.SelectedItem = ev.Asset;
            combo.SelectionChanged += (_, _) =>
            {
                if (combo.SelectedItem is not string rel) return;
                ev.Asset = rel;
                if (ev.Kind is "show" or "hide" or "move" && string.IsNullOrWhiteSpace(ev.Character))
                    ev.Character = AssetName(rel);
                Save();
                RedrawTimeline();
                UpdatePreview();
                RebuildInspector();
            };
            _inspector.Children.Add(combo);
        }
        if (ev.Kind is "show" or "move")
        {
            _inspector.Children.Add(Ui.Text("位置", "DimText", 10));
            var pos = new ComboBox { Height = 32, Margin = new Thickness(0, 4, 0, 10), FontSize = 11 };
            pos.Items.Add("left");
            pos.Items.Add("center");
            pos.Items.Add("right");
            pos.SelectedItem = ev.Position;
            pos.SelectionChanged += (_, _) =>
            {
                if (pos.SelectedItem is string value)
                {
                    ev.Position = value;
                    Save();
                    UpdatePreview();
                }
            };
            _inspector.Children.Add(pos);
        }
        if (ev.Kind == "camera")
        {
            _inspector.Children.Add(Ui.Text("缩放", "DimText", 10));
            var zoomBox = InspectorBox(ev.Zoom.ToString("0.##"));
            zoomBox.LostFocus += (_, _) =>
            {
                if (double.TryParse(zoomBox.Text, out var value))
                {
                    ev.Zoom = Math.Clamp(value, 0.5, 4);
                    Save();
                    UpdatePreview();
                    RedrawTimeline();
                }
            };
            _inspector.Children.Add(zoomBox);
            _inspector.Children.Add(Ui.Text("平移 X / Y", "DimText", 10));
            var panRow = new Grid { Margin = new Thickness(0, 4, 0, 10) };
            panRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            panRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var panXBox = InspectorBox(ev.PanX.ToString("0"));
            panXBox.Margin = new Thickness(0, 0, 4, 0);
            panXBox.LostFocus += (_, _) =>
            {
                if (double.TryParse(panXBox.Text, out var value))
                {
                    ev.PanX = value;
                    Save();
                    UpdatePreview();
                }
            };
            var panYBox = InspectorBox(ev.PanY.ToString("0"));
            panYBox.Margin = new Thickness(4, 0, 0, 0);
            panYBox.LostFocus += (_, _) =>
            {
                if (double.TryParse(panYBox.Text, out var value))
                {
                    ev.PanY = value;
                    Save();
                    UpdatePreview();
                }
            };
            Grid.SetColumn(panXBox, 0);
            Grid.SetColumn(panYBox, 1);
            panRow.Children.Add(panXBox);
            panRow.Children.Add(panYBox);
            _inspector.Children.Add(panRow);
        }
        if (ev.Kind is "show" or "move" or "camera" or "alpha")
        {
            _inspector.Children.Add(Ui.Text("缓动", "DimText", 10));
            var ease = new ComboBox { Height = 32, Margin = new Thickness(0, 4, 0, 10), FontSize = 11 };
            ease.Items.Add("linear");
            ease.Items.Add("easeIn");
            ease.Items.Add("easeOut");
            ease.Items.Add("easeInOut");
            ease.SelectedItem = string.IsNullOrWhiteSpace(ev.Easing) ? "easeOut" : ev.Easing;
            ease.SelectionChanged += (_, _) =>
            {
                if (ease.SelectedItem is string value)
                {
                    ev.Easing = value;
                    Save();
                    UpdatePreview();
                }
            };
            _inspector.Children.Add(ease);
        }
        var delete = Ui.MakeButton("删除事件", "GhostButton", (_, _) => DeleteSelected());
        delete.Margin = new Thickness(0, 8, 0, 0);
        delete.HorizontalAlignment = HorizontalAlignment.Left;
        _inspector.Children.Add(delete);
    }

    private TextBox InspectorBox(string value)
    {
        return new TextBox
        {
            Text = value,
            Style = (Style)Application.Current.Resources["InputBox"],
            FontSize = 12,
            Margin = new Thickness(0, 4, 0, 10),
        };
    }

    private void DeleteSelected()
    {
        if (_selected == null) return;
        _timelineData.Events.Remove(_selected);
        _selected = null;
        Save();
        RedrawTimeline();
        RebuildInspector();
        UpdatePreview();
        SetStatus("已删除事件");
    }

    private void Clear()
    {
        if (MessageBox.Show("清空演出时间轴？", "ADV Studio", MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _timelineData = new PerformanceTimeline();
        _selected = null;
        Save();
        RedrawTimeline();
        RebuildInspector();
        UpdatePreview();
        SetStatus("时间轴已清空");
    }

    private void GenerateDraft()
    {
        if (AppState.Current == null) return;
        Save();
        var path = IOPath.Combine(AppState.Current.Dir, PerformanceStore.DraftFileName);
        File.WriteAllText(path, PerformanceStore.GenerateAdv(_timelineData), System.Text.Encoding.UTF8);
        SetStatus("已生成 performance.adv");
        MessageBox.Show("演出片段已生成：\n" + path + "\n\n不会修改 story.adv。", "演出时间轴",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void Save()
    {
        if (AppState.Current != null) PerformanceStore.Save(AppState.Current, _timelineData);
    }

    private void UpdatePreview()
    {
        _previewSprites.Children.Clear();
        _previewFlash.Opacity = 0;
        _previewDialogue.Visibility = Visibility.Collapsed;
        ((TranslateTransform)_previewStage.RenderTransform).X = 0;
        ((TranslateTransform)_previewStage.RenderTransform).Y = 0;
        var time = _playhead;
        var ordered = _timelineData.Events.OrderBy(item => item.Time).ToList();
        ApplyPreviewCamera(ordered, time);
        var bg = ordered.LastOrDefault(item => item.Kind == "bg" && item.Time <= time);
        _previewBg.Source = bg == null ? null : Load(bg.Asset);
        var actors = new Dictionary<string, PreviewActor>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in ordered)
        {
            if (item.Time > time) break;
            if (item.Kind == "show")
            {
                var value = PositionValue(item.Position);
                actors[item.Character] = new PreviewActor
                {
                    Asset = item.Asset,
                    FromPos = value,
                    ToPos = value,
                    ShowStart = item.Time,
                    ShowDuration = Math.Max(0.01, item.Duration),
                    Easing = string.IsNullOrWhiteSpace(item.Easing) ? "easeOut" : item.Easing,
                };
            }
            else if (item.Kind == "hide")
            {
                actors.Remove(item.Character);
            }
            else if (item.Kind == "move" && actors.TryGetValue(item.Character, out var actor))
            {
                actor.FromPos = actor.ToPos;
                actor.ToPos = PositionValue(item.Position);
                actor.MoveStart = item.Time;
                actor.MoveDuration = Math.Max(0.01, item.Duration);
                actor.Easing = string.IsNullOrWhiteSpace(item.Easing) ? "easeOut" : item.Easing;
            }
            else if (item.Kind == "alpha" && !IsWorldTarget(item.Character) &&
                     actors.TryGetValue(item.Character, out var alphaActor))
            {
                alphaActor.AlphaFrom = alphaActor.AlphaTo;
                alphaActor.AlphaTo = Math.Clamp(item.Opacity, 0, 1);
                alphaActor.AlphaStart = item.Time;
                alphaActor.AlphaDuration = Math.Max(0.01, item.Duration);
                alphaActor.AlphaEasing = string.IsNullOrWhiteSpace(item.Easing) ? "easeOut" : item.Easing;
            }
        }
        var worldAlpha = 1.0;
        var worldFrom = 1.0;
        var worldTo = 1.0;
        var worldStart = -1.0;
        var worldDuration = 1.0;
        var worldEasing = "easeOut";
        foreach (var item in ordered)
        {
            if (item.Time > time) break;
            if (item.Kind != "alpha" || !IsWorldTarget(item.Character)) continue;
            worldFrom = worldTo;
            worldTo = Math.Clamp(item.Opacity, 0, 1);
            worldStart = item.Time;
            worldDuration = Math.Max(0.01, item.Duration);
            worldEasing = string.IsNullOrWhiteSpace(item.Easing) ? "easeOut" : item.Easing;
        }
        if (worldStart >= 0)
        {
            var progress = Math.Clamp((time - worldStart) / worldDuration, 0, 1);
            worldAlpha = worldFrom + (worldTo - worldFrom) * Ease(worldEasing, progress);
        }
        _previewWorld.Opacity = worldAlpha;
        var stageWidth = _previewStage.Width;
        var stageHeight = _previewStage.Height;
        foreach (var actor in actors.Values)
        {
            var bitmap = Load(actor.Asset);
            if (bitmap == null) continue;
            var height = stageHeight * 0.82;
            var width = bitmap.PixelWidth * height / Math.Max(1, bitmap.PixelHeight);
            var position = actor.ToPos;
            if (actor.MoveStart >= 0 && time < actor.MoveStart + actor.MoveDuration)
            {
                var progress = Math.Clamp((time - actor.MoveStart) / actor.MoveDuration, 0, 1);
                position = actor.FromPos + (actor.ToPos - actor.FromPos) * Ease(actor.Easing, progress);
            }
            var opacity = 1.0;
            if (actor.ShowStart >= 0 && time < actor.ShowStart + actor.ShowDuration)
            {
                var progress = Math.Clamp((time - actor.ShowStart) / actor.ShowDuration, 0, 1);
                opacity = Ease(actor.Easing, progress);
            }
            if (actor.AlphaStart >= 0)
            {
                var progress = Math.Clamp((time - actor.AlphaStart) / actor.AlphaDuration, 0, 1);
                opacity *= actor.AlphaFrom + (actor.AlphaTo - actor.AlphaFrom) * Ease(actor.AlphaEasing, progress);
            }
            var x = Math.Clamp(position * stageWidth - width / 2, 0, Math.Max(0, stageWidth - width));
            var image = new Image
            {
                Source = bitmap,
                Width = width,
                Height = height,
                Stretch = Stretch.Uniform,
                Opacity = opacity,
            };
            Canvas.SetLeft(image, x);
            Canvas.SetTop(image, stageHeight - height + 6);
            _previewSprites.Children.Add(image);
        }
        foreach (var item in ordered)
        {
            if (item.Kind == "flash" && time >= item.Time && time <= item.Time + item.Duration)
            {
                var progress = (time - item.Time) / Math.Max(0.01, item.Duration);
                _previewFlash.Opacity = Math.Max(0, 1 - progress) * 0.85;
            }
            if (item.Kind == "shake" && time >= item.Time && time <= item.Time + item.Duration)
            {
                var amount = 6 * (1 - (time - item.Time) / Math.Max(0.01, item.Duration));
                ((TranslateTransform)_previewStage.RenderTransform).X = Math.Sin(time * 57) * amount;
                ((TranslateTransform)_previewStage.RenderTransform).Y = Math.Cos(time * 41) * amount;
            }
        }
        var say = ordered.LastOrDefault(item => item.Kind == "say" && time >= item.Time &&
                                               time <= item.Time + Math.Max(0.5, item.Duration));
        if (say != null)
        {
            _previewName.Text = string.IsNullOrWhiteSpace(say.Character) ? "旁白" : say.Character;
            _previewLine.Text = TextTags.Strip(say.Text);
            _previewDialogue.Visibility = Visibility.Visible;
        }
    }

    private void ApplyPreviewCamera(List<PerformanceEvent> events, double time)
    {
        var zoom = 1.0;
        var x = 0.0;
        var y = 0.0;
        foreach (var item in events)
        {
            if (item.Kind != "camera") continue;
            if (item.Time > time) break;
            var duration = Math.Max(0.01, item.Duration);
            var progress = Math.Clamp((time - item.Time) / duration, 0, 1);
            if (progress >= 1)
            {
                zoom = item.Zoom <= 0 ? 1 : item.Zoom;
                x = item.PanX;
                y = item.PanY;
                continue;
            }
            var eased = Ease(item.Easing, progress);
            zoom += ((item.Zoom <= 0 ? 1 : item.Zoom) - zoom) * eased;
            x += (item.PanX - x) * eased;
            y += (item.PanY - y) * eased;
            break;
        }
        _previewScale.ScaleX = zoom;
        _previewScale.ScaleY = zoom;
        _previewTranslate.X = x;
        _previewTranslate.Y = y;
    }

    private static bool IsWorldTarget(string character)
        => string.IsNullOrWhiteSpace(character) ||
           character.Equals("world", StringComparison.OrdinalIgnoreCase) ||
           character.Equals("stage", StringComparison.OrdinalIgnoreCase);

    private static double PositionValue(string position)
    {
        if (string.IsNullOrWhiteSpace(position)) return 0.5;
        var value = position.Trim();
        if (value.StartsWith('(') && value.EndsWith(')'))
        {
            var inner = value[1..^1].Split(',');
            if (inner.Length >= 1 && double.TryParse(inner[0].Trim(), out var x))
                return Math.Clamp(x / 1920.0, 0, 1);
        }
        return value.ToLowerInvariant() switch
        {
            "left" => 0.12,
            "right" => 0.88,
            _ => 0.5,
        };
    }

    private static double Ease(string? easing, double progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return (easing ?? "").ToLowerInvariant() switch
        {
            "linear" => t,
            "easein" => t * t,
            "easeinout" => t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2,
            _ => 1 - Math.Pow(1 - t, 2),
        };
    }

    private BitmapImage? Load(string rel)
    {
        if (AppState.Current == null || string.IsNullOrWhiteSpace(rel)) return null;
        if (_imageCache.TryGetValue(rel, out var cached)) return cached;
        BitmapImage? bitmap = null;
        try
        {
            var path = IOPath.Combine(AppState.Current.AssetsDir, rel.Replace('/', IOPath.DirectorySeparatorChar));
            bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            bitmap.Freeze();
        }
        catch { bitmap = null; }
        _imageCache[rel] = bitmap;
        return bitmap;
    }

    private string FirstAsset(string kind)
    {
        var asset = _assets.FirstOrDefault(item => item.Kind == kind);
        return asset?.Rel ?? "";
    }

    private static string AssetName(string rel)
    {
        if (string.IsNullOrWhiteSpace(rel)) return "";
        var name = IOPath.GetFileNameWithoutExtension(rel);
        return name;
    }

    private string ChipText(PerformanceEvent ev) => ev.Kind switch
    {
        "bg" => AssetName(ev.Asset),
        "show" or "hide" or "move" => string.IsNullOrWhiteSpace(ev.Character) ? AssetName(ev.Asset) : ev.Character,
        "bgm" or "se" => AssetName(ev.Asset),
        "flash" => "闪白",
        "shake" => "震动",
        "wait" => ev.Duration.ToString("0.0") + "s",
        "say" => string.IsNullOrWhiteSpace(ev.Text) ? "新台词" : TextTags.Strip(ev.Text),
        "camera" => $"x{ev.Zoom:0.##} ({ev.PanX:0},{ev.PanY:0})",
        "alpha" => $"{ev.Character} {ev.Opacity:0.##}",
        _ => ev.Kind,
    };

    private static int TrackOf(string kind) => kind switch
    {
        "bg" => 0,
        "show" or "hide" or "move" => 1,
        "bgm" or "se" => 3,
        "say" => 4,
        "camera" => 5,
        "alpha" => 6,
        _ => 2,
    };

    private static string KindName(string kind) => kind switch
    {
        "bg" => "背景",
        "show" => "角色",
        "hide" => "隐藏",
        "move" => "移动",
        "bgm" => "BGM",
        "se" => "音效",
        "flash" => "闪光",
        "shake" => "震动",
        "wait" => "等待",
        "say" => "台词",
        "camera" => "镜头",
        "alpha" => "透明",
        _ => kind,
    };

    private Brush KindBrush(string kind) => kind switch
    {
        "bg" => Ui.Brush("Brand2Brush"),
        "show" or "hide" or "move" => Ui.Brush("BrandBrush"),
        "bgm" or "se" => Ui.Brush("OkBrush"),
        "flash" or "shake" => Ui.Brush("WarnBrush"),
        "say" => Ui.Brush("BrandBrush"),
        "camera" => Ui.Brush("Brand2Brush"),
        "alpha" => Ui.Brush("DimBrush"),
        _ => Ui.Brush("DimBrush"),
    };

    private void SetStatus(string text) => _status.Text = text;
}

using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AdvStudio.Pages;

public sealed class AnimationPage : UserControl
{
    private sealed class Clip
    {
        public string Rel = "";
        public string Dir = "";
        public List<string> Frames = new();
        public int Fps = 12;
        public int LoopStart;
        public int LoopEnd = -1;
        public int Index;
        public DispatcherTimer? Timer;
        public Image? Preview;
    }

    private readonly ListBox _clips = new();
    private readonly Image _preview = new() { Width = 360, Height = 320, Stretch = Stretch.Uniform };
    private readonly WrapPanel _strip = new();
    private readonly TextBox _fps = new() { Width = 70, Text = "12" };
    private readonly TextBox _loopStart = new() { Width = 70, Text = "0" };
    private readonly TextBox _loopEnd = new() { Width = 70, Text = "-1" };
    private readonly TextBlock _status;
    private readonly TextBlock _emptyHint;
    private readonly List<Clip> _items = new();
    private Clip? _current;

    public AnimationPage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Margin = new Thickness(2, 0, 0, 12) };
        header.Children.Add(Ui.Text("帧动画时间轴", "H1", 28));
        header.Children.Add(Ui.Text("排序、循环区间、帧率；保存为 clip.json，播放器按它播放", "DimText"));
        root.Children.Add(header);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var left = new StackPanel();
        left.Children.Add(Ui.Text("动画片段", "DimText"));
        var importFrames = Ui.MakeButton("＋ 导入帧序列", "GhostButton", (_, _) => ImportFrames());
        importFrames.Margin = new Thickness(0, 8, 0, 0);
        left.Children.Add(importFrames);
        _clips.Height = 520;
        _clips.Margin = new Thickness(0, 6, 0, 0);
        _clips.SelectionChanged += (_, _) => LoadSelected();
        left.Children.Add(_clips);
        var leftCard = Ui.Card(left, 16);
        leftCard.Margin = new Thickness(0, 0, 12, 0);
        body.Children.Add(leftCard);

        var right = new StackPanel();
        var previewRow = new StackPanel { Orientation = Orientation.Horizontal };
        _emptyHint = new TextBlock
        {
            Text = "点左侧「导入帧序列」开始\n或在 assets/chara/角色/动作/ 放 frame_*.png",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            TextAlignment = TextAlignment.Center,
            Foreground = Ui.Brush("DimBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var previewHost = new Grid();
        previewHost.Children.Add(_preview);
        previewHost.Children.Add(_emptyHint);
        var previewBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x05, 0x07, 0x0B)),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8),
            Child = previewHost,
        };
        previewRow.Children.Add(previewBorder);

        var controls = new StackPanel { Margin = new Thickness(18, 0, 0, 0) };
        controls.Children.Add(Ui.Text("播放控制", "H2", 18));
        var fpsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 8) };
        fpsRow.Children.Add(new TextBlock { Text = "FPS  ", Foreground = Ui.Brush("DimBrush"), VerticalAlignment = VerticalAlignment.Center });
        fpsRow.Children.Add(_fps);
        controls.Children.Add(fpsRow);
        var loopRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        loopRow.Children.Add(new TextBlock { Text = "循环  ", Foreground = Ui.Brush("DimBrush"), VerticalAlignment = VerticalAlignment.Center });
        loopRow.Children.Add(_loopStart);
        loopRow.Children.Add(new TextBlock { Text = " → ", Foreground = Ui.Brush("DimBrush"), VerticalAlignment = VerticalAlignment.Center });
        loopRow.Children.Add(_loopEnd);
        controls.Children.Add(loopRow);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(Ui.MakeButton("播放", "PrimaryButton", (_, _) => StartTimer()));
        buttons.Children.Add(Ui.MakeButton("暂停", "GhostButton", (_, _) => StopTimer()));
        buttons.Children.Add(Ui.MakeButton("保存", "GhostButton", (_, _) => SaveClip()));
        controls.Children.Add(buttons);
        controls.Children.Add(Ui.Text("←/→ 选帧，Shift 移动顺序", "DimText"));
        previewRow.Children.Add(controls);
        right.Children.Add(previewRow);

        right.Children.Add(Ui.Text("帧序列（点击选择）", "DimText"));
        var scroll = new ScrollViewer
        {
            Height = 220,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 6, 0, 10),
        };
        scroll.Content = _strip;
        right.Children.Add(scroll);

        var tools = new StackPanel { Orientation = Orientation.Horizontal };
        tools.Children.Add(Ui.MakeButton("← 前移", "GhostButton", (_, _) => MoveFrame(-1)));
        tools.Children.Add(Ui.MakeButton("后移 →", "GhostButton", (_, _) => MoveFrame(1)));
        tools.Children.Add(Ui.MakeButton("从序列移除", "GhostButton", (_, _) => RemoveFrame()));
        right.Children.Add(tools);
        _status = Ui.Text("", "DimText");
        _status.Margin = new Thickness(0, 10, 0, 0);
        right.Children.Add(_status);

        var rightCard = Ui.Glass(right, 18);
        Grid.SetColumn(rightCard, 1);
        body.Children.Add(rightCard);
        Content = root;

        AppState.ProjectChanged += Scan;
        Scan();
    }

    private void ImportFrames()
    {
        if (AppState.Current == null) return;
        var dialog = new OpenFolderDialog { Title = "选择包含 PNG 序列的文件夹" };
        if (dialog.ShowDialog() != true) return;
        var files = Directory.GetFiles(dialog.FolderName, "*.png").OrderBy(f => f).ToList();
        if (files.Count == 0)
        {
            _status.Text = "这个文件夹里没有 PNG 帧。";
            return;
        }
        var clip = Path.GetFileName(dialog.FolderName.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(clip)) clip = "clip";
        var dest = Path.Combine(AppState.Current.AssetsDir, "chara", "imported", clip);
        Directory.CreateDirectory(dest);
        for (var i = 0; i < files.Count; i++)
            File.Copy(files[i], Path.Combine(dest, $"frame_{i:D3}.png"), true);
        Scan();
        _status.Text = $"已导入 {files.Count} 帧到 imported/{clip}";
    }

    private void Scan()
    {
        _clips.Items.Clear();
        _items.Clear();
        StopTimer();
        if (AppState.Current == null) return;
        var chara = Path.Combine(AppState.Current.AssetsDir, "chara");
        if (!Directory.Exists(chara)) return;
        foreach (var charaDir in Directory.GetDirectories(chara).OrderBy(d => d))
        {
            foreach (var clipDir in Directory.GetDirectories(charaDir).OrderBy(d => d))
            {
                var files = Directory.GetFiles(clipDir, "*.png").OrderBy(f => f).ToList();
                if (files.Count == 0) continue;
                var clip = new Clip
                {
                    Rel = Path.GetRelativePath(AppState.Current.AssetsDir, clipDir).Replace('\\', '/'),
                    Dir = clipDir,
                    Frames = files.Select(Path.GetFileName).ToList()!,
                };
                var config = Path.Combine(clipDir, "clip.json");
                if (File.Exists(config))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(config));
                        var root = doc.RootElement;
                        if (root.TryGetProperty("fps", out var fps) && fps.TryGetInt32(out var f)) clip.Fps = f;
                        if (root.TryGetProperty("loopStart", out var ls) && ls.TryGetInt32(out var lsv)) clip.LoopStart = lsv;
                        if (root.TryGetProperty("loopEnd", out var le) && le.TryGetInt32(out var lev)) clip.LoopEnd = lev;
                        if (root.TryGetProperty("frames", out var frames) && frames.ValueKind == JsonValueKind.Array)
                        {
                            var ordered = frames.EnumerateArray().Select(x => x.GetString()).Where(x => x != null)
                                .Select(x => x!).Where(n => files.Any(f => Path.GetFileName(f) == n)).ToList();
                            var extras = clip.Frames.Where(n => !ordered.Contains(n)).ToList();
                            clip.Frames = ordered.Concat(extras).ToList();
                        }
                    }
                    catch { }
                }
                _items.Add(clip);
                _clips.Items.Add(clip.Rel);
            }
        }
        _emptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_items.Count > 0)
        {
            _clips.SelectedIndex = 0;
            _status.Text = $"找到 {_items.Count} 个动画片段";
        }
        else _status.Text = "assets/chara/<角色>/<动作>/ 下放 PNG 帧，或点左侧「导入帧序列」。";
    }

    private void LoadSelected()
    {
        var index = _clips.SelectedIndex;
        if (index < 0 || index >= _items.Count) return;
        StopTimer();
        _current = _items[index];
        _fps.Text = _current.Fps.ToString();
        _loopStart.Text = _current.LoopStart.ToString();
        _loopEnd.Text = _current.LoopEnd.ToString();
        _current.Index = Math.Clamp(_current.Index, 0, Math.Max(0, _current.Frames.Count - 1));
        RenderStrip();
        ShowFrame();
        StartTimer();
    }

    private void RenderStrip()
    {
        _strip.Children.Clear();
        if (_current == null) return;
        for (var i = 0; i < _current.Frames.Count; i++)
        {
            var name = _current.Frames[i];
            var path = Path.Combine(_current.Dir, name);
            var bmp = Load(path);
            var img = new Image { Source = bmp, Width = 96, Height = 96, Stretch = Stretch.Uniform };
            var border = new Border
            {
                Width = 106, Height = 106, Margin = new Thickness(0, 0, 8, 8),
                CornerRadius = new CornerRadius(8), ClipToBounds = true,
                BorderThickness = new Thickness(2),
                BorderBrush = i == _current.Index ? Ui.Brush("BrandBrush") : Ui.Brush("BorderBrush"),
                Child = img,
                Tag = i,
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            border.MouseLeftButtonUp += (_, _) =>
            {
                if (_current == null) return;
                _current.Index = (int)border.Tag;
                ShowFrame();
                RenderStrip();
            };
            _strip.Children.Add(border);
        }
    }

    private void ShowFrame()
    {
        if (_current == null || _current.Frames.Count == 0) return;
        _current.Index = Math.Clamp(_current.Index, 0, _current.Frames.Count - 1);
        _preview.Source = Load(Path.Combine(_current.Dir, _current.Frames[_current.Index]));
        _status.Text = $"{_current.Rel}  ·  第 {_current.Index + 1}/{_current.Frames.Count} 帧";
    }

    private void StartTimer()
    {
        if (_current == null) return;
        StopTimer();
        _current.Fps = int.TryParse(_fps.Text, out var fps) ? Math.Clamp(fps, 1, 60) : 12;
        _current.LoopStart = int.TryParse(_loopStart.Text, out var ls) ? Math.Max(0, ls) : 0;
        _current.LoopEnd = int.TryParse(_loopEnd.Text, out var le) ? le : -1;
        _current.Timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / _current.Fps) };
        _current.Timer.Tick += (_, _) =>
        {
            if (_current == null) return;
            var start = Math.Clamp(_current.LoopStart, 0, Math.Max(0, _current.Frames.Count - 1));
            var end = _current.LoopEnd < 0 ? _current.Frames.Count - 1 : Math.Clamp(_current.LoopEnd, start, _current.Frames.Count - 1);
            _current.Index = _current.Index >= end ? start : _current.Index + 1;
            ShowFrame();
        };
        _current.Timer.Start();
    }

    private void StopTimer()
    {
        if (_current?.Timer != null)
        {
            _current.Timer.Stop();
            _current.Timer = null;
        }
    }

    private void MoveFrame(int delta)
    {
        if (_current == null) return;
        var i = _current.Index;
        var j = i + delta;
        if (j < 0 || j >= _current.Frames.Count) return;
        (_current.Frames[i], _current.Frames[j]) = (_current.Frames[j], _current.Frames[i]);
        _current.Index = j;
        ShowFrame();
        RenderStrip();
        SaveClip();
    }

    private void RemoveFrame()
    {
        if (_current == null || _current.Frames.Count <= 1) return;
        _current.Frames.RemoveAt(_current.Index);
        _current.Index = Math.Min(_current.Index, _current.Frames.Count - 1);
        ShowFrame();
        RenderStrip();
        SaveClip();
    }

    private void SaveClip()
    {
        if (_current == null) return;
        var config = new
        {
            fps = int.TryParse(_fps.Text, out var f) ? f : 12,
            loopStart = int.TryParse(_loopStart.Text, out var l) ? l : 0,
            loopEnd = int.TryParse(_loopEnd.Text, out var e) ? e : -1,
            frames = _current.Frames,
        };
        File.WriteAllText(Path.Combine(_current.Dir, "clip.json"),
            JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
        _status.Text = $"已保存 {_current.Rel}/clip.json";
    }

    private static BitmapImage? Load(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}

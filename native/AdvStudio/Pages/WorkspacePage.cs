using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AdvCore;
using Microsoft.Win32;

namespace AdvStudio.Pages;

public sealed class WorkspacePage : UserControl
{
    private readonly TextBox _editor;
    private readonly TextBox _title;
    private readonly TextBox _width;
    private readonly TextBox _height;
    private readonly StackPanel _assetList = new();
    private readonly TextBox _assetSearch;
    private readonly ComboBox _assetFilter;
    private readonly ComboBox _assetGroup;
    private readonly StackPanel _diagnostics = new();
    private readonly TextBlock _buildInfo;
    private readonly TextBlock _assetCount;
    private readonly TextBlock _caretInfo;
    private readonly TextBox _lineNumbers;
    private readonly CheckBox _wrapToggle;
    private readonly Grid _stepper = new();
    private readonly DispatcherTimer _saveTimer;
    private bool _loading;
    private bool _previewed;

    public WorkspacePage()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });

        // assets
        var left = new Grid { Margin = new Thickness(0, 4, 12, 0) };
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var head = new Grid { Margin = new Thickness(2, 0, 2, 10) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var headStack = new StackPanel();
        headStack.Children.Add(Ui.Text("素材库", "H2", 17));
        _assetCount = Ui.Text("0 个素材", "DimText");
        headStack.Children.Add(_assetCount);
        head.Children.Add(headStack);
        var import = Ui.MakeButton("＋ 导入", "PrimaryButton", (_, _) => Import());
        import.Padding = new Thickness(12, 7, 12, 7);
        var txt = Ui.MakeButton("TXT", "GhostButton", (_, _) => ImportTxt());
        txt.Padding = new Thickness(10, 7, 10, 7);
        txt.Margin = new Thickness(6, 0, 0, 0);
        var importRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        importRow.Children.Add(import);
        importRow.Children.Add(txt);
        Grid.SetColumn(importRow, 1);
        head.Children.Add(importRow);
        left.Children.Add(head);

        var filters = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };
        _assetSearch = new TextBox
        {
            Height = 28,
            Style = (Style)Application.Current.Resources["InputBox"],
            FontSize = 11,
            Margin = new Thickness(0, 0, 0, 6),
            ToolTip = "按文件名或相对路径筛选素材",
        };
        AutomationProperties.SetName(_assetSearch, "筛选素材");
        _assetSearch.TextChanged += (_, _) => RefreshAssets();
        filters.Children.Add(_assetSearch);
        var selectRow = new Grid();
        selectRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        selectRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _assetFilter = new ComboBox { Height = 28, FontSize = 11, Margin = new Thickness(0, 0, 4, 0) };
        _assetFilter.Items.Add("全部类型");
        _assetFilter.Items.Add("背景");
        _assetFilter.Items.Add("立绘");
        _assetFilter.Items.Add("CG");
        _assetFilter.Items.Add("音乐");
        _assetFilter.Items.Add("音效");
        _assetFilter.Items.Add("其他");
        _assetFilter.SelectedIndex = 0;
        _assetFilter.SelectionChanged += (_, _) => RefreshAssets();
        AutomationProperties.SetName(_assetFilter, "素材类型筛选");
        selectRow.Children.Add(_assetFilter);
        _assetGroup = new ComboBox { Height = 28, FontSize = 11, Margin = new Thickness(4, 0, 0, 0) };
        _assetGroup.Items.Add("按类型分组");
        _assetGroup.Items.Add("按文件名分组");
        _assetGroup.SelectedIndex = 0;
        _assetGroup.SelectionChanged += (_, _) => RefreshAssets();
        AutomationProperties.SetName(_assetGroup, "素材分组方式");
        Grid.SetColumn(_assetGroup, 1);
        selectRow.Children.Add(_assetGroup);
        filters.Children.Add(selectRow);
        Grid.SetRow(filters, 1);
        left.Children.Add(filters);

        var card = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10),
        };
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroll.PreviewMouseWheel += (_, e) =>
        {
            if (scroll.ScrollableHeight <= 0) return;
            var target = Math.Clamp(scroll.VerticalOffset - e.Delta * 0.75, 0, scroll.ScrollableHeight);
            scroll.ScrollToVerticalOffset(target);
            e.Handled = true;
        };
        scroll.Content = _assetList;
        card.Child = scroll;
        Grid.SetRow(card, 2);
        left.Children.Add(card);
        Grid.SetColumn(left, 0); grid.Children.Add(left);

        // editor
        var center = new Grid { Margin = new Thickness(0, 4, 12, 0) };
        center.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        center.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        center.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        center.RowDefinitions.Add(new RowDefinition { Height = new GridLength(160) });

        _title = new TextBox
        {
            Text = AppState.Current?.Title ?? "未打开项目",
            Style = (Style)Application.Current.Resources["InputBox"],
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 4, 2, 4),
            Margin = new Thickness(0, 0, 0, 6),
        };
        _title.TextChanged += (_, _) => { if (AppState.Current != null) AppState.Current.Title = _title.Text; };
        _caretInfo = Ui.Text("第 1 行 · 第 1 列", "DimText");
        var titleBox = new StackPanel();
        var stepperCard = new Border
        {
            Background = Ui.Brush("GlassBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 6, 0, 4),
        };
        _stepper.HorizontalAlignment = HorizontalAlignment.Center;
        stepperCard.Child = _stepper;
        titleBox.Children.Add(stepperCard);
        titleBox.Children.Add(_title);
        var infoRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        infoRow.Children.Add(_caretInfo);
        _wrapToggle = new CheckBox
        {
            Content = "自动换行",
            IsChecked = false,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = Ui.Brush("DimBrush"),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = "关闭时行号与代码严格对齐；开启后长行自动折行，行号可能随折行偏移",
        };
        _wrapToggle.Checked += (_, _) => ApplyEditorWrap();
        _wrapToggle.Unchecked += (_, _) => ApplyEditorWrap();
        Grid.SetColumn(_wrapToggle, 1);
        infoRow.Children.Add(_wrapToggle);
        titleBox.Children.Add(infoRow);
        center.Children.Add(titleBox);

        var actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var build = Ui.MakeButton("构建", "GhostButton", (_, _) => Build());
        actions.Children.Add(build);
        var preview = Ui.MakeButton("预览", "GhostButton", (_, _) => Preview());
        preview.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(preview);
        var fromCaret = Ui.MakeButton("从此处预览", "GhostButton", (_, _) => PreviewFromCaret());
        fromCaret.Margin = new Thickness(8, 0, 0, 0);
        fromCaret.ToolTip = "从当前光标所在场景开始，带调试栏";
        actions.Children.Add(fromCaret);
        var export = Ui.MakeButton("导出", "PrimaryButton", (_, _) => Export());
        export.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(export);
        var map = Ui.MakeButton("剧情地图", "GhostButton", (_, _) => OpenStoryMap());
        map.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(map);
        var planner = Ui.MakeButton("剧情规划", "GhostButton", (_, _) => OpenPlotPlanner());
        planner.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(planner);
        Grid.SetRow(actions, 1);
        center.Children.Add(actions);

        _editor = new TextBox
        {
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Cascadia Code, Consolas, Microsoft YaHei UI"),
            FontSize = 13.5,
            Foreground = Ui.Brush("TextBrush"),
            Background = Ui.Brush("BgBrush"),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(18, 16, 18, 16),
            CaretBrush = Ui.Brush("TextBrush"),
            Text = AppState.Current?.Script ?? "",
        };
        _editor.SelectionChanged += (_, _) =>
        {
            var caret = Math.Min(_editor.CaretIndex, _editor.Text.Length);
            var before = _editor.Text[..caret];
            var line = before.Count(c => c == '\n') + 1;
            var col = caret - before.LastIndexOf('\n');
            _caretInfo.Text = $"第 {line} 行 · 第 {col} 列";
        };
        _editor.TextChanged += (_, _) =>
        {
            if (_loading) return;
            _saveTimer.Stop();
            _saveTimer.Start();
            RefreshStepper();
            ((MainWindow)Application.Current.MainWindow).SetStatus("编辑中…");
        };
        _lineNumbers = new TextBox
        {
            IsReadOnly = true,
            Focusable = false,
            IsHitTestVisible = false,
            TextAlignment = TextAlignment.Right,
            FontFamily = _editor.FontFamily,
            FontSize = _editor.FontSize,
            Foreground = Ui.Brush("DimBrush"),
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderThickness = new Thickness(0, 0, 1, 0),
            BorderBrush = Ui.Brush("BorderBrush"),
            Padding = new Thickness(6, 16, 8, 16),
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            TextWrapping = TextWrapping.NoWrap,
        };
        var editorGrid = new Grid();
        editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        editorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        editorGrid.Children.Add(_lineNumbers);
        Grid.SetColumn(_editor, 1);
        editorGrid.Children.Add(_editor);
        void UpdateLineNumbers()
        {
            var count = Math.Max(1, _editor.Text.Count(c => c == '\n') + 1);
            _lineNumbers.Text = string.Join("\n", Enumerable.Range(1, count));
        }
        _editor.TextChanged += (_, _) => UpdateLineNumbers();
        _editor.Loaded += (_, _) =>
        {
            UpdateLineNumbers();
            if (_editor.Template.FindName("PART_ContentHost", _editor) is ScrollViewer scroll)
                scroll.ScrollChanged += (_, _) => _lineNumbers.ScrollToVerticalOffset(scroll.VerticalOffset);
        };
        UpdateLineNumbers();
        var editorBorder = new Border
        {
            Background = Ui.Brush("BgBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Child = editorGrid,
            ClipToBounds = true,
        };
        Grid.SetRow(editorBorder, 2);
        center.Children.Add(editorBorder);

        var diagCard = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(16, 10, 16, 10),
        };
        var diagScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        diagScroll.Content = _diagnostics;
        diagCard.Child = diagScroll;
        Grid.SetRow(diagCard, 3);
        center.Children.Add(diagCard);
        _diagnostics.Children.Add(Ui.Text("诊断会显示在这里。点「构建」开始。", "DimText"));
        Grid.SetColumn(center, 1); grid.Children.Add(center);

        // inspector
        var right = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        var guide = new StackPanel();
        guide.Children.Add(Ui.Text("新手流程", "H2", 16));
        guide.Children.Add(Ui.Divider(10));
        guide.Children.Add(Ui.Text("① 左侧导入素材\n② 中间写台词\n③ 点「构建」检查\n④ 点「预览」试玩\n⑤ 点「导出」生成游戏", "DimText"));
        right.Children.Add(Ui.Card(guide, 16));
        right.Children.Add(new Border { Height = 10 });
        var infoStack = new StackPanel();
        infoStack.Children.Add(Ui.Text("项目设置", "H2", 16));
        infoStack.Children.Add(Ui.Divider(12));
        infoStack.Children.Add(Ui.Text("分辨率", "DimText"));
        var res = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _width = new TextBox { Text = AppState.Current?.Width.ToString() ?? "1920", Style = (Style)Application.Current.Resources["InputBox"], Width = 86 };
        _height = new TextBox { Text = AppState.Current?.Height.ToString() ?? "1080", Style = (Style)Application.Current.Resources["InputBox"], Width = 86, Margin = new Thickness(8, 0, 0, 0) };
        res.Children.Add(_width);
        res.Children.Add(Ui.Text("×", "DimText"));
        res.Children.Add(_height);
        infoStack.Children.Add(res);
        var save = Ui.MakeButton("保存项目", "GhostButton", (_, _) => Save());
        save.Margin = new Thickness(0, 14, 0, 0);
        infoStack.Children.Add(save);
        right.Children.Add(Ui.Card(infoStack, 16));
        right.Children.Add(new Border { Height = 10 });

        var buildStack = new StackPanel();
        buildStack.Children.Add(Ui.Text("构建", "H2", 16));
        buildStack.Children.Add(Ui.Divider(12));
        _buildInfo = Ui.Text("尚未构建", "DimText");
        buildStack.Children.Add(_buildInfo);
        buildStack.Children.Add(Ui.Text("构建产物：build-native/game.json\n预览与导出都使用同一份编译结果。", "DimText"));
        right.Children.Add(Ui.Card(buildStack, 16));
        right.Children.Add(new Border { Height = 10 });

        var tips = new StackPanel();
        tips.Children.Add(Ui.Text("语法速查", "H2", 16));
        tips.Children.Add(Ui.Divider(12));
        tips.Children.Add(Ui.Text("@act 第一幕 · 放学后\n#start\n@bg room fade=0.6\n@show 凛 pos=center\n@cg cg/星空.png fade=0.8\n凛：台词\n@cgoff fade=0.5\n@choice ... @end\n@set 好感 += 1\n@if 好感 >= 2 ... @end\n@ending", "DimText"));
        right.Children.Add(Ui.Card(tips, 16));
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        Content = grid;
        AllowDrop = true;
        DragOver += (_, e) => { e.Effects = DragDropEffects.Copy; e.Handled = true; };
        Drop += OnFilesDropped;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Save(true); };
        AppState.ProjectChanged += LoadProject;
        AppState.ScriptChanged += () =>
        {
            if (AppState.Current == null) return;
            _loading = true;
            _editor.Text = AppState.Current.Script;
            _loading = false;
            LoadProject();
        };
        AppState.JumpRequested += (line) =>
        {
            if (line <= 0) return;
            Dispatcher.BeginInvoke(() =>
            {
                var lines = _editor.Text.Split('\n');
                var index = 0;
                for (var i = 0; i < Math.Min(line - 1, lines.Length); i++) index += lines[i].Length + 1;
                _editor.CaretIndex = Math.Min(index, _editor.Text.Length);
                _editor.ScrollToLine(Math.Max(0, line - 1));
                _editor.Focus();
            }, DispatcherPriority.Loaded);
        };
        LoadProject();
    }

    private void ApplyEditorWrap()
    {
        if (_wrapToggle == null) return;
        var wrap = _wrapToggle.IsChecked == true;
        _editor.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        _editor.HorizontalScrollBarVisibility = wrap ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
    }

    private void LoadProject()
    {
        _loading = true;
        var project = AppState.Current;
        _editor.Text = project?.Script ?? "";
        _title.Text = project?.Title ?? "未打开项目";
        _width.Text = project?.Width.ToString() ?? "1920";
        _height.Text = project?.Height.ToString() ?? "1080";
        _loading = false;
        RefreshAssets();
        _diagnostics.Children.Clear();
        _diagnostics.Children.Add(Ui.Text("点「构建」检查剧本。", "DimText"));
        _buildInfo.Text = "尚未构建";
        RefreshStepper();
    }

    private void RefreshAssets()
    {
        _assetList.Children.Clear();
        if (AppState.Current == null)
        {
            _assetCount.Text = "0 个素材";
            return;
        }

        var all = AppState.Store.ListAssets(AppState.Current);
        var query = _assetSearch.Text.Trim();
        var filter = _assetFilter.SelectedIndex;
        var filtered = all
            .Where(asset => MatchesFilter(asset, filter))
            .Where(asset => query.Length == 0 ||
                            asset.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            asset.Rel.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();
        _assetCount.Text = filtered.Count == all.Count
            ? $"{all.Count} 个素材"
            : $"显示 {filtered.Count} / {all.Count} 个素材";

        if (filtered.Count == 0)
        {
            _assetList.Children.Add(new Border
            {
                Margin = new Thickness(2, 4, 2, 4),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(8),
                Background = Ui.Brush("SurfaceAltBrush"),
                Child = Ui.Text("没有匹配的素材", "DimText", 11),
            });
            RefreshStepper();
            return;
        }

        var byFilename = _assetGroup.SelectedIndex == 1;
        foreach (var group in filtered
                     .GroupBy(asset => byFilename ? FilenamePrefix(asset.Name) : KindLabel(asset.Kind))
                     .OrderBy(group => GroupOrder(group.Key, byFilename))
                     .ThenBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            _assetList.Children.Add(new Border
            {
                Margin = new Thickness(0, 6, 0, 3),
                Padding = new Thickness(6, 4, 6, 4),
                CornerRadius = new CornerRadius(6),
                Background = Ui.Brush("SurfaceAltBrush"),
                Child = new Grid
                {
                    Children =
                    {
                        Ui.Text(group.Key, "DimText", 10.5),
                        new TextBlock
                        {
                            Text = group.Count().ToString(),
                            FontFamily = new FontFamily("Microsoft YaHei UI"),
                            FontSize = 10,
                            Foreground = Ui.Brush("DimBrush"),
                            HorizontalAlignment = HorizontalAlignment.Right,
                        },
                    },
                },
            });
            foreach (var asset in group.OrderBy(asset => asset.Name, StringComparer.OrdinalIgnoreCase))
                AddAssetRow(asset);
        }
        RefreshStepper();
    }

    private void AddAssetRow(AssetInfo asset)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3), Cursor = Cursors.Hand };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var thumb = new Border
        {
            Width = 46,
            Height = 46,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x11, 0x19)),
            ClipToBounds = true,
        };
        if (asset.Kind is "bg" or "chara" or "cg" or "ui" or "texture" or "image")
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 96;
                bmp.UriSource = new Uri(asset.FullPath);
                bmp.EndInit();
                thumb.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
            }
            catch { }
        }
        else thumb.Child = Ui.Icon(asset.Kind == "bgm" ? "\uE8D6" : "\uE767", 18, "Brand2Brush");
        row.Children.Add(thumb);

        var info = new StackPanel
        {
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        info.Children.Add(Ui.Text(asset.Name, "Body", 12.5));
        info.Children.Add(Ui.Text($"{KindLabel(asset.Kind)} · {Path.GetExtension(asset.Name).TrimStart('.').ToUpperInvariant()}", "DimText", 10));
        Grid.SetColumn(info, 1);
        row.Children.Add(info);
        row.MouseLeftButtonUp += (_, _) => InsertAsset(asset);
        _assetList.Children.Add(row);
    }

    private static bool MatchesFilter(AssetInfo asset, int filter) => filter switch
    {
        0 => true,
        1 => asset.Kind == "bg",
        2 => asset.Kind == "chara",
        3 => asset.Kind == "cg",
        4 => asset.Kind == "bgm",
        5 => asset.Kind == "se",
        6 => asset.Kind is not ("bg" or "chara" or "cg" or "bgm" or "se"),
        _ => true,
    };

    private static string KindLabel(string kind) => kind.ToLowerInvariant() switch
    {
        "bg" => "背景",
        "chara" => "立绘",
        "cg" => "CG",
        "bgm" => "音乐",
        "se" => "音效",
        "voice" => "语音",
        "ui" => "UI",
        "texture" => "纹理",
        "image" => "图片",
        _ => "其他",
    };

    private static string FilenamePrefix(string name)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        var match = Regex.Match(stem, @"^[A-Za-z_\u4e00-\u9fa5]+");
        var prefix = match.Success ? match.Value : "其他";
        return prefix.Length > 12 ? prefix[..12] : prefix;
    }

    private static int GroupOrder(string key, bool byFilename)
    {
        if (byFilename) return 0;
        return key switch
        {
            "背景" => 0,
            "立绘" => 1,
            "CG" => 2,
            "音乐" => 3,
            "音效" => 4,
            _ => 5,
        };
    }


    private void OnFilesDropped(object sender, DragEventArgs e)
    {
        if (AppState.Current == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files == null) return;
        var count = 0;
        foreach (var file in files)
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            var kind = ext switch
            {
                ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".avif" => "bg",
                ".ogg" or ".mp3" or ".wav" or ".flac" or ".m4a" => "bgm",
                ".mp4" or ".webm" or ".mov" => "video",
                _ => null,
            };
            if (kind == null) continue;
            try
            {
                var dir = Path.Combine(AppState.Current.AssetsDir, kind);
                Directory.CreateDirectory(dir);
                File.Copy(file, Path.Combine(dir, Path.GetFileName(file)), true);
                count++;
            }
            catch { }
        }
        RefreshAssets();
        ((MainWindow)Application.Current.MainWindow).SetStatus(count > 0
            ? $"拖入 {count} 个素材（图片默认归到背景，可在「导入」里选择立绘）"
            : "没有可识别的素材");
    }

    private void InsertAsset(AssetInfo asset)
    {
        var command = asset.Kind switch
        {
            "bg" => "@bg ",
            "chara" => "@show ",
            "bgm" => "@bgm ",
            "se" => "@se ",
            _ => "",
        };
        _editor.SelectedText = command + asset.Name;
        _editor.Focus();
    }

    private void RefreshStepper()
    {
        if (_stepper == null || _editor == null) return;
        _stepper.Children.Clear();
        _stepper.ColumnDefinitions.Clear();
        for (var column = 0; column < 9; column++)
            _stepper.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = column % 2 == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(8),
            });
        var project = AppState.Current;
        var assets = project == null ? 0 : AppState.Store.ListAssets(project).Count;
        var lines = Math.Max(1, _editor.Text.Count(c => c == '\n') + 1);
        var built = project != null && File.Exists(Path.Combine(project.BuildDir, "game.json"));
        var exported = project != null && Directory.Exists(Path.Combine(AppState.Store.ExportsDir, project.Slug));
        var done = new[]
        {
            assets > 0,
            !string.IsNullOrWhiteSpace(_editor.Text),
            built,
            _previewed,
            exported,
        };
        var current = Array.FindIndex(done, value => !value);
        if (current < 0) current = 4;
        var labels = new[] { "导入素材", "写台词", "构建", "预览", "导出" };
        var statuses = new[]
        {
            assets > 0 ? $"{assets} 素材" : "未导入",
            $"{lines} 行",
            built ? "已构建" : "未构建",
            _previewed ? "已预览" : "未预览",
            exported ? "已导出" : "未导出",
        };
        var actions = new Action[]
        {
            Import,
            () => _editor.Focus(),
            Build,
            Preview,
            Export,
        };
        var brand = Ui.Brush("BrandBrush");
        var brand2 = Ui.Brush("Brand2Brush");
        var border = Ui.Brush("BorderBrush");
        var text = Ui.Brush("TextBrush");
        var dim = Ui.Brush("DimBrush");

        for (var i = 0; i < labels.Length; i++)
        {
            if (i > 0)
            {
                var connector = new Border
                {
                    Width = 8,
                    Height = 2,
                    Background = done[i - 1] ? brand : border,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                };
                Grid.SetColumn(connector, i * 2 - 1);
                _stepper.Children.Add(connector);
            }

            var isDone = done[i];
            var isCurrent = i == current && !isDone;
            var circle = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = isCurrent ? brand : Brushes.Transparent,
                BorderBrush = isDone ? brand : isCurrent ? brand : border,
                BorderThickness = new Thickness(1.5),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = isDone ? "✓" : (i + 1).ToString(),
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = isDone ? 11 : 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = isCurrent ? Brushes.White : isDone ? brand : dim,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var info = new StackPanel { Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = labels[i],
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 10.5,
                FontWeight = isDone || isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = isDone || isCurrent ? text : dim,
            });
            info.Children.Add(new TextBlock
            {
                Text = statuses[i],
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 8.5,
                Foreground = isCurrent ? brand2 : dim,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Width = 52,
            });
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(circle);
            content.Children.Add(info);
            var step = new Button
            {
                Content = content,
                Height = 42,
                Padding = new Thickness(2, 0, 2, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                ToolTip = $"步骤 {i + 1}：{labels[i]} — {statuses[i]}",
            };
            step.Click += (_, _) => actions[i]();
            AutomationProperties.SetName(step, $"步骤 {i + 1} {labels[i]} {statuses[i]}");
            Grid.SetColumn(step, i * 2);
            _stepper.Children.Add(step);
        }
    }

    private Button FlowStep(string text, Action action)
    {
        var button = Ui.MakeButton(text, "GhostButton", (_, _) => action());
        button.Margin = new Thickness(0, 0, 6, 0);
        button.Padding = new Thickness(10, 5, 10, 5);
        button.FontSize = 12;
        return button;
    }

    private void ImportTxt()
    {
        if (AppState.Current == null) return;
        var dialog = new OpenFileDialog { Filter = "文本 (*.txt)|*.txt|所有文件|*.*" };
        if (dialog.ShowDialog() != true) return;
        var raw = File.ReadAllText(dialog.FileName);
        if (raw.Contains("#") || raw.Contains("@bg") || raw.Contains("@show"))
        {
            _editor.Text = raw;
            return;
        }
        var sb = new System.Text.StringBuilder();
        var chapter = 0;
        var chapterPattern = new System.Text.RegularExpressions.Regex(
            @"^\s*(第[一二三四五六七八九十百零0-9]+[章节回]|Chapter\s+\d+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var line in raw.Replace("\r\n", "\n").Split('\n'))
        {
            var text = line.Trim();
            if (text.Length == 0) continue;
            if (chapterPattern.IsMatch(text))
            {
                chapter++;
                sb.Append("\n#ch").Append(chapter).Append('\n');
                sb.Append("：").Append(text).Append('\n');
                continue;
            }
            sb.Append("：").Append(text).Append('\n');
        }
        _editor.Text = _editor.Text.TrimEnd() + "\n\n" + sb + "\n";
    }

    private void OpenStoryMap()
    {
        if (AppState.Current == null) return;
        Save(true);
        var caret = Math.Clamp(_editor.CaretIndex, 0, _editor.Text.Length);
        var line = _editor.Text.Take(caret).Count(c => c == '\n') + 1;
        new StoryMapWindow(line) { Owner = Application.Current.MainWindow }.ShowDialog();
    }

    private void OpenPlotPlanner()
    {
        if (AppState.Current == null) return;
        Save(true);
        new PlotPlannerWindow { Owner = Application.Current.MainWindow }.ShowDialog();
    }

    private void Import()
    {
        if (AppState.Current == null) return;
        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "素材|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.ogg;*.mp3;*.wav;*.flac|所有文件|*.*",
        };
        if (dialog.ShowDialog() != true) return;
        var kind = "bg";
        var picker = new KindDialog { Owner = Application.Current.MainWindow };
        if (picker.ShowDialog() != true) return;
        kind = picker.Kind;
        foreach (var file in dialog.FileNames)
        {
            var targetDir = Path.Combine(AppState.Current.AssetsDir, kind);
            Directory.CreateDirectory(targetDir);
            File.Copy(file, Path.Combine(targetDir, Path.GetFileName(file)), true);
        }
        RefreshAssets();
        ((MainWindow)Application.Current.MainWindow).SetStatus($"已导入 {dialog.FileNames.Length} 个素材");
    }

    private void Save(bool quiet = false)
    {
        if (AppState.Current == null) return;
        AppState.Current.Title = _title.Text.Trim();
        if (int.TryParse(_width.Text, out var w)) AppState.Current.Width = w;
        if (int.TryParse(_height.Text, out var h)) AppState.Current.Height = h;
        AppState.SaveCurrent(_editor.Text);
        if (!quiet) ((MainWindow)Application.Current.MainWindow).SetStatus("已保存");
    }

    private BuildResult? Compile(out GameData? data)
    {
        data = null;
        if (AppState.Current == null) return null;
        Save(true);
        var result = AppState.Store.Build(AppState.Current);
        _diagnostics.Children.Clear();
        if (result.Issues.Count == 0)
        {
            _diagnostics.Children.Add(Ui.Text("✓ 没有发现问题", "DimText"));
        }
        foreach (var issue in result.Issues)
        {
            var color = issue.Level == "error" ? "BadBrush" : "WarnBrush";
            var text = Ui.Text($"{(issue.Line > 0 ? $"第 {issue.Line} 行  " : "")}{issue.Message}", "DimText");
            text.Foreground = Ui.Brush(color);
            text.TextWrapping = TextWrapping.Wrap;
            if (issue.Line > 0)
            {
                text.Cursor = Cursors.Hand;
                var jumpLine = issue.Line;
                text.MouseLeftButtonUp += (_, _) => AppState.RequestJump(jumpLine);
            }
            _diagnostics.Children.Add(text);
        }
        _buildInfo.Text = result.Ok
            ? $"构建成功\n节点 {result.Nodes} 个\n素材 {result.Used.Count} 个"
            : $"构建失败\n{result.Issues.Count(i => i.Level == "error")} 个错误";
        if (result.Ok && AppState.Current != null)
        {
            try
            {
                var json = File.ReadAllText(Path.Combine(AppState.Current.BuildDir, "game.json"));
                data = System.Text.Json.JsonSerializer.Deserialize<GameData>(json, ProjectStore.JsonOptions);
            }
            catch { }
        }
        return result;
    }

    private void Build()
    {
        var result = Compile(out _);
        ((MainWindow)Application.Current.MainWindow).SetStatus(result is { Ok: true }
            ? $"构建成功 · {result.Nodes} 个节点"
            : "构建失败，请查看诊断");
        RefreshStepper();
    }

    private void PreviewFromCaret()
    {
        if (AppState.Current == null) return;
        var caret = Math.Clamp(_editor.CaretIndex, 0, _editor.Text.Length);
        var line = _editor.Text.Take(caret).Count(c => c == '\n') + 1;
        var structure = ScriptStructure.Parse(_editor.Text);
        var scene = structure.Scenes
            .Where(item => item.Line <= line)
            .OrderBy(item => item.Line)
            .LastOrDefault() ?? structure.Scenes.FirstOrDefault();
        var result = Compile(out var data);
        if (result is not { Ok: true } || data == null)
        {
            MessageBox.Show("请先修复剧本错误。", "ADV Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var window = new PreviewWindow(data, AppState.Current.AssetsDir,
            Path.Combine(AppState.Current.Dir, "saves"), scene?.Label, true)
        {
            Owner = Application.Current.MainWindow,
        };
        window.ShowDialog();
        _previewed = true;
        RefreshStepper();
        ((MainWindow)Application.Current.MainWindow).SetStatus(
            scene == null ? "已从开头打开调试预览" : $"已从 #{scene.Label} 打开调试预览");
    }

    private void Preview()
    {
        if (AppState.Current == null) return;
        var result = Compile(out var data);
        if (result is not { Ok: true } || data == null)
        {
            MessageBox.Show("请先修复剧本错误。", "ADV Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var window = new PreviewWindow(data, AppState.Current.AssetsDir, Path.Combine(AppState.Current.Dir, "saves")) { Owner = Application.Current.MainWindow };
        window.ShowDialog();
        _previewed = true;
        RefreshStepper();
    }

    private void Export()
    {
        if (AppState.Current == null) return;
        try
        {
            var path = AppState.Store.Export(AppState.Current);
            RefreshStepper();
            ((MainWindow)Application.Current.MainWindow).SetStatus("已导出：" + path);
            var result = MessageBox.Show("导出完成：\n" + path + "\n\n打开文件夹？", "ADV Studio",
                MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (result == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("导出失败：" + ex.Message, "ADV Studio", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

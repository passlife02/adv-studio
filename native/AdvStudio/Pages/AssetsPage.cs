using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AdvCore;

namespace AdvStudio.Pages;

/// <summary>素材管理：缩略图、引用状态、缺失/重复检测和预览。</summary>
public sealed class AssetsPage : UserControl
{
    private static readonly HashSet<string> ImageKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "bg", "chara", "cg", "ui", "texture", "image",
    };
    private static readonly HashSet<string> AudioKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "bgm", "se", "voice", "audio",
    };

    private readonly ListBox _list = new();
    private readonly TextBox _search;
    private readonly ComboBox _kind;
    private readonly StackPanel _summary = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _detail = new();
    private readonly TextBlock _status;
    private readonly MediaPlayer _audio = new();
    private List<AssetInfo> _assets = new();
    private HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _duplicates = new(StringComparer.OrdinalIgnoreCase);
    private List<Issue> _issues = new();
    private Dictionary<string, List<(int Line, string Text)>> _references = new(StringComparer.OrdinalIgnoreCase);
    private AssetInfo? _selected;

    public AssetsPage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel { Margin = new Thickness(2, 0, 0, 8) };
        header.Children.Add(Ui.Text("素材管理", "H1", 28));
        header.Children.Add(Ui.Text("图片/音频缩略图、引用状态、缺失与重复检测；不改动素材文件", "DimText"));
        root.Children.Add(header);

        _summary.Margin = new Thickness(0, 0, 0, 10);
        Grid.SetRow(_summary, 1);
        root.Children.Add(_summary);

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        _search = new TextBox
        {
            Width = 260,
            Height = 34,
            Style = (Style)Application.Current.Resources["InputBox"],
            FontSize = 12,
            Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "按文件名或路径搜索",
        };
        AutomationProperties.SetName(_search, "搜索素材");
        _search.TextChanged += (_, _) => RefreshList();
        toolbar.Children.Add(_search);
        _kind = new ComboBox { Width = 130, Height = 34, FontSize = 12, Margin = new Thickness(0, 0, 8, 0) };
        _kind.Items.Add("全部素材");
        _kind.Items.Add("图片");
        _kind.Items.Add("音频");
        _kind.Items.Add("其他");
        _kind.SelectedIndex = 0;
        _kind.SelectionChanged += (_, _) => RefreshList();
        toolbar.Children.Add(_kind);
        var refresh = Ui.MakeButton("刷新", "GhostButton", (_, _) => Reload());
        refresh.Margin = new Thickness(0, 0, 8, 0);
        toolbar.Children.Add(refresh);
        var copy = Ui.MakeButton("复制相对路径", "GhostButton", (_, _) => CopyPath());
        copy.Margin = new Thickness(0, 0, 8, 0);
        toolbar.Children.Add(copy);
        var reveal = Ui.MakeButton("在资源管理器打开", "GhostButton", (_, _) => RevealInExplorer());
        toolbar.Children.Add(reveal);
        Grid.SetRow(toolbar, 2);
        root.Children.Add(toolbar);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(390) });

        var listCard = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 12, 0),
        };
        _list.Background = Brushes.Transparent;
        _list.BorderThickness = new Thickness(0);
        _list.SelectionChanged += (_, _) =>
        {
            if (_list.SelectedItem is ListBoxItem item && item.Tag is AssetInfo asset) ShowAsset(asset);
        };
        var listScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _list,
        };
        listScroll.PreviewMouseWheel += (_, e) => ScrollByWheel(listScroll, e);
        listCard.Child = listScroll;
        body.Children.Add(listCard);

        var detailCard = new Border
        {
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16),
        };
        var detailScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _detail,
        };
        detailScroll.PreviewMouseWheel += (_, e) => ScrollByWheel(detailScroll, e);
        detailCard.Child = detailScroll;
        Grid.SetColumn(detailCard, 1);
        body.Children.Add(detailCard);
        Grid.SetRow(body, 3);
        root.Children.Add(body);

        _status = Ui.Text("", "DimText", 11);
        _status.Margin = new Thickness(2, 6, 0, 0);
        Grid.SetRow(_status, 4);
        root.Children.Add(_status);
        Content = root;
        Loaded += (_, _) => Reload();
    }

    private void Reload()
    {
        if (AppState.Current == null) return;
        _assets = AppState.Store.ListAssets(AppState.Current);
        var compiler = new Compiler(AppState.Current.Script, _assets.Select(asset => asset.Rel));
        var result = compiler.Compile();
        _used = new HashSet<string>(result.UsedAssets, StringComparer.OrdinalIgnoreCase);
        _issues = result.Issues;
        _duplicates = FindDuplicates(_assets);
        _references = BuildReferences(_assets, AppState.Current.Script);
        BuildSummary();
        RefreshList();
        _selected = null;
        RebuildDetail();
        var missing = MissingIssues().Count;
        _status.Text = $"{_assets.Count} 个素材 · {_used.Count} 个已引用 · {_assets.Count - _used.Count} 个未引用 · 缺失 {missing} · 重复组 {CountDuplicateGroups()}";
    }

    private void BuildSummary()
    {
        _summary.Children.Clear();
        var images = _assets.Count(asset => IsImage(asset));
        var audio = _assets.Count(asset => IsAudio(asset));
        var missing = MissingIssues().Count;
        _summary.Children.Add(SummaryCard("素材", _assets.Count.ToString(), "Brand2Brush"));
        _summary.Children.Add(SummaryCard("图片", images.ToString(), "BrandBrush"));
        _summary.Children.Add(SummaryCard("音频", audio.ToString(), "OkBrush"));
        _summary.Children.Add(SummaryCard("已引用", _used.Count.ToString(), "OkBrush"));
        _summary.Children.Add(SummaryCard("未引用", (_assets.Count - _used.Count).ToString(), "WarnBrush"));
        _summary.Children.Add(SummaryCard("缺失", missing.ToString(), missing > 0 ? "WarnBrush" : "DimBrush"));
        _summary.Children.Add(SummaryCard("重复组", CountDuplicateGroups().ToString(), _duplicates.Count > 0 ? "WarnBrush" : "DimBrush"));
    }

    private Border SummaryCard(string label, string value, string brushName)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(value, "H2", 20));
        stack.Children.Add(Ui.Text(label, "DimText", 10));
        return new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 8, 14, 8),
            Margin = new Thickness(0, 0, 8, 0),
            Child = stack,
        };
    }

    private void RefreshList()
    {
        _list.Items.Clear();
        var query = _search.Text.Trim();
        var kind = _kind.SelectedIndex;
        foreach (var asset in _assets)
        {
            if (query.Length > 0 &&
                !asset.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !asset.Rel.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            if (kind == 1 && !IsImage(asset)) continue;
            if (kind == 2 && !IsAudio(asset)) continue;
            if (kind == 3 && (IsImage(asset) || IsAudio(asset))) continue;
            var item = BuildListItem(asset);
            _list.Items.Add(item);
        }
        if (_list.Items.Count == 0)
        {
            _list.Items.Add(new ListBoxItem
            {
                Content = Ui.Text("没有匹配的素材", "DimText"),
                IsHitTestVisible = false,
                Padding = new Thickness(16),
            });
        }
    }

    private ListBoxItem BuildListItem(AssetInfo asset)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var thumb = Thumbnail(asset);
        thumb.Margin = new Thickness(0, 0, 10, 0);
        grid.Children.Add(thumb);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(asset.Name, "Body", 12));
        text.Children.Add(Ui.Text($"{asset.Kind} · {SizeText(asset.Size)}", "DimText", 10));
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        var used = _used.Contains(asset.Rel);
        var badge = new Border
        {
            Background = Ui.Brush(used ? "BrandBrush" : "BorderBrush"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2, 7, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = used ? "已引用" : "未引用",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 9,
                Foreground = Ui.Brush(used ? "TextBrush" : "DimBrush"),
            },
        };
        if (_duplicates.Contains(asset.FullPath))
        {
            var dup = new TextBlock
            {
                Text = " · 重复",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 9,
                Foreground = Ui.Brush("WarnBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var stack = new StackPanel { Orientation = Orientation.Horizontal };
            stack.Children.Add(badge);
            stack.Children.Add(dup);
            Grid.SetColumn(stack, 2);
            grid.Children.Add(stack);
        }
        else
        {
            Grid.SetColumn(badge, 2);
            grid.Children.Add(badge);
        }
        var item = new ListBoxItem
        {
            Content = new Border
            {
                Padding = new Thickness(8, 7, 8, 7),
                CornerRadius = new CornerRadius(8),
                Child = grid,
            },
            Tag = asset,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 1, 0, 1),
        };
        return item;
    }

    private FrameworkElement Thumbnail(AssetInfo asset)
    {
        var border = new Border
        {
            Width = 48,
            Height = 48,
            CornerRadius = new CornerRadius(8),
            Background = Ui.Brush("SurfaceAltBrush"),
            ClipToBounds = true,
        };
        if (IsImage(asset))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 96;
                bitmap.UriSource = new Uri(asset.FullPath);
                bitmap.EndInit();
                bitmap.Freeze();
                border.Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill };
            }
            catch
            {
                border.Child = Ui.Icon("\uE91B", 17);
            }
        }
        else
        {
            border.Child = Ui.Icon(IsAudio(asset) ? "\uE8D6" : "\uE8A5", 18);
        }
        return border;
    }

    private void ShowAsset(AssetInfo asset)
    {
        _selected = asset;
        RebuildDetail();
    }

    private void RebuildDetail()
    {
        _detail.Children.Clear();
        if (_selected == null)
        {
            _detail.Children.Add(Ui.Text("选择一个素材", "H2", 18));
            _detail.Children.Add(Ui.Text("左侧列表支持搜索和类型筛选；右侧显示预览、引用位置和检测结果。", "DimText", 10));
            return;
        }
        var asset = _selected;
        _detail.Children.Add(Ui.Text(asset.Name, "H2", 20));
        _detail.Children.Add(Ui.Text(asset.Rel, "DimText", 10));
        var previewHolder = new Border
        {
            Height = 180,
            Background = Brushes.Black,
            CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 10, 0, 10),
            ClipToBounds = true,
        };
        if (IsImage(asset))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(asset.FullPath);
                bitmap.EndInit();
                bitmap.Freeze();
                previewHolder.Child = new Image { Source = bitmap, Stretch = Stretch.Uniform };
            }
            catch { previewHolder.Child = Ui.Text("无法读取图片", "DimText"); }
        }
        else
        {
            var center = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            center.Children.Add(Ui.Icon(IsAudio(asset) ? "\uE8D6" : "\uE8A5", 36));
            center.Children.Add(Ui.Text(IsAudio(asset) ? "音频素材" : "其他素材", "DimText", 10));
            previewHolder.Child = center;
        }
        _detail.Children.Add(previewHolder);

        var used = _used.Contains(asset.Rel);
        _detail.Children.Add(InfoRow("类型", asset.Kind));
        _detail.Children.Add(InfoRow("大小", SizeText(asset.Size)));
        _detail.Children.Add(InfoRow("引用", used ? "剧本已使用" : "剧本未使用"));
        if (_duplicates.Contains(asset.FullPath)) _detail.Children.Add(InfoRow("检测", "与其他素材内容重复"));
        if (IsAudio(asset))
        {
            var play = Ui.MakeButton("试听", "GhostButton", (_, _) =>
            {
                _audio.Open(new Uri(asset.FullPath));
                _audio.Play();
            });
            play.Margin = new Thickness(0, 8, 8, 0);
            play.HorizontalAlignment = HorizontalAlignment.Left;
            var stop = Ui.MakeButton("停止", "GhostButton", (_, _) => _audio.Stop());
            stop.Margin = new Thickness(0, 8, 0, 0);
            stop.HorizontalAlignment = HorizontalAlignment.Left;
            var audioRow = new StackPanel { Orientation = Orientation.Horizontal };
            audioRow.Children.Add(play);
            audioRow.Children.Add(stop);
            _detail.Children.Add(audioRow);
        }

        _detail.Children.Add(Ui.Divider(12));
        var refs = _references.GetValueOrDefault(asset.Rel) ?? new List<(int, string)>();
        var title = refs.Count == 0 ? "剧本引用" : $"剧本引用（{refs.Count} 行）";
        _detail.Children.Add(Ui.Text(title, "H2", 14));
        if (refs.Count == 0)
        {
            _detail.Children.Add(Ui.Text("没有找到对这份素材的直接引用。", "DimText", 10));
        }
        else
        {
            foreach (var (line, text) in refs.Take(24))
            {
                var row = new Border
                {
                    Background = Ui.Brush("SurfaceBrush"),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(8, 5, 8, 5),
                    Margin = new Thickness(0, 2, 0, 2),
                    Child = new TextBlock
                    {
                        Text = $"L{line}  {text.Trim()}",
                        FontFamily = new FontFamily("Cascadia Code, Microsoft YaHei UI"),
                        FontSize = 9,
                        Foreground = Ui.Brush("DimBrush"),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    },
                };
                _detail.Children.Add(row);
            }
        }
        var missing = MissingIssues();
        if (missing.Count > 0)
        {
            _detail.Children.Add(Ui.Divider(12));
            _detail.Children.Add(Ui.Text("缺失资源", "H2", 14));
            foreach (var issue in missing.Take(8))
                _detail.Children.Add(Ui.Text("· " + issue.Message, "DimText", 9));
        }
    }

    private FrameworkElement InfoRow(string label, string value)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(Ui.Text(label, "DimText", 10));
        var text = Ui.Text(value, "Body", 11);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    private void CopyPath()
    {
        if (_selected == null) return;
        Clipboard.SetText(_selected.Rel);
        _status.Text = "已复制：" + _selected.Rel;
    }

    private void RevealInExplorer()
    {
        if (_selected == null) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _selected.FullPath + "\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _status.Text = "打开失败：" + ex.Message;
        }
    }

    private static bool IsImage(AssetInfo asset)
    {
        var ext = Path.GetExtension(asset.Rel).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" || ImageKinds.Contains(asset.Kind);
    }

    private static bool IsAudio(AssetInfo asset)
    {
        var ext = Path.GetExtension(asset.Rel).ToLowerInvariant();
        return ext is ".wav" or ".mp3" or ".ogg" or ".flac" or ".m4a" || AudioKinds.Contains(asset.Kind);
    }

    private static string SizeText(long size) => size switch
    {
        > 1024 * 1024 => (size / 1024.0 / 1024.0).ToString("0.0") + " MB",
        > 1024 => (size / 1024.0).ToString("0") + " KB",
        _ => size + " B",
    };

    private List<Issue> MissingIssues() =>
        _issues.Where(issue => issue.Message.Contains("找不到", StringComparison.OrdinalIgnoreCase) ||
                               issue.Message.Contains("缺失", StringComparison.OrdinalIgnoreCase)).ToList();

    private int CountDuplicateGroups() => _duplicates.Count / 2;

    private static HashSet<string> FindDuplicates(List<AssetInfo> assets)
    {
        var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in assets.Where(asset => File.Exists(asset.FullPath))
                     .GroupBy(asset => asset.Size).Where(group => group.Count() > 1))
        {
            var byHash = new Dictionary<string, List<AssetInfo>>(StringComparer.OrdinalIgnoreCase);
            foreach (var asset in group)
            {
                try
                {
                    using var stream = File.OpenRead(asset.FullPath);
                    var hash = Convert.ToHexString(SHA256.HashData(stream));
                    if (!byHash.TryGetValue(hash, out var list))
                    {
                        list = new List<AssetInfo>();
                        byHash[hash] = list;
                    }
                    list.Add(asset);
                }
                catch { }
            }
            foreach (var list in byHash.Values.Where(list => list.Count > 1))
                foreach (var asset in list) duplicates.Add(asset.FullPath);
        }
        return duplicates;
    }

    private static Dictionary<string, List<(int Line, string Text)>> BuildReferences(List<AssetInfo> assets, string script)
    {
        var result = new Dictionary<string, List<(int, string)>>(StringComparer.OrdinalIgnoreCase);
        var lines = script.Replace("\r\n", "\n").Split('\n');
        var cast = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("@cast ", StringComparison.OrdinalIgnoreCase)) continue;
            var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 3) cast[parts[1]] = parts[2];
        }
        var rolesByAsset = cast.GroupBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Select(pair => pair.Key).ToList(), StringComparer.OrdinalIgnoreCase);
        foreach (var asset in assets)
        {
            var refs = new List<(int, string)>();
            var stem = asset.Name;
            var roles = rolesByAsset.GetValueOrDefault(stem) ?? new List<string>();
            for (var i = 0; i < lines.Length; i++)
            {
                if (MatchesReference(asset, lines[i], stem, roles)) refs.Add((i + 1, lines[i]));
            }
            if (refs.Count > 0) result[asset.Rel] = refs;
        }
        return result;
    }

    private static void ScrollByWheel(ScrollViewer scroll, MouseWheelEventArgs e)
    {
        if (scroll.ScrollableHeight <= 0) return;
        var target = Math.Clamp(scroll.VerticalOffset - e.Delta * 0.75, 0, scroll.ScrollableHeight);
        scroll.ScrollToVerticalOffset(target);
        e.Handled = true;
    }

    private static bool MatchesReference(AssetInfo asset, string line, string stem, List<string> roles)
    {        var text = line.TrimStart();
        var hasName = line.Contains(stem, StringComparison.OrdinalIgnoreCase) ||
                      roles.Any(role => line.Contains(role, StringComparison.OrdinalIgnoreCase));
        return asset.Kind.ToLowerInvariant() switch
        {
            "bg" => text.StartsWith("@bg ", StringComparison.OrdinalIgnoreCase) && hasName,
            "bgm" => text.StartsWith("@bgm ", StringComparison.OrdinalIgnoreCase) && hasName,
            "se" => text.StartsWith("@se ", StringComparison.OrdinalIgnoreCase) && hasName,
            "voice" => text.StartsWith("@voice ", StringComparison.OrdinalIgnoreCase) && hasName,
            "cg" => (text.StartsWith("@cg ", StringComparison.OrdinalIgnoreCase) ||
                     text.StartsWith("@cgoff", StringComparison.OrdinalIgnoreCase)) && hasName,
            "chara" => (text.StartsWith("@show ", StringComparison.OrdinalIgnoreCase) ||
                        text.StartsWith("@hide ", StringComparison.OrdinalIgnoreCase) ||
                        text.StartsWith("@move ", StringComparison.OrdinalIgnoreCase) ||
                        text.StartsWith("@alpha ", StringComparison.OrdinalIgnoreCase) ||
                        text.StartsWith("@cast ", StringComparison.OrdinalIgnoreCase)) && hasName,
            _ => hasName,
        };
    }
}

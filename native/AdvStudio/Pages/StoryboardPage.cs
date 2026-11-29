using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AdvCore;

namespace AdvStudio.Pages;

/// <summary>
/// 场景可视化：按 @act 分幕，每一幕一个标签页。
/// 每个场景卡片显示背景、立绘、台词预览、分支/跳转/结局和行号。
/// </summary>
public sealed class StoryboardPage : UserControl
{
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _content = new();
    private readonly TextBlock _summary;
    private readonly Dictionary<string, BitmapImage?> _bgCache = new(StringComparer.OrdinalIgnoreCase);

    private ScriptStructure _structure = new();
    private int _selectedAct;

    public StoryboardPage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // header
        var header = new Grid { Margin = new Thickness(2, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text("场景可视化", "H1", 28));
        _summary = Ui.Text("按 @act 分幕，自动提取标签、背景、立绘、台词与分支", "DimText");
        stack.Children.Add(_summary);
        header.Children.Add(stack);
        var refresh = Ui.MakeButton("刷新", "GhostButton", (_, _) => Rebuild());
        refresh.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(refresh, 1);
        header.Children.Add(refresh);
        root.Children.Add(header);

        // act tabs
        var tabScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 0, 12),
        };
        tabScroll.Content = _tabs;
        Grid.SetRow(tabScroll, 1);
        root.Children.Add(tabScroll);

        // content
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 4, 12),
        };
        scroll.Content = _content;
        Grid.SetRow(scroll, 2);
        root.Children.Add(scroll);

        Content = root;
        Loaded += (_, _) => Rebuild();
        Rebuild();
    }

    private void Rebuild()
    {
        _bgCache.Clear();
        _structure = ScriptStructure.Parse(AppState.Current?.Script);
        var acts = _structure.Acts;
        if (_selectedAct >= acts.Count) _selectedAct = Math.Max(0, acts.Count - 1);

        _summary.Text = _structure.HasExplicitActs
            ? $"{acts.Count} 幕 · {_structure.SceneCount} 个场景 · {_structure.DialogueCount} 句台词 · {_structure.BranchCount} 个分支 · {_structure.EndingCount} 个结局"
            : $"{_structure.SceneCount} 个场景 · {_structure.DialogueCount} 句台词 · {_structure.BranchCount} 个分支 · {_structure.EndingCount} 个结局（剧本还没有 @act，先按「全剧」显示）";

        BuildTabs();
        RenderAct();
    }

    private void BuildTabs()
    {
        _tabs.Children.Clear();
        for (var i = 0; i < _structure.Acts.Count; i++)
        {
            var index = i;
            var act = _structure.Acts[i];
            var selected = i == _selectedAct;
            var brand = ((SolidColorBrush)Ui.Brush("BrandBrush")).Color;
            var brand2 = ((SolidColorBrush)Ui.Brush("Brand2Brush")).Color;

            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(new TextBlock
            {
                Text = act.Name,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = selected ? Ui.Brush("TextBrush") : Ui.Brush("DimBrush"),
                VerticalAlignment = VerticalAlignment.Center,
            });
            panel.Children.Add(new Border
            {
                Background = new SolidColorBrush(selected
                    ? Color.FromArgb(52, brand.R, brand.G, brand.B)
                    : Color.FromArgb(26, 142, 155, 196)),
                CornerRadius = new CornerRadius(99),
                Padding = new Thickness(7, 1, 7, 1),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = act.Scenes.Count.ToString(),
                    FontSize = 10,
                    Foreground = selected ? Ui.Brush("Brand2Brush") : Ui.Brush("DimBrush"),
                },
            });

            var button = new Button
            {
                Content = panel,
                Padding = new Thickness(14, 8, 14, 8),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Background = selected
                    ? new SolidColorBrush(Color.FromArgb(34, brand.R, brand.G, brand.B))
                    : Brushes.Transparent,
                BorderBrush = selected
                    ? new SolidColorBrush(Color.FromArgb(130, brand2.R, brand2.G, brand2.B))
                    : Ui.Brush("BorderBrush"),
                BorderThickness = new Thickness(1),
            };
            button.Click += (_, _) =>
            {
                if (_selectedAct == index) return;
                _selectedAct = index;
                BuildTabs();
                RenderAct();
            };
            AutomationProperties.SetName(button, act.Name);
            AutomationProperties.SetAutomationId(button, "act-" + index);
            _tabs.Children.Add(button);
        }
    }

    private void RenderAct()
    {
        _content.Children.Clear();
        if (_structure.Acts.Count == 0) return;
        var act = _structure.Acts[_selectedAct];

        _content.Children.Add(ActHeader(act));

        if (act.Scenes.Count == 0)
        {
            _content.Children.Add(Ui.Text("这一幕还没有场景。在剧本里写一个 #标签 就会出现在这里。", "DimText"));
            return;
        }

        _content.Children.Add(Flow(act));
        _content.Children.Add(CastAndBackgrounds(act));

        var cards = new WrapPanel();
        foreach (var scene in act.Scenes) cards.Children.Add(SceneCard(act, scene));
        _content.Children.Add(cards);
    }

    private static UIElement ActHeader(ScriptAct act)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(act.Name, "H2", 22));
        stack.Children.Add(Ui.Text(
            $"{act.Scenes.Count} 个场景 · {act.DialogueCount} 句台词 · {act.BranchCount} 个分支" +
            (act.HasEnding ? " · 含结局" : "") + $" · 从第 {act.Line} 行开始", "DimText"));
        var card = Ui.Card(stack, 16);
        card.Margin = new Thickness(0, 0, 0, 12);
        return card;
    }

    private UIElement Flow(ScriptAct act)
    {
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 0, 10),
        };
        var flow = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < act.Scenes.Count; i++)
        {
            var scene = act.Scenes[i];
            var chip = Ui.MakeButton("#" + scene.Label, "GhostButton", (_, _) => Jump(scene.Line));
            chip.Padding = new Thickness(12, 6, 12, 6);
            flow.Children.Add(chip);
            if (i < act.Scenes.Count - 1)
            {
                var arrow = Ui.Text("→", "DimText");
                arrow.Margin = new Thickness(5, 0, 5, 0);
                arrow.VerticalAlignment = VerticalAlignment.Center;
                flow.Children.Add(arrow);
            }
        }
        scroll.Content = flow;
        return scroll;
    }

    private UIElement CastAndBackgrounds(ScriptAct act)
    {
        var characters = act.Scenes
            .SelectMany(s => s.Shows.Select(x => x.Who))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var backgrounds = act.Scenes
            .Select(s => s.Background)
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Select(b => b!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var panel = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        panel.Children.Add(Ui.Badge("本幕 " + act.Scenes.Count + " 场", "BrandBrush"));
        if (characters.Count > 0)
            panel.Children.Add(LabelPill("立绘：" + string.Join("、", characters)));
        if (backgrounds.Count > 0)
            panel.Children.Add(LabelPill("背景：" + string.Join("、", backgrounds)));
        if (act.HasEnding) panel.Children.Add(Ui.Badge("含结局", "OkBrush"));
        return panel;
    }

    private static Border LabelPill(string text)
    {
        var border = new Border
        {
            Background = Ui.Brush("GlassBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(99),
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(6, 0, 0, 6),
            Child = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                Foreground = Ui.Brush("DimBrush"),
            },
        };
        return border;
    }

    private UIElement SceneCard(ScriptAct act, ScriptScene scene)
    {
        var width = 348.0;
        var inner = new Grid();
        inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(132) });
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // background preview
        var preview = new Grid();
        preview.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x11, 0x19)) });
        var image = FindBackground(scene.Background);
        if (image != null)
        {
            preview.Children.Add(new Image
            {
                Source = image,
                Stretch = Stretch.UniformToFill,
                Opacity = 0.78,
            });
        }
        preview.Children.Add(new Border
        {
            Background = new LinearGradientBrush(
                Color.FromArgb(20, 0, 0, 0), Color.FromArgb(210, 5, 8, 12), 90),
        });
        var previewText = new Grid { Margin = new Thickness(14, 10, 14, 10), VerticalAlignment = VerticalAlignment.Bottom };
        previewText.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        previewText.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Ui.Text("#" + scene.Label, "H2", 20);
        title.Foreground = Brushes.White;
        previewText.Children.Add(title);
        var lineBadge = new TextBlock
        {
            Text = "第 " + scene.Line + " 行",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromArgb(220, 214, 223, 239)),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(8, 0, 0, 3),
        };
        Grid.SetColumn(lineBadge, 1);
        previewText.Children.Add(lineBadge);
        preview.Children.Add(previewText);
        Grid.SetRow(preview, 0);
        inner.Children.Add(preview);

        // details
        var details = new StackPanel { Margin = new Thickness(14, 12, 14, 12) };
        var meta = new WrapPanel();
        meta.Children.Add(MetaText(scene.Background == null ? "背景 未设置" : "背景 " + scene.Background));
        meta.Children.Add(MetaText(scene.Shows.Count == 0 ? "无立绘" : "立绘 " + scene.CharacterList));
        meta.Children.Add(MetaText(scene.DialogueCount + " 句台词"));
        if (scene.HasMusic) meta.Children.Add(MetaText("♪ BGM"));
        details.Children.Add(meta);

        if (scene.DialoguePreview.Count > 0)
        {
            var quote = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(16, 124, 92, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 124, 92, 255)),
                BorderThickness = new Thickness(2, 0, 0, 0),
                Padding = new Thickness(9, 5, 4, 5),
                Margin = new Thickness(0, 8, 0, 4),
                Child = new TextBlock
                {
                    Text = string.Join("\n", scene.DialoguePreview.Select(TrimLine)),
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 11,
                    LineHeight = 18,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = Ui.Brush("DimBrush"),
                },
            };
            details.Children.Add(quote);
        }

        if (scene.Choices.Count > 0)
        {
            var choices = new TextBlock
            {
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Ui.Brush("Brand2Brush"),
                Margin = new Thickness(0, 4, 0, 0),
                Text = "分支 → " + string.Join(" / ", scene.Choices.Select(c => TargetLabel(c.Target, act))),
            };
            details.Children.Add(choices);
        }
        if (scene.Jumps.Count > 0)
        {
            details.Children.Add(new TextBlock
            {
                Text = "跳转 → " + string.Join(" / ", scene.Jumps.Select(j => TargetLabel(j, act))),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Ui.Brush("WarnBrush"),
                Margin = new Thickness(0, 3, 0, 0),
            });
        }
        if (scene.HasEnding)
        {
            var ending = Ui.Badge("结局", "OkBrush");
            ending.HorizontalAlignment = HorizontalAlignment.Left;
            ending.Margin = new Thickness(0, 8, 0, 0);
            details.Children.Add(ending);
        }

        var footer = new TextBlock
        {
            Text = "点击跳转到第 " + scene.Line + " 行",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 10,
            Foreground = Ui.Brush("DimBrush"),
            Margin = new Thickness(0, 8, 0, 0),
        };
        details.Children.Add(footer);

        Grid.SetRow(details, 1);
        inner.Children.Add(details);

        var card = new Border
        {
            Width = width,
            CornerRadius = new CornerRadius(14),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            Background = Ui.Brush("SurfaceBrush"),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 14, 14),
            Cursor = Cursors.Hand,
            Child = inner,
        };
        card.MouseEnter += (_, _) => card.BorderBrush = Ui.Brush("BrandBrush");
        card.MouseLeave += (_, _) => card.BorderBrush = Ui.Brush("BorderBrush");
        card.MouseLeftButtonUp += (_, _) => Jump(scene.Line);
        return card;
    }

    private static TextBlock MetaText(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = Ui.Brush("DimBrush"),
            Margin = new Thickness(0, 0, 10, 4),
        };
        return block;
    }

    private static string TrimLine(string text) =>
        text.Length <= 42 ? text : text[..41] + "…";

    private string TargetLabel(string target, ScriptAct act)
    {
        var targetAct = _structure.ActOf(target);
        var suffix = targetAct.Length > 0 && !string.Equals(targetAct, act.Name, StringComparison.Ordinal)
            ? $"（{targetAct}）"
            : "";
        return "#" + target + suffix;
    }

    private void Jump(int line)
    {
        AppState.RequestJump(line);
        ((MainWindow)Application.Current.MainWindow).Navigate("workspace");
    }

    private BitmapImage? FindBackground(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || AppState.Current == null) return null;
        if (_bgCache.TryGetValue(name, out var cached)) return cached;
        var asset = AppState.Store.ListAssets(AppState.Current)
            .FirstOrDefault(a => a.Kind == "bg" && a.Name == name);
        BitmapImage? bitmap = null;
        if (asset != null)
        {
            try
            {
                bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth = 640;
                bitmap.UriSource = new Uri(asset.FullPath);
                bitmap.EndInit();
                bitmap.Freeze();
            }
            catch { bitmap = null; }
        }
        _bgCache[name] = bitmap;
        return bitmap;
    }
}

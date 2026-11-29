using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.IO;
using AdvCore;

namespace AdvStudio.Pages;

public sealed class DashboardPage : UserControl
{
    private readonly StackPanel _content = new();
    private readonly Border _skeleton;

    public DashboardPage()
    {
        var root = new Grid();
        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(2, 2, 10, 20),
        };
        _content.Margin = new Thickness(0);
        scroll.Content = _content;
        root.Children.Add(scroll);

        _skeleton = BuildSkeleton();
        root.Children.Add(_skeleton);
        Content = root;

        Build();
        Loaded += async (_, _) =>
        {
            await Task.Delay(420);
            _skeleton.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(220)));
            _skeleton.IsHitTestVisible = false;
            _content.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(320)));
        };
    }

    private void Build()
    {
        if (AppState.Themes.Current.Components.Hero) _content.Children.Add(Hero());
        _content.Children.Add(Section("快速开始", "三条路径，把素材变成可玩的场景"));
        _content.Children.Add(QuickActions());
        _content.Children.Add(Section("最近项目", $"共 {AppState.Projects.Count} 个项目"));
        _content.Children.Add(ProjectList());
        _content.Children.Add(Section("当前工程", "数据来自同一个 projects 目录，可与命令行工具共用"));
        _content.Children.Add(CurrentProjectCard());
    }

    private UIElement Hero()
    {
        var grid = new Grid { Margin = new Thickness(0, 10, 0, 26) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });

        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Ui.Text("NATIVE VISUAL NOVEL WORKBENCH", "DimText"));
        var h = Ui.Text("把故事变成\n可以点击的世界", "H1", 34);
        h.LineHeight = 56;
        h.Margin = new Thickness(0, 12, 0, 12);
        left.Children.Add(h);
        left.Children.Add(Ui.Text("导入图片与音乐，写下文本，剩下交给 ADV Studio。\n原生 WPF 渲染，不依赖浏览器内核。", "Body"));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 24, 0, 0) };
        buttons.Children.Add(Ui.MakeButton("＋ 新建项目", "PrimaryButton", (_, _) => NewProject()));
        var open = Ui.MakeButton("继续当前项目", "GhostButton", (_, _) =>
        {
            if (AppState.Current != null) ((MainWindow)Application.Current.MainWindow).Navigate("workspace");
            else NewProject();
        });
        open.Margin = new Thickness(12, 0, 0, 0);
        buttons.Children.Add(open);
        left.Children.Add(buttons);
        grid.Children.Add(left);

        var right = Ui.Glass(new StackPanel(), 22);
        var inner = (StackPanel)right.Child;
        inner.Children.Add(Ui.Text("当前工程", "DimText"));
        var project = AppState.Current;
        inner.Children.Add(Ui.Text(project?.Title ?? "还没有项目", "H2", 22));
        inner.Children.Add(Ui.Divider(14));
        inner.Children.Add(MetaRow("分辨率", project != null ? $"{project.Width} × {project.Height}" : "—"));
        inner.Children.Add(MetaRow("素材", project != null ? $"{AppState.Store.ListAssets(project).Count} 个" : "—"));
        inner.Children.Add(MetaRow("剧本", project != null ? $"{project.Script.Split('\n').Length} 行" : "—"));
        var go = Ui.MakeButton("进入创作台 →", "PrimaryButton", (_, _) =>
        {
            if (AppState.Current != null) ((MainWindow)Application.Current.MainWindow).Navigate("workspace");
        });
        go.Margin = new Thickness(0, 18, 0, 0);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        inner.Children.Add(go);
        Grid.SetColumn(right, 1);
        right.Margin = new Thickness(30, 0, 0, 0);
        grid.Children.Add(right);
        return grid;
    }

    private UIElement QuickActions()
    {
        var grid = new Grid { Margin = new Thickness(0, 10, 0, 26) };
        for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var items = new (string Glyph, string Title, string Desc, string Key)[]
        {
            ("\uE710", "新建项目", "从模板开始，30 秒得到一个可运行工程", "new"),
            ("\uE8B7", "导入素材", "背景、立绘、音乐、音效，拖进来即可", "workspace"),
            ("\uE945", "AI 编剧", "给出梗概，让模型写出可编译的剧本", "ai"),
        };
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var stack = new StackPanel();
            var iconBorder = new Border
            {
                Width = 40, Height = 40, CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromArgb(38,
                    ((SolidColorBrush)Ui.Brush("BrandBrush")).Color.R,
                    ((SolidColorBrush)Ui.Brush("BrandBrush")).Color.G,
                    ((SolidColorBrush)Ui.Brush("BrandBrush")).Color.B)),
                Child = Ui.Icon(item.Glyph, 18, "BrandBrush"),
            };
            stack.Children.Add(iconBorder);
            var title = Ui.Text(item.Title, "H2");
            title.Margin = new Thickness(0, 16, 0, 6);
            stack.Children.Add(title);
            stack.Children.Add(Ui.Text(item.Desc, "DimText"));
            var card = Ui.SpotlightCard(stack, out _);
            card.Margin = new Thickness(i == 0 ? 0 : 10, 0, 0, 0);
            card.Cursor = System.Windows.Input.Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) =>
            {
                if (item.Key == "new") NewProject();
                else ((MainWindow)Application.Current.MainWindow).Navigate(item.Key);
            };
            Grid.SetColumn(card, i);
            grid.Children.Add(card);
        }
        return grid;
    }

    private UIElement ProjectList()
    {
        var stack = new StackPanel();
        if (AppState.Projects.Count == 0)
        {
            stack.Children.Add(Ui.Text("还没有项目。点右上角「新建项目」开始。", "DimText"));
            return stack;
        }
        string? lastGroup = null;
        Expander? currentGroup = null;
        foreach (var project in AppState.Projects.OrderByDescending(p => Directory.GetLastWriteTime(p.Dir)))
        {
            var updated = Directory.GetLastWriteTime(project.Dir);
            var group = updated.ToString("yyyy-MM-dd") + (updated.Date == DateTime.Today ? "  ·  今天"
                : updated.Date == DateTime.Today.AddDays(-1) ? "  ·  昨天" : "");
            if (group != lastGroup)
            {
                var body = new StackPanel();
                currentGroup = new Expander
                {
                    Header = group,
                    Content = body,
                    IsExpanded = group.Contains("今天"),
                    Margin = new Thickness(0, 8, 0, 4),
                };
                stack.Children.Add(currentGroup);
                lastGroup = group;
            }
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var coverAsset = AppState.Store.ListAssets(project).FirstOrDefault(a => a.Kind == "bg");
            var icon = new Border
            {
                Width = 80, Height = 46, CornerRadius = new CornerRadius(8),
                Background = Ui.Brush("GlassBrush"),
                ClipToBounds = true,
            };
            if (coverAsset != null)
            {
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.DecodePixelWidth = 160;
                    bmp.UriSource = new Uri(coverAsset.FullPath);
                    bmp.EndInit();
                    icon.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
                }
                catch { icon.Child = Ui.Icon("\uE8A5", 16, "Brand2Brush"); }
            }
            else icon.Child = Ui.Icon("\uE8A5", 16, "Brand2Brush");
            row.Children.Add(icon);
            var info = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(Ui.Text(project.Title, "Body", 14));
            var assets = AppState.Store.ListAssets(project).Count;
            info.Children.Add(Ui.Text($"{project.Slug} · {assets} 个素材", "DimText"));
            Grid.SetColumn(info, 1);
            row.Children.Add(info);
            var open = Ui.MakeButton("打开", "GhostButton", (_, _) =>
            {
                AppState.SetProject(project);
                ((MainWindow)Application.Current.MainWindow).Navigate("workspace");
            });
            open.Padding = new Thickness(18, 8, 18, 8);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            actions.Children.Add(open);
            var delete = Ui.MakeButton("删除", "GhostButton", (_, _) =>
            {
                var result = MessageBox.Show($"确定删除项目「{project.Title}」吗？\\n\\n{project.Dir}\\n\\n这个操作不可撤销。",
                    "删除项目", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (result != MessageBoxResult.Yes) return;
                try
                {
                    Directory.Delete(project.Dir, true);
                    AppState.ReloadProjects();
                    AppState.SetProject(AppState.Projects.FirstOrDefault());
                    ((MainWindow)Application.Current.MainWindow).ReloadPage("dashboard");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "删除失败", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            });
            delete.Padding = new Thickness(14, 8, 14, 8);
            delete.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(delete);
            Grid.SetColumn(actions, 2);
            row.Children.Add(actions);
            var card = new Border
            {
                Background = Ui.Brush("GlassBrush"),
                BorderBrush = Ui.Brush("BorderBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 10, 14, 10),
                Child = row,
                Margin = new Thickness(0, 3, 0, 3),
            };
            ((StackPanel)currentGroup!.Content).Children.Add(card);
        }
        return stack;
    }

    private UIElement CurrentProjectCard()
    {
        if (AppState.Current == null) return Ui.Text("未打开项目", "DimText");
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(AppState.Current.Dir, "DimText"));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        actions.Children.Add(Ui.MakeButton("创作台", "GhostButton", (_, _) => ((MainWindow)Application.Current.MainWindow).Navigate("workspace")));
        var ai = Ui.MakeButton("AI 编剧", "GhostButton", (_, _) => ((MainWindow)Application.Current.MainWindow).Navigate("ai"));
        ai.Margin = new Thickness(8, 0, 0, 0);
        actions.Children.Add(ai);
        stack.Children.Add(actions);
        return Ui.Card(stack, 18);
    }

    private static UIElement Section(string title, string subtitle)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 8, 0, 2) };
        stack.Children.Add(Ui.Text(title, "H2", 19));
        stack.Children.Add(Ui.Text(subtitle, "DimText"));
        return stack;
    }

    private static UIElement MetaRow(string label, string value)
    {
        var grid = new Grid { Margin = new Thickness(0, 7, 0, 7) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(Ui.Text(label, "DimText"));
        var v = Ui.Text(value, "Body");
        Grid.SetColumn(v, 1);
        v.HorizontalAlignment = HorizontalAlignment.Right;
        grid.Children.Add(v);
        return grid;
    }

    private void NewProject()
    {
        var dialog = new NewProjectDialog { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() == true)
        {
            ((MainWindow)Application.Current.MainWindow).Navigate("workspace");
        }
    }

    private Border BuildSkeleton()
    {
        var stack = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        for (var i = 0; i < 3; i++)
        {
            var block = new Border
            {
                Height = i == 0 ? 120 : 76,
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                Margin = new Thickness(0, 0, 0, 12),
            };
            block.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 0.75, TimeSpan.FromMilliseconds(700))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
            });
            stack.Children.Add(block);
        }
        return new Border
        {
            Background = Ui.Brush("BgBrush"),
            Child = stack,
            Padding = new Thickness(2),
            IsHitTestVisible = false,
        };
    }
}

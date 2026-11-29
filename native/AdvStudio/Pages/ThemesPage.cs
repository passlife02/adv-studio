using System.Net.Http;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AdvStudio.Pages;

public sealed class ThemesPage : UserControl
{
    private readonly WrapPanel _list = new();

    public ThemesPage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new Grid { Margin = new Thickness(2, 0, 0, 14) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel();
        text.Children.Add(Ui.Text("外观插件", "H1", 28));
        text.Children.Add(Ui.Text($"从 native/themes 与 plugins/themes 加载 · 共 {AppState.Themes.Themes.Count} 套", "DimText"));
        header.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var refresh = Ui.MakeButton("刷新", "GhostButton", (_, _) =>
        {
            AppState.Themes.Load(AppState.Store.Root);
            Rebuild();
            ((MainWindow)Application.Current.MainWindow).SetStatus("主题已刷新");
        });
        buttons.Children.Add(refresh);
        var folder = Ui.MakeButton("插件目录", "GhostButton", (_, _) =>
        {
            var dir = Path.Combine(AppState.Store.Root, "native", "themes");
            Directory.CreateDirectory(dir);
            try { Clipboard.SetText(dir); } catch { }
            MessageBox.Show($"主题目录：\n{dir}\n\n路径已复制。\n把主题 JSON 放进 native/themes 或 plugins/themes，\n独立包放进 plugins/packs/<id>/pack.json，然后点刷新。",
                "外观插件", MessageBoxButton.OK, MessageBoxImage.Information);
        });
        folder.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(folder);
        var urlBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            Width = 360,
            Margin = new Thickness(0, 8, 8, 0),
        };
        var install = Ui.MakeButton("从 URL 安装", "GhostButton", async (_, _) =>
        {
            var url = urlBox.Text.Trim();
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                var json = await http.GetStringAsync(url);
                if (!json.TrimStart().StartsWith("{")) throw new InvalidOperationException("不是 JSON 主题");
                var dir = Path.Combine(AppState.Store.Root, "native", "themes");
                Directory.CreateDirectory(dir);
                var name = "imported-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json";
                File.WriteAllText(Path.Combine(dir, name), json);
                AppState.Themes.Load(AppState.Store.Root);
                Rebuild();
                ((MainWindow)Application.Current.MainWindow).SetStatus("已从 URL 安装主题");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "安装失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        });
        install.Margin = new Thickness(0, 8, 0, 0);
        var installRow = new StackPanel { Orientation = Orientation.Horizontal };
        installRow.Children.Add(urlBox);
        installRow.Children.Add(install);
        text.Children.Add(installRow);
        Grid.SetColumn(buttons, 1);
        header.Children.Add(buttons);
        root.Children.Add(header);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        scroll.Content = _list;
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        Content = root;
        Rebuild();
    }

    private void Rebuild()
    {
        _list.Children.Clear();
        foreach (var theme in AppState.Themes.Themes)
        {
            var stack = new StackPanel { Width = 300 };
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var nameStack = new StackPanel();
            nameStack.Children.Add(Ui.Text(theme.Name, "H2", 18));
            nameStack.Children.Add(Ui.Text(theme.Description, "DimText"));
            top.Children.Add(nameStack);
            if (ReferenceEquals(theme, AppState.Themes.Current))
            {
                var badge = Ui.Badge("使用中", "OkBrush");
                Grid.SetColumn(badge, 1);
                badge.VerticalAlignment = VerticalAlignment.Top;
                top.Children.Add(badge);
            }
            stack.Children.Add(top);
            stack.Children.Add(Ui.Divider(14));

            var swatches = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var key in new[] { "bg", "surface", "brand", "text", "dim" })
            {
                var color = theme.Get(key, "#000000");
                var swatch = new Border
                {
                    Width = 42, Height = 24, CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(color),
                    BorderBrush = Ui.Brush("BorderBrush"), BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 6, 0),
                };
                swatches.Children.Add(swatch);
            }
            stack.Children.Add(swatches);
            stack.Children.Add(Ui.Text(theme.Author, "DimText"));
            var apply = Ui.MakeButton("应用这套外观", "GhostButton", (_, _) => Apply(theme));
            apply.Margin = new Thickness(0, 14, 0, 0);
            apply.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Children.Add(apply);

            var card = Ui.SpotlightCard(stack, out _);
            card.Width = 330;
            card.Margin = new Thickness(0, 0, 14, 14);
            _list.Children.Add(card);
        }
    }

    private void Apply(Theme theme)
    {
        if (Application.Current.MainWindow is MainWindow main)
        {
            main.ApplyTheme(theme);
            main.SetStatus("已切换外观：" + theme.Name);
        }
        Rebuild();
    }
}

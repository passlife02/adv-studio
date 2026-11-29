using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AdvStudio.Pages;

/// <summary>
/// 原生工具箱。卡片会随窗口宽度在 1/2 列之间切换，
/// 整页放进 ScrollViewer，分屏时也不会把下面的板块挤没。
/// </summary>
public sealed class ToolboxPage : UserControl
{
    private readonly Grid _cards = new();
    private readonly ScrollViewer _scroll;
    private readonly List<UIElement> _cardList = new();
    private int _columns;

    public ToolboxPage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Margin = new Thickness(2, 0, 0, 12) };
        header.Children.Add(Ui.Text("原生工具箱", "H1", 28));
        header.Children.Add(Ui.Text("从 FeHelper 的工具思路移植：JSON、时间戳、颜色、编码，全部在本地处理", "DimText"));
        header.Children.Add(Ui.Text("选一个卡片 → 粘贴/输入 → 点对应按钮 → 结果在下方。窗口变窄时卡片会自动改为单列，整页可滚动。", "DimText"));
        root.Children.Add(header);

        _scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 6, 12),
        };
        _scroll.Content = _cards;
        Grid.SetRow(_scroll, 1);
        root.Children.Add(_scroll);

        _cardList.Add(JsonCard());
        _cardList.Add(TimeCard());
        _cardList.Add(ColorCard());
        _cardList.Add(CodecCard());

        Content = root;
        SizeChanged += (_, _) => LayoutCards();
        Loaded += (_, _) => LayoutCards();
    }

    private void LayoutCards()
    {
        var width = ActualWidth - 18;
        if (width <= 0) width = _scroll.ViewportWidth;
        var columns = width >= 900 ? 2 : 1;
        if (columns == _columns && _cards.Children.Count == _cardList.Count && _cards.Children.Count > 0) return;
        _columns = columns;

        _cards.Children.Clear();
        _cards.ColumnDefinitions.Clear();
        _cards.RowDefinitions.Clear();
        for (var c = 0; c < columns; c++)
            _cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var rows = (int)Math.Ceiling(_cardList.Count / (double)columns);
        for (var r = 0; r < rows; r++)
            _cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (var i = 0; i < _cardList.Count; i++)
        {
            var card = _cardList[i];
            if (card is FrameworkElement element) element.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(card, i % columns);
            Grid.SetRow(card, i / columns);
            _cards.Children.Add(card);
        }
    }

    private static Border JsonCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text("JSON 格式化", "H2", 18));
        panel.Children.Add(Ui.Text("粘贴 JSON，点「格式化」或「压缩」", "DimText"));
        var input = EditorBox("{\"name\":\"ADV Studio\",\"native\":true}", 140);
        var output = EditorBox("", 140, readOnly: true);
        panel.Children.Add(input);
        var row = ButtonRow(
            Ui.MakeButton("格式化", "PrimaryButton", (_, _) =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(input.Text);
                    output.Text = JsonSerializer.Serialize(doc.RootElement,
                        new JsonSerializerOptions { WriteIndented = true });
                }
                catch (Exception ex) { output.Text = "JSON 错误：" + ex.Message; }
            }),
            Ui.MakeButton("压缩", "GhostButton", (_, _) =>
            {
                try
                {
                    using var doc = JsonDocument.Parse(input.Text);
                    output.Text = JsonSerializer.Serialize(doc.RootElement);
                }
                catch (Exception ex) { output.Text = "JSON 错误：" + ex.Message; }
            }));
        panel.Children.Add(row);
        panel.Children.Add(output);
        return Ui.Card(panel, 16);
    }

    private static Border TimeCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text("时间戳转换", "H2", 18));
        panel.Children.Add(Ui.Text("输入 Unix 秒或日期，点对应按钮", "DimText"));
        var input = SingleLineBox(DateTimeOffset.Now.ToUnixTimeSeconds().ToString());
        var output = SingleLineBox("", readOnly: true);
        panel.Children.Add(input);
        panel.Children.Add(ButtonRow(
            Ui.MakeButton("秒 → 日期", "PrimaryButton", (_, _) =>
            {
                if (long.TryParse(input.Text.Trim(), out var seconds))
                    output.Text = DateTimeOffset.FromUnixTimeSeconds(seconds).ToLocalTime()
                        .ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
                else output.Text = "请输入 Unix 秒";
            }),
            Ui.MakeButton("日期 → 秒", "GhostButton", (_, _) =>
            {
                if (DateTimeOffset.TryParse(input.Text.Trim(), out var date))
                    output.Text = date.ToUnixTimeSeconds().ToString();
                else output.Text = "请输入日期，例如 2026-11-27 20:00:00";
            }),
            Ui.MakeButton("现在", "GhostButton", (_, _) =>
            {
                var now = DateTimeOffset.Now;
                input.Text = now.ToUnixTimeSeconds().ToString();
                output.Text = now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
            })));
        panel.Children.Add(output);
        return Ui.Card(panel, 16);
    }

    private static Border ColorCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text("颜色转换", "H2", 18));
        panel.Children.Add(Ui.Text("输入 #HEX，点「解析」查看 RGB/HSL", "DimText"));
        var input = SingleLineBox("#7C5CFF");
        var preview = new Border
        {
            Height = 34,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromRgb(0x7C, 0x5C, 0xFF)),
            Margin = new Thickness(0, 8, 0, 8),
        };
        var output = EditorBox("", 92, readOnly: true);
        panel.Children.Add(input);
        panel.Children.Add(ButtonRow(Ui.MakeButton("解析", "PrimaryButton", (_, _) =>
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(input.Text.Trim())!;
                preview.Background = new SolidColorBrush(color);
                var (h, s, l) = ToHsl(color);
                output.Text = $"HEX  #{color.R:X2}{color.G:X2}{color.B:X2}\n" +
                              $"RGB  {color.R}, {color.G}, {color.B}\n" +
                              $"HSL  {h:0}°, {s:0}%, {l:0}%";
            }
            catch (Exception ex) { output.Text = "颜色错误：" + ex.Message; }
        })));
        panel.Children.Add(preview);
        panel.Children.Add(output);
        return Ui.Card(panel, 16);
    }

    private static Border CodecCard()
    {
        var panel = new StackPanel();
        panel.Children.Add(Ui.Text("Base64 / URL 编码", "H2", 18));
        panel.Children.Add(Ui.Text("输入文本，选择编码或解码", "DimText"));
        var input = EditorBox("你好，ADV Studio", 92);
        var output = EditorBox("", 92, readOnly: true);
        panel.Children.Add(input);
        panel.Children.Add(ButtonRow(
            Ui.MakeButton("Base64 编码", "GhostButton", (_, _) =>
                output.Text = Convert.ToBase64String(Encoding.UTF8.GetBytes(input.Text))),
            Ui.MakeButton("Base64 解码", "GhostButton", (_, _) =>
            {
                try { output.Text = Encoding.UTF8.GetString(Convert.FromBase64String(input.Text.Trim())); }
                catch { output.Text = "不是合法 Base64"; }
            }),
            Ui.MakeButton("URL 编码", "GhostButton", (_, _) =>
                output.Text = Uri.EscapeDataString(input.Text)),
            Ui.MakeButton("URL 解码", "GhostButton", (_, _) =>
                Uri.UnescapeDataString(input.Text))));
        panel.Children.Add(output);
        return Ui.Card(panel, 16);
    }

    private static WrapPanel ButtonRow(params UIElement[] children)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) };
        foreach (var child in children)
        {
            if (child is FrameworkElement element) element.Margin = new Thickness(0, 0, 8, 6);
            row.Children.Add(child);
        }
        return row;
    }

    private static TextBox SingleLineBox(string text, bool readOnly = false) => new()
    {
        Text = text,
        Style = (Style)Application.Current.Resources["InputBox"],
        IsReadOnly = readOnly,
        AcceptsReturn = false,
        TextWrapping = TextWrapping.NoWrap,
        VerticalContentAlignment = VerticalAlignment.Center,
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        MinHeight = 42,
        Margin = new Thickness(0, 6, 0, 0),
    };

    private static TextBox EditorBox(string text, double minHeight, bool readOnly = false) => new()
    {
        Text = text,
        Style = (Style)Application.Current.Resources["InputBox"],
        IsReadOnly = readOnly,
        AcceptsReturn = true,
        TextWrapping = TextWrapping.Wrap,
        VerticalContentAlignment = VerticalAlignment.Top,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        MinHeight = minHeight,
        MaxHeight = minHeight + 120,
        Margin = new Thickness(0, 6, 0, 0),
    };

    private static (double H, double S, double L) ToHsl(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        if (Math.Abs(max - min) < 0.0001) return (0, 0, l * 100);
        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h;
        if (Math.Abs(max - r) < 0.0001) h = (g - b) / d + (g < b ? 6 : 0);
        else if (Math.Abs(max - g) < 0.0001) h = (b - r) / d + 2;
        else h = (r - g) / d + 4;
        return (h * 60, s * 100, l * 100);
    }
}

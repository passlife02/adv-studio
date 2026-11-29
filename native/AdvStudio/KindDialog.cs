using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AdvStudio;

public sealed class KindDialog : Window
{
    public string Kind { get; private set; } = "bg";

    public KindDialog()
    {
        Width = 380;
        Height = 300;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Brush("BgBrush");
        var root = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(24),
        };
        Content = root;
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text("导入到哪一类？", "H1", 22));
        stack.Children.Add(Ui.Text("分类决定素材被 @bg / @show / @bgm / @se 引用。", "DimText"));
        var grid = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var items = new (string Kind, string Label)[] { ("bg", "背景"), ("chara", "立绘"), ("bgm", "音乐"), ("se", "音效") };
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var button = Ui.MakeButton(item.Label, "GhostButton", (_, _) => { Kind = item.Kind; DialogResult = true; Close(); });
            button.Height = 64;
            button.Margin = new Thickness(i % 2 == 0 ? 0 : 6, i / 2 == 0 ? 0 : 6, i % 2 == 0 ? 6 : 0, 0);
            Grid.SetRow(button, i / 2);
            Grid.SetColumn(button, i % 2);
            grid.Children.Add(button);
        }
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition());
        stack.Children.Add(grid);
        root.Child = stack;
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}

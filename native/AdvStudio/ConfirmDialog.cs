using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AdvStudio;

/// <summary>危险操作确认弹窗（删除幕等），保持和 PromptDialog 一致的暗色外观。</summary>
public sealed class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string confirmText = "删除")
    {
        Title = title;
        Width = 480;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Ui.Brush("BgBrush");

        var root = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(26),
        };
        Content = root;
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(title, "H1", 24));
        var body = Ui.Text(message, "DimText");
        body.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(body);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 22, 0, 0),
        };
        var cancel = Ui.MakeButton("取消", "GhostButton", (_, _) => Close());
        cancel.Width = 110;
        cancel.Height = 42;
        cancel.Margin = new Thickness(0, 0, 10, 0);
        var ok = new Button
        {
            Content = confirmText,
            Width = 130,
            Height = 42,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 15,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(0xD9, 0x53, 0x4F)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
        };
        ok.Click += (_, _) =>
        {
            DialogResult = true;
            Close();
        };
        actions.Children.Add(cancel);
        actions.Children.Add(ok);
        stack.Children.Add(actions);
        root.Child = stack;

        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Loaded += (_, _) => cancel.Focus();
    }
}

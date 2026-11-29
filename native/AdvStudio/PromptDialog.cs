using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AdvStudio;

/// <summary>轻量文本输入弹窗：新建幕 / 新建场景时收集名称。</summary>
public sealed class PromptDialog : Window
{
    public string Value { get; private set; } = "";
    public bool OptionChecked => _option?.IsChecked == true;
    private readonly TextBox _input;
    private readonly TextBlock _error;
    private readonly CheckBox? _option;
    private readonly Func<string, string?>? _validate;

    public PromptDialog(string title, string message, string initial, Func<string, string?>? validate = null,
        string? optionText = null, bool optionChecked = false)
    {
        _validate = validate;
        Title = title;
        Width = 500;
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
        stack.Children.Add(Ui.Text(message, "DimText"));
        _input = new TextBox
        {
            Text = initial,
            Style = (Style)Application.Current.Resources["InputBox"],
            FontSize = 18,
            Height = 46,
            Margin = new Thickness(0, 18, 0, 0),
            Padding = new Thickness(12, 0, 12, 0),
        };
        _input.SelectAll();
        AutomationProperties.SetName(_input, title);
        stack.Children.Add(_input);
        _error = new TextBlock
        {
            Text = "",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x8A)),
            Margin = new Thickness(0, 6, 0, 0),
            Visibility = Visibility.Collapsed,
        };
        stack.Children.Add(_error);

        if (optionText != null)
        {
            _option = new CheckBox
            {
                Content = optionText,
                IsChecked = optionChecked,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = Ui.Brush("TextBrush"),
                Margin = new Thickness(0, 12, 0, 0),
                Cursor = Cursors.Hand,
            };
            stack.Children.Add(_option);
        }

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0),
        };
        var cancel = Ui.MakeButton("取消", "GhostButton", (_, _) => Close());
        cancel.Width = 110;
        cancel.Height = 42;
        cancel.Margin = new Thickness(0, 0, 10, 0);
        var ok = Ui.MakeButton("创建", "PrimaryButton", (_, _) => Confirm());
        ok.Width = 120;
        ok.Height = 42;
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
            else if (e.Key == Key.Enter) Confirm();
        };
        Loaded += (_, _) => _input.Focus();
    }

    private void Confirm()
    {
        var value = _input.Text.Trim();
        var error = _validate?.Invoke(value);
        if (error != null)
        {
            _error.Text = error;
            _error.Visibility = Visibility.Visible;
            return;
        }
        Value = value;
        DialogResult = true;
        Close();
    }
}

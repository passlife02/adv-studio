using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AdvCore;
using AdvRuntime;

namespace AdvStudio;

public sealed class PreviewWindow : Window
{
    private readonly PlayerControl _player;
    private readonly GameData _data;
    private readonly Border _debugBar;
    private readonly ComboBox _sceneCombo;
    private readonly TextBlock _where;
    private readonly TextBlock _flags;
    private readonly TextBox _varInput;
    private readonly DispatcherTimer _timer;

    public PreviewWindow(GameData data, string assetsRoot, string? saveDir = null,
        string? startLabel = null, bool showDebug = false)
    {
        _data = data;
        Title = "预览 · " + data.Meta.Title + (startLabel == null ? "" : " · #" + startLabel);
        Width = 1280;
        Height = 800;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Brushes.Black;

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Content = grid;

        _debugBar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(238, 8, 12, 20)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(14, 8, 14, 8),
            Visibility = showDebug ? Visibility.Visible : Visibility.Collapsed,
        };
        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var tag = new TextBlock
        {
            Text = "调试",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };
        bar.Children.Add(tag);

        _sceneCombo = new ComboBox
        {
            Height = 30,
            Margin = new Thickness(0, 0, 8, 0),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x22, 0x40)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)),
            ToolTip = "选择场景后跳转",
        };
        foreach (var pair in _data.Labels.OrderBy(pair => pair.Value))
            _sceneCombo.Items.Add(pair.Key);
        if (startLabel != null && _data.Labels.ContainsKey(startLabel)) _sceneCombo.SelectedItem = startLabel;
        Grid.SetColumn(_sceneCombo, 1);
        bar.Children.Add(_sceneCombo);

        var jump = Ui.MakeButton("跳转", "GhostButton", (_, _) =>
        {
            if (_sceneCombo.SelectedItem is string label && _data.Labels.TryGetValue(label, out var node))
            {
                _player.StartAt(node);
                UpdateDebug();
            }
        });
        jump.Height = 30;
        jump.Padding = new Thickness(12, 0, 12, 0);
        jump.Margin = new Thickness(0, 0, 14, 0);
        jump.Foreground = Brushes.White;
        jump.Background = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
        jump.BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255));
        jump.BorderThickness = new Thickness(1);
        jump.Content = new TextBlock
        {
            Text = "跳转",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(jump, "跳转到场景");
        Grid.SetColumn(jump, 2);
        bar.Children.Add(jump);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        _where = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xE6)),
        };
        _flags = new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Code, Microsoft YaHei UI"),
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 700,
        };
        info.Children.Add(_where);
        info.Children.Add(_flags);
        Grid.SetColumn(info, 3);
        bar.Children.Add(info);
        var varRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 6, 0, 0),
        };
        varRow.Children.Add(new TextBlock
        {
            Text = "变量",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        _varInput = new TextBox
        {
            Width = 220,
            Height = 28,
            FontFamily = new FontFamily("Cascadia Code, Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x22, 0x40)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 0, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            ToolTip = "输入 变量名=值，例如 affection=3",
        };
        AutomationProperties.SetName(_varInput, "调试变量");
        varRow.Children.Add(_varInput);
        var applyVar = Ui.MakeButton("应用", "GhostButton", (_, _) =>
        {
            var text = _varInput.Text.Trim();
            var split = text.IndexOf('=');
            if (split <= 0) return;
            _player.SetDebugVariable(text[..split], text[(split + 1)..]);
            _varInput.Clear();
            UpdateDebug();
        });
        applyVar.Height = 28;
        applyVar.Padding = new Thickness(10, 0, 10, 0);
        applyVar.Margin = new Thickness(8, 0, 8, 0);
        applyVar.Foreground = Brushes.White;
        applyVar.Content = new TextBlock
        {
            Text = "应用",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(applyVar, "应用调试变量");
        varRow.Children.Add(applyVar);
        varRow.Children.Add(new TextBlock
        {
            Text = "例如 affection=3 · ng_plus=true；用于测试条件分支，不写回存档",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 10,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94)),
            VerticalAlignment = VerticalAlignment.Center,
        });
        _debugBar.Child = new StackPanel { Children = { bar, varRow } };
        grid.Children.Add(_debugBar);

        _player = new PlayerControl();
        Grid.SetRow(_player, 1);
        grid.Children.Add(_player);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _timer.Tick += (_, _) => UpdateDebug();

        Loaded += (_, _) =>
        {
            _player.Load(data, assetsRoot, saveDir);
            if (startLabel != null && data.Labels.TryGetValue(startLabel, out var node))
                _player.StartAt(node);
            _player.Focus();
            UpdateDebug();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F1)
            {
                _debugBar.Visibility = _debugBar.Visibility == Visibility.Visible
                    ? Visibility.Collapsed
                    : Visibility.Visible;
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _player.HandleEscape();
                e.Handled = true;
            }
        };
    }

    private void UpdateDebug()
    {
        var scene = string.IsNullOrWhiteSpace(_player.CurrentScene) ? "—" : "#" + _player.CurrentScene;
        var line = _player.CurrentLine;
        _where.Text = line > 0
            ? $"{scene}   ·   第 {line} 行   ·   节点 {_player.CurrentNode}"
            : $"{scene}   ·   节点 {_player.CurrentNode}";
        _flags.Text = _player.DebugFlags;
        if (_sceneCombo.IsKeyboardFocusWithin || _sceneCombo.IsDropDownOpen) return;
        var current = _player.CurrentScene;
        if (!string.IsNullOrWhiteSpace(current) && _sceneCombo.SelectedItem as string != current)
            _sceneCombo.SelectedItem = current;
    }
}

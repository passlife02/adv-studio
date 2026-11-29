using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AdvCore;

namespace AdvStudio;

public sealed class NewProjectDialog : Window
{
    private readonly TextBox _name;
    private readonly TextBox _title;

    public NewProjectDialog()
    {
        Width = 480;
        Height = 330;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Brush("BgBrush");
        AllowsTransparency = false;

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
        stack.Children.Add(Ui.Text("新建项目", "H1", 24));
        stack.Children.Add(Ui.Text("项目会创建在 projects/ 目录下，并自带一张背景和一张立绘。", "DimText"));
        stack.Children.Add(Space(18));

        stack.Children.Add(Ui.Text("项目名（文件夹）", "DimText"));
        _name = new TextBox { Style = (Style)Application.Current.Resources["InputBox"], Margin = new Thickness(0, 6, 0, 12), Text = "my_game" };
        stack.Children.Add(_name);

        stack.Children.Add(Ui.Text("游戏标题", "DimText"));
        _title = new TextBox { Style = (Style)Application.Current.Resources["InputBox"], Margin = new Thickness(0, 6, 0, 18), Text = "我的第一部 Galgame" };
        stack.Children.Add(_title);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = Ui.MakeButton("取消", "GhostButton", (_, _) => { DialogResult = false; Close(); });
        buttons.Children.Add(cancel);
        var create = Ui.MakeButton("创建", "PrimaryButton", (_, _) => Create());
        create.Margin = new Thickness(10, 0, 0, 0);
        buttons.Children.Add(create);
        stack.Children.Add(buttons);

        root.Child = stack;
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); if (e.Key == Key.Enter) Create(); };
        Loaded += (_, _) => { _name.Focus(); _name.SelectAll(); };
    }

    private static UIElement Space(double height) => new Border { Height = height };

    private void Create()
    {
        var name = _name.Text.Trim();
        if (name.Length == 0)
        {
            MessageBox.Show("请输入项目名", "ADV Studio", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        try
        {
            var project = AppState.Store.Create(name, _title.Text.Trim());
            AppState.ReloadProjects();
            AppState.SetProject(project);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show("创建失败：" + ex.Message, "ADV Studio", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

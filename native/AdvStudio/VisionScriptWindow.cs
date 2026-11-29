using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AdvStudio;

/// <summary>识图生成的 ADV 场景预览：复制或追加到 story.adv。</summary>
public sealed class VisionScriptWindow : Window
{
    public VisionScriptWindow(string script, string path)
    {
        Title = "识图场景预览";
        Width = 900;
        Height = 700;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Brush("SurfaceBrush");
        var root = new Grid { Margin = new Thickness(20) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        header.Children.Add(Ui.Text("识图场景预览", "H1", 24));
        header.Children.Add(Ui.Text("已保存到 " + path, "DimText", 10));
        root.Children.Add(header);

        var editor = new TextBox
        {
            Text = script,
            IsReadOnly = true,
            AcceptsReturn = true,
            AcceptsTab = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Code, Consolas, Microsoft YaHei UI"),
            FontSize = 12,
            Background = Ui.Brush("SurfaceAltBrush"),
            Foreground = Ui.Brush("TextBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 0, 0, 12),
        };
        AutomationProperties.SetName(editor, "识图生成的剧本");
        Grid.SetRow(editor, 1);
        root.Children.Add(editor);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var copy = Ui.MakeButton("复制", "GhostButton", (_, _) =>
        {
            Clipboard.SetText(script);
            header.Children[1] = Ui.Text("已复制到剪贴板", "DimText", 10);
        });
        copy.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(copy);
        var append = Ui.MakeButton("追加到 story.adv", "PrimaryButton", (_, _) => Append(script));
        append.Margin = new Thickness(0, 0, 8, 0);
        actions.Children.Add(append);
        actions.Children.Add(Ui.MakeButton("关闭", "GhostButton", (_, _) => Close()));
        Grid.SetRow(actions, 2);
        root.Children.Add(actions);
        Content = root;
    }

    private void Append(string script)
    {
        if (AppState.Current == null) return;
        var confirm = new ConfirmDialog("追加到剧本末尾？",
            "会把识图场景追加到 story.adv 末尾。它不会自动从现有场景跳转过去，可以用剧情规划或脚本手动连线。",
            "追加")
        { Owner = this };
        if (confirm.ShowDialog() != true) return;
        var text = AppState.Current.Script.TrimEnd();
        if (text.Length > 0) text += "\n\n";
        text += script;
        AppState.SaveCurrent(text);
        AppState.NotifyScriptChanged();
        MessageBox.Show("已追加到 story.adv。", "ADV Studio", MessageBoxButton.OK, MessageBoxImage.Information);
        if (Owner is MainWindow main) main.Navigate("workspace");
        Close();
    }
}

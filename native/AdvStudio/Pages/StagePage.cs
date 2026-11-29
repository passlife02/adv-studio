using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AdvCore;

namespace AdvStudio.Pages;

/// <summary>
/// 舞台站位：按 @act 分幕，选择一幕里的场景，拖动立绘写回 @show pos。
/// 立绘状态会从上一场继承（和运行时一致），继承的立绘也可以直接拖。
/// </summary>
public sealed class StagePage : UserControl
{
    private readonly StackPanel _actTabs = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _sceneList = new();
    private readonly Canvas _canvas = new();
    private readonly TextBlock _hint;
    private readonly TextBlock _info;
    private readonly TextBlock _stageBadge;
    private readonly WrapPanel _cast = new() { Margin = new Thickness(0, 8, 0, 8) };
    private readonly Dictionary<string, BitmapImage?> _imageCache = new(StringComparer.OrdinalIgnoreCase);

    private ScriptStructure _structure = new();
    private List<AssetInfo> _assets = new();
    private int _actIndex;
    private string _sceneLabel = "";
    private Image? _drag;
    private Point _dragStart;
    private double _dragLeft;
    private double _dragTop;
    private Button _renameAct = null!;
    private Button _moveActUp = null!;
    private Button _moveActDown = null!;
    private Button _deleteAct = null!;
    private Button _undoButton = null!;
    private Button _renameScene = null!;
    private Button _deleteScene = null!;
    private Button _moveSceneUp = null!;
    private Button _moveSceneDown = null!;

    public StagePage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // header
        var header = new Grid { Margin = new Thickness(2, 0, 0, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new StackPanel();
        title.Children.Add(Ui.Text("舞台站位", "H1", 28));
        title.Children.Add(Ui.Text("按幕选择场景，拖动立绘调整位置；点幕标签右侧的 + 新建幕", "DimText"));
        header.Children.Add(title);
        var headerActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var newScene = Ui.MakeButton("+ 新建场景", "GhostButton", (_, _) => CreateScene());
        newScene.Margin = new Thickness(0, 0, 8, 0);
        newScene.IsEnabled = AppState.Current != null;
        var editScript = Ui.MakeButton("编辑剧本", "GhostButton", (_, _) => EditScript());
        editScript.Margin = new Thickness(0, 0, 8, 0);
        editScript.IsEnabled = AppState.Current != null;
        _undoButton = Ui.MakeButton("撤销", "GhostButton", (_, _) => UndoScript());
        _undoButton.Margin = new Thickness(0, 0, 8, 0);
        var refresh = Ui.MakeButton("刷新", "GhostButton", (_, _) => Rebuild());
        headerActions.Children.Add(newScene);
        headerActions.Children.Add(editScript);
        headerActions.Children.Add(_undoButton);
        headerActions.Children.Add(refresh);
        Grid.SetColumn(headerActions, 1);
        header.Children.Add(headerActions);
        root.Children.Add(header);

        // act tabs
        var tabScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 0, 10),
        };
        tabScroll.Content = _actTabs;
        Grid.SetRow(tabScroll, 1);
        root.Children.Add(tabScroll);

        // body
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(272) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(body, 2);
        root.Children.Add(body);

        var leftScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 12, 0),
        };
        var left = new StackPanel();
        left.Children.Add(Ui.Text("本幕场景", "DimText"));
        var createHint = Ui.Text("幕 = @act，场景 = #标签。\n幕标签右侧 + 新建幕；右上角新建场景 / 撤销 / 编辑剧本。", "DimText");
        createHint.Margin = new Thickness(0, 6, 0, 0);
        left.Children.Add(createHint);
        var actActions = new WrapPanel { Margin = new Thickness(0, 8, 0, 2) };
        _renameAct = ActActionButton("重命名", RenameAct);
        _moveActUp = ActActionButton("上移", () => MoveAct(-1));
        _moveActDown = ActActionButton("下移", () => MoveAct(1));
        _deleteAct = ActActionButton("删除", DeleteAct);
        _deleteAct.Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0x6B, 0x6B));
        actActions.Children.Add(_renameAct);
        actActions.Children.Add(_moveActUp);
        actActions.Children.Add(_moveActDown);
        actActions.Children.Add(_deleteAct);
        left.Children.Add(actActions);
        _sceneList.Margin = new Thickness(0, 6, 0, 6);
        left.Children.Add(_sceneList);
        var sceneActions = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
        _moveSceneUp = ActActionButton("↑", () => MoveScene(-1));
        _moveSceneUp.Width = 28;
        _moveSceneUp.Padding = new Thickness(0);
        _moveSceneUp.FontSize = 13;
        _moveSceneDown = ActActionButton("↓", () => MoveScene(1));
        _moveSceneDown.Width = 28;
        _moveSceneDown.Padding = new Thickness(0);
        _moveSceneDown.FontSize = 13;
        _renameScene = ActActionButton("重命名场景", RenameScene);
        _deleteScene = ActActionButton("删除场景", DeleteScene);
        _deleteScene.Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0x6B, 0x6B));
        sceneActions.Children.Add(_moveSceneUp);
        sceneActions.Children.Add(_moveSceneDown);
        sceneActions.Children.Add(_renameScene);
        sceneActions.Children.Add(_deleteScene);
        left.Children.Add(sceneActions);
        _info = Ui.Text("", "DimText");
        _info.TextWrapping = TextWrapping.Wrap;
        left.Children.Add(_info);
        left.Children.Add(_cast);
        left.Children.Add(Ui.Text("拖动立绘会写回 @show pos；坐标基于 1920×1080。", "DimText"));
        var leftCard = Ui.Glass(left, 16);
        leftCard.VerticalAlignment = VerticalAlignment.Top;
        leftScroll.Content = leftCard;
        body.Children.Add(leftScroll);

        // stage
        var stageCard = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x07, 0x0B, 0x11)),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            ClipToBounds = true,
        };
        var stageGrid = new Grid();
        var viewbox = new Viewbox { Stretch = Stretch.Uniform, Margin = new Thickness(10) };
        _canvas.Width = 1920;
        _canvas.Height = 1080;
        _canvas.Background = new SolidColorBrush(Color.FromRgb(0x05, 0x07, 0x0B));
        viewbox.Child = _canvas;
        stageGrid.Children.Add(viewbox);

        _stageBadge = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.FromArgb(220, 214, 223, 239)),
            Text = "",
        };
        var badgeBorder = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(150, 6, 9, 16)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(10, 5, 10, 5),
            Margin = new Thickness(16),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = _stageBadge,
            IsHitTestVisible = false,
        };
        stageGrid.Children.Add(badgeBorder);
        stageCard.Child = stageGrid;
        _hint = Ui.Text("这个场景还没有立绘，写一条 @show 试试。", "DimText");
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(stageCard, 1);
        body.Children.Add(stageCard);

        Content = root;
        Loaded += (_, _) => Rebuild();
        Rebuild();
    }

    private void Rebuild()
    {
        _imageCache.Clear();
        _structure = ScriptStructure.Parse(AppState.Current?.Script);
        _assets = AppState.Current == null
            ? new List<AssetInfo>()
            : AppState.Store.ListAssets(AppState.Current).ToList();
        if (_actIndex >= _structure.Acts.Count) _actIndex = Math.Max(0, _structure.Acts.Count - 1);

        BuildActTabs();
        SelectScene(_sceneLabel, true);
        UpdateUndoButton();
    }

    private void BuildActTabs()
    {
        _actTabs.Children.Clear();
        for (var i = 0; i < _structure.Acts.Count; i++)
        {
            var index = i;
            var act = _structure.Acts[i];
            var selected = i == _actIndex;
            var brand = ((SolidColorBrush)Ui.Brush("BrandBrush")).Color;
            var brand2 = ((SolidColorBrush)Ui.Brush("Brand2Brush")).Color;
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(new TextBlock
            {
                Text = act.Name,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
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
                Padding = new Thickness(12, 7, 12, 7),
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
                if (_actIndex == index) return;
                _actIndex = index;
                _sceneLabel = "";
                BuildActTabs();
                SelectScene("", true);
            };
            AutomationProperties.SetName(button, act.Name);
            AutomationProperties.SetAutomationId(button, "act-" + index);
            _actTabs.Children.Add(button);
        }

        var addAct = Ui.MakeButton("+", "GhostButton", (_, _) => CreateAct());
        addAct.Width = 40;
        addAct.Height = 34;
        addAct.Padding = new Thickness(0);
        addAct.Margin = new Thickness(2, 0, 0, 0);
        addAct.FontSize = 18;
        addAct.ToolTip = "新建幕：写入 @act 和新场景";
        addAct.IsEnabled = AppState.Current != null;
        AutomationProperties.SetName(addAct, "新建幕");
        _actTabs.Children.Add(addAct);
    }

    private void BuildSceneList()
    {
        _sceneList.Children.Clear();
        _cast.Children.Clear();
        UpdateActActions();
        UpdateSceneActions();
        if (_structure.Acts.Count == 0) return;
        var act = _structure.Acts[_actIndex];
        if (act.Scenes.Count == 0)
        {
            var empty = new StackPanel();
            empty.Children.Add(Ui.Text("这一幕还没有场景。", "DimText"));
            var create = Ui.MakeButton("+ 新建场景", "PrimaryButton", (_, _) => CreateScene());
            create.Margin = new Thickness(0, 10, 0, 0);
            create.HorizontalAlignment = HorizontalAlignment.Left;
            empty.Children.Add(create);
            _sceneList.Children.Add(empty);
            return;
        }
        foreach (var scene in act.Scenes)
        {
            var selected = string.Equals(scene.Label, _sceneLabel, StringComparison.OrdinalIgnoreCase);
            var brand = ((SolidColorBrush)Ui.Brush("BrandBrush")).Color;
            var row = new StackPanel();
            row.Children.Add(new TextBlock
            {
                Text = "#" + scene.Label,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 12,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Ui.Brush("TextBrush"),
            });
            row.Children.Add(new TextBlock
            {
                Text = $"{scene.DialogueCount} 句 · {scene.Shows.Count} 立绘" +
                       (scene.Choices.Count > 0 ? $" · {scene.Choices.Count} 分支" : "") +
                       (scene.HasEnding ? " · 结局" : ""),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 10,
                Foreground = Ui.Brush("DimBrush"),
                Margin = new Thickness(0, 2, 0, 0),
            });
            var button = new Button
            {
                Content = row,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                Background = selected
                    ? new SolidColorBrush(Color.FromArgb(34, brand.R, brand.G, brand.B))
                    : Brushes.Transparent,
                BorderBrush = selected ? Ui.Brush("BrandBrush") : Ui.Brush("BorderBrush"),
                BorderThickness = new Thickness(1),
            };
            var label = scene.Label;
            button.Click += (_, _) => SelectScene(label, true);
            AutomationProperties.SetName(button, "#" + scene.Label);
            _sceneList.Children.Add(button);
        }
    }

    private static Button ActActionButton(string text, Action action)
    {
        var button = Ui.MakeButton(text, "GhostButton", (_, _) => action());
        button.Height = 28;
        button.FontSize = 11;
        button.Padding = new Thickness(7, 2, 7, 2);
        button.Margin = new Thickness(0, 0, 5, 4);
        return button;
    }

    private void UpdateActActions()
    {
        if (_renameAct == null) return;
        var explicitAct = IsExplicitAct(_actIndex);
        _renameAct.IsEnabled = explicitAct;
        _moveActUp.IsEnabled = explicitAct && IsExplicitAct(_actIndex - 1);
        _moveActDown.IsEnabled = explicitAct && IsExplicitAct(_actIndex + 1);
        _deleteAct.IsEnabled = explicitAct && _structure.Acts.Count > 1;
        _renameAct.ToolTip = "只改 @act 这一行";
        _moveActUp.ToolTip = "和上一幕交换位置";
        _moveActDown.ToolTip = "和下一幕交换位置";
        _deleteAct.ToolTip = "删除当前幕及其中所有场景";
    }

    private bool IsExplicitAct(int index)
    {
        if (index < 0 || index >= _structure.Acts.Count || AppState.Current == null) return false;
        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n');
        var line = _structure.Acts[index].Line;
        return line > 0 && line <= lines.Length &&
               lines[line - 1].TrimStart().StartsWith("@act", StringComparison.OrdinalIgnoreCase);
    }

    private void RenameAct()
    {
        if (AppState.Current == null || !IsExplicitAct(_actIndex)) return;
        var act = _structure.Acts[_actIndex];
        var dialog = new PromptDialog(
            "重命名幕",
            "只改剧本里的 @act 这一行，场景和台词都不变。",
            act.Name,
            ValidateActName)
        {
            Owner = Window.GetWindow(this),
        };
        if (dialog.ShowDialog() != true) return;
        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n').ToList();
        lines[act.Line - 1] = "@act " + dialog.Value.Trim();
        SaveScript(string.Join("\n", lines).TrimEnd() + "\n");
        Rebuild();
        ((MainWindow)Application.Current.MainWindow).SetStatus($"幕已重命名为「{dialog.Value.Trim()}」");
    }

    private void MoveAct(int delta)
    {
        if (AppState.Current == null) return;
        var target = _actIndex + delta;
        if (!IsExplicitAct(_actIndex) || !IsExplicitAct(target)) return;

        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n').ToList();
        var acts = _structure.Acts;
        var currentStart = acts[_actIndex].Line - 1;
        var currentEnd = _actIndex + 1 < acts.Count ? acts[_actIndex + 1].Line - 1 : lines.Count;
        var targetStart = acts[target].Line - 1;
        var targetEnd = target + 1 < acts.Count ? acts[target + 1].Line - 1 : lines.Count;
        var currentBlock = lines.GetRange(currentStart, currentEnd - currentStart);
        var targetBlock = lines.GetRange(targetStart, targetEnd - targetStart);
        var result = delta < 0
            ? lines.Take(targetStart)
                .Concat(currentBlock)
                .Concat(targetBlock)
                .Concat(lines.Skip(currentEnd))
                .ToList()
            : lines.Take(currentStart)
                .Concat(targetBlock)
                .Concat(currentBlock)
                .Concat(lines.Skip(targetEnd))
                .ToList();
        SaveScript(string.Join("\n", result).TrimEnd() + "\n");
        _actIndex = target;
        Rebuild();
        ((MainWindow)Application.Current.MainWindow).SetStatus($"幕已{(delta < 0 ? "上移" : "下移")}");
    }

    private void DeleteAct()
    {
        if (AppState.Current == null || !IsExplicitAct(_actIndex)) return;
        var act = _structure.Acts[_actIndex];
        var dialog = new ConfirmDialog(
            "删除这一幕？",
            $"会从剧本移除「{act.Name}」以及其中的 {act.Scenes.Count} 个场景和全部台词。这个操作不可撤销。",
            "删除")
        {
            Owner = Window.GetWindow(this),
        };
        if (dialog.ShowDialog() != true) return;

        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n').ToList();
        var start = act.Line - 1;
        var end = _actIndex + 1 < _structure.Acts.Count
            ? _structure.Acts[_actIndex + 1].Line - 1
            : lines.Count;
        lines.RemoveRange(start, end - start);
        SaveScript(string.Join("\n", lines).TrimEnd() + "\n");
        _actIndex = Math.Max(0, _actIndex - 1);
        _sceneLabel = "";
        Rebuild();
        ((MainWindow)Application.Current.MainWindow).SetStatus($"已删除幕「{act.Name}」");
    }

    private void UpdateSceneActions()
    {
        if (_renameScene == null) return;
        var scene = CurrentScene();
        var act = _structure.Acts.Count == 0
            ? null
            : _structure.Acts[Math.Clamp(_actIndex, 0, _structure.Acts.Count - 1)];
        var index = scene == null || act == null ? -1 : act.Scenes.IndexOf(scene);
        _renameScene.IsEnabled = scene != null;
        _deleteScene.IsEnabled = scene != null;
        _moveSceneUp.IsEnabled = scene != null && index > 0;
        _moveSceneDown.IsEnabled = scene != null && act != null && index >= 0 && index < act.Scenes.Count - 1;
        _renameScene.ToolTip = scene == null ? "先选择一个场景" : "重命名当前场景，并同步选择/跳转里的引用";
        _deleteScene.ToolTip = scene == null ? "先选择一个场景" : "删除当前场景及其中的台词";
        _moveSceneUp.ToolTip = "和上一个场景交换位置";
        _moveSceneDown.ToolTip = "和下一个场景交换位置";
    }

    private ScriptScene? CurrentScene()
    {
        if (_structure.Acts.Count == 0) return null;
        var act = _structure.Acts[Math.Clamp(_actIndex, 0, _structure.Acts.Count - 1)];
        return act.Scenes.FirstOrDefault(scene =>
                   string.Equals(scene.Label, _sceneLabel, StringComparison.OrdinalIgnoreCase))
               ?? act.Scenes.FirstOrDefault();
    }

    private string? ValidateRenamedSceneLabel(string oldLabel, string value)
    {
        if (string.Equals(oldLabel, value, StringComparison.OrdinalIgnoreCase)) return null;
        return ValidateSceneLabel(value);
    }

    private void RenameScene()
    {
        if (AppState.Current == null) return;
        var scene = CurrentScene();
        if (scene == null) return;
        var dialog = new PromptDialog(
            "重命名场景",
            "会同时更新选择、@jump 里对这个标签的引用，台词内容不变。",
            scene.Label,
            value => ValidateRenamedSceneLabel(scene.Label, value))
        {
            Owner = Window.GetWindow(this),
        };
        if (dialog.ShowDialog() != true) return;
        var newLabel = dialog.Value.Trim();
        var script = RenameSceneReferences(AppState.Current.Script, scene.Label, newLabel);
        SaveScript(script);
        _sceneLabel = newLabel;
        Rebuild();
        ((MainWindow)Application.Current.MainWindow).SetStatus($"场景 #{scene.Label} 已重命名为 #{newLabel}");
    }

    private void DeleteScene()
    {
        if (AppState.Current == null) return;
        var scene = CurrentScene();
        if (scene == null) return;
        var references = CountSceneReferences(AppState.Current.Script, scene.Label);
        var message = $"会移除 #{scene.Label} 以及其中的 {scene.DialogueCount} 句台词。";
        if (references > 0)
            message += $"\n\n剧本里还有 {references} 处选择/跳转引用它，删除后需要到「编辑剧本」改掉，否则构建会报错。";
        var dialog = new ConfirmDialog("删除这个场景？", message, "删除")
        {
            Owner = Window.GetWindow(this),
        };
        if (dialog.ShowDialog() != true) return;

        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n').ToList();
        var (start, end) = SceneRange(scene);
        lines.RemoveRange(start, end - start);
        SaveScript(string.Join("\n", lines).TrimEnd() + "\n");
        _sceneLabel = "";
        Rebuild();
        ((MainWindow)Application.Current.MainWindow).SetStatus($"已删除场景 #{scene.Label}");
    }

    private bool TryAppendChoiceOption(List<string> lines, ScriptScene scene, string target)
    {
        var (start, end) = SceneRange(scene);
        var choiceLine = -1;
        for (var i = start; i < end; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.Equals("@choice", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("@choice ", StringComparison.OrdinalIgnoreCase))
                choiceLine = i;
        }
        if (choiceLine < 0) return false;

        var endLine = -1;
        for (var i = choiceLine + 1; i < end; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.Equals("@end", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("@end ", StringComparison.OrdinalIgnoreCase))
            {
                endLine = i;
                break;
            }
        }
        if (endLine < 0) return false;

        var indent = lines[choiceLine].Length - lines[choiceLine].TrimStart().Length;
        lines.Insert(endLine, new string(' ', indent) + $"- 「前往新的一幕」 -> {target}");
        return true;
    }

    private void MoveScene(int delta)
    {
        if (AppState.Current == null || _structure.Acts.Count == 0) return;
        var act = _structure.Acts[Math.Clamp(_actIndex, 0, _structure.Acts.Count - 1)];
        var scene = CurrentScene();
        if (scene == null) return;
        var index = act.Scenes.IndexOf(scene);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= act.Scenes.Count) return;

        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n').ToList();
        var other = act.Scenes[target];
        var currentRange = SceneRange(scene);
        var otherRange = SceneRange(other);
        var currentBlock = lines.GetRange(currentRange.Start, currentRange.End - currentRange.Start);
        var otherBlock = lines.GetRange(otherRange.Start, otherRange.End - otherRange.Start);
        var result = delta < 0
            ? lines.Take(otherRange.Start)
                .Concat(currentBlock)
                .Concat(otherBlock)
                .Concat(lines.Skip(currentRange.End))
                .ToList()
            : lines.Take(currentRange.Start)
                .Concat(otherBlock)
                .Concat(currentBlock)
                .Concat(lines.Skip(otherRange.End))
                .ToList();
        SaveScript(string.Join("\n", result).TrimEnd() + "\n");
        Rebuild();
        ((MainWindow)Application.Current.MainWindow).SetStatus($"场景 #{scene.Label} 已{(delta < 0 ? "上移" : "下移")}");
    }

    private (int Start, int End) SceneRange(ScriptScene scene)
    {
        var actIndex = Math.Clamp(_actIndex, 0, _structure.Acts.Count - 1);
        var act = _structure.Acts[actIndex];
        var sceneIndex = act.Scenes.IndexOf(scene);
        var start = scene.Line - 1;
        if (sceneIndex >= 0 && sceneIndex + 1 < act.Scenes.Count)
            return (start, act.Scenes[sceneIndex + 1].Line - 1);
        var nextAct = _structure.Acts.Skip(actIndex + 1).FirstOrDefault();
        return (start, nextAct?.Line - 1 ?? AppState.Current!.Script.Count(c => c == '\n') + 1);
    }

    private static int CountSceneReferences(string script, string label)
    {
        var escaped = Regex.Escape(label);
        return Regex.Matches(script, $@"(->\s*|@jump\s+){escaped}(?=\s|$)", RegexOptions.IgnoreCase).Count;
    }

    private static string RenameSceneReferences(string script, string oldLabel, string newLabel)
    {
        var escaped = Regex.Escape(oldLabel);
        var updated = Regex.Replace(script, $@"(->\s*){escaped}(?=\s|$)",
            match => match.Groups[1].Value + newLabel, RegexOptions.IgnoreCase);
        updated = Regex.Replace(updated, $@"(@jump\s+){escaped}(?=\s|$)",
            match => match.Groups[1].Value + newLabel, RegexOptions.IgnoreCase);
        updated = Regex.Replace(updated, $@"^(?<indent>\s*)#{escaped}\s*$",
            match => match.Groups["indent"].Value + "#" + newLabel,
            RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return updated;
    }

    private void CreateAct()
    {
        if (AppState.Current == null) return;
        var number = _structure.HasExplicitActs ? _structure.Acts.Count + 1 : 1;
        var label = UniqueLabel($"act{number}_start");
        var currentScene = CurrentScene();
        var canWireChoice = currentScene != null && currentScene.Choices.Count > 0;
        var canWireJump = currentScene != null &&
                          !currentScene.HasEnding &&
                          currentScene.Choices.Count == 0 &&
                          currentScene.Jumps.Count == 0;
        var optionText = canWireChoice
            ? "在当前场景的选项里追加「前往新的一幕」，直接接入"
            : canWireJump ? "在当前场景末尾插入 @jump，直接接入新幕" : null;
        var dialog = new PromptDialog(
            "新建一幕",
            "幕名会写成 @act 幕名，并自动生成第一个场景；创建后可点「编辑剧本」继续写。",
            $"第{ChineseNumber(number)}幕 · 新的一幕",
            ValidateActName,
            optionText)
        {
            Owner = Window.GetWindow(this),
        };
        if (dialog.ShowDialog() != true) return;

        var lines = AppState.Current.Script.Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList();
        var wired = false;
        if (dialog.OptionChecked && currentScene != null)
        {
            if (canWireChoice)
            {
                wired = TryAppendChoiceOption(lines, currentScene, label);
            }
            else if (canWireJump)
            {
                var (_, end) = SceneRange(currentScene);
                var insertAt = Math.Clamp(end, 0, lines.Count);
                var block = new List<string>();
                if (insertAt > 0 && lines[insertAt - 1].Trim().Length > 0) block.Add("");
                block.Add($"@jump {label}");
                block.Add("");
                lines.InsertRange(insertAt, block);
                wired = true;
            }
        }

        var current = string.Join("\n", lines).TrimEnd('\n');
        var actBlock = $"@act {dialog.Value.Trim()}\n#{label}\n（新的场景，点「编辑剧本」继续写。）\n";
        SaveScript(current.Length == 0 ? actBlock : current + "\n\n" + actBlock);
        _actIndex = int.MaxValue;
        _sceneLabel = label;
        Rebuild();
        var wireText = wired && currentScene != null ? $"，并从 #{currentScene.Label} 接入" : "";
        ((MainWindow)Application.Current.MainWindow).SetStatus($"已新建幕「{dialog.Value}」，场景 #{label}{wireText}");
    }

    private void CreateScene()
    {
        if (AppState.Current == null || _structure.Acts.Count == 0) return;
        var actIndex = Math.Clamp(_actIndex, 0, _structure.Acts.Count - 1);
        var act = _structure.Acts[actIndex];
        var number = act.Scenes.Count + 1;
        var dialog = new PromptDialog(
            "新建场景",
            $"场景会写成 #标签，放在「{act.Name}」的末尾；创建后可点「编辑剧本」补台词。",
            UniqueLabel($"scene{number}"),
            ValidateSceneLabel)
        {
            Owner = Window.GetWindow(this),
        };
        if (dialog.ShowDialog() != true) return;

        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n').ToList();
        var nextAct = _structure.Acts.Skip(actIndex + 1).FirstOrDefault();
        var insertAt = nextAct == null ? lines.Count : Math.Max(0, nextAct.Line - 1);
        var block = new List<string>();
        if (insertAt > 0 && lines[insertAt - 1].Trim().Length > 0) block.Add("");
        block.Add("#" + dialog.Value.Trim());
        block.Add("（新的场景，继续写台词或 @show。）");
        block.Add("");
        lines.InsertRange(insertAt, block);
        SaveScript(string.Join("\n", lines).TrimEnd() + "\n");
        _sceneLabel = dialog.Value.Trim();
        Rebuild();
        ((MainWindow)Application.Current.MainWindow).SetStatus($"已在「{act.Name}」新建场景 #{_sceneLabel}");
    }

    private void EditScript()
    {
        if (AppState.Current == null) return;
        var line = _structure.Acts.Count > 0
            ? _structure.Acts[Math.Clamp(_actIndex, 0, _structure.Acts.Count - 1)].Line
            : 1;
        if (Application.Current.MainWindow is MainWindow main) main.Navigate("workspace");
        AppState.RequestJump(line);
    }

    private string BackupPath => AppState.Current == null
        ? ""
        : Path.Combine(AppState.Current.Dir, "story.adv.bak");

    private void BackupScript()
    {
        if (AppState.Current == null) return;
        try { File.Copy(AppState.Current.StoryPath, BackupPath, true); } catch { }
    }

    private void UpdateUndoButton()
    {
        if (_undoButton == null) return;
        var hasBackup = AppState.Current != null && File.Exists(BackupPath);
        _undoButton.IsEnabled = hasBackup;
        _undoButton.ToolTip = hasBackup ? "恢复上一次结构修改前的剧本" : "还没有可撤销的修改";
    }

    private void SaveScript(string script)
    {
        if (AppState.Current == null) return;
        BackupScript();
        AppState.Current.Script = script;
        AppState.SaveCurrent(script);
        AppState.NotifyScriptChanged();
        UpdateUndoButton();
    }

    private void UndoScript()
    {
        if (AppState.Current == null || !File.Exists(BackupPath)) return;
        try
        {
            var backup = File.ReadAllText(BackupPath);
            AppState.Current.Script = backup;
            AppState.SaveCurrent(backup);
            AppState.NotifyScriptChanged();
            _actIndex = 0;
            _sceneLabel = "";
            Rebuild();
            ((MainWindow)Application.Current.MainWindow).SetStatus("已撤销上一次剧本结构修改");
        }
        catch
        {
            ((MainWindow)Application.Current.MainWindow).SetStatus("撤销失败，备份文件无法读取");
        }
    }

    private string UniqueLabel(string baseLabel)
    {
        var label = baseLabel;
        var suffix = 2;
        while (_structure.Scenes.Any(scene =>
                   string.Equals(scene.Label, label, StringComparison.OrdinalIgnoreCase)))
            label = $"{baseLabel}_{suffix++}";
        return label;
    }

    private static string ChineseNumber(int value)
    {
        if (value <= 0 || value >= 100) return value.ToString(CultureInfo.InvariantCulture);
        var digits = "零一二三四五六七八九";
        if (value < 10) return digits[value].ToString();
        if (value < 20) return "十" + (value % 10 == 0 ? "" : digits[value % 10].ToString());
        return digits[value / 10] + "十" + (value % 10 == 0 ? "" : digits[value % 10].ToString());
    }

    private static string? ValidateActName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "幕名不能为空";
        if (value.Length > 40) return "幕名最多 40 个字符";
        return null;
    }

    private string? ValidateSceneLabel(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "标签不能为空";
        if (value.StartsWith('#')) return "直接写标签名，不用带 #";
        if (value.Any(char.IsWhiteSpace)) return "标签不能包含空格";
        if (value.Length > 32) return "标签最多 32 个字符";
        if (_structure.Scenes.Any(scene =>
                string.Equals(scene.Label, value, StringComparison.OrdinalIgnoreCase)))
            return "这个标签已经存在";
        return null;
    }

    private void SelectScene(string? label, bool rebuildList)
    {
        var act = _structure.Acts.Count == 0 ? null : _structure.Acts[_actIndex];
        if (act == null) return;
        var scene = act.Scenes.FirstOrDefault(s => string.Equals(s.Label, label, StringComparison.OrdinalIgnoreCase))
                    ?? act.Scenes.FirstOrDefault();
        _sceneLabel = scene?.Label ?? "";
        if (rebuildList) BuildSceneList();
        Render(scene);
    }

    private void Render(ScriptScene? scene)
    {
        _canvas.Children.Clear();
        _stageBadge.Text = "";
        _cast.Children.Clear();
        if (scene == null || AppState.Current == null)
        {
            _hint.Text = "没有可显示的场景。";
            _canvas.Children.Add(_hint);
            return;
        }

        var act = _structure.Acts[_actIndex];
        _stageBadge.Text = $"{act.Name}   ·   #{scene.Label}   ·   第 {scene.Line} 行   ·   {scene.DialogueCount} 句台词" +
                           (scene.Choices.Count > 0 ? $"   ·   {scene.Choices.Count} 分支" : "");
        _info.Text = $"幕：{act.Name}\n场景：#{scene.Label}\n背景：{scene.Background ?? "未设置"}\n" +
                     $"立绘：{scene.Shows.Count} 个" +
                     (scene.Shows.Any(s => s.Inherited) ? $"（含 {scene.Shows.Count(s => s.Inherited)} 个继承）" : "") +
                     $"\n台词：{scene.DialogueCount} 句" +
                     (scene.HasEnding ? "\n结局场景" : "");

        foreach (var who in scene.Shows.Select(s => s.Who).Distinct(StringComparer.OrdinalIgnoreCase))
            _cast.Children.Add(Ui.Badge("立绘 " + who, "BrandBrush"));

        var bgAsset = _assets.FirstOrDefault(a => a.Kind == "bg" && a.Name == scene.Background)
                      ?? _assets.FirstOrDefault(a => a.Kind == "bg");
        if (bgAsset != null)
        {
            var bmp = Load(bgAsset.FullPath);
            if (bmp != null)
            {
                _canvas.Children.Add(new Image
                {
                    Source = bmp,
                    Width = 1920,
                    Height = 1080,
                    Stretch = Stretch.UniformToFill,
                });
            }
        }

        foreach (var show in scene.Shows)
        {
            var asset = ResolveChara(show);
            if (asset == null) continue;
            var bmp = Load(asset.FullPath);
            if (bmp == null) continue;
            var scale = show.Scale > 0 ? show.Scale : _structure.CastScale.GetValueOrDefault(show.Who, 0);
            if (scale <= 0) scale = Math.Min(1.0, 1080 * 0.96 / bmp.PixelHeight);
            var width = bmp.PixelWidth * scale;
            var height = bmp.PixelHeight * scale;
            var (x, y) = Position(show.Pos, width, height);
            var img = new Image
            {
                Source = bmp,
                Width = width,
                Height = height,
                Stretch = Stretch.Uniform,
                Cursor = Cursors.SizeAll,
                Tag = show,
                ToolTip = $"@{show.Who} · 第 {show.Line} 行" + (show.Inherited ? "（继承）" : ""),
            };
            Canvas.SetLeft(img, x);
            Canvas.SetTop(img, y);
            img.MouseLeftButtonDown += Sprite_MouseDown;
            img.MouseMove += Sprite_MouseMove;
            img.MouseLeftButtonUp += Sprite_MouseUp;
            _canvas.Children.Add(img);

            var tag = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(120, 6, 9, 16)),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(9, 4, 9, 4),
                Child = new TextBlock
                {
                    Text = show.Who + (show.Inherited ? " · 继承" : ""),
                    FontSize = 20,
                    Foreground = new SolidColorBrush(Color.FromArgb(200, 238, 241, 255)),
                },
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(tag, x + 10);
            Canvas.SetTop(tag, y + 10);
            _canvas.Children.Add(tag);
        }

        if (scene.Shows.Count == 0)
        {
            _hint.Text = "这个场景还没有立绘。";
            _canvas.Children.Add(new TextBlock
            {
                Text = "这个场景还没有立绘。",
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                FontSize = 36,
                Margin = new Thickness(760, 500, 0, 0),
            });
        }
    }

    private AssetInfo? ResolveChara(SceneShow show)
    {
        var castName = _structure.Cast.GetValueOrDefault(show.Who, show.Who);
        var names = new List<string>();
        if (!string.IsNullOrWhiteSpace(show.Expr))
        {
            names.Add($"{castName}_{show.Expr}");
            names.Add($"{castName}/{show.Expr}");
            names.Add($"{castName}-{show.Expr}");
        }
        names.Add(castName);
        foreach (var name in names)
        {
            var asset = _assets.FirstOrDefault(a =>
                a.Kind == "chara" && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
            if (asset != null) return asset;
        }
        return null;
    }

    private BitmapImage? Load(string fullPath)
    {
        if (_imageCache.TryGetValue(fullPath, out var cached)) return cached;
        BitmapImage? bitmap = null;
        try
        {
            bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(fullPath);
            bitmap.EndInit();
            bitmap.Freeze();
        }
        catch { bitmap = null; }
        _imageCache[fullPath] = bitmap;
        return bitmap;
    }

    private static (double X, double Y) Position(string pos, double width, double height)
    {
        var match = Regex.Match(pos, @"^\(?\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)?$");
        if (match.Success)
            return (double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
        var y = Math.Max(0, 1080 - height + 20);
        return pos switch
        {
            "left" => (1920 * 0.03, y),
            "right" => (1920 - width - 1920 * 0.03, y),
            _ => ((1920 - width) / 2, y),
        };
    }

    private void Sprite_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Image img) return;
        _drag = img;
        _dragStart = e.GetPosition(_canvas);
        _dragLeft = Canvas.GetLeft(img);
        _dragTop = Canvas.GetTop(img);
        img.CaptureMouse();
        e.Handled = true;
    }

    private void Sprite_MouseMove(object sender, MouseEventArgs e)
    {
        if (_drag == null || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(_canvas);
        var x = Math.Clamp(_dragLeft + (point.X - _dragStart.X), -300, 1920);
        var y = Math.Clamp(_dragTop + (point.Y - _dragStart.Y), -300, 1080);
        Canvas.SetLeft(_drag, x);
        Canvas.SetTop(_drag, y);
    }

    private void Sprite_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_drag == null) return;
        var img = _drag;
        _drag = null;
        img.ReleaseMouseCapture();
        if (img.Tag is not SceneShow show || AppState.Current == null) return;
        var x = (int)Canvas.GetLeft(img);
        var y = (int)Canvas.GetTop(img);
        var lines = AppState.Current.Script.Replace("\r\n", "\n").Split('\n');
        if (show.Line <= 0 || show.Line > lines.Length) return;
        var line = lines[show.Line - 1];
        if (Regex.IsMatch(line, @"\bpos=\S+"))
            line = Regex.Replace(line, @"\bpos=\S+", $"pos=({x},{y})");
        else if (Regex.IsMatch(line, @"\bposition=\S+"))
            line = Regex.Replace(line, @"\bposition=\S+", $"pos=({x},{y})");
        else line += $" pos=({x},{y})";
        lines[show.Line - 1] = line;
        var script = string.Join("\n", lines);
        BackupScript();
        AppState.Current.Script = script;
        AppState.SaveCurrent(script);
        AppState.NotifyScriptChanged();
        UpdateUndoButton();
        show.Pos = $"({x},{y})";
        ((MainWindow)Application.Current.MainWindow).SetStatus($"已更新 #{show.Who} 站位：({x}, {y})");
    }
}

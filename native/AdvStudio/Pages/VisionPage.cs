using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AdvCore;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace AdvStudio.Pages;

/// <summary>识图：把截图/分镜本地分类入库，或用视觉模型解析成台词/角色/特效，并导入时间轴和剧情规划。</summary>
public sealed class VisionPage : UserControl
{
    private sealed class VisionResult
    {
        public string Title = "";
        public string Kind = "bg";
        public string AssetRel = "";
        public string Summary = "";
        public List<string> Characters = new();
        public List<(string Who, string Text)> Lines = new();
        public List<string> Effects = new();
        public List<string> Choices = new();
    }

    private readonly Image _preview = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _imageHint;
    private readonly TextBox _brief;
    private readonly TextBlock _status;
    private readonly TextBlock _detail;
    private readonly Canvas _flow = new();
    private readonly Button _timelineButton;
    private readonly Button _plotButton;
    private readonly Button _sceneButton;
    private readonly ComboBox _assetPick = new();
    private string? _imagePath;
    private string _kindHint = "";
    private VisionResult? _result;

    public VisionPage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(220) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new StackPanel { Margin = new Thickness(2, 0, 0, 10) };
        header.Children.Add(Ui.Text("识图与场景解析", "H1", 28));
        header.Children.Add(Ui.Text("读截图/分镜：本地判断背景或立绘并入库；配置视觉模型后可提取角色、台词、特效，导入时间轴和剧情规划", "DimText"));
        root.Children.Add(header);

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        Button Tool(string text, Action action, string? tip = null)
        {
            var button = Ui.MakeButton(text, "GhostButton", (_, _) => action());
            button.Height = 34;
            button.Padding = new Thickness(12, 0, 12, 0);
            button.Margin = new Thickness(0, 0, 6, 0);
            button.ToolTip = tip;
            return button;
        }
        toolbar.Children.Add(Tool("选择图片", ChooseImage, "支持 PNG/JPG/WebP"));
        _assetPick.Width = 170;
        _assetPick.Height = 34;
        _assetPick.FontSize = 10;
        _assetPick.Margin = new Thickness(0, 0, 6, 0);
        _assetPick.ToolTip = "从项目素材中选择图片";
        AutomationProperties.SetName(_assetPick, "项目图片");
        toolbar.Children.Add(_assetPick);
        toolbar.Children.Add(Tool("载入素材", LoadPickedAsset, "把选中的项目素材载入识图"));
        toolbar.Children.Add(Tool("本地识图", AnalyzeLocal, "按尺寸/透明度/文件名判断背景、立绘或 CG"));
        toolbar.Children.Add(Tool("AI 解析", AnalyzeAi, "使用 AI 编剧页配置的视觉模型读取画面"));
        _timelineButton = Tool("导入时间轴", ImportTimeline, "把解析结果铺成演出事件");
        _timelineButton.IsEnabled = false;
        toolbar.Children.Add(_timelineButton);
        _plotButton = Tool("生成规划图", ImportPlot, "把解析结果加入剧情规划并打开图形视图");
        _plotButton.IsEnabled = false;
        toolbar.Children.Add(_plotButton);
        _sceneButton = Tool("生成场景", GenerateScene, "生成 vision-scene.adv，并预览追加到 story.adv");
        _sceneButton.IsEnabled = false;
        toolbar.Children.Add(_sceneButton);
        Grid.SetRow(toolbar, 1);
        root.Children.Add(toolbar);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(430) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var imageCard = new Border
        {
            Background = Brushes.Black,
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Margin = new Thickness(0, 0, 12, 0),
            ClipToBounds = true,
        };
        var imageGrid = new Grid();
        imageGrid.Children.Add(_preview);
        _imageHint = Ui.Text("选择一张截图或分镜图", "DimText", 12);
        _imageHint.HorizontalAlignment = HorizontalAlignment.Center;
        _imageHint.VerticalAlignment = VerticalAlignment.Center;
        _imageHint.Foreground = Brushes.White;
        imageGrid.Children.Add(_imageHint);
        imageCard.Child = imageGrid;
        body.Children.Add(imageCard);

        var infoCard = new Border
        {
            Background = Ui.Brush("SurfaceAltBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16),
        };
        var infoStack = new StackPanel();
        infoStack.Children.Add(Ui.Text("补充说明", "H2", 16));
        infoStack.Children.Add(Ui.Text("可写画面描述、角色名或你希望出现的台词；AI 解析会一起参考。", "DimText", 10));
        _brief = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            Height = 86,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 8, 0, 10),
        };
        AutomationProperties.SetName(_brief, "识图补充说明");
        infoStack.Children.Add(_brief);
        _status = Ui.Text("尚未选择图片", "DimText", 11);
        infoStack.Children.Add(_status);
        infoStack.Children.Add(Ui.Divider(10));
        _detail = Ui.Text("", "Body", 12);
        _detail.TextWrapping = TextWrapping.Wrap;
        infoStack.Children.Add(_detail);
        var infoScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = infoStack,
        };
        infoCard.Child = infoScroll;
        Grid.SetColumn(infoCard, 1);
        body.Children.Add(infoCard);
        Grid.SetRow(body, 2);
        root.Children.Add(body);

        var flowCard = new Border
        {
            Background = Ui.Brush("SurfaceBrush"),
            BorderBrush = Ui.Brush("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(10),
            Margin = new Thickness(0, 10, 0, 0),
        };
        _flow.Background = Brushes.Transparent;
        var flowScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _flow,
        };
        flowCard.Child = flowScroll;
        Grid.SetRow(flowCard, 3);
        root.Children.Add(flowCard);

        var footer = Ui.Text("本地识图完全离线；AI 解析需要「AI 编剧」页配置支持图片的模型。", "DimText", 10);
        footer.Margin = new Thickness(2, 6, 0, 0);
        Grid.SetRow(footer, 4);
        root.Children.Add(footer);
        Content = root;
        DrawFlow(new List<(string Label, string Kind)> { ("选择图片", "start"), ("本地识图", "info"), ("AI 解析", "ai"), ("导入时间轴", "time"), ("生成规划图", "plot") });
        Loaded += (_, _) => ReloadAssets();
    }

    private void ReloadAssets()
    {
        _assetPick.Items.Clear();
        if (AppState.Current == null) return;
        foreach (var asset in AppState.Store.ListAssets(AppState.Current).Where(IsImageAsset))
        {
            _assetPick.Items.Add(new ComboBoxItem { Content = asset.Rel, Tag = asset });
        }
        if (_assetPick.Items.Count > 0) _assetPick.SelectedIndex = 0;
    }

    private void LoadPickedAsset()
    {
        if (_assetPick.SelectedItem is ComboBoxItem { Tag: AssetInfo asset })
        {
            _imagePath = asset.FullPath;
            _kindHint = asset.Kind;
            SetImage(asset.FullPath);
        }
    }

    private static bool IsImageAsset(AssetInfo asset)
    {
        var ext = IOPath.GetExtension(asset.Rel).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp";
    }

    private void SetImage(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path);
            bitmap.EndInit();
            bitmap.Freeze();
            _preview.Source = bitmap;
            _imageHint.Visibility = Visibility.Collapsed;
            _status.Text = $"{IOPath.GetFileName(path)} · {bitmap.PixelWidth}×{bitmap.PixelHeight}";
        }
        catch (Exception ex)
        {
            _status.Text = "读取图片失败：" + ex.Message;
        }
    }

    private void ChooseImage()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择截图或分镜",
            Filter = "图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp|所有文件|*.*",
        };
        if (dialog.ShowDialog() != true) return;
        _imagePath = dialog.FileName;
        _kindHint = "";
        SetImage(_imagePath);
    }

    private void AnalyzeLocal()
    {
        if (AppState.Current == null) return;
        if (_imagePath == null)
        {
            _status.Text = "请先选择图片。";
            return;
        }
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(_imagePath);
            image.EndInit();
            var alpha = AlphaRatio(image);
            var name = IOPath.GetFileNameWithoutExtension(_imagePath).ToLowerInvariant();
            var kind = Classify(image, alpha, name);
            var assetRel = ImportImage(kind, _imagePath);
            _result = new VisionResult
            {
                Title = IOPath.GetFileNameWithoutExtension(_imagePath),
                Kind = kind,
                AssetRel = assetRel,
                Summary = $"本地识图完成\n类型：{KindName(kind)}\n尺寸：{image.PixelWidth}×{image.PixelHeight}\n透明像素：{alpha:P0}\n已保存：{assetRel}",
            };
            _detail.Text = _result.Summary;
            _status.Text = "已入库：" + assetRel;
            _timelineButton.IsEnabled = true;
            _plotButton.IsEnabled = true;
            _sceneButton.IsEnabled = true;
            DrawFlow(new List<(string, string)>
            {
                ("图片 " + image.PixelWidth + "×" + image.PixelHeight, "start"),
                ("识别 " + KindName(kind), "info"),
                ("入库 " + IOPath.GetFileName(assetRel), "asset"),
                ("时间轴 / 规划图", "plot"),
            });
        }
        catch (Exception ex)
        {
            _status.Text = "识图失败：" + ex.Message;
        }
    }

    private async void AnalyzeAi()
    {
        if (AppState.Current == null) return;
        if (_imagePath == null)
        {
            _status.Text = "请先选择图片。";
            return;
        }
        _status.Text = "AI 读取画面中…";
        _timelineButton.IsEnabled = false;
        _plotButton.IsEnabled = false;
        try
        {
            var system = """
你是视觉小说分镜解析器。读取图片和补充说明，只输出严格 JSON，不要 Markdown。
格式：
{"title":"场景标题","characters":["角色名"],"lines":[{"who":"角色名或空","text":"台词"}],"effects":["flash","shake"],"choices":["选项文字"]}
""";
            var user = "补充说明：" + (_brief.Text.Trim().Length == 0 ? "（无）" : _brief.Text.Trim());
            var raw = await AiClient.ChatWithImageAsync(AppState.Ai, system, user, _imagePath);
            var parsed = ParseAi(raw);
            if (parsed == null)
            {
                _detail.Text = raw;
                _status.Text = "模型没有返回可解析的 JSON，已显示原文。";
                return;
            }
            var local = BuildLocalResult();
            parsed.Kind = local.Kind;
            parsed.AssetRel = local.AssetRel;
            parsed.Summary = local.Summary + "\n\nAI 解析完成";
            _result = parsed;
            _detail.Text = BuildDetail(parsed);
            _status.Text = "AI 解析完成，可以导入时间轴或生成规划图。";
            _timelineButton.IsEnabled = true;
            _plotButton.IsEnabled = true;
            _sceneButton.IsEnabled = true;
            DrawFlow(BuildFlow(parsed));
        }
        catch (Exception ex)
        {
            _status.Text = "AI 解析失败：" + ex.Message + "（可先使用本地识图）";
            _detail.Text = "请到「AI 编剧」页配置支持图片输入的模型，例如 gpt-4o-mini / gpt-4o。";
        }
    }

    private VisionResult BuildLocalResult()
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(_imagePath!);
        image.EndInit();
        var alpha = AlphaRatio(image);
        var name = IOPath.GetFileNameWithoutExtension(_imagePath!).ToLowerInvariant();
        var kind = Classify(image, alpha, name);
        var assetRel = ImportImage(kind, _imagePath!);
        return new VisionResult
        {
            Title = IOPath.GetFileNameWithoutExtension(_imagePath!),
            Kind = kind,
            AssetRel = assetRel,
            Summary = $"本地识图\n类型：{KindName(kind)}\n尺寸：{image.PixelWidth}×{image.PixelHeight}\n透明像素：{alpha:P0}\n已保存：{assetRel}",
        };
    }

    private static VisionResult? ParseAi(string raw)
    {
        var start = raw.IndexOf('{');
        var end = raw.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try
        {
            using var doc = JsonDocument.Parse(raw[start..(end + 1)]);
            var root = doc.RootElement;
            var result = new VisionResult
            {
                Title = root.TryGetProperty("title", out var title) ? title.GetString() ?? "识图场景" : "识图场景",
            };
            if (root.TryGetProperty("characters", out var chars) && chars.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in chars.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) result.Characters.Add(item.GetString() ?? "");
                    else if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out var n))
                        result.Characters.Add(n.GetString() ?? "");
                }
            }
            if (root.TryGetProperty("lines", out var lines) && lines.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in lines.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object)
                    {
                        var who = item.TryGetProperty("who", out var w) ? w.GetString() ?? "" : "";
                        var text = item.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                        if (text.Length > 0) result.Lines.Add((who, text));
                    }
                    else if (item.ValueKind == JsonValueKind.String)
                    {
                        result.Lines.Add(("", item.GetString() ?? ""));
                    }
                }
            }
            if (root.TryGetProperty("effects", out var effects) && effects.ValueKind == JsonValueKind.Array)
                foreach (var item in effects.EnumerateArray())
                    if (item.GetString() is { Length: > 0 } effect) result.Effects.Add(effect);
            if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array)
                foreach (var item in choices.EnumerateArray())
                    if (item.GetString() is { Length: > 0 } choice) result.Choices.Add(choice);
            return result;
        }
        catch
        {
            return null;
        }
    }

    private static string BuildDetail(VisionResult result)
    {
        var lines = new List<string> { result.Summary, "", "角色：" + (result.Characters.Count == 0 ? "未识别" : string.Join("、", result.Characters)) };
        if (result.Lines.Count > 0)
        {
            lines.Add("台词：");
            foreach (var (who, text) in result.Lines.Take(12))
                lines.Add((who.Length == 0 ? "旁白" : who) + "：" + TextTags.Strip(text));
        }
        if (result.Effects.Count > 0) lines.Add("特效：" + string.Join("、", result.Effects));
        if (result.Choices.Count > 0)
        {
            lines.Add("选项：");
            foreach (var choice in result.Choices) lines.Add("· " + choice);
        }
        return string.Join("\n", lines);
    }

    private void GenerateScene()
    {
        if (AppState.Current == null || _result == null) return;
        var script = BuildSceneScript(_result);
        var path = IOPath.Combine(AppState.Current.Dir, "vision-scene.adv");
        File.WriteAllText(path, script);
        _status.Text = "已生成 vision-scene.adv";
        var window = new VisionScriptWindow(script, path) { Owner = Window.GetWindow(this) };
        window.ShowDialog();
    }

    private string BuildSceneScript(VisionResult result)
    {
        var project = AppState.Current!;
        var structure = ScriptStructure.Parse(project.Script);
        var labels = new HashSet<string>(structure.Scenes.Select(scene => scene.Label), StringComparer.OrdinalIgnoreCase);
        var label = "vision_scene";
        var suffix = 2;
        while (labels.Contains(label)) label = "vision_scene_" + suffix++;
        var endings = new List<string>();
        for (var i = 0; i < Math.Max(1, result.Choices.Count); i++)
        {
            var ending = label + "_end_" + (i + 1);
            while (labels.Contains(ending)) ending += "_x";
            endings.Add(ending);
        }
        var assets = AppState.Store.ListAssets(project);
        var charAssets = assets.Where(asset => asset.Kind == "chara").ToList();
        var cast = new List<(string Role, string Asset)>();
        if (result.Kind == "chara")
        {
            var role = result.Characters.FirstOrDefault() ?? result.Title;
            cast.Add((role, AssetStem(result.AssetRel)));
        }
        foreach (var character in result.Characters)
        {
            var match = charAssets.FirstOrDefault(asset =>
                character.Contains(asset.Name, StringComparison.OrdinalIgnoreCase) ||
                asset.Name.Contains(character, StringComparison.OrdinalIgnoreCase));
            if (match != null && cast.All(item => !item.Role.Equals(character, StringComparison.OrdinalIgnoreCase)))
                cast.Add((character, match.Name));
        }
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("@act 识图 · " + result.Title);
        foreach (var (role, asset) in cast) sb.AppendLine($"@cast {role} {asset}");
        sb.AppendLine("#" + label);
        var bg = result.Kind is "bg" or "cg" ? AssetStem(result.AssetRel) : "";
        if (bg.Length > 0) sb.AppendLine($"@bg {bg} fade=0.6");
        var showIndex = 0;
        foreach (var (role, _) in cast)
        {
            var position = cast.Count == 1 ? "center" : showIndex == 0 ? "left" : showIndex == 1 ? "right" : "center";
            sb.AppendLine($"@show {role} pos={position} fade=0.4");
            showIndex++;
        }
        if (result.Lines.Count == 0)
        {
            sb.AppendLine("：" + result.Title);
        }
        else
        {
            foreach (var (who, text) in result.Lines)
                sb.AppendLine((string.IsNullOrWhiteSpace(who) ? "" : who) + "：" + text);
        }
        foreach (var effect in result.Effects)
        {
            if (effect.Contains("shake", StringComparison.OrdinalIgnoreCase)) sb.AppendLine("@shake 0.35");
            else if (effect.Contains("flash", StringComparison.OrdinalIgnoreCase)) sb.AppendLine("@flash 0.3");
        }
        if (result.Choices.Count > 0)
        {
            sb.AppendLine("@choice");
            for (var i = 0; i < result.Choices.Count; i++)
                sb.AppendLine($"- {result.Choices[i]} -> {endings[Math.Min(i, endings.Count - 1)]}");
            sb.AppendLine("@end");
            for (var i = 0; i < result.Choices.Count; i++)
            {
                sb.AppendLine("#" + endings[i]);
                sb.AppendLine("@ending " + result.Choices[i]);
            }
        }
        else
        {
            sb.AppendLine("@ending 识图结局");
        }
        return sb.ToString();
    }

    private static string AssetStem(string rel)
    {
        var name = IOPath.GetFileNameWithoutExtension(rel);
        return string.IsNullOrWhiteSpace(name) ? "missing" : name;
    }

    private void ImportTimeline()
    {
        if (AppState.Current == null || _result == null) return;
        var timeline = PerformanceStore.Load(AppState.Current);
        if (timeline.Events.Count > 0)
        {
            var confirm = new ConfirmDialog("替换演出时间轴？",
                $"当前时间轴有 {timeline.Events.Count} 个事件，识图导入会替换它。", "导入")
            { Owner = Window.GetWindow(this) };
            if (confirm.ShowDialog() != true) return;
        }
        var events = new List<PerformanceEvent>();
        var time = 0.0;
        if (_result.Kind is "bg" or "cg")
        {
            events.Add(new PerformanceEvent { Kind = "bg", Time = 0, Duration = 0.6, Asset = _result.AssetRel });
        }
        var characters = _result.Characters;
        var charAssets = AppState.Store.ListAssets(AppState.Current).Where(asset => asset.Kind == "chara").ToList();
        if (_result.Kind == "chara")
        {
            events.Add(new PerformanceEvent
            {
                Kind = "show",
                Time = 0,
                Duration = 0.5,
                Asset = _result.AssetRel,
                Character = characters.Count > 0 ? characters[0] : _result.Title,
                Position = "center",
            });
            time = 0.5;
        }
        else if (characters.Count > 0)
        {
            var index = 0;
            foreach (var character in characters.Take(3))
            {
                var match = charAssets.FirstOrDefault(asset =>
                    character.Contains(asset.Name, StringComparison.OrdinalIgnoreCase) ||
                    asset.Name.Contains(character, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    events.Add(new PerformanceEvent
                    {
                        Kind = "show",
                        Time = 0.4 + index * 0.25,
                        Duration = 0.4,
                        Asset = match.Rel,
                        Character = character,
                        Position = index == 0 ? "left" : index == 1 ? "right" : "center",
                    });
                }
                index++;
            }
            time = 0.8;
        }
        else
        {
            time = 0.5;
        }
        foreach (var (who, text) in _result.Lines)
        {
            var duration = Math.Clamp(1.0 + TextTags.Strip(text).Length * 0.055, 1.2, 4.5);
            events.Add(new PerformanceEvent
            {
                Kind = "say",
                Time = time,
                Duration = duration,
                Character = who,
                Text = text,
            });
            time += duration;
        }
        if (_result.Lines.Count == 0)
        {
            events.Add(new PerformanceEvent
            {
                Kind = "say",
                Time = time,
                Duration = 2,
                Character = "",
                Text = _result.Title,
            });
            time += 2;
        }
        if (events.Count == 0)
            events.Add(new PerformanceEvent { Kind = "say", Time = 0, Duration = 2, Character = "", Text = _result.Title });
        foreach (var effect in _result.Effects)
        {
            events.Add(new PerformanceEvent
            {
                Kind = effect.Contains("shake", StringComparison.OrdinalIgnoreCase) ? "shake" : "flash",
                Time = Math.Max(0.2, time - 0.5),
                Duration = 0.3,
            });
        }
        timeline = new PerformanceTimeline { Length = Math.Max(12, time + 2), Events = events };
        PerformanceStore.Save(AppState.Current, timeline);
        _status.Text = "已导入演出时间轴";
        if (Window.GetWindow(this) is MainWindow main) main.Navigate("performance");
    }

    private void ImportPlot()
    {
        if (AppState.Current == null || _result == null) return;
        var plan = PlotPlanStore.Load(AppState.Current);
        var x = plan.Blocks.Count == 0 ? 40 : plan.Blocks.Max(block => block.X) + 300;
        var note = _result.Lines.Count > 0
            ? string.Join("\n", _result.Lines.Take(8).Select(line => (line.Who.Length == 0 ? "旁白" : line.Who) + "：" + TextTags.Strip(line.Text)))
            : _result.Summary;
        var block = new PlotBlock
        {
            Type = _result.Choices.Count > 0 ? "choice" : "event",
            Title = _result.Title,
            Note = note,
            X = x,
            Y = 60,
        };
        plan.Blocks.Add(block);
        if (_result.Choices.Count > 0)
        {
            var ending = new PlotBlock { Type = "ending", Title = "识图结局", Note = "由识图场景生成", X = x + 280, Y = 60 };
            plan.Blocks.Add(ending);
            block.Targets.Add(ending.Id);
        }
        PlotPlanStore.Save(AppState.Current, plan);
        _status.Text = "已加入剧情规划";
        var window = new PlotPlannerWindow { Owner = Window.GetWindow(this) };
        window.ShowDialog();
    }

    private string ImportImage(string kind, string path)
    {
        if (AppState.Current == null) throw new InvalidOperationException("请先打开项目");
        var dir = IOPath.Combine(AppState.Current.AssetsDir, kind);
        Directory.CreateDirectory(dir);
        var stem = Sanitize(IOPath.GetFileNameWithoutExtension(path));
        var ext = IOPath.GetExtension(path).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp")) ext = ".png";
        var dest = IOPath.Combine(dir, stem + ext);
        var index = 2;
        while (File.Exists(dest) && !string.Equals(IOPath.GetFullPath(dest), IOPath.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            dest = IOPath.Combine(dir, stem + "_" + index++ + ext);
        if (!string.Equals(IOPath.GetFullPath(dest), IOPath.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            File.Copy(path, dest, true);
        return kind + "/" + IOPath.GetFileName(dest);
    }

    private static string Sanitize(string name)
    {
        foreach (var c in IOPath.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "vision" : name;
    }

    private string Classify(BitmapImage image, double alpha, string name)
    {
        if (_kindHint is "bg" or "chara" or "cg") return _kindHint;
        if (name.Contains("cg")) return "cg";
        if (name.Contains("chara") || name.Contains("立绘") || name.Contains("character")) return "chara";
        var aspect = image.PixelWidth * 1.0 / Math.Max(1, image.PixelHeight);
        if (aspect < 0.92 || alpha > 0.2) return "chara";
        return "bg";
    }

    private static double AlphaRatio(BitmapSource source)
    {
        try
        {
            var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var width = Math.Max(1, converted.PixelWidth);
            var height = Math.Max(1, converted.PixelHeight);
            var stride = width * 4;
            var pixels = new byte[stride * height];
            converted.CopyPixels(pixels, stride, 0);
            var transparent = 0;
            var total = 0;
            for (var y = 0; y < height; y += Math.Max(1, height / 24))
            {
                for (var x = 0; x < width; x += Math.Max(1, width / 24))
                {
                    var index = y * stride + x * 4 + 3;
                    total++;
                    if (pixels[index] < 240) transparent++;
                }
            }
            return total == 0 ? 0 : transparent / (double)total;
        }
        catch
        {
            return 0;
        }
    }

    private static string KindName(string kind) => kind switch
    {
        "chara" => "立绘",
        "cg" => "CG",
        _ => "背景",
    };

    private List<(string Label, string Kind)> BuildFlow(VisionResult result)
    {
        var nodes = new List<(string, string)>
        {
            ("图片 " + KindName(result.Kind), "start"),
            (result.Title, "info"),
        };
        foreach (var character in result.Characters.Take(3)) nodes.Add(("角色 " + character, "actor"));
        foreach (var (who, text) in result.Lines.Take(4)) nodes.Add(((who.Length == 0 ? "旁白" : who) + " " + TextTags.Strip(text), "say"));
        foreach (var effect in result.Effects.Take(2)) nodes.Add(("特效 " + effect, "fx"));
        if (result.Choices.Count > 0) nodes.Add(("选项 " + result.Choices.Count, "choice"));
        return nodes;
    }

    private void DrawFlow(List<(string Label, string Kind)> nodes)
    {
        _flow.Children.Clear();
        const double width = 154;
        const double gap = 44;
        var height = 58.0;
        _flow.Width = Math.Max(760, nodes.Count * (width + gap) + 40);
        _flow.Height = 150;
        for (var i = 0; i < nodes.Count; i++)
        {
            var (label, kind) = nodes[i];
            var color = kind switch
            {
                "start" => Ui.Brush("Brand2Brush"),
                "actor" => Ui.Brush("BrandBrush"),
                "say" => Ui.Brush("WarnBrush"),
                "fx" => Ui.Brush("OkBrush"),
                "plot" => Ui.Brush("BrandBrush"),
                _ => Ui.Brush("DimBrush"),
            };
            var card = new Border
            {
                Width = width,
                Height = height,
                Background = Ui.Brush("SurfaceAltBrush"),
                BorderBrush = color,
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 7, 10, 7),
                Child = new TextBlock
                {
                    Text = label,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 10,
                    Foreground = Ui.Brush("TextBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                },
            };
            Canvas.SetLeft(card, 20 + i * (width + gap));
            Canvas.SetTop(card, (150 - height) / 2);
            _flow.Children.Add(card);
            if (i < nodes.Count - 1)
            {
                var startX = 20 + i * (width + gap) + width;
                var endX = 20 + (i + 1) * (width + gap);
                _flow.Children.Add(new Line
                {
                    X1 = startX + 6,
                    Y1 = 75,
                    X2 = endX - 8,
                    Y2 = 75,
                    Stroke = Ui.Brush("BorderBrush"),
                    StrokeThickness = 2,
                });
                var arrow = new Polygon
                {
                    Points = new PointCollection { new(endX - 8, 75), new(endX - 16, 71), new(endX - 16, 79) },
                    Fill = Ui.Brush("BorderBrush"),
                };
                _flow.Children.Add(arrow);
            }
        }
    }
}

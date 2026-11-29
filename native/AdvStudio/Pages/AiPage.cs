using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AdvCore;

namespace AdvStudio.Pages;

public sealed class AiPage : UserControl
{
    private readonly TextBox _baseUrl;
    private readonly TextBox _key;
    private readonly TextBox _model;
    private readonly ListBox _modelList = new() { Height = 96, Visibility = Visibility.Collapsed };
    private readonly TextBlock _status;
    private readonly TextBox _temperature;
    private readonly TextBox _outline;
    private readonly TextBox _characters;
    private readonly TextBox _tone;
    private readonly TextBox _chapters;
    private readonly TextBlock _result;
    private readonly Button _generate;

    public AiPage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Margin = new Thickness(2, 0, 0, 14) };
        header.Children.Add(Ui.Text("AI 编剧", "H1", 28));
        header.Children.Add(Ui.Text("OpenAI 兼容接口 · 生成的剧本会自动编译校验", "DimText"));
        root.Children.Add(header);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(grid, 1);
        root.Children.Add(grid);

        // settings
        var settingsStack = new StackPanel();
        settingsStack.Children.Add(Ui.Text("模型接口", "H2", 16));
        settingsStack.Children.Add(Ui.Divider(12));
        _baseUrl = Field(settingsStack, "Base URL", AppState.Ai.BaseUrl);
        _key = Field(settingsStack, "API Key", AppState.Ai.ApiKey, password: true);
        _model = Field(settingsStack, "模型", AppState.Ai.Model);
        _modelList.Margin = new Thickness(0, 4, 0, 0);
        _modelList.SelectionChanged += (_, _) =>
        {
            if (_modelList.SelectedItem is string picked) _model.Text = picked;
        };
        settingsStack.Children.Add(_modelList);
        _temperature = Field(settingsStack, "Temperature", AppState.Ai.Temperature.ToString("0.00"));
        var presets = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        presets.Children.Add(Ui.MakeButton("OpenAI", "GhostButton", (_, _) =>
        {
            _baseUrl.Text = "https://api.openai.com/v1";
            _model.Text = "gpt-4o-mini";
        }));
        presets.Children.Add(Ui.MakeButton("DeepSeek", "GhostButton", (_, _) =>
        {
            _baseUrl.Text = "https://api.deepseek.com/v1";
            _model.Text = "deepseek-chat";
        }));
        presets.Children.Add(Ui.MakeButton("Ollama", "GhostButton", (_, _) =>
        {
            _baseUrl.Text = "http://127.0.0.1:11434/v1";
            _model.Text = "qwen2.5:7b";
        }));
        settingsStack.Children.Add(presets);
        _status = Ui.Text("未测试", "DimText");
        _status.Margin = new Thickness(0, 8, 0, 0);
        settingsStack.Children.Add(_status);
        var test = Ui.MakeButton("测试连接", "GhostButton", async (_, _) => await TestAsync());
        test.Margin = new Thickness(0, 8, 0, 0);
        settingsStack.Children.Add(test);
        var save = Ui.MakeButton("保存接口设置", "GhostButton", (_, _) => SaveSettings());
        save.Margin = new Thickness(0, 8, 0, 0);
        settingsStack.Children.Add(save);
        settingsStack.Children.Add(Ui.Divider(16));
        settingsStack.Children.Add(Ui.Text("常用服务", "DimText"));
        settingsStack.Children.Add(Ui.Text("OpenAI  https://api.openai.com/v1\nDeepSeek  https://api.deepseek.com/v1\nOllama  http://127.0.0.1:11434/v1", "DimText"));
        var settingsCard = Ui.Card(settingsStack, 18);
        settingsCard.Margin = new Thickness(0, 0, 12, 0);
        grid.Children.Add(settingsCard);

        // prompt
        var promptStack = new StackPanel();
        promptStack.Children.Add(Ui.Text("故事设定", "H2", 16));
        promptStack.Children.Add(Ui.Divider(12));
        promptStack.Children.Add(Ui.Text("梗概 / 要求", "DimText"));
        _outline = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            Height = 110,
            Margin = new Thickness(0, 6, 0, 12),
            Text = "雨夜，旧书店，主角与多年未见的青梅竹马重逢。",
        };
        promptStack.Children.Add(_outline);
        promptStack.Children.Add(Ui.Text("角色设定", "DimText"));
        _characters = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            Height = 70,
            Margin = new Thickness(0, 6, 0, 12),
            Text = "凛：冷静的学姐，其实很怕孤独。",
        };
        promptStack.Children.Add(_characters);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var toneStack = new StackPanel { Width = 300, Margin = new Thickness(0, 0, 10, 0) };
        toneStack.Children.Add(Ui.Text("风格", "DimText"));
        _tone = new TextBox { Style = (Style)Application.Current.Resources["InputBox"], Text = "温柔、细腻、有画面感", Margin = new Thickness(0, 6, 0, 0) };
        toneStack.Children.Add(_tone);
        row.Children.Add(toneStack);
        var chapterStack = new StackPanel { Width = 100 };
        chapterStack.Children.Add(Ui.Text("章数", "DimText"));
        _chapters = new TextBox { Style = (Style)Application.Current.Resources["InputBox"], Text = "1", Margin = new Thickness(0, 6, 0, 0) };
        chapterStack.Children.Add(_chapters);
        row.Children.Add(chapterStack);
        promptStack.Children.Add(row);
        _generate = Ui.MakeButton("生成剧本并写入项目", "PrimaryButton", async (_, _) => await GenerateAsync());
        _generate.Margin = new Thickness(0, 18, 0, 0);
        _generate.HorizontalAlignment = HorizontalAlignment.Left;
        promptStack.Children.Add(_generate);
        _result = Ui.Text("", "DimText");
        _result.Margin = new Thickness(0, 12, 0, 0);
        _result.TextWrapping = TextWrapping.Wrap;
        promptStack.Children.Add(_result);

        var promptCard = Ui.Glass(promptStack, 20);
        Grid.SetColumn(promptCard, 1);
        grid.Children.Add(promptCard);
        Content = root;
    }

    private static TextBox Field(Panel panel, string label, string value, bool password = false)
    {
        panel.Children.Add(Ui.Text(label, "DimText"));
        var box = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            Text = value,
            Margin = new Thickness(0, 6, 0, 12),
        };
        panel.Children.Add(box);
        return box;
    }

    private async Task TestAsync()
    {
        SaveSettings();
        _status.Text = "连接中...";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            var baseUrl = AppState.Ai.BaseUrl.TrimEnd('/');
            var request = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/models");
            if (!string.IsNullOrWhiteSpace(AppState.Ai.ApiKey))
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AppState.Ai.ApiKey);
            var response = await http.SendAsync(request);
            _status.Text = $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}";
            _status.Foreground = response.IsSuccessStatusCode ? Ui.Brush("OkBrush") : Ui.Brush("BadBrush");
        }
        catch (Exception ex)
        {
            _status.Text = "连接失败：" + ex.Message;
            _status.Foreground = Ui.Brush("BadBrush");
        }
    }

    private void SaveSettings()
    {
        AppState.Ai.BaseUrl = _baseUrl.Text.Trim();
        AppState.Ai.ApiKey = _key.Text.Trim();
        AppState.Ai.Model = _model.Text.Trim();
        if (double.TryParse(_temperature.Text, out var t)) AppState.Ai.Temperature = t;
        AppState.SaveConfig();
        ((MainWindow)Application.Current.MainWindow).SetStatus("AI 设置已保存");
    }

    private async Task GenerateAsync()
    {
        if (AppState.Current == null)
        {
            MessageBox.Show("请先打开一个项目。", "ADV Studio", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        SaveSettings();
        _generate.IsEnabled = false;
        _generate.Content = "生成中…";
        _result.Text = "";
        try
        {
            var assets = AppState.Store.ListAssets(AppState.Current);
            var system = """
你是一位专业的 Galgame / 视觉小说编剧，熟悉 ADV Studio 剧本格式。
只输出剧本正文，不要解释，不要 Markdown 代码块。

语法：
@title 标题
@size 1920 1080
@cast 显示名 立绘素材名
#标签
@bg 背景素材 [fade=0.6]
@show 角色 [表情] [pos=left|center|right|"x,y"] [scale=0.9]
@hide / @move / @bgm / @se / @stopbgm / @wait / @click
@set 变量 = 值  /  @set 变量 += 1
@if 变量 >= 值 / @elif / @else / @end
@jump #标签
@choice ... @end
@ending

对白：角色名：台词   旁白：：文本
每个 @if/@choice 必须有 @end。@choice 2~5 个选项，目标必须是已存在标签。
只使用提供的素材名，不要编造。用空行分隔场景。
""";
            var bg = assets.Where(a => a.Kind == "bg").Select(a => a.Name).ToList();
            var chara = assets.Where(a => a.Kind == "chara").Select(a => a.Name).ToList();
            var bgm = assets.Where(a => a.Kind == "bgm").Select(a => a.Name).ToList();
            var se = assets.Where(a => a.Kind == "se").Select(a => a.Name).ToList();
            var user = $"""
请写一章可玩的 ADV 剧本。
故事梗概：
{_outline.Text}

角色设定：
{_characters.Text}

风格：{_tone.Text}
篇幅：约 {_chapters.Text} 章，1200~2000 字，包含至少 2 个选择分支和 2 个结局。
可用素材（只能使用这些名字）：
背景：{(bg.Count > 0 ? string.Join("、", bg) : "无，可省略 @bg")}
立绘：{(chara.Count > 0 ? string.Join("、", chara) : "无，可省略 @show")}
音乐：{(bgm.Count > 0 ? string.Join("、", bgm) : "无")}
音效：{(se.Count > 0 ? string.Join("、", se) : "无")}
直接输出完整剧本。
""";
            var script = await AiClient.ChatAsync(AppState.Ai, system, user);
            script = StripFence(script);
            if (string.IsNullOrWhiteSpace(script))
                throw new InvalidOperationException("模型返回了空内容");

            if (!string.IsNullOrWhiteSpace(AppState.Current.Script) &&
                MessageBox.Show("用 AI 生成的剧本覆盖当前 story.adv？", "ADV Studio",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                _result.Text = "已取消";
                return;
            }
            AppState.Current.Script = script;
            AppState.SaveCurrent(script);
            AppState.NotifyScriptChanged();
            var compiled = AppState.Store.Build(AppState.Current);
            _result.Text = compiled.Ok
                ? $"已写入并编译成功（{compiled.Nodes} 个节点）。"
                : $"已写入，但有 {compiled.Issues.Count(i => i.Level == "error")} 个错误，请在创作台查看诊断。";
            ((MainWindow)Application.Current.MainWindow).SetStatus("AI 剧本已写入");
        }
        catch (Exception ex)
        {
            _result.Text = "生成失败：" + ex.Message;
            _result.Foreground = Ui.Brush("BadBrush");
        }
        finally
        {
            _generate.IsEnabled = true;
            _generate.Content = "生成剧本并写入项目";
        }
    }

    private static string StripFence(string text)
    {
        text = text.Trim();
        if (!text.StartsWith("```")) return text;
        var lines = text.Split('\n').ToList();
        if (lines.Count > 0 && lines[0].StartsWith("```")) lines.RemoveAt(0);
        if (lines.Count > 0 && lines[^1].Trim() == "```") lines.RemoveAt(lines.Count - 1);
        return string.Join("\n", lines).Trim();
    }
}

using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AdvStudio.Pages;

public sealed class McpPage : UserControl
{
    private readonly ListBox _servers = new() { Height = 34 };
    private readonly ListBox _tools = new();
    private readonly TextBlock _status;
    private readonly TextBlock _toolTitle;
    private readonly TextBlock _toolDesc;
    private readonly TextBox _args;
    private readonly TextBox _result;
    private readonly TextBox _agentPrompt;
    private readonly TextBox _config;
    private McpClient? _client;
    private List<McpToolInfo> _toolList = new();
    private List<McpToolInfo> _visibleTools = new();
    private readonly TextBox _filter = new();

    public McpPage()
    {
        var root = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new StackPanel { Margin = new Thickness(2, 0, 0, 14) };
        header.Children.Add(Ui.Text("MCP 工具", "H1", 28));
        header.Children.Add(Ui.Text("stdio JSON-RPC · 连接外部工具，把生图 / 配音 / 检索接进创作流程", "DimText"));
        root.Children.Add(header);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(grid, 1);
        root.Children.Add(grid);

        // left
        var left = new StackPanel();
        left.Children.Add(Ui.Text("MCP 服务", "H2", 16));
        left.Children.Add(Ui.Divider(12));
        var serverRow = new StackPanel { Orientation = Orientation.Horizontal };
        _servers.Width = 200;
        _servers.Margin = new Thickness(0, 0, 8, 0);
        serverRow.Children.Add(_servers);
        var connect = Ui.MakeButton("连接", "PrimaryButton", async (_, _) => await ConnectAsync());
        serverRow.Children.Add(connect);
        left.Children.Add(serverRow);
        _status = Ui.Text("未连接", "DimText");
        _status.Margin = new Thickness(0, 8, 0, 10);
        left.Children.Add(_status);

        left.Children.Add(Ui.Text("工具", "DimText"));
        _filter.Style = (Style)Application.Current.Resources["InputBox"];
        _filter.Margin = new Thickness(0, 6, 0, 4);
        _filter.TextChanged += (_, _) => FilterTools();
        left.Children.Add(_filter);
        _tools.Height = 220;
        _tools.Margin = new Thickness(0, 6, 0, 12);
        _tools.SelectionChanged += (_, _) => ShowTool();
        _tools.Items.Add("未连接 · 点上方「连接」");
        left.Children.Add(_tools);

        left.Children.Add(Ui.Text("服务配置（JSON）", "DimText"));
        _config = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            AcceptsReturn = true,
            FontFamily = new FontFamily("Cascadia Code, Consolas"),
            FontSize = 11,
            VerticalContentAlignment = VerticalAlignment.Top,
            Height = 150,
            Margin = new Thickness(0, 6, 0, 8),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        left.Children.Add(_config);
        var save = Ui.MakeButton("保存配置并刷新", "GhostButton", (_, _) => SaveConfig());
        left.Children.Add(save);
        left.Children.Add(Ui.Text("示例：python native/mcp_demo.py", "DimText"));
        var leftCard = Ui.Card(left, 18);
        leftCard.Margin = new Thickness(0, 0, 12, 0);
        grid.Children.Add(leftCard);

        // right
        var right = new StackPanel();
        _toolTitle = Ui.Text("选择一个工具", "H2", 20);
        right.Children.Add(_toolTitle);
        _toolDesc = Ui.Text("连接 MCP 服务后，这里会显示工具说明。", "DimText");
        _toolDesc.Margin = new Thickness(0, 6, 0, 14);
        _toolDesc.TextWrapping = TextWrapping.Wrap;
        right.Children.Add(_toolDesc);
        right.Children.Add(Ui.Text("参数 JSON", "DimText"));
        _args = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            AcceptsReturn = true,
            FontFamily = new FontFamily("Cascadia Code, Consolas"),
            FontSize = 12,
            VerticalContentAlignment = VerticalAlignment.Top,
            Height = 120,
            Margin = new Thickness(0, 6, 0, 10),
            Text = "{\n  \"text\": \"你好，ADV Studio\"\n}",
        };
        right.Children.Add(_args);
        var call = Ui.MakeButton("调用工具", "PrimaryButton", async (_, _) => await CallAsync());
        call.HorizontalAlignment = HorizontalAlignment.Left;
        right.Children.Add(call);
        _result = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("Cascadia Code, Consolas, Microsoft YaHei UI"),
            FontSize = 12,
            VerticalContentAlignment = VerticalAlignment.Top,
            Height = 260,
            Margin = new Thickness(0, 14, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Text = "调用结果会显示在这里。",
        };
        right.Children.Add(_result);

        right.Children.Add(Ui.Text("AI 自动任务", "H2", 16));
        right.Children.Add(Ui.Text("给一个目标，模型会自己决定调用哪些 MCP 工具。", "DimText"));
        _agentPrompt = new TextBox
        {
            Style = (Style)Application.Current.Resources["InputBox"],
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
            Height = 70,
            Margin = new Thickness(0, 8, 0, 8),
            Text = "统计“你好，ADV Studio”的字数，并给我一个三幕式故事大纲。",
        };
        right.Children.Add(_agentPrompt);
        var agent = Ui.MakeButton("让 AI 自动调用工具", "GhostButton", async (_, _) => await AgentAsync());
        agent.HorizontalAlignment = HorizontalAlignment.Left;
        right.Children.Add(agent);
        var rightCard = Ui.Glass(right, 20);
        Grid.SetColumn(rightCard, 1);
        grid.Children.Add(rightCard);

        Content = root;
        RefreshServers();
        _config.Text = JsonSerializer.Serialize(AppState.Servers,
            new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }

    private void RefreshServers()
    {
        _servers.Items.Clear();
        foreach (var server in AppState.Servers)
            _servers.Items.Add(server.Name);
        if (_servers.Items.Count > 0) _servers.SelectedIndex = 0;
    }

    private McpServerConfig? SelectedServer()
    {
        var name = _servers.SelectedItem as string;
        return AppState.Servers.FirstOrDefault(s => s.Name == name);
    }

    private async Task ConnectAsync()
    {
        var server = SelectedServer();
        if (server == null) return;
        _status.Text = "连接中…";
        _status.Foreground = Ui.Brush("DimBrush");
        _client?.Dispose();
        _client = new McpClient();
        try
        {
            await _client.ConnectAsync(server);
            _toolList = await _client.ListToolsAsync();
            _tools.Items.Clear();
            if (_toolList.Count == 0) _tools.Items.Add("已连接，但这个服务没有暴露工具");
            foreach (var tool in _toolList)
                _tools.Items.Add($"{tool.Name}  ·  {tool.Description}");
            _status.Text = $"已连接 {server.Name}，发现 {_toolList.Count} 个工具";
            _status.Foreground = Ui.Brush("OkBrush");
            if (_tools.Items.Count > 0) _tools.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            _status.Text = "连接失败：" + ex.Message;
            _status.Foreground = Ui.Brush("BadBrush");
        }
    }

    private void FilterTools()
    {
        _visibleTools = string.IsNullOrWhiteSpace(_filter.Text)
            ? _toolList.ToList()
            : _toolList.Where(t => t.Name.Contains(_filter.Text, StringComparison.OrdinalIgnoreCase) ||
                                   t.Description.Contains(_filter.Text, StringComparison.OrdinalIgnoreCase)).ToList();
        _tools.Items.Clear();
        if (_visibleTools.Count == 0) _tools.Items.Add(_toolList.Count == 0 ? "已连接，但没有工具" : "没有匹配的工具");
        foreach (var tool in _visibleTools) _tools.Items.Add($"{tool.Name}  ·  {tool.Description}");
        if (_tools.Items.Count > 0) _tools.SelectedIndex = 0;
    }

    private void ShowTool()
    {
        var index = _tools.SelectedIndex;
        if (index < 0 || index >= _toolList.Count) return;
        _toolTitle.Text = _visibleTools[index].Name;
        _toolDesc.Text = _visibleTools[index].Description;
    }

    private async Task CallAsync()
    {
        if (_client == null || !_client.Connected)
        {
            _result.Text = "请先连接 MCP 服务。";
            return;
        }
        var index = _tools.SelectedIndex;
        if (index < 0 || index >= _toolList.Count)
        {
            _result.Text = "请选择一个工具。";
            return;
        }
        Dictionary<string, object?> args;
        try
        {
            args = JsonSerializer.Deserialize<Dictionary<string, object?>>(_args.Text)
                   ?? new Dictionary<string, object?>();
        }
        catch
        {
            _result.Text = "参数不是合法 JSON。";
            return;
        }
        _result.Text = "调用中…";
        try
        {
            _result.Text = await _client.CallToolAsync(_visibleTools[index].Name, args);
        }
        catch (Exception ex)
        {
            _result.Text = "调用失败：" + ex.Message;
        }
    }

    private async Task AgentAsync()
    {
        if (_client == null || !_client.Connected || _toolList.Count == 0)
        {
            _result.Text = "请先连接 MCP 服务。";
            return;
        }
        _result.Text = "AI 正在规划并调用工具…";
        const string system = """
你是 ADV Studio 的创作助手，可以调用已连接的 MCP 工具。
根据用户目标自行决定调用哪些工具、按什么顺序调用；不需要工具时直接回答。
最后用中文给出清晰结果，不要输出工具调用的 JSON。
""";
        try
        {
            var result = await AiClient.ChatWithToolsAsync(
                AppState.Ai, system, _agentPrompt.Text, _toolList,
                async (name, args) => await _client.CallToolAsync(name, args));
            var log = string.Join("\n", result.Log);
            _result.Text = (log.Length > 0 ? "执行记录：\n" + log + "\n\n" : "") + "最终结果：\n" + result.Final;
            _status.Text = $"AI 调用完成（{result.Log.Count(l => l.StartsWith("调用"))} 次工具）";
            _status.Foreground = Ui.Brush("OkBrush");
        }
        catch (Exception ex)
        {
            _result.Text = "AI 自动调用失败：" + ex.Message;
        }
    }

    private void SaveConfig()
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<McpServerConfig>>(_config.Text,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (list == null) throw new InvalidOperationException("配置为空");
            AppState.Servers.Clear();
            AppState.Servers.AddRange(list);
            AppState.SaveConfig();
            RefreshServers();
            _status.Text = "配置已保存";
            _status.Foreground = Ui.Brush("OkBrush");
        }
        catch (Exception ex)
        {
            _status.Text = "配置错误：" + ex.Message;
            _status.Foreground = Ui.Brush("BadBrush");
        }
    }
}

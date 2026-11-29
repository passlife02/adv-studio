using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AdvStudio;

public sealed class McpServerConfig
{
    public string Name { get; set; } = "demo";
    public string Command { get; set; } = "python";
    public List<string> Args { get; set; } = new();
    public string? Cwd { get; set; }
    public Dictionary<string, string> Env { get; set; } = new();
}

public sealed class McpToolInfo
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string InputSchema { get; set; } = "{}";
}

public sealed class McpClient : IDisposable
{
    private Process? _process;
    private StreamWriter? _stdin;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();
    private int _nextId;
    private Thread? _reader;

    public bool Connected => _process is { HasExited: false };

    public async Task ConnectAsync(McpServerConfig config, CancellationToken ct = default)
    {
        Dispose();
        var info = new ProcessStartInfo(config.Command)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = string.IsNullOrWhiteSpace(config.Cwd) ? AppState.Store.Root : config.Cwd,
        };
        foreach (var arg in config.Args) info.ArgumentList.Add(arg);
        foreach (var (key, value) in config.Env) info.Environment[key] = value;
        _process = Process.Start(info) ?? throw new InvalidOperationException("无法启动 MCP 进程");
        _stdin = _process.StandardInput;
        _stdin.AutoFlush = true;
        _reader = new Thread(ReadLoop) { IsBackground = true };
        _reader.Start();

        var init = await RequestAsync("initialize", new
        {
            protocolVersion = "2024-11-05",
            capabilities = new { },
            clientInfo = new { name = "ADV Studio Native", version = "0.1.0" },
        }, TimeSpan.FromSeconds(20), ct);
        _ = init;
        await NotifyAsync("notifications/initialized");
    }

    public async Task<List<McpToolInfo>> ListToolsAsync(CancellationToken ct = default)
    {
        var result = await RequestAsync("tools/list", new { }, TimeSpan.FromSeconds(20), ct);
        var tools = new List<McpToolInfo>();
        if (result.TryGetProperty("tools", out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in array.EnumerateArray())
            {
                tools.Add(new McpToolInfo
                {
                    Name = item.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                    Description = item.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "",
                    InputSchema = item.TryGetProperty("inputSchema", out var schema) ? schema.GetRawText() : "{}",
                });
            }
        }
        return tools;
    }

    public async Task<string> CallToolAsync(string name, Dictionary<string, object?> args,
        CancellationToken ct = default)
    {
        var result = await RequestAsync("tools/call", new { name, arguments = args },
            TimeSpan.FromSeconds(90), ct);
        if (result.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.Array)
        {
            var texts = new List<string>();
            foreach (var item in content.EnumerateArray())
            {
                if (item.TryGetProperty("type", out var type) && type.GetString() == "text" &&
                    item.TryGetProperty("text", out var text))
                    texts.Add(text.GetString() ?? "");
            }
            if (texts.Count > 0) return string.Join("\n", texts);
        }
        return result.GetRawText();
    }

    private async Task<JsonElement> RequestAsync(string method, object parameters, TimeSpan timeout,
        CancellationToken ct = default)
    {
        if (_process == null || _stdin == null) throw new InvalidOperationException("MCP 未连接");
        var id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;
        var payload = JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters });
        await _stdin.WriteLineAsync(payload.AsMemory(), ct);
        var completed = await Task.WhenAny(tcs.Task, Task.Delay(timeout, ct));
        if (completed != tcs.Task)
        {
            _pending.TryRemove(id, out _);
            throw new TimeoutException($"MCP 请求超时：{method}");
        }
        return await tcs.Task;
    }

    private async Task NotifyAsync(string method)
    {
        if (_stdin == null) return;
        var payload = JsonSerializer.Serialize(new { jsonrpc = "2.0", method });
        await _stdin.WriteLineAsync(payload);
    }

    private void ReadLoop()
    {
        try
        {
            while (_process != null && !_process.HasExited && _process.StandardOutput.ReadLine() is { } line)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var root = doc.RootElement;
                    if (!root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number) continue;
                    if (!_pending.TryRemove(id.GetInt32(), out var tcs)) continue;
                    if (root.TryGetProperty("error", out var error))
                    {
                        var message = error.TryGetProperty("message", out var m) ? m.GetString() : error.GetRawText();
                        tcs.SetException(new InvalidOperationException(message ?? "MCP 调用失败"));
                    }
                    else if (root.TryGetProperty("result", out var result))
                    {
                        tcs.SetResult(result.Clone());
                    }
                    else tcs.SetException(new InvalidOperationException("MCP 返回缺少 result"));
                }
                catch { }
            }
        }
        catch { }
        foreach (var (_, tcs) in _pending) tcs.TrySetException(new InvalidOperationException("MCP 进程已退出"));
        _pending.Clear();
    }

    public void Dispose()
    {
        try { _stdin?.Close(); } catch { }
        try { if (_process is { HasExited: false }) _process.Kill(true); } catch { }
        _process?.Dispose();
        _process = null;
        _stdin = null;
    }
}

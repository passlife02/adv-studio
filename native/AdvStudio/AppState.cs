using System.IO;
using System.Text.Json;
using AdvCore;

namespace AdvStudio;

public sealed class AiSettings
{
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gpt-4o-mini";
    public double Temperature { get; set; } = 0.85;
}

public static class AppState
{
    public static ProjectStore Store { get; } = new();
    public static List<ProjectInfo> Projects { get; private set; } = new();
    public static ProjectInfo? Current { get; private set; }
    public static ThemeManager Themes { get; } = new();
    public static AiSettings Ai { get; private set; } = new();
    public static List<McpServerConfig> Servers { get; private set; } = new();
    public static string ConfigPath => Path.Combine(Store.Root, "native", "config.json");

    public static event Action? ProjectChanged;
    public static event Action? ScriptChanged;
    public static event Action<int>? JumpRequested;

    public static void RequestJump(int line) => JumpRequested?.Invoke(line);

    public static void Initialize()
    {
        Themes.Load(Store.Root);
        LoadConfig();
        Themes.Apply(Themes.Current);
        ReloadProjects();
        if (Projects.Count > 0) SetProject(Projects[0]);
    }

    private static void LoadConfig()
    {
        var native = ConfigPath;
        var legacy = Path.Combine(Store.Root, "legacy_web", "config", "settings.json");
        var path = File.Exists(native) ? native : (File.Exists(legacy) ? legacy : null);
        if (path != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var root = doc.RootElement;
                if (root.TryGetProperty("ai", out var ai))
                {
                    Ai = new AiSettings
                    {
                        BaseUrl = Str(ai, "base_url", "https://api.openai.com/v1"),
                        ApiKey = Str(ai, "api_key", ""),
                        Model = Str(ai, "model", "gpt-4o-mini"),
                        Temperature = ai.TryGetProperty("temperature", out var t) && t.TryGetDouble(out var d) ? d : 0.85,
                    };
                }
                if (root.TryGetProperty("mcp", out var mcp) && mcp.TryGetProperty("servers", out var servers) &&
                    servers.ValueKind == JsonValueKind.Array)
                {
                    foreach (var server in servers.EnumerateArray())
                    {
                        var cfg = new McpServerConfig
                        {
                            Name = Str(server, "name", "server"),
                            Command = Str(server, "command", "python"),
                            Cwd = server.TryGetProperty("cwd", out var cwd) ? cwd.GetString() : null,
                        };
                        if (server.TryGetProperty("args", out var args) && args.ValueKind == JsonValueKind.Array)
                            cfg.Args = args.EnumerateArray().Select(a => a.GetString() ?? "").ToList();
                        if (server.TryGetProperty("env", out var env) && env.ValueKind == JsonValueKind.Object)
                            foreach (var p in env.EnumerateObject())
                                cfg.Env[p.Name] = p.Value.GetString() ?? "";
                        Servers.Add(cfg);
                    }
                }
            }
            catch { }
        }
        if (Servers.Count == 0)
        {
            Servers.Add(new McpServerConfig
            {
                Name = "demo",
                Command = "python",
                Args = new List<string> { "native/mcp_demo.py" },
            });
        }
        if (Servers.Any(s => s.Name == "demo" && s.Args.Contains("-m")))
        {
            var demo = Servers.First(s => s.Name == "demo");
            demo.Args = new List<string> { "native/mcp_demo.py" };
        }
    }

    private static string Str(JsonElement element, string key, string fallback)
        => element.TryGetProperty(key, out var value) ? value.GetString() ?? fallback : fallback;

    public static void SaveConfig()
    {
        var payload = new
        {
            ai = new
            {
                base_url = Ai.BaseUrl,
                api_key = Ai.ApiKey,
                model = Ai.Model,
                temperature = Ai.Temperature,
            },
            mcp = new
            {
                servers = Servers.Select(s => new
                {
                    name = s.Name,
                    command = s.Command,
                    args = s.Args,
                    cwd = s.Cwd,
                    env = s.Env,
                }),
            },
        };
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(payload,
            new JsonSerializerOptions { WriteIndented = true }));
    }

    public static void ReloadProjects() => Projects = Store.ListProjects();

    public static void SetProject(ProjectInfo? project)
    {
        Current = project;
        ProjectChanged?.Invoke();
    }

    public static void SaveCurrent(string? script = null)
    {
        if (Current == null) return;
        if (script != null) Current.Script = script;
        Store.Save(Current, "save");
    }

    public static void NotifyScriptChanged() => ScriptChanged?.Invoke();
}

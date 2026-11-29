using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace AdvStudio;

public sealed class ThemeComponents
{
    public bool Spotlight { get; set; } = true;
    public bool Glass { get; set; } = true;
    public bool Hero { get; set; } = true;
    public string Density { get; set; } = "comfortable";
}

public sealed class ThemeLayout
{
    public int SidebarWidth { get; set; } = 232;
    public int SidebarCollapsed { get; set; } = 64;
}

public sealed class Theme
{
    public string Name { get; set; } = "未命名主题";
    public string Author { get; set; } = "ADV Studio";
    public string Description { get; set; } = "";
    public Dictionary<string, string> Colors { get; set; } = new();
    public double Radius { get; set; } = 14;
    public ThemeLayout Layout { get; set; } = new();
    public ThemeComponents Components { get; set; } = new();
    public string SourcePath { get; set; } = "";

    public Color Get(string key, string fallback)
    {
        var raw = Colors.TryGetValue(key, out var value) ? value : fallback;
        try { return (Color)ColorConverter.ConvertFromString(raw)!; }
        catch { return (Color)ColorConverter.ConvertFromString(fallback)!; }
    }
}

public sealed class ThemeManager
{
    public List<Theme> Themes { get; } = new();
    public Theme Current { get; private set; } = new();

    private static readonly Dictionary<string, string> Fallback = new()
    {
        ["bg"] = "#070A12",
        ["surface"] = "#121830",
        ["surfaceAlt"] = "#1A2240",
        ["glass"] = "#14FFFFFF",
        ["text"] = "#EEF1FF",
        ["dim"] = "#8E9BC4",
        ["brand"] = "#7C5CFF",
        ["brand2"] = "#38BDF8",
        ["ok"] = "#34D399",
        ["warn"] = "#FBBF24",
        ["bad"] = "#F87171",
        ["border"] = "#26FFFFFF",
    };

    public void Load(string root)
    {
        Themes.Clear();
        var dirs = new[]
        {
            Path.Combine(root, "native", "themes"),
            Path.Combine(root, "plugins", "themes"),
        };
        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    var theme = JsonSerializer.Deserialize<Theme>(File.ReadAllText(file),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (theme == null) continue;
                    theme.SourcePath = file;
                    Themes.Add(theme);
                }
                catch { }
            }
        }

        // 插件市场式独立包：plugins/packs/<id>/pack.json
        // { "name": "...", "author": "...", "description": "...", "theme": { ... } }
        var packs = Path.Combine(root, "plugins", "packs");
        if (Directory.Exists(packs))
        {
            foreach (var manifest in Directory.GetFiles(packs, "pack.json", SearchOption.AllDirectories))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                    var rootElement = doc.RootElement;
                    var themeElement = rootElement.TryGetProperty("theme", out var nested) ? nested : rootElement;
                    var theme = JsonSerializer.Deserialize<Theme>(themeElement.GetRawText(),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (theme == null) continue;
                    if (rootElement.TryGetProperty("name", out var name) && name.GetString() is { Length: > 0 } packName &&
                        !themeElement.TryGetProperty("name", out _))
                        theme.Name = packName;
                    if (rootElement.TryGetProperty("author", out var author) && author.GetString() is { Length: > 0 } packAuthor)
                        theme.Author = packAuthor;
                    if (rootElement.TryGetProperty("description", out var desc) && desc.GetString() is { Length: > 0 } packDesc)
                        theme.Description = packDesc;
                    theme.SourcePath = manifest;
                    if (Themes.All(t => !string.Equals(t.Name, theme.Name, StringComparison.OrdinalIgnoreCase)))
                        Themes.Add(theme);
                }
                catch { }
            }
        }
        if (Themes.Count == 0)
            Themes.Add(new Theme
            {
                Name = "Midnight Glass",
                Description = "深空黑 + 紫光玻璃",
                Colors = new Dictionary<string, string>(Fallback),
                Radius = 14,
            });
        Current = Themes.FirstOrDefault(t => t.Name == "Novel Dawn") ?? Themes[0];
    }

    public void Apply(Theme theme)
    {
        Current = theme;
        var app = Application.Current;
        if (app == null) return;
        Set(app, "BgBrush", theme, "bg");
        Set(app, "SurfaceBrush", theme, "surface");
        Set(app, "SurfaceAltBrush", theme, "surfaceAlt");
        Set(app, "GlassBrush", theme, "glass");
        Set(app, "TextBrush", theme, "text");
        Set(app, "DimBrush", theme, "dim");
        Set(app, "BrandBrush", theme, "brand");
        Set(app, "Brand2Brush", theme, "brand2");
        Set(app, "OkBrush", theme, "ok");
        Set(app, "WarnBrush", theme, "warn");
        Set(app, "BadBrush", theme, "bad");
        Set(app, "BorderBrush", theme, "border");
        app.Resources["Radius"] = new CornerRadius(theme.Radius);
        ThemeChanged?.Invoke(theme);
    }

    public event Action<Theme>? ThemeChanged;

    private static void Set(Application app, string resourceKey, Theme theme, string colorKey)
    {
        var color = theme.Get(colorKey, Fallback[colorKey]);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        app.Resources[resourceKey] = brush;
    }
}

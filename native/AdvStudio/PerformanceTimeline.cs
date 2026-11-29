using System.IO;
using System.Text;
using System.Text.Json;
using AdvCore;

namespace AdvStudio;

public sealed class PerformanceTimeline
{
    public double Length { get; set; } = 12;
    public List<PerformanceEvent> Events { get; set; } = new();
}

public sealed class PerformanceEvent
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = "bg";
    public double Time { get; set; }
    public double Duration { get; set; } = 0.5;
    public string Asset { get; set; } = "";
    public string Character { get; set; } = "";
    public string Text { get; set; } = "";
    public string Position { get; set; } = "center";
    public string Easing { get; set; } = "easeOut";
    public double Zoom { get; set; } = 1;
    public double PanX { get; set; }
    public double PanY { get; set; }
    public double Opacity { get; set; } = 1;
    public double Scale { get; set; }
}

public static class PerformanceStore
{
    public const string FileName = "performance.json";
    public const string DraftFileName = "performance.adv";

    public static string PathFor(ProjectInfo project) => Path.Combine(project.Dir, FileName);

    public static PerformanceTimeline Load(ProjectInfo project)
    {
        var path = PathFor(project);
        if (!File.Exists(path)) return new PerformanceTimeline();
        try
        {
            var timeline = JsonSerializer.Deserialize<PerformanceTimeline>(File.ReadAllText(path), ProjectStore.JsonOptions);
            if (timeline == null) return new PerformanceTimeline();
            timeline.Events ??= new List<PerformanceEvent>();
            return timeline;
        }
        catch
        {
            return new PerformanceTimeline();
        }
    }

    public static void Save(ProjectInfo project, PerformanceTimeline timeline)
    {
        Directory.CreateDirectory(project.Dir);
        File.WriteAllText(PathFor(project), JsonSerializer.Serialize(timeline, ProjectStore.JsonOptions), Encoding.UTF8);
    }

    public static string GenerateAdv(PerformanceTimeline timeline)
    {
        var events = timeline.Events.OrderBy(item => item.Time).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("@title 演出片段");
        sb.AppendLine("@size 1920 1080");
        sb.AppendLine("@act 演出片段");
        sb.AppendLine();
        var last = 0.0;
        foreach (var item in events)
        {
            var gap = item.Time - last;
            if (gap > 0.02) sb.AppendLine("@wait " + gap.ToString("0.##"));
            var duration = item.Duration.ToString("0.##");
            var asset = AssetName(item.Asset);
            switch (item.Kind)
            {
                case "bg":
                    sb.AppendLine($"@bg {asset} fade={duration}");
                    break;
                case "show":
                {
                    var showRole = CleanName(item.Character, asset);
                    sb.AppendLine($"@show {showRole} pos={item.Position} fade={duration} ease={item.Easing}");
                    break;
                }
                case "hide":
                    sb.AppendLine($"@hide {CleanName(item.Character, asset)} fade={duration} ease={item.Easing}");
                    break;
                case "move":
                    sb.AppendLine($"@move {CleanName(item.Character, asset)} pos={item.Position} dur={duration} ease={item.Easing}");
                    break;
                case "bgm":
                    sb.AppendLine($"@bgm {asset} fade={duration}");
                    break;
                case "se":
                    sb.AppendLine($"@se {asset}");
                    break;
                case "say":
                    sb.AppendLine(string.IsNullOrWhiteSpace(item.Character)
                        ? "：" + item.Text
                        : item.Character + "：" + item.Text);
                    break;
                case "flash":
                    sb.AppendLine($"@flash {duration}");
                    break;
                case "shake":
                    sb.AppendLine($"@shake {duration}");
                    break;
                case "wait":
                    sb.AppendLine($"@wait {duration}");
                    break;
                case "camera":
                    sb.AppendLine($"@camera zoom={item.Zoom:0.##} x={item.PanX:0.##} y={item.PanY:0.##} dur={duration} ease={item.Easing}");
                    break;
                case "alpha":
                    sb.AppendLine($"@alpha {CleanName(item.Character, "world")} {item.Opacity:0.##} fade={duration} ease={item.Easing}");
                    break;
            }
            last = item.Time;
        }
        return sb.ToString();
    }

    private static string AssetName(string asset)
    {
        if (string.IsNullOrWhiteSpace(asset)) return "missing";
        var name = asset.Replace('\\', '/');
        var slash = name.LastIndexOf('/');
        if (slash >= 0) name = name[(slash + 1)..];
        var dot = name.LastIndexOf('.');
        if (dot > 0) name = name[..dot];
        return name;
    }

    private static string CleanName(string character, string fallback)
    {
        var value = string.IsNullOrWhiteSpace(character) ? fallback : character;
        return value.Trim().Replace(" ", "_");
    }
}

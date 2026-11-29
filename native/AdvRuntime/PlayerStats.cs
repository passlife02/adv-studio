using System.IO;
using System.Text.Json;

namespace AdvRuntime;

/// <summary>跨存档的阅读统计与成就，保存在 saves/stats.json。</summary>
public sealed class PlayerStats
{
    public int Starts { get; set; }
    public int ChapterStarts { get; set; }
    public int Endings { get; set; }
    public int QuickSaves { get; set; }
    public int Rollbacks { get; set; }
    public bool NgPlus { get; set; }
    public List<string> Achievements { get; set; } = new();
    public List<string> Choices { get; set; } = new();
    public List<string> EndingsSeen { get; set; } = new();

    public static PlayerStats Load(string directory)
    {
        try
        {
            var path = Path.Combine(directory, "stats.json");
            if (!File.Exists(path)) return new PlayerStats();
            var stats = JsonSerializer.Deserialize<PlayerStats>(File.ReadAllText(path));
            if (stats == null) return new PlayerStats();
            stats.Achievements ??= new List<string>();
            stats.Choices ??= new List<string>();
            stats.EndingsSeen ??= new List<string>();
            return stats;
        }
        catch
        {
            return new PlayerStats();
        }
    }

    public void Save(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "stats.json"),
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

using System.IO;
using System.Text.Json;

namespace AdvRuntime;

/// <summary>玩家端阅读设置，保存在游戏目录的 saves/settings.json。</summary>
public sealed class PlayerSettings
{
    public int TextSpeedMs { get; set; } = 24;
    public double AutoSpeed { get; set; } = 1.0;
    public bool SkipUnread { get; set; }
    public bool WaitVoice { get; set; } = true;
    public string TextTheme { get; set; } = "bottom";
    public int TextFontSize { get; set; } = 29;
    public double TextOpacity { get; set; } = 1.0;
    public bool AutoHideHud { get; set; } = true;
    public bool PopupSound { get; set; } = true;
    public double VolumeMaster { get; set; } = 1.0;
    public double VolumeBgm { get; set; } = 1.0;
    public double VolumeSe { get; set; } = 1.0;
    public double VolumeVoice { get; set; } = 1.0;

    public PlayerSettings Normalized()
    {
        TextSpeedMs = Math.Clamp(TextSpeedMs, 6, 90);
        AutoSpeed = Math.Clamp(AutoSpeed, 0.5, 2.5);
        if (TextTheme is not ("bottom" or "center" or "glass")) TextTheme = "bottom";
        TextFontSize = Math.Clamp(TextFontSize, 22, 44);
        TextOpacity = Math.Clamp(TextOpacity, 0.6, 1.0);
        VolumeMaster = Math.Clamp(VolumeMaster, 0, 1);
        VolumeBgm = Math.Clamp(VolumeBgm, 0, 1);
        VolumeSe = Math.Clamp(VolumeSe, 0, 1);
        VolumeVoice = Math.Clamp(VolumeVoice, 0, 1);
        return this;
    }

    public static PlayerSettings Load(string directory)
    {
        try
        {
            var path = Path.Combine(directory, "settings.json");
            if (File.Exists(path))
            {
                var settings = JsonSerializer.Deserialize<PlayerSettings>(File.ReadAllText(path));
                if (settings != null) return settings.Normalized();
            }
        }
        catch { }
        return new PlayerSettings();
    }

    public void Save(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "settings.json"),
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

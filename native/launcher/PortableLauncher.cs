using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;

internal static class PortableLauncher
{
    private const string Version = "1.0.0";

    [STAThread]
    private static void Main()
    {
        try
        {
            var custom = Environment.GetEnvironmentVariable("ADVSTUDIO_HOME");
            var target = !string.IsNullOrWhiteSpace(custom)
                ? custom
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADVStudio");
            var marker = Path.Combine(target, ".payload-version");
            if (!File.Exists(marker) || File.ReadAllText(marker).Trim() != Version)
            {
                Directory.CreateDirectory(target);
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                {
                    if (stream == null) throw new InvalidOperationException("payload.zip 未嵌入");
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                    {
                        foreach (var entry in zip.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name)) continue;
                            var dest = Path.GetFullPath(Path.Combine(target, entry.FullName));
                            if (!dest.StartsWith(Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                                continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(dest));
                            entry.ExtractToFile(dest, true);
                        }
                    }
                }
                File.WriteAllText(marker, Version);
            }

            var exe = Path.Combine(target, "ADVStudio.exe");
            if (!File.Exists(exe)) throw new FileNotFoundException("ADVStudio.exe 不存在", exe);
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                WorkingDirectory = target,
            };
            psi.EnvironmentVariables["DOTNET_ROOT"] = target;
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            var log = Path.Combine(Path.GetTempPath(), "ADVStudio-launcher.log");
            File.WriteAllText(log, DateTime.Now + "\r\n" + ex);
        }
    }
}

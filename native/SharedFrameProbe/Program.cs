using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Dev probe: launch the Cubism renderer in shared-frame mode, capture one frame,
// and dump it as PNG so the WPF side can be validated without opening the Studio.
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
var renderer = args.Length > 0
    ? args[0]
    : Path.Combine(root, "third_party", "CubismSdkForNative", "Samples", "D3D11", "Demo", "build2", "bin", "Demo", "Release");

var mapName = "Local\\ADVProbe_" + Guid.NewGuid().ToString("N");
var psi = new ProcessStartInfo(Path.Combine(renderer, "Demo.exe"))
{
    WorkingDirectory = renderer,
    UseShellExecute = false,
};
psi.Environment["ADV_SHARED_FRAME"] = "1";
psi.Environment["ADV_SHARED_NAME"] = mapName;
psi.Environment["ADV_L2D_SIZE"] = args.Length > 2 ? args[2] : "960x960";
psi.Environment["ADV_L2D_BG"] = args.Length > 3 ? args[3] : "transparent";
if (args.Length > 1) psi.Environment["LIVE2D_MODEL"] = args[1];

using var process = Process.Start(psi)!;
Console.WriteLine($"pid={process.Id} map={mapName}");

MemoryMappedFile? file = null;
MemoryMappedViewAccessor? view = null;
for (var attempt = 0; attempt < 120 && view == null; attempt++)
{
    Thread.Sleep(250);
    if (process.HasExited) { Console.WriteLine($"renderer exited code={process.ExitCode}"); return 1; }
    try { file = MemoryMappedFile.OpenExisting(mapName); view = file.CreateViewAccessor(); }
    catch { }
}
if (view == null) { Console.WriteLine("shared memory not found"); process.Kill(); return 1; }
Console.WriteLine("mapped");

int width = 0, height = 0;
uint lastSeq = 0;
for (var attempt = 0; attempt < 240; attempt++)
{
    view.Read(0, out width);
    view.Read(4, out height);
    view.Read(8, out int seq);
    if (width > 0 && height > 0 && width <= 1920 && height <= 1080 && seq != 0 && seq != (int)lastSeq)
    {
        lastSeq = (uint)seq;
        break;
    }
    Thread.Sleep(250);
}
if (width <= 0 || height <= 0 || lastSeq == 0) { Console.WriteLine("no frame"); process.Kill(); return 1; }

// 最初のフレームはモデル初期化前なので、数秒待って描画が落ち着いてから撮る。
Console.WriteLine($"first frame at seq={lastSeq}, waiting 8s for model setup...");
Thread.Sleep(8000);
view.Read(0, out width);
view.Read(4, out height);
view.Read(8, out lastSeq);

view.Read(12, out int flags);
Console.WriteLine($"frame {width}x{height} seq={lastSeq} flags={flags}");

var bytes = new byte[width * height * 4];
view.ReadArray(16, bytes, 0, bytes.Length);

File.WriteAllBytes(Path.Combine(Environment.CurrentDirectory, "frame.bgra"), bytes);
File.WriteAllText(Path.Combine(Environment.CurrentDirectory, "frame.txt"), $"{width}x{height}");

var bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, bytes, width * 4);
var encoder = new PngBitmapEncoder();
encoder.Frames.Add(BitmapFrame.Create(bmp));
using (var stream = File.Create(Path.Combine(Environment.CurrentDirectory, "frame.png")))
    encoder.Save(stream);

var transparent = 0;
var opaque = 0;
for (var i = 3; i < bytes.Length; i += 4)
{
    if (bytes[i] < 8) transparent++;
    else if (bytes[i] > 247) opaque++;
}
Console.WriteLine($"alpha: transparent={transparent} opaque={opaque} total={width * height}");
Console.WriteLine("wrote frame.bgra frame.txt frame.png");

process.Kill(true);
return 0;

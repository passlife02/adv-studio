using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AdvStudio;

public enum Live2DPointerAction
{
    Move,
    Down,
    Up,
}

/// <summary>
/// 共享内存版 Live2D 渲染器：启动本地 Cubism 渲染器（画面在屏幕外），
/// 每帧把 BGRA 像素读进 WriteableBitmap，直接叠在 WPF 页面里。
/// 不依赖 SetParent / 覆盖窗口，所以裁剪、滚动、主题都能正常工作。
/// </summary>
public sealed class Live2DRenderer : IDisposable
{
    public const int DefaultSize = 800;
    private const int HeaderSize = 16;

    private const int WmMouseMove = 0x0200;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;

    private readonly Image _target;
    private readonly string _rendererDir;
    private readonly string _model;
    private readonly bool _transparent;
    private readonly int _size;
    private readonly string _mapName;
    private readonly DispatcherTimer _timer;
    private readonly DateTime _startedAt = DateTime.Now;

    private Process? _process;
    private IntPtr _hwnd;
    private MemoryMappedFile? _file;
    private MemoryMappedViewAccessor? _view;
    private WriteableBitmap? _bitmap;
    private byte[] _buffer = Array.Empty<byte>();
    private int _lastSeq;
    private int _frameWidth;
    private int _frameHeight;
    private long _frameCount;
    private DateTime _fpsStamp = DateTime.Now;
    private double _fps;
    private bool _contentSeen;
    private bool _disposed;
    private bool _timeoutReported;

    public Live2DRenderer(string rendererDir, Image target, string model, bool transparent, int size = DefaultSize)
    {
        _rendererDir = rendererDir;
        _target = target;
        _model = model ?? "";
        _transparent = transparent;
        _size = Math.Clamp(size, 256, 1920);
        _mapName = "Local\\ADVStudio.Live2D." + Guid.NewGuid().ToString("N");
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _timer.Tick += (_, _) => Tick();
    }

    public event Action<string>? StatusChanged;
    public event Action? FirstFrame;

    public string Model => _model;
    public bool Transparent => _transparent;
    public int FrameWidth => _frameWidth;
    public int FrameHeight => _frameHeight;
    public double Fps => _fps;
    public bool Running => _process is { HasExited: false };
    public WriteableBitmap? Bitmap => _bitmap;

    public static string ResolveRendererDir() => Path.Combine(AppState.Store.Root, "third_party",
        "CubismSdkForNative", "Samples", "D3D11", "Demo", "build2", "bin", "Demo", "Release");

    public static List<string> ListModels(string rendererDir)
    {
        var list = new List<string>();
        var resources = Path.Combine(rendererDir, "Resources");
        if (!Directory.Exists(resources)) return list;
        foreach (var dir in Directory.GetDirectories(resources).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(dir);
            if (File.Exists(Path.Combine(dir, name + ".model3.json"))) list.Add(name);
        }
        return list;
    }

    public bool Start()
    {
        var exe = Path.Combine(_rendererDir, "Demo.exe");
        if (!File.Exists(exe))
        {
            StatusChanged?.Invoke("未找到本地渲染器。请先运行 native\\build-live2d.ps1。");
            return false;
        }

        KillStaleRenderers(exe);

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = _rendererDir,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.Environment["ADV_SHARED_FRAME"] = "1";
            psi.Environment["ADV_SHARED_NAME"] = _mapName;
            psi.Environment["ADV_L2D_SIZE"] = $"{_size}x{_size}";
            psi.Environment["ADV_L2D_BG"] = _transparent ? "transparent" : "scene";
            psi.Environment["ADV_L2D_FPS"] = "30";
            if (!string.IsNullOrWhiteSpace(_model)) psi.Environment["LIVE2D_MODEL"] = _model;
            _process = Process.Start(psi);
        }
        catch (Exception ex)
        {
            StatusChanged?.Invoke("启动失败：" + ex.Message);
            return false;
        }

        _timer.Start();
        StatusChanged?.Invoke("正在启动 Cubism 渲染器…首次需要编译 shader，约 10–20 秒。");
        return true;
    }

    private static void KillStaleRenderers(string exe)
    {
        foreach (var process in Process.GetProcessesByName("Demo"))
        {
            try
            {
                var fileName = process.MainModule?.FileName;
                if (string.Equals(fileName, exe, StringComparison.OrdinalIgnoreCase))
                {
                    process.Kill(true);
                    process.WaitForExit(800);
                }
            }
            catch { }
        }
    }

    /// <summary>应用退出时清掉屏幕外的渲染器，避免留下孤儿进程。</summary>
    public static void KillAllRenderers()
    {
        KillStaleRenderers(Path.Combine(ResolveRendererDir(), "Demo.exe"));
    }

    private void Tick()
    {
        if (_disposed) return;
        if (_process == null)
        {
            _timer.Stop();
            return;
        }

        if (_process.HasExited)
        {
            _timer.Stop();
            StatusChanged?.Invoke("渲染器已退出（退出码 " + _process.ExitCode + "）。请查看 build2\\bin\\Demo\\Release\\live2d.log。");
            return;
        }

        if (_hwnd == IntPtr.Zero) _hwnd = FindRendererWindow(_process.Id);

        if (_view == null && !OpenSharedFrame())
        {
            var wait = (DateTime.Now - _startedAt).TotalSeconds;
            if (wait > 45 && !_timeoutReported)
            {
                _timeoutReported = true;
                StatusChanged?.Invoke("等待共享帧超时。请确认 Demo.exe 是带 ADV_SHARED_FRAME 支持的新版本。");
            }
            return;
        }

        ReadFrame();
    }

    private bool OpenSharedFrame()
    {
        try
        {
            _file = MemoryMappedFile.OpenExisting(_mapName);
            _view = _file.CreateViewAccessor();
            return true;
        }
        catch
        {
            _view?.Dispose();
            _file?.Dispose();
            _view = null;
            _file = null;
            return false;
        }
    }

    private void ReadFrame()
    {
        if (_view == null) return;
        try
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                _view.Read(0, out int width);
                _view.Read(4, out int height);
                _view.Read(8, out int seq);
                if (width <= 0 || height <= 0 || width > 1920 || height > 1080) return;
                if (seq == 0 || seq == _lastSeq)
                {
                    return;
                }

                var length = width * height * 4;
                if (_buffer.Length != length) _buffer = new byte[length];
                _view.ReadArray(HeaderSize, _buffer, 0, length);

                // 写入方先写像素再写 seq；拷贝期间 seq 变了就立刻重读，不显示撕裂帧。
                _view.Read(8, out int verify);
                if (verify != seq) continue;

                if (_bitmap == null || _frameWidth != width || _frameHeight != height)
                {
                    _frameWidth = width;
                    _frameHeight = height;
                    _bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
                    _target.Source = _bitmap;
                    _target.Visibility = Visibility.Visible;
                }

                _bitmap.WritePixels(new Int32Rect(0, 0, width, height), _buffer, width * 4, 0);
                _lastSeq = seq;

                _frameCount++;
                var elapsed = (DateTime.Now - _fpsStamp).TotalSeconds;
                if (elapsed >= 1)
                {
                    _fps = _frameCount / elapsed;
                    _frameCount = 0;
                    _fpsStamp = DateTime.Now;
                }

                if (!_contentSeen && HasVisiblePixels())
                {
                    _contentSeen = true;
                    FirstFrame?.Invoke();
                    StatusChanged?.Invoke($"渲染中 · {width}×{height} · {_fps:0} fps");
                }
                return;
            }
        }
        catch
        {
            _view?.Dispose();
            _view = null;
            _file?.Dispose();
            _file = null;
        }
    }

    private bool HasVisiblePixels()
    {
        var count = _buffer.Length / 4;
        var step = Math.Max(1, count / 4096);
        for (var i = 3; i < _buffer.Length; i += 4 * step)
        {
            if (_buffer[i] > 8) return true;
        }
        return false;
    }

    public void SendExpression()
    {
        if (_hwnd == IntPtr.Zero) _hwnd = FindRendererWindow(_process?.Id ?? 0);
        if (_hwnd != IntPtr.Zero) PostMessage(_hwnd, 0x8000 + 100, IntPtr.Zero, IntPtr.Zero);
    }

    public void SendMotion()
    {
        if (_hwnd == IntPtr.Zero) _hwnd = FindRendererWindow(_process?.Id ?? 0);
        if (_hwnd != IntPtr.Zero) PostMessage(_hwnd, 0x8000 + 101, IntPtr.Zero, IntPtr.Zero);
    }

    public void PostPointer(Point local, Size viewSize, Live2DPointerAction action)
    {
        if (_hwnd == IntPtr.Zero || _frameWidth <= 0 || viewSize.Width <= 0 || viewSize.Height <= 0) return;
        var x = (int)Math.Clamp(local.X / viewSize.Width * _frameWidth, 0, _frameWidth - 1);
        var y = (int)Math.Clamp(local.Y / viewSize.Height * _frameHeight, 0, _frameHeight - 1);
        var message = action switch
        {
            Live2DPointerAction.Down => WmLButtonDown,
            Live2DPointerAction.Up => WmLButtonUp,
            _ => WmMouseMove,
        };
        var lParam = (IntPtr)((y << 16) | (x & 0xFFFF));
        PostMessage(_hwnd, message, IntPtr.Zero, lParam);
    }

    public void Stop()
    {
        _timer.Stop();
        try { if (_process is { HasExited: false }) _process.Kill(true); } catch { }
        _process?.Dispose();
        _process = null;
        _hwnd = IntPtr.Zero;
        _view?.Dispose();
        _view = null;
        _file?.Dispose();
        _file = null;
        _lastSeq = 0;
        _contentSeen = false;
        _fps = 0;
        _frameCount = 0;
        _bitmap = null;
        if (_target != null) _target.Source = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
    }

    private static IntPtr FindRendererWindow(int pid)
    {
        if (pid <= 0) return IntPtr.Zero;
        var found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            GetWindowThreadProcessId(hwnd, out var windowPid);
            if (windowPid != pid) return true;
            var builder = new StringBuilder(256);
            GetClassName(hwnd, builder, builder.Capacity);
            if (builder.ToString().Contains("Cubism", StringComparison.OrdinalIgnoreCase))
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);
}

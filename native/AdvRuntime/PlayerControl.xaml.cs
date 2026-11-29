using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ellipse = System.Windows.Shapes.Ellipse;
using AdvCore;
using AdvCondition = AdvCore.Condition;

namespace AdvRuntime;

public partial class PlayerControl : UserControl
{
    private static readonly SoundPlayer? UiClick = LoadUiClick();

    private static SoundPlayer? LoadUiClick()
    {
        try
        {
            var stream = Application.GetResourceStream(
                new Uri("pack://application:,,,/AdvRuntime;component/ui-click.wav"))?.Stream;
            return stream == null ? null : new SoundPlayer(stream);
        }
        catch
        {
            return null;
        }
    }
    private GameData? _data;
    private string _assetsRoot = "";
    private int _ip;
    private readonly Dictionary<string, object?> _flags = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Image> _sprites = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _spritePositions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (double Width, double Height)> _spriteSizes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Ellipse> _spriteShadows = new(StringComparer.OrdinalIgnoreCase);
    private string? _speaker;
    private string? _lastHistoryStamp;
    private bool _panelAutoSuspended;
    private readonly Image[] _bgLayers = new Image[2];
    private int _bgFront;
    private string? _currentBg;
    private string? _currentCg;
    private bool _typing;
    private string _typingText = "";
    private List<TextSegment> _typingSegments = new();
    private int _typeGeneration;
    private bool _fastForward;
    private TaskCompletionSource<bool>? _typingWait;
    private Run? _currentRun;
    private string _currentRunKey = "";
    private readonly Dictionary<string, Brush> _brushCache = new();
    private static readonly Dictionary<string, Color> NameColors = new()
    {
        ["日向"] = Color.FromRgb(0xFF, 0xCF, 0x87),
        ["悠真"] = Color.FromRgb(0xA8, 0xC7, 0xFA),
        ["凛"] = Color.FromRgb(0xC7, 0xA8, 0xFF),
        ["萧衍"] = Color.FromRgb(0x7E, 0xAA, 0xB4),
        ["林洛诗"] = Color.FromRgb(0xA9, 0x97, 0xD0),
        ["南宫子玉"] = Color.FromRgb(0xD9, 0xA4, 0x5E),
        ["南宫轩"] = Color.FromRgb(0xC4, 0x7B, 0x9E),
        ["沈重"] = Color.FromRgb(0x7F, 0xB0, 0x8E),
        ["沈相"] = Color.FromRgb(0x90, 0x90, 0xA8),
        ["南宫剑"] = Color.FromRgb(0xC0, 0x70, 0x70),
        ["萧云山"] = Color.FromRgb(0x7F, 0xAE, 0xB8),
        ["李德全"] = Color.FromRgb(0xB0, 0x9A, 0x7A),
        ["柳三娘"] = Color.FromRgb(0xC9, 0xA4, 0x68),
        ["苏晚"] = Color.FromRgb(0x83, 0x9B, 0xB0),
    };
    private static readonly Color[] NamePalette =
    {
        Color.FromRgb(0xFF, 0xCF, 0x87),
        Color.FromRgb(0xA8, 0xC7, 0xFA),
        Color.FromRgb(0xC7, 0xA8, 0xFF),
        Color.FromRgb(0x8F, 0xE3, 0xC0),
        Color.FromRgb(0xFF, 0xA8, 0xC0),
        Color.FromRgb(0xFF, 0xE0, 0x8A),
        Color.FromRgb(0x9A, 0xD9, 0xFF),
        Color.FromRgb(0xFF, 0xB3, 0x8A),
    };
    private TaskCompletionSource<bool>? _advance;
    private bool _running;
    private MediaPlayer? _bgm;
    private string? _bgmSrc;
    private double _bgmVol;
    private bool _bgmLoop;
    private MediaPlayer? _voicePlayer;
    private bool _voiceAutoBlock;
    private string? _voiceSrc;
    private readonly List<MediaPlayer> _sfx = new();
    private readonly List<string> _history = new();
    private readonly Dictionary<string, SpriteAnimation> _animations = new();
    private readonly Dictionary<string, object?> _persistentFlags = new();
    private sealed class SpriteAnimation
    {
        public required Image Image;
        public required List<BitmapImage> Frames;
        public required DispatcherTimer Timer;
        public int Index;
    }
    private bool _auto;
    private DispatcherTimer? _autoTimer;
    private int _currentNode;
    private PlayerSettings _settings = new();
    private PlayerStats _stats = new();
    private static readonly (string Id, string Name, string Description, string Icon)[] Achievements =
    {
        ("first_line", "初读", "读完第一句台词", "📖"),
        ("first_choice", "抉择", "做出第一次选择", "🔀"),
        ("chapter_select", "章节旅人", "从章节选择开始一次游戏", "🧭"),
        ("gallery_half", "鉴赏入门", "解锁一半背景、立绘和 CG", "🖼"),
        ("gallery_all", "全收集", "解锁全部背景、立绘和 CG", "🏆"),
        ("ending_once", "第一次通关", "看到一次 END", "✅"),
        ("multi_ending", "多结局", "看到两个不同结局", "🌿"),
        ("all_endings", "全结局", "看到剧本里的所有结局", "🌟"),
        ("ng_plus", "轮回", "进入二周目", "🔁"),
        ("quick_save", "手快的读者", "使用一次快速存档", "⚡"),
        ("rollback", "回到过去", "使用一次回退", "↶"),
    };
    private readonly HashSet<int> _readNodes = new();
    private readonly HashSet<string> _gallerySeen = new(StringComparer.OrdinalIgnoreCase);
    private List<string> _galleryViewItems = new();
    private int _galleryViewIndex;
    private bool _galleryViewOpen;
    private bool _galleryFullOpen;
    private readonly List<string> _historyVoices = new();
    private readonly HashSet<string> _seenCharacters = new(StringComparer.OrdinalIgnoreCase);
    private string? _lastSeenCharacter;
    private static readonly Dictionary<string, (string Role, string Intro, string Bust)> CharacterProfiles = new()
    {
        ["萧衍"] = ("剑峰少主 · 五年乞丐", "他背着二十年前的旧雪回到淮安。没人知道，他等这一天已经很久。", "xiaoyan_true"),
        ["林洛诗"] = ("青锋剑客 · 沈无忧", "她替一个死人活了五年，也替自己找一条能走下去的路。", "linshishi"),
        ["南宫子玉"] = ("大周女帝", "她坐在龙椅上，把整座江山当成一盘棋。", "nangongziyu"),
        ["南宫轩"] = ("北境郡王 · 黑陵卫统领", "他替女帝执刀，也替自己留了一条退路。", "nangongxuan"),
        ["沈重"] = ("相府长子 · 黑陵卫", "他在父亲与旧友之间，始终没有选边。", "shenzhong"),
        ["沈相"] = ("大周丞相", "百官之首，知道太多旧事，也活得太久。", "shenxiang"),
        ["南宫剑"] = ("剑峰旧部", "二十年前守山的人，二十年后仍在等一个答案。", "nangongjian"),
        ["萧云山"] = ("剑峰前掌门", "剑峰旧雪里，最后一点没有熄灭的火。", "xiaoyunshan"),
        ["李德全"] = ("内廷女官", "她低着头说话，却把每个人的脚步都记在心里。", "lidequan"),
        ["柳三娘"] = ("福来客栈掌柜", "见人说人话，见鬼也敢递一盏灯。", "liusanniang"),
        ["苏晚"] = ("淮安捕头", "她带着一张画像查案，也带着自己的旧账。", "suwan"),
    };

    private bool _readDirty;
    private int _readAdded;
    private bool _skip;
    private bool _skipHeld;
    private bool _autoHeld;
    private bool _autoBeforeHold;
    private int _currentAct = -1;
    private string? _endingName;
    private readonly List<RollbackSnapshot> _rollback = new();
    private int _runGeneration;
    private bool _suppressSnapshot;
    private bool _inChoice;
    private TaskCompletionSource<bool>? _choiceTcs;
    private int _autosaveSays;
    private DispatcherTimer? _toastTimer;
    private readonly Queue<(string Name, string Description, string Icon)> _achievementPopups = new();
    private DispatcherTimer? _achievementPopupTimer;
    private bool _achievementPopupShowing;
    [DllImport("user32.dll")]
    private static extern bool MessageBeep(uint uType);
    private const uint MB_ICONASTERISK = 0x00000040;
    private DispatcherTimer? _hudTimer;
    private DispatcherTimer? _titleSnowTimer;
    private readonly List<(Ellipse Shape, double Speed, double Drift, double Phase)> _titleSnowFlakes = new();
    private readonly Random _titleRandom = new();
    private MediaPlayer? _titleBgm;
    private DispatcherTimer? _titleBgmFadeTimer;
    private bool _titleBgmMuted;
    private bool _hudHidden;

    public string SaveDir { get; set; } = Path.Combine(AppContext.BaseDirectory, "saves");

    public event Action? ExitRequested;

    public PlayerControl()
    {
        InitializeComponent();
        for (var i = 0; i < 2; i++)
        {
            var image = new Image
            {
                Stretch = Stretch.UniformToFill,
                Opacity = 0,
                Width = 1920,
                Height = 1080,
            };
            _bgLayers[i] = image;
            BgLayer.Children.Add(image);
        }
        Focusable = true;
        KeyDown += OnKeyDown;
        KeyUp += OnKeyUp;
        AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
            new RoutedEventHandler((_, _) =>
            {
                try { UiClick?.Play(); } catch { }
            }), true);
        PanelScroll.PreviewMouseWheel += (_, e) =>
        {
            if (PanelScroll.ScrollableHeight <= 0) return;
            var target = Math.Clamp(PanelScroll.VerticalOffset - e.Delta * 0.75, 0, PanelScroll.ScrollableHeight);
            PanelScroll.ScrollToVerticalOffset(target);
            e.Handled = true;
        };
        MouseWheel += OnMouseWheel;
        MouseMove += OnMouseMove;
        Loaded += (_, _) => Focus();
        Unloaded += (_, _) => FlushState();
    }

    public bool IsRunning => _running;

    public void Load(GameData data, string assetsRoot, string? saveDir = null, bool autoStart = false)
    {
        _data = data;
        _assetsRoot = assetsRoot;
        if (!string.IsNullOrWhiteSpace(saveDir)) SaveDir = saveDir;
        _settings = PlayerSettings.Load(SaveDir);
        ApplyTextTheme();
        LoadReads();
        LoadGallery();
        _stats = PlayerStats.Load(SaveDir);
        _persistentFlags.Clear();
        try
        {
            var ngPath = Path.Combine(SaveDir, "ng_flags.json");
            if (File.Exists(ngPath))
            {
                var saved = JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllText(ngPath));
                if (saved != null) foreach (var (key, value) in saved) _persistentFlags[key] = value;
            }
        }
        catch { }
        TitleText.Text = data.Meta.Title;
        LoadTitleArt();
        ResetScene();
        TitleScreen.Visibility = Visibility.Visible;
        EndScreen.Visibility = Visibility.Collapsed;
        _running = false;
        _hudHidden = false;
        _hudTimer?.Stop();
        Mouse.OverrideCursor = null;
        UpdateTitleButtons();
        if (autoStart) StartGame();
    }

    private void MarkCharacterSeen(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || !CharacterProfiles.ContainsKey(name)) return;
        _seenCharacters.Add(name);
        _lastSeenCharacter = name;
    }

    private void LoadTitleArt()
    {
        try
        {
            if (File.Exists(Path.Combine(_assetsRoot, "ui", "title_bg.png")))
                TitleBackdrop.Source = LoadImage("ui/title_bg.png");
            if (File.Exists(Path.Combine(_assetsRoot, "ui", "title_char.png")))
                TitleCharacter.Source = LoadImage("ui/title_char.png");
        }
        catch { }
        StartTitleCharacterMotion();
        StartTitleSnow();
        PlayTitleBgm();
    }

    private void StartTitleCharacterMotion()
    {
        if (TitleCharacter == null) return;
        var duration = TimeSpan.FromSeconds(6.4);
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        TitleCharacterScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1, 1.004, duration) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        TitleCharacterScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(1, 1.006, duration) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        TitleCharacterSkew.BeginAnimation(SkewTransform.AngleXProperty,
            new DoubleAnimation(-0.22, 0.22, TimeSpan.FromSeconds(5.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        TitleCharacterMove.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-3, 3, TimeSpan.FromSeconds(5.8)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
    }

    private void StopTitleCharacterMotion()
    {
        if (TitleCharacterScale == null) return;
        TitleCharacterScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        TitleCharacterScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        TitleCharacterSkew.BeginAnimation(SkewTransform.AngleXProperty, null);
        TitleCharacterMove.BeginAnimation(TranslateTransform.XProperty, null);
    }

    private void PlayTitleBgm()
    {
        if (_titleBgm != null || _titleBgmMuted) return;
        var path = Path.Combine(_assetsRoot, "ui", "title_theme.mp3");
        if (!File.Exists(path)) return;
        try
        {
            var player = new MediaPlayer();
            player.Open(new Uri(path));
            player.MediaFailed += (_, _) => { };
            player.MediaEnded += (_, _) =>
            {
                player.Position = TimeSpan.Zero;
                player.Play();
            };
            player.Play();
            _titleBgm = player;
            var target = Math.Clamp(_settings.VolumeMaster * _settings.VolumeBgm * 0.52, 0, 1);
            player.Volume = 0;
            var started = DateTime.UtcNow;
            _titleBgmFadeTimer?.Stop();
            _titleBgmFadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _titleBgmFadeTimer.Tick += (_, _) =>
            {
                var progress = Math.Clamp((DateTime.UtcNow - started).TotalMilliseconds / 1600.0, 0, 1);
                player.Volume = target * progress;
                if (progress >= 1)
                {
                    _titleBgmFadeTimer?.Stop();
                    _titleBgmFadeTimer = null;
                }
            };
            _titleBgmFadeTimer.Start();
        }
        catch { }
    }

    private void StopTitleBgm()
    {
        _titleBgmFadeTimer?.Stop();
        _titleBgmFadeTimer = null;
        if (_titleBgm == null) return;
        try { _titleBgm.Stop(); _titleBgm.Close(); } catch { }
        _titleBgm = null;
    }

    private void TitleAudioButton_Click(object sender, RoutedEventArgs e)
    {
        _titleBgmMuted = !_titleBgmMuted;
        TitleAudioButton.Content = _titleBgmMuted ? "♪̸" : "♪";
        TitleAudioButton.ToolTip = _titleBgmMuted ? "播放主界面音乐" : "关闭主界面音乐";
        if (_titleBgmMuted)
        {
            if (_titleBgm != null) _titleBgm.Volume = 0;
        }
        else
        {
            if (_titleBgm == null) PlayTitleBgm();
            else _titleBgm.Volume = Math.Clamp(_settings.VolumeMaster * _settings.VolumeBgm * 0.52, 0, 1);
        }
    }

    private void StartTitleSnow()
    {
        if (TitleSnow == null) return;
        _titleSnowTimer?.Stop();
        TitleSnow.Children.Clear();
        _titleSnowFlakes.Clear();
        for (var i = 0; i < 68; i++)
        {
            var size = 1.2 + _titleRandom.NextDouble() * 2.8;
            var shape = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = Brushes.White,
                Opacity = 0.18 + _titleRandom.NextDouble() * 0.55,
                IsHitTestVisible = false,
            };
            Canvas.SetLeft(shape, _titleRandom.NextDouble() * 1920);
            Canvas.SetTop(shape, _titleRandom.NextDouble() * 1080);
            TitleSnow.Children.Add(shape);
            _titleSnowFlakes.Add((shape, 0.5 + _titleRandom.NextDouble() * 1.8,
                0.15 + _titleRandom.NextDouble() * 0.4, _titleRandom.NextDouble() * 6.28));
        }
        _titleSnowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _titleSnowTimer.Tick += (_, _) =>
        {
            foreach (var flake in _titleSnowFlakes)
            {
                var top = Canvas.GetTop(flake.Shape) + flake.Speed;
                var left = Canvas.GetLeft(flake.Shape) + Math.Sin(flake.Phase) * flake.Drift;
                if (top > 1082)
                {
                    top = -4;
                    left = _titleRandom.NextDouble() * 1920;
                }
                if (left < -4) left = 1924;
                if (left > 1924) left = -4;
                Canvas.SetTop(flake.Shape, top);
                Canvas.SetLeft(flake.Shape, left);
            }
            for (var index = 0; index < _titleSnowFlakes.Count; index++)
            {
                var flake = _titleSnowFlakes[index];
                _titleSnowFlakes[index] = (flake.Shape, flake.Speed, flake.Drift, flake.Phase + 0.025);
            }
        };
        _titleSnowTimer.Start();
    }

    private void StopTitleSnow()
    {
        _titleSnowTimer?.Stop();
        _titleSnowTimer = null;
    }

    public void StartGame()
    {
        if (_data == null) return;
        StopTitleSnow();
        StopTitleCharacterMotion();
        StopTitleBgm();
        ResetScene();
        TitleScreen.Visibility = Visibility.Collapsed;
        EndScreen.Visibility = Visibility.Collapsed;
        Hud.Visibility = Visibility.Visible;
        Hud.Opacity = 1;
        _hudHidden = false;
        Mouse.OverrideCursor = null;
        ResetHudIdle();
        _currentAct = -1;
        _ip = _data.Labels.TryGetValue("start", out var start) ? start : 0;
        _ = RunAsync();
    }

    public int CurrentNode => _ip;
    public int CurrentLine => _data != null && _ip >= 0 && _ip < _data.Nodes.Count ? _data.Nodes[_ip].Line : 0;
    public string CurrentScene
    {
        get
        {
            if (_data == null) return "";
            var label = _data.Labels
                .Where(pair => pair.Value <= _ip)
                .OrderByDescending(pair => pair.Value)
                .FirstOrDefault();
            return label.Key ?? "";
        }
    }
    public string DebugFlags
    {
        get
        {
            if (_flags.Count == 0) return "（无变量）";
            return string.Join(" · ", _flags.Select(pair => $"{pair.Key}={pair.Value}"));
        }
    }

    private string HistoryStamp()
    {
        if (_data == null) return "";
        var scene = _data.Labels
            .Where(pair => pair.Value <= _ip && !pair.Key.StartsWith("choice_", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(pair => pair.Value)
            .Select(pair => pair.Key)
            .FirstOrDefault() ?? "";
        var act = _currentAct >= 0 && _currentAct < _data.Meta.Acts.Count
            ? _data.Meta.Acts[_currentAct].Name
            : "";
        if (act.Length > 0 && scene.Length > 0) return $"{act} · #{scene}";
        return act.Length > 0 ? act : scene;
    }

    /// <summary>调试用：直接设置一个变量，方便预览时测试条件分支。</summary>
    public void SetDebugVariable(string name, string raw)
    {
        name = name.Trim();
        if (name.Length == 0) return;
        raw = raw.Trim();
        if (int.TryParse(raw, out var intValue)) _flags[name] = intValue;
        else if (bool.TryParse(raw, out var boolValue)) _flags[name] = boolValue;
        else if (double.TryParse(raw, out var doubleValue))
            _flags[name] = doubleValue;
        else _flags[name] = raw;
    }

    /// <summary>从某一幕的起点开始（标题界面的章节选择）。</summary>
    public void StartAt(int node)
    {
        if (_data == null) return;
        StopTitleSnow();
        StopTitleCharacterMotion();
        StopTitleBgm();
        ResetScene();
        TitleScreen.Visibility = Visibility.Collapsed;
        EndScreen.Visibility = Visibility.Collapsed;
        Hud.Visibility = Visibility.Visible;
        Hud.Opacity = 1;
        _hudHidden = false;
        Mouse.OverrideCursor = null;
        ResetHudIdle();
        _currentAct = -1;
        _ip = Math.Clamp(node, 0, Math.Max(0, _data.Nodes.Count - 1));
        _stats.ChapterStarts++;
        CheckAchievements();
        _ = RunAsync();
    }

    private void ResetScene()
    {
        _running = false;
        _typing = false;
        _advance?.TrySetResult(true);
        _advance = null;
        _choiceTcs?.TrySetResult(true);
        _choiceTcs = null;
        _inChoice = false;
        _galleryFullOpen = false;
        GalleryFull.Visibility = Visibility.Collapsed;
        _rollback.Clear();
        _suppressSnapshot = false;
        _runGeneration++;
        _typeGeneration++;
        _typingWait = null;
        _fastForward = false;
        _autoTimer?.Stop();
        _hudTimer?.Stop();
        _hudTimer = null;
        _hudHidden = false;
        Mouse.OverrideCursor = null;
        Hud.BeginAnimation(OpacityProperty, null);
        Hud.Opacity = 1;
        _auto = false;
        _autoHeld = false;
        _panelAutoSuspended = false;
        _history.Clear();
        _historyVoices.Clear();
        _lastHistoryStamp = null;
        _seenCharacters.Clear();
        _lastSeenCharacter = null;
        _skip = false;
        _skipHeld = false;
        _currentAct = -1;
        _endingName = null;
        _autosaveSays = 0;
        _voiceSrc = null;
        _toastTimer?.Stop();
        Toast.Visibility = Visibility.Collapsed;
        ActCard.Visibility = Visibility.Collapsed;
        ActBadge.Visibility = Visibility.Collapsed;
        ActLabel.Text = "";
        if (SkipButton != null) UpdateSkipButton();
        foreach (var animation in _animations.Values) animation.Timer.Stop();
        _animations.Clear();
        StopVoice();
        AutoButton.Content = "自动";
        Hud.Visibility = Visibility.Collapsed;
        PanelOverlay.Visibility = Visibility.Collapsed;
        _flags.Clear();
        _sprites.Clear();
        _spritePositions.Clear();
        _spriteSizes.Clear();
        _spriteShadows.Clear();
        _speaker = null;
        SpriteLayer.Children.Clear();
        ShadowLayer.Children.Clear();
        ChoicePanel.Children.Clear();
        ChoicePanel.Visibility = Visibility.Collapsed;
        DialogBox.Visibility = Visibility.Collapsed;
        DialogText.Text = "";
        _currentBg = null;
        CgLayer.BeginAnimation(OpacityProperty, null);
        CgLayer.Visibility = Visibility.Collapsed;
        CgLayer.Opacity = 0;
        CgImage.Source = null;
        _currentCg = null;
        foreach (var bg in _bgLayers)
        {
            bg.BeginAnimation(OpacityProperty, null);
            bg.Opacity = 0;
            bg.Source = null;
        }
        ResetCamera();
        WorldLayer.BeginAnimation(OpacityProperty, null);
        WorldLayer.Opacity = 1;
        BgLayer.BeginAnimation(OpacityProperty, null);
        BgLayer.Opacity = 1;
        StopBgm();
    }

    private async Task RunAsync()
    {
        if (_data == null) return;
        _running = true;
        ResetHudIdle();
        var generation = ++_runGeneration;
        try
        {
            while (_running && generation == _runGeneration && _ip >= 0 && _ip < _data.Nodes.Count)
            {
                await MaybeShowActAsync();
                if (!_running || generation != _runGeneration) break;
                _currentNode = _ip;
                var node = _data.Nodes[_ip++];
                switch (node.T)
                {
                    case "say":
                        await SayAsync(node.Who ?? "", node.Text ?? "");
                        break;
                    case "bg":
                        if (node.Src != null) SetBackground(node.Src, node.Fade);
                        break;
                    case "cg":
                        if (node.Src != null) ShowCg(node.Src, node.Fade);
                        break;
                    case "cgoff":
                        HideCg(node.Fade);
                        break;
                    case "show":
                        await ShowSpriteAsync(node);
                        break;
                    case "hide":
                        HideSprite(node);
                        break;
                    case "move":
                        MoveSprite(node);
                        break;
                    case "camera":
                        ApplyCamera(node);
                        break;
                    case "alpha":
                        ApplyAlpha(node);
                        break;
                    case "bgm":
                        if (node.Src != null) PlayBgm(node.Src, node.Vol, node.Loop, node.Fade);
                        break;
                    case "se":
                        if (node.Src != null) PlaySe(node.Src, node.Vol);
                        break;
                    case "voice":
                        _voiceSrc = node.Src;
                        break;
                    case "stopbgm":
                        StopBgm();
                        break;
                    case "wait":
                        await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, node.Sec)));
                        break;
                    case "pause":
                        await WaitClickAsync();
                        break;
                    case "choice":
                        await ChoiceAsync(node);
                        break;
                    case "jump":
                        _ip = node.Target;
                        break;
                    case "if":
                        if (node.Cond != null && !Evaluate(node.Cond)) _ip = node.Target;
                        break;
                    case "set":
                        ApplySet(node);
                        break;
                    case "flash":
                        DoFlash(node.Sec);
                        break;
                    case "fade":
                        DoFade(node.Sec);
                        break;
                    case "shake":
                        DoShake(node.Sec, node.Vol);
                        break;
                    case "end":
                        _endingName = node.Id;
                        EndGame();
                        return;
                }
            }
            if (_running && generation == _runGeneration) EndGame();
        }
        catch (Exception ex)
        {
            if (generation != _runGeneration) return;
            DialogBox.Visibility = Visibility.Visible;
            NameText.Text = "运行错误";
            DialogText.Text = ex.Message;
            _typing = false;
        }
    }

    private int ActIndexFor(int node)
    {
        if (_data == null) return -1;
        var index = -1;
        for (var i = 0; i < _data.Meta.Acts.Count; i++)
            if (_data.Meta.Acts[i].Node <= node) index = i;
        return index;
    }

    private async Task MaybeShowActAsync()
    {
        if (_data == null || _data.Meta.Acts.Count == 0) return;
        var index = ActIndexFor(_ip);
        if (index < 0 || index == _currentAct) return;
        _currentAct = index;
        var act = _data.Meta.Acts[index];
        ActLabel.Text = act.Name;
        if (!_hudHidden) ActBadge.Visibility = Visibility.Visible;
        await ShowActCardAsync(act, index);
    }

    private async Task ShowActCardAsync(GameAct act, int index)
    {
        ActNumber.Text = _data == null ? "" : $"第 {index + 1} 幕 / 共 {_data.Meta.Acts.Count} 幕";
        ActTitle.Text = act.Name;
        ActCard.Visibility = Visibility.Visible;
        ActCard.Opacity = 0;
        var fast = ShouldSkip;
        var fadeIn = TimeSpan.FromSeconds(fast ? 0.12 : 0.5);
        var hold = TimeSpan.FromMilliseconds(fast ? 250 : 1500);
        var fadeOut = TimeSpan.FromSeconds(fast ? 0.15 : 0.5);
        ActCard.BeginAnimation(OpacityProperty, new DoubleAnimation(1, fadeIn));
        await Task.Delay(fadeIn + hold);
        if (!_running)
        {
            ActCard.Visibility = Visibility.Collapsed;
            return;
        }
        ActCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, fadeOut));
        await Task.Delay(fadeOut);
        ActCard.Visibility = Visibility.Collapsed;
    }

    private async Task SayAsync(string who, string text)
    {
        if (!_suppressSnapshot) PushSnapshot();
        _suppressSnapshot = false;
        _autosaveSays++;
        if (_autosaveSays % 8 == 0) AutoSave();
        var wasRead = _readNodes.Contains(_currentNode);
        if (_readNodes.Add(_currentNode))
        {
            _readDirty = true;
            if (++_readAdded >= 12) SaveReads();
        }
        CheckAchievements();

        var skipAllowed = ShouldSkip && (_settings.SkipUnread || wasRead);
        if (ShouldSkip && !skipAllowed)
        {
            // 参考 Ren'Py 的 skip_unseen=False：跳过只读文本，遇到未读就停下。
            _skip = false;
            _skipHeld = false;
            UpdateSkipButton();
        }

        var segments = TextTags.Parse(text);
        var plain = string.Concat(segments.Select(s => s.Text));
        var stamp = HistoryStamp();
        if (stamp.Length > 0 && !string.Equals(_lastHistoryStamp, stamp, StringComparison.Ordinal))
        {
            _lastHistoryStamp = stamp;
            _history.Add("◆ " + stamp);
            _historyVoices.Add("");
        }
        _history.Add(string.IsNullOrWhiteSpace(who) ? plain : $"{who}：{plain}");
        _historyVoices.Add(_voiceSrc ?? "");
        while (_history.Count > 300)
        {
            _history.RemoveAt(0);
            if (_historyVoices.Count > 0) _historyVoices.RemoveAt(0);
        }
        while (_historyVoices.Count < _history.Count) _historyVoices.Add("");

        StopVoice();
        if (_voiceSrc != null)
        {
            if (!skipAllowed) PlayVoice(_voiceSrc, true);
            _voiceSrc = null;
        }

        DialogBox.Visibility = Visibility.Visible;
        NameText.Text = who;
        NameText.Foreground = NameBrush(who);
        NameText.Visibility = string.IsNullOrWhiteSpace(who) ? Visibility.Collapsed : Visibility.Visible;
        if (!string.Equals(_speaker, who, StringComparison.OrdinalIgnoreCase))
        {
            _speaker = string.IsNullOrWhiteSpace(who) ? null : who;
            ArrangeSprites(false);
        }
        DialogText.Inlines.Clear();
        _typingSegments = segments;
        _typingText = plain;
        _typing = true;
        _fastForward = false;
        _currentRun = null;
        _currentRunKey = "";
        var generation = ++_typeGeneration;
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _advance = tcs;

        if (skipAllowed)
        {
            RenderAllSegments();
            _typing = false;
            ScheduleAuto();
            await tcs.Task;
            return;
        }

        _ = TypeAsync(segments, generation);
        await tcs.Task;
    }

    private async Task TypeAsync(List<TextSegment> segments, int generation)
    {
        foreach (var segment in segments)
        {
            if (generation != _typeGeneration) return;
            if (segment.Ruby != null)
            {
                AppendRuby(segment);
                if (!_fastForward)
                {
                    var rubyDelay = CharDelay(segment);
                    if (rubyDelay > 0)
                        await Task.Delay(Math.Min(600, Math.Max(1, segment.Text.Length) * rubyDelay));
                    if (generation != _typeGeneration) return;
                }
                continue;
            }
            if (segment.Text.Length > 0)
            {
                if (_fastForward)
                {
                    AppendText(segment);
                }
                else
                {
                    var delay = CharDelay(segment);
                    for (var i = 0; i < segment.Text.Length; i++)
                    {
                        if (generation != _typeGeneration) return;
                        if (_fastForward)
                        {
                            AppendText(segment, i);
                            break;
                        }
                        AppendChar(segment, segment.Text[i]);
                        if (delay > 0) await Task.Delay(delay);
                    }
                }
            }

            if (segment.PauseSeconds > 0 && !_fastForward)
            {
                await Task.Delay(TimeSpan.FromSeconds(segment.PauseSeconds));
                if (generation != _typeGeneration) return;
            }

            if (segment.WaitClick && !_fastForward)
            {
                var wait = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _typingWait = wait;
                await wait.Task;
                _typingWait = null;
                if (generation != _typeGeneration) return;
            }
        }
        if (generation == _typeGeneration) FinishTyping();
    }

    private int CharDelay(TextSegment segment)
    {
        if (segment.SpeedCps.HasValue)
            return segment.SpeedCps.Value <= 0 ? 0 : (int)Math.Round(1000.0 / segment.SpeedCps.Value);
        return _settings.TextSpeedMs;
    }

    private void RenderAllSegments()
    {
        DialogText.Inlines.Clear();
        _currentRun = null;
        _currentRunKey = "";
        foreach (var segment in _typingSegments)
        {
            if (segment.Ruby != null)
            {
                AppendRuby(segment);
                continue;
            }
            if (segment.Text.Length > 0) AppendText(segment);
        }
    }

    private void AppendRuby(TextSegment segment)
    {
        var baseSize = segment.Size ?? 29;
        var stack = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = segment.Ruby,
            FontFamily = DialogText.FontFamily,
            FontSize = Math.Max(10, baseSize * 0.42),
            Foreground = new SolidColorBrush(Color.FromArgb(210, 0x8E, 0x9B, 0xC4)),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        stack.Children.Add(new TextBlock
        {
            Text = segment.Text,
            FontFamily = DialogText.FontFamily,
            FontSize = baseSize,
            Foreground = string.IsNullOrWhiteSpace(segment.Color) ? DialogText.Foreground : BrushFor(segment.Color),
            FontWeight = segment.Bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = segment.Italic ? FontStyles.Italic : FontStyles.Normal,
            HorizontalAlignment = HorizontalAlignment.Center,
            RenderTransform = new TranslateTransform(0, baseSize * 0.24),
        });
        DialogText.Inlines.Add(new InlineUIContainer(stack) { BaselineAlignment = BaselineAlignment.TextBottom });
        _currentRun = null;
        _currentRunKey = "";
    }

    private void AppendText(TextSegment segment, int start = 0)
    {
        for (var i = start; i < segment.Text.Length; i++)
            AppendChar(segment, segment.Text[i]);
    }

    private void AppendChar(TextSegment segment, char ch)
    {
        if (ch == '\r') return;
        if (ch == '\n')
        {
            DialogText.Inlines.Add(new LineBreak());
            _currentRun = null;
            _currentRunKey = "";
            return;
        }
        var key = $"{segment.Color}|{segment.Bold}|{segment.Italic}|{segment.Size}";
        if (_currentRun == null || key != _currentRunKey)
        {
            var run = new Run
            {
                FontWeight = segment.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = segment.Italic ? FontStyles.Italic : FontStyles.Normal,
            };
            if (segment.Size.HasValue) run.FontSize = segment.Size.Value;
            if (!string.IsNullOrWhiteSpace(segment.Color)) run.Foreground = BrushFor(segment.Color);
            DialogText.Inlines.Add(run);
            _currentRun = run;
            _currentRunKey = key;
        }
        _currentRun.Text += ch;
    }

    private static Brush NameBrush(string who)
    {
        if (string.IsNullOrWhiteSpace(who)) return Brushes.White;
        if (NameColors.TryGetValue(who, out var known)) return new SolidColorBrush(known);
        var hash = 17;
        foreach (var ch in who) hash = (hash * 31 + ch) & 0x7FFFFFFF;
        return new SolidColorBrush(NamePalette[hash % NamePalette.Length]);
    }

    private Brush BrushFor(string color)
    {
        if (_brushCache.TryGetValue(color, out var cached)) return cached;
        try
        {
            var parsed = (Color)ColorConverter.ConvertFromString(color)!;
            var brush = new SolidColorBrush(parsed);
            brush.Freeze();
            _brushCache[color] = brush;
            return brush;
        }
        catch
        {
            return Brushes.White;
        }
    }

    private void FinishTyping()
    {
        _typeGeneration++;
        _typing = false;
        _typingWait?.TrySetResult(true);
        _typingWait = null;
        RenderAllSegments();
        ScheduleAuto();
    }

    private bool ShouldSkip => _skip || _skipHeld;

    private void ScheduleAuto()
    {
        _autoTimer?.Stop();
        if (_typing || _advance == null) return;
        if (ShouldSkip)
        {
            _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            _autoTimer.Tick += (_, _) =>
            {
                _autoTimer?.Stop();
                if (ShouldSkip && !_typing) Advance();
            };
            _autoTimer.Start();
            return;
        }
        if (!_auto) return;
        if (_settings.WaitVoice && _voiceAutoBlock) return;
        var delay = Math.Clamp((1.1 + _typingText.Length * 0.035) * _settings.AutoSpeed, 1.0, 9.0);
        _autoTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(delay) };
        _autoTimer.Tick += (_, _) =>
        {
            _autoTimer?.Stop();
            if (_auto && !_typing) Advance();
        };
        _autoTimer.Start();
    }

    private Task WaitClickAsync()
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _advance = tcs;
        return tcs.Task;
    }

    private async Task ChoiceAsync(GameNode node)
    {
        AutoSave();
        _skip = false;
        _skipHeld = false;
        UpdateSkipButton();
        _autoTimer?.Stop();
        DialogBox.Visibility = Visibility.Collapsed;
        ChoicePanel.Children.Clear();
        var entries = new List<(ChoiceOption Option, bool Enabled)>();
        foreach (var option in node.Options ?? new List<ChoiceOption>())
        {
            var enabled = option.Cond == null || Evaluate(option.Cond);
            if (!enabled && string.IsNullOrEmpty(option.LockHint)) continue;
            entries.Add((option, enabled));
        }
        if (entries.Count == 0)
        {
            ChoicePanel.Visibility = Visibility.Collapsed;
            _inChoice = false;
            _choiceTcs = null;
            return;
        }
        ChoicePanel.Visibility = Visibility.Visible;
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _choiceTcs = tcs;
        _inChoice = true;
        var anyEnabled = entries.Any(entry => entry.Enabled);
        for (var optionIndex = 0; optionIndex < entries.Count; optionIndex++)
        {
            var (option, enabled) = entries[optionIndex];
            var label = TextTags.Strip(option.Text);
            if (!enabled)
            {
                var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                stack.Children.Add(new TextBlock
                {
                    Text = "🔒 " + label,
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 24,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                });
                stack.Children.Add(new TextBlock
                {
                    Text = option.LockHint ?? "条件未满足",
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 15,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 4, 0, 0),
                    TextWrapping = TextWrapping.Wrap,
                });
                ChoicePanel.Children.Add(new Button
                {
                    Content = stack,
                    MinHeight = 78,
                    Margin = new Thickness(0, 10, 0, 10),
                    Padding = new Thickness(20, 10, 20, 10),
                    Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x09, 0x0F, 0x17)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                    BorderThickness = new Thickness(1),
                    IsHitTestVisible = false,
                    Focusable = false,
                    Cursor = Cursors.No,
                });
                continue;
            }

            var button = new Button
            {
                Content = new TextBlock
                {
                    Text = label,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 26,
                    FontWeight = FontWeights.SemiBold,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                },
                Height = 78,
                Margin = new Thickness(0, 10, 0, 10),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 26,
                Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x0E, 0x15, 0x20)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
            };
            var target = option.Target;
            var choiceKey = $"{_currentNode}:{optionIndex}";
            button.Click += (_, _) =>
            {
                ChoicePanel.Visibility = Visibility.Collapsed;
                ChoicePanel.Children.Clear();
                _inChoice = false;
                _choiceTcs = null;
                RecordChoice(choiceKey);
                _ip = target;
                tcs.TrySetResult(true);
            };
            ChoicePanel.Children.Add(button);
        }

        if (!anyEnabled)
        {
            var proceed = new Button
            {
                Content = "没有满足条件的选项 · 继续",
                Height = 60,
                Margin = new Thickness(0, 8, 0, 10),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 20,
                Foreground = new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xE6)),
                Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x12, 0x1A, 0x26)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
            };
            proceed.Click += (_, _) =>
            {
                ChoicePanel.Visibility = Visibility.Collapsed;
                ChoicePanel.Children.Clear();
                _inChoice = false;
                _choiceTcs = null;
                tcs.TrySetResult(true);
            };
            ChoicePanel.Children.Add(proceed);
        }
        await tcs.Task;
        _inChoice = false;
        _choiceTcs = null;
    }

    private void ShowCg(string src, double fade)
    {
        var bitmap = LoadImage(src);
        if (bitmap == null) return;
        UnlockImage(src);
        _currentCg = src;
        CgImage.Source = bitmap;
        CgLayer.Visibility = Visibility.Visible;
        CgLayer.Opacity = 0;
        CgLayer.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1, TimeSpan.FromSeconds(Math.Max(0.05, fade))));
    }

    private void HideCg(double fade)
    {
        if (_currentCg == null && CgLayer.Visibility != Visibility.Visible) return;
        _currentCg = null;
        var animation = new DoubleAnimation(0, TimeSpan.FromSeconds(Math.Max(0.05, fade)));
        animation.Completed += (_, _) =>
        {
            if (_currentCg != null) return;
            CgLayer.Visibility = Visibility.Collapsed;
            CgImage.Source = null;
        };
        CgLayer.BeginAnimation(OpacityProperty, animation);
    }

    private void SetBackground(string src, double fade)
    {
        if (string.Equals(_currentBg, src, StringComparison.OrdinalIgnoreCase)) return;
        _currentBg = src;
        UnlockImage(src);
        var next = _bgLayers[_bgFront];
        var previous = _bgLayers[1 - _bgFront];
        _bgFront = 1 - _bgFront;
        next.Source = LoadImage(src);
        next.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1, TimeSpan.FromSeconds(Math.Max(0.05, fade))));
        previous.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, TimeSpan.FromSeconds(Math.Max(0.05, fade))));
    }

    private async Task ShowSpriteAsync(GameNode node)
    {
        if (node.Src == null) return;
        if (node.Anim)
        {
            await ShowAnimatedSpriteAsync(node);
            return;
        }
        var bitmap = LoadImage(node.Src);
        if (bitmap == null) return;
        UnlockImage(node.Src);
        var image = _sprites.TryGetValue(node.Id ?? "", out var existing) ? existing : new Image();
        image.Source = bitmap;
        image.Stretch = Stretch.Uniform;
        image.Tag = node.Src;
        var scale = node.Scale > 0 ? node.Scale : Math.Min(1.0, 1080 * 0.96 / bitmap.PixelHeight);
        var width = bitmap.PixelWidth * scale;
        var height = bitmap.PixelHeight * scale;
        image.Width = width;
        image.Height = height;
        var id = node.Id ?? "";
        MarkCharacterSeen(id);
        _spritePositions[id] = string.IsNullOrWhiteSpace(node.Pos) ? "center" : node.Pos;
        _spriteSizes[id] = (width, height);
        var (x, y) = Position(node.Pos, width, height);
        Canvas.SetLeft(image, x);
        Canvas.SetTop(image, y);

        if (!_sprites.ContainsKey(id))
        {
            _sprites[id] = image;
            SpriteLayer.Children.Add(image);
        }
        ArrangeSprites(false);
        var showFade = new DoubleAnimation(1, TimeSpan.FromSeconds(Math.Max(0.05, node.Fade)))
        {
            EasingFunction = EaseFunction(node.Ease),
        };
        image.BeginAnimation(OpacityProperty, showFade);
        await Task.Delay(TimeSpan.FromMilliseconds(node.Fade * 1000));
    }

    private void HideSprite(GameNode node)
    {
        if (node.Id != null && _animations.TryGetValue(node.Id, out var currentAnim))
        {
            currentAnim.Timer.Stop();
            _animations.Remove(node.Id);
        }
        if (node.Id == null || !_sprites.TryGetValue(node.Id, out var image)) return;
        _sprites.Remove(node.Id);
        _spritePositions.Remove(node.Id);
        _spriteSizes.Remove(node.Id);
        if (_spriteShadows.Remove(node.Id, out var shadow)) ShadowLayer.Children.Remove(shadow);
        ArrangeSprites(true);
        var fade = new DoubleAnimation(0, TimeSpan.FromSeconds(Math.Max(0.05, node.Fade)))
        {
            EasingFunction = EaseFunction(node.Ease),
        };
        fade.Completed += (_, _) => SpriteLayer.Children.Remove(image);
        image.BeginAnimation(OpacityProperty, fade);
    }

    private async Task ShowAnimatedSpriteAsync(GameNode node)
    {
        if (node.Src == null) return;
        var dir = Path.Combine(_assetsRoot, node.Src.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(dir)) return;
        var files = Directory.GetFiles(dir, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        if (files.Count == 0) return;
        var fps = Math.Max(1, node.Fps);
        var loopStart = 0;
        var loopEnd = -1;
        var clipPath = Path.Combine(dir, "clip.json");
        if (File.Exists(clipPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(clipPath));
                var root = doc.RootElement;
                if (root.TryGetProperty("fps", out var fpsElement) && fpsElement.TryGetDouble(out var clipFps) && clipFps > 0)
                    fps = clipFps;
                if (root.TryGetProperty("loopStart", out var ls) && ls.TryGetInt32(out var lsValue)) loopStart = lsValue;
                if (root.TryGetProperty("loopEnd", out var le) && le.TryGetInt32(out var leValue)) loopEnd = leValue;
                if (root.TryGetProperty("frames", out var orderElement) && orderElement.ValueKind == JsonValueKind.Array)
                {
                    var order = orderElement.EnumerateArray().Select(e => e.GetString()).Where(n => n != null).Select(n => n!).ToList();
                    var ordered = order.Select(n => files.FirstOrDefault(f => Path.GetFileName(f) == n))
                        .Where(f => f != null).Select(f => f!).ToList();
                    ordered.AddRange(files.Where(f => !ordered.Contains(f)));
                    if (ordered.Count > 0) files = ordered;
                }
            }
            catch { }
        }
        var frames = files.Select(LoadImage).Where(b => b != null).Cast<BitmapImage>().ToList();
        if (frames.Count == 0) return;
        var id = node.Id ?? "";
        MarkCharacterSeen(id);
        if (_animations.TryGetValue(id, out var old)) old.Timer.Stop();
        var bitmap = frames[0];
        var image = _sprites.TryGetValue(id, out var existing) ? existing : new Image();
        image.Source = bitmap;
        image.Stretch = Stretch.Uniform;
        image.Tag = node.Src;
        var scale = node.Scale > 0 ? node.Scale : Math.Min(1.0, 1080 * 0.96 / bitmap.PixelHeight);
        image.Width = bitmap.PixelWidth * scale;
        image.Height = bitmap.PixelHeight * scale;
        _spritePositions[id] = string.IsNullOrWhiteSpace(node.Pos) ? "center" : node.Pos;
        _spriteSizes[id] = (image.Width, image.Height);
        var (x, y) = Position(node.Pos, image.Width, image.Height);
        Canvas.SetLeft(image, x);
        Canvas.SetTop(image, y);
        if (!_sprites.ContainsKey(id))
        {
            _sprites[id] = image;
            SpriteLayer.Children.Add(image);
        }
        ArrangeSprites(false);
        var index = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.0 / fps) };
        timer.Tick += (_, _) =>
        {
            var start = Math.Clamp(loopStart, 0, frames.Count - 1);
            var end = loopEnd < 0 ? frames.Count - 1 : Math.Clamp(loopEnd, start, frames.Count - 1);
            index = index >= end ? start : index + 1;
            image.Source = frames[index];
        };
        timer.Start();
        _animations[id] = new SpriteAnimation { Image = image, Frames = frames, Timer = timer };
        image.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(Math.Max(0.05, node.Fade))));
        await Task.Delay(TimeSpan.FromMilliseconds(node.Fade * 1000));
    }

    private void ApplyCamera(GameNode node)
    {
        var zoom = node.Scale > 0 ? node.Scale : 1;
        var pos = (node.Pos ?? "0,0").Split(',');
        var x = pos.Length > 0 && double.TryParse(pos[0].Trim(), out var px) ? px : 0;
        var y = pos.Length > 1 && double.TryParse(pos[1].Trim(), out var py) ? py : 0;
        var duration = TimeSpan.FromSeconds(Math.Max(0.05, node.Dur));
        CameraScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(zoom, duration) { EasingFunction = EaseFunction(node.Ease) });
        CameraScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            new DoubleAnimation(zoom, duration) { EasingFunction = EaseFunction(node.Ease) });
        CameraTranslate.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(x, duration) { EasingFunction = EaseFunction(node.Ease) });
        CameraTranslate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(y, duration) { EasingFunction = EaseFunction(node.Ease) });
    }

    private void ApplyAlpha(GameNode node)
    {
        var value = 1.0;
        if (node.Value is JsonElement element && element.TryGetDouble(out var jsonValue)) value = jsonValue;
        else if (node.Value != null) double.TryParse(node.Value.ToString(), out value);
        value = Math.Clamp(value, 0, 1);
        var animation = new DoubleAnimation(value, TimeSpan.FromSeconds(Math.Max(0.05, node.Fade)))
        {
            EasingFunction = EaseFunction(node.Ease),
        };
        if (string.Equals(node.Id, "world", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(node.Id, "stage", StringComparison.OrdinalIgnoreCase))
        {
            WorldLayer.BeginAnimation(OpacityProperty, animation);
            return;
        }
        if (string.Equals(node.Id, "bg", StringComparison.OrdinalIgnoreCase))
        {
            BgLayer.BeginAnimation(OpacityProperty, animation);
            return;
        }
        if (node.Id != null && _sprites.TryGetValue(node.Id, out var image))
            image.BeginAnimation(OpacityProperty, animation);
    }

    private void ResetCamera()
    {
        CameraScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        CameraScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        CameraTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        CameraTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        CameraScale.ScaleX = 1;
        CameraScale.ScaleY = 1;
        CameraTranslate.X = 0;
        CameraTranslate.Y = 0;
    }

    private void MoveSprite(GameNode node)
    {
        if (node.Id == null || !_sprites.TryGetValue(node.Id, out var image)) return;
        _spritePositions[node.Id] = string.IsNullOrWhiteSpace(node.Pos) ? "center" : node.Pos;
        if (!_spriteSizes.ContainsKey(node.Id)) _spriteSizes[node.Id] = (image.Width, image.Height);
        ArrangeSprites(true);
    }

    private void ArrangeSprites(bool animate)
    {
        var entries = _sprites
            .Where(pair => pair.Value.Parent == SpriteLayer && _spriteSizes.ContainsKey(pair.Key))
            .Select(pair => new
            {
                Id = pair.Key,
                Image = pair.Value,
                Desired = DesiredPositionRatio(_spritePositions.GetValueOrDefault(pair.Key, "center")),
                Size = _spriteSizes[pair.Key],
            })
            .OrderBy(item => item.Desired)
            .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var count = entries.Count;
        if (count == 0) return;
        var duration = TimeSpan.FromMilliseconds(animate ? 260 : 1);
        for (var index = 0; index < count; index++)
        {
            var entry = entries[index];
            var center = count == 1
                ? entry.Desired
                : 0.5 + (index - (count - 1) / 2.0) * (0.9 / count);
            var slotWidth = count == 1 ? entry.Size.Width : 1920.0 * 0.9 / count;
            var isSpeaker = count > 1 && !string.IsNullOrWhiteSpace(_speaker) &&
                            string.Equals(entry.Id, _speaker, StringComparison.OrdinalIgnoreCase);
            var depth = count == 1
                ? 1.0
                : 1.0 - Math.Min(0.07, Math.Abs(index - (count - 1) / 2.0) * 0.07);
            if (isSpeaker) depth += 0.035;
            var scale = count == 1
                ? 1
                : Math.Min(1, slotWidth / Math.Max(1, entry.Size.Width) * 0.92) * depth;
            var width = Math.Max(1, entry.Size.Width * scale);
            var height = Math.Max(1, entry.Size.Height * scale);
            var x = Math.Clamp(center * 1920 - width / 2, 8, Math.Max(8, 1920 - width - 8));
            var y = Math.Max(0, 1080 - height + 1080 * 0.02);
            entry.Image.Width = width;
            entry.Image.Height = height;
            Panel.SetZIndex(entry.Image, isSpeaker ? 2 : 1);
            if (entry.Image.Effect == null) ConfigureSpritePresentation(entry.Image);
            var shadow = EnsureSpriteShadow(entry.Id);
            var shadowWidth = width * (isSpeaker ? 0.62 : 0.54);
            shadow.Width = shadowWidth;
            shadow.Height = 28;
            shadow.Opacity = isSpeaker ? 0.52 : 0.34;
            Canvas.SetLeft(shadow, center * 1920 - shadowWidth / 2);
            Canvas.SetTop(shadow, 1038);
            if (animate)
            {
                entry.Image.BeginAnimation(Canvas.LeftProperty,
                    new DoubleAnimation(x, duration) { EasingFunction = EaseFunction("easeOut") });
                entry.Image.BeginAnimation(Canvas.TopProperty,
                    new DoubleAnimation(y, duration) { EasingFunction = EaseFunction("easeOut") });
            }
            else
            {
                entry.Image.BeginAnimation(Canvas.LeftProperty, null);
                entry.Image.BeginAnimation(Canvas.TopProperty, null);
                Canvas.SetLeft(entry.Image, x);
                Canvas.SetTop(entry.Image, y);
            }
        }
    }

    private static void ConfigureSpritePresentation(Image image)
    {
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        image.Effect = new DropShadowEffect
        {
            Color = Colors.Black,
            BlurRadius = 34,
            ShadowDepth = 14,
            Direction = 270,
            Opacity = 0.52,
        };
        var mask = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
        };
        mask.GradientStops.Add(new GradientStop(Colors.White, 0));
        mask.GradientStops.Add(new GradientStop(Colors.White, 0.84));
        mask.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
        image.OpacityMask = mask;
    }

    private Ellipse EnsureSpriteShadow(string id)
    {
        if (_spriteShadows.TryGetValue(id, out var existing)) return existing;
        var shadow = new Ellipse
        {
            Fill = new SolidColorBrush(Color.FromRgb(0, 0, 0)),
            Opacity = 0.36,
            IsHitTestVisible = false,
            Effect = new BlurEffect { Radius = 24, KernelType = KernelType.Gaussian },
        };
        Panel.SetZIndex(shadow, 0);
        ShadowLayer.Children.Add(shadow);
        _spriteShadows[id] = shadow;
        return shadow;
    }

    private static double DesiredPositionRatio(string? position)
    {
        var text = (position ?? "").Trim();
        if (text.StartsWith('(') && text.EndsWith(')'))
        {
            var parts = text[1..^1].Split(',');
            if (parts.Length > 0 && double.TryParse(parts[0].Trim(), out var px))
                return Math.Clamp(px / 1920.0, 0.0, 1.0);
        }
        return text.ToLowerInvariant() switch
        {
            "left" => 0.18,
            "right" => 0.82,
            _ => 0.5,
        };
    }

    private static IEasingFunction? EaseFunction(string? ease) => (ease ?? "").ToLowerInvariant() switch
    {
        "linear" => null,
        "easein" => new QuadraticEase { EasingMode = EasingMode.EaseIn },
        "easeinout" => new QuadraticEase { EasingMode = EasingMode.EaseInOut },
        _ => new QuadraticEase { EasingMode = EasingMode.EaseOut },
    };

    private static (double X, double Y) Position(string? pos, double width, double height)
    {
        var text = string.IsNullOrWhiteSpace(pos) ? "center" : pos.Trim();
        var match = System.Text.RegularExpressions.Regex.Match(text, @"^\(?\s*(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)\s*\)?$");
        if (match.Success)
            return (double.Parse(match.Groups[1].Value), double.Parse(match.Groups[2].Value));
        var y = Math.Max(0, 1080 - height + 1080 * 0.02);
        return text switch
        {
            "left" => (1920 * 0.03, y),
            "right" => (1920 - width - 1920 * 0.03, y),
            _ => ((1920 - width) / 2, y),
        };
    }

    private BitmapImage? LoadImage(string rel)
    {
        try
        {
            var path = Path.Combine(_assetsRoot, rel.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(path))
            {
                var first = Directory.GetFiles(path, "*.png").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (first == null) return null;
                path = first;
            }
            if (!File.Exists(path)) return null;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new System.Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private void PlayBgm(string src, double vol, bool loop, double fade)
    {
        StopBgm();
        try
        {
            var player = new MediaPlayer();
            player.Open(new System.Uri(Path.Combine(_assetsRoot, src.Replace('/', Path.DirectorySeparatorChar))));
            player.Volume = Math.Clamp(vol * _settings.VolumeMaster * _settings.VolumeBgm, 0, 1);
            player.MediaFailed += (_, _) => { };
            if (loop)
            {
                player.MediaEnded += (_, _) =>
                {
                    player.Position = TimeSpan.Zero;
                    player.Play();
                };
            }
            player.Play();
            _bgm = player;
            _bgmSrc = src;
            _bgmVol = vol;
            _bgmLoop = loop;
            _ = fade;
        }
        catch { }
    }

    private void StopBgm()
    {
        if (_bgm == null) return;
        try { _bgm.Stop(); _bgm.Close(); } catch { }
        _bgm = null;
        _bgmSrc = null;
    }

    private void PlayVoice(string src, bool lineVoice = false)
    {
        try
        {
            var fullPath = Path.Combine(_assetsRoot, src.Replace('/', Path.DirectorySeparatorChar));
            _voicePlayer?.Stop();
            var player = new MediaPlayer();
            player.Open(new System.Uri(fullPath));
            player.Volume = Math.Clamp(_settings.VolumeMaster * _settings.VolumeVoice, 0, 1);
            player.MediaFailed += (_, _) => Dispatcher.BeginInvoke(new Action(() => VoiceFinished(player)));
            player.MediaEnded += (_, _) => Dispatcher.BeginInvoke(new Action(() => VoiceFinished(player)));
            player.Play();
            _voicePlayer = player;
            _voiceAutoBlock = lineVoice;
        }
        catch
        {
            _voiceAutoBlock = false;
        }
    }

    private void VoiceFinished(MediaPlayer player)
    {
        if (player != _voicePlayer) return;
        _voicePlayer = null;
        _voiceAutoBlock = false;
        try { player.Close(); } catch { }
        if (_auto) ScheduleAuto();
    }

    private void StopVoice()
    {
        var player = _voicePlayer;
        _voicePlayer = null;
        _voiceAutoBlock = false;
        if (player == null) return;
        try { player.Stop(); player.Close(); } catch { }
    }

    private void PlaySe(string src, double vol)
    {
        try
        {
            var player = new MediaPlayer();
            player.Open(new System.Uri(Path.Combine(_assetsRoot, src.Replace('/', Path.DirectorySeparatorChar))));
            player.Volume = Math.Clamp(vol * _settings.VolumeMaster * _settings.VolumeSe, 0, 1);
            player.MediaFailed += (_, _) => { };
            player.MediaEnded += (_, _) => { try { player.Close(); } catch { } _sfx.Remove(player); };
            player.Play();
            _sfx.Add(player);
        }
        catch { }
    }

    private void ApplyVolumes()
    {
        if (_bgm != null)
            _bgm.Volume = Math.Clamp(_bgmVol * _settings.VolumeMaster * _settings.VolumeBgm, 0, 1);
        if (_titleBgm != null && !_titleBgmMuted)
            _titleBgm.Volume = Math.Clamp(_settings.VolumeMaster * _settings.VolumeBgm * 0.52, 0, 1);
        if (_voicePlayer != null)
            _voicePlayer.Volume = Math.Clamp(_settings.VolumeMaster * _settings.VolumeVoice, 0, 1);
        foreach (var player in _sfx)
        {
            try { player.Volume = Math.Clamp(_settings.VolumeMaster * _settings.VolumeSe, 0, 1); }
            catch { }
        }
    }

    private bool Evaluate(AdvCondition cond)
    {
        var left = _flags.GetValueOrDefault(cond.Var);
        var right = Unwrap(cond.Value);
        return cond.Op switch
        {
            "==" => EqualsValue(left, right),
            "!=" => !EqualsValue(left, right),
            ">" => Number(left) > Number(right),
            "<" => Number(left) < Number(right),
            ">=" => Number(left) >= Number(right),
            "<=" => Number(left) <= Number(right),
            "truthy" => Truthy(left),
            _ => false,
        };
    }

    private void ApplySet(GameNode node)
    {
        if (node.Var == null) return;
        var current = _flags.GetValueOrDefault(node.Var);
        var value = Unwrap(node.Value);
        _flags[node.Var] = node.Op switch
        {
            "+=" => Number(current) + Number(value),
            "-=" => Number(current) - Number(value),
            _ => value,
        };
        _persistentFlags[node.Var] = _flags[node.Var];
    }

    private static object? Unwrap(object? value)
    {
        if (value is not JsonElement element) return value;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.String => element.GetString(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    private static bool EqualsValue(object? a, object? b)
    {
        a = Unwrap(a);
        b = Unwrap(b);
        if (a is string || b is string) return string.Equals(a?.ToString(), b?.ToString());
        if (a is bool || b is bool) return Truthy(a) == Truthy(b);
        return Math.Abs(Number(a) - Number(b)) < 0.0001;
    }

    private static bool Truthy(object? value)
    {
        value = Unwrap(value);
        return value switch
        {
            null => false,
            bool b => b,
            string s => s.Length > 0,
            _ => Number(value) != 0,
        };
    }

    private static double Number(object? value)
    {
        value = Unwrap(value);
        return value switch
        {
            null => 0,
            double d => d,
            int i => i,
            long l => l,
            float f => f,
            bool b => b ? 1 : 0,
            string s => double.TryParse(s, out var d) ? d : 0,
            IConvertible c => c.ToDouble(null),
            _ => 0,
        };
    }

    private sealed class SaveState
    {
        public int Ip { get; set; }
        public Dictionary<string, object?> Flags { get; set; } = new();
        public string? Bg { get; set; }
        public string? Cg { get; set; }
        public List<SpriteState> Sprites { get; set; } = new();
        public BgmState? Bgm { get; set; }
        public List<string> History { get; set; } = new();
        public List<string> HistoryVoices { get; set; } = new();
        public List<string> SeenCharacters { get; set; } = new();
    }

    private sealed class SpriteState
    {
        public string Id { get; set; } = "";
        public string Src { get; set; } = "";
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    private sealed class BgmState
    {
        public string Src { get; set; } = "";
        public double Vol { get; set; }
        public bool Loop { get; set; }
    }

    private sealed class RollbackSnapshot
    {
        public SaveState State { get; set; } = new();
        public string? VoiceSrc { get; set; }
    }

    private void Rollback_Click(object sender, RoutedEventArgs e) => Rollback();

    private void Rollback()
    {
        if (_data == null || !_running) return;
        if (_advance == null && !_inChoice) return;
        if (_inChoice)
        {
            if (_rollback.Count == 0) return;
        }
        else
        {
            if (_rollback.Count < 2) return;
            _rollback.RemoveAt(_rollback.Count - 1);
        }

        var snapshot = _rollback[^1];
        _stats.Rollbacks++;
        CheckAchievements();
        PanelOverlay.Visibility = Visibility.Collapsed;
        _choiceTcs?.TrySetResult(true);
        _choiceTcs = null;
        _inChoice = false;
        ChoicePanel.Visibility = Visibility.Collapsed;
        ChoicePanel.Children.Clear();
        _auto = false;
        _autoHeld = false;
        _autoTimer?.Stop();
        AutoButton.Content = "自动";
        _skip = false;
        _skipHeld = false;
        UpdateSkipButton();
        _advance?.TrySetResult(true);
        _advance = null;
        ApplyState(snapshot.State);
        _voiceSrc = snapshot.VoiceSrc;
        _suppressSnapshot = true;
        _running = true;
        _ = RunAsync();
    }

    private void Backlog_Click(object sender, RoutedEventArgs e)
    {
        var panel = new StackPanel();
        if (_history.Count > 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "按幕 / 场景事件分组 · 滚轮或拖动滚动条查看",
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 15,
                Margin = new Thickness(0, 0, 0, 12),
            });
        }
        var start = Math.Max(0, _history.Count - 120);
        for (var i = start; i < _history.Count; i++)
        {
            var line = _history[i];
            if (line.StartsWith("◆ ", StringComparison.Ordinal))
            {
                panel.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xCF, 0x87)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xCF, 0x87)),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 6, 0, 10),
                    Child = new TextBlock
                    {
                        Text = line[2..],
                        Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x9A)),
                        FontFamily = new FontFamily("Microsoft YaHei UI"),
                        FontSize = 17,
                        FontWeight = FontWeights.SemiBold,
                    },
                });
                continue;
            }
            var voice = i < _historyVoices.Count ? _historyVoices[i] : "";
            var row = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock
            {
                Text = line,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA)),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 22,
                LineHeight = 34,
            });
            if (!string.IsNullOrWhiteSpace(voice))
            {
                var replay = new Button
                {
                    Content = "▶ 语音",
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 14,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87)),
                    Background = Brushes.Transparent,
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xCF, 0x87)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 3, 10, 3),
                    Margin = new Thickness(12, 2, 0, 0),
                    VerticalAlignment = VerticalAlignment.Top,
                    Cursor = Cursors.Hand,
                };
                var source = voice;
                replay.Click += (_, _) => PlayVoice(source);
                Grid.SetColumn(replay, 1);
                row.Children.Add(replay);
            }
            panel.Children.Add(row);
        }
        if (_history.Count == 0)
            panel.Children.Add(new TextBlock { Text = "还没有对话。", Foreground = Brushes.Gray });
        ShowPanel("对话记录", panel);
    }

    private void Save_Click(object sender, RoutedEventArgs e) => ShowSlots(true);

    private void Load_Click(object sender, RoutedEventArgs e) => ShowSlots(false);

    private void ShowSlots(bool saving)
    {
        var panel = new StackPanel();
        if (saving)
        {
            panel.Children.Add(BuildSlotCard("quick", "快速存档（F5）", -1, true));
        }
        else
        {
            if (File.Exists(Path.Combine(SaveDir, "autosave.json")))
                panel.Children.Add(BuildSlotCard("autosave", "自动存档", 0, false));
            if (File.Exists(Path.Combine(SaveDir, "quick.json")))
                panel.Children.Add(BuildSlotCard("quick", "快速存档（F9）", -1, false));
        }
        for (var slot = 1; slot <= 3; slot++)
            panel.Children.Add(BuildSlotCard($"save{slot}", $"{(saving ? "存档" : "读档")} {slot}", slot, saving));
        ShowPanel(saving ? "存档" : "读档", panel);
    }

    private Button BuildSlotCard(string name, string title, int slot, bool allowSave)
    {
        var path = Path.Combine(SaveDir, $"{name}.json");
        var exists = File.Exists(path);
        var meta = exists ? File.GetLastWriteTime(path).ToString("MM-dd HH:mm") : "空";
        var preview = "";
        if (exists)
        {
            try
            {
                var state = JsonSerializer.Deserialize<SaveState>(File.ReadAllText(path));
                preview = state?.History.LastOrDefault() ?? "";
            }
            catch { }
        }

        var card = new Grid { Width = 760, Height = 110 };
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(168) });
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var thumbBorder = new Border
        {
            Width = 160,
            Height = 90,
            CornerRadius = new CornerRadius(6),
            Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0F, 0x17)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var thumb = exists ? LoadThumbnail(Path.Combine(SaveDir, $"{name}.png")) : null;
        if (thumb != null)
        {
            thumbBorder.Child = new Image { Source = thumb, Stretch = Stretch.UniformToFill };
        }
        else
        {
            thumbBorder.Child = new TextBlock
            {
                Text = exists ? "无缩略图" : "空",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
        Grid.SetColumn(thumbBorder, 0);
        card.Children.Add(thumbBorder);

        var info = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = $"{title}   ·   {meta}",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
        });
        info.Children.Add(new TextBlock
        {
            Text = exists
                ? (string.IsNullOrWhiteSpace(preview) ? "（没有对话记录）" : Shorten(preview, 46))
                : "还没有存档",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            Margin = new Thickness(0, 7, 0, 0),
            MaxWidth = 540,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        Grid.SetColumn(info, 1);
        card.Children.Add(info);

        var button = new Button
        {
            Content = card,
            Style = (Style)FindResource("HudButton"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 790,
            Height = 128,
            Margin = new Thickness(0, 0, 0, 10),
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x24, 0x33)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF)),
        };
        AutomationProperties.SetName(button, $"{title}   ·   {meta}");
        button.Click += (_, _) =>
        {
            if (allowSave) SaveGame(slot);
            else LoadGame(slot);
        };
        return button;
    }

    private static BitmapSource? LoadThumbnail(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = File.OpenRead(path);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch { return null; }
    }

    private static string Shorten(string text, int length)
        => text.Length <= length ? text : text[..length] + "…";

    private SaveState CaptureState(int ip)
    {
        return new SaveState
        {
            Ip = ip,
            Flags = new Dictionary<string, object?>(_flags),
            Bg = _currentBg,
            Cg = _currentCg,
            Sprites = _sprites.Select(pair =>
            {
                var img = pair.Value;
                return new SpriteState
                {
                    Id = pair.Key,
                    Src = img.Tag as string ?? "",
                    X = Canvas.GetLeft(img),
                    Y = Canvas.GetTop(img),
                    Width = img.Width,
                    Height = img.Height,
                };
            }).Where(s => !string.IsNullOrEmpty(s.Src)).ToList(),
            Bgm = _bgmSrc == null ? null : new BgmState { Src = _bgmSrc, Vol = _bgmVol, Loop = _bgmLoop },
            History = new List<string>(_history),
            HistoryVoices = new List<string>(_historyVoices),
            SeenCharacters = _seenCharacters.ToList(),
        };
    }

    private void PushSnapshot()
    {
        if (_data == null) return;
        _rollback.Add(new RollbackSnapshot
        {
            State = CaptureState(_currentNode),
            VoiceSrc = _voiceSrc,
        });
        if (_rollback.Count > 80) _rollback.RemoveAt(0);
    }

    private BitmapSource? CaptureThumbnail()
    {
        if (ActualWidth < 1 || ActualHeight < 1) return null;
        var hudVisibility = Hud.Visibility;
        var panelVisibility = PanelOverlay.Visibility;
        var badgeVisibility = ActBadge.Visibility;
        try
        {
            Hud.Visibility = Visibility.Collapsed;
            PanelOverlay.Visibility = Visibility.Collapsed;
            ActBadge.Visibility = Visibility.Collapsed;
            var width = (int)Math.Max(1, ActualWidth);
            var height = (int)Math.Max(1, ActualHeight);
            var full = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            full.Render(this);
            var scale = Math.Min(480.0 / width, 270.0 / height);
            var scaled = new TransformedBitmap(full, new ScaleTransform(scale, scale));
            scaled.Freeze();
            return scaled;
        }
        catch { return null; }
        finally
        {
            Hud.Visibility = hudVisibility;
            PanelOverlay.Visibility = panelVisibility;
            ActBadge.Visibility = badgeVisibility;
        }
    }

    private void SaveThumbnail(string name)
    {
        try
        {
            var path = Path.Combine(SaveDir, $"{name}.png");
            var bmp = CaptureThumbnail();
            if (bmp == null)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create(path);
            encoder.Save(stream);
        }
        catch { }
    }

    private void SaveGame(int slot)
    {
        if (slot == -1)
        {
            QuickSave();
            return;
        }
        SaveGameFile($"save{slot}", $"存档 {slot}", true);
    }

    /// <summary>进入选项/每隔若干句时静默写自动存档，不覆盖手动槽位。</summary>
    private void AutoSave()
    {
        if (_data == null || !_running) return;
        SaveGameFile("autosave", "自动存档", false);
    }

    private void QuickSave()
    {
        if (_data == null || !_running) return;
        if (!SaveGameFile("quick", "快速存档", false)) return;
        _stats.QuickSaves++;
        ShowToast("已快速保存");
        CheckAchievements();
    }

    private void QuickLoad()
    {
        if (_data == null) return;
        if (!File.Exists(Path.Combine(SaveDir, "quick.json")))
        {
            ShowToast("没有快速存档");
            return;
        }
        if (LoadGameFile("quick", "快速存档")) ShowToast("已快速读取");
    }

    private void ShowAchievementPopups(IEnumerable<(string Name, string Description, string Icon)> achievements)
    {
        foreach (var achievement in achievements) _achievementPopups.Enqueue(achievement);
        if (!_achievementPopupShowing && AchievementPopup.Visibility != Visibility.Visible)
            ShowNextAchievementPopup();
    }

    private void ShowNextAchievementPopup()
    {
        _achievementPopupTimer?.Stop();
        _achievementPopupTimer = null;
        if (_achievementPopups.Count == 0)
        {
            _achievementPopupShowing = false;
            AchievementPopup.Visibility = Visibility.Collapsed;
            return;
        }

        var achievement = _achievementPopups.Dequeue();
        _achievementPopupShowing = true;
        AchievementPopupIcon.Text = achievement.Icon;
        AchievementPopupName.Text = achievement.Name;
        AchievementPopupDesc.Text = achievement.Description;
        AchievementPopup.Visibility = Visibility.Visible;
        AchievementPopup.Opacity = 0;
        AchievementPopupSlide.X = 40;
        AchievementPopupBarScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        AchievementPopupBarScale.ScaleX = 1;
        AchievementPopupBarScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(2800)));
        AchievementPopup.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
        AchievementPopupSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)));
        if (_settings.PopupSound && _settings.VolumeMaster > 0)
        {
            try { MessageBeep(MB_ICONASTERISK); } catch { }
        }
        _achievementPopupTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2800) };
        _achievementPopupTimer.Tick += (_, _) => HideAchievementPopup();
        _achievementPopupTimer.Start();
    }

    private void HideAchievementPopup()
    {
        if (!_achievementPopupShowing) return;
        _achievementPopupShowing = false;
        _achievementPopupTimer?.Stop();
        _achievementPopupTimer = null;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(240));
        fade.Completed += (_, _) =>
        {
            AchievementPopup.Visibility = Visibility.Collapsed;
            if (_achievementPopups.Count > 0) ShowNextAchievementPopup();
        };
        AchievementPopup.BeginAnimation(OpacityProperty, fade);
        AchievementPopupSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40, TimeSpan.FromMilliseconds(240)));
    }

    private void AchievementPopup_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        HideAchievementPopup();
    }

    private void ShowToast(string message)
    {
        _toastTimer?.Stop();
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer?.Stop();
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(300));
            fade.Completed += (_, _) => Toast.Visibility = Visibility.Collapsed;
            Toast.BeginAnimation(OpacityProperty, fade);
        };
        _toastTimer.Start();
    }

    private bool SaveGameFile(string name, string title, bool feedback)
    {
        try
        {
            Directory.CreateDirectory(SaveDir);
            var state = CaptureState(_currentNode);
            var path = Path.Combine(SaveDir, $"{name}.json");
            File.WriteAllText(path, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
            SaveThumbnail(name);
            if (feedback)
            {
                ShowPanel("已保存", new TextBlock
                {
                    Text = $"{title} 已写入：\n{path}",
                    Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA)),
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 20,
                    TextWrapping = TextWrapping.Wrap,
                });
            }
            return true;
        }
        catch (Exception ex)
        {
            if (feedback) ShowPanel("存档失败", new TextBlock { Text = ex.Message });
            return false;
        }
    }

    private void LoadGame(int slot)
    {
        var (name, title) = slot switch
        {
            0 => ("autosave", "自动存档"),
            -1 => ("quick", "快速存档"),
            _ => ($"save{slot}", $"存档 {slot}"),
        };
        if (LoadGameFile(name, title) && slot == -1) ShowToast("已快速读取");
    }

    private bool LoadGameFile(string name, string title)
    {
        var path = Path.Combine(SaveDir, $"{name}.json");
        if (!File.Exists(path))
        {
            ShowPanel("读档", new TextBlock { Text = $"{title} 是空的。" });
            return false;
        }
        try
        {
            var state = JsonSerializer.Deserialize<SaveState>(File.ReadAllText(path));
            if (state == null) throw new InvalidOperationException("存档为空");
            RestoreState(state);
            return true;
        }
        catch (Exception ex)
        {
            ShowPanel("读档失败", new TextBlock { Text = ex.Message });
            return false;
        }
    }

    private void RestoreState(SaveState state)
    {
        _rollback.Clear();
        _suppressSnapshot = false;
        ApplyState(state);
        _ = RunAsync();
    }

    private void ApplyState(SaveState state)
    {
        StopTitleBgm();
        _running = false;
        _advance?.TrySetResult(true);
        _advance = null;
        _typeGeneration++;
        _typing = false;
        _typingWait = null;
        _fastForward = false;
        _autoTimer?.Stop();
        StopVoice();
        _choiceTcs?.TrySetResult(true);
        _choiceTcs = null;
        _inChoice = false;
        SpriteLayer.Children.Clear();
        ShadowLayer.Children.Clear();
        _sprites.Clear();
        _spritePositions.Clear();
        _spriteSizes.Clear();
        _spriteShadows.Clear();
        _speaker = null;
        _flags.Clear();
        foreach (var (key, value) in state.Flags) _flags[key] = value;
        _history.Clear();
        _history.AddRange(state.History);
        _historyVoices.Clear();
        _historyVoices.AddRange(state.HistoryVoices ?? new List<string>());
        while (_historyVoices.Count < _history.Count) _historyVoices.Add("");
        _lastHistoryStamp = _history.LastOrDefault(line => line.StartsWith("◆ ", StringComparison.Ordinal))?[2..];
        _panelAutoSuspended = false;
        _seenCharacters.Clear();
        foreach (var name in state.SeenCharacters)
            if (CharacterProfiles.ContainsKey(name)) _seenCharacters.Add(name);
        _lastSeenCharacter = _seenCharacters.FirstOrDefault();
        foreach (var bg in _bgLayers)
        {
            bg.BeginAnimation(OpacityProperty, null);
            bg.Opacity = 0;
            bg.Source = null;
        }
        _currentBg = null;
        StopBgm();
        if (!string.IsNullOrWhiteSpace(state.Bg)) SetBackground(state.Bg, 0.01);
        CgLayer.BeginAnimation(OpacityProperty, null);
        CgLayer.Visibility = Visibility.Collapsed;
        CgLayer.Opacity = 0;
        CgImage.Source = null;
        _currentCg = null;
        if (!string.IsNullOrWhiteSpace(state.Cg))
        {
            var cg = LoadImage(state.Cg);
            if (cg != null)
            {
                CgImage.Source = cg;
                CgLayer.Visibility = Visibility.Visible;
                CgLayer.Opacity = 1;
                _currentCg = state.Cg;
                UnlockImage(state.Cg);
            }
        }
        foreach (var sprite in state.Sprites)
        {
            var img = new Image
            {
                Source = LoadImage(sprite.Src),
                Width = sprite.Width,
                Height = sprite.Height,
                Stretch = Stretch.Uniform,
                Tag = sprite.Src,
                Opacity = 1,
            };
            Canvas.SetLeft(img, sprite.X);
            Canvas.SetTop(img, sprite.Y);
            SpriteLayer.Children.Add(img);
            _sprites[sprite.Id] = img;
            MarkCharacterSeen(sprite.Id);
            _spritePositions[sprite.Id] = $"({sprite.X},{sprite.Y})";
            _spriteSizes[sprite.Id] = (sprite.Width, sprite.Height);
            UnlockImage(sprite.Src);
        }
        ArrangeSprites(false);
        if (state.Bgm != null && state.Bgm.Src.Length > 0)
        {
            try { PlayBgm(state.Bgm.Src, state.Bgm.Vol, state.Bgm.Loop, 0.2); } catch { }
        }
        _ip = Math.Clamp(state.Ip, 0, Math.Max(0, (_data?.Nodes.Count ?? 1) - 1));
        _currentNode = _ip;
        _currentAct = ActIndexFor(_ip);
        if (_currentAct >= 0 && _data != null)
        {
            ActLabel.Text = _data.Meta.Acts[_currentAct].Name;
            ActBadge.Visibility = Visibility.Visible;
        }
        else
        {
            ActLabel.Text = "";
            ActBadge.Visibility = Visibility.Collapsed;
        }
        TitleScreen.Visibility = Visibility.Collapsed;
        EndScreen.Visibility = Visibility.Collapsed;
        Hud.Visibility = Visibility.Visible;
        Hud.Opacity = 1;
        _hudHidden = false;
        Mouse.OverrideCursor = null;
        ResetHudIdle();
        PanelOverlay.Visibility = Visibility.Collapsed;
        DialogBox.Visibility = Visibility.Collapsed;
        ChoicePanel.Visibility = Visibility.Collapsed;
        ChoicePanel.Children.Clear();
    }

    private void UpdateAutoButton() => AutoButton.Content = _auto ? "自动·开" : "自动";

    private void Auto_Click(object sender, RoutedEventArgs e)
    {
        _auto = !_auto;
        UpdateAutoButton();
        if (_auto) ScheduleAuto();
        else _autoTimer?.Stop();
    }

    private void ShowPanel(string title, UIElement body)
    {
        if (!_panelAutoSuspended && _auto)
        {
            _panelAutoSuspended = true;
            _auto = false;
            _autoTimer?.Stop();
            UpdateAutoButton();
        }
        _galleryViewOpen = false;
        _galleryFullOpen = false;
        GalleryFull.Visibility = Visibility.Collapsed;
        PanelContent.Children.Clear();
        PanelContent.Children.Add(new TextBlock
        {
            Text = title,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 30,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Margin = new Thickness(0, 0, 0, 18),
        });
        PanelContent.Children.Add(body);
        PanelOverlay.Visibility = Visibility.Visible;
        Mouse.OverrideCursor = null;
    }

    /// <summary>Esc 统一入口：关闭当前面板，或打开存档/读档/设置等系统菜单。</summary>
    public bool HandleEscape()
    {
        if (_galleryFullOpen)
        {
            CloseGalleryFull();
            return true;
        }
        if (PanelOverlay.Visibility == Visibility.Visible)
        {
            ClosePanel();
            return true;
        }
        ShowPauseMenu();
        return true;
    }

    private void ClosePanel()
    {
        PanelOverlay.Visibility = Visibility.Collapsed;
        _galleryViewOpen = false;
        _galleryFullOpen = false;
        GalleryFull.Visibility = Visibility.Collapsed;
        if (_panelAutoSuspended)
        {
            _panelAutoSuspended = false;
            _auto = true;
            UpdateAutoButton();
            if (_running) ScheduleAuto();
        }
        if (_running) ShowHud();
    }

    private void ShowPauseMenu()
    {
        var layout = new Grid { Width = 920 };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(560) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        var panel = new StackPanel();
        Grid.SetColumn(panel, 0);
        layout.Children.Add(panel);
        panel.Children.Add(new TextBlock
        {
            Text = "按 Esc 返回游戏 · 面板空白处也可以关闭 · Shift 长按跳过 · Ctrl 长按自动",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 16,
            Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC6, 0xDD)),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 20),
        });

        void AddButton(string label, Action action, bool primary = false)
        {
            var foreground = new SolidColorBrush(primary
                ? Color.FromRgb(0xFF, 0xD7, 0x9A)
                : Colors.White);
            var content = new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 28,
                FontWeight = FontWeights.SemiBold,
                Foreground = foreground,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            content.SetValue(TextOptions.TextRenderingModeProperty, TextRenderingMode.Grayscale);
            var button = new Button
            {
                Content = content,
                Width = 520,
                Height = 66,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 10),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 28,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Foreground = foreground,
                Background = new SolidColorBrush(primary
                    ? Color.FromRgb(0x2A, 0x24, 0x1A)
                    : Color.FromRgb(0x1A, 0x24, 0x33)),
                BorderBrush = new SolidColorBrush(primary
                    ? Color.FromRgb(0xFF, 0xCF, 0x87)
                    : Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
            };
            button.Click += (_, _) => action();
            button.MouseEnter += (_, _) => button.Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(0xFF, 0xC5, 0x6B),
                BlurRadius = 22,
                ShadowDepth = 0,
                Opacity = 0.85,
            };
            button.MouseLeave += (_, _) => button.Effect = null;
            panel.Children.Add(button);
        }

        AddButton("继续游戏", ClosePanel, true);
        if (_running)
        {
            AddButton("存档", () => ShowSlots(true));
            AddButton("读档", () => ShowSlots(false));
            AddButton("设置", () => Settings_Click(this, new RoutedEventArgs()));
            AddButton("返回标题", () =>
            {
                if (MessageBox.Show("返回标题？未保存的当前进度会丢失。", "返回标题",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                ClosePanel();
                BackTitleButton_Click(this, new RoutedEventArgs());
            });
        }
        else if (TitleScreen.Visibility == Visibility.Visible)
        {
            AddButton("设置", () => Settings_Click(this, new RoutedEventArgs()));
        }
        else if (EndScreen.Visibility == Visibility.Visible)
        {
            AddButton("返回标题", () =>
            {
                ClosePanel();
                BackTitleButton_Click(this, new RoutedEventArgs());
            });
            AddButton("设置", () => Settings_Click(this, new RoutedEventArgs()));
        }
        AddButton("退出游戏", () =>
        {
            if (MessageBox.Show("确定退出游戏？", "退出游戏",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Window.GetWindow(this)?.Close();
        });

        var seen = CharacterProfiles.Keys
            .Where(name => _seenCharacters.Contains(name))
            .ToList();
        var profileStack = new StackPanel();
        if (seen.Count == 0)
        {
            profileStack.Children.Add(new TextBlock
            {
                Text = "人物档案",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                Margin = new Thickness(2, 0, 0, 10),
            });
            profileStack.Children.Add(new TextBlock
            {
                Text = "尚未有角色出场",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 18,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                Margin = new Thickness(2, 12, 0, 0),
            });
            profileStack.Children.Add(new TextBlock
            {
                Text = "继续剧情后，出场过的角色会出现在这里。",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 22,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                Margin = new Thickness(2, 10, 0, 0),
            });
        }
        else
        {
            var index = Math.Max(0, seen.IndexOf(_lastSeenCharacter ?? seen[0]));
            var portrait = new Image { Height = 285, Stretch = Stretch.Uniform };
            var nameText = new TextBlock
            {
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD7, 0x9A)),
                Margin = new Thickness(2, 12, 0, 0),
            };
            var roleText = new TextBlock
            {
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0xB8, 0xC6, 0xDD)),
                Margin = new Thickness(2, 3, 0, 0),
            };
            var introText = new TextBlock
            {
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 14,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 24,
                Foreground = new SolidColorBrush(Color.FromRgb(0xD8, 0xE2, 0xF2)),
                Margin = new Thickness(2, 12, 0, 0),
            };
            void UpdateProfile()
            {
                var name = seen[Math.Clamp(index, 0, seen.Count - 1)];
                var profile = CharacterProfiles[name];
                portrait.Source = LoadImage($"ui/bust_{profile.Bust}.png");
                nameText.Text = name;
                roleText.Text = profile.Role;
                introText.Text = profile.Intro;
            }
            UpdateProfile();

            var prev = new Button { Content = "‹", Width = 34, Height = 30, FontSize = 18, Margin = new Thickness(0, 0, 4, 0) };
            var next = new Button { Content = "›", Width = 34, Height = 30, FontSize = 18 };
            prev.Click += (_, _) =>
            {
                index = (index - 1 + seen.Count) % seen.Count;
                UpdateProfile();
            };
            next.Click += (_, _) =>
            {
                index = (index + 1) % seen.Count;
                UpdateProfile();
            };
            var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock
            {
                Text = "人物档案",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                VerticalAlignment = VerticalAlignment.Center,
            });
            var arrows = new StackPanel { Orientation = Orientation.Horizontal };
            arrows.Children.Add(prev);
            arrows.Children.Add(next);
            Grid.SetColumn(arrows, 1);
            header.Children.Add(arrows);
            profileStack.Children.Add(header);
            profileStack.Children.Add(portrait);
            profileStack.Children.Add(nameText);
            profileStack.Children.Add(roleText);
            profileStack.Children.Add(introText);
        }
        var profileCard = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0x99, 0x0A, 0x10, 0x18)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xCF, 0x87)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(14),
            Margin = new Thickness(24, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = profileStack,
        };
        Grid.SetColumn(profileCard, 1);
        layout.Children.Add(profileCard);
        ShowPanel("系统菜单", layout);
    }

    private void PanelOverlay_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, PanelOverlay)) return;
        ClosePanel();
    }

    private List<string> GalleryImageSources()
    {
        if (_data == null) return new List<string>();
        return _data.Nodes
            .Where(n => n.T is "bg" or "show" or "cg")
            .Where(n => !n.Anim)
            .Select(n => n.Src)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Where(s => s!.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                        || s.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                        || s.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                        || s.EndsWith(".webp", StringComparison.OrdinalIgnoreCase))
            .Select(s => s!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsBackgroundSource(string src)
        => src.StartsWith("bg/", StringComparison.OrdinalIgnoreCase);

    private static bool IsCgSource(string src)
        => src.StartsWith("cg/", StringComparison.OrdinalIgnoreCase);

    private void RouteButton_Click(object sender, RoutedEventArgs e) => ShowRoutePanel();

    private void ShowRoutePanel()
    {
        if (_data == null) return;
        var labels = _data.Labels.OrderBy(pair => pair.Value).ToList();
        var body = new StackPanel { Width = 900 };
        var visitedScenes = 0;
        var currentAct = int.MinValue;
        var takenChoices = new HashSet<string>(_stats.Choices);
        var seenEndings = new HashSet<string>(_stats.EndingsSeen);
        var gold = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87));
        var dim = new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94));
        var textBrush = new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xE6));
        body.Children.Add(new TextBlock
        {
            Text = "点击已到达的场景可跳到该标签（会先确认）；未到达的场景只显示结构。",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            Margin = new Thickness(0, 0, 0, 10),
        });

        string LabelAt(int target)
        {
            foreach (var pair in labels)
                if (pair.Value == target) return pair.Key;
            return $"#{target}";
        }

        for (var i = 0; i < labels.Count; i++)
        {
            var name = labels[i].Key;
            var start = labels[i].Value;
            var end = i + 1 < labels.Count ? labels[i + 1].Value : _data.Nodes.Count;
            if (start >= end) continue;

            var act = ActIndexFor(start);
            if (act != currentAct)
            {
                currentAct = act;
                body.Children.Add(new TextBlock
                {
                    Text = act >= 0 ? _data.Meta.Acts[act].Name : "全剧",
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 19,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
                    Margin = new Thickness(0, body.Children.Count <= 1 ? 0 : 12, 0, 8),
                });
            }

            var nodes = new List<(int Index, GameNode Node)>();
            for (var index = start; index < end; index++) nodes.Add((index, _data.Nodes[index]));
            var visited = nodes.Any(item => _readNodes.Contains(item.Index));
            var choiceNodes = nodes.Where(item => item.Node.T == "choice").Select(item => item.Index).ToHashSet();
            if (_stats.Choices.Any(key =>
                {
                    var parts = key.Split(':');
                    return parts.Length == 2 && int.TryParse(parts[0], out var nodeIndex) && choiceNodes.Contains(nodeIndex);
                }))
                visited = true;

            var firstSay = nodes.FirstOrDefault(item => item.Node.T == "say" && !string.IsNullOrWhiteSpace(item.Node.Text));
            var ending = nodes.FirstOrDefault(item => item.Node.T == "end");
            var endingName = ending.Node?.Id;
            var endingSeen = endingName != null && seenEndings.Contains(endingName);
            if (endingSeen) visited = true;
            if (visited) visitedScenes++;

            var card = new StackPanel();
            var titleRow = new Grid();
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            titleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            titleRow.Children.Add(new TextBlock
            {
                Text = name == "start" ? "开场 · start" : $"#{name}",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = visited ? gold : textBrush,
            });
            var status = new TextBlock
            {
                Text = visited ? "已到达 · 点击跳转" : "未到达",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = visited ? gold : dim,
            };
            Grid.SetColumn(status, 1);
            titleRow.Children.Add(status);
            card.Children.Add(titleRow);

            var preview = firstSay.Node == null ? "（没有台词）" : TextTags.Strip(firstSay.Node.Text);
            if (!string.IsNullOrWhiteSpace(firstSay.Node?.Who)) preview = $"{firstSay.Node.Who}：{preview}";
            card.Children.Add(new TextBlock
            {
                Text = Shorten(preview, 52),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                Margin = new Thickness(0, 5, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            foreach (var (nodeIndex, node) in nodes.Where(item => item.Node.T == "choice"))
            {
                var options = node.Options ?? new List<ChoiceOption>();
                for (var optionIndex = 0; optionIndex < options.Count; optionIndex++)
                {
                    var option = options[optionIndex];
                    var taken = takenChoices.Contains($"{nodeIndex}:{optionIndex}");
                    var condition = option.Cond != null ? "  ·  条件" : "";
                    card.Children.Add(new TextBlock
                    {
                        Text = $"{(taken ? "✓" : "·")} {TextTags.Strip(option.Text)} → {LabelAt(option.Target)}{condition}",
                        FontFamily = new FontFamily("Microsoft YaHei UI"),
                        FontSize = 13,
                        Foreground = taken ? gold : textBrush,
                        Margin = new Thickness(14, 4, 0, 0),
                    });
                }
            }

            foreach (var (_, jump) in nodes.Where(item => item.Node.T == "jump"))
            {
                card.Children.Add(new TextBlock
                {
                    Text = $"→ {LabelAt(jump.Target)}",
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 13,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                    Margin = new Thickness(14, 4, 0, 0),
                });
            }

            if (endingName != null)
            {
                card.Children.Add(new TextBlock
                {
                    Text = $"★ 结局：{endingName}   ·   {(endingSeen ? "已看到" : "未看到")}",
                    FontFamily = new FontFamily("Microsoft YaHei UI"),
                    FontSize = 13,
                    Foreground = endingSeen ? gold : dim,
                    Margin = new Thickness(14, 5, 0, 0),
                });
            }

            var cardBorder = new Border
            {
                Width = 900,
                Background = visited
                    ? new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xCF, 0x87))
                    : new SolidColorBrush(Color.FromRgb(0x12, 0x1A, 0x26)),
                BorderBrush = visited
                    ? new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xCF, 0x87))
                    : new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 8),
                Child = card,
            };

            if (visited)
            {
                var jump = new Button
                {
                    Content = cardBorder,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(0),
                    Cursor = Cursors.Hand,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    FocusVisualStyle = null,
                };
                jump.Click += (_, _) => ShowRouteConfirm(name, start);
                AutomationProperties.SetName(jump, $"跳到 {name}");
                body.Children.Add(jump);
            }
            else
            {
                body.Children.Add(cardBorder);
            }
        }

        ShowPanel($"分支路线   ·   {visitedScenes} / {labels.Count}", body);
    }

    private void ShowRouteConfirm(string name, int start)
    {
        var body = new StackPanel { Width = 900 };
        body.Children.Add(new TextBlock
        {
            Text = $"从 #{name} 重新开始？",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
        });
        body.Children.Add(new TextBlock
        {
            Text = "会以新状态从该场景开始，不继承之前的变量；已读、鉴赏和成就记录会保留。",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 15,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            Margin = new Thickness(0, 10, 0, 0),
        });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 24, 0, 0) };
        var go = new Button
        {
            Content = "跳转",
            Width = 180,
            Height = 52,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 19,
            Foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x0C, 0x04)),
            Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 12, 0),
        };
        go.Click += (_, _) =>
        {
            PanelOverlay.Visibility = Visibility.Collapsed;
            StartAt(start);
        };
        row.Children.Add(go);
        var cancel = new Button
        {
            Content = "取消",
            Width = 140,
            Height = 52,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 17,
            Foreground = new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xE6)),
            Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x24, 0x33)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
        };
        cancel.Click += (_, _) => ShowRoutePanel();
        row.Children.Add(cancel);
        body.Children.Add(row);
        ShowPanel("确认跳转", body);
    }

    private void AchievementButton_Click(object sender, RoutedEventArgs e)
    {
        CheckAchievements(false);
        var sources = GalleryImageSources();
        var galleryUnlocked = sources.Count(src => _gallerySeen.Contains(src));
        var cgTotal = sources.Count(IsCgSource);
        var cgUnlocked = sources.Count(src => IsCgSource(src) && _gallerySeen.Contains(src));
        var body = new StackPanel { Width = 900 };
        var statsWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 16) };

        void AddStat(string label, string value)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = value,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            });
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
                Margin = new Thickness(0, 2, 0, 0),
            });
            statsWrap.Children.Add(new Border
            {
                Width = 282,
                Height = 60,
                Margin = new Thickness(0, 0, 10, 4),
                Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x24, 0x33)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 0, 16, 0),
                Child = stack,
            });
        }

        var endingTotal = _data?.Nodes
            .Where(node => node.T == "end")
            .Select(node => node.Id ?? "END")
            .Distinct()
            .Count() ?? 0;
        var endingSeen = _stats.EndingsSeen.Distinct().Count();
        AddStat("已读台词", _readNodes.Count.ToString());
        AddStat("鉴赏收集", $"{galleryUnlocked} / {sources.Count}");
        AddStat("CG", $"{cgUnlocked} / {cgTotal}");
        AddStat(_stats.NgPlus ? "通关次数 · 二周目" : "通关次数 · 一周目", _stats.Endings.ToString());
        AddStat("结局", $"{endingSeen} / {endingTotal}");
        AddStat("成就", $"{_stats.Achievements.Count} / {Achievements.Length}");
        body.Children.Add(statsWrap);
        body.Children.Add(new TextBlock
        {
            Text = "成就",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Margin = new Thickness(0, 0, 0, 8),
        });

        foreach (var achievement in Achievements)
        {
            var unlocked = _stats.Achievements.Contains(achievement.Id);
            var row = new Grid { Width = 860, Height = 40 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = new TextBlock
            {
                Text = unlocked ? achievement.Icon : "🔒",
                FontSize = 20,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = unlocked
                    ? new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87))
                    : new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94)),
            };
            row.Children.Add(icon);
            var info = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = achievement.Name,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = unlocked
                    ? new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF))
                    : new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            });
            info.Children.Add(new TextBlock
            {
                Text = achievement.Description,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94)),
                Margin = new Thickness(0, 2, 0, 0),
            });
            Grid.SetColumn(info, 1);
            row.Children.Add(info);
            body.Children.Add(new Border
            {
                Width = 900,
                Height = 50,
                Margin = new Thickness(0, 0, 0, 2),
                Background = unlocked
                    ? new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xCF, 0x87))
                    : new SolidColorBrush(Color.FromRgb(0x12, 0x1A, 0x26)),
                BorderBrush = unlocked
                    ? new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xCF, 0x87))
                    : new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 0, 16, 0),
                Child = row,
            });
        }

        ShowPanel("成就与收集", body);
    }

    private void GalleryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_data == null) return;
        var sources = GalleryImageSources();
        var body = new StackPanel();
        var header = new Grid { Width = 900, Margin = new Thickness(0, 0, 0, 18) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tabs = new WrapPanel();
        var countText = new TextBlock
        {
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 16,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        Grid.SetColumn(countText, 1);
        header.Children.Add(tabs);
        header.Children.Add(countText);
        body.Children.Add(header);

        var grid = new WrapPanel();
        body.Children.Add(grid);

        var filter = "all";
        var cards = new List<(UIElement Element, bool IsBg, bool IsCg, bool Unlocked)>();
        var tabButtons = new List<(string Key, Button Button)>();
        var gold = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87));
        var dim = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        var text = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF));

        void UpdateTabs()
        {
            foreach (var (key, button) in tabButtons)
            {
                var selected = key == filter;
                button.Foreground = selected ? gold : text;
                button.BorderBrush = selected ? gold : dim;
                button.Background = selected
                    ? new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xCF, 0x87))
                    : new SolidColorBrush(Color.FromRgb(0x1A, 0x24, 0x33));
            }
        }

        void UpdateFilter()
        {
            var visible = cards.Where(card =>
                filter == "all"
                || (filter == "bg" && card.IsBg)
                || (filter == "cg" && card.IsCg)
                || (filter == "char" && !card.IsBg && !card.IsCg)).ToList();
            foreach (var card in cards)
                card.Element.Visibility = visible.Contains(card) ? Visibility.Visible : Visibility.Collapsed;
            var unlocked = visible.Count(card => card.Unlocked);
            countText.Text = $"已解锁 {unlocked} / {visible.Count}";
        }

        foreach (var (key, label) in new[] { ("all", "全部"), ("bg", "背景"), ("char", "角色"), ("cg", "CG") })
        {
            var button = new Button
            {
                Content = label,
                Width = 104,
                Height = 40,
                Margin = new Thickness(0, 0, 8, 0),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 16,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
            };
            button.Click += (_, _) =>
            {
                filter = key;
                UpdateTabs();
                UpdateFilter();
            };
            tabButtons.Add((key, button));
            tabs.Children.Add(button);
        }

        foreach (var source in sources)
        {
            var src = source!;
            var isUnlocked = _gallerySeen.Contains(src);
            var card = new StackPanel { Width = 290, Margin = new Thickness(0, 0, 4, 16) };
            var frame = new Border
            {
                Width = 290,
                Height = 163,
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0F, 0x17)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
            };
            var bitmap = isUnlocked ? LoadImage(src) : null;
            frame.Child = bitmap != null
                ? new Image { Source = bitmap, Stretch = Stretch.UniformToFill }
                : LockedGalleryCard();
            card.Children.Add(frame);
            card.Children.Add(new TextBlock
            {
                Text = isUnlocked ? PrettyGalleryName(src) : "???",
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 15,
                Foreground = isUnlocked
                    ? new SolidColorBrush(Color.FromRgb(0xC7, 0xD2, 0xE6))
                    : new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94)),
                Margin = new Thickness(0, 6, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });

            UIElement element = card;
            if (isUnlocked)
            {
                var button = new Button
                {
                    Content = card,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(0),
                    Cursor = Cursors.Hand,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    FocusVisualStyle = null,
                };
                button.Click += (_, _) =>
                {
                    var items = GalleryImageSources()
                        .Where(item => _gallerySeen.Contains(item))
                        .Where(item => filter == "all"
                                       || (filter == "bg" && IsBackgroundSource(item))
                                       || (filter == "cg" && IsCgSource(item))
                                       || (filter == "char" && !IsBackgroundSource(item) && !IsCgSource(item)))
                        .ToList();
                    ShowGalleryImage(src, items);
                };
                AutomationProperties.SetName(button, PrettyGalleryName(src));
                element = button;
            }
            cards.Add((element, IsBackgroundSource(src), IsCgSource(src), isUnlocked));
            grid.Children.Add(element);
        }

        if (sources.Count == 0)
            grid.Children.Add(new TextBlock { Text = "还没有可鉴赏的背景或立绘。", Foreground = Brushes.Gray });
        UpdateTabs();
        UpdateFilter();
        ShowPanel("CG 鉴赏", body);
    }

    private static UIElement LockedGalleryCard()
    {
        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        stack.Children.Add(new TextBlock
        {
            Text = "🔒",
            FontSize = 34,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94)),
        });
        stack.Children.Add(new TextBlock
        {
            Text = "未解锁",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(0x6B, 0x78, 0x94)),
            Margin = new Thickness(0, 4, 0, 0),
        });
        return stack;
    }

    private static string PrettyGalleryName(string src)
    {
        var name = Path.GetFileNameWithoutExtension(src);
        var prefix = src.StartsWith("bg/", StringComparison.OrdinalIgnoreCase)
            ? "背景"
            : src.StartsWith("cg/", StringComparison.OrdinalIgnoreCase)
                ? "CG"
                : "角色";
        return $"{prefix} · {name}";
    }

    private void ShowGalleryImage(string src, List<string>? items = null)
    {
        if (items == null || items.Count == 0)
            items = GalleryImageSources().Where(item => _gallerySeen.Contains(item)).ToList();
        if (items.Count == 0) return;
        _galleryViewItems = items;
        var index = items.IndexOf(src);
        if (index >= 0) _galleryViewIndex = index;
        if (_galleryViewIndex < 0 || _galleryViewIndex >= items.Count) _galleryViewIndex = 0;
        src = items[_galleryViewIndex];

        var bitmap = LoadImage(src);
        if (bitmap == null) return;
        var grid = new Grid { Width = 900, Height = 506 };
        grid.Children.Add(new Border
        {
            Width = 900,
            Height = 506,
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0F, 0x17)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Child = new Image { Source = bitmap, Stretch = Stretch.Uniform },
        });

        if (items.Count > 1)
        {
            var prev = GalleryNavButton("‹", () => NavigateGallery(-1));
            prev.HorizontalAlignment = HorizontalAlignment.Left;
            prev.Margin = new Thickness(12, 0, 0, 0);
            var next = GalleryNavButton("›", () => NavigateGallery(1));
            next.HorizontalAlignment = HorizontalAlignment.Right;
            next.Margin = new Thickness(0, 0, 12, 0);
            grid.Children.Add(prev);
            grid.Children.Add(next);
        }

        var stack = new StackPanel();
        stack.Children.Add(grid);
        var hint = items.Count > 1 ? "   ·   ← / → 切换" : "";
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0),
        };
        footer.Children.Add(new TextBlock
        {
            Text = $"{PrettyGalleryName(src)}   ·   {_galleryViewIndex + 1} / {items.Count}{hint}   ·   点击空白处关闭",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var fullButton = new Button
        {
            Content = "全屏",
            Height = 30,
            Padding = new Thickness(14, 0, 14, 0),
            Margin = new Thickness(16, 0, 0, 0),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87)),
            Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x24, 0x33)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
        };
        fullButton.Click += (_, _) => OpenGalleryFull(src);
        AutomationProperties.SetName(fullButton, "全屏查看");
        footer.Children.Add(fullButton);
        stack.Children.Add(footer);
        ShowPanel("CG 鉴赏", stack);
        _galleryViewOpen = true;
    }

    private void OpenGalleryFull(string src)
    {
        if (_galleryViewItems.Count == 0) return;
        var index = _galleryViewItems.IndexOf(src);
        if (index >= 0) _galleryViewIndex = index;
        if (_galleryViewIndex < 0 || _galleryViewIndex >= _galleryViewItems.Count) _galleryViewIndex = 0;
        UpdateGalleryFull();
        GalleryFull.Visibility = Visibility.Visible;
        _galleryFullOpen = true;
    }

    private void UpdateGalleryFull()
    {
        if (_galleryViewItems.Count == 0) return;
        var src = _galleryViewItems[_galleryViewIndex];
        var bitmap = LoadImage(src);
        if (bitmap == null) return;
        GalleryFullImage.Source = bitmap;
        GalleryFullCaption.Text =
            $"{PrettyGalleryName(src)}   ·   {_galleryViewIndex + 1} / {_galleryViewItems.Count}   ·   ← / → 切换   ·   点击空白处关闭";
        var multiple = _galleryViewItems.Count > 1;
        GalleryFullPrev.Visibility = multiple ? Visibility.Visible : Visibility.Collapsed;
        GalleryFullNext.Visibility = multiple ? Visibility.Visible : Visibility.Collapsed;
    }

    private void GalleryFullNav(int delta)
    {
        if (!_galleryFullOpen || _galleryViewItems.Count == 0) return;
        _galleryViewIndex = (_galleryViewIndex + delta + _galleryViewItems.Count) % _galleryViewItems.Count;
        UpdateGalleryFull();
    }

    private void CloseGalleryFull()
    {
        if (!_galleryFullOpen) return;
        _galleryFullOpen = false;
        GalleryFull.Visibility = Visibility.Collapsed;
        if (_galleryViewItems.Count > 0)
            ShowGalleryImage(_galleryViewItems[_galleryViewIndex], _galleryViewItems);
    }

    private void GalleryFullPrev_Click(object sender, RoutedEventArgs e) => GalleryFullNav(-1);

    private void GalleryFullNext_Click(object sender, RoutedEventArgs e) => GalleryFullNav(1);

    private void GalleryFullClose_Click(object sender, RoutedEventArgs e) => CloseGalleryFull();

    private void GalleryFull_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, GalleryFull) || e.OriginalSource is Image)
            CloseGalleryFull();
    }

    private static Button GalleryNavButton(string text, Action action)
    {
        var button = new Button
        {
            Content = text,
            Width = 48,
            Height = 64,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 30,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF)),
            Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x0A, 0x10, 0x18)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
        };
        button.Click += (_, _) => action();
        AutomationProperties.SetName(button, text == "‹" ? "上一张" : "下一张");
        return button;
    }

    private void NavigateGallery(int delta)
    {
        if (!_galleryViewOpen || _galleryViewItems.Count == 0) return;
        _galleryViewIndex = (_galleryViewIndex + delta + _galleryViewItems.Count) % _galleryViewItems.Count;
        ShowGalleryImage(_galleryViewItems[_galleryViewIndex], _galleryViewItems);
    }

    private void NewGamePlus_Click(object sender, RoutedEventArgs e) => StartNewGamePlus();

    private void StartNewGamePlus()
    {
        if (_data == null) return;
        ResetScene();
        foreach (var (key, value) in _persistentFlags) _flags[key] = value;
        _flags["ng_plus"] = true;
        TitleScreen.Visibility = Visibility.Collapsed;
        EndScreen.Visibility = Visibility.Collapsed;
        Hud.Visibility = Visibility.Visible;
        Hud.Opacity = 1;
        _hudHidden = false;
        Mouse.OverrideCursor = null;
        ResetHudIdle();
        _ip = _data.Labels.TryGetValue("start", out var start) ? start : 0;
        _stats.NgPlus = true;
        CheckAchievements();
        _ = RunAsync();
    }

    private void EndGame()
    {
        _running = false;
        _skip = false;
        _skipHeld = false;
        UpdateSkipButton();
        _advance?.TrySetResult(true);
        _advance = null;
        _choiceTcs?.TrySetResult(true);
        _choiceTcs = null;
        _inChoice = false;
        _rollback.Clear();
        StopVoice();
        var ending = string.IsNullOrWhiteSpace(_endingName) ? "END" : _endingName;
        if (!_stats.EndingsSeen.Contains(ending)) _stats.EndingsSeen.Add(ending);
        _stats.Endings++;
        _stats.Save(SaveDir);
        CheckAchievements();
        DialogBox.Visibility = Visibility.Collapsed;
        ChoicePanel.Visibility = Visibility.Collapsed;
        _hudTimer?.Stop();
        _hudTimer = null;
        _hudHidden = true;
        Mouse.OverrideCursor = null;
        GalleryFull.Visibility = Visibility.Collapsed;
        _galleryFullOpen = false;
        Hud.Visibility = Visibility.Collapsed;
        EndScreen.Visibility = Visibility.Visible;
        StopBgm();
        try
        {
            Directory.CreateDirectory(SaveDir);
            File.WriteAllText(Path.Combine(SaveDir, "ng_flags.json"),
                JsonSerializer.Serialize(_persistentFlags, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
        FlushState();
        UpdateTitleButtons();
    }

    private void DoFlash(double sec)
    {
        WhiteFlash.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.9, 0, TimeSpan.FromSeconds(Math.Max(0.05, sec))));
    }

    private void DoFade(double sec)
    {
        var total = Math.Max(0.1, sec);
        var keyframes = new DoubleAnimationUsingKeyFrames();
        keyframes.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        keyframes.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(total / 2))));
        keyframes.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(total))));
        BlackFade.BeginAnimation(OpacityProperty, keyframes);
    }

    private void DoShake(double sec, double strength)
    {
        var random = new Random();
        var end = DateTime.Now.AddSeconds(Math.Max(0.1, sec));
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) =>
        {
            if (DateTime.Now >= end)
            {
                timer.Stop();
                StageShake.X = 0;
                StageShake.Y = 0;
                return;
            }
            StageShake.X = (random.NextDouble() * 2 - 1) * strength;
            StageShake.Y = (random.NextDouble() * 2 - 1) * strength;
        };
        timer.Start();
    }

    private void Advance()
    {
        _autoTimer?.Stop();
        if (_typing)
        {
            if (_typingWait != null)
            {
                var wait = _typingWait;
                _typingWait = null;
                wait.TrySetResult(true);
                return;
            }
            FinishTyping();
            return;
        }
        var tcs = _advance;
        if (tcs == null) return;
        _advance = null;
        tcs.TrySetResult(true);
    }

    private void Stage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (TitleScreen.Visibility == Visibility.Visible || EndScreen.Visibility == Visibility.Visible) return;
        if (e.OriginalSource is Button) return;
        Advance();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (_galleryFullOpen)
        {
            if (e.Key == Key.Left)
            {
                GalleryFullNav(-1);
                e.Handled = true;
            }
            else if (e.Key == Key.Right)
            {
                GalleryFullNav(1);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CloseGalleryFull();
                e.Handled = true;
            }
            return;
        }
        if (PanelOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                ClosePanel();
                e.Handled = true;
                return;
            }
            if (_galleryViewOpen && e.Key == Key.Left)
            {
                NavigateGallery(-1);
                e.Handled = true;
            }
            else if (_galleryViewOpen && e.Key == Key.Right)
            {
                NavigateGallery(1);
                e.Handled = true;
            }
            return;
        }
        if (e.Key == Key.Escape)
        {
            HandleEscape();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.H)
        {
            ToggleHud();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F5)
        {
            if (PanelOverlay.Visibility == Visibility.Collapsed) QuickSave();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.F9)
        {
            if (PanelOverlay.Visibility == Visibility.Collapsed) QuickLoad();
            e.Handled = true;
            return;
        }
        if (e.Key is Key.LeftShift or Key.RightShift)
        {
            if (!_skipHeld)
            {
                _skipHeld = true;
                if (_typing) FinishTyping();
                UpdateSkipButton();
                ScheduleAuto();
            }
            e.Handled = true;
            return;
        }
        if (e.Key is Key.LeftCtrl or Key.RightCtrl)
        {
            if (!_autoHeld)
            {
                _autoHeld = true;
                _autoBeforeHold = _auto;
                _auto = true;
                UpdateAutoButton();
                ScheduleAuto();
            }
            e.Handled = true;
            return;
        }
        if (e.Key is Key.Space or Key.Enter)
        {
            Advance();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.PageUp)
        {
            Rollback();
            e.Handled = true;
        }
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (PanelOverlay.Visibility == Visibility.Visible) return;
        if (e.Delta <= 0 || (!_inChoice && _advance == null)) return;
        Rollback();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (TitleScreen.Visibility == Visibility.Visible || EndScreen.Visibility == Visibility.Visible)
        {
            Mouse.OverrideCursor = null;
            return;
        }
        if (!_running) return;
        if (_hudHidden) ShowHud();
        else ResetHudIdle();
    }

    private void ShowHud()
    {
        if (!_running) return;
        _hudHidden = false;
        Mouse.OverrideCursor = null;
        if (Hud.Visibility != Visibility.Visible)
        {
            Hud.Visibility = Visibility.Visible;
            Hud.Opacity = 0;
            Hud.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        }
        if (_currentAct >= 0) ActBadge.Visibility = Visibility.Visible;
        ResetHudIdle();
    }

    private void HideHud()
    {
        if (TitleScreen.Visibility == Visibility.Visible ||
            EndScreen.Visibility == Visibility.Visible ||
            PanelOverlay.Visibility == Visibility.Visible)
        {
            _hudHidden = false;
            _hudTimer?.Stop();
            Mouse.OverrideCursor = null;
            return;
        }
        _hudHidden = true;
        _hudTimer?.Stop();
        _hudTimer = null;
        Mouse.OverrideCursor = Cursors.None;
        ActBadge.Visibility = Visibility.Collapsed;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (!_hudHidden) return;
            Hud.Visibility = Visibility.Collapsed;
            Hud.BeginAnimation(OpacityProperty, null);
            Hud.Opacity = 1;
        };
        Hud.BeginAnimation(OpacityProperty, fade);
    }

    private void ResetHudIdle()
    {
        _hudTimer?.Stop();
        _hudTimer = null;
        if (!_settings.AutoHideHud || !_running || _hudHidden) return;
        if (PanelOverlay.Visibility == Visibility.Visible) return;
        _hudTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _hudTimer.Tick += (_, _) =>
        {
            _hudTimer?.Stop();
            if (_running && !_hudHidden && PanelOverlay.Visibility != Visibility.Visible) HideHud();
        };
        _hudTimer.Start();
    }

    private void ToggleHud()
    {
        if (!_running) return;
        if (_hudHidden) ShowHud();
        else HideHud();
    }

    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftShift or Key.RightShift)
        {
            _skipHeld = false;
            UpdateSkipButton();
            e.Handled = true;
        }
        else if (e.Key is Key.LeftCtrl or Key.RightCtrl)
        {
            if (_autoHeld)
            {
                _auto = _autoBeforeHold;
                _autoHeld = false;
                UpdateAutoButton();
                if (!_auto) _autoTimer?.Stop();
            }
            e.Handled = true;
        }
    }

    private void StartButton_Click(object sender, RoutedEventArgs e) => StartGame();
    private void ExitButton_Click(object sender, RoutedEventArgs e) => Window.GetWindow(this)?.Close();

    private void UpdateTitleButtons()
    {
        if (ContinueButton != null)
            ContinueButton.Visibility = Visibility.Visible;
        if (ChapterButton != null)
            ChapterButton.Visibility = _data is { Meta.Acts.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool HasAnySave()
    {
        if (File.Exists(Path.Combine(SaveDir, "autosave.json"))) return true;
        if (File.Exists(Path.Combine(SaveDir, "quick.json"))) return true;
        for (var slot = 1; slot <= 3; slot++)
            if (File.Exists(Path.Combine(SaveDir, $"save{slot}.json"))) return true;
        return false;
    }

    private void ContinueButton_Click(object sender, RoutedEventArgs e)
    {
        if (!HasAnySave())
        {
            ShowToast("还没有存档，请从「开始新章」进入");
            return;
        }
        var best = int.MinValue;
        var bestTime = DateTime.MinValue;
        var autoPath = Path.Combine(SaveDir, "autosave.json");
        if (File.Exists(autoPath))
        {
            bestTime = File.GetLastWriteTime(autoPath);
            best = 0;
        }
        var quickPath = Path.Combine(SaveDir, "quick.json");
        if (File.Exists(quickPath))
        {
            var time = File.GetLastWriteTime(quickPath);
            if (time > bestTime)
            {
                bestTime = time;
                best = -1;
            }
        }
        for (var slot = 1; slot <= 3; slot++)
        {
            var path = Path.Combine(SaveDir, $"save{slot}.json");
            if (!File.Exists(path)) continue;
            var time = File.GetLastWriteTime(path);
            if (time <= bestTime) continue;
            bestTime = time;
            best = slot;
        }
        if (best != int.MinValue) LoadGame(best);
    }

    private void ChapterButton_Click(object sender, RoutedEventArgs e)
    {
        if (_data == null || _data.Meta.Acts.Count == 0) return;
        var panel = new StackPanel();
        var tabs = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        Button Tab(string label, Action action)
        {
            var button = new Button
            {
                Content = label,
                Width = 120,
                Height = 42,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 17,
            };
            button.Click += (_, _) => action();
            tabs.Children.Add(button);
            return button;
        }
        Tab("章节", () => { });
        Tab("鉴赏", () => GalleryButton_Click(this, new RoutedEventArgs()));
        Tab("成就", () => AchievementButton_Click(this, new RoutedEventArgs()));
        Tab("路线", () => RouteButton_Click(this, new RoutedEventArgs()));
        panel.Children.Add(tabs);
        for (var i = 0; i < _data.Meta.Acts.Count; i++)
        {
            var act = _data.Meta.Acts[i];
            var button = new Button
            {
                Content = $"{i + 1}.  {act.Name}",
                Style = (Style)FindResource("HudButton"),
                Width = 680,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 10),
                FontSize = 20,
                Foreground = new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFF)),
                Padding = new Thickness(24, 12, 24, 12),
            };
            var node = act.Node;
            button.Click += (_, _) =>
            {
                PanelOverlay.Visibility = Visibility.Collapsed;
                StartAt(node);
            };
            panel.Children.Add(button);
        }
        panel.Children.Add(new TextBlock
        {
            Text = "从这一幕的开头重新开始；当前存档不会被覆盖。",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
            Margin = new Thickness(0, 8, 0, 0),
        });
        ShowPanel("章节选择", panel);
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        _skip = !_skip;
        _skipHeld = false;
        UpdateSkipButton();
        if (_skip && _typing) FinishTyping();
        else if (_skip) ScheduleAuto();
    }

    private void UpdateSkipButton()
    {
        if (SkipButton == null) return;
        var on = ShouldSkip;
        SkipButton.Content = on ? "跳过·开" : "跳过";
        SkipButton.BorderBrush = on
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87))
            : new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    }

    private void Menu_Click(object sender, RoutedEventArgs e) => ShowPauseMenu();

    private void Settings_Click(object sender, RoutedEventArgs e)
    {        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = "对话框样式",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA)),
            Margin = new Thickness(0, 0, 0, 8),
        });
        var themeRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 18) };
        var themeButtons = new List<(string Key, Button Button, TextBlock Text)>();
        var gold = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87));
        var dim = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        var text = new SolidColorBrush(Color.FromRgb(0xEE, 0xF1, 0xFF));
        foreach (var (key, label) in new[] { ("bottom", "底部横幅"), ("center", "居中"), ("glass", "半透明") })
        {
            var themeText = new TextBlock
            {
                Text = label,
                Foreground = text,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            TextOptions.SetTextRenderingMode(themeText, TextRenderingMode.Grayscale);
            var button = new Button
            {
                Content = themeText,
                Width = 150,
                Height = 46,
                Margin = new Thickness(0, 0, 10, 0),
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                FontSize = 17,
                Foreground = text,
                Cursor = Cursors.Hand,
                BorderThickness = new Thickness(1),
            };
            button.Click += (_, _) =>
            {
                _settings.TextTheme = key;
                SaveSettings();
                ApplyTextTheme();
                UpdateThemeButtons();
                ShowToast($"对话框：{label}");
            };
            themeButtons.Add((key, button, themeText));
            themeRow.Children.Add(button);
        }

        void UpdateThemeButtons()
        {
            foreach (var (key, button, themeText) in themeButtons)
            {
                var selected = key == _settings.TextTheme;
                button.Foreground = selected ? gold : text;
                themeText.Foreground = selected ? gold : text;
                button.BorderBrush = selected ? gold : dim;
                button.Background = selected
                    ? new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xCF, 0x87))
                    : new SolidColorBrush(Color.FromRgb(0x1A, 0x24, 0x33));
            }
        }

        UpdateThemeButtons();
        panel.Children.Add(themeRow);
        panel.Children.Add(SliderRow("文字速度（越小越快）", 6, 90, _settings.TextSpeedMs,
            value => $"{value:0} ms/字", value => { _settings.TextSpeedMs = (int)value; SaveSettings(); }, 2));
        panel.Children.Add(SliderRow("文字大小", 22, 44, _settings.TextFontSize,
            value => $"{value:0} px",
            value => { _settings.TextFontSize = (int)value; SaveSettings(); ApplyTextTheme(); }, 1));
        panel.Children.Add(SliderRow("对话框不透明度", 60, 100, _settings.TextOpacity * 100,
            value => $"{value:0}%",
            value => { _settings.TextOpacity = value / 100.0; SaveSettings(); ApplyTextTheme(); }, 5));
        panel.Children.Add(SliderRow("自动播放速度", 0.5, 2.5, _settings.AutoSpeed,
            value => $"{value:0.0}×", value => { _settings.AutoSpeed = value; SaveSettings(); }, 0.1));
        panel.Children.Add(SliderRow("主音量", 0, 100, _settings.VolumeMaster * 100,
            value => $"{value:0}%", value => { _settings.VolumeMaster = value / 100; SaveSettings(); ApplyVolumes(); }, 5));
        panel.Children.Add(SliderRow("BGM 音量", 0, 100, _settings.VolumeBgm * 100,
            value => $"{value:0}%", value => { _settings.VolumeBgm = value / 100; SaveSettings(); ApplyVolumes(); }, 5));
        panel.Children.Add(SliderRow("音效音量", 0, 100, _settings.VolumeSe * 100,
            value => $"{value:0}%", value => { _settings.VolumeSe = value / 100; SaveSettings(); ApplyVolumes(); }, 5));
        panel.Children.Add(SliderRow("语音音量", 0, 100, _settings.VolumeVoice * 100,
            value => $"{value:0}%", value => { _settings.VolumeVoice = value / 100; SaveSettings(); ApplyVolumes(); }, 5));

        var waitVoice = new CheckBox
        {
            Content = "等语音播完再自动推进",
            IsChecked = _settings.WaitVoice,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA)),
            Margin = new Thickness(0, 4, 0, 8),
            Cursor = Cursors.Hand,
        };
        waitVoice.Checked += (_, _) => { _settings.WaitVoice = true; SaveSettings(); };
        waitVoice.Unchecked += (_, _) => { _settings.WaitVoice = false; SaveSettings(); ScheduleAuto(); };
        panel.Children.Add(waitVoice);

        var autoHideHud = new CheckBox
        {
            Content = "自动隐藏 HUD（3 秒无操作，移动鼠标恢复，H 键切换）",
            IsChecked = _settings.AutoHideHud,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA)),
            Margin = new Thickness(0, 4, 0, 8),
            Cursor = Cursors.Hand,
        };
        autoHideHud.Checked += (_, _) => { _settings.AutoHideHud = true; SaveSettings(); ResetHudIdle(); };
        autoHideHud.Unchecked += (_, _) => { _settings.AutoHideHud = false; SaveSettings(); ShowHud(); };
        panel.Children.Add(autoHideHud);

        var popupSound = new CheckBox
        {
            Content = "成就解锁提示音",
            IsChecked = _settings.PopupSound,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA)),
            Margin = new Thickness(0, 4, 0, 8),
            Cursor = Cursors.Hand,
        };
        popupSound.Checked += (_, _) => { _settings.PopupSound = true; SaveSettings(); };
        popupSound.Unchecked += (_, _) => { _settings.PopupSound = false; SaveSettings(); };
        panel.Children.Add(popupSound);

        var skipUnread = new CheckBox
        {
            Content = "跳过未读文本（默认只跳过已读）",
            IsChecked = _settings.SkipUnread,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA)),
            Margin = new Thickness(0, 4, 0, 10),
            Cursor = Cursors.Hand,
        };
        skipUnread.Checked += (_, _) => { _settings.SkipUnread = true; SaveSettings(); };
        skipUnread.Unchecked += (_, _) => { _settings.SkipUnread = false; SaveSettings(); };
        panel.Children.Add(skipUnread);

        panel.Children.Add(new TextBlock
        {
            Text = "设置保存在 saves/settings.json；Shift 长按跳过，Ctrl 长按自动。文字速度和音量都在上方设置。",
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0x8E, 0x9B, 0xC4)),
        });
        ShowPanel("设置", panel);
    }

    private void ApplyTextTheme()
    {
        var fontSize = Math.Clamp(_settings.TextFontSize, 22, 44);
        DialogText.FontSize = fontSize;
        DialogText.LineHeight = Math.Round(fontSize * 1.8);
        NameText.FontSize = fontSize + 1;
        NameText.MinHeight = fontSize + 11;
        DialogText.Effect = null;
        DialogBox.Effect = new DropShadowEffect
        {
            BlurRadius = 30,
            ShadowDepth = 8,
            Opacity = 0.45,
            Color = Colors.Black,
        };
        switch (_settings.TextTheme)
        {
            case "center":
                DialogBox.HorizontalAlignment = HorizontalAlignment.Center;
                DialogBox.VerticalAlignment = VerticalAlignment.Center;
                DialogBox.Width = 1500;
                DialogBox.MinHeight = 220;
                DialogBox.Margin = new Thickness(0, 0, 0, 40);
                DialogBox.Padding = new Thickness(40, 24, 40, 30);
                DialogBox.Background = BoxBrush(0xF2, 0x0A, 0x10, 0x18);
                DialogBox.BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xCF, 0x87));
                DialogBox.BorderThickness = new Thickness(1);
                DialogBox.CornerRadius = new CornerRadius(16);
                break;
            case "glass":
                DialogBox.HorizontalAlignment = HorizontalAlignment.Stretch;
                DialogBox.VerticalAlignment = VerticalAlignment.Bottom;
                DialogBox.Width = double.NaN;
                DialogBox.MinHeight = 220;
                DialogBox.Margin = new Thickness(80, 0, 80, 44);
                DialogBox.Padding = new Thickness(50, 26, 50, 32);
                DialogBox.Background = BoxBrush(0x66, 0x07, 0x0B, 0x12);
                DialogBox.BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF));
                DialogBox.BorderThickness = new Thickness(1);
                DialogBox.CornerRadius = new CornerRadius(20);
                DialogBox.Effect = new DropShadowEffect
                {
                    BlurRadius = 24,
                    ShadowDepth = 6,
                    Opacity = 0.35,
                    Color = Colors.Black,
                };
                DialogText.Effect = new DropShadowEffect
                {
                    BlurRadius = 10,
                    ShadowDepth = 2,
                    Opacity = 0.9,
                    Color = Colors.Black,
                };
                break;
            default:
                DialogBox.HorizontalAlignment = HorizontalAlignment.Stretch;
                DialogBox.VerticalAlignment = VerticalAlignment.Bottom;
                DialogBox.Width = double.NaN;
                DialogBox.MinHeight = 240;
                DialogBox.Margin = new Thickness(120, 0, 120, 50);
                DialogBox.Padding = new Thickness(44, 28, 44, 36);
                DialogBox.Background = BoxBrush(0xD9, 0x0A, 0x10, 0x18);
                DialogBox.BorderBrush = new SolidColorBrush(Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
                DialogBox.BorderThickness = new Thickness(1);
                DialogBox.CornerRadius = new CornerRadius(12);
                break;
        }
    }

    private SolidColorBrush BoxBrush(byte baseAlpha, byte r, byte g, byte b)
    {
        var opacity = Math.Clamp(_settings.TextOpacity, 0.6, 1.0);
        return new SolidColorBrush(Color.FromArgb((byte)Math.Round(baseAlpha * opacity), r, g, b));
    }

    private static FrameworkElement SliderRow(string label, double min, double max, double value,
        Func<double, string> format, Action<double> apply, double step)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 16), MaxWidth = 660 };
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(new TextBlock
        {
            Text = label,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 18,
            Foreground = new SolidColorBrush(Color.FromRgb(0xE6, 0xED, 0xFA)),
        });
        var valueText = new TextBlock
        {
            Text = format(value),
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            FontSize = 16,
            Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xCF, 0x87)),
        };
        Grid.SetColumn(valueText, 1);
        header.Children.Add(valueText);
        stack.Children.Add(header);
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Margin = new Thickness(0, 6, 0, 0),
            SmallChange = step,
            LargeChange = step * 5,
            IsSnapToTickEnabled = step > 0,
            TickFrequency = step,
        };
        slider.ValueChanged += (_, e) =>
        {
            valueText.Text = format(e.NewValue);
            apply(e.NewValue);
        };
        stack.Children.Add(slider);
        return stack;
    }

    private void SaveSettings() => _settings.Save(SaveDir);

    private void RecordChoice(string key)
    {
        if (!_stats.Choices.Contains(key))
        {
            _stats.Choices.Add(key);
            _stats.Save(SaveDir);
        }
        CheckAchievements();
    }

    private void CheckAchievements(bool notify = true)
    {
        if (_data == null) return;
        var sources = GalleryImageSources();
        var unlocked = sources.Count(src => _gallerySeen.Contains(src));
        var newly = new List<(string Name, string Description, string Icon)>();

        void Unlock(string id, bool condition)
        {
            if (!condition || _stats.Achievements.Contains(id)) return;
            _stats.Achievements.Add(id);
            foreach (var achievement in Achievements)
            {
                if (achievement.Id != id) continue;
                newly.Add((achievement.Name, achievement.Description, achievement.Icon));
                break;
            }
        }

        Unlock("first_line", _readNodes.Count > 0);
        Unlock("first_choice", _stats.Choices.Count > 0);
        Unlock("chapter_select", _stats.ChapterStarts > 0);
        Unlock("gallery_half", sources.Count > 0 && unlocked * 2 >= sources.Count);
        Unlock("gallery_all", sources.Count > 0 && unlocked >= sources.Count);
        Unlock("ending_once", _stats.Endings > 0);
        Unlock("multi_ending", _stats.EndingsSeen.Distinct().Count() >= 2);
        var endingTotal = _data.Nodes
            .Where(node => node.T == "end")
            .Select(node => node.Id ?? "END")
            .Distinct()
            .Count();
        Unlock("all_endings", endingTotal > 1 && _stats.EndingsSeen.Distinct().Count() >= endingTotal);
        Unlock("ng_plus", _stats.NgPlus);
        Unlock("quick_save", _stats.QuickSaves > 0);
        Unlock("rollback", _stats.Rollbacks > 0);

        if (newly.Count == 0) return;
        _stats.Save(SaveDir);
        if (notify) ShowAchievementPopups(newly);
    }

    private void LoadGallery()
    {
        _gallerySeen.Clear();
        try
        {
            var path = Path.Combine(SaveDir, "gallery.json");
            if (!File.Exists(path)) return;
            var saved = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path));
            if (saved != null)
                foreach (var src in saved)
                    if (!string.IsNullOrWhiteSpace(src)) _gallerySeen.Add(src);
        }
        catch { }
    }

    private void SaveGallery()
    {
        try
        {
            Directory.CreateDirectory(SaveDir);
            File.WriteAllText(Path.Combine(SaveDir, "gallery.json"),
                JsonSerializer.Serialize(_gallerySeen.OrderBy(s => s).ToList()));
        }
        catch { }
    }

    private void UnlockImage(string? src)
    {
        if (string.IsNullOrWhiteSpace(src) || _data == null) return;
        if (!_gallerySeen.Add(src)) return;
        SaveGallery();
        CheckAchievements();
    }

    private void LoadReads()
    {
        _readNodes.Clear();
        _readDirty = false;
        _readAdded = 0;
        try
        {
            var path = Path.Combine(SaveDir, "read.json");
            if (!File.Exists(path)) return;
            var saved = JsonSerializer.Deserialize<List<int>>(File.ReadAllText(path));
            if (saved != null) foreach (var node in saved) _readNodes.Add(node);
        }
        catch { }
    }

    private void SaveReads()
    {
        if (!_readDirty) return;
        try
        {
            Directory.CreateDirectory(SaveDir);
            File.WriteAllText(Path.Combine(SaveDir, "read.json"),
                JsonSerializer.Serialize(_readNodes.OrderBy(n => n).ToList()));
            _readDirty = false;
            _readAdded = 0;
        }
        catch { }
    }

    /// <summary>窗口关闭/切回标题时落盘设置与已读记录。</summary>
    public void FlushState()
    {
        SaveSettings();
        SaveReads();
        SaveGallery();
        _stats.Save(SaveDir);
    }

    private void BackTitleButton_Click(object sender, RoutedEventArgs e)
    {
        FlushState();
        ResetScene();
        EndScreen.Visibility = Visibility.Collapsed;
        TitleScreen.Visibility = Visibility.Visible;
        Mouse.OverrideCursor = null;
        StartTitleCharacterMotion();
        StartTitleSnow();
        PlayTitleBgm();
        UpdateTitleButtons();
    }
}

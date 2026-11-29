using System.Text.Encodings.Web;
using System.Text.Json;

namespace AdvCore;

public sealed class ProjectInfo
{
    public string Slug { get; set; } = "";
    public string Dir { get; set; } = "";
    public string Title { get; set; } = "";
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;
    public string Script { get; set; } = "";
    public string StoryPath => Path.Combine(Dir, "story.adv");
    public string AssetsDir => Path.Combine(Dir, "assets");
    public string BuildDir => Path.Combine(Dir, "build-native");
}

public sealed class AssetInfo
{
    public string Rel { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string FullPath { get; set; } = "";
    public long Size { get; set; }
}

public sealed class BuildResult
{
    public bool Ok { get; set; }
    public List<Issue> Issues { get; set; } = new();
    public int Nodes { get; set; }
    public List<string> Used { get; set; } = new();
    public string OutputDir { get; set; } = "";
}

public sealed class ProjectStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public string Root { get; }
    public string ProjectsDir => Path.Combine(Root, "projects");
    public string ExportsDir => Path.Combine(Root, "exports-native");
    public string PlayerDir => Path.Combine(Root, "native", "dist", "AdvPlayer");

    public ProjectStore(string? root = null)
    {
        Root = root ?? FindRoot();
    }

    public static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "projects")) &&
                Directory.Exists(Path.Combine(dir.FullName, "native")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    public List<ProjectInfo> ListProjects()
    {
        var list = new List<ProjectInfo>();
        if (!Directory.Exists(ProjectsDir)) return list;
        foreach (var dir in Directory.GetDirectories(ProjectsDir))
        {
            var meta = Path.Combine(dir, "project.json");
            if (!File.Exists(meta)) continue;
            try
            {
                var project = Load(Path.GetFileName(dir));
                if (project != null) list.Add(project);
            }
            catch { }
        }
        return list.OrderByDescending(p => Directory.GetLastWriteTime(p.Dir)).ToList();
    }

    public ProjectInfo? Load(string slug)
    {
        var dir = Path.Combine(ProjectsDir, slug);
        if (!Directory.Exists(dir)) return null;
        var info = new ProjectInfo { Slug = slug, Dir = dir, Title = slug };
        var metaPath = Path.Combine(dir, "project.json");
        if (File.Exists(metaPath))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(metaPath));
            var root = doc.RootElement;
            if (root.TryGetProperty("title", out var title)) info.Title = title.GetString() ?? slug;
            if (root.TryGetProperty("width", out var w)) info.Width = w.GetInt32();
            if (root.TryGetProperty("height", out var h)) info.Height = h.GetInt32();
        }
        info.Script = File.Exists(info.StoryPath) ? File.ReadAllText(info.StoryPath) : "";
        return info;
    }

    public void Save(ProjectInfo project, string message)
    {
        Directory.CreateDirectory(project.Dir);
        File.WriteAllText(project.StoryPath, project.Script);
        var meta = new Dictionary<string, object>
        {
            ["title"] = project.Title,
            ["width"] = project.Width,
            ["height"] = project.Height,
            ["updated"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        };
        File.WriteAllText(Path.Combine(project.Dir, "project.json"),
            JsonSerializer.Serialize(meta, JsonOptions));
        _ = message;
    }

    public List<AssetInfo> ListAssets(ProjectInfo project)
    {
        var list = new List<AssetInfo>();
        if (!Directory.Exists(project.AssetsDir)) return list;
        foreach (var file in Directory.GetFiles(project.AssetsDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(project.AssetsDir, file).Replace('\\', '/');
            var kind = rel.Split('/')[0];
            list.Add(new AssetInfo
            {
                Rel = rel,
                Name = Path.GetFileNameWithoutExtension(file),
                Kind = kind,
                FullPath = file,
                Size = new FileInfo(file).Length,
            });
        }
        return list.OrderBy(a => a.Kind).ThenBy(a => a.Name).ToList();
    }

    public BuildResult Build(ProjectInfo project)
    {
        var assets = ListAssets(project).Select(a => a.Rel).ToList();
        var compiler = new Compiler(project.Script, assets);
        var result = compiler.Compile();
        var build = new BuildResult
        {
            Ok = result.Ok,
            Issues = result.Issues,
            Nodes = result.Data?.Nodes.Count ?? 0,
            Used = result.UsedAssets.ToList(),
        };
        if (!result.Ok || result.Data == null) return build;

        if (Directory.Exists(project.BuildDir)) Directory.Delete(project.BuildDir, true);
        Directory.CreateDirectory(project.BuildDir);
        var gameJson = Path.Combine(project.BuildDir, "game.json");
        File.WriteAllText(gameJson, JsonSerializer.Serialize(result.Data, JsonOptions));
        foreach (var rel in result.UsedAssets)
        {
            var source = Path.Combine(project.AssetsDir, rel.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(source)) continue;
            var dest = Path.Combine(project.BuildDir, "assets", rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(source, dest, true);
        }
        build.OutputDir = project.BuildDir;
        return build;
    }

    public string Export(ProjectInfo project)
    {
        var result = Build(project);
        if (!result.Ok) throw new InvalidOperationException("构建失败，请先修复剧本错误");

        var target = Path.Combine(ExportsDir, project.Slug);
        if (Directory.Exists(target)) Directory.Delete(target, true);
        CopyDirectory(project.BuildDir, target);

        if (Directory.Exists(PlayerDir))
        {
            foreach (var file in Directory.GetFiles(PlayerDir))
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
        }
        File.WriteAllText(Path.Combine(target, "启动游戏.bat"),
            "@echo off\r\nstart \"\" \"%~dp0ADVPlayer.exe\"\r\n");
        File.WriteAllText(Path.Combine(target, "README.txt"),
            $"{project.Title}\r\n\r\n双击 ADVPlayer.exe 开始游戏（原生 WPF 窗口，不依赖浏览器）。\r\n需要 .NET 8 Desktop Runtime。\r\n");
        return target;
    }

    public ProjectInfo Create(string name, string title)
    {
        var slug = SafeSlug(name);
        var dir = Path.Combine(ProjectsDir, slug);
        var counter = 2;
        while (Directory.Exists(dir)) dir = Path.Combine(ProjectsDir, $"{slug}_{counter++}");
        Directory.CreateDirectory(dir);
        foreach (var kind in new[] { "bg", "chara", "bgm", "se" })
            Directory.CreateDirectory(Path.Combine(dir, "assets", kind));

        var templates = Path.Combine(Root, "native", "templates");
        if (Directory.Exists(templates))
            CopyDirectory(templates, Path.Combine(dir, "assets"));

        var project = new ProjectInfo
        {
            Slug = Path.GetFileName(dir),
            Dir = dir,
            Title = string.IsNullOrWhiteSpace(title) ? name : title,
            Width = 1920,
            Height = 1080,
            Script = $"""
@title {(string.IsNullOrWhiteSpace(title) ? name : title)}
@size 1920 1080
@cast 凛 rin

@act 第一幕 · 开场
#start
@bg room fade=0.7
@show 凛 pos=center fade=0.4
：这是你的第一句旁白，点击继续。
凛：把 story.adv 改成你的故事吧。
@jump next

#next
凛：一个新场景就是一个 #标签；@act 会把剧情分到不同幕。
@jump after

@act 第二幕 · 之后
#after
凛：这一幕是空的，等你继续写。
@ending
""",
        };
        Save(project, "create");
        return project;
    }

    private static string SafeSlug(string name)
    {
        var chars = name.Trim().Where(c => char.IsLetterOrDigit(c) || c is '_' or '-').ToArray();
        var slug = new string(chars);
        return string.IsNullOrWhiteSpace(slug) ? "game_" + DateTimeOffset.Now.ToUnixTimeSeconds() : slug;
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(dir.Replace(source, target));
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            File.Copy(file, file.Replace(source, target), true);
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace AdvCore;

/// <summary>剧本里的一次 @show：渲染舞台时用它定位立绘。</summary>
public sealed class SceneShow
{
    public int Line { get; set; }
    public string Who { get; set; } = "";
    public string? Expr { get; set; }
    public string Pos { get; set; } = "center";
    public double Scale { get; set; }
    public bool Anim { get; set; }
    public double Fps { get; set; } = 12;
    /// <summary>这条立绘是在更早的场景里 @show 的，当前场景只是继承舞台状态。</summary>
    public bool Inherited { get; set; }
}

public sealed class SceneChoice
{
    public int Line { get; set; }
    public string Text { get; set; } = "";
    public string Target { get; set; } = "";
}

/// <summary>一个 #标签对应的场景。</summary>
public sealed class ScriptScene
{
    public string Label { get; set; } = "start";
    public int Line { get; set; } = 1;
    public int LastLine { get; set; } = 1;
    public string ActName { get; set; } = "";
    public int ActIndex { get; set; }
    public string? Background { get; set; }
    public List<string> Backgrounds { get; } = new();
    /// <summary>场景开始时应出现在舞台上的立绘（包含继承的）。</summary>
    public List<SceneShow> Shows { get; } = new();
    public List<SceneChoice> Choices { get; } = new();
    public List<string> Jumps { get; } = new();
    public List<string> DialoguePreview { get; } = new();
    public int DialogueCount { get; set; }
    public bool HasEnding { get; set; }
    public bool HasMusic { get; set; }

    public int BranchCount => Choices.Count;
    public string CharacterList => string.Join("、", Shows.Select(s => s.Who).Distinct(StringComparer.OrdinalIgnoreCase));
}

/// <summary>一幕：从 @act 到下一个 @act 之间的所有场景。</summary>
public sealed class ScriptAct
{
    public string Name { get; set; } = "";
    public int Line { get; set; } = 1;
    public List<ScriptScene> Scenes { get; } = new();

    public int DialogueCount => Scenes.Sum(s => s.DialogueCount);
    public int BranchCount => Scenes.Sum(s => s.Choices.Count);
    public bool HasEnding => Scenes.Any(s => s.HasEnding);
}

/// <summary>
/// 把 .adv 剧本解析成“幕 → 场景”的结构，供场景可视化 / 舞台站位使用。
/// 规则：
///   @act 第一幕 · 放学后     开始新的一幕
///   #标签                    开始一个新场景，归属当前幕
///   @bg / @show / @hide     更新舞台状态，供后续场景继承
///   - 「选项」 -> 标签       记录分支
///   @jump / @ending          记录跳转与结局
/// </summary>
public sealed class ScriptStructure
{
    private static readonly Regex ChoiceRegex = new("^-\\s*(.+?)\\s*->\\s*(.+?)\\s*$", RegexOptions.Compiled);

    public List<ScriptAct> Acts { get; } = new();
    public Dictionary<string, string> Cast { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, double> CastScale { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool HasExplicitActs { get; private set; }

    public IEnumerable<ScriptScene> Scenes => Acts.SelectMany(a => a.Scenes);
    public int SceneCount => Scenes.Count();
    public int DialogueCount => Scenes.Sum(s => s.DialogueCount);
    public int BranchCount => Scenes.Sum(s => s.Choices.Count);
    public int EndingCount => Scenes.Count(s => s.HasEnding);

    public ScriptScene? Find(string label) =>
        Scenes.FirstOrDefault(s => string.Equals(s.Label, label, StringComparison.OrdinalIgnoreCase));

    public string ActOf(string label) => Find(label)?.ActName ?? "";

    public static ScriptStructure Parse(string? script)
    {
        var structure = new ScriptStructure();
        var lines = (script ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var active = new Dictionary<string, SceneShow>(StringComparer.OrdinalIgnoreCase);
        var act = new ScriptAct { Name = "全剧", Line = 1 };
        structure.Acts.Add(act);
        ScriptScene? scene = null;
        string? lastBg = null;
        var actCount = 0;

        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var s = raw.Trim();
            var line = i + 1;
            if (s.Length == 0 || s.StartsWith(';') || s.StartsWith("//")) continue;

            if (IsDirective(s, "act"))
            {
                var name = StripQuotes(s[4..].Trim());
                actCount++;
                if (!structure.HasExplicitActs)
                {
                    structure.HasExplicitActs = true;
                    if (act.Scenes.Count == 0) structure.Acts.Clear();
                    else act.Name = "序章";
                }
                if (string.IsNullOrWhiteSpace(name)) name = $"第 {actCount} 幕";
                act = new ScriptAct { Name = name, Line = line };
                structure.Acts.Add(act);
                scene = null;
                continue;
            }

            if (IsDirective(s, "cast"))
            {
                var parts = s[5..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                {
                    structure.Cast[parts[0]] = parts[1];
                    foreach (var part in parts.Skip(2))
                    {
                        if (part.StartsWith("scale=", StringComparison.OrdinalIgnoreCase) &&
                            double.TryParse(part[6..], out var scale))
                            structure.CastScale[parts[0]] = scale;
                    }
                }
                continue;
            }

            if (s.StartsWith('#'))
            {
                var label = s[1..].Trim();
                if (label.Length == 0) continue;
                scene = NewScene(label, line);
                scene.Background = lastBg;
                CloneActive(active, scene);
                act.Scenes.Add(scene);
                continue;
            }

            if (scene == null)
            {
                if (!StartsSceneContent(s)) continue;
                scene = NewScene("start", 1);
                scene.Background = lastBg;
                CloneActive(active, scene);
                act.Scenes.Add(scene);
            }

            scene.LastLine = line;

            if (s.StartsWith('@'))
            {
                var body = s[1..].Trim();
                var space = body.IndexOfAny(new[] { ' ', '\t' });
                var name = (space < 0 ? body : body[..space]).ToLowerInvariant();
                var rest = space < 0 ? "" : body[(space + 1)..].Trim();
                switch (name)
                {
                    case "bg":
                    {
                        var arg = FirstToken(rest);
                        if (arg.Length > 0)
                        {
                            lastBg = arg;
                            scene.Background ??= arg;
                            if (!scene.Backgrounds.Contains(arg, StringComparer.OrdinalIgnoreCase))
                                scene.Backgrounds.Add(arg);
                        }
                        break;
                    }
                    case "show":
                    {
                        var show = ParseShow(rest, line);
                        if (show == null) break;
                        active[show.Who] = show;
                        scene.Shows.RemoveAll(x => string.Equals(x.Who, show.Who, StringComparison.OrdinalIgnoreCase));
                        scene.Shows.Add(show);
                        break;
                    }
                    case "hide":
                    {
                        var who = FirstToken(rest);
                        if (who.Length == 0) break;
                        active.Remove(who);
                        scene.Shows.RemoveAll(x => string.Equals(x.Who, who, StringComparison.OrdinalIgnoreCase));
                        break;
                    }
                    case "move":
                    {
                        var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 && active.TryGetValue(parts[0], out var moving))
                        {
                            moving.Pos = parts[1];
                            var inScene = scene.Shows.FirstOrDefault(x =>
                                string.Equals(x.Who, parts[0], StringComparison.OrdinalIgnoreCase));
                            if (inScene != null) inScene.Pos = parts[1];
                        }
                        break;
                    }
                    case "bgm":
                        scene.HasMusic = true;
                        break;
                    case "jump":
                        var target = FirstToken(rest).TrimStart('#');
                        if (target.Length > 0) scene.Jumps.Add(target);
                        break;
                    case "ending":
                        scene.HasEnding = true;
                        break;
                }
                continue;
            }

            var choice = ChoiceRegex.Match(s);
            if (choice.Success)
            {
                scene.Choices.Add(new SceneChoice
                {
                    Line = line,
                    Text = choice.Groups[1].Value.Trim(),
                    Target = choice.Groups[2].Value.Trim().TrimStart('#'),
                });
                continue;
            }
            if (s.StartsWith('-')) continue;

            scene.DialogueCount++;
            if (scene.DialoguePreview.Count < 3)
                scene.DialoguePreview.Add(PreviewLine(s));
        }

        if (structure.Acts.Count > 1 && structure.Acts[0].Scenes.Count == 0)
            structure.Acts.RemoveAt(0);
        if (structure.Acts.Count == 0)
            structure.Acts.Add(new ScriptAct { Name = "全剧" });

        for (var a = 0; a < structure.Acts.Count; a++)
        {
            foreach (var item in structure.Acts[a].Scenes)
            {
                item.ActIndex = a;
                item.ActName = structure.Acts[a].Name;
                if (item.LastLine < item.Line) item.LastLine = item.Line;
            }
        }
        return structure;

        ScriptScene NewScene(string label, int lineNumber) => new()
        {
            Label = label,
            Line = lineNumber,
            LastLine = lineNumber,
            ActName = act.Name,
            ActIndex = structure.Acts.Count - 1,
        };
    }

    private static void CloneActive(Dictionary<string, SceneShow> active, ScriptScene scene)
    {
        foreach (var show in active.Values)
        {
            scene.Shows.Add(new SceneShow
            {
                Line = show.Line,
                Who = show.Who,
                Expr = show.Expr,
                Pos = show.Pos,
                Scale = show.Scale,
                Anim = show.Anim,
                Fps = show.Fps,
                Inherited = true,
            });
        }
    }

    private static SceneShow? ParseShow(string rest, int line)
    {
        var tokens = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0) return null;
        var show = new SceneShow { Line = line, Who = tokens[0].Trim() };
        if (show.Who.Length == 0) return null;
        for (var i = 1; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var equal = token.IndexOf('=');
            if (equal < 0)
            {
                if (show.Expr == null) show.Expr = token;
                continue;
            }
            var key = token[..equal].ToLowerInvariant();
            var value = token[(equal + 1)..];
            switch (key)
            {
                case "pos":
                case "position":
                    show.Pos = value;
                    break;
                case "scale":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale))
                        show.Scale = scale;
                    break;
                case "anim":
                    show.Anim = true;
                    break;
                case "fps":
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var fps))
                        show.Fps = fps;
                    break;
            }
        }
        return show;
    }

    private static string PreviewLine(string line)
    {
        line = TextTags.Strip(line);
        var index = line.IndexOfAny(new[] { ':', '：' });
        if (index == 0) return line[1..].Trim();
        if (index < 0 || index > 24) return line;
        var who = line[..index].Trim();
        var text = line[(index + 1)..].Trim();
        return string.IsNullOrEmpty(who) ? text : $"{who}：{text}";
    }

    private static string FirstToken(string rest)
    {
        var parts = rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "" : parts[0];
    }

    private static bool IsDirective(string s, string name) =>
        s.StartsWith("@" + name, StringComparison.OrdinalIgnoreCase) &&
        (s.Length == name.Length + 1 || char.IsWhiteSpace(s[name.Length + 1]) || s[name.Length + 1] == '(');

    private static string StripQuotes(string value)
    {
        value = value.Trim();
        if (value.Length >= 2 &&
            ((value[0] == '"' && value[^1] == '"') || (value[0] == '「' && value[^1] == '」')))
            value = value[1..^1].Trim();
        return value;
    }

    private static bool StartsSceneContent(string s)
    {
        if (IsDirective(s, "bg") || IsDirective(s, "show") || IsDirective(s, "choice") || IsDirective(s, "hide"))
            return true;
        if (s.StartsWith('@') || s.StartsWith('#')) return false;
        return true;
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace AdvCore;

public sealed class Compiler
{
    private static readonly Regex TokenRegex = new(
        "\"(?:\\\\.|[^\"\\\\])*\"|“[^”]*”|「[^」]*」|『[^』]*』|\\S+",
        RegexOptions.Compiled);

    private static readonly Regex DialogueRegex = new(
        "^\\s*([^:：]{0,24})[:：]\\s*(.*)$", RegexOptions.Compiled);

    private static readonly Regex OptionRegex = new(
        "^\\s*-\\s*(.+?)\\s*->\\s*(#?\\S+)(?:\\s+(?:if|when)\\s+(.+?))?(?:\\s+lock\\s*=\\s*\"([^\"]*)\")?\\s*$",
        RegexOptions.Compiled);

    private static readonly Regex CondRegex = new(
        "^\\$?([A-Za-z_\\u4e00-\\u9fa5][\\w\\u4e00-\\u9fa5.]*)\\s*(==|!=|>=|<=|>|<)\\s*(.+)$",
        RegexOptions.Compiled);

    private static readonly Regex SetRegex = new(
        "^\\$?([A-Za-z_\\u4e00-\\u9fa5][\\w\\u4e00-\\u9fa5.]*)\\s*(\\+=|-=|=)\\s*(.+)$",
        RegexOptions.Compiled);

    private static readonly Regex VarRegex = new(
        "^\\$?([A-Za-z_\\u4e00-\\u9fa5][\\w\\u4e00-\\u9fa5.]*)$", RegexOptions.Compiled);

    private readonly string _text;
    private readonly List<string> _assets;
    private readonly Dictionary<string, List<string>> _byStem = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _byRel = new(StringComparer.OrdinalIgnoreCase);
    private readonly CompileResult _result = new();
    private readonly List<GameNode> _nodes = new();
    private readonly Dictionary<string, int> _labels = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _cast = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _castScale = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IfFrame> _ifStack = new();
    private readonly GameMeta _meta = new();
    private bool _choiceOpen;
    private int _actCount;
    private string? _currentLabel;

    private sealed class IfFrame
    {
        public GameNode If = null!;
        public readonly List<GameNode> Jumps = new();
        public int Line;
    }

    public Compiler(string text, IEnumerable<string> assets)
    {
        _text = text ?? "";
        _assets = assets.Select(a => a.Replace('\\', '/')).ToList();
        foreach (var rel in _assets)
        {
            _byRel[rel] = rel;
            var stem = Path.GetFileNameWithoutExtension(rel);
            if (!_byStem.TryGetValue(stem, out var list))
            {
                list = new List<string>();
                _byStem[stem] = list;
            }
            list.Add(rel);
        }
    }

    public CompileResult Compile()
    {
        var lines = _text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var line = i + 1;
            var s = raw.Trim();
            if (s.Length == 0 || s.StartsWith(';') || s.StartsWith("//")) continue;

            if (s.StartsWith('@'))
            {
                var body = s[1..].Trim();
                if (body.StartsWith('@')) body = body[1..].Trim();
                var m = Regex.Match(body, "^([A-Za-z_][A-Za-z0-9_]*)");
                if (!m.Success)
                {
                    Error($"无法识别的指令：{s}", line);
                    continue;
                }
                var name = m.Groups[1].Value.ToLowerInvariant();
                var rest = body[m.Length..].Trim();

                if (name is "title" or "size" or "cast" or "outline" or "act")
                {
                    Directive(name, rest, line);
                    continue;
                }
                if (name == "choice")
                {
                    i = ParseChoice(lines, i, line);
                    continue;
                }
                if (name is "if" or "elif" or "else" or "end")
                {
                    ParseIf(name, rest, line);
                    continue;
                }
                if (name == "set")
                {
                    ParseSet(rest, line);
                    continue;
                }
                Command(name, rest, line);
                continue;
            }

            if (s.StartsWith('#'))
            {
                var label = s[1..].Trim();
                if (label.Length == 0) Error("标签名不能为空", line);
                else if (label.Any(char.IsWhiteSpace)) Error($"标签名不能包含空格：{label}", line);
                else if (_labels.ContainsKey(label)) Error($"重复的标签 #{label}", line);
                else
                {
                    _labels[label] = _nodes.Count;
                    _currentLabel = label;
                }
                continue;
            }

            if (s.StartsWith('-'))
            {
                Error("选项必须写在 @choice 与 @end 之间", line);
                continue;
            }

            var dm = DialogueRegex.Match(raw);
            if (dm.Success)
            {
                var role = dm.Groups[1].Value.Trim();
                var text = dm.Groups[2].Value.Trim();
                if (role.Length > 0 && (role.Length > 16 || role.Any(ch => "，。！？；、,.!?;()（）[]【】".Contains(ch))))
                {
                    role = "";
                    text = s;
                }
                _nodes.Add(new GameNode { T = "say", Who = role, Text = text, Line = line });
            }
            else
            {
                _nodes.Add(new GameNode { T = "say", Who = "", Text = s, Line = line });
            }
        }

        foreach (var frame in _ifStack)
            Error("有未闭合的 @if（缺少 @end）", frame.Line);
        if (_choiceOpen) Error("有未闭合的 @choice（缺少 @end）", 0);

        foreach (var node in _nodes)
        {
            switch (node.T)
            {
                case "jump":
                case "if":
                    if (node.T == "jump" && node.TargetLabel is not null)
                    {
                        if (!_labels.TryGetValue(node.TargetLabel, out var target))
                            Error($"跳转目标不存在：#{node.TargetLabel}", node.Line);
                        else node.Target = target;
                    }
                    break;
                case "choice":
                    foreach (var opt in node.Options ?? new List<ChoiceOption>())
                    {
                        if (!_labels.TryGetValue(opt.TargetLabel, out var target))
                            Error($"选项「{opt.Text}」指向不存在的标签：#{opt.TargetLabel}", opt.Line);
                        else opt.Target = target;
                    }
                    break;
            }
        }

        if (_result.Issues.Any(i => i.Level == "error"))
            return _result;

        if (!_labels.ContainsKey("start") && _nodes.Count > 0)
            _labels["start"] = 0;

        _result.Data = new GameData
        {
            Meta = _meta,
            Labels = new Dictionary<string, int>(_labels),
            Nodes = _nodes,
            Cast = new Dictionary<string, string>(_cast),
        };
        return _result;
    }

    private void Directive(string name, string rest, int line)
    {
        var (args, kwargs) = Split(tokenize(rest));
        switch (name)
        {
            case "title":
                if (args.Count > 0) _meta.Title = args[0];
                break;
            case "size":
                var nums = Regex.Matches(rest, "\\d+").Select(m => int.Parse(m.Value)).ToList();
                if (nums.Count >= 2)
                {
                    _meta.Width = nums[0];
                    _meta.Height = nums[1];
                }
                break;
            case "cast":
                if (args.Count >= 2)
                {
                    _cast[args[0]] = args[1];
                    if (kwargs.TryGetValue("scale", out var scale))
                        _castScale[args[0]] = Num(scale, 0);
                }
                break;
            case "act":
            {
                _actCount++;
                var title = rest.Trim();
                if (title.Length >= 2 &&
                    ((title[0] == '"' && title[^1] == '"') || (title[0] == '「' && title[^1] == '」')))
                    title = title[1..^1].Trim();
                if (string.IsNullOrWhiteSpace(title)) title = $"第 {_actCount} 幕";
                _meta.Acts.Add(new GameAct { Name = title, Node = _nodes.Count, Line = line });
                break;
            }
        }
    }

    private void Command(string name, string rest, int line)
    {
        var (args, kwargs) = Split(tokenize(rest));

        bool Need(int n = 1)
        {
            if (args.Count >= n) return true;
            Error($"@{name} 至少需要 {n} 个参数", line);
            return false;
        }

        switch (name)
        {
            case "bg":
                if (!Need()) return;
                var bg = Resolve(args[0], "texture", line);
                if (bg != null)
                    _nodes.Add(new GameNode { T = "bg", Src = bg, Fade = Num(kwargs.GetValueOrDefault("fade"), 0.5), Line = line });
                break;

            case "cg":
                if (!Need()) return;
                var cg = Resolve(args[0], "texture", line);
                if (cg != null)
                    _nodes.Add(new GameNode { T = "cg", Src = cg, Fade = Num(kwargs.GetValueOrDefault("fade"), 0.6), Line = line });
                break;

            case "cgoff":
            case "hidecg":
                _nodes.Add(new GameNode
                {
                    T = "cgoff",
                    Fade = args.Count > 0 ? Num(args[0], 0.5) : Num(kwargs.GetValueOrDefault("fade"), 0.5),
                    Line = line,
                });
                break;

            case "show":
            {
                if (!Need()) return;
                var who = args[0];
                var expr = args.Count > 1 ? args[1] : kwargs.GetValueOrDefault("expr");
                var assetName = _cast.GetValueOrDefault(who, who);
                if (kwargs.TryGetValue("anim", out var clip))
                {
                    _nodes.Add(new GameNode
                    {
                        T = "show", Id = who, Src = $"chara/{assetName}/{clip}",
                        Pos = kwargs.GetValueOrDefault("pos") ?? kwargs.GetValueOrDefault("position") ?? "center",
                        Scale = kwargs.TryGetValue("scale", out var asv) ? Num(asv, 0) : _castScale.GetValueOrDefault(who, 0),
                        Fade = Num(kwargs.GetValueOrDefault("fade"), 0.2),
                        Anim = true, Fps = Num(kwargs.GetValueOrDefault("fps"), 12), Line = line,
                        Ease = kwargs.GetValueOrDefault("ease"),
                    });
                    break;
                }
                string? src = null;
                if (!string.IsNullOrWhiteSpace(expr))
                {
                    foreach (var pattern in new[] { $"{assetName}_{expr}", $"{assetName}/{expr}", $"{assetName}-{expr}" })
                    {
                        src = Resolve(pattern, "texture", line);
                        if (src != null) break;
                    }
                }
                src ??= Resolve(assetName, "texture", line);
                if (src == null) return;
                var scale = kwargs.TryGetValue("scale", out var sv) ? Num(sv, 0) : _castScale.GetValueOrDefault(who, 0);
                _nodes.Add(new GameNode
                {
                    T = "show", Id = who, Src = src,
                    Pos = kwargs.GetValueOrDefault("pos") ?? kwargs.GetValueOrDefault("position") ?? "center",
                    Scale = scale, Fade = Num(kwargs.GetValueOrDefault("fade"), 0.3), Line = line,
                    Ease = kwargs.GetValueOrDefault("ease"),
                });
                break;
            }

            case "hide":
                if (Need())
                    _nodes.Add(new GameNode { T = "hide", Id = args[0], Fade = Num(kwargs.GetValueOrDefault("fade"), 0.3), Line = line, Ease = kwargs.GetValueOrDefault("ease") });
                break;

            case "move":
                if (Need(2))
                    _nodes.Add(new GameNode { T = "move", Id = args[0], Pos = args[1], Dur = Num(kwargs.GetValueOrDefault("dur"), 0.3), Line = line, Ease = kwargs.GetValueOrDefault("ease") });
                break;

            case "camera":
                _nodes.Add(new GameNode
                {
                    T = "camera",
                    Scale = Num(kwargs.GetValueOrDefault("zoom"), 1),
                    Pos = $"{Num(kwargs.GetValueOrDefault("x"), 0)},{Num(kwargs.GetValueOrDefault("y"), 0)}",
                    Dur = Num(kwargs.GetValueOrDefault("dur"), 0.8),
                    Ease = kwargs.GetValueOrDefault("ease"),
                    Line = line,
                });
                break;

            case "alpha":
                if (Need(2))
                    _nodes.Add(new GameNode
                    {
                        T = "alpha",
                        Id = args[0],
                        Value = Num(args[1], 1),
                        Fade = Num(kwargs.GetValueOrDefault("fade"), 0.4),
                        Ease = kwargs.GetValueOrDefault("ease"),
                        Line = line,
                    });
                break;

            case "bgm":
                if (!Need()) return;
                var bgm = Resolve(args[0], "audio", line);
                if (bgm != null)
                    _nodes.Add(new GameNode
                    {
                        T = "bgm", Src = bgm, Vol = Num(kwargs.GetValueOrDefault("vol") ?? kwargs.GetValueOrDefault("volume"), 0.6),
                        Loop = !string.Equals(kwargs.GetValueOrDefault("loop"), "false", StringComparison.OrdinalIgnoreCase),
                        Fade = Num(kwargs.GetValueOrDefault("fade"), 1.0), Line = line,
                    });
                break;

            case "se":
                if (!Need()) return;
                var se = Resolve(args[0], "audio", line);
                if (se != null)
                    _nodes.Add(new GameNode { T = "se", Src = se, Vol = Num(kwargs.GetValueOrDefault("vol"), 0.9), Line = line });
                break;

            case "voice":
                if (!Need()) return;
                var voice = Resolve(args[0], "audio", line);
                if (voice != null)
                    _nodes.Add(new GameNode { T = "voice", Src = voice, Line = line });
                break;

            case "stopbgm":
                _nodes.Add(new GameNode { T = "stopbgm", Fade = Num(kwargs.GetValueOrDefault("fade"), 0.6), Line = line });
                break;

            case "wait":
                _nodes.Add(new GameNode { T = "wait", Sec = Num(args.Count > 0 ? args[0] : "0.5", 0.5), Line = line });
                break;

            case "click":
                _nodes.Add(new GameNode { T = "pause", Line = line });
                break;

            case "jump":
                if (Need())
                {
                    var label = args[0].TrimStart('#');
                    var node = new GameNode { T = "jump", Target = -1, TargetLabel = label, Line = line };
                    _nodes.Add(node);
                }
                break;

            case "ending":
                var endingName = args.Count > 0
                    ? string.Join(" ", args)
                    : (_currentLabel ?? "END");
                _nodes.Add(new GameNode { T = "end", Id = endingName, Line = line });
                break;

            case "flash":
                _nodes.Add(new GameNode { T = "flash", Sec = Num(args.Count > 0 ? args[0] : kwargs.GetValueOrDefault("dur"), 0.3), Line = line });
                break;

            case "shake":
                _nodes.Add(new GameNode
                {
                    T = "shake",
                    Sec = Num(args.Count > 0 ? args[0] : kwargs.GetValueOrDefault("dur"), 0.4),
                    Vol = Num(args.Count > 1 ? args[1] : kwargs.GetValueOrDefault("strength"), 18),
                    Line = line,
                });
                break;

            case "fade":
                _nodes.Add(new GameNode { T = "fade", Sec = Num(args.Count > 0 ? args[0] : kwargs.GetValueOrDefault("dur"), 0.7), Line = line });
                break;

            case "style":
            case "clearstyle":
                break;

            default:
                Error($"未知命令 @{name}", line);
                break;
        }
    }

    private int ParseChoice(string[] lines, int index, int line)
    {
        _choiceOpen = true;
        var options = new List<ChoiceOption>();
        var i = index + 1;
        for (; i < lines.Length; i++)
        {
            var s = lines[i].Trim();
            var ln = i + 1;
            if (s.Length == 0 || s.StartsWith(';') || s.StartsWith("//")) continue;
            if (s.Equals("@end", StringComparison.OrdinalIgnoreCase) || s.Equals("@end()", StringComparison.OrdinalIgnoreCase))
            {
                _choiceOpen = false;
                i++;
                break;
            }
            var m = OptionRegex.Match(lines[i]);
            if (!m.Success)
            {
                Error("选项格式应为：- \"选项文本\" -> 标签 [if 条件]", ln);
                continue;
            }
            Condition? condition = null;
            if (m.Groups[3].Success)
            {
                condition = ParseCondition(m.Groups[3].Value.Trim().Trim('(', ')'));
                if (condition == null) Error($"无法解析选项条件：{m.Groups[3].Value}", ln);
            }
            string? lockHint = null;
            if (m.Groups[4].Success)
            {
                if (condition == null) Error("lock= 只能和 if 条件一起用：- 文本 -> 标签 if 条件 lock=\"提示\"", ln);
                var hint = m.Groups[4].Value.Trim();
                lockHint = hint.Length == 0 ? "条件未满足" : hint;
            }
            options.Add(new ChoiceOption
            {
                Text = m.Groups[1].Value.Trim().Trim('"', '“', '”'),
                TargetLabel = m.Groups[2].Value.Trim().TrimStart('#'),
                Cond = condition,
                LockHint = lockHint,
                Line = ln,
            });
        }
        if (i >= lines.Length && _choiceOpen) Error("@choice 缺少 @end", line);
        if (options.Count < 2) Error("@choice 至少需要 2 个选项", line);
        if (options.Count > 5) Error("@choice 最多支持 5 个选项", line);
        _nodes.Add(new GameNode { T = "choice", Options = options, Line = line });
        return i;
    }

    private void ParseIf(string name, string rest, int line)
    {
        if (name == "end")
        {
            if (_ifStack.Count == 0) { Error("多余的 @end", line); return; }
            var frame = _ifStack[^1];
            _ifStack.RemoveAt(_ifStack.Count - 1);
            var end = _nodes.Count;
            foreach (var jump in frame.Jumps) jump.Target = end;
            if (frame.If.Target < 0) frame.If.Target = end;
            return;
        }

        if (name == "else")
        {
            if (_ifStack.Count == 0) { Error("@else 没有对应的 @if", line); return; }
            var frame = _ifStack[^1];
            var jump = new GameNode { T = "jump", Target = -1, Line = line };
            frame.Jumps.Add(jump);
            _nodes.Add(jump);
            if (frame.If.Target < 0) frame.If.Target = _nodes.Count;
            return;
        }

        if (name == "elif")
        {
            if (_ifStack.Count == 0) { Error("@elif 没有对应的 @if", line); return; }
            var frame = _ifStack[^1];
            var jump = new GameNode { T = "jump", Target = -1, Line = line };
            frame.Jumps.Add(jump);
            _nodes.Add(jump);
            if (frame.If.Target < 0) frame.If.Target = _nodes.Count;
            var cond = ParseCondition(rest.Trim().Trim('(', ')'));
            if (cond == null) { Error($"无法解析条件：{rest}", line); return; }
            var newIf = new GameNode { T = "if", Cond = cond, Target = -1, Line = line };
            frame.If = newIf;
            _nodes.Add(newIf);
            return;
        }

        var condition = ParseCondition(rest.Trim().Trim('(', ')'));
        if (condition == null) { Error($"无法解析条件：{rest}", line); return; }
        var node = new GameNode { T = "if", Cond = condition, Target = -1, Line = line };
        _nodes.Add(node);
        _ifStack.Add(new IfFrame { If = node, Line = line });
    }

    private void ParseSet(string rest, int line)
    {
        var m = SetRegex.Match(rest);
        if (!m.Success) { Error("@set 格式应为：@set 变量 = 值（或 += / -=）", line); return; }
        var varName = m.Groups[1].Value;
        if (varName.StartsWith("global.")) varName = varName[7..];
        _nodes.Add(new GameNode
        {
            T = "set", Var = varName, Op = m.Groups[2].Value,
            Value = ParseValue(m.Groups[3].Value), Line = line,
        });
    }

    private string? Resolve(string query, string want, int line)
    {
        var q = query.Replace('\\', '/').Trim();
        if (_byRel.TryGetValue(q, out var exact))
        {
            _result.UsedAssets.Add(exact);
            return exact;
        }
        var key = q;
        var dot = key.LastIndexOf('.');
        if (dot > key.LastIndexOf('/')) key = key[..dot];
        if (_byRel.TryGetValue(key, out var rel))
        {
            _result.UsedAssets.Add(rel);
            return rel;
        }
        var stem = Path.GetFileName(key);
        if (_byStem.TryGetValue(stem, out var list))
        {
            var match = list.FirstOrDefault(x => KindOf(x) == want);
            if (match != null)
            {
                _result.UsedAssets.Add(match);
                return match;
            }
        }
        var norm = Normalize(stem);
        foreach (var asset in _assets)
        {
            if (KindOf(asset) != want) continue;
            if (Normalize(Path.GetFileNameWithoutExtension(asset)) == norm)
            {
                _result.UsedAssets.Add(asset);
                return asset;
            }
        }
        var close = _assets.Where(a => KindOf(a) == want)
            .Select(a => Path.GetFileNameWithoutExtension(a))
            .Where(n => n.Contains(stem, StringComparison.OrdinalIgnoreCase) || stem.Contains(n, StringComparison.OrdinalIgnoreCase))
            .Distinct().Take(4).ToList();
        Error($"找不到{want}素材「{query}」" + (close.Count > 0 ? $"；相近素材：{string.Join("、", close)}" : ""), line);
        return null;
    }

    private static string KindOf(string rel)
    {
        var top = rel.Split('/')[0].ToLowerInvariant();
        if (new[] { "bg", "background", "chara", "character", "cg", "背景", "立绘" }.Contains(top)) return "texture";
        if (new[] { "bgm", "se", "sfx", "voice", "music", "音效", "音乐" }.Contains(top)) return "audio";
        if (top == "video") return "video";
        var ext = Path.GetExtension(rel).ToLowerInvariant();
        if (new[] { ".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".avif" }.Contains(ext)) return "texture";
        if (new[] { ".ogg", ".mp3", ".wav", ".flac", ".m4a" }.Contains(ext)) return "audio";
        if (new[] { ".mp4", ".webm", ".mov" }.Contains(ext)) return "video";
        return "other";
    }

    private static string Normalize(string s)
    {
        s = s.ToLowerInvariant();
        foreach (var ch in new[] { " ", "_", "-", "·", "・", "　" }) s = s.Replace(ch, "");
        return s;
    }

    private static Condition? ParseCondition(string text)
    {
        var m = CondRegex.Match(text);
        if (m.Success)
        {
            var v = m.Groups[1].Value;
            if (v.StartsWith("global.")) v = v[7..];
            return new Condition { Var = v, Op = m.Groups[2].Value, Value = ParseValue(m.Groups[3].Value) };
        }
        var vm = VarRegex.Match(text);
        if (vm.Success)
        {
            var v = vm.Groups[1].Value;
            if (v.StartsWith("global.")) v = v[7..];
            return new Condition { Var = v, Op = "truthy", Value = true };
        }
        return null;
    }

    private static object? ParseValue(string raw)
    {
        var s = raw.Trim();
        if (s.Length >= 2 && (s[0] is '"' or '“' or '「') && (s[^1] is '"' or '”' or '」'))
            return s[1..^1];
        if (bool.TryParse(s, out var b)) return b;
        if (s.Equals("null", StringComparison.OrdinalIgnoreCase) || s.Equals("nil", StringComparison.OrdinalIgnoreCase)) return null;
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return i;
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
        return s;
    }

    private static double Num(string? raw, double fallback)
        => double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;

    private static List<string> tokenize(string text)
        => TokenRegex.Matches(text).Select(m =>
        {
            var t = m.Value;
            if (t.Length >= 2 && "\"“‘「『".Contains(t[0]) && "\"”’」』".Contains(t[^1]))
                t = t[1..^1];
            return t;
        }).ToList();

    private static (List<string> Args, Dictionary<string, string> Kwargs) Split(List<string> tokens)
    {
        var args = new List<string>();
        var kwargs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tokens)
        {
            var m = Regex.Match(t, "^([A-Za-z_][A-Za-z0-9_]*)=(.+)$", RegexOptions.Singleline);
            if (m.Success) kwargs[m.Groups[1].Value.ToLowerInvariant()] = m.Groups[2].Value;
            else args.Add(t);
        }
        return (args, kwargs);
    }

    private void Error(string message, int line)
        => _result.Issues.Add(new Issue { Level = "error", Message = message, Line = line });
}

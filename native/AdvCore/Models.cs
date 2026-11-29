using System.Text.Json.Serialization;

namespace AdvCore;

public sealed class GameAct
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("node")] public int Node { get; set; }
    [JsonPropertyName("line")] public int Line { get; set; }
}

public sealed class GameMeta
{
    [JsonPropertyName("title")] public string Title { get; set; } = "未命名游戏";
    [JsonPropertyName("width")] public int Width { get; set; } = 1920;
    [JsonPropertyName("height")] public int Height { get; set; } = 1080;
    [JsonPropertyName("acts")] public List<GameAct> Acts { get; set; } = new();
}

public sealed class ChoiceOption
{
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonPropertyName("target")] public int Target { get; set; }
    [JsonPropertyName("cond")] public Condition? Cond { get; set; }
    /// <summary>条件不满足时仍显示为灰色锁定选项，并把这里作为原因。</summary>
    [JsonPropertyName("lock")] public string? LockHint { get; set; }
    [JsonIgnore] public string TargetLabel { get; set; } = "";
    [JsonIgnore] public int Line { get; set; }
}

public sealed class Condition
{
    [JsonPropertyName("var")] public string Var { get; set; } = "";
    [JsonPropertyName("op")] public string Op { get; set; } = "==";
    [JsonPropertyName("value")] public object? Value { get; set; }
}

public sealed class GameNode
{
    [JsonPropertyName("t")] public string T { get; set; } = "";
    [JsonPropertyName("src")] public string? Src { get; set; }
    [JsonPropertyName("who")] public string? Who { get; set; }
    [JsonPropertyName("text")] public string? Text { get; set; }
    [JsonPropertyName("fade")] public double Fade { get; set; }
    [JsonPropertyName("pos")] public string? Pos { get; set; }
    [JsonPropertyName("scale")] public double Scale { get; set; }
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("anim")] public bool Anim { get; set; }
    [JsonPropertyName("fps")] public double Fps { get; set; }
    [JsonPropertyName("dur")] public double Dur { get; set; }
    [JsonPropertyName("vol")] public double Vol { get; set; }
    [JsonPropertyName("loop")] public bool Loop { get; set; }
    [JsonPropertyName("sec")] public double Sec { get; set; }
    [JsonPropertyName("options")] public List<ChoiceOption>? Options { get; set; }
    [JsonPropertyName("target")] public int Target { get; set; }
    [JsonPropertyName("cond")] public Condition? Cond { get; set; }
    [JsonPropertyName("var")] public string? Var { get; set; }
    [JsonPropertyName("op")] public string? Op { get; set; }
    [JsonPropertyName("value")] public object? Value { get; set; }
    [JsonPropertyName("line")] public int Line { get; set; }
    [JsonPropertyName("ease")] public string? Ease { get; set; }
    [JsonIgnore] public string? TargetLabel { get; set; }
}

public sealed class GameData
{
    [JsonPropertyName("meta")] public GameMeta Meta { get; set; } = new();
    [JsonPropertyName("labels")] public Dictionary<string, int> Labels { get; set; } = new();
    [JsonPropertyName("nodes")] public List<GameNode> Nodes { get; set; } = new();
    [JsonPropertyName("cast")] public Dictionary<string, string> Cast { get; set; } = new();
}

public sealed class Issue
{
    public string Level { get; set; } = "error";
    public string Message { get; set; } = "";
    public int Line { get; set; }
}

public sealed class CompileResult
{
    public GameData? Data { get; set; }
    public List<Issue> Issues { get; } = new();
    public HashSet<string> UsedAssets { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool Ok => Data != null && !Issues.Any(i => i.Level == "error");
}

using System.IO;
using System.Text;
using System.Text.Json;
using AdvCore;

namespace AdvStudio;

public sealed class PlotPlan
{
    public string Title { get; set; } = "剧情规划";
    public List<PlotBlock> Blocks { get; set; } = new();
}

public sealed class PlotBlock
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Type { get; set; } = "event";
    public string Title { get; set; } = "";
    public string Note { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public List<string> Targets { get; set; } = new();
}

public static class PlotPlanStore
{
    public const string FileName = "plot-plan.json";
    public const string DraftFileName = "plot-plan.adv";

    public static string PathFor(ProjectInfo project) => Path.Combine(project.Dir, FileName);

    public static PlotPlan Load(ProjectInfo project)
    {
        var path = PathFor(project);
        if (!File.Exists(path)) return Import(project);
        try
        {
            var plan = JsonSerializer.Deserialize<PlotPlan>(File.ReadAllText(path), ProjectStore.JsonOptions);
            if (plan == null) return Import(project);
            plan.Blocks ??= new List<PlotBlock>();
            foreach (var block in plan.Blocks)
            {
                block.Targets ??= new List<string>();
                if (string.IsNullOrWhiteSpace(block.Id)) block.Id = Guid.NewGuid().ToString("N");
            }
            return plan;
        }
        catch
        {
            return Import(project);
        }
    }

    public static void Save(ProjectInfo project, PlotPlan plan)
    {
        var path = PathFor(project);
        Directory.CreateDirectory(project.Dir);
        File.WriteAllText(path, JsonSerializer.Serialize(plan, ProjectStore.JsonOptions), Encoding.UTF8);
    }

    public static PlotPlan Import(ProjectInfo project)
    {
        var structure = ScriptStructure.Parse(project.Script);
        var plan = new PlotPlan { Title = project.Title };
        var byLabel = new Dictionary<string, PlotBlock>(StringComparer.OrdinalIgnoreCase);
        for (var a = 0; a < structure.Acts.Count; a++)
        {
            var act = structure.Acts[a];
            for (var s = 0; s < act.Scenes.Count; s++)
            {
                var scene = act.Scenes[s];
                var note = scene.DialoguePreview.FirstOrDefault() ?? "";
                note = TextTags.Strip(note);
                var block = new PlotBlock
                {
                    Type = scene.HasEnding ? "ending" : scene.Choices.Count > 0 ? "choice" : "event",
                    Title = "#" + scene.Label,
                    Note = note,
                    X = 40 + a * 280,
                    Y = 50 + s * 108,
                };
                plan.Blocks.Add(block);
                byLabel[scene.Label] = block;
            }
        }
        foreach (var act in structure.Acts)
        {
            for (var s = 0; s < act.Scenes.Count; s++)
            {
                var scene = act.Scenes[s];
                if (!byLabel.TryGetValue(scene.Label, out var block)) continue;
                foreach (var choice in scene.Choices)
                    if (byLabel.TryGetValue(choice.Target, out var target) && !block.Targets.Contains(target.Id))
                        block.Targets.Add(target.Id);
                foreach (var jump in scene.Jumps)
                    if (byLabel.TryGetValue(jump, out var target) && !block.Targets.Contains(target.Id))
                        block.Targets.Add(target.Id);
                if (block.Targets.Count == 0 && !scene.HasEnding && s + 1 < act.Scenes.Count)
                    block.Targets.Add(byLabel[act.Scenes[s + 1].Label].Id);
            }
        }
        return plan;
    }

    public static string GenerateAdv(PlotPlan plan)
    {
        var blocks = plan.Blocks.Where(block => !string.IsNullOrWhiteSpace(block.Title)).ToList();
        if (blocks.Count == 0) return "# 还没有剧情块。\n";
        var labels = new Dictionary<string, string>();
        var incoming = new Dictionary<string, int>();
        foreach (var block in blocks) incoming[block.Id] = 0;
        foreach (var block in blocks)
            foreach (var target in block.Targets)
                if (incoming.ContainsKey(target)) incoming[target]++;
        var start = blocks.FirstOrDefault(block => incoming[block.Id] == 0) ?? blocks[0];
        var index = 0;
        foreach (var block in blocks)
        {
            labels[block.Id] = block.Id == start.Id ? "start" : $"plan{++index}";
        }

        var sb = new StringBuilder();
        sb.AppendLine("@title " + (string.IsNullOrWhiteSpace(plan.Title) ? "剧情规划草案" : plan.Title));
        sb.AppendLine("@size 1920 1080");
        sb.AppendLine("@act 规划草案");
        sb.AppendLine();
        foreach (var block in blocks)
        {
            sb.AppendLine("#" + labels[block.Id]);
            var note = (block.Note ?? "").Replace("\r", " ").Replace("\n", " ");
            if (block.Type == "choice")
            {
                sb.AppendLine("@choice");
                var targets = block.Targets.Where(labels.ContainsKey).Distinct().ToList();
                if (targets.Count == 0)
                {
                    var next = blocks.SkipWhile(item => item.Id != block.Id).Skip(1).FirstOrDefault();
                    if (next != null) targets.Add(next.Id);
                }
                foreach (var target in targets)
                {
                    var targetBlock = blocks.First(item => item.Id == target);
                    sb.AppendLine($"- 「{Clean(targetBlock.Title)}」 -> {labels[target]}");
                }
                sb.AppendLine("@end");
            }
            else if (block.Type == "ending")
            {
                if (!string.IsNullOrWhiteSpace(note)) sb.AppendLine("：" + note);
                sb.AppendLine("@ending " + Clean(block.Title));
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(note)) sb.AppendLine("：" + note);
                var target = block.Targets.FirstOrDefault(labels.ContainsKey);
                if (target != null) sb.AppendLine("@jump " + labels[target]);
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "未命名";
        return text.Trim().TrimStart('#').Trim()
            .Replace("\r", " ").Replace("\n", " ")
            .Replace("「", "").Replace("」", "");
    }
}

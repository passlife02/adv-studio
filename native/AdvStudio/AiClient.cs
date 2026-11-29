using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AdvStudio;

public sealed class AgentResult
{
    public string Final { get; set; } = "";
    public List<string> Log { get; set; } = new();
}

public static class AiClient
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(120) };

    public static async Task<string> ChatAsync(AiSettings ai, string system, string user)
    {
        if (string.IsNullOrWhiteSpace(ai.Model))
            throw new InvalidOperationException("请先填写模型名称");
        if (string.IsNullOrWhiteSpace(ai.ApiKey) &&
            !ai.BaseUrl.Contains("localhost") && !ai.BaseUrl.Contains("127.0.0.1"))
            throw new InvalidOperationException("请先填写 API Key（Ollama 等本地模型可留空）");

        var url = ai.BaseUrl.TrimEnd('/');
        if (!url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            url += "/chat/completions";

        var payload = JsonSerializer.Serialize(new
        {
            model = ai.Model,
            temperature = ai.Temperature,
            messages = new object[]
            {
                new { role = "system", content = system },
                new { role = "user", content = user },
            },
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(ai.ApiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ai.ApiKey);

        using var response = await Http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"模型返回 {(int)response.StatusCode}：{Trim(body)}");

        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            throw new InvalidOperationException("模型没有返回内容");
        var message = choices[0].GetProperty("message");
        return message.GetProperty("content").GetString()?.Trim() ?? "";
    }

    private static string Trim(string text) => text.Length > 500 ? text[..500] : text;

    public static async Task<string> ChatWithImageAsync(AiSettings ai, string system, string user, string imagePath)
    {
        if (string.IsNullOrWhiteSpace(ai.Model))
            throw new InvalidOperationException("请先填写模型名称");
        if (string.IsNullOrWhiteSpace(ai.ApiKey) &&
            !ai.BaseUrl.Contains("localhost") && !ai.BaseUrl.Contains("127.0.0.1"))
            throw new InvalidOperationException("请先填写 API Key（Ollama 等本地模型可留空）");
        if (!File.Exists(imagePath))
            throw new InvalidOperationException("图片不存在");

        var mime = Path.GetExtension(imagePath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "image/png",
        };
        var dataUrl = $"data:{mime};base64,{Convert.ToBase64String(File.ReadAllBytes(imagePath))}";
        var url = ai.BaseUrl.TrimEnd('/');
        if (!url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
            url += "/chat/completions";
        var payload = JsonSerializer.Serialize(new
        {
            model = ai.Model,
            temperature = ai.Temperature,
            messages = new object[]
            {
                new { role = "system", content = system },
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = user },
                        new { type = "image_url", image_url = new { url = dataUrl } },
                    },
                },
            },
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(ai.ApiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ai.ApiKey);
        using var response = await Http.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"模型返回 {(int)response.StatusCode}：{Trim(body)}");
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
            throw new InvalidOperationException("模型没有返回内容");
        return choices[0].GetProperty("message").GetProperty("content").GetString()?.Trim() ?? "";
    }

    public static async Task<AgentResult> ChatWithToolsAsync(
        AiSettings ai,
        string system,
        string user,
        IReadOnlyList<McpToolInfo> tools,
        Func<string, Dictionary<string, object?>, Task<string>> callTool,
        int maxRounds = 6)
    {
        if (string.IsNullOrWhiteSpace(ai.Model))
            throw new InvalidOperationException("请先填写模型名称");
        if (string.IsNullOrWhiteSpace(ai.ApiKey) &&
            !ai.BaseUrl.Contains("localhost") && !ai.BaseUrl.Contains("127.0.0.1"))
            throw new InvalidOperationException("请先填写 API Key（Ollama 等本地模型可留空）");

        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = system },
            new JsonObject { ["role"] = "user", ["content"] = user },
        };
        var nameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var toolArray = new JsonArray();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tool in tools)
        {
            var safe = Regex.Replace(tool.Name, "[^a-zA-Z0-9_-]", "_");
            if (string.IsNullOrWhiteSpace(safe)) safe = "tool";
            var unique = safe;
            var index = 2;
            while (!usedNames.Add(unique)) unique = $"{safe}_{index++}";
            nameMap[unique] = tool.Name;
            JsonNode? schema = null;
            try { schema = JsonNode.Parse(tool.InputSchema); } catch { }
            schema ??= new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
            toolArray.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = unique,
                    ["description"] = tool.Description,
                    ["parameters"] = schema,
                },
            });
        }

        var result = new AgentResult();
        for (var round = 0; round < maxRounds; round++)
        {
            var payload = new JsonObject
            {
                ["model"] = ai.Model,
                ["temperature"] = ai.Temperature,
                ["messages"] = messages.DeepClone(),
            };
            if (toolArray.Count > 0) payload["tools"] = toolArray.DeepClone();

            var body = JsonSerializer.Serialize(payload);
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint(ai.BaseUrl))
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            if (!string.IsNullOrWhiteSpace(ai.ApiKey))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ai.ApiKey);
            using var response = await Http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"模型返回 {(int)response.StatusCode}：{Trim(text)}");

            var root = JsonNode.Parse(text)!;
            var message = root["choices"]?[0]?["message"] as JsonObject
                          ?? throw new InvalidOperationException("模型没有返回 message");
            var content = message["content"]?.GetValue<string>() ?? "";
            if (message["tool_calls"] is JsonArray calls && calls.Count > 0)
            {
                messages.Add(message.DeepClone());
                foreach (var call in calls)
                {
                    if (call is not JsonObject obj) continue;
                    var id = obj["id"]?.GetValue<string>() ?? Guid.NewGuid().ToString("N");
                    var function = obj["function"] as JsonObject;
                    var safeName = function?["name"]?.GetValue<string>() ?? "";
                    var argsText = function?["arguments"]?.GetValue<string>() ?? "{}";
                    var original = nameMap.GetValueOrDefault(safeName, safeName);
                    Dictionary<string, object?> args;
                    try
                    {
                        args = JsonSerializer.Deserialize<Dictionary<string, object?>>(argsText)
                               ?? new Dictionary<string, object?>();
                    }
                    catch { args = new Dictionary<string, object?>(); }
                    result.Log.Add($"调用 {original}  {argsText}");
                    string toolResult;
                    try { toolResult = await callTool(original, args); }
                    catch (Exception ex) { toolResult = "工具失败：" + ex.Message; }
                    result.Log.Add("→ " + (toolResult.Length > 300 ? toolResult[..300] + "…" : toolResult));
                    messages.Add(new JsonObject
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = id,
                        ["content"] = toolResult,
                    });
                }
                continue;
            }

            result.Final = content.Trim();
            return result;
        }
        result.Final = "已达到最大工具调用轮数，未得到最终回答。";
        return result;
    }

    private static string Endpoint(string baseUrl)
    {
        var url = (baseUrl ?? "").Trim().TrimEnd('/');
        if (url.Length == 0) url = "https://api.openai.com/v1";
        return url.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? url
            : url + "/chat/completions";
    }
}

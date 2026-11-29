using System.Globalization;
using System.Text;

namespace AdvCore;

/// <summary>一段带样式的对白文本。标签只影响显示，不进入编译后的节点。</summary>
public sealed class TextSegment
{
    public string Text { get; set; } = "";
    public string? Ruby { get; set; }
    public string? Color { get; set; }
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public double? Size { get; set; }
    public double? SpeedCps { get; set; }
    public double PauseSeconds { get; set; }
    public bool WaitClick { get; set; }
}

/// <summary>
/// 对白内联标签（类似 Ren'Py 的 text tags）：
///   {b}粗体{/b}  {i}斜体{/i}  {color=#FFCF87}颜色{/color}  {size=34}字号{/size}
///   {speed=40}每秒 40 字{/speed}  {w=0.6}停留 0.6 秒  {p}等待点击
/// 未知标签按普通文字显示，避免写错一个标签整句消失。
/// </summary>
public static class TextTags
{
    public static List<TextSegment> Parse(string? text)
    {
        var segments = new List<TextSegment>();
        if (string.IsNullOrEmpty(text)) return segments;

        string? color = null;
        var bold = false;
        var italic = false;
        double? size = null;
        double? speed = null;
        string? rubyReading = null;
        var rubyBuffer = new StringBuilder();
        var buffer = new StringBuilder();

        void Flush()
        {
            if (buffer.Length == 0) return;
            segments.Add(new TextSegment
            {
                Text = buffer.ToString(),
                Color = color,
                Bold = bold,
                Italic = italic,
                Size = size,
                SpeedCps = speed,
            });
            buffer.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch != '{')
            {
                if (rubyReading != null) rubyBuffer.Append(ch);
                else buffer.Append(ch);
                continue;
            }
            var end = text.IndexOf('}', i + 1);
            if (end < 0)
            {
                if (rubyReading != null) rubyBuffer.Append(text[i..]);
                else buffer.Append(text[i..]);
                break;
            }
            var tag = text[(i + 1)..end].Trim();
            i = end;

            if (rubyReading != null)
            {
                if (tag.Equals("/ruby", StringComparison.OrdinalIgnoreCase))
                {
                    segments.Add(new TextSegment
                    {
                        Text = rubyBuffer.ToString(),
                        Ruby = rubyReading,
                        Color = color,
                        Bold = bold,
                        Italic = italic,
                        Size = size,
                        SpeedCps = speed,
                    });
                    rubyBuffer.Clear();
                    rubyReading = null;
                }
                else
                {
                    rubyBuffer.Append('{').Append(tag).Append('}');
                }
                continue;
            }
            switch (tag.ToLowerInvariant())
            {
                case "b":
                    Flush();
                    bold = true;
                    break;
                case "/b":
                    Flush();
                    bold = false;
                    break;
                case "i":
                    Flush();
                    italic = true;
                    break;
                case "/i":
                    Flush();
                    italic = false;
                    break;
                case "/color":
                    Flush();
                    color = null;
                    break;
                case "/size":
                    Flush();
                    size = null;
                    break;
                case "/speed":
                    Flush();
                    speed = null;
                    break;
                case "p":
                case "pause":
                    Flush();
                    segments.Add(new TextSegment { WaitClick = true });
                    break;
                default:
                    if (TryValue(tag, "ruby", out var rubyValue))
                    {
                        Flush();
                        rubyReading = rubyValue;
                        rubyBuffer.Clear();
                    }
                    else if (TryValue(tag, "color", out var colorValue))
                    {
                        Flush();
                        color = colorValue;
                    }
                    else if (TryValue(tag, "size", out var sizeValue) &&
                             double.TryParse(sizeValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedSize))
                    {
                        Flush();
                        size = Math.Clamp(parsedSize, 10, 120);
                    }
                    else if (TryValue(tag, "speed", out var speedValue) &&
                             double.TryParse(speedValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedSpeed))
                    {
                        Flush();
                        speed = Math.Clamp(parsedSpeed, 0, 200);
                    }
                    else if ((TryValue(tag, "w", out var waitValue) || TryValue(tag, "wait", out waitValue)) &&
                             double.TryParse(waitValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
                    {
                        Flush();
                        segments.Add(new TextSegment { PauseSeconds = Math.Clamp(seconds, 0, 30) });
                    }
                    else
                    {
                        buffer.Append('{').Append(tag).Append('}');
                    }
                    break;
            }
        }
        if (rubyReading != null)
        {
            buffer.Append(rubyBuffer);
            rubyReading = null;
        }
        Flush();
        return segments;
    }

    public static string Strip(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('{')) return text ?? "";
        var builder = new StringBuilder();
        foreach (var segment in Parse(text)) builder.Append(segment.Text);
        return builder.ToString();
    }

    private static bool TryValue(string tag, string key, out string value)
    {
        value = "";
        var prefix = key + "=";
        if (!tag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        value = tag[prefix.Length..].Trim();
        return value.Length > 0;
    }
}

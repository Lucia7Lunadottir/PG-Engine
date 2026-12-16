using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Правка текста HTML (перенос с editor core/html_edit.py). Где какой элемент, говорит движок: source = [начало, конец
/// открывающего тега, начало закрывающего, конец]. Меняется только нужный кусочек: отступы, комментарии и всё остальное
/// в файле остаются как были. Элемент — {"source": […], "own": {свойство style: значение}, "tag": имя}.
/// </summary>
public static partial class HtmlEdit
{
    private static readonly string[] Alone = ["img", "br", "hr", "input", "progress"];      // внутрь не положить

    [GeneratedRegex("""\s+([\w:-]+)(?:\s*=\s*("[^"]*"|'[^']*'|[^\s"'>]+))?""")]
    private static partial Regex Attribute();

    [GeneratedRegex(@"^<[\w:-]+")]
    private static partial Regex TagName();

    [GeneratedRegex(@"[ \t]*$")]
    private static partial Regex Indent();

    private static int[] Source(JsonObject element) => [.. element["source"]!.AsArray().Select(n => (int)n!)];

    /// <summary>html.escape у Python: &amp; &lt; &gt;, а с quote — ещё " и '.</summary>
    public static string Escape(string value, bool quote) =>
        quote ? value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#x27;")
              : value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    /// <summary>Просто текст, без своего тега.</summary>
    public static bool IsWords(int[] source) => source[0] == source[1] && source[1] < source[3];

    /// <summary>Задать атрибут тега; null — убрать. Простой текст сначала получает тег span.</summary>
    public static string SetAttribute(string text, int[] source, string name, string? value)
    {
        if (IsWords(source))
        {
            if (value is null) return text;
            var (s0, e0) = (source[0], source[3]);
            return SetAttribute($"{text[..s0]}<span>{text[s0..e0]}</span>{text[e0..]}", [s0, s0 + 6, 0, 0], name, value);
        }
        var (start, end) = (source[0], source[1]);
        var tag = text[start..end];
        var fresh = value is null ? "" : $" {name}=\"{Escape(value, true)}\"";
        int head = TagName().Match(tag).Length;
        for (var found = Attribute().Match(tag, head); found.Success; found = found.NextMatch())
            if (found.Groups[1].Value.ToLowerInvariant() == name)
                return text[..start] + tag[..found.Index] + fresh + tag[(found.Index + found.Length)..] + text[end..];
        return text[..(start + head)] + fresh + text[(start + head)..];
    }

    /// <summary>Поменять свойства в style="…"; пустое значение убирает свойство.</summary>
    public static string Style(string text, JsonObject element, IReadOnlyDictionary<string, string?> values)
    {
        var own = (element["own"] as JsonObject ?? []).ToDictionary(o => o.Key, o => (string)o.Value!);
        var order = own.Keys.ToList();
        foreach (var (name, value) in values)
        {
            own.Remove(name);
            order.Remove(name);
            if (!string.IsNullOrEmpty(value))
            {
                own[name] = value;
                order.Add(name);
            }
        }
        var line = string.Join("; ", order.Select(k => $"{k}: {own[k]}"));
        return SetAttribute(text, Source(element), "style", line.Length > 0 ? line : null);
    }

    /// <summary>Надпись элемента без детей (перенос строки — &lt;br&gt;).</summary>
    public static string Words(string text, JsonObject element, string value)
    {
        var s = Source(element);
        return text[..s[1]] + Escape(value, false).Replace("\n", "<br>") + text[s[2]..];
    }

    /// <summary>Убрать элемент вместе со строкой, если она опустела.</summary>
    public static string Remove(string text, JsonObject element)
    {
        var s = Source(element);
        var (start, end) = (s[0], s[3]);
        int left = start;
        while (left > 0 && text[left - 1] is ' ' or '\t') left--;
        if (left > 0 && text[left - 1] == '\n' && (end >= text.Length || text[end] == '\n')) start = left - 1;
        return text[..start] + text[end..];
    }

    /// <summary>Место в тексте: above — перед элементом, below — после, into — внутри в конце.</summary>
    public static int Place(JsonObject element, string where)
    {
        var s = Source(element);
        if (where == "into" && Alone.Contains(Records.Text(element["tag"]))) where = "below";
        return where switch { "above" => s[0], "below" => s[3], _ => s[2] };
    }

    /// <summary>(новый текст, где теперь начинается вставленное).</summary>
    public static (string Text, int At) Insert(string text, JsonObject element, string where, string snippet)
    {
        int at = Place(element, where);
        var indent = Indent().Match(text[..Source(element)[0]]).Value + (where == "into" ? "  " : "");
        var before = at == 0 || text[..at].EndsWith('\n') ? "" : "\n" + indent;
        var after = where == "into" && !text[at..].StartsWith('\n') ? "\n" + indent[..Math.Max(0, indent.Length - 2)] : "";
        return (text[..at] + before + snippet + after + text[at..], at + before.Length);
    }

    /// <summary>Переставить. (новый текст, новое начало) или null — внутрь самого себя нельзя.</summary>
    public static (string Text, int At)? Move(string text, JsonObject element, JsonObject target, string where)
    {
        var s = Source(element);
        var (start, end) = (s[0], s[3]);
        int at = Place(target, where);
        if (start < at && at < end || Source(target)[0] == start) return null;
        var piece = text[start..end];
        return at <= start ? (text[..at] + piece + text[at..start] + text[end..], at) : (text[..start] + text[end..at] + piece + text[at..], at - piece.Length);
    }
}

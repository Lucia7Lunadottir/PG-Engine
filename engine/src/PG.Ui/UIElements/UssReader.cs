using System.Text;
using System.Text.RegularExpressions;
using PG.Pages;

namespace PG.UIElements;

/// <summary>
/// USS Unity -> наш CSS. USS — почти CSS; переводятся только отличия: селекторы по типу (Button -> .unity-button, как классы
/// самого Unity), свойства -unity-*, шрифты (по имени файла) и пути project://database/Assets/…
/// </summary>
public static partial class UssReader
{
    /// <summary>Тип элемента в селекторе USS -> наш селектор.</summary>
    private static readonly Dictionary<string, string> Types = new()
    {
        ["VisualElement"] = "div", ["Label"] = ".unity-label", ["Button"] = ".unity-button", ["Toggle"] = ".unity-toggle", ["Slider"] = ".unity-slider",
        ["SliderInt"] = ".unity-slider-int", ["TextField"] = ".unity-text-field", ["DropdownField"] = ".unity-dropdown-field", ["ProgressBar"] = ".unity-progress-bar",
        ["Image"] = ".unity-image", ["ScrollView"] = ".unity-scroll-view", ["Foldout"] = ".unity-foldout", ["HelpBox"] = ".unity-help-box", ["TemplateContainer"] = "div",
        ["GroupBox"] = "div",
    };

    public static void Read(string uss, CssSheet into) => CssReader.Read(Translate(uss), into);

    public static string Translate(string uss)
    {
        uss = Comments().Replace(uss, "");
        var result = new StringBuilder();
        int at = 0;
        foreach (Match block in Block().Matches(uss))
        {
            result.Append(uss, at, block.Index - at);
            var head = block.Groups[1].Value;
            result.Append(head.TrimStart().StartsWith('@') ? head : Selectors(head)).Append('{').Append(Body(block.Groups[2].Value)).Append('}');
            at = block.Index + block.Length;
        }
        return result.Append(uss, at, uss.Length - at).ToString();
    }

    private static string Selectors(string head) =>
        TypeWord().Replace(head.Replace(":root", "body"), m => Types.TryGetValue(m.Value, out var ours) ? ours : m.Value);

    /// <summary>Свойства одного правила (или атрибута style в UXML).</summary>
    public static string Body(string body)
    {
        var lines = new List<string>();
        foreach (var (property, raw) in CssReader.Declarations(body))
        {
            var value = Paths(raw);
            switch (property)
            {
                case "-unity-font-style":
                    lines.Add($"font-weight: {(value.Contains("bold") ? "bold" : "normal")}");
                    lines.Add($"font-style: {(value.Contains("italic") ? "italic" : "normal")}");
                    break;
                case "-unity-text-align":
                    var parts = value.Split('-');
                    lines.Add($"text-align: {(parts.Length > 1 ? parts[1] : "left")}");
                    lines.Add("display: flex");
                    lines.Add("flex-direction: column");
                    lines.Add($"justify-content: {parts[0] switch { "upper" => "flex-start", "lower" => "flex-end", _ => "center" }}");
                    break;
                case "-unity-font" or "-unity-font-definition":
                    if (Url().Match(value) is { Success: true } font) lines.Add($"font-family: \"{Path.GetFileNameWithoutExtension(font.Groups[1].Value)}\"");
                    break;
                case "-unity-paragraph-spacing" or "-unity-background-scale-mode" or "-unity-background-image-tint-color" or "-unity-overflow-clip-box"
                    or "-unity-slice-left" or "-unity-slice-top" or "-unity-slice-right" or "-unity-slice-bottom" or "-unity-slice-scale" or "-unity-text-outline-width"
                    or "-unity-text-outline-color" or "-unity-text-outline" or "-unity-text-overflow-position" or "-unity-font-definition-asset":
                    break;                              // у нас пока нет: не мешают остальному
                default:
                    lines.Add($"{property}: {value}");
                    break;
            }
        }
        return string.Join("; ", lines);
    }

    /// <summary>project://database/Assets/UI/a.png?fileID=…&amp;guid=…#a -> UI/a.png; resource("x") -> x.</summary>
    public static string Paths(string value) =>
        Url().Replace(Resource().Replace(value, m => $"url(\"{m.Groups[1].Value}\")"), m => $"url(\"{Clean(m.Groups[1].Value)}\")");

    public static string Clean(string path)
    {
        path = path.Trim().Trim('"', '\'');
        int cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0) path = path[..cut];
        foreach (var start in new[] { "project://database/Assets/", "project://database/", "/Assets/", "Assets/" })
            if (path.StartsWith(start, StringComparison.Ordinal)) return Uri.UnescapeDataString(path[start.Length..]);
        return Uri.UnescapeDataString(path);
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"([^{}]+)\{([^{}]*)\}")]
    private static partial Regex Block();

    [GeneratedRegex(@"(?<![\w.#:-])[A-Z][A-Za-z]*(?![\w-])")]
    private static partial Regex TypeWord();

    [GeneratedRegex(@"url\(\s*['""]?([^'"")]+)['""]?\s*\)")]
    private static partial Regex Url();

    [GeneratedRegex(@"resource\(\s*['""]?([^'"")]+)['""]?\s*\)")]
    private static partial Regex Resource();
}

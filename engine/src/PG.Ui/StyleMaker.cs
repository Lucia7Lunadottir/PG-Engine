using System.Globalization;
using System.Numerics;

namespace PG.Pages;

/// <summary>Считает стиль каждого элемента: что положено тегу, что в CSS, что у него самого.</summary>
public sealed class StyleMaker(IReadOnlyList<CssRule> rules)
{
    private const int MostVariables = 16;       // --a: var(--b): по кругу не ходим

    private static readonly CssRule[] Standard = [.. CssReader.Read("""
        button { padding: 8px 18px; background: #5b3d91; border-radius: 8px; justify-content: center; align-items: center; text-align: center; display: flex }
        button:hover { background: #6f4cb0 }
        button:active { background: #47307a }
        button:disabled { opacity: 0.45 }
        h1 { font-size: 40px; font-weight: bold } h2 { font-size: 30px; font-weight: bold } h3 { font-size: 22px; font-weight: bold }
        b { font-weight: bold } strong { font-weight: bold }
        progress { height: 16px; background: #00000080; border-radius: 8px; color: #e0527d }
        hr { height: 1px; background: #ffffff60 }
        """)];

    private static readonly HashSet<string> Inline = ["span", "b", "strong", "i", "em", "a"];

    // достаётся детям, как в CSS
    private static readonly string[] Inherited = ["color", "font-size", "font-weight", "text-align", "line-height"];

    private static readonly Dictionary<string, string> Names = new()
    {
        ["white"] = "#ffffff", ["black"] = "#000000", ["red"] = "#ff0000", ["green"] = "#008000", ["lime"] = "#00ff00", ["blue"] = "#0000ff", ["yellow"] = "#ffff00",
        ["orange"] = "#ffa500", ["purple"] = "#800080", ["pink"] = "#ffc0cb", ["gray"] = "#808080", ["grey"] = "#808080", ["silver"] = "#c0c0c0", ["gold"] = "#ffd700",
        ["cyan"] = "#00ffff", ["magenta"] = "#ff00ff", ["brown"] = "#a52a2a", ["navy"] = "#000080", ["teal"] = "#008080", ["violet"] = "#ee82ee", ["transparent"] = "#00000000",
    };

    public void Apply(UiElement root) => Apply(root, new Dictionary<string, string>());

    private void Apply(UiElement e, IReadOnlyDictionary<string, string> parent)
    {
        var values = new Dictionary<string, string>();
        foreach (var (name, value) in parent)
            if (name.StartsWith("--", StringComparison.Ordinal) || Inherited.Contains(name)) values[name] = value;
        foreach (var rule in Standard)
            if (rule.Selector.Fits(e)) Put(values, rule);
        foreach (var rule in rules.Select((r, n) => (Rule: r, N: n)).Where(r => r.Rule.Selector.Fits(e)).OrderBy(r => r.Rule.Selector.Weight).ThenBy(r => r.N)) Put(values, rule.Rule);
        foreach (var (name, value) in e.Own) values[name] = value;
        float before = parent.TryGetValue("font-size", out var up) ? UiLength.Parse(up, 16, new(16, UnitKind.Pixels)).Value : 16;
        if (values.TryGetValue("font-size", out var size)) values["font-size"] = Points(UiLength.Parse(Plain(size, values), before, new(before, UnitKind.Pixels)), before);
        e.Style = Make(e, values);
        foreach (var child in e.Children) Apply(child, values);
    }

    private static string Points(UiLength l, float before) => (l.Kind == UnitKind.Percent ? before * l.Value / 100 : l.Value).ToString(CultureInfo.InvariantCulture) + "px";

    private static void Put(Dictionary<string, string> values, CssRule rule)
    {
        foreach (var (name, value) in rule.Declarations) values[name] = value;
    }

    /// <summary>Вместо var(--имя) — её значение.</summary>
    private static string Plain(string text, Dictionary<string, string> values)
    {
        for (int n = 0; n < MostVariables; n++)
        {
            int start = text.IndexOf("var(", StringComparison.Ordinal), end = start < 0 ? -1 : text.IndexOf(')', start);
            if (end < 0) return text;
            var inside = text[(start + 4)..end].Split(',', 2);
            text = text[..start] + (values.TryGetValue(inside[0].Trim(), out var found) ? found : inside.Length > 1 ? inside[1].Trim() : "") + text[(end + 1)..];
        }
        return "";
    }

    private static UiStyle Make(UiElement e, Dictionary<string, string> values)
    {
        string Get(string name, string usual = "") => values.TryGetValue(name, out var v) ? Plain(v, values) : usual;
        float font = UiLength.Parse(Get("font-size", "16px"), 16, new(16, UnitKind.Pixels)).Value;
        UiLength Size(string name) => UiLength.Parse(Get(name, "auto"), font, UiLength.Auto);
        float Number(string name, float usual) => UiLength.Parse(Get(name), font, new(usual, UnitKind.Pixels)).Value;
        bool inline = e.Children.Count > 0 && e.Children.All(c => Inline.Contains(c.Tag));
        var display = Get("display", inline ? "text" : "block");
        var direction = Get("flex-direction", display == "flex" ? "row" : "column");
        var flex = Get("flex").Split(' ')[0];
        var background = Get("background", Get("background-color"));
        var border = Border(Get("border"), font);
        var line = UiLength.Parse(Get("line-height", "1.3"), font, new(1.3f, UnitKind.Pixels));
        var usual = e.Parent is null ? UiStyle.Usual with { Width = new(100, UnitKind.Percent), Height = new(100, UnitKind.Percent) } : UiStyle.Usual;
        return usual with
        {
            Hidden = display == "none" || Get("visibility") == "hidden", Row = display == "text" || direction.StartsWith("row", StringComparison.Ordinal), Reverse = direction.EndsWith("reverse", StringComparison.Ordinal),
            Wrap = display == "text" || Get("flex-wrap") == "wrap", Absolute = Get("position") is "absolute" or "fixed", Clips = Get("overflow") is "hidden" or "scroll" or "auto",
            Justify = Get("justify-content", "start").Replace("flex-", ""), Align = Get("align-items", display == "text" ? "center" : "stretch").Replace("flex-", ""), AlignSelf = Get("align-self").Replace("flex-", ""),
            Grow = Number("flex-grow", float.TryParse(flex, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0), Gap = Number("gap", display == "text" ? font * .28f : 0),
            Width = e.Parent is null ? usual.Width : Size("width"), Height = e.Parent is null ? usual.Height : Size("height"),
            MinWidth = Size("min-width"), MinHeight = Size("min-height"), MaxWidth = Size("max-width"), MaxHeight = Size("max-height"),
            Margin = Sides("margin", Get, font), Padding = Sides("padding", Get, font), Place = new(Size("left"), Size("top"), Size("right"), Size("bottom")),
            Background = Gradient(background, 0) ?? ColorOf(Get("background-color")) ?? default, Background2 = Gradient(background, 1), GradientAcross = background.Contains("to right") || background.Contains("90deg"),
            Image = e.Tag == "img" ? e.Get("src") : Url(Get("background-image", background)), Border = border.Width >= 0 ? border.Width : Number("border-width", 0),
            BorderColor = ColorOf(Get("border-color")) ?? border.Color, Radius = Math.Max(0, Number("border-radius", 0)),
            Opacity = float.TryParse(Get("opacity", "1"), NumberStyles.Float, CultureInfo.InvariantCulture, out float o) ? Math.Clamp(o, 0, 1) : 1,
            Color = ColorOf(Get("color")) ?? Vector4.One, FontSize = Math.Clamp(font, 1, 400), Bold = Get("font-weight") is "bold" or "bolder" or "600" or "700" or "800" or "900",
            TextAlign = Get("text-align", "left"), LineHeight = Get("line-height", "1.3").Any(char.IsLetter) ? line.Value / Math.Max(1, font) : line.Kind == UnitKind.Percent ? line.Value / 100 : Math.Clamp(line.Value, .5f, 10),
        };
    }

    private static UiSides Sides(string name, Func<string, string, string> get, float font)
    {
        var zero = new UiLength(0, UnitKind.Pixels);
        var all = get(name, "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => UiLength.Parse(t, font, zero)).ToArray();
        // как в CSS: одно — всем, два — верх-низ и бока, четыре — по часовой стрелке сверху
        UiLength One(int n) => all.Length switch { 0 => zero, 1 => all[0], 2 => all[n % 2], 3 => n == 3 ? all[1] : all[n], _ => all[n] };
        UiLength Own(string side, int n) => get($"{name}-{side}", "") is { Length: > 0 } text ? UiLength.Parse(text, font, zero) : One(n);
        return new(Own("left", 3), Own("top", 0), Own("right", 1), Own("bottom", 2));
    }

    private static (float Width, Vector4 Color) Border(string text, float font)
    {
        if (text.Length == 0) return (-1, Vector4.One);
        float width = text.Split(' ')[0] == "none" ? 0 : 1;
        var color = Vector4.One;
        foreach (var word in Words(text))
            if (char.IsAsciiDigit(word[0])) width = Math.Max(0, UiLength.Parse(word, font, new(1, UnitKind.Pixels)).Value);
            else if (ColorOf(word) is { } c) color = c;
        return (width, color);
    }

    /// <summary>По пробелам, но не внутри скобок: rgba(0, 0, 0, 1) — одно слово.</summary>
    private static IEnumerable<string> Words(string text)
    {
        int start = 0, depth = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] == '(') depth++;
            if (i < text.Length && text[i] == ')') depth--;
            if (i < text.Length && (text[i] != ' ' || depth > 0)) continue;
            if (i > start) yield return text[start..i];
            start = i + 1;
        }
    }

    private static string Url(string text)
    {
        int start = text.IndexOf("url(", StringComparison.Ordinal), end = start < 0 ? -1 : text.IndexOf(')', start);
        return end < 0 ? "" : text[(start + 4)..end].Trim('"', '\'', ' ');
    }

    /// <summary>Цвет фона: n = 0 — первый, 1 — второй, если это linear-gradient.</summary>
    private static Vector4? Gradient(string text, int n)
    {
        int start = text.IndexOf("linear-gradient(", StringComparison.Ordinal);
        if (start < 0) return n == 0 ? ColorOf(text) : null;
        int depth = 0, from = start + 16, i = from;
        var colors = new List<Vector4>();
        for (; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            if ((text[i] == ',' && depth == 0) || (text[i] == ')' && depth-- == 0))
            {
                if (ColorOf(Words(text[from..i].Trim()).FirstOrDefault() ?? "") is { } c) colors.Add(c);
                from = i + 1;
                if (depth < 0) break;
            }
        }
        return colors.Count == 0 ? null : n == 0 ? colors[0] : colors[^1];
    }

    /// <summary>#rgb, #rrggbb, #rrggbbaa, rgb(), rgba() или название; null — не цвет.</summary>
    public static Vector4? ColorOf(string text)
    {
        text = text.Trim().ToLowerInvariant();
        if (Names.TryGetValue(text, out var known)) text = known;
        if (text.StartsWith('#'))
        {
            var hex = text[1..];
            if (hex.Length is 3 or 4) hex = string.Concat(hex.Select(c => $"{c}{c}"));
            if (hex.Length == 6) hex += "ff";
            return hex.Length == 8 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)
                ? new Vector4(v >> 24, v >> 16 & 255, v >> 8 & 255, v & 255) / 255 : null;
        }
        if (!text.StartsWith("rgb", StringComparison.Ordinal) || text.IndexOf('(') is var open && open < 0) return null;
        var parts = text[(open + 1)..].TrimEnd(')').Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3) return null;
        var n = new float[4] { 0, 0, 0, 1 };
        for (int i = 0; i < Math.Min(4, parts.Length); i++)
        {
            bool part = parts[i].EndsWith('%');
            if (!float.TryParse(parts[i].TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return null;
            n[i] = Math.Clamp(part ? v / 100 : i < 3 ? v / 255 : v, 0, 1);
        }
        return new Vector4(n[0], n[1], n[2], n[3]);
    }
}

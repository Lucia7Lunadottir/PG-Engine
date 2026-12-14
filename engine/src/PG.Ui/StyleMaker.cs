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
        i { font-style: italic } em { font-style: italic } b { font-weight: bold } strong { font-weight: bold }
        progress { height: 16px; background: #00000080; border-radius: 8px; color: #e0527d }
        hr { height: 1px; background: #ffffff60 }
        button:focus { background: #6f4cb0 }
        input { padding: 8px 12px; min-width: 220px; background: #00000070; border: 1px solid #ffffff40; border-radius: 6px; white-space: nowrap; overflow: hidden }
        input:hover { border-color: #ffffff90 } input:focus { border-color: #ffffff }
        .pg-checkbox { width: 26px; height: 26px; min-width: 26px; padding: 0 }
        .pg-multiline { height: 78px }
        .pg-range { height: 26px; padding: 0; background: transparent; border: none }
        select { padding: 8px 12px; min-width: 220px; background: #00000070; border: 1px solid #ffffff40; border-radius: 6px; text-align: center; white-space: nowrap }
        select:hover { border-color: #ffffff90 } select:focus { border-color: #ffffff }
        """)];

    private static readonly HashSet<string> Inline = ["span", "b", "strong", "i", "em", "a"];

    // достаётся детям, как в CSS
    private static readonly string[] Inherited = ["color", "font-size", "font-weight", "font-style", "font-family", "text-align", "line-height", "letter-spacing", "text-transform", "text-shadow", "white-space"];

    /// <summary>На странице есть что двигать: transition или animation.</summary>
    public bool Moves { get; private set; }

    public void Apply(UiElement root)
    {
        Moves = false;
        Apply(root, new Dictionary<string, string>());
    }

    /// <summary>Стиль элемента с поправками: кадр @keyframes.</summary>
    internal static UiStyle With(UiElement e, IReadOnlyList<(string Property, string Value)> more)
    {
        var values = new Dictionary<string, string>(e.Values);
        foreach (var (name, value) in more) values[name] = value;
        return Make(e, values);
    }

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
        e.Target = e.Style = Make(e, values);
        e.Values = values;
        Moves |= e.Style.Transition > 0 || e.Style.Animation is not null;
        foreach (var child in e.Children) Apply(child, values);
    }

    private static string Points(UiLength l, float before) => (l.Kind == UnitKind.Percent ? before * l.Value / 100 : l.Value).ToString(CultureInfo.InvariantCulture) + "px";

    private static void Put(Dictionary<string, string> values, CssRule rule)
    {
        foreach (var (name, value) in rule.Declarations)
        {
            // короткая запись отменяет подробные, сказанные раньше
            if (name is "border" or "margin" or "padding" or "background" or "inset")
                foreach (var old in values.Keys.Where(k => k.StartsWith(name + "-", StringComparison.Ordinal) && k != "border-radius").ToList()) values.Remove(old);
            values[name] = value;
        }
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
        float Number(string name, float usual) => UiLength.Parse(Get(name), font, new(usual, UnitKind.Pixels)).Value;
        if (e.Tag is "before" or "after") e.SetContent(Get("content"));
        var style = Layout(e, Get, font, Number);
        var background = Get("background", Get("background-color"));
        var (border, colors) = Border(Get, font);
        var (move, scale, turn) = Transform(Get("transform"), font);
        var line = UiLength.Parse(Get("line-height", "1.3"), font, new(1.3f, UnitKind.Pixels));
        var radius = UiLength.Parse(Get("border-radius"), font, new(0, UnitKind.Pixels));
        return style with
        {
            Background = CssColor.Parse(Get("background-color")) ?? CssColor.Parse(background) ?? default, Gradient = UiGradient.Parse(background) ?? UiGradient.Parse(Get("background-image")),
            Image = e.Tag == "img" ? e.Get("src") : Url(Get("background-image", background)), Border = border, BorderColor = colors,
            Radius = radius.Kind == UnitKind.Percent ? 9999 : Math.Max(0, radius.Value), Shadow = Shadow(Get("box-shadow"), font),
            Opacity = float.TryParse(Get("opacity", "1"), NumberStyles.Float, CultureInfo.InvariantCulture, out float o) ? Math.Clamp(o, 0, 1) : 1,
            Move = move, Scale = scale, Turn = turn, Ghost = Get("pointer-events") == "none", Solid = Get("pointer-events") == "auto", Transition = Transition(Get), Animation = Animation(Get("animation")),
            Color = CssColor.Parse(Get("color")) ?? Vector4.One, FontSize = Math.Clamp(font, 1, 400), Bold = Get("font-weight") is "bold" or "bolder" or "600" or "700" or "800" or "900", Italic = Get("font-style") == "italic",
            Font = Get("font-family").Split(',')[0].Trim('"', '\'', ' '), Spacing = Number("letter-spacing", 0), Upper = Get("text-transform") == "uppercase", NoWrap = Get("white-space") is "nowrap" or "pre",
            TextShadow = Shadow(Get("text-shadow"), font), TextAlign = Get("text-align", "left"),
            LineHeight = Get("line-height", "1.3").Any(char.IsLetter) ? line.Value / Math.Max(1, font) : line.Kind == UnitKind.Percent ? line.Value / 100 : Math.Clamp(line.Value, .5f, 10),
        };
    }

    private static UiStyle Layout(UiElement e, Func<string, string, string> get, float font, Func<string, float, float> number)
    {
        UiLength Size(string name) => UiLength.Parse(get(name, "auto"), font, UiLength.Auto);
        bool inline = e.Children.Count > 0 && e.Children.All(c => Inline.Contains(c.Tag)), root = e.Parent is null;
        var display = get("display", inline ? "text" : "block").Replace("inline-", "");
        bool text = display == "text", flex = display == "flex";
        var direction = get("flex-direction", flex ? "row" : "column");
        var grow = get("flex", "").Split(' ')[0];
        var overflow = get("overflow-y", get("overflow", ""));
        var place = Sides("inset", get, font, UiLength.Auto);
        UiLength Edge(string name, UiLength inset) => get(name, "") is { Length: > 0 } own ? UiLength.Parse(own, font, UiLength.Auto) : inset;
        return UiStyle.Usual with
        {
            Hidden = display == "none" || get("visibility", "") == "hidden" || e.Tag is "before" or "after" && get("content", "").Length == 0,
            Flex = flex, Row = text || direction.StartsWith("row", StringComparison.Ordinal), Reverse = direction.EndsWith("reverse", StringComparison.Ordinal),
            Wrap = text || get("flex-wrap", "") == "wrap", Absolute = get("position", "") is "absolute" or "fixed", Clips = overflow is "hidden" or "scroll" or "auto", Scrolls = overflow is "scroll" or "auto",
            Justify = get("justify-content", "start").Replace("flex-", ""), Align = get("align-items", text ? "center" : "stretch").Replace("flex-", ""), AlignSelf = get("align-self", "").Replace("flex-", ""),
            Grow = number("flex-grow", float.TryParse(grow, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0), Gap = number("gap", text ? font * .28f : 0),
            Width = root ? new(100, UnitKind.Percent) : Size("width"), Height = root ? new(100, UnitKind.Percent) : Size("height"),
            MinWidth = Size("min-width"), MinHeight = Size("min-height"), MaxWidth = Size("max-width"), MaxHeight = Size("max-height"),
            Margin = Sides("margin", get, font, Zero), Padding = Sides("padding", get, font, Zero), Place = new(Edge("left", place.Left), Edge("top", place.Top), Edge("right", place.Right), Edge("bottom", place.Bottom)),
        };
    }

    private static readonly UiLength Zero = new(0, UnitKind.Pixels);

    private static UiSides Sides(string name, Func<string, string, string> get, float font, UiLength usual)
    {
        var all = get(name, "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => UiLength.Parse(t, font, usual)).ToArray();
        // как в CSS: одно — всем, два — верх-низ и бока, четыре — по часовой стрелке сверху
        UiLength One(int n) => all.Length switch { 0 => usual, 1 => all[0], 2 => all[n % 2], 3 => n == 3 ? all[1] : all[n], _ => all[n] };
        UiLength Own(string side, int n) => get($"{name}-{side}", "") is { Length: > 0 } text ? UiLength.Parse(text, font, usual) : One(n);
        return new(Own("left", 3), Own("top", 0), Own("right", 1), Own("bottom", 2));
    }

    /// <summary>Рамка: общая, а поверх неё — своя у каждой стороны.</summary>
    private static (UiEdges, UiBorderColors) Border(Func<string, string, string> get, float font)
    {
        var all = Line(get("border", ""), font);
        float width = UiLength.Parse(get("border-width", ""), font, new(all.Width, UnitKind.Pixels)).Value;
        var color = CssColor.Parse(get("border-color", "")) ?? all.Color;
        (float, Vector4) Side(string name)
        {
            var own = get($"border-{name}", "") is { Length: > 0 } text ? Line(text, font) : (width, color);
            return (Math.Max(0, UiLength.Parse(get($"border-{name}-width", ""), font, new(own.Item1, UnitKind.Pixels)).Value), CssColor.Parse(get($"border-{name}-color", "")) ?? own.Item2);
        }
        var (l, lc) = Side("left");
        var (t, tc) = Side("top");
        var (r, rc) = Side("right");
        var (b, bc) = Side("bottom");
        return (new(l, t, r, b), new(lc, tc, rc, bc));
    }

    private static (float Width, Vector4 Color) Line(string text, float font)
    {
        var words = CssWords.Split(text, ' ');
        if (words.Count == 0 || words[0] is "none" or "0") return (0, Vector4.One);
        var (width, color) = (1f, Vector4.One);
        foreach (var word in words)
            if (char.IsAsciiDigit(word[0]) || word[0] == '.') width = Math.Max(0, UiLength.Parse(word, font, new(1, UnitKind.Pixels)).Value);
            else if (CssColor.Parse(word) is { } c) color = c;
        return (width, color);
    }

    /// <summary>0 2px 12px rgba(0,0,0,.8). Внутренние тени не умеем.</summary>
    private static UiShadow? Shadow(string text, float font)
    {
        if (CssWords.Split(text, ',').FirstOrDefault() is not { } first || first.Contains("inset", StringComparison.Ordinal)) return null;
        var color = new Vector4(0, 0, 0, 1);
        var n = new List<float>();
        foreach (var word in CssWords.Split(first, ' '))
            if (CssColor.Parse(word) is { } c) color = c;
            else if (char.IsAsciiDigit(word[0]) || word[0] is '-' or '.') n.Add(UiLength.Parse(word, font, Zero).Value);
        return n.Count < 2 ? null : new UiShadow(new(n[0], n[1]), n.Count > 2 ? Math.Max(0, n[2]) : 0, n.Count > 3 ? n[3] : 0, color);
    }

    /// <summary>translate(10px, 0) scale(1.1) rotate(15deg): сдвиг, размер и поворот по часовой (градусы).</summary>
    private static (Vector2 Move, float Scale, float Turn) Transform(string text, float font)
    {
        var (move, scale, turn) = (Vector2.Zero, 1f, 0f);
        foreach (var one in CssWords.Split(text, ' '))
        {
            int open = one.IndexOf('(');
            if (open < 0) continue;
            if (one[..open] == "rotate")
            {
                turn += Angle(CssWords.Inside(one, open + 1).FirstOrDefault() ?? "");
                continue;
            }
            var n = CssWords.Inside(one, open + 1).Select(t => UiLength.Parse(t, font, Zero).Value).ToArray();
            if (n.Length == 0) continue;
            switch (one[..open])
            {
                case "translate": move += new Vector2(n[0], n.Length > 1 ? n[1] : 0); break;
                case "translateX": move.X += n[0]; break;
                case "translateY": move.Y += n[0]; break;
                case "scale": scale *= n[0]; break;
            }
        }
        return (move, Math.Max(0, scale), turn);
    }

    /// <summary>45deg, .25turn, 1.57rad, 50grad → градусы.</summary>
    private static float Angle(string word)
    {
        foreach (var (unit, k) in new[] { ("deg", 1f), ("grad", .9f), ("rad", 180 / MathF.PI), ("turn", 360f) })
            if (word.EndsWith(unit, StringComparison.Ordinal) && float.TryParse(word[..^unit.Length], NumberStyles.Float, CultureInfo.InvariantCulture, out float n)) return n * k;
        return float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float plain) ? plain : 0;
    }

    private static float Seconds(string word) => word.EndsWith("ms", StringComparison.Ordinal) && float.TryParse(word[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out float ms) ? ms / 1000
        : word.EndsWith('s') && float.TryParse(word[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out float s) ? s : float.NaN;

    /// <summary>transition: all .2s — сколько секунд вид меняется плавно.</summary>
    private static float Transition(Func<string, string, string> get) =>
        CssWords.Split(get("transition", get("transition-duration", "")).Replace(',', ' '), ' ').Select(Seconds).Where(s => !float.IsNaN(s)).DefaultIfEmpty(0).Max();

    private static UiAnimation? Animation(string text)
    {
        var words = CssWords.Split(CssWords.Split(text, ',').FirstOrDefault() ?? "", ' ');
        var times = words.Select(Seconds).Where(s => !float.IsNaN(s)).ToList();
        var name = words.FirstOrDefault(w => char.IsLetter(w[0]) && w is not ("infinite" or "alternate" or "ease" or "linear" or "ease-in" or "ease-out" or "ease-in-out" or "both" or "forwards" or "none"));
        if (name is null || times.Count == 0 || times[0] <= 0) return null;
        float count = words.Contains("infinite") ? float.PositiveInfinity : words.Select(w => float.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : 0).Max();
        return new UiAnimation(name, times[0], times.Count > 1 ? times[1] : 0, count > 0 ? count : 1, words.Contains("alternate"));
    }

    private static string Url(string text)
    {
        int start = text.IndexOf("url(", StringComparison.Ordinal), end = start < 0 ? -1 : text.IndexOf(')', start);
        return end < 0 ? "" : text[(start + 4)..end].Trim('"', '\'', ' ');
    }
}

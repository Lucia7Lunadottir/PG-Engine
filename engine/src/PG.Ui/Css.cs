namespace PG.Pages;

/// <summary>Одна часть селектора: button.big#play:hover. Child — перед ней «&gt;»: только прямой родитель.</summary>
internal sealed record CssPart(string Tag, string Id, string[] Classes, string[] States, bool Child);

/// <summary>Кому подходит правило.</summary>
public sealed class CssSelector
{
    private readonly CssPart[] parts;

    private CssSelector(CssPart[] parts) => this.parts = parts;

    /// <summary>Кто точнее, тот главнее: id, потом классы, потом теги.</summary>
    public int Weight => parts.Sum(p => (p.Id.Length > 0 ? 10000 : 0) + (p.Classes.Length + p.States.Length) * 100 + (p.Tag.Length > 0 ? 1 : 0));

    /// <summary>null — такого мы не понимаем.</summary>
    public static CssSelector? Parse(string text)
    {
        var found = new List<CssPart>();
        bool child = false;
        foreach (var word in text.Replace(">", " > ").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word == ">")
            {
                child = true;
                continue;
            }
            if (Part(word, child) is not { } part) return null;
            found.Add(part);
            child = false;
        }
        return found.Count == 0 ? null : new CssSelector([.. found]);
    }

    private static CssPart? Part(string word, bool child)
    {
        string tag = "", id = "";
        var (classes, states) = (new List<string>(), new List<string>());
        for (int i = 0; i < word.Length;)
        {
            char kind = word[i];
            int start = kind is '.' or '#' or ':' ? i + 1 : i, end = start;
            while (end < word.Length && word[end] is not ('.' or '#' or ':')) end++;
            var name = word[start..end];
            if (name.Length == 0 || !name.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '*')) return null;
            if (kind == '.') classes.Add(name);
            else if (kind == '#') id = name;
            else if (kind == ':') states.Add(name);
            else tag = name == "*" ? "" : name.ToLowerInvariant();
            i = end;
        }
        return new CssPart(tag, id, [.. classes], [.. states], child);
    }

    public bool Fits(UiElement element) => Fits(element, parts.Length - 1);

    private bool Fits(UiElement element, int n)
    {
        if (!Matches(element, parts[n])) return false;
        if (n == 0) return true;
        if (parts[n].Child) return element.Parent is { } direct && Fits(direct, n - 1);
        for (var up = element.Parent; up is not null; up = up.Parent)
            if (Fits(up, n - 1)) return true;
        return false;
    }

    private static bool Matches(UiElement e, CssPart p)
    {
        if ((p.Tag.Length > 0 && p.Tag != e.Tag && !(p.Tag is "root" or "html" && e.Parent is null)) || (p.Id.Length > 0 && p.Id != e.Id)) return false;
        foreach (var name in p.Classes)
            if (!e.HasClass(name)) return false;
        foreach (var state in p.States)
            if (!(state switch
            {
                "hover" => e.Hovered, "active" => e.Pressed, "disabled" => e.Disabled, "enabled" => !e.Disabled, "root" => e.Parent is null,
                "first-child" => e.Parent?.Children[0] == e, "last-child" => e.Parent?.Children[^1] == e, _ => false,
            })) return false;
        return true;
    }
}

/// <summary>Правило CSS: кому и что.</summary>
public sealed record CssRule(CssSelector Selector, IReadOnlyList<(string Property, string Value)> Declarations, int Order);

/// <summary>Читает CSS. Непонятное правило пропускается, остальные работают.</summary>
public static class CssReader
{
    public static List<CssRule> Read(string css)
    {
        var rules = new List<CssRule>();
        css = WithoutComments(css);
        int at = 0;
        while (at < css.Length)
        {
            int open = css.IndexOf('{', at);
            if (open < 0) break;
            var head = css[at..open].Trim();
            int close = Closing(css, open);
            at = close + 1;
            if (head.StartsWith('@')) continue;         // @media, @font-face: пока не умеем
            close = Math.Clamp(close, open + 1, Math.Max(open + 1, css.Length));
            var inside = Declarations(open + 1 >= css.Length ? "" : css[(open + 1)..Math.Min(close, css.Length)]);
            foreach (var one in head.Split(','))
                if (CssSelector.Parse(one.Trim()) is { } selector) rules.Add(new CssRule(selector, inside, rules.Count));
        }
        return rules;
    }

    private static int Closing(string css, int open)
    {
        for (int i = open, depth = 0; i < css.Length; i++)
        {
            if (css[i] == '{') depth++;
            else if (css[i] == '}' && --depth == 0) return i;
        }
        return Math.Max(open + 1, css.Length - 1);
    }

    private static string WithoutComments(string css)
    {
        for (int start; (start = css.IndexOf("/*", StringComparison.Ordinal)) >= 0;)
        {
            int end = css.IndexOf("*/", start + 2, StringComparison.Ordinal);
            css = css[..start] + " " + (end < 0 ? "" : css[(end + 2)..]);
        }
        return css;
    }

    public static List<(string Property, string Value)> Declarations(string text)
    {
        var result = new List<(string, string)>();
        foreach (var one in text.Split(';'))
        {
            int colon = one.IndexOf(':');
            if (colon <= 0) continue;
            string name = one[..colon].Trim(), value = one[(colon + 1)..].Replace("!important", "", StringComparison.OrdinalIgnoreCase).Trim();
            if (name.Length > 0 && value.Length > 0) result.Add((name.StartsWith("--", StringComparison.Ordinal) ? name : name.ToLowerInvariant(), value));
        }
        return result;
    }
}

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
        // «.card:before» — это ребёнок карточки по имени before: его заводит UiPseudo
        text = text.Replace("::", ":").Replace(":before", " > before").Replace(":after", " > after");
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
            if (name.Length == 0 || !name.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '*'))
                return null;
            if (kind == '.') classes.Add(name);
            else if (kind == '#') id = name;
            else if (kind == ':') states.Add(name);
            else tag = name == "*" ? "" : name.ToLowerInvariant();
            i = end;
        }
        return new CssPart(tag, id, [.. classes], [.. states], child);
    }

    /// <summary>Правило для :before или :after; null — для обычных элементов.</summary>
    internal string? Pseudo => parts.Length > 1 && parts[^1].Tag is "before" or "after" ? parts[^1].Tag : null;

    /// <summary>Чей это :before. Состояния (наведение) не важны: они ещё наступят.</summary>
    internal bool FitsOwner(UiElement element) => Fits(element, parts.Length - 2, false);

    public bool Fits(UiElement element) => Fits(element, parts.Length - 1, true);

    private bool Fits(UiElement element, int n, bool states)
    {
        if (!Matches(element, parts[n], states)) return false;
        if (n == 0) return true;
        if (parts[n].Child) return element.Parent is { } direct && Fits(direct, n - 1, states);
        for (var up = element.Parent; up is not null; up = up.Parent)
            if (Fits(up, n - 1, states)) return true;
        return false;
    }

    private static bool Matches(UiElement e, CssPart p, bool states)
    {
        if ((p.Tag.Length > 0 && p.Tag != e.Tag && !(p.Tag is "root" or "html" && e.Parent is null)) || (p.Id.Length > 0 && p.Id != e.Id))
            return false;
        foreach (var name in p.Classes)
            if (!e.HasClass(name)) return false;
        if (!states) return true;
        foreach (var state in p.States)
            if (!(state switch
            {
                "hover" => e.Hovered, "active" => e.Pressed, "disabled" => e.Disabled, "focus" or "focus-visible" => e.Focused, "checked" => e.Attributes.ContainsKey("checked"), "enabled" => !e.Disabled, "root" => e.Parent is null,
                "first-child" => e.Parent?.Children[0] == e, "last-child" => e.Parent?.Children[^1] == e, _ => false,
            })) return false;
        return true;
    }
}

/// <summary>Правило CSS: кому и что.</summary>
public sealed record CssRule(CssSelector Selector, IReadOnlyList<(string Property, string Value)> Declarations, int Order);

/// <summary>Один кадр @keyframes: в какой доле круга и что меняется.</summary>
public sealed record CssFrame(float At, IReadOnlyList<(string Property, string Value)> Declarations);

/// <summary>Файл CSS целиком: правила, шрифты (имя — файл) и анимации.</summary>
public sealed class CssSheet
{
    public List<CssRule> Rules { get; } = [];
    public Dictionary<string, string> Fonts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, List<CssFrame>> Animations { get; } = [];
}

/// <summary>Читает CSS. Непонятное правило пропускается, остальные работают.</summary>
public static class CssReader
{
    public static List<CssRule> Read(string css)
    {
        var sheet = new CssSheet();
        Read(css, sheet);
        return sheet.Rules;
    }

    public static void Read(string css, CssSheet into)
    {
        css = WithoutComments(css);
        foreach (var (head, body) in Blocks(css))
        {
            if (head.StartsWith("@font-face", StringComparison.OrdinalIgnoreCase)) Font(body, into);
            else if (head.Contains("keyframes", StringComparison.OrdinalIgnoreCase) && head[0] == '@')
                into.Animations[head.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1]] = Frames(body);
            else if (head.StartsWith('@')) continue;        // @media: пока не умеем
            else
            {
                var inside = Declarations(body);
                foreach (var one in head.Split(','))
                    if (CssSelector.Parse(one.Trim()) is { } selector)
                        into.Rules.Add(new CssRule(selector, inside, into.Rules.Count));
            }
        }
    }

    private static IEnumerable<(string Head, string Body)> Blocks(string css)
    {
        int at = 0;
        while (at < css.Length)
        {
            int open = css.IndexOf('{', at);
            if (open < 0) yield break;
            var head = css[at..open].Trim();
            int close = Closing(css, open);
            at = close + 1;
            close = Math.Clamp(close, open + 1, Math.Max(open + 1, css.Length));
            yield return (head, open + 1 >= css.Length ? "" : css[(open + 1)..Math.Min(close, css.Length)]);
        }
    }

    private static void Font(string body, CssSheet into)
    {
        string family = "", file = "";
        foreach (var (property, value) in Declarations(body))
            if (property == "font-family") family = value.Trim('"', '\'', ' ');
            else if (property == "src" && value.IndexOf("url(", StringComparison.Ordinal) is >= 0 and var url) file = value[(url + 4)..].Split(')')[0].Trim('"', '\'', ' ');
        if (family.Length > 0 && file.Length > 0) into.Fonts.TryAdd(family, file);
    }

    private static List<CssFrame> Frames(string body)
    {
        var result = new List<CssFrame>();
        foreach (var (head, inside) in Blocks(body))
            foreach (var one in head.Split(','))
            {
                float at = one.Trim() switch { "from" => 0, "to" => 1, var t => UiLength.Parse(t, 16, UiLength.Auto) is { Kind: UnitKind.Percent } l ? l.Value / 100 : -1 };
                if (at >= 0) result.Add(new CssFrame(Math.Min(1, at), Declarations(inside)));
            }
        return [.. result.OrderBy(f => f.At)];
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
            if (name.Length > 0 && value.Length > 0)
                result.Add((name.StartsWith("--", StringComparison.Ordinal) ? name : name.ToLowerInvariant(), value));
        }
        return result;
    }
}

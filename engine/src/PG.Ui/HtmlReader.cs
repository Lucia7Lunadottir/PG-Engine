using System.Net;
using System.Text;

namespace PG.Pages;

/// <summary>Страница: корень и её стили.</summary>
public sealed record UiPage(UiElement Root, IReadOnlyList<CssRule> Rules)
{
    /// <summary>Перевести видимые строки всех списков страницы по data-key их &lt;option&gt;: translate(ключ, как было).</summary>
    public void TranslateLists(Func<string, string, string> translate)
    {
        foreach (var list in Root.Everyone().Where(e => e.Tag == "select")) UiControls.TranslateOptions(list, translate);
    }

    /// <summary>@font-face: имя шрифта — файл.</summary>
    public IReadOnlyDictionary<string, string> Fonts { get; init; } = new Dictionary<string, string>();

    /// <summary>Холст: во сколько раз его точка больше точки страницы при таком экране. null — это страница HTML.</summary>
    public Func<System.Numerics.Vector2, float>? Scaler { get; init; }

    /// <summary>Прозрачность смешивается, как в Unity с линейным цветом (холсты Canvas); false — как в браузере.</summary>
    public bool LinearBlend { get; init; }

    /// <summary>@keyframes.</summary>
    public IReadOnlyDictionary<string, List<CssFrame>> Animations { get; init; } = new Dictionary<string, List<CssFrame>>();
}

/// <summary>Читает HTML. Незакрытые и лишние теги не страшны. Скрипты не выполняются: за них код игры.</summary>
public sealed class HtmlReader(string html, Func<string, string?> file)
{
    private static readonly HashSet<string> Alone = ["img", "br", "hr", "input", "meta", "link", "progress"];
    private const int Deepest = 256;

    private readonly CssSheet sheet = new();
    private int at;

    /// <summary>file — прочитать соседний файл: им бывает CSS.</summary>
    public static UiPage Read(string html, Func<string, string?> file) => new HtmlReader(html, file).Read();

    private UiPage Read()
    {
        var root = new UiElement("body");
        var open = new List<UiElement> { root };
        while (at < html.Length)
        {
            if (html[at] != '<')
            {
                int start = at;
                Words(open[^1], Until("<"), start);
            }
            else if (Starts("<!--")) Until("-->", skip: true);
            else if (Starts("<!") || Starts("<?")) Until(">", skip: true);
            else if (Starts("</"))
            {
                int start = at;
                Close(open, Until(">", skip: true)[2..].TrimEnd('>').Trim().ToLowerInvariant(), start);
            }
            else Open(open);
        }
        for (int i = 1; i < open.Count; i++) open[i].Source = open[i].Source with { Close = html.Length, End = html.Length };      // забыли закрыть
        if (root.Source.Close < 0)
            root.Source = new UiSource(0, Math.Max(0, root.Source.Open), html.Length, html.Length);
        UiPseudo.Add(root, sheet.Rules);
        return new UiPage(root, sheet.Rules) { Fonts = sheet.Fonts, Animations = sheet.Animations };
    }

    private bool Starts(string text) => string.CompareOrdinal(html, at, text, 0, text.Length) == 0;

    private string Until(string end, bool skip = false)
    {
        int found = html.IndexOf(end, at + (skip ? 0 : 1), StringComparison.OrdinalIgnoreCase);
        int stop = found < 0 ? html.Length : skip ? found + end.Length : found;
        var part = html[at..stop];
        at = stop;
        return part;
    }

    /// <summary>Кусок текста. У него тоже есть место: надпись рядом со значком правится отдельно.</summary>
    private static void Words(UiElement into, string raw, int start)
    {
        int from = start + raw.Length - raw.TrimStart().Length, to = start + raw.TrimEnd().Length;
        var place = new UiSource(from, from, to, to);
        var words = Squeeze(WebUtility.HtmlDecode(raw));
        if (words.Trim().Length == 0) return;
        if (into.Children.Count == 0 && into.Text.Length == 0)
        {
            into.Text = words.Trim();
            into.TextSource = place;
            return;
        }
        var part = new UiElement("span") { Text = words.Trim(), Source = place };
        into.Add(part);
    }

    /// <summary>Сколько бы ни было пробелов и переносов, на экране один.</summary>
    private static string Squeeze(string text)
    {
        var result = new StringBuilder();
        foreach (char c in text)
            if (!char.IsWhiteSpace(c)) result.Append(c);
            else if (result.Length == 0 || result[^1] != ' ') result.Append(' ');
        return result.ToString();
    }

    private void Close(List<UiElement> open, string tag, int start)
    {
        if (tag is "body" or "html")
        {
            if (open[0].Source.Close < 0)
                open[0].Source = new UiSource(0, Math.Max(0, open[0].Source.Open), start, html.Length);
            for (int i = 1; i < open.Count; i++)
                open[i].Source = open[i].Source with { Close = start, End = start };
            open.RemoveRange(1, open.Count - 1);
            return;
        }
        int found = open.FindLastIndex(e => e.Tag == tag);
        for (int i = open.Count - 1; i >= Math.Max(1, found) && found > 0; i--)
            open[i].Source = open[i].Source with { Close = start, End = i == found ? at : start };
        if (found > 0) open.RemoveRange(found, open.Count - found);
    }

    private void Open(List<UiElement> open)
    {
        int start = at++;
        var tag = Name().ToLowerInvariant();
        if (tag.Length == 0)            // просто знак «<» в тексте
        {
            Words(open[^1], "<", at - 1);
            return;
        }
        var element = new UiElement(tag);
        bool closed = Attributes(element);
        element.Source = new UiSource(start, at, at, at);
        if (Alone.Contains(tag) && Starts($"</{tag}>"))          // <progress></progress>
        {
            at += tag.Length + 3;
            element.Source = element.Source with { End = at };
        }
        if (tag == "body") open[0].Source = new UiSource(0, at, -1, -1);
        switch (tag)
        {
            case "html" or "body" or "head":
                foreach (var name in element.Classes) open[0].SetClass(name, true);
                foreach (var (name, value) in element.Attributes) open[0].Set(name, value);
                foreach (var (name, value) in element.Own) open[0].Own[name] = value;
                return;
            case "style":
                CssReader.Read(Raw("</style"), sheet);
                return;
            case "script" or "title":
                Raw($"</{tag}");
                return;
            case "meta":
                return;
            case "link":
                if (element.Get("href") is { Length: > 0 } href && file(href) is { } css)
                    CssReader.Read(css, sheet);
                return;
            case "br":
                open[^1].Text += open[^1].Children.Count == 0 ? "\n" : "";
                return;
        }
        if (tag == "input")
            element.SetClass("pg-" + (element.Get("type") is { Length: > 0 } kind ? kind : "text"), true);
        var parent = open[^1];
        if (tag == "option")            // варианты списка — не элементы, а его данные
        {
            if (parent.Tag == "option") open.RemoveAt(open.Count - 1);
            UiControls.AddOption(open[^1], Until("<").Trim(), element);
            return;
        }
        if (parent.Text.Length > 0 && parent.Children.Count == 0)       // «текст <b>ещё</b>»: первый кусок тоже становится частью
        {
            var first = new UiElement("span") { Text = parent.Text, Source = parent.TextSource };
            parent.Text = "";
            parent.Add(first);
        }
        parent.Add(element);
        if (!closed && !Alone.Contains(tag) && open.Count < Deepest) open.Add(element);
    }

    private string Raw(string end)
    {
        int found = html.IndexOf(end, at, StringComparison.OrdinalIgnoreCase), stop = found < 0 ? html.Length : found;
        var text = html[at..stop];
        at = stop;
        Until(">", skip: true);
        return text;
    }

    private string Name()
    {
        int start = at;
        while (at < html.Length && (char.IsLetterOrDigit(html[at]) || html[at] is '-' or '_' or ':')) at++;
        return html[start..at];
    }

    /// <summary>true — тег закрыт сразу: &lt;div/&gt;.</summary>
    private bool Attributes(UiElement to)
    {
        while (at < html.Length)
        {
            while (at < html.Length && char.IsWhiteSpace(html[at])) at++;
            if (at >= html.Length) return true;
            if (html[at] == '>')
            {
                at++;
                return false;
            }
            if (Starts("/>"))
            {
                at += 2;
                return true;
            }
            var name = Name().ToLowerInvariant();
            if (name.Length == 0)
            {
                at++;
                continue;
            }
            Put(to, name, at < html.Length && html[at] == '=' ? Value() : "");
        }
        return true;
    }

    private string Value()
    {
        at++;
        if (at >= html.Length) return "";
        char quote = html[at];
        int start;
        if (quote is '"' or '\'')
        {
            start = ++at;
            while (at < html.Length && html[at] != quote) at++;
            var inside = html[start..at];
            at = Math.Min(html.Length, at + 1);
            return WebUtility.HtmlDecode(inside);
        }
        start = at;
        while (at < html.Length && !char.IsWhiteSpace(html[at]) && html[at] != '>') at++;
        return html[start..at];
    }

    private static void Put(UiElement to, string name, string value)
    {
        if (name == "id") to.Id = value;
        else if (name == "class")
            foreach (var one in value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                to.SetClass(one, true);
        else if (name == "style")
            foreach (var (property, text) in CssReader.Declarations(value)) to.Own[property] = text;
        else to.Set(name, value);
    }
}

using System.Globalization;
using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Вызов метода в атрибуте события страницы: <c>onclick="Menu.Buy(5)"</c>. Method — «Компонент.Метод», Argument — то,
/// что в скобках, без кавычек; пусто — скобок нет. Так же строку разбирает игра (PlayUi.Call).
/// </summary>
public sealed record PageCall(string Method, string Argument)
{
    public static PageCall Parse(string text)
    {
        text = text.Trim();
        int open = text.IndexOf('(');
        if (open < 0) return new PageCall(text.TrimEnd(';'), "");
        string inside = text[(open + 1)..].TrimEnd(')', ';', ' ').Trim('\'', '"');
        return new PageCall(text[..open].Trim(), inside);
    }

    /// <summary>Строка для атрибута. kind — что нужно методу ("" — ничего, "float", "int", "bool", остальное — текст).</summary>
    public string ToText(string kind)
    {
        if (Method.Length == 0) return "";
        if (kind.Length == 0) return Method;
        string inside = kind is "float" or "int" or "bool" ? Argument : $"'{Argument}'";
        return $"{Method}({inside})";
    }
}

/// <summary>
/// Карточка «События» у элемента страницы HTML в «Свойствах» (её 16.12): что вызвать, когда нажали, поменяли значение
/// или нажали «Назад». Вместо строки руками — выбор метода из списка и поле для его значения.
/// <para>
/// Метод вызывается у компонента на том же объекте, где стоит UI Document с этой страницей. Какой это объект, страница
/// не знает, поэтому в списке — методы всех компонентов проекта.
/// </para>
/// </summary>
public sealed class PageEvents : VisualElement
{
    /// <summary>Атрибут события и ключ его названия. onchange — только у поля ввода и списка: метод получает новое значение.</summary>
    internal static readonly (string Attribute, string Word)[] Events =
        [("onclick", "page.on_click"), ("onchange", "page.on_change"), ("onback", "page.on_back")];

    /// <summary>Пункт списка «Ничего»: пустой пункт выпадающий список «Свойств» не показывает.</summary>
    internal const string None = "-";

    private readonly Action<string, string> write;

    /// <param name="tag">Тег элемента: от него зависит, какие события у него бывают.</param>
    /// <param name="attributes">Атрибуты элемента, как их прислал редактор.</param>
    /// <param name="write">Записать атрибут: имя и новая строка.</param>
    public PageEvents(string tag, JsonElement attributes, Action<string, string> write)
    {
        this.write = write;
        EditorWords.Load(["page.events", "page.events_hint", "page.events_change_hint", "page.event_value", "event.nothing", .. Events.Select(e => e.Word)]);
        style.flexDirection = FlexDirection.Column;
        var card = new Foldout { text = EditorWords.Of("page.events") };
        card.AddToClassList("pg-card");
        foreach (var (attribute, word) in Events.Where(e => Fits(e.Attribute, tag)))
        {
            string now = attributes.TryGetProperty(attribute, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
            card.Add(Line(attribute, EditorWords.Of(word), PageCall.Parse(now)));
        }
        string hint = EditorWords.Of("page.events_hint");
        if (Fits("onchange", tag)) hint += " " + EditorWords.Of("page.events_change_hint");
        card.Add(new HelpBox(hint, HelpBoxMessageType.Info));
        Add(card);
    }

    /// <summary>Бывает ли такое событие у элемента с этим тегом.</summary>
    public static bool Fits(string attribute, string tag) => attribute != "onchange" || tag is "input" or "select";

    /// <summary>Одно событие: список методов и, если методу нужно значение, поле для него.</summary>
    private VisualElement Line(string attribute, string title, PageCall call)
    {
        var known = Schema.AllCalls();
        List<string> names = [None, .. known.Keys.Order(StringComparer.Ordinal)];
        if (call.Method.Length > 0 && !known.ContainsKey(call.Method)) names.Add(call.Method);     // написано руками или метод переименовали: не теряем
        string kind = known.GetValueOrDefault(call.Method, call.Argument.Length > 0 ? "str" : "");
        bool takesNew = attribute == "onchange";                // метод получает новое значение поля: своё значение не задают
        var line = new VisualElement();
        line.style.flexDirection = FlexDirection.Column;
        line.AddToClassList("pg-page-event");
        var method = new DropdownField(title, names, -1) { formatListItemCallback = m => m == None ? EditorWords.Of("event.nothing") : m };
        method.SetValueWithoutNotify(call.Method.Length == 0 ? None : call.Method);
        method.RegisterValueChangedCallback(e =>
        {
            string chosen = e.newValue == None ? "" : e.newValue;
            string wanted = takesNew ? "" : known.GetValueOrDefault(chosen, "");
            write(attribute, new PageCall(chosen, Start(wanted)).ToText(wanted));
        });
        line.Add(method);
        if (takesNew) return line;
        void Told(string text)
        {
            var changed = call with { Argument = text };
            write(attribute, changed.ToText(kind));
        }
        if (Argument(kind, call.Argument, Told) is { } argument) line.Add(argument);
        return line;
    }

    /// <summary>С чего начинает значение метода, которому оно нужно.</summary>
    private static string Start(string kind) => kind switch
    {
        "float" or "int" => "0",
        "bool" => "false",
        _ => "",
    };

    /// <summary>
    /// Поле для значения метода; null — методу ничего не нужно. told получает значение строкой, как оно встанет в скобки.
    /// Число печатают в обычном поле: в HTML оно всё равно текст; не число (буквы) — не записывается.
    /// </summary>
    private static VisualElement? Argument(string kind, string now, Action<string> told)
    {
        if (kind.Length == 0) return null;
        string caption = EditorWords.Of("page.event_value");
        if (kind == "bool")
        {
            var flag = new Toggle(caption) { value = now == "true" };
            flag.RegisterValueChangedCallback(e => told(e.newValue ? "true" : "false"));
            return flag;
        }
        var text = new TextField(caption) { value = now };
        text.RegisterValueChangedCallback(e =>
        {
            if (Plain(kind, e.newValue) is { } plain) told(plain);
            else text.SetValueWithoutNotify(now);
        });
        return text;
    }

    /// <summary>Значение, как оно пишется в скобках: число — с точкой, целое — без дроби, текст — как есть. null — это не число.</summary>
    public static string? Plain(string kind, string typed)
    {
        typed = typed.Trim();
        if (kind is not ("float" or "int")) return typed;
        if (!float.TryParse(typed.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float number)) return null;
        if (kind == "int") return ((int)MathF.Round(number)).ToString(CultureInfo.InvariantCulture);
        return number.ToString("0.####", CultureInfo.InvariantCulture);
    }
}

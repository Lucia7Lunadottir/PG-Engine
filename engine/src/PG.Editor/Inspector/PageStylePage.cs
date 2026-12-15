using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Элемент страницы интерфейса (вкладка «Интерфейс», режим стилей) в «Свойствах»: текст, атрибуты и стили.
/// Серым — что сказано в CSS; впишешь своё — оно главнее (style="…" в HTML). Правка — через редактор, Ctrl+Z работает.
/// </summary>
public sealed class PageStylePage : VisualElement
{
    /// <summary>Пустой вариант списка — «как в CSS».</summary>
    private static readonly string[] Unset = [""];

    /// <summary>Группа → стили. Варианты — выбор из списка; Color — строка и цвет; остальное — строка.</summary>
    internal static readonly (string Group, (string Name, string[]? Options, bool Color)[] Styles)[] Groups =
    [
        ("place", [
            ("position", ["", "absolute", "relative"], false),
            ("left", null, false),
            ("top", null, false),
            ("right", null, false),
            ("bottom", null, false),
            ("width", null, false),
            ("height", null, false),
            ("margin", null, false),
            ("padding", null, false),
        ]),
        ("children", [
            ("display", ["", "flex", "block", "none"], false),
            ("flex-direction", ["", "row", "column"], false),
            ("gap", null, false),
            ("justify-content", ["", "start", "center", "end", "space-between", "space-evenly"], false),
            ("align-items", ["", "stretch", "start", "center", "end"], false),
            ("flex", null, false),
            ("overflow", ["", "hidden", "auto"], false),
        ]),
        ("look", [
            ("background", null, true),
            ("opacity", null, false),
            ("border", null, false),
            ("border-radius", null, false),
            ("box-shadow", null, false),
            ("background-image", null, false),
        ]),
        ("words", [
            ("color", null, true),
            ("font-size", null, false),
            ("font-weight", ["", "normal", "bold"], false),
            ("font-style", ["", "normal", "italic"], false),
            ("font-family", null, false),
            ("text-align", ["", "left", "center", "right"], false),
            ("letter-spacing", null, false),
            ("line-height", null, false),
            ("text-transform", ["", "none", "uppercase"], false),
            ("text-shadow", null, false),
        ]),
        ("motion", [
            ("transition", null, false),
            ("transform", null, false),
            ("animation", null, false),
        ]),
    ];

    /// <summary>Атрибуты элемента; src — только у картинки, placeholder — у поля ввода. События (onclick…) — в карточке <see cref="PageEvents"/>.</summary>
    private static readonly string[] Attributes = ["id", "class", "src", "placeholder"];

    public PageStylePage(JsonElement what)
    {
        EditorWords.Load(["page.text", "page.nothing", .. Groups.Select(g => $"page.{g.Group}")]);
        style.flexDirection = FlexDirection.Column;
        AddToClassList("pg-page-style");
        if (!what.TryGetProperty("element", out var element) || element.ValueKind != JsonValueKind.Object)
        {
            Add(new HelpBox(EditorWords.Of("page.nothing"), HelpBoxMessageType.Info));
            return;
        }
        Add(Main(element));
        Add(new PageEvents(Text(element, "tag"), element.GetProperty("attributes"), (name, text) => Set("attribute", name, text)));
        var own = element.GetProperty("own");
        var css = element.GetProperty("css");
        foreach (var (group, styles) in Groups)
        {
            var card = new Foldout { text = EditorWords.Of($"page.{group}") };
            card.AddToClassList("pg-card");
            foreach (var (name, options, color) in styles)
                card.Add(options is null ? Line(name, Text(own, name), Text(css, name), color) : Choice(name, options, Text(own, name) is { Length: > 0 } mine ? mine : Text(css, name)));
            Add(card);
        }
    }

    private static string Text(JsonElement map, string name) => map.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    private static void Set(string what, string name, string value, string? merge = null)
    {
        var with = new Dictionary<string, object?> { ["what"] = what, ["name"] = name, ["value"] = value };
        if (merge is not null) with["merge"] = merge;
        ExtensionHost.Current.Bridge.Call("page_set", with);
    }

    /// <summary>Текст (если его можно править) и атрибуты.</summary>
    private static VisualElement Main(JsonElement element)
    {
        var main = new VisualElement();
        main.style.flexDirection = FlexDirection.Column;
        main.AddToClassList("pg-page-main");
        var title = new Label(Text(element, "tag"));        // что за элемент: button, div… — внутри блока, чтобы стоял с тем же отступом от края
        title.AddToClassList("pg-group");
        main.Add(title);
        if (element.GetProperty("writes").GetBoolean())
        {
            var words = new TextField(EditorWords.Of("page.text")) { value = Text(element, "text") };
            words.RegisterValueChangedCallback(e => Set("text", "", e.newValue));
            main.Add(words);
        }
        string tag = Text(element, "tag");
        var attributes = element.GetProperty("attributes");
        foreach (var name in Attributes)
        {
            bool shown = name switch { "src" => tag == "img", "placeholder" => tag == "input", _ => true };
            if (!shown) continue;
            string value = name switch
            {
                "id" => Text(element, "id"),
                "class" => string.Join(" ", element.GetProperty("classes").EnumerateArray().Select(c => c.GetString()!)),
                _ => Text(attributes, name),
            };
            var box = new TextField(name) { value = value };
            box.RegisterValueChangedCallback(e => Set("attribute", name, e.newValue.Trim()));
            main.Add(box);
        }
        return main;
    }

    /// <summary>Стиль строкой; серым — значение из CSS. У цвета ещё и выбор цвета рядом.</summary>
    private static VisualElement Line(string name, string own, string css, bool color)
    {
        var box = new TextField(name) { value = own, placeholder = css };
        box.RegisterValueChangedCallback(e => Set("style", name, e.newValue.Trim()));
        if (!color) return box;
        var row = new Row();
        row.AddToClassList("pg-pair");
        box.style.flexGrow = 1;
        row.Add(box);
        string now = own.Length > 0 ? own : css;
        var pick = new ColorField { value = now.StartsWith('#') && now.Length == 7 ? now : "#000000" };
        pick.RegisterValueChangedCallback(e => Set("style", name, e.newValue, merge: $"page color {name}"));
        row.Add(pick);
        return row;
    }

    private static DropdownField Choice(string name, string[] options, string value)
    {
        var shown = name == "flex-direction" ? value : value.Replace("flex-", "");      // flex-start в CSS — start в списке
        var list = new DropdownField(name, [.. options], Math.Max(0, Array.IndexOf(options, shown)));
        list.RegisterValueChangedCallback(e => Set("style", name, e.newValue));
        return list;
    }
}

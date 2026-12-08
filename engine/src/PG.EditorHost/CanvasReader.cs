using System.Globalization;
using System.Text.Json;
using PG.Core;
using PG.Pages;

namespace PG.EditorHost;

/// <summary>Переводит то, что нарисовано на вкладке «Интерфейс», в страницу.</summary>
public static class CanvasReader
{
    public static UiPage Read(JsonElement items)
    {
        var root = new UiElement("body");
        if (items.ValueKind != JsonValueKind.Object) return new UiPage(root, []);
        var all = items.EnumerateObject().Where(i => i.Value.ValueKind == JsonValueKind.Object)
            .Select(i => (Id: i.Name, Values: new ComponentReader(i.Value))).OrderBy(i => i.Values.Float("order", 0)).ToList();
        var known = all.ToDictionary(i => i.Id, i => i.Values);
        var made = all.ToDictionary(i => i.Id, i => Element(i.Id, i.Values, known.TryGetValue(i.Values.Text("parent", ""), out var p) ? p.Text("layout", "Free") : "Free"));
        foreach (var (id, values) in all)
        {
            var parent = made.GetValueOrDefault(values.Text("parent", ""), root);
            if (parent.Text.Length > 0) Label(parent);
            parent.Add(made[id]);
        }
        return new UiPage(root, all.Where(i => i.Values.Text("type", "") == "Button").SelectMany(Paint).ToList());
    }

    /// <summary>Цвет кнопки — правилом, а не своим стилем: тогда его может сменить наведение.</summary>
    private static List<CssRule> Paint((string Id, ComponentReader Values) button)
    {
        var usual = button.Values.Text("color", "#00000000");
        return CssReader.Read($".{Class(button.Id)} {{ background: {usual} }} .{Class(button.Id)}:hover {{ background: {button.Values.Text("hover_color", usual)} }}");
    }

    private static string Class(string id) => "k-" + id;

    /// <summary>У элемента с детьми надпись тоже становится ребёнком.</summary>
    private static void Label(UiElement e)
    {
        var label = new UiElement("div") { Text = e.Text };
        foreach (var name in new[] { "color", "font-size", "font-weight", "text-align", "align-items", "justify-content" })
            if (e.Own.TryGetValue(name, out var value)) label.Own[name] = value;
        (label.Own["position"], label.Own["left"], label.Own["right"], label.Own["top"], label.Own["bottom"]) = ("absolute", "0", "0", "0", "0");
        e.Text = "";
        e.Add(label);
    }

    private static string Px(float v) => v.ToString(CultureInfo.InvariantCulture) + "px";

    /// <summary>layout — как расставляет детей родитель: Free, Row или Column.</summary>
    private static UiElement Element(string id, ComponentReader c, string layout)
    {
        var kind = c.Text("type", "Panel");
        bool picture = c.Text("source", "").Length > 0;
        var e = new UiElement(kind switch { "Button" => "button", "ProgressBar" => "progress", "Image" when picture => "img", _ => "div" }) { Id = c.Text("name", "") };
        e.SetClass(Class(id), true);
        e.Set(Key, id);
        if (layout is "Row" or "Column") Flow(e, c, layout == "Row");
        else
        {
            e.Own["position"] = "absolute";
            Axis(e, c.Text("anchor_x", "Left"), c.Float("x", 0), c.Float("w", 100), "left", "right", "width", "Right");
            Axis(e, c.Text("anchor_y", "Top"), c.Float("y", 0), c.Float("h", 100), "top", "bottom", "height", "Bottom");
        }
        if (!c.Bool("active", true)) e.Own["display"] = "none";
        else if (c.Text("layout", "Free") is var own and not "Free") Children(e, c, own == "Row");
        if (c.Bool("clip", false)) e.Own["overflow"] = "hidden";
        Look(e, c, kind, picture);
        if (kind is "Text" or "Button") Words(e, c);
        return e;
    }

    /// <summary>Под этим атрибутом у элемента лежит его id на вкладке.</summary>
    public const string Key = "pg-key";

    private static void Look(UiElement e, ComponentReader c, string kind, bool picture)
    {
        e.Own["opacity"] = c.Float("opacity", 1).ToString(CultureInfo.InvariantCulture);
        e.Own["border-radius"] = Px(c.Float("radius", 0));
        if (c.Float("border", 0) is > 0 and var border) e.Own["border"] = $"{Px(border)} solid {c.Text("border_color", "#ffffff")}";
        if (e.Tag == "img") e.Set("src", c.Text("source", ""));
        else if (kind == "Panel" && picture) e.Own["background-image"] = $"url({c.Text("source", "")})";
        else if (kind is "Panel" or "Image") e.Own["background"] = c.Text("color", "#00000000");
        if (kind != "ProgressBar") return;
        e.Own["color"] = c.Text("color", "#ffffff");
        e.Set("value", c.Float("value", 1).ToString(CultureInfo.InvariantCulture));
    }

    private static void Words(UiElement e, ComponentReader c)
    {
        (e.Text, e.Own["color"], e.Own["font-size"]) = (c.Text("text", ""), c.Text("text_color", "#ffffff"), Px(c.Float("font_size", 24)));
        (e.Own["text-align"], e.Own["align-items"], e.Own["justify-content"], e.Own["padding"]) = (c.Text("text_align", "Center").ToLowerInvariant(), "center", "center", "0");
        if (c.Bool("bold", false)) e.Own["font-weight"] = "bold";
    }

    /// <summary>Стоит в ряду родителя. Stretch — занять всё свободное.</summary>
    private static void Flow(UiElement e, ComponentReader c, bool row)
    {
        foreach (var (anchor, size, length, along) in new[] { ("anchor_x", "w", "width", row), ("anchor_y", "h", "height", !row) })
            if (c.Text(anchor, "") != "Stretch") e.Own[length] = Px(c.Float(size, 100));
            else if (along) (e.Own["flex-grow"], e.Own[length]) = ("1", "0px");
            else e.Own["align-self"] = "stretch";
    }

    /// <summary>Сам расставляет детей.</summary>
    private static void Children(UiElement e, ComponentReader c, bool row)
    {
        static string Side(string name) => name switch { "Center" => "center", "End" => "end", "SpaceBetween" => "space-between", _ => "start" };
        (e.Own["display"], e.Own["flex-direction"], e.Own["gap"], e.Own["padding"]) = ("flex", row ? "row" : "column", Px(c.Float("gap", 0)), Px(c.Float("padding", 0)));
        (e.Own["justify-content"], e.Own["align-items"]) = (Side(c.Text("justify", "")), Side(c.Text("align", "")));
    }

    /// <summary>Якоря вкладки — в CSS.</summary>
    private static void Axis(UiElement e, string anchor, float offset, float size, string low, string high, string length, string far)
    {
        if (anchor == "Stretch")
        {
            (e.Own[low], e.Own[high]) = (Px(offset), Px(offset));
            return;
        }
        e.Own[length] = Px(size);
        if (anchor == far) e.Own[high] = Px(offset);
        else if (anchor == "Center") (e.Own[low], e.Own[$"margin-{low}"]) = ("50%", Px(offset - size / 2));
        else e.Own[low] = Px(offset);
    }
}

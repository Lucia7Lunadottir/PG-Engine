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
        if (items.ValueKind == JsonValueKind.Object)
            foreach (var item in items.EnumerateObject().Where(i => i.Value.ValueKind == JsonValueKind.Object).OrderBy(i => new ComponentReader(i.Value).Float("order", 0)))
                root.Add(Element(new ComponentReader(item.Value)));
        return new UiPage(root, []);
    }

    private static string Px(float v) => v.ToString(CultureInfo.InvariantCulture) + "px";

    private static UiElement Element(ComponentReader c)
    {
        var kind = c.Text("type", "Panel");
        var e = new UiElement(kind switch { "Button" => "button", "ProgressBar" => "progress", "Image" when c.Text("source", "").Length > 0 => "img", _ => "div" }) { Id = c.Text("name", "") };
        e.Own["position"] = "absolute";
        Axis(e, c.Text("anchor_x", "Left"), c.Float("x", 0), c.Float("w", 100), "left", "right", "width", "Right");
        Axis(e, c.Text("anchor_y", "Top"), c.Float("y", 0), c.Float("h", 100), "top", "bottom", "height", "Bottom");
        e.Own["opacity"] = c.Float("opacity", 1).ToString(CultureInfo.InvariantCulture);
        e.Own["border-radius"] = Px(c.Float("radius", 0));
        if (kind is "Panel" or "Button" || (kind == "Image" && e.Tag == "div")) e.Own["background"] = c.Text("color", "#00000000");
        if (kind == "ProgressBar")
        {
            e.Own["color"] = c.Text("color", "#ffffff");
            e.Set("value", c.Float("value", 1).ToString(CultureInfo.InvariantCulture));
        }
        if (e.Tag == "img") e.Set("src", c.Text("source", ""));
        if (kind is "Text" or "Button")
        {
            (e.Text, e.Own["color"], e.Own["font-size"]) = (c.Text("text", ""), c.Text("text_color", "#ffffff"), Px(c.Float("font_size", 24)));
            (e.Own["text-align"], e.Own["align-items"], e.Own["justify-content"], e.Own["padding"]) = ("center", "center", "center", "0");
        }
        return e;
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

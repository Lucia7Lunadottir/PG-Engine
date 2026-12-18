using System.Globalization;
using PG.Core;
using PG.Pages;

namespace PG.EditorHost;

/// <summary>
/// Связь Edge внутри Canvas: поля компонента становятся атрибутами edge-* элемента, по ним линию рисует PG.Ui/UiEdgeLines.cs.
/// В CanvasParts они лежат одной строкой: сравнить «изменилось ли» — одно сравнение строк.
/// </summary>
internal static class CanvasEdge
{
    private static readonly string[] Names = ["edge-from", "edge-to", "edge-shape", "edge-side", "edge-bend", "edge-width", "edge-color", "edge-arrow", "edge-gap", "edge-behind"];

    /// <summary>Атрибуты по порядку Names, через перевод строки; у объекта без Edge — пусто.</summary>
    public static string Attributes(EntityRecord record)
    {
        if (!record.Components.TryGetValue("Edge", out var json)) return "";
        var values = new ComponentReader(json);
        int alpha = (int)MathF.Round(Math.Clamp(values.Float("Opacity", 1), 0, 1) * 255);
        string color = values.Text("Color", "#cad3f5") is { Length: 7 } hex ? hex + alpha.ToString("x2", CultureInfo.InvariantCulture) : "#cad3f5ff";
        return string.Join('\n',
            values.Text("From", ""), values.Text("To", ""), values.Text("Shape", "Curve"), values.Text("Side", "Horizontal"),
            Number(values.Float("Bend", .5f)), Number(values.Float("Width", 4)), color, values.Bool("Arrow", false) ? "true" : "false",
            Number(values.Float("Gap", 0)), values.Bool("Behind", true) ? "true" : "false");
    }

    public static void Apply(UiElement element, string attributes)
    {
        var values = attributes.Split('\n');
        for (int i = 0; i < Names.Length; i++)
        {
            if (attributes.Length > 0 && i < values.Length) element.Set(Names[i], values[i]);
            else element.Unset(Names[i]);
        }
    }

    private static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

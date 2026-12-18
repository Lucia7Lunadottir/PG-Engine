using System.Globalization;
using System.Numerics;
using System.Text.Json;
using PG.Pages;

namespace PG.EditorHost;

/// <summary>
/// Вид кнопок по состояниям (ButtonLooks): кнопку выбрали, навели мышь, нажали — её объекты меняются, как от аниматора
/// кнопки в Unity. Вид не записывается в объекты: каждый кадр поверх того, что прочитано из игры, кладётся вид нынешнего
/// состояния кнопки. Ушла кнопка из состояния — объект снова такой, как в игре.
/// </summary>
internal sealed class StateLooks
{
    private sealed record Change(string Target, string Property, JsonElement Value);

    private readonly Dictionary<string, Dictionary<string, List<Change>>> parsed = [];

    /// <summary>Состояние кнопки, как у Selectable в Unity: выключена → нажата → под мышью → выбрана → обычная.</summary>
    public static string StateOf(UiElement e) => e.Disabled ? "disabled" : e.Pressed ? "pressed" : e.Hovered ? "hover" : e.Focused ? "selected" : "normal";

    /// <summary>Что сейчас поменять: объект → правки. buttons — кнопки холста (их вид и элемент).</summary>
    public Dictionary<string, List<(string Property, JsonElement Value)>> Now(IEnumerable<(string Looks, UiElement Element)> buttons)
    {
        var result = new Dictionary<string, List<(string, JsonElement)>>();
        foreach (var (looks, element) in buttons)
        {
            if (looks.Length == 0) continue;
            if (!Parse(looks).TryGetValue(StateOf(element), out var changes)) continue;
            foreach (var change in changes)
            {
                if (!result.TryGetValue(change.Target, out var list)) result[change.Target] = list = [];
                list.Add((change.Property, change.Value));
            }
        }
        return result;
    }

    /// <summary>Положить правки на прочитанный объект.</summary>
    public static CanvasParts Apply(CanvasParts parts, List<(string Property, JsonElement Value)> changes)
    {
        foreach (var (property, value) in changes)
        {
            switch (property)
            {
                case "Active":
                    parts.Active = value.ValueKind == JsonValueKind.True;
                    break;
                case "X" when value.ValueKind == JsonValueKind.Number:
                    parts.Rect = parts.Rect with { Position = new Vector2(value.GetSingle(), parts.Rect.Position.Y) };
                    break;
                case "Width" when value.ValueKind == JsonValueKind.Number:
                    parts.Rect = parts.Rect with { Size = new Vector2(value.GetSingle(), parts.Rect.Size.Y) };
                    break;
                case "Color" when parts.Image is { } image && Hex(value.GetString()) is { } color:
                    parts.Image = image with { Color = color };
                    break;
                case "Alpha" when parts.Image is { } image && value.ValueKind == JsonValueKind.Number:
                    parts.Image = image with { Alpha = value.GetSingle() };
                    break;
            }
        }
        return parts;
    }

    private Dictionary<string, List<Change>> Parse(string looks)
    {
        if (parsed.TryGetValue(looks, out var known)) return known;
        var states = new Dictionary<string, List<Change>>();
        try
        {
            using var document = JsonDocument.Parse(looks);
            foreach (var state in document.RootElement.EnumerateObject())
            {
                var changes = states[state.Name] = [];
                foreach (var one in state.Value.EnumerateArray())
                {
                    var target = one.GetProperty("object").GetString() ?? "";
                    var property = one.GetProperty("property").GetString() ?? "";
                    changes.Add(new Change(target, property, one.GetProperty("value").Clone()));
                }
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            states.Clear();             // испорченный вид — кнопка просто без него
        }
        parsed[looks] = states;
        return states;
    }

    private static Vector3? Hex(string? text)
    {
        if (text is not { Length: 7 } || text[0] != '#') return null;
        bool read(int at, out int value) => int.TryParse(text.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        if (!read(1, out int red) || !read(3, out int green) || !read(5, out int blue)) return null;
        return new Vector3(red, green, blue) / 255f;
    }
}

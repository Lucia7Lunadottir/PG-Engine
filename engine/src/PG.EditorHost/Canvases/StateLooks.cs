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
    public Dictionary<string, List<(string Property, JsonElement Value)>> Now(IEnumerable<(string Looks, UiElement Element, float Fade)> buttons)
    {
        var result = new Dictionary<string, List<(string, JsonElement)>>();
        foreach (var (looks, element, fade) in buttons)
        {
            if (looks.Length == 0) continue;
            var all = Parse(looks);
            foreach (var target in all.Values.SelectMany(c => c).Select(c => c.Target).Distinct())      // кого кнопка двигает: меняются плавно
                Add(result, target, "Fade", JsonSerializer.SerializeToElement(fade));
            foreach (var target in all.Values.SelectMany(c => c).Where(c => c.Property == "Active").Select(c => c.Target).Distinct())
                Add(result, target, "FadeActive", default);     // включение — проявлением, как значок в аниматоре Unity
            if (!all.TryGetValue(StateOf(element), out var changes)) continue;
            foreach (var change in changes) Add(result, change.Target, change.Property, change.Value);
        }
        return result;
    }

    private static void Add(Dictionary<string, List<(string, JsonElement)>> result, string target, string property, JsonElement value)
    {
        if (!result.TryGetValue(target, out var list)) result[target] = list = [];
        list.Add((property, value));
    }

    /// <summary>Положить правки на прочитанный объект.</summary>
    public static CanvasParts Apply(CanvasParts parts, List<(string Property, JsonElement Value)> changes)
    {
        bool fadeActive = false;
        foreach (var (property, value) in changes)
        {
            switch (property)
            {
                case "Active":
                    parts.Active = value.ValueKind == JsonValueKind.True;
                    break;
                case "X" when value.ValueKind == JsonValueKind.Number:
                    parts.Shift = new Vector2(value.GetSingle() - parts.Rect.Position.X, 0);     // сдвигом вида, не разметкой: едет плавно
                    break;
                case "FadeActive":
                    fadeActive = true;
                    break;
                case "Fade" when value.ValueKind == JsonValueKind.Number:
                    parts.LookFade = value.GetSingle();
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
        if (fadeActive)                     // объект остаётся на месте и проявляется или гаснет за время перехода кнопки
            (parts.LookOpacity, parts.Active) = (parts.Active ? 1 : 0, true);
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

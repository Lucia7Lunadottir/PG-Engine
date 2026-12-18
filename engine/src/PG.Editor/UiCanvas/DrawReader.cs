using System.Numerics;
using System.Text.Json;
using PG.Pages;

namespace PG.Editor.UiCanvas;

/// <summary>
/// Читает список рисования, который прислал редактор (холст раскладывает движок, тем же кодом, что в игре).
/// Обратное тому, что пишет PageServer.Show.
/// </summary>
public static class DrawReader
{
    public static List<UiDraw> Read(JsonElement draws) => [.. draws.EnumerateArray().Select(One)];

    private static UiDraw One(JsonElement d) => new(Box(d.GetProperty("box")), Box(d.GetProperty("clip")), Four(d.GetProperty("color")))
    {
        Radius = Number(d, "radius"),
        Border = Number(d, "border"),
        BorderColor = Four(d.GetProperty("edge")),
        Soft = Number(d, "soft"),
        Opacity = Number(d, "opacity", 1),
        Image = Text(d, "image"),
        Text = Text(d, "text"),
        Font = Text(d, "font"),
        FontSize = Number(d, "size"),
        Spacing = Number(d, "spacing"),
        Bold = Flag(d, "bold"),
        Italic = Flag(d, "italic"),
        Slice = Number(d, "slice"),
        SliceScale = Number(d, "slice_scale", 1),
        Part = Four(d.GetProperty("part")),
        Turn = Turn(d.GetProperty("turn")),
        Gradient = Gradient(d.GetProperty("gradient")),
    };

    private static float[] Numbers(JsonElement list) => [.. list.EnumerateArray().Select(n => n.GetSingle())];

    private static UiBox Box(JsonElement list)
    {
        float[] n = Numbers(list);
        return new UiBox(n[0], n[1], n[2], n[3]);
    }

    private static Vector4 Four(JsonElement list)
    {
        float[] n = Numbers(list);
        return new Vector4(n[0], n[1], n[2], n[3]);
    }

    private static Matrix3x2? Turn(JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array) return null;
        float[] n = Numbers(list);
        return new Matrix3x2(n[0], n[1], n[2], n[3], n[4], n[5]);
    }

    private static UiGradient? Gradient(JsonElement g)
    {
        if (g.ValueKind != JsonValueKind.Object) return null;
        float[] center = Numbers(g.GetProperty("center"));
        (float, Vector4)[] stops = [.. g.GetProperty("stops").EnumerateArray().Select(s => (s.GetProperty("at").GetSingle(), Four(s.GetProperty("color"))))];
        return new UiGradient(g.GetProperty("radial").GetBoolean(), g.GetProperty("angle").GetSingle(), new Vector2(center[0], center[1]), stops);
    }

    private static float Number(JsonElement d, string name, float usual = 0) =>
        d.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetSingle() : usual;

    private static string Text(JsonElement d, string name) =>
        d.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static bool Flag(JsonElement d, string name) => d.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}

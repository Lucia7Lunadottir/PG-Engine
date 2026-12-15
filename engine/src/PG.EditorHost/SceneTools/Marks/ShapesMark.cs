using System.Numerics;
using System.Text.Json;
using PG.Pages;

namespace PG.EditorHost.SceneTools.Marks;

/// <summary>
/// Фигуры в мире, которые описал инструмент редактора (scene_shapes): круг кисти, линейка, зона, которую тянут, кости
/// выделенной модели. Счёт у этих инструментов пока в редакторе (рядом с документом сцены), а рисует их движок.
/// Описание фигур — editor/pg_editor/scene/shapes.py.
/// </summary>
public sealed class ShapesMark : ISceneMark
{
    private sealed record Line(Vector3[] Points, Vector4 Color, float Thick);

    private sealed record Dot(Vector3 At, float Radius, Vector4 Fill, Vector4? Edge);

    private sealed record Text(Vector3 At, string Words, Vector4 Color, Vector2 Shift);

    private List<Line> lines = [];
    private List<Dot> dots = [];
    private List<Text> texts = [];

    public void Read(JsonElement m)
    {
        static Vector3 V(JsonElement a) => new(a[0].GetSingle(), a[1].GetSingle(), a[2].GetSingle());
        static Vector4 C(JsonElement c) => Argb(c.GetString() ?? "");
        lines = [.. m.GetProperty("lines").EnumerateArray().Select(l =>
            new Line([.. l.GetProperty("points").EnumerateArray().Select(V)], C(l.GetProperty("color")), l.GetProperty("thick").GetSingle()))];
        dots = [.. m.GetProperty("dots").EnumerateArray().Select(d =>
        {
            string edge = d.GetProperty("edge").GetString() ?? "";
            return new Dot(V(d.GetProperty("at")), d.GetProperty("radius").GetSingle(), C(d.GetProperty("fill")), edge.Length > 0 ? Argb(edge) : null);
        })];
        texts = [.. m.GetProperty("texts").EnumerateArray().Select(t => new Text(V(t.GetProperty("at")), t.GetProperty("text").GetString() ?? "",
            C(t.GetProperty("color")), new Vector2(t.GetProperty("dx").GetSingle(), t.GetProperty("dy").GetSingle())))];
    }

    /// <summary>Цвет из «#aarrggbb» (так его пишет Qt) или «#rrggbb».</summary>
    private static Vector4 Argb(string hex)
    {
        if (hex.Length != 9) return Colors.Hex(hex);
        var rgba = Colors.Hex("#" + hex[3..] + hex[1..3]);
        return rgba;
    }

    public void Paint(MarkScene scene, List<UiDraw> into)
    {
        foreach (var line in lines) scene.Path(into, line.Points, line.Thick, line.Color);
        float k = scene.Scale;
        foreach (var dot in dots)
        {
            if (scene.Lens.Point(dot.At) is not { } at) continue;
            float r = dot.Radius * k;
            var box = new UiBox(at.X - r, at.Y - r, r * 2, r * 2);
            into.Add(dot.Edge is { } edge ? new UiDraw(box, scene.All, dot.Fill) { Radius = r, Border = k, BorderColor = edge } : new UiDraw(box, scene.All, dot.Fill) { Radius = r });
        }
        foreach (var text in texts)
            if (scene.Lens.Point(text.At) is { } at) into.Add(scene.Words(text.Words, at + text.Shift * k, 13 * k, text.Color));
    }
}

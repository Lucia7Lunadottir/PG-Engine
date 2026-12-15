using System.Numerics;
using PG.Pages;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Ручки инструмента → список рисования интерфейса (UiDraw): отрезок — повёрнутый прямоугольник, кружок на конце стрелки,
/// квадрат плоскости — полупрозрачная заливка полосками и рамка. Рисует движок поверх готового кадра (UiRenderer).
/// </summary>
public static class HandleDrawing
{
    /// <summary>Сколько полосок заливают квадрат: каждая чуть шире промежутка, поэтому щелей нет.</summary>
    private const int Strips = 14;

    public static List<UiDraw> Of(IReadOnlyList<ScreenHandle> handles, string active, float scale, Vector2 screen)
    {
        var all = new UiBox(0, 0, screen.X, screen.Y);
        List<UiDraw> draws = [];
        foreach (var handle in handles)
        {
            bool taken = handle.Name == active;
            var color = taken ? Lighter(handle.Color) : handle.Color;
            if (handle.Square is { } square) Fill(draws, square, color with { W = taken ? .6f : .32f }, all);
            float thick = (handle.Square is null ? taken ? 5 : 3 : 2) * scale;
            foreach (var (a, b) in handle.Lines) draws.Add(Line(a, b, thick, color, all));
            if (handle.Tip && handle.Lines.Count > 0) draws.Add(Dot(handle.Lines[^1].B, 6 * scale, color, all));
        }
        return draws;
    }

    private static Vector4 Lighter(Vector4 c) => new(Math.Min(1, c.X * 1.4f), Math.Min(1, c.Y * 1.4f), Math.Min(1, c.Z * 1.4f), c.W);

    /// <summary>Отрезок: прямоугольник длиной с отрезок, повёрнутый вокруг своей середины.</summary>
    public static UiDraw Line(Vector2 a, Vector2 b, float thick, Vector4 color, UiBox clip)
    {
        var middle = (a + b) / 2;
        float length = Vector2.Distance(a, b) + thick;             // концы скруглены: с запасом соседние отрезки сходятся без щелей
        float angle = MathF.Atan2(b.Y - a.Y, b.X - a.X);
        var box = new UiBox(middle.X - length / 2, middle.Y - thick / 2, length, thick);
        return new UiDraw(box, clip, color) { Radius = thick / 2, Turn = Matrix3x2.CreateRotation(angle, middle) };
    }

    private static UiDraw Dot(Vector2 at, float radius, Vector4 color, UiBox clip) =>
        new(new UiBox(at.X - radius, at.Y - radius, radius * 2, radius * 2), clip, color) { Radius = radius };

    /// <summary>Заливка четырёхугольника: полоски между двумя его противоположными сторонами.</summary>
    private static void Fill(List<UiDraw> draws, Vector2[] c, Vector4 color, UiBox clip)
    {
        float across = Math.Max(Vector2.Distance(c[0], c[3]), Vector2.Distance(c[1], c[2]));
        float thick = across / Strips + 1;
        for (int i = 0; i < Strips; i++)
        {
            float t = (i + .5f) / Strips;
            draws.Add(Line(Vector2.Lerp(c[0], c[3], t), Vector2.Lerp(c[1], c[2], t), thick, color, clip));
        }
    }
}

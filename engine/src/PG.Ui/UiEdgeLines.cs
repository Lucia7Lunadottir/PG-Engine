using System.Globalization;
using System.Numerics;

namespace PG.Pages;

/// <summary>
/// Связь на холсте (компонент Edge внутри Canvas): линия от одного элемента к другому, как у узлов графа. Элемент связи
/// несёт атрибуты edge-*, концы ищутся по data-entity (id объекта сцены); пустой edge-from — от родителя. Линия рисуется
/// отрезками-полосками со скруглёнными концами, повёрнутыми вдоль пути (UiDraw.Turn): так стыки кривой гладкие.
/// </summary>
internal static class UiEdgeLines
{
    [ThreadStatic] private static List<Vector2>? points;

    public static bool Has(UiElement e) => e.Get("edge-to").Length > 0;

    /// <summary>Связь рисуется раньше соседей — под ними (поле Behind).</summary>
    public static bool Behind(UiElement e) => Has(e) && e.Get("edge-behind") == "true";

    /// <summary>Рисования связи. scale, move — как холст увеличен и сдвинут; turn — поворот от родителей.</summary>
    public static void Paint(UiElement e, List<UiDraw> draws, UiBox clip, float opacity, float scale, Vector2 move, Matrix3x2? turn)
    {
        var root = e;
        while (root.Parent is { } up) root = up;
        var from = e.Get("edge-from") is { Length: > 0 } fromId ? Find(root, fromId) : e.Parent;
        if (from is null || Find(root, e.Get("edge-to")) is not { } to) return;
        var look = new EdgeLook(e.Get("edge-shape"), e.Get("edge-side") != "Vertical", Number(e, "edge-bend", .5f), Number(e, "edge-gap", 0), e.Get("edge-arrow") == "true", Number(e, "edge-width", 4));
        var (start, end) = Ends(from.Box, to.Box, look);
        var path = points ??= [];
        EdgePath.Points(start, end, look, path);
        var color = CssColor.Parse(e.Get("edge-color")) ?? Vector4.One;
        color.W *= opacity;
        float width = look.Width * scale;
        for (int i = 0; i < path.Count; i++) path[i] = path[i] * scale + move;
        for (int i = 1; i < path.Count; i++) draws.Add(Stroke(path[i - 1], path[i], width, clip, color, turn));
        if (look.Arrow && EdgePath.Head(path, width) is { } head)
        {
            draws.Add(Stroke(head.Left, head.Tip, width, clip, color, turn));
            draws.Add(Stroke(head.Right, head.Tip, width, clip, color, turn));
        }
    }

    private static UiElement? Find(UiElement root, string id) => root.Everyone().FirstOrDefault(element => element.Get("data-entity") == id);

    /// <summary>Где линия выходит и входит: середины сторон, обращённых друг к другу (прямая — от середины к середине).</summary>
    private static (Vector2 Start, Vector2 End) Ends(UiBox from, UiBox to, EdgeLook look)
    {
        var a = new Vector2(from.X + from.Width / 2, from.Y + from.Height / 2);
        var b = new Vector2(to.X + to.Width / 2, to.Y + to.Height / 2);
        if (look.Shape == "Straight") return (a, b);
        if (look.Horizontal)
        {
            float side = b.X >= a.X ? 1 : -1;
            return (a + new Vector2(side * from.Width / 2, 0), b - new Vector2(side * to.Width / 2, 0));
        }
        float down = b.Y >= a.Y ? 1 : -1;
        return (a + new Vector2(0, down * from.Height / 2), b - new Vector2(0, down * to.Height / 2));
    }

    /// <summary>Отрезок толщиной width: полоска со скруглёнными концами, повёрнутая вокруг своей середины.</summary>
    private static UiDraw Stroke(Vector2 start, Vector2 end, float width, UiBox clip, Vector4 color, Matrix3x2? turn)
    {
        var middle = (start + end) / 2;
        float length = Vector2.Distance(start, end) + width;
        var own = Matrix3x2.CreateRotation(MathF.Atan2(end.Y - start.Y, end.X - start.X), middle);
        return new UiDraw(new UiBox(middle.X - length / 2, middle.Y - width / 2, length, width), clip, color)
        {
            Radius = width / 2,
            Turn = turn is { } up ? own * up : own,
        };
    }

    private static float Number(UiElement e, string name, float fallback) =>
        float.TryParse(e.Get(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : fallback;
}

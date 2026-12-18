using System.Numerics;

namespace PG.Pages;

/// <summary>Как выглядит связь (компонент Edge): форма, сторона выхода, изгиб, отступ от концов, стрелка.</summary>
public readonly record struct EdgeLook(string Shape, bool Horizontal, float Bend, float Gap, bool Arrow, float Width);

/// <summary>
/// Линия связи между двумя точками — одна для сцены (PG.Rendering/Views/Lines/EdgeView.cs) и для холста (UiEdges.cs).
/// Curve — кубическая кривая, как у узлов графа: выходит вбок (или вверх-вниз) и плавно входит в цель.
/// </summary>
public static class EdgePath
{
    private const int CurveSteps = 24;

    /// <summary>Точки линии от from до to (без отступа Gap); into очищается.</summary>
    public static void Points(Vector2 from, Vector2 to, EdgeLook look, List<Vector2> into)
    {
        into.Clear();
        var way = to - from;
        var axis = look.Horizontal ? Vector2.UnitX : Vector2.UnitY;
        float along = Vector2.Dot(way, axis);
        var outward = axis * (along < 0 ? -1 : 1);
        switch (look.Shape)
        {
            case "Straight":
                into.Add(from);
                into.Add(to);
                break;
            case "Angled":
                {
                    var middle = from + axis * (along / 2);
                    into.Add(from);
                    into.Add(middle);
                    into.Add(middle + (Vector2.One - axis) * (way - axis * along));
                    into.Add(to);
                    break;
                }
            default:
                {
                    float reach = MathF.Max(MathF.Abs(along) * look.Bend, way.Length() * .1f * look.Bend);
                    var first = from + outward * reach;
                    var second = to - outward * reach;
                    for (int step = 0; step <= CurveSteps; step++)
                    {
                        float t = (float)step / CurveSteps, u = 1 - t;
                        into.Add(u * u * u * from + 3 * u * u * t * first + 3 * u * t * t * second + t * t * t * to);
                    }
                    break;
                }
        }
        if (look.Gap > 0) Trim(into, look.Gap);
    }

    /// <summary>Наконечник стрелки у последней точки: (левое крыло, острие, правое крыло); null — линии нет.</summary>
    public static (Vector2 Left, Vector2 Tip, Vector2 Right)? Head(IReadOnlyList<Vector2> points, float width)
    {
        if (points.Count < 2) return null;
        var tip = points[^1];
        var way = tip - points[^2];
        if (way.LengthSquared() < 1e-12f) return null;
        way = Vector2.Normalize(way);
        float size = width * 3.5f;
        var side = new Vector2(-way.Y, way.X) * size * .6f;
        var back = tip - way * size;
        return (back + side, tip, back - side);
    }

    /// <summary>Укоротить линию на gap с обоих концов (по длине пути, а не по прямой).</summary>
    private static void Trim(List<Vector2> points, float gap)
    {
        float total = 0;
        for (int i = 1; i < points.Count; i++) total += Vector2.Distance(points[i - 1], points[i]);
        if (total <= gap * 2)
        {
            points.Clear();
            return;
        }
        Cut(points, gap);
        points.Reverse();
        Cut(points, gap);
        points.Reverse();
    }

    private static void Cut(List<Vector2> points, float gap)
    {
        while (points.Count > 1)
        {
            float piece = Vector2.Distance(points[0], points[1]);
            if (piece > gap)
            {
                points[0] = Vector2.Lerp(points[0], points[1], gap / piece);
                return;
            }
            gap -= piece;
            points.RemoveAt(0);
        }
    }
}

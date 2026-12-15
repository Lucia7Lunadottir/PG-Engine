using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Graphs;

/// <summary>Кружок на узле: чей он, вход ли это и где он стоит (от левого верхнего угла узла).</summary>
public readonly record struct PortSpot(GraphPort Port, bool IsInput, Vector2 At);

/// <summary>
/// Где что на поле графа. Размеры узла и места кружков — общие для всех графов; вид (сдвиг и масштаб) — у каждого окна свой.
/// Точка поля → точка окна: <c>точка * Zoom + Pan</c>.
/// </summary>
public sealed class GraphLayout
{
    public const float Width = 190;
    public const float Head = 34;
    public const float Row = 26;
    public const float Radius = 6;
    /// <summary>Сторона картинки-превью под кружками.</summary>
    public const float Picture = 120;
    /// <summary>Радиус точки перегиба провода.</summary>
    public const float Dot = 8;
    /// <summary>Уголок рамки, за который её растягивают.</summary>
    public const float Corner = 18;
    /// <summary>Как близко к кружку надо попасть (сумма расстояний по X и Y).</summary>
    private const float Reach = 16;

    public Vector2 Pan { get; set; }
    public float Zoom { get; private set; } = 1;

    public Vector2 ToField(Vector2 onScreen) => (onScreen - Pan) / Zoom;

    public Vector2 ToScreen(Vector2 onField) => onField * Zoom + Pan;

    /// <summary>Колесо: крупнее или мельче так, чтобы точка под мышью осталась под мышью.</summary>
    public void ZoomAt(float notches, Vector2 onScreen)
    {
        float wanted = Math.Clamp(Zoom * MathF.Pow(1.15f, notches), .1f, 4);
        var under = ToField(onScreen);
        Zoom = wanted;
        Pan = onScreen - under * Zoom;
    }

    /// <summary>
    /// Показать прямоугольник поля целиком в окне размером size; масштаб — не мельче least и не крупнее most.
    /// Не помещается и при least — посередине окажется точка anchor (начало графа видно крупно).
    /// </summary>
    public void Fit(Rect box, Vector2 size, float least, float most, Vector2 anchor)
    {
        float wanted = Math.Min(size.X / Math.Max(1, box.width), size.Y / Math.Max(1, box.height));
        Zoom = Math.Clamp(wanted, least, most);
        var middle = new Vector2(box.x + box.width / 2, box.y + box.height / 2);
        CentreOn(wanted < least ? anchor : middle, size);
    }

    /// <summary>Подвинуть вид так, чтобы точка поля оказалась посередине окна размером size.</summary>
    public void CentreOn(Vector2 onField, Vector2 size) => Pan = size / 2 - onField * Zoom;

    /// <summary>Сколько строк с кружками сбоку: поток частиц сверху и снизу строк не занимает.</summary>
    private static int Rows(GraphNode node) => node.Inputs.Count(p => !p.Down) + node.Outputs.Count(p => !p.Down);

    /// <summary>Высота узла без превью: заголовок, строки кружков и строки обещанных методов.</summary>
    public static float PlainHeight(GraphNode node) => Head + Row * Math.Max(1, Rows(node) + node.Notes.Count) + 10;

    /// <summary>Где начинаются строки обещанных методов (под кружками).</summary>
    public static float NotesTop(GraphNode node) => Head + 4 + Row * Rows(node);

    public static Vector2 Size(GraphNode node)
    {
        if (node.IsFrame) return new Vector2(node.Width, node.Height);
        if (node.IsReroute) return new Vector2(Dot * 2, Dot * 2);
        float picture = node.Picture.Length > 0 ? Picture + 10 : 0;
        return new Vector2(Width, PlainHeight(node) + picture);
    }

    /// <summary>Прямоугольник узла на поле, если он стоит в точке at. У перегиба at — его середина.</summary>
    public static Rect Box(GraphNode node, Vector2 at)
    {
        var size = Size(node);
        return node.IsReroute ? new Rect(at.X - Dot, at.Y - Dot, size.X, size.Y) : new Rect(at.X, at.Y, size.X, size.Y);
    }

    /// <summary>Кружки узла: выходы справа, входы слева, поток частиц — над узлом и под ним. У рамки кружков нет.</summary>
    public static IEnumerable<PortSpot> Ports(GraphNode node)
    {
        if (node.IsFrame) yield break;
        if (node.IsReroute)
        {
            yield return new PortSpot(node.Outputs.FirstOrDefault() ?? new GraphPort("Out", "any", "#b7bdf8"), false, new Vector2(Dot * .5f, 0));
            yield return new PortSpot(node.Inputs.FirstOrDefault() ?? new GraphPort("In", "any", "#b7bdf8"), true, new Vector2(-Dot * .5f, 0));
            yield break;
        }
        float height = Size(node).Y;
        float y = Head + Row / 2 + 4;
        foreach (var port in node.Outputs)
        {
            if (port.Down) yield return new PortSpot(port, false, new Vector2(Width / 2, height));
            else
            {
                yield return new PortSpot(port, false, new Vector2(Width, y));
                y += Row;
            }
        }
        foreach (var port in node.Inputs)
        {
            if (port.Down) yield return new PortSpot(port, true, new Vector2(Width / 2, 0));
            else
            {
                yield return new PortSpot(port, true, new Vector2(0, y));
                y += Row;
            }
        }
    }

    /// <summary>Кружок под точкой (от угла узла) или null. У перегиба: тянут от правой половины — выход, к левой — вход.</summary>
    public static PortSpot? PortAt(GraphNode node, Vector2 local)
    {
        if (node.IsReroute)
        {
            if (MathF.Abs(local.X) + MathF.Abs(local.Y) > Dot * 2.5f) return null;
            return Ports(node).First(p => p.IsInput == local.X < 0);
        }
        foreach (var spot in Ports(node))
        {
            var away = spot.At - local;
            if (MathF.Abs(away.X) + MathF.Abs(away.Y) < Reach) return spot;
        }
        return null;
    }

    /// <summary>Где на поле кружок name узла, стоящего в точке at; null — такого кружка у узла нет.</summary>
    public static Vector2? PortPoint(GraphNode node, Vector2 at, string name, bool isInput)
    {
        foreach (var spot in Ports(node))
            if (spot.IsInput == isInput && spot.Port.Name == name) return at + spot.At;
        return null;
    }

    /// <summary>
    /// Провод — плавная кривая от выхода a ко входу b, отрезками: изгиб тем сильнее, чем дальше узлы. down — сверху вниз.
    /// </summary>
    public static Vector2[] Curve(Vector2 a, Vector2 b, bool down, int steps = 20)
    {
        float bend = Math.Max(40, (down ? MathF.Abs(b.Y - a.Y) : MathF.Abs(b.X - a.X)) / 2);
        var arm = down ? new Vector2(0, bend) : new Vector2(bend, 0);
        var (first, second) = (a + arm, b - arm);
        var points = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float u = 1 - t;
            points[i] = u * u * u * a + 3 * u * u * t * first + 3 * u * t * t * second + t * t * t * b;
        }
        return points;
    }
}

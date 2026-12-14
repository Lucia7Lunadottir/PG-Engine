using System.Globalization;
using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Timeline;

/// <summary>
/// Из чего рисуется лента Timeline: плашка, линия, ромб, надпись — обычные элементы PG UI, поставленные точно по месту
/// (position: absolute). Линия и ромб — повёрнутые прямоугольники: отдельного «рисования линий» в PG UI нет и не нужно.
/// Мышь эти элементы не ловят (класс tl-shape): её слушает сама лента.
/// </summary>
public static class StripShapes
{
    private static string Px(float value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "px";

    /// <summary>Поставить элемент точно по месту внутри родителя.</summary>
    public static T Place<T>(T element, Rect box) where T : VisualElement
    {
        element.style.position = Position.Absolute;
        element.Node.SetStyle("left", Px(box.x));
        element.Node.SetStyle("top", Px(box.y));
        element.Node.SetStyle("width", Px(box.width));
        element.Node.SetStyle("height", Px(box.height));
        return element;
    }

    /// <summary>Плашка: прямоугольник с классами вида (цвет — в стилях окна) и, если надо, своим цветом.</summary>
    public static VisualElement Box(Rect box, string classes, string? color = null)
    {
        var shape = Place(new VisualElement(), box);
        shape.AddToClassList("tl-shape");
        foreach (var name in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) shape.AddToClassList(name);
        if (color is not null) shape.Node.SetStyle("background-color", color);
        return shape;
    }

    /// <summary>Линия от a до b толщиной width: тонкая плашка, повёрнутая вокруг своей середины.</summary>
    public static VisualElement Line(Vector2 a, Vector2 b, float width, string classes)
    {
        float length = Vector2.Distance(a, b);
        var middle = (a + b) / 2;
        var line = Box(new Rect(middle.X - length / 2, middle.Y - width / 2, length, width), classes);
        float angle = MathF.Atan2(b.Y - a.Y, b.X - a.X) * 180 / MathF.PI;
        line.Node.SetStyle("transform", $"rotate({angle.ToString("0.###", CultureInfo.InvariantCulture)}deg)");
        return line;
    }

    /// <summary>Ромб ключа: квадрат, повёрнутый на 45°.</summary>
    public static VisualElement Diamond(Vector2 center, float half, string classes, string? color = null)
    {
        float side = half * MathF.Sqrt(2);
        var diamond = Box(new Rect(center.X - side / 2, center.Y - side / 2, side, side), classes, color);
        diamond.Node.SetStyle("transform", "rotate(45deg)");
        return diamond;
    }

    /// <summary>Надпись в рамке box; длинная обрезается по рамке.</summary>
    public static Label Text(Rect box, string text, string classes)
    {
        var label = Place(new Label(text), box);
        label.AddToClassList("tl-shape");
        label.AddToClassList("tl-text");
        foreach (var name in classes.Split(' ', StringSplitOptions.RemoveEmptyEntries)) label.AddToClassList(name);
        return label;
    }
}

using System.Numerics;
using PG.UIElements;

namespace PG.Editor.PageDesigner;

/// <summary>
/// По выделенному элементу страницы: тащить. Свободный (position: absolute) встаёт, где отпустили; элемент списка
/// переставляется среди соседей — пока его тащат, полоска показывает куда. До отпускания страница не меняется: видна «тень».
/// </summary>
public sealed class MovePageElement(PageField field, Vector2 start, Rect box, bool free) : FieldGesture(field.View, start)
{
    private PageDrop? drop;

    protected override void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift)
    {
        field.Marks.Ghost = new Rect(box.x + way.X, box.y + way.Y, box.width, box.height);
        if (!free)
        {
            drop = field.Scene.DropAt(Pressed + way);
            field.Marks.Drop = drop?.Bar;
        }
        field.Repaint();
    }

    public override void Up(Vector2 at)
    {
        var ghost = field.Marks.Ghost;
        field.Marks.Ghost = null;
        field.Marks.Drop = null;
        field.Repaint();
        if (!Moved)
        {
            field.Clicked();
            return;
        }
        if (ghost is not { } placed) return;
        if (free) field.TellPut(placed, "");
        else if (drop is { } found) field.TellMoved(found.Target, found.Where);
    }
}

/// <summary>За ручку: растянуть выделенный элемент. Меньше <see cref="Least"/> точек он не становится.</summary>
public sealed class StretchPageElement(PageField field, Vector2 start, Rect box, Vector2 handle) : FieldGesture(field.View, start)
{
    private const float Least = 4;

    protected override void Drag(Vector2 at, Vector2 way, bool ctrl, bool shift)
    {
        var (left, right) = Pull(box.x, box.xMax, handle.X, way.X);
        var (top, bottom) = Pull(box.y, box.yMax, handle.Y, way.Y);
        field.Marks.Ghost = new Rect(left, top, right - left, bottom - top);
        field.Repaint();
    }

    /// <summary>Край отрезка, за который тянут: начало (0), конец (1) или никакой (0.5).</summary>
    private static (float Low, float High) Pull(float low, float high, float side, float way)
    {
        if (side == 0) return (Math.Min(low + way, high - Least), high);
        if (side == 1) return (low, Math.Max(high + way, low + Least));
        return (low, high);
    }

    public override void Up(Vector2 at)
    {
        var ghost = field.Marks.Ghost;
        field.Marks.Ghost = null;
        field.Repaint();
        if (Moved && ghost is { } stretched) field.TellResized(stretched, handle);
    }
}

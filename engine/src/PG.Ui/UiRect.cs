using System.Numerics;

namespace PG.Pages;

public enum UiGroup { None, Row, Column, Grid }

/// <summary>
/// Место элемента холста: якоря, как RectTransform, и правила расстановки детей. Ось Y вверх.
/// У элементов страниц HTML его нет: их расставляет UiLayout.
/// </summary>
public sealed class UiRect
{
    public Vector2 AnchorMin = new(.5f), AnchorMax = new(.5f), Pivot = new(.5f), Position, Size = new(100), Scale = Vector2.One;
    public float Rotation;

    // расставляет детей
    public UiGroup Group;
    public UiEdges Padding;
    public Vector2 Spacing, Cell = new(100);
    public int Columns, Corner;             // Corner — к какому углу прижаты дети: 0 — верхний левый, 8 — нижний правый
    public bool ControlWidth, ControlHeight, ExpandWidth, ExpandHeight, Reverse;

    // сам подстраивается
    public bool FitWidth, FitHeight, Ignore;
    public Vector2 Preferred = new(-1), Flexible = new(-1);

    /// <summary>Где элемент внутри родителя.</summary>
    public UiBox In(UiBox parent, Vector2 size)
    {
        float left = parent.X + AnchorMin.X * parent.Width, right = parent.X + AnchorMax.X * parent.Width;
        float top = parent.Y + (1 - AnchorMax.Y) * parent.Height, bottom = parent.Y + (1 - AnchorMin.Y) * parent.Height;
        float x = left + (right - left) * Pivot.X + Position.X - Pivot.X * size.X, y = bottom + (top - bottom) * Pivot.Y - Position.Y - (1 - Pivot.Y) * size.Y;
        return new UiBox(x, y, size.X, size.Y);
    }

    /// <summary>Размер по якорям.</summary>
    public Vector2 SizeIn(Vector2 parent) => Vector2.Max(Vector2.Zero, (AnchorMax - AnchorMin) * parent + Size);
}

/// <summary>Расставляет элементы холста.</summary>
internal sealed class RectLayout(UiLayout texts, IUiMeasure measure)
{
    public void Arrange(UiElement root, Vector2 size) => Place(root, new UiBox(0, 0, size.X, size.Y));

    private void Place(UiElement e, UiBox box)
    {
        e.Box = box;
        if (e.Rect is { Group: not UiGroup.None } group) Line(e, group);
        foreach (var child in e.Children)
            if (child.Rect is { } r && !(e.Rect is { Group: not UiGroup.None } && Flows(child)))
                Place(child, r.In(box, SizeOf(child, new Vector2(box.Width, box.Height))));
        if (!e.Style.Scrolls) return;
        e.Room = Math.Max(0, e.Children.Where(c => !c.Style.Hidden).Select(c => c.Box.Bottom).DefaultIfEmpty(box.Y).Max() - box.Bottom);
        e.ScrollTo(e.Scroll);
        if (e.Scroll > 0)
            foreach (var one in e.Everyone().Skip(1)) one.Box = one.Box with { Y = one.Box.Y - e.Scroll };
    }

    private static bool Flows(UiElement e) => !e.Style.Hidden && e.Rect is { Ignore: false };

    private Vector2 SizeOf(UiElement e, Vector2 parent)
    {
        var size = e.Rect!.SizeIn(parent);
        if (!e.Rect.FitWidth && !e.Rect.FitHeight) return size;
        var want = Want(e, e.Rect.FitWidth ? float.MaxValue : size.X);
        return new(e.Rect.FitWidth ? want.X : size.X, e.Rect.FitHeight ? want.Y : size.Y);
    }

    /// <summary>Сколько места просит содержимое. width — сколько дают в ширину: от неё зависит, на сколько строк разобьётся текст.</summary>
    private Vector2 Want(UiElement e, float width)
    {
        var r = e.Rect!;
        var size = Vector2.Zero;
        if (r.Group != UiGroup.None) size = Content(e, r, width);
        else if (e.Text.Length > 0)
        {
            var lines = texts.Lines(e, r.Preferred.X >= 0 ? r.Preferred.X : width);
            size = new(lines.Count == 0 ? 0 : lines.Max(l => texts.Wide(e, l)) + 1, lines.Count * e.Style.FontSize * e.Style.LineHeight);
        }
        else if (e.Style.Image.Length > 0 && e.Style.Slice > 0) size = new(e.Style.Slice * 2 / (e.Style.SliceScale > 0 ? e.Style.SliceScale : 1));       // нарезанная картинка просит только края, как Sliced в Unity
        else if (e.Style.Image.Length > 0) size = measure.Picture(e.Style.Image);
        return new(r.Preferred.X >= 0 ? r.Preferred.X : size.X, r.Preferred.Y >= 0 ? r.Preferred.Y : size.Y);
    }

    private Vector2 Content(UiElement e, UiRect r, float width)
    {
        var children = e.Children.Where(Flows).ToList();
        if (children.Count == 0) return new(r.Padding.Across, r.Padding.Down);
        if (r.Group == UiGroup.Grid)
        {
            int columns = Columns(r, width, children.Count), rows = (children.Count + columns - 1) / columns;
            return new(r.Padding.Across + columns * r.Cell.X + (columns - 1) * r.Spacing.X, r.Padding.Down + rows * r.Cell.Y + (rows - 1) * r.Spacing.Y);
        }
        bool row = r.Group == UiGroup.Row;
        float main = r.Spacing.X * (children.Count - 1), cross = 0;
        foreach (var child in children)
        {
            var size = Child(child, r, row ? float.MaxValue : width - r.Padding.Across);
            main += row ? size.X : size.Y;
            cross = Math.Max(cross, row ? size.Y : size.X);
        }
        return row ? new(main + r.Padding.Across, cross + r.Padding.Down) : new(cross + r.Padding.Across, main + r.Padding.Down);
    }

    private Vector2 Child(UiElement child, UiRect group, float width)
    {
        var own = child.Rect!.SizeIn(Vector2.Zero);
        if (!group.ControlWidth && !group.ControlHeight && !child.Rect.FitWidth && !child.Rect.FitHeight)
            return own;
        var want = Want(child, group.ControlWidth ? width : own.X);
        return new(group.ControlWidth || child.Rect.FitWidth ? want.X : own.X, group.ControlHeight || child.Rect.FitHeight ? want.Y : own.Y);
    }

    private static int Columns(UiRect r, float width, int count)
    {
        if (r.Columns > 0) return Math.Min(r.Columns, Math.Max(1, count));
        float room = width - r.Padding.Across + r.Spacing.X, one = Math.Max(1, r.Cell.X + r.Spacing.X);
        return float.IsFinite(room) && room < 1e6f ? Math.Clamp((int)((room + .01f) / one), 1, Math.Max(1, count)) : Math.Max(1, count);
    }

    private void Line(UiElement e, UiRect r)
    {
        var inner = e.Box.Inside(r.Padding);
        var children = e.Children.Where(Flows).ToList();
        if (r.Reverse) children.Reverse();
        if (children.Count == 0) return;
        var corner = new Vector2(r.Corner % 3 / 2f, r.Corner / 3 / 2f);
        if (r.Group == UiGroup.Grid)
        {
            Grid(children, r, inner, corner, e.Box.Width);
            return;
        }
        bool row = r.Group == UiGroup.Row, control = row ? r.ControlWidth : r.ControlHeight, expand = row ? r.ExpandWidth : r.ExpandHeight;
        bool controlCross = row ? r.ControlHeight : r.ControlWidth, expandCross = row ? r.ExpandHeight : r.ExpandWidth;
        float room = row ? inner.Width : inner.Height, thick = row ? inner.Height : inner.Width;
        var sizes = children.Select(c => Child(c, r, inner.Width)).ToArray();
        float free = room - sizes.Sum(s => row ? s.X : s.Y) - r.Spacing.X * (children.Count - 1);
        var shares = children.Select(c => (row ? c.Rect!.Flexible.X : c.Rect!.Flexible.Y) is >= 0 and var f ? f : expand ? 1 : 0).ToArray();
        float all = shares.Sum(), start = all > 0 && free > 0 ? 0 : free * (row ? corner.X : corner.Y), pen = (row ? inner.X : inner.Y) + start;
        for (int i = 0; i < children.Count; i++)
        {
            float length = row ? sizes[i].X : sizes[i].Y, slot = length + (all > 0 && free > 0 ? free * shares[i] / all : 0);
            if (control && slot > length) length = slot;
            float across = controlCross && expandCross ? thick : row ? sizes[i].Y : sizes[i].X;
            float at = pen + (slot - length) * (row ? corner.X : corner.Y), side = (row ? inner.Y : inner.X) + (thick - across) * (row ? corner.Y : corner.X);
            Place(children[i], row ? new UiBox(at, side, length, across) : new UiBox(side, at, across, length));
            pen += slot + r.Spacing.X;
        }
    }

    private void Grid(List<UiElement> children, UiRect r, UiBox inner, Vector2 corner, float width)
    {
        int columns = Columns(r, width, children.Count), rows = (children.Count + columns - 1) / columns;
        float w = columns * (r.Cell.X + r.Spacing.X) - r.Spacing.X, h = rows * (r.Cell.Y + r.Spacing.Y) - r.Spacing.Y;
        for (int i = 0; i < children.Count; i++)
            Place(children[i], new UiBox(inner.X + (inner.Width - w) * corner.X + i % columns * (r.Cell.X + r.Spacing.X), inner.Y + (inner.Height - h) * corner.Y + i / columns * (r.Cell.Y + r.Spacing.Y), r.Cell.X, r.Cell.Y));
    }
}

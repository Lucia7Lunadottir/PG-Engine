using System.Numerics;

namespace PG.Pages;

/// <summary>Чем меряют текст и картинки.</summary>
public interface IUiMeasure
{
    /// <summary>Ширина буквы.</summary>
    float Advance(char letter, float size, bool bold, string font);

    /// <summary>Размер картинки; ноль — её нет.</summary>
    Vector2 Picture(string name);
}

/// <summary>Расставляет элементы: flex из CSS. block — это столбик на всю ширину.</summary>
public sealed class UiLayout(IUiMeasure measure, Vector2 screen)
{
    private readonly record struct Item(UiElement Element, Vector2 Size, UiEdges Margin);

    public void Arrange(UiElement root) => Place(root, new UiBox(0, 0, screen.X, screen.Y));

    private static bool Flows(UiElement e) => !e.Style.Hidden && !e.Style.Absolute;

    private UiEdges Around(UiElement e, float width)
    {
        var p = e.Style.Padding.In(width, screen);
        var b = e.Style.Border;
        return new(p.Left + b.Left, p.Top + b.Top, p.Right + b.Right, p.Bottom + b.Bottom);
    }

    // --- сколько места нужно ------------------------------------------------------------------
    /// <summary>Размер с рамкой, без внешних отступов. NaN в parent — размер родителя ещё не известен.</summary>
    private Vector2 Want(UiElement e, float room, Vector2 parent)
    {
        var s = e.Style;
        float width = s.Width.In(parent.X, screen), height = s.Height.In(parent.Y, screen);
        var around = Around(e, parent.X);
        float inner = Math.Max(0, (float.IsNaN(width) ? room : width) - around.Across);
        if (float.IsNaN(width) || float.IsNaN(height))
        {
            var content = Content(e, inner, new Vector2(inner, float.IsNaN(height) ? float.NaN : height - around.Down));
            if (float.IsNaN(width)) width = content.X + around.Across;
            if (float.IsNaN(height)) height = content.Y + around.Down;
        }
        return Limit(s, new Vector2(width, height), parent);
    }

    private Vector2 Limit(UiStyle s, Vector2 size, Vector2 parent)
    {
        float One(float v, UiLength low, UiLength high, float of)
        {
            float a = low.In(of, screen), b = high.In(of, screen);
            if (!float.IsNaN(b)) v = Math.Min(v, b);
            return Math.Max(0, float.IsNaN(a) ? v : Math.Max(v, a));
        }
        return new(One(size.X, s.MinWidth, s.MaxWidth, parent.X), One(size.Y, s.MinHeight, s.MaxHeight, parent.Y));
    }

    private Vector2 Content(UiElement e, float width, Vector2 inner)
    {
        if (e.Tag == "img") return measure.Picture(e.Style.Image);
        if (e.Children.Count == 0)
        {
            var lines = Lines(e, width);
            return new(lines.Count == 0 ? 0 : lines.Max(l => Wide(e, l)), lines.Count * e.Style.FontSize * e.Style.LineHeight);
        }
        var size = Vector2.Zero;
        foreach (var line in Rows(e, inner))
        {
            float main = line.Sum(i => Main(e, i.Size) + (e.Style.Row ? i.Margin.Across : i.Margin.Down)) + e.Style.Gap * Math.Max(0, line.Count - 1);
            float cross = line.Max(i => Cross(e, i.Size) + (e.Style.Row ? i.Margin.Down : i.Margin.Across));
            size = e.Style.Row ? new(Math.Max(size.X, main), size.Y + cross + (size.Y > 0 ? e.Style.Gap : 0)) : new(Math.Max(size.X, cross), size.Y + main);
        }
        return size;
    }

    private static float Main(UiElement e, Vector2 v) => e.Style.Row ? v.X : v.Y;

    private static float Cross(UiElement e, Vector2 v) => e.Style.Row ? v.Y : v.X;

    /// <summary>Дети по строкам; без переноса строка одна.</summary>
    private List<List<Item>> Rows(UiElement e, Vector2 inner)
    {
        var rows = new List<List<Item>>();
        float used = 0;
        foreach (var child in e.Children.Where(Flows))
        {
            var margin = child.Style.Margin.In(inner.X, screen);
            var item = new Item(child, Want(child, Math.Max(0, inner.X - margin.Across), inner), margin);
            float need = item.Size.X + margin.Across;
            if (rows.Count == 0 || (e.Style is { Row: true, Wrap: true } && used + e.Style.Gap + need > inner.X + .5f && rows[^1].Count > 0))
            {
                rows.Add([]);
                used = -e.Style.Gap;
            }
            rows[^1].Add(item);
            used += e.Style.Gap + need;
        }
        return rows;
    }

    // --- поставить -------------------------------------------------------------------------------
    private void Place(UiElement e, UiBox box)
    {
        e.Box = box;
        if (e.Children.Count == 0) return;
        var inner = box.Inside(Around(e, box.Width));
        Arrange(e, box, inner);
        if (!e.Style.Scrolls) return;
        e.Room = Math.Max(0, e.Children.Where(c => !c.Style.Hidden).Select(c => c.Box.Bottom).DefaultIfEmpty(inner.Y).Max() - inner.Bottom);
        e.ScrollTo(e.Scroll);
        if (e.Scroll > 0)
            foreach (var one in e.Everyone().Skip(1)) one.Box = one.Box with { Y = one.Box.Y - e.Scroll };
    }

    private void Arrange(UiElement e, UiBox box, UiBox inner)
    {
        var rows = Rows(e, new Vector2(inner.Width, inner.Height));
        float at = e.Style.Row ? inner.Y : inner.X, whole = e.Style.Row ? inner.Height : inner.Width;
        foreach (var row in rows)
        {
            float thick = rows.Count == 1 ? whole : row.Max(i => Cross(e, i.Size) + (e.Style.Row ? i.Margin.Down : i.Margin.Across));
            Line(e, row, inner, at, thick);
            at += thick + e.Style.Gap;
        }
        foreach (var child in e.Children)
            if (child.Style is { Absolute: true, Hidden: false }) Float(child, box);
    }

    private void Line(UiElement e, List<Item> items, UiBox inner, float at, float thick)
    {
        var s = e.Style;
        float room = s.Row ? inner.Width : inner.Height;
        var sizes = items.Select(i => Main(e, i.Size)).ToArray();
        float free = room - sizes.Sum() - items.Sum(i => s.Row ? i.Margin.Across : i.Margin.Down) - s.Gap * (items.Count - 1), grow = items.Sum(i => i.Element.Style.Grow);
        if (free > 0 && grow > 0)
        {
            for (int n = 0; n < sizes.Length; n++) sizes[n] += free * items[n].Element.Style.Grow / grow;
            free = 0;
        }
        else if (free < 0 && s is { Row: true, Scrolls: false } && sizes.Sum() > 0)       // не влезли: ужимаются поровну
        {
            float all = sizes.Sum(), fit = Math.Max(0, all + free) / all;
            for (int n = 0; n < sizes.Length; n++) sizes[n] *= fit;
            free = 0;
        }
        else if (free < 0)          // столбик выше места: ужимается тот, кто умеет прокручиваться
            for (int n = 0; n < sizes.Length && free < 0; n++)
            {
                if (!items[n].Element.Style.Scrolls) continue;
                float less = Math.Min(sizes[n], -free);
                (sizes[n], free) = (sizes[n] - less, free + less);
            }
        free = Math.Max(0, free);
        var (start, between) = s.Justify switch
        {
            "center" => (free / 2, 0f), "end" or "right" => (free, 0f), "space-between" when items.Count > 1 => (0f, free / (items.Count - 1)),
            "space-around" => (free / items.Count / 2, free / items.Count), "space-evenly" => (free / (items.Count + 1), free / (items.Count + 1)), _ => (0f, 0f),
        };
        float pen = (s.Row ? inner.X : inner.Y) + start;
        foreach (int n in s.Reverse ? Enumerable.Range(0, items.Count).Reverse() : Enumerable.Range(0, items.Count))
        {
            var (child, size, margin) = items[n];
            float before = s.Row ? margin.Left : margin.Top, after = s.Row ? margin.Right : margin.Bottom;
            var (cross, length) = Across(e, child, size, margin, at, thick);
            Place(child, s.Row ? new UiBox(pen + before, cross, sizes[n], length) : new UiBox(cross, pen + before, length, sizes[n]));
            pen += before + sizes[n] + after + s.Gap + between;
        }
    }

    /// <summary>Поперёк строки: где и какой толщины.</summary>
    private (float At, float Length) Across(UiElement e, UiElement child, Vector2 size, UiEdges margin, float at, float thick)
    {
        bool row = e.Style.Row;
        float low = row ? margin.Top : margin.Left, high = row ? margin.Bottom : margin.Right, own = Cross(e, size), room = Math.Max(0, thick - low - high);
        var align = child.Style.AlignSelf.Length > 0 && child.Style.AlignSelf != "auto" ? child.Style.AlignSelf : e.Style.Align;
        if (!row && child.Style.Margin.Left.IsAuto && child.Style.Margin.Right.IsAuto) align = "center";        // margin: 0 auto
        bool free = (row ? child.Style.Height : child.Style.Width).IsAuto;
        if (align == "stretch" && free && child.Tag != "img")
        {
            var full = Limit(child.Style, row ? new(size.X, room) : new(room, size.Y), new Vector2(row ? float.NaN : thick, row ? thick : float.NaN));
            return (at + low, row ? full.Y : full.X);
        }
        return align switch { "center" => (at + low + (room - own) / 2, own), "end" => (at + low + room - own, own), _ => (at + low, own) };
    }

    /// <summary>position: absolute — по краям родителя.</summary>
    private void Float(UiElement e, UiBox parent)
    {
        var (s, of) = (e.Style, new Vector2(parent.Width, parent.Height));
        float left = s.Place.Left.In(of.X, screen), right = s.Place.Right.In(of.X, screen), top = s.Place.Top.In(of.Y, screen), bottom = s.Place.Bottom.In(of.Y, screen);
        var margin = s.Margin.In(of.X, screen);
        var size = Want(e, of.X, of);
        if (s.Width.IsAuto && !float.IsNaN(left) && !float.IsNaN(right))
            size.X = Math.Max(0, of.X - left - right - margin.Across);
        if (s.Height.IsAuto && !float.IsNaN(top) && !float.IsNaN(bottom))
            size.Y = Math.Max(0, of.Y - top - bottom - margin.Down);
        float x = !float.IsNaN(left) ? left + margin.Left : !float.IsNaN(right) ? of.X - right - margin.Right - size.X : margin.Left;
        float y = !float.IsNaN(top) ? top + margin.Top : !float.IsNaN(bottom) ? of.Y - bottom - margin.Bottom - size.Y : margin.Top;
        Place(e, new UiBox(parent.X + x, parent.Y + y, size.X, size.Y));
    }

    // --- текст ----------------------------------------------------------------------------------------
    private float Wide(UiStyle s, string line)
    {
        float sum = 0;
        foreach (char c in line) sum += measure.Advance(c, s.FontSize, s.Bold, s.Font) + s.Spacing;
        return Math.Max(0, sum - (line.Length > 0 ? s.Spacing : 0));
    }

    public float Wide(UiElement e, string line) => Wide(e.Style, line);

    /// <summary>Текст по строкам: переносится по словам, а слово длиннее строки — по буквам.</summary>
    public List<string> Lines(UiElement e, float width)
    {
        var result = new List<string>();
        var text = UiControls.Words(e);
        if (text.Length == 0) return result;
        foreach (var paragraph in text.Split('\n'))
        {
            if (e.Style.NoWrap)
            {
                result.Add(paragraph);
                continue;
            }
            string line = "";
            foreach (var word in paragraph.Split(' '))
            {
                var longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Wide(e, longer) > width + .5f)
                {
                    result.Add(line);
                    longer = word;
                }
                while (longer.Length > 1 && Wide(e, longer) > width + .5f)
                {
                    int cut = Math.Max(1, Fitting(e, longer, width));
                    if (cut >= longer.Length) break;
                    result.Add(longer[..cut]);
                    longer = longer[cut..];
                }
                line = longer;
            }
            result.Add(line);
        }
        return result;
    }

    private int Fitting(UiElement e, string text, float width)
    {
        float sum = 0;
        for (int i = 0; i < text.Length; i++)
            if ((sum += measure.Advance(text[i], e.Style.FontSize, e.Style.Bold, e.Style.Font) + e.Style.Spacing) > width)
                return i;
        return text.Length;
    }
}

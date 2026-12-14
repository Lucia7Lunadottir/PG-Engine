using System.Globalization;
using System.Numerics;
using PG.Editor.Inspector;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Animation;

/// <summary>
/// Рисует поле кривых: сетку значений, линии составляющих, ключи (выделенные — светлые), ручки наклона, рамку выделения,
/// подписи X Y Z и бегунок. Всё — обычные элементы PG UI, поставленные по месту (<see cref="StripShapes"/>);
/// цвета темы — классы an-… в <see cref="EditorStyle"/>.
/// </summary>
public sealed class CurvePainter(CurveSpace space)
{
    /// <summary>Ширина подписи «X» справа сверху.</summary>
    private const float Label = 22;

    /// <summary>Через сколько точек экрана ставится очередная точка кривой.</summary>
    private const float Step = 5;

    /// <summary>Где подписи составляющих: щелчок по ним прячет и показывает составляющую.</summary>
    public List<(int Part, Rect Box)> ChannelBoxes()
    {
        int count = space.Keys.Count > 0 ? space.Keys[0].Values.Length : 0;
        if (count < 2) return [];
        float right = space.Width - 8;
        return [.. Enumerable.Range(0, count).Select(part => (part, new Rect(right - (count - part) * Label, 2, Label - 2, 18)))];
    }

    /// <summary>Нарисовать поле заново внутри host. box — рамка выделения, если её сейчас тянут.</summary>
    public void Paint(VisualElement host, Rect? box)
    {
        host.Clear();
        if (space.Keys.Count == 0)
        {
            host.Add(StripShapes.Text(new Rect(0, space.Height / 2 - 10, space.Width, 20), EditorWords.Of("anim.curve_none"), "tl-dim tl-center"));
            return;
        }
        Grid(host);
        int count = space.Keys[0].Values.Length;
        foreach (int part in space.Visible()) Curve(host, part, count > 1 ? CurveSpace.Colors[part % 3] : null);
        Channels(host);
        host.Add(StripShapes.Box(new Rect(space.XOf(space.Time) - 1, 0, 2, space.Height), "an-accent"));
        if (box is { } frame) host.Add(StripShapes.Box(frame, "an-frame"));
    }

    private void Channels(VisualElement host)
    {
        foreach (var (part, rect) in ChannelBoxes())
        {
            bool on = !space.Hidden.Contains(part);
            host.Add(StripShapes.Box(rect, "an-channel" + (on ? "" : " an-channel-off"), on ? CurveSpace.Colors[part % 3] : null));
            host.Add(StripShapes.Text(rect, "XYZW"[part % 4].ToString(), "tl-center " + (on ? "an-on-color" : "tl-dim")));
        }
    }

    /// <summary>Горизонтальные линии значений с подписями: шаг 1, 2, 5, 10… — не больше шести линий.</summary>
    private void Grid(VisualElement host)
    {
        double step = 1e-3;
        while ((space.High - space.Low) / step > 6)
            step *= step.ToString("e", CultureInfo.InvariantCulture)[0] is '1' or '5' ? 2 : 2.5;
        double value = (int)(space.Low / step) * step;
        for (int n = 0; n < 40 && value <= space.High; n++, value += step)
        {
            float y = space.YOf(value);
            host.Add(StripShapes.Box(new Rect(CurveSpace.Left, y, space.Width - CurveSpace.Left, 1), "an-grid"));
            host.Add(StripShapes.Text(new Rect(0, y - 10, CurveSpace.Left - 8, 20), value.ToString("G3", CultureInfo.InvariantCulture), "tl-dim an-right"));
        }
    }

    /// <summary>Линия одной составляющей от начала до конца клипа и её ключи. color — цвет X, Y или Z; null — цвет акцента.</summary>
    private void Curve(VisualElement host, int part, string? color)
    {
        var keys = space.Keys;
        var path = new List<Vector2> { new(space.XOf(0), space.YOf(keys[0].Values[part])), space.Point(0, part) };
        for (int n = 0; n < keys.Count - 1; n++)
        {
            if (keys[n].Mode == "step" || keys[n].Step)
            {
                path.Add(new Vector2(space.XOf(keys[n + 1].Time), space.YOf(keys[n].Values[part])));
                path.Add(space.Point(n + 1, part));
                continue;
            }
            int steps = Math.Clamp((int)((space.XOf(keys[n + 1].Time) - space.XOf(keys[n].Time)) / Step), 8, 240);
            for (int s = 1; s <= steps; s++)
            {
                double time = space.Between(n, (double)s / steps);
                var value = ClipCurves.Curve(keys, n, time, space.Smooth);
                path.Add(new Vector2(space.XOf(time), space.YOf(value[Math.Min(part, value.Length - 1)])));
            }
        }
        path.Add(new Vector2(space.XOf(space.Length), space.YOf(keys[^1].Values[part])));
        for (int i = 0; i < path.Count - 1; i++)
        {
            if (Vector2.DistanceSquared(path[i], path[i + 1]) < .01f) continue;
            host.Add(Colored(StripShapes.Line(path[i], path[i + 1], 2, color is null ? "an-accent" : ""), color));
        }
        for (int n = 0; n < keys.Count; n++) Key(host, n, part, color);
    }

    private static VisualElement Colored(VisualElement shape, string? color)
    {
        if (color is not null) shape.Node.SetStyle("background-color", color);
        return shape;
    }

    /// <summary>Точка ключа; у ключа, с которым работают, и со своими наклонами — ещё две ручки.</summary>
    private void Key(VisualElement host, int n, int part, string? color)
    {
        var key = space.Keys[n];
        bool active = space.Chosen is { } chosen && Math.Abs(key.Time - chosen) < 1e-4;
        var at = space.Point(n, part);
        if (active && key.Free)
            foreach (int side in (int[])[-1, 1])
            {
                var end = space.ArmEnd(n, part, side);
                host.Add(StripShapes.Line(at, end, 1, "an-arm"));
                host.Add(StripShapes.Box(new Rect(end.X - 4, end.Y - 4, 8, 8), "an-dot an-arm-end"));
            }
        bool light = space.Selection.Has(key.Time, part) || active;
        var dot = new Rect(at.X - CurveSpace.Key, at.Y - CurveSpace.Key, CurveSpace.Key * 2, CurveSpace.Key * 2);
        host.Add(Colored(StripShapes.Box(dot, "an-dot " + (light ? "an-dot-on" : color is null ? "an-accent" : "")), light ? null : color));
    }
}

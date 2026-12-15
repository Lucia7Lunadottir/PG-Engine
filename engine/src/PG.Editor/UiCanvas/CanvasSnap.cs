using PG.UIElements;

namespace PG.Editor.UiCanvas;

/// <summary>Направляющая прилипания: вертикальная (Vertical) стоит на X = At, горизонтальная — на Y = At.</summary>
public readonly record struct SnapGuide(bool Vertical, float At);

/// <summary>Прилипание: край или середина элемента находит край или середину соседа.</summary>
public static class CanvasSnap
{
    /// <summary>
    /// На сколько сдвинуть рамку box, чтобы её край или середина встали на линию одного из others; reach — как близко
    /// надо подойти. Направляющие — линии, к которым прилипли.
    /// </summary>
    public static (float X, float Y, List<SnapGuide> Guides) Snap(Rect box, IReadOnlyList<Rect> others, float reach)
    {
        List<SnapGuide> guides = [];
        float x = Along(Lines(box.x, box.width), [.. others.SelectMany(o => Lines(o.x, o.width))], reach, true, guides);
        float y = Along(Lines(box.y, box.height), [.. others.SelectMany(o => Lines(o.y, o.height))], reach, false, guides);
        return (x, y, guides);
    }

    /// <summary>Три линии отрезка: начало, середина, конец.</summary>
    private static float[] Lines(float start, float length) => [start, start + length / 2, start + length];

    /// <summary>Самый малый сдвиг по одной оси; 0 — прилипать не к чему.</summary>
    private static float Along(float[] mine, float[] theirs, float reach, bool vertical, List<SnapGuide> guides)
    {
        float best = float.MaxValue;
        float line = 0;
        foreach (float own in mine)
        {
            foreach (float other in theirs)
            {
                float away = other - own;
                if (MathF.Abs(away) > reach || MathF.Abs(away) >= MathF.Abs(best)) continue;
                best = away;
                line = other;
            }
        }
        if (best == float.MaxValue) return 0;
        guides.Add(new SnapGuide(vertical, line));
        return best;
    }
}

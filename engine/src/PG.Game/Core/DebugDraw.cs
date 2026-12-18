using System.Diagnostics;
using System.Numerics;

namespace PG;

/// <summary>
/// Отрезки, которые код игры попросил нарисовать: <c>Debug.DrawLine</c>, <c>Debug.DrawRay</c>, <c>Gizmos</c>.
/// Рисует их окно игры в редакторе (и «Сцена», пока идёт игра). В собранной игре вызовы ничего не делают, как в Unity.
/// </summary>
public static class DebugDraw
{
    /// <summary>Отрезок: откуда, куда, цвет, до какого времени показывать, виден ли сквозь стены.</summary>
    public readonly record struct Segment(Vector3 From, Vector3 To, Color Color, double Until, bool OnTop);

    private const int Most = 200_000;           // Update рисует каждый кадр без конца — дальше не копить
    private static readonly List<Segment> segments = [];

    /// <summary>Рисовать ли вообще. Включает редактор, когда идёт игра; в собранной игре выключено.</summary>
    public static bool Enabled { get; set; }

    /// <summary>Что показать в этом кадре. Читает рисование, когда системы уже отработали.</summary>
    public static IReadOnlyList<Segment> Shown => segments;

    private static double Seconds => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>duration 0 — до следующего шага игры, то есть один кадр.</summary>
    public static void Add(Vector3 from, Vector3 to, Color color, float duration = 0, bool onTop = false)
    {
        if (!Enabled) return;
        var until = Seconds + Math.Max(duration, 0);
        lock (segments)             // Update и OnDrawGizmos идут в нескольких потоках
        {
            if (segments.Count < Most) segments.Add(new Segment(from, to, color, until, onTop));
        }
    }

    /// <summary>Перед шагом игры: убрать отрезки, чьё время вышло. Однокадровые уходят здесь же.</summary>
    public static void BeginStep()
    {
        var now = Seconds;
        lock (segments) segments.RemoveAll(segment => segment.Until <= now);
    }

    /// <summary>Новая сцена или новый запуск.</summary>
    public static void Clear()
    {
        lock (segments) segments.Clear();
    }
}

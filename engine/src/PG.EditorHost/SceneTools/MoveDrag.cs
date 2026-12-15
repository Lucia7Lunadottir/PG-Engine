using System.Numerics;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Привязка (магнит) у ручек: шаг сетки. Active — действует сейчас: включена и Ctrl не зажат — или выключена, но Ctrl зажат.
/// Space — оси ручек: global (мира), local (объекта), grid (мира, и объект встаёт точно на линии сетки).
/// </summary>
public sealed record ToolSnap(bool Enabled, bool Held, float Step, string Space)
{
    public static readonly ToolSnap None = new(false, false, .5f, "global");

    public bool Active => Enabled != Held;

    /// <summary>На сколько сдвинуть вдоль оси. start — где объект стоял на этой оси.</summary>
    public float Distance(float start, float way)
    {
        if (Space == "grid") return Held || Step <= 0 ? way : MathF.Round((start + way) / Step) * Step - start;
        return Active && Step > 0 ? MathF.Round(way / Step) * Step : way;
    }
}

/// <summary>
/// Одно перетаскивание ручки «Двигать»: что взяли и где были центр, оси и длина в начале. Shift — на сколько сдвинуть
/// объекты в мире, когда мышь в точке now (от начала жеста, а не от прошлого движения: так нет накопленной ошибки).
/// </summary>
public sealed class MoveDrag(ScreenHandle handle, Vector2 start, Vector3 center, IReadOnlyDictionary<string, Vector3> axes, float reach, ToolSnap snap)
{
    public ScreenHandle Handle => handle;

    public Vector3? Shift(SceneLens lens, Vector2 now)
    {
        var plane = MoveHandles.Planes.FirstOrDefault(p => p.Name == handle.Name);
        if (plane.Name is not null) return Slid(lens, now, plane.Name, plane.Across);
        if (!axes.TryGetValue(handle.Name, out var axis)) return null;
        float way = Along(now) * reach * (1 - MoveHandles.Gap);
        way = snap.Distance(Vector3.Dot(center, axis), way);
        return axis * way;
    }

    /// <summary>На сколько длин ручки сдвинули мышь вдоль неё.</summary>
    private float Along(Vector2 now)
    {
        var (a, b) = handle.Lines[0];
        var d = b - a;
        float length2 = Vector2.Dot(d, d);
        return length2 > 100 ? Vector2.Dot(now - start, d) / length2 : 0;
    }

    /// <summary>Сдвиг сразу по двум осям: точка плоскости под курсором сейчас минус в начале.</summary>
    private Vector3? Slid(SceneLens lens, Vector2 now, string name, string across)
    {
        var normal = axes[across];
        if (lens.OnPlane(start, center, normal) is not { } from || lens.OnPlane(now, center, normal) is not { } to) return null;
        var shift = to - from;
        var total = Vector3.Zero;
        foreach (char letter in name)
        {
            var axis = axes[letter.ToString()];
            total += axis * snap.Distance(Vector3.Dot(center, axis), Vector3.Dot(shift, axis));
        }
        return total;
    }
}

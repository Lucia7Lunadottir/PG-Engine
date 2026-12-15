using System.Numerics;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Общие ручки всех инструментов, как Handles в Unity: стрелка оси, квадрат плоскости, кольцо, крестик. Инструмент собирает
/// свои ручки из них. Размеры — те же, что были у редактора (scene/tools/handles.py, plane_handles.py).
/// </summary>
public static class HandleShapes
{
    /// <summary>У самого центра стрелки пусто: щелчок туда выбирает объект.</summary>
    public const float Gap = .25f;

    /// <summary>Где на длине стрелок стоит квадрат.</summary>
    private const float Near = .32f, Far = .58f;

    /// <summary>Из скольких отрезков кольцо.</summary>
    private const int RingSteps = 48;

    /// <summary>Квадрат → ось, которая на него смотрит.</summary>
    public static readonly (string Name, string Across)[] Planes = [("xy", "z"), ("yz", "x"), ("xz", "y")];

    public static readonly Dictionary<string, Vector4> Colors = new()
    {
        ["x"] = Rgb(0xf0616d), ["y"] = Rgb(0x7bd88f), ["z"] = Rgb(0x5ca8ff), ["free"] = Rgb(0xe8dcf4),
    };

    private static Vector4 Rgb(int hex) => new(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f, 1);

    /// <summary>Длина ручек в мире: тем больше, чем дальше камера, — на экране они одного размера.</summary>
    public static float Length(SceneLens lens, Vector3 pivot) => Math.Max(.3f, Vector3.Distance(pivot, lens.Eye) * .14f);

    /// <summary>Стрелки осей (с кружком на конце). Ось, которая смотрит прямо в камеру, не показывается.</summary>
    public static IEnumerable<ScreenHandle> Arrows(SceneLens lens, Vector3 pivot, IReadOnlyDictionary<string, Vector3> axes, float length, float scale)
    {
        foreach (var (name, direction) in axes)
        {
            var near = lens.Point(pivot + direction * (length * Gap));
            var far = lens.Point(pivot + direction * length);
            bool seen = near is { } a && far is { } b && Math.Abs(b.X - a.X) + Math.Abs(b.Y - a.Y) > 8 * scale;
            if (seen) yield return new ScreenHandle(name, Colors[name], [(near!.Value, far!.Value)], true);
        }
    }

    /// <summary>Квадраты плоскостей, которые видно не с ребра.</summary>
    public static IEnumerable<ScreenHandle> Squares(SceneLens lens, Vector3 pivot, IReadOnlyDictionary<string, Vector3> axes, float length)
    {
        var look = Vector3.Normalize(pivot - lens.Eye);
        foreach (var (name, across) in Planes)
        {
            if (Math.Abs(Vector3.Dot(look, axes[across])) < .15f) continue;
            var a = axes[name[0].ToString()] * length;
            var b = axes[name[1].ToString()] * length;
            (float U, float V)[] spots = [(Near, Near), (Far, Near), (Far, Far), (Near, Far)];
            var corners = spots.Select(s => lens.Point(pivot + a * s.U + b * s.V)).ToArray();
            if (corners.Any(c => c is null)) continue;
            var square = corners.Select(c => c!.Value).ToArray();
            List<(Vector2, Vector2)> edges = [.. square.Select((c, i) => (c, square[(i + 1) % 4]))];
            yield return new ScreenHandle(name, Colors[across], edges, false, square);
        }
    }

    /// <summary>Кольцо радиусом radius в плоскости осей across и up — ручка поворота вокруг третьей оси.</summary>
    public static ScreenHandle Ring(SceneLens lens, string name, Vector3 pivot, Vector3 across, Vector3 up, float radius)
    {
        List<(Vector2, Vector2)> lines = [];
        Vector3 At(int i)
        {
            float a = MathF.Tau * i / RingSteps;
            return pivot + (across * MathF.Cos(a) + up * MathF.Sin(a)) * radius;
        }
        for (int i = 0; i < RingSteps; i++)
            if (lens.Segment(At(i), At(i + 1)) is { } line) lines.Add(line);
        return new ScreenHandle(name, Colors[name], lines, false);
    }

    /// <summary>Крестик в точке экрана: свободное перемещение.</summary>
    public static ScreenHandle Cross(string name, Vector2 hub, float scale)
    {
        var across = new Vector2(7 * scale, 0);
        var up = new Vector2(0, 7 * scale);
        return new ScreenHandle(name, Colors["free"], [(hub - across, hub + across), (hub - up, hub + up)], false);
    }

    /// <summary>Ручка под мышью (ближе grab точек) или null. Внутри квадрата — он, даже если рядом стрелка.</summary>
    public static ScreenHandle? At(IReadOnlyList<ScreenHandle> handles, Vector2 mouse, float grab)
    {
        ScreenHandle? best = null;
        float nearest = float.MaxValue;
        foreach (var handle in handles)
        {
            float distance = handle.Distance(mouse);
            if (distance >= nearest) continue;
            nearest = distance;
            best = handle;
        }
        return nearest < grab ? best : null;
    }

    /// <summary>На сколько длин ручки сдвинули мышь вдоль её первого отрезка.</summary>
    public static float Along(ScreenHandle handle, Vector2 start, Vector2 now)
    {
        var (a, b) = handle.Lines[0];
        var d = b - a;
        float length2 = Vector2.Dot(d, d);
        return length2 > 100 ? Vector2.Dot(now - start, d) / length2 : 0;
    }
}

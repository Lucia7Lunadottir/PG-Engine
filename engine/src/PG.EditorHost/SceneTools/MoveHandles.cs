using System.Numerics;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// Ручки инструмента «Двигать», как в Unity: три стрелки осей, три квадрата плоскостей между ними и крестик в середине
/// (свободно, по привязке). Те же размеры, что были у редактора (scene/tools/handles.py, plane_handles.py).
/// </summary>
public static class MoveHandles
{
    /// <summary>У самого центра стрелки пусто: щелчок туда выбирает объект.</summary>
    public const float Gap = .25f;

    /// <summary>Где на длине стрелок стоит квадрат.</summary>
    private const float Near = .32f, Far = .58f;

    /// <summary>Квадрат → ось, которая на него смотрит.</summary>
    public static readonly (string Name, string Across)[] Planes = [("xy", "z"), ("yz", "x"), ("xz", "y")];

    public static readonly Dictionary<string, Vector4> Colors = new()
    {
        ["x"] = Rgb(0xf0616d), ["y"] = Rgb(0x7bd88f), ["z"] = Rgb(0x5ca8ff), ["free"] = Rgb(0xe8dcf4),
    };

    private static Vector4 Rgb(int hex) => new(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f, 1);

    /// <summary>Длина ручек в мире: тем больше, чем дальше камера, — на экране они одного размера.</summary>
    public static float Length(SceneLens lens, Vector3 pivot) => Math.Max(.3f, Vector3.Distance(pivot, lens.Eye) * .14f);

    /// <summary>Все ручки вокруг точки pivot с осями axes (x, y, z). scale — во сколько раз точка картинки меньше точки окна.</summary>
    public static List<ScreenHandle> Build(SceneLens lens, Vector3 pivot, IReadOnlyDictionary<string, Vector3> axes, float scale)
    {
        float length = Length(lens, pivot);
        List<ScreenHandle> all = [];
        foreach (var (name, direction) in axes)
        {
            var near = lens.Point(pivot + direction * (length * Gap));
            var far = lens.Point(pivot + direction * length);
            bool seen = near is { } a && far is { } b && Math.Abs(b.X - a.X) + Math.Abs(b.Y - a.Y) > 8 * scale;      // ось не смотрит прямо в камеру
            if (seen) all.Add(new ScreenHandle(name, Colors[name], [(near!.Value, far!.Value)], true));
        }
        all.AddRange(Squares(lens, pivot, axes, length));
        if (lens.Point(pivot) is { } hub)
        {
            var across = new Vector2(7 * scale, 0);
            var up = new Vector2(0, 7 * scale);
            all.Add(new ScreenHandle("free", Colors["free"], [(hub - across, hub + across), (hub - up, hub + up)], false));
        }
        return all;
    }

    /// <summary>Квадраты, которые видно не с ребра.</summary>
    private static IEnumerable<ScreenHandle> Squares(SceneLens lens, Vector3 pivot, IReadOnlyDictionary<string, Vector3> axes, float length)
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
}

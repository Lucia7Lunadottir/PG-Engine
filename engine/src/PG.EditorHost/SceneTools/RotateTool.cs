using System.Numerics;

namespace PG.EditorHost.SceneTools;

/// <summary>«Повернуть»: три кольца — повороты вокруг X, Y, Z. Угол — сколько мышь обошла вокруг центра на экране.</summary>
public sealed class RotateTool : ISceneTool
{
    public string Name => "rotate";

    public List<ScreenHandle> Handles(SceneLens lens, ToolPlace place, ToolSnap snap, float scale)
    {
        var axes = place.In(snap.Space);
        float radius = HandleShapes.Length(lens, place.Pivot);
        var (x, y, z) = (axes["x"], axes["y"], axes["z"]);
        return [HandleShapes.Ring(lens, "x", place.Pivot, y, z, radius), HandleShapes.Ring(lens, "y", place.Pivot, z, x, radius),
                HandleShapes.Ring(lens, "z", place.Pivot, x, y, radius)];
    }

    public IToolDrag? Begin(ScreenHandle handle, Vector2 at, SceneLens lens, ToolPlace place, ToolSnap snap) =>
        new Drag(handle, at, place.Pivot, place.In(snap.Space)[handle.Name], snap);

    private sealed class Drag(ScreenHandle handle, Vector2 start, Vector3 center, Vector3 axis, ToolSnap snap) : IToolDrag
    {
        public ScreenHandle Handle => handle;

        public Dictionary<string, object>? Change(SceneLens lens, Vector2 now)
        {
            if (lens.Point(center) is not { } hub) return null;
            float degrees = (Angle(hub, now) - Angle(hub, start)) * 180 / MathF.PI;
            if (Vector3.Dot(axis, -lens.LookAt(center)) < 0) degrees = -degrees;           // на ось смотрим сзади
            float wrapped = ((degrees + 180) % 360 + 360) % 360 - 180;
            return new() { ["axis"] = new[] { axis.X, axis.Y, axis.Z }, ["angle"] = snap.Turn(wrapped) };
        }

        /// <summary>Угол точки вокруг центра на экране (ось Y экрана — вниз).</summary>
        private static float Angle(Vector2 hub, Vector2 p) => MathF.Atan2(hub.Y - p.Y, p.X - hub.X);
    }
}

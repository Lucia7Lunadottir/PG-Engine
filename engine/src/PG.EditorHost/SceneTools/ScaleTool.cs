using System.Numerics;

namespace PG.EditorHost.SceneTools;

/// <summary>
/// «Растянуть»: по осям самого объекта (режим не влияет), квадраты — сразу по двум, ручка внизу слева — весь целиком.
/// </summary>
public sealed class ScaleTool : ISceneTool
{
    public string Name => "scale";

    public List<ScreenHandle> Handles(SceneLens lens, ToolPlace place, ToolSnap snap, float scale)
    {
        float length = HandleShapes.Length(lens, place.Pivot);
        List<ScreenHandle> all = [.. HandleShapes.Arrows(lens, place.Pivot, place.Own, length, scale), .. HandleShapes.Squares(lens, place.Pivot, place.Own, length)];
        if (lens.Point(place.Pivot) is { } hub)
            all.Add(new ScreenHandle("all", HandleShapes.Colors["free"], [(hub + new Vector2(-26, 26) * scale, hub + new Vector2(-62, 62) * scale)], true));
        return all;
    }

    public IToolDrag? Begin(ScreenHandle handle, Vector2 at, SceneLens lens, ToolPlace place, ToolSnap snap) => new Drag(handle, at, place.Pivot, snap);

    private sealed class Drag(ScreenHandle handle, Vector2 start, Vector3 center, ToolSnap snap) : IToolDrag
    {
        public ScreenHandle Handle => handle;

        public Dictionary<string, object>? Change(SceneLens lens, Vector2 now)
        {
            bool plane = HandleShapes.Planes.Any(p => p.Name == handle.Name);
            float stretch = plane ? Outward(lens, now) : HandleShapes.Along(handle, start, now);
            float factor = snap.Apply(Math.Max(.01f, 1 + stretch), snap.ScaleStep);
            if (factor == 0) factor = snap.ScaleStep;
            float[] each = [.. "xyz".Select(n => handle.Name == "all" || handle.Name.Contains(n) ? factor : 1f)];
            return new() { ["factor"] = each };
        }

        /// <summary>На сколько курсор отодвинулся от середины объекта, в долях исходного расстояния.</summary>
        private float Outward(SceneLens lens, Vector2 now)
        {
            if (lens.Point(center) is not { } hub) return 0;
            return Vector2.Distance(now, hub) / Math.Max(Vector2.Distance(start, hub), 1) - 1;
        }
    }
}

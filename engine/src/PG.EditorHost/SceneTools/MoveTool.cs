using System.Numerics;

namespace PG.EditorHost.SceneTools;

/// <summary>«Двигать»: три стрелки, три квадрата плоскостей и крестик в середине (его тянет редактор — по привязкам).</summary>
public sealed class MoveTool : ISceneTool
{
    public string Name => "move";

    public List<ScreenHandle> Handles(SceneLens lens, ToolPlace place, ToolSnap snap, float scale)
    {
        var axes = place.In(snap.Space);
        float length = HandleShapes.Length(lens, place.Pivot);
        List<ScreenHandle> all = [.. HandleShapes.Arrows(lens, place.Pivot, axes, length, scale), .. HandleShapes.Squares(lens, place.Pivot, axes, length)];
        if (lens.Point(place.Pivot) is { } hub) all.Add(HandleShapes.Cross("free", hub, scale));
        return all;
    }

    public IToolDrag? Begin(ScreenHandle handle, Vector2 at, SceneLens lens, ToolPlace place, ToolSnap snap) =>
        handle.Name == "free" ? null : new Drag(handle, at, place.Pivot, place.In(snap.Space), HandleShapes.Length(lens, place.Pivot), snap);

    /// <summary>Сдвиг от начала жеста (а не от прошлого движения: так нет накопленной ошибки).</summary>
    private sealed class Drag(ScreenHandle handle, Vector2 start, Vector3 center, IReadOnlyDictionary<string, Vector3> axes, float reach, ToolSnap snap) : IToolDrag
    {
        public ScreenHandle Handle => handle;

        public Dictionary<string, object>? Change(SceneLens lens, Vector2 now)
        {
            if (Shift(lens, now) is not { } shift) return null;
            return new() { ["shift"] = new[] { shift.X, shift.Y, shift.Z } };
        }

        private Vector3? Shift(SceneLens lens, Vector2 now)
        {
            var plane = HandleShapes.Planes.FirstOrDefault(p => p.Name == handle.Name);
            if (plane.Name is not null) return Slid(lens, now, plane.Name, plane.Across);
            if (!axes.TryGetValue(handle.Name, out var axis)) return null;
            float way = HandleShapes.Along(handle, start, now) * reach * (1 - HandleShapes.Gap);
            return axis * snap.Distance(Vector3.Dot(center, axis), way);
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
}

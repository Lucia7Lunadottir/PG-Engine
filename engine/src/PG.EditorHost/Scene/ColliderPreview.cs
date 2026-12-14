using PG.Rendering;
using PG.Simulation;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;

namespace PG.EditorHost;

/// <summary>Зелёные контуры Collider у выделенных объектов и их детей. Форму спрашиваем у самой физики (BodyReader), поэтому контур не врёт.</summary>
public sealed class ColliderPreview(GraphicsDevice device, Scene scene, SceneView view)
{
    private const int Most = 300;               // выделили весь лес — контуры только у первых

    /// <summary>Контур на экране и тело, по которому он нарисован.</summary>
    private sealed record Contour(GizmoLines Lines, BodySetup Body);

    private readonly Dictionary<string, Contour> shown = [];
    private readonly Material green = GizmoLines.Paint(device, new Color4(.2f, .9f, .2f, 1));

    /// <summary>Перед кадром.</summary>
    public void Update(IEnumerable<string> selected, bool visible)
    {
        var bodies = visible ? Bodies(selected) : [];
        foreach (var id in shown.Keys.Where(id => !bodies.ContainsKey(id)).ToList()) Hide(id);
        foreach (var (id, body) in bodies)
        {
            if (shown.TryGetValue(id, out var old) && !SameShape(old.Body, body)) Hide(id);
            if (!shown.TryGetValue(id, out var now) && (now = Draw(body)) is not null) shown[id] = now;
            if (now is null) continue;
            now.Lines.Place(body.Position.ToStride(), body.Rotation.ToStride());
        }
    }

    private Dictionary<string, BodySetup> Bodies(IEnumerable<string> selected)
    {
        var result = new Dictionary<string, BodySetup>();
        foreach (var id in selected.SelectMany(id => view.Below(id).Prepend(id)).Distinct())
        {
            if (result.Count >= Most) break;
            if (view.Records.All.ContainsKey(id) && view.Records.IsActive(id) && BodyReader.Read(view.Records, id, i => ScenePhysics.BoxOf(view, i)) is { Shape: not Shape.Land } body)
                result[id] = body;
        }
        return result;
    }

    /// <summary>Объект просто передвинули: линии те же.</summary>
    private static bool SameShape(BodySetup a, BodySetup b) => a.Shape == b.Shape && a.Size == b.Size && a.Center == b.Center && a.Motion == b.Motion
        && a.Sensor == b.Sensor && ReferenceEquals(a.Solid, b.Solid) && a.SolidScale == b.SolidScale;

    private Contour? Draw(BodySetup body)
    {
        var points = BodyLines.Of(body);
        return points.Count == 0 ? null : new Contour(new GizmoLines(device, scene, green, points), body);
    }

    private void Hide(string id)
    {
        if (!shown.Remove(id, out var old)) return;
        old.Lines.Dispose();
    }
}

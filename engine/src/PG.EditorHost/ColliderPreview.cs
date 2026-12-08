using PG.Core;
using PG.Rendering;
using PG.Simulation;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Buffer = Stride.Graphics.Buffer;

namespace PG.EditorHost;

/// <summary>Зелёные контуры Collider у выделенных объектов и их детей, как в Unity. Форму спрашиваем у самой физики (BodyReader), поэтому контур не врёт.</summary>
public sealed class ColliderPreview(GraphicsDevice device, Scene scene, SceneView view)
{
    private const int Most = 300;               // выделили весь лес — контуры только у первых

    /// <summary>Контур на экране и тело, по которому он нарисован.</summary>
    private sealed record Contour(Entity Entity, Buffer Buffer, BodySetup Body);

    private readonly Dictionary<string, Contour> shown = [];
    private readonly Material green = Green(device);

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
            now.Entity.Transform.Position = body.Position.ToStride();
            now.Entity.Transform.Rotation = body.Rotation.ToStride();
        }
    }

    private Dictionary<string, BodySetup> Bodies(IEnumerable<string> selected)
    {
        var result = new Dictionary<string, BodySetup>();
        foreach (var id in selected.SelectMany(id => view.Below(id).Prepend(id)).Distinct())
        {
            if (result.Count >= Most) break;
            if (view.Records.All.ContainsKey(id) && view.Records.IsActive(id) && BodyReader.Read(view.Records, id, i => ScenePhysics.BoxOf(view, i)) is { Shape: not Shape.Land } body) result[id] = body;
        }
        return result;
    }

    /// <summary>Объект просто передвинули: линии те же.</summary>
    private static bool SameShape(BodySetup a, BodySetup b) => a.Shape == b.Shape && a.Size == b.Size && a.Center == b.Center && a.Motion == b.Motion
        && a.Sensor == b.Sensor && ReferenceEquals(a.Solid, b.Solid) && a.SolidScale == b.SolidScale;

    private Contour? Draw(BodySetup body)
    {
        var points = BodyLines.Of(body).Select(p => new VertexPositionNormalTexture(p.ToStride(), Vector3.UnitY, Vector2.Zero)).ToArray();
        if (points.Length == 0) return null;
        var buffer = Buffer.Vertex.New(device, points);
        var box = BoundingBox.FromPoints(points.Select(p => p.Position).ToArray());
        var model = new Model
        {
            new Mesh
            {
                Draw = new MeshDraw { PrimitiveType = PrimitiveType.LineList, VertexBuffers = [new VertexBufferBinding(buffer, VertexPositionNormalTexture.Layout, points.Length)], DrawCount = points.Length },
                BoundingBox = box, BoundingSphere = BoundingSphere.FromBox(box),
            },
        };
        model.Materials.Add(green);
        var entity = new Entity("Collider") { new ModelComponent(model) { IsShadowCaster = false, RenderGroup = GizmoLayer.Group } };
        entity.Scene = scene;
        return new Contour(entity, buffer, body);
    }

    private void Hide(string id)
    {
        if (!shown.Remove(id, out var old)) return;
        old.Entity.Scene = null;
        old.Buffer.Dispose();
    }

    private static Material Green(GraphicsDevice device)
    {
        var material = Material.New(device, new MaterialDescriptor
        {
            Attributes = { Emissive = new MaterialEmissiveMapFeature(new ComputeColor(new Color4(.2f, .9f, .2f, 1f))) { Intensity = new ComputeFloat(1.2f) } },
        });
        OnTop.Mark(material);
        return material;
    }
}

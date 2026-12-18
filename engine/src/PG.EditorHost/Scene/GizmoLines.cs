using PG.Rendering;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Buffer = Stride.Graphics.Buffer;

namespace PG.EditorHost;

/// <summary>Линии поверх сцены: каждые две точки — отрезок. Видны сквозь всё, как контуры.</summary>
public sealed class GizmoLines : IDisposable
{
    private readonly Entity entity;
    private readonly Buffer buffer;

    public GizmoLines(GraphicsDevice device, Scene scene, Material material, IEnumerable<System.Numerics.Vector3> points)
    {
        var all = points.Select(p => new VertexPositionNormalTexture(p.ToStride(), Vector3.UnitY, Vector2.Zero)).ToArray();
        buffer = Buffer.Vertex.New(device, all);
        var box = BoundingBox.FromPoints(all.Select(p => p.Position).ToArray());
        var model = new Model
        {
            new Mesh
            {
                Draw = new MeshDraw { PrimitiveType = PrimitiveType.LineList, VertexBuffers = [new VertexBufferBinding(buffer, VertexPositionNormalTexture.Layout, all.Length)], DrawCount = all.Length },
                BoundingBox = box, BoundingSphere = BoundingSphere.FromBox(box),
            },
        };
        model.Materials.Add(material);
        entity = new Entity("Lines") { new ModelComponent(model) { IsShadowCaster = false, RenderGroup = GizmoLayer.Group } };
        entity.Scene = scene;
    }

    public void Place(Vector3 position, Quaternion rotation) => (entity.Transform.Position, entity.Transform.Rotation) = (position, rotation);

    public void Dispose()
    {
        entity.Scene = null;
        buffer.Dispose();
    }

    /// <summary>Светящаяся краска для линий. onTop — видна сквозь всё; иначе прячется за предметами.</summary>
    public static Material Paint(GraphicsDevice device, Color4 color, bool onTop = true)
    {
        var material = Material.New(device, new MaterialDescriptor
        {
            Attributes = { Emissive = new MaterialEmissiveMapFeature(new ComputeColor(color)) { Intensity = new ComputeFloat(1.2f) } },
        });
        if (onTop) OnTop.Mark(material);
        return material;
    }
}

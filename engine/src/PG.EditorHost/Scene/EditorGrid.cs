using PG.Rendering;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Buffer = Stride.Graphics.Buffer;

namespace PG.EditorHost;

/// <summary>Сетка на земле. Видна только в редакторе.</summary>
public sealed class EditorGrid
{
    private const int Lines = 30;
    private readonly Entity entity;

    public EditorGrid(GraphicsDevice device, Scene scene)
    {
        var points = new List<VertexPositionNormalTexture>();
        void Line(float ax, float az, float bx, float bz)
        {
            points.Add(new(new Vector3(ax, 0, az), Vector3.UnitY, Vector2.Zero));
            points.Add(new(new Vector3(bx, 0, bz), Vector3.UnitY, Vector2.Zero));
        }
        for (int i = -Lines; i <= Lines; i++) { Line(i, -Lines, i, Lines); Line(-Lines, i, Lines, i); }

        var box = new BoundingBox(new Vector3(-Lines, -.1f, -Lines), new Vector3(Lines, .1f, Lines));
        var model = new Model
        {
            new Mesh
            {
                Draw = new MeshDraw
                {
                    PrimitiveType = PrimitiveType.LineList,
                    VertexBuffers = [new VertexBufferBinding(Buffer.Vertex.New(device, points.ToArray()), VertexPositionNormalTexture.Layout, points.Count)],
                    DrawCount = points.Count,
                },
                BoundingBox = box,
                BoundingSphere = BoundingSphere.FromBox(box),
            },
        };
        model.Materials.Add(Material.New(device, new MaterialDescriptor
        {
            Attributes =
            {
                // только свечение: материал со светом и прозрачностью на линиях даёт чёрный кадр
                Emissive = new MaterialEmissiveMapFeature(new ComputeColor(new Color4(.6f, .62f, .67f, 1f))),
            },
        }));
        entity = new Entity("Editor grid") { new ModelComponent(model) { IsShadowCaster = false, RenderGroup = GizmoLayer.Group } };
        entity.Scene = scene;
    }

    /// <summary>Держать сетку под камерой; издалека клетки крупнее.</summary>
    public void Follow(Vector3 target, float distance, bool visible)
    {
        entity.Get<ModelComponent>().Enabled = visible;
        float step = MathF.Pow(10, MathF.Max(0, MathF.Floor(MathF.Log10(MathF.Max(1, distance / 8)))));
        entity.Transform.Scale = new Vector3(step, 1, step);
        entity.Transform.Position = new Vector3(
            MathF.Round(target.X / step) * step, Math.Clamp(distance * .0008f, .004f, 1f), MathF.Round(target.Z / step) * step);
    }
}

using PG.Core;
using PG.Rendering;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Stride.Rendering.Materials;
using Stride.Rendering.Materials.ComputeColors;
using Buffer = Stride.Graphics.Buffer;

namespace PG.EditorHost;

/// <summary>Рамки выделенных объектов. Рисует движок, поэтому рамка никогда не отстаёт от объекта.</summary>
public sealed class SelectionOutline
{
    private readonly Model model;
    private readonly Dictionary<string, Entity> frames = [];
    private HashSet<string> chosen = [];

    public SelectionOutline(GraphicsDevice device)
    {
        var corners = Enumerable.Range(0, 8).Select(i => new Vector3((i & 1) - .5f, (i >> 1 & 1) - .5f, (i >> 2 & 1) - .5f)).ToArray();
        var lines = new List<VertexPositionNormalTexture>();
        for (int a = 0; a < 8; a++)
            for (int bit = 1; bit < 8; bit <<= 1)
                if ((a & bit) == 0)
                    foreach (int c in new[] { a, a | bit })
                        lines.Add(new(corners[c], Vector3.UnitY, Vector2.Zero));
        var box = new BoundingBox(new Vector3(-.5f), new Vector3(.5f));
        model = new Model
        {
            new Mesh
            {
                Draw = new MeshDraw
                {
                    PrimitiveType = PrimitiveType.LineList,
                    VertexBuffers = [new VertexBufferBinding(Buffer.Vertex.New(device, lines.ToArray()), VertexPositionNormalTexture.Layout, lines.Count)],
                    DrawCount = lines.Count,
                },
                BoundingBox = box,
                BoundingSphere = BoundingSphere.FromBox(box),
            },
        };
        model.Materials.Add(Material.New(device, new MaterialDescriptor
        {
            Attributes = { Emissive = new MaterialEmissiveMapFeature(new ComputeColor(new Color4(1f, .72f, .1f, 1f))) { Intensity = new ComputeFloat(1.5f) } },
        }));
    }

    public void Select(IEnumerable<string> ids) => chosen = ids.ToHashSet();

    /// <summary>Перед кадром: у кого рамка должна быть и какого размера.</summary>
    public void Update(SceneView scene, bool visible)
    {
        var wanted = visible ? chosen : [];
        foreach (var id in frames.Keys.Where(id => !wanted.Contains(id) || scene.Find(id) is null).ToList())
        {
            frames[id].Transform.Parent = null;
            frames.Remove(id);
        }
        foreach (var id in wanted)
        {
            if (scene.Find(id) is not { } owner || scene.BoxOf(id) is not { } box) continue;
            if (!frames.TryGetValue(id, out var frame))
                frames[id] = frame = new Entity("Selection") { new ModelComponent(model) { IsShadowCaster = false, RenderGroup = GizmoLayer.Group } };
            if (frame.Transform.Parent != owner.Transform)
            {
                scene.Anchor(owner);
                frame.Transform.Parent = owner.Transform;
            }
            frame.Transform.Position = box.Center;
            frame.Transform.Scale = Vector3.Max(box.Extent * 2f * 1.01f, new Vector3(.02f));
        }
    }
}

using System.Runtime.InteropServices;
using PG.Core;
using Stride.Core.Mathematics;
using Stride.Engine;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Черновой ландшафт: одна сетка, цвет по вершинам.</summary>
public sealed class TerrainView(GraphicsDevice device, Materials materials) : IComponentView
{
    private const int N = TerrainData.Resolution;

    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex { public Vector3 Position, Normal; public Color Color; }

    private static readonly VertexDeclaration Layout = new(
        VertexElement.Position<Vector3>(), VertexElement.Normal<Vector3>(), VertexElement.Color<Color>());

    private readonly Lazy<Material> material = new(materials.VertexColored);
    private readonly Lazy<Buffer> indices = new(() => Buffer.Index.New(device, Triangles()));

    public string Component => "Terrain";

    public void Show(Entity entity, ComponentReader c)
    {
        var vertices = Vertices(c, out var box);
        var mesh = new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers = [new VertexBufferBinding(Buffer.Vertex.New(device, vertices), Layout, vertices.Length)],
                IndexBuffer = new IndexBufferBinding(indices.Value, true, (N - 1) * (N - 1) * 6),
                DrawCount = (N - 1) * (N - 1) * 6,
            },
            BoundingBox = box,
            BoundingSphere = BoundingSphere.FromBox(box),
        };
        var model = new Model { mesh };
        model.Materials.Add(material.Value);
        entity.Add(new ModelComponent(model));
        entity.Transform.Rotation = Quaternion.Identity;      // ландшафт всегда стоит ровно
        entity.Transform.Scale = Vector3.One;
    }

    private static Vertex[] Vertices(ComponentReader c, out BoundingBox box)
    {
        float size = c.Float("Size", 100f), step = size / (N - 1);
        var h = TerrainData.Heights(c.Text("Heights", ""));
        var paint = TerrainData.Paint(c.Text("Paint", ""));
        var layers = new System.Numerics.Vector3[TerrainData.Layers];
        for (int i = 0; i < layers.Length; i++) layers[i] = c.Color($"Layer{i + 1}", new(.4f, .6f, .3f));

        var vertices = new Vertex[N * N];
        for (int z = 0; z < N; z++)
        for (int x = 0; x < N; x++)
        {
            float At(int ax, int az) => h[Math.Clamp(az, 0, N - 1) * N + Math.Clamp(ax, 0, N - 1)];
            int i = z * N + x;
            vertices[i] = new Vertex
            {
                Position = new Vector3(x * step - size / 2, h[i], z * step - size / 2),
                Normal = Vector3.Normalize(new Vector3(At(x - 1, z) - At(x + 1, z), 2 * step, At(x, z - 1) - At(x, z + 1))),
                Color = Blend(paint.AsSpan(i * TerrainData.Layers, TerrainData.Layers), layers),
            };
        }
        box = new BoundingBox(new Vector3(-size / 2, h.Min(), -size / 2), new Vector3(size / 2, h.Max(), size / 2));
        return vertices;
    }

    private static Color Blend(ReadOnlySpan<byte> weights, System.Numerics.Vector3[] layers)
    {
        System.Numerics.Vector3 sum = default;
        float total = 0;
        for (int i = 0; i < layers.Length; i++) { sum += layers[i] * weights[i]; total += weights[i]; }
        sum /= Math.Max(total, 1f);
        return new Color(sum.X, sum.Y, sum.Z, 1f);
    }

    private static int[] Triangles()
    {
        var result = new int[(N - 1) * (N - 1) * 6];
        int k = 0;
        for (int z = 0; z < N - 1; z++)
        for (int x = 0; x < N - 1; x++)
        {
            int a = z * N + x, b = a + 1, d = a + N, e = d + 1;
            foreach (int i in (ReadOnlySpan<int>)[a, b, d, b, e, d]) result[k++] = i;
        }
        return result;
    }
}

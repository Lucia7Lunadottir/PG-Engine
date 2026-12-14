using PG.Core;
using System.Runtime.InteropServices;
using PG.Core.Terrains;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>Высоты и краска всей земли: по ним строятся куски. Weights — по восемь долей слоёв на точку (TerrainData.Weights).</summary>
/// <remarks>Version меняется, когда землю копают в игре: сами массивы остаются теми же.</remarks>
public sealed record TerrainGrid(int Side, float Size, float[] Heights, byte[] Weights, int Version = 0)
{
    public float Step => Size / (Side - 1);

    /// <summary>Высоты за краем: их знает соседняя земля. Без неё свет на стыке двух земель ломался бы.</summary>
    public Func<int, int, float?>? Outside { get; set; }

    public float At(int x, int z) => ((uint)x >= (uint)Side || (uint)z >= (uint)Side) && Outside?.Invoke(x, z) is { } there ? there : Heights[Math.Clamp(z, 0, Side - 1) * Side + Math.Clamp(x, 0, Side - 1)];
}

/// <summary>Квадрат земли 64×64 клетки. Вершины одни, а подробность — это какую часть общего списка треугольников рисовать.</summary>
public sealed class TerrainChunk(int left, int top) : IDisposable
{
    public const int Cells = 64, Levels = 6;
    private const int Row = Cells + 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex { public Vector3 Position, Normal; public Color Low, High; }      // доли слоёв 1–4 и 5–8

    private static readonly VertexDeclaration Layout = new(
        VertexElement.Position<Vector3>(), VertexElement.Normal<Vector3>(), VertexElement.Color<Color>(0), VertexElement.Color<Color>(1));
    private static readonly (int Start, int Count)[] Ranges = new (int, int)[Levels];
    private static readonly ushort[] Triangles = AllTriangles();

    /// <summary>Какие точки земли в этом куске; соседние тоже: от них зависит свет на границе.</summary>
    public LandArea Area => new(left - 1, top - 1, left + Cells + 1, top + Cells + 1);

    private readonly Vertex[] vertices = new Vertex[Row * Row + 4 * Row];
    private readonly float[] errors = new float[Levels];
    private Buffer? buffer;

    public Mesh? Mesh { get; private set; }

    public static Buffer Indices(GraphicsDevice device) => Buffer.Index.New(device, Triangles);

    /// <summary>Считает процессор; куски независимы, поэтому их считают на всех ядрах сразу.</summary>
    public void Build(TerrainGrid grid)
    {
        float step = grid.Step, half = grid.Size / 2;
        for (int z = 0; z < Row; z++)
        for (int x = 0; x < Row; x++)
        {
            int gx = left + x, gz = top + z;
            vertices[z * Row + x] = new Vertex
            {
                Position = new Vector3(gx * step - half, grid.At(gx, gz), gz * step - half),
                Normal = Vector3.Normalize(new Vector3(grid.At(gx - 1, gz) - grid.At(gx + 1, gz), 2 * step, grid.At(gx, gz - 1) - grid.At(gx, gz + 1))),
                Low = Part(grid.Weights, gz * grid.Side + gx, 0),
                High = Part(grid.Weights, gz * grid.Side + gx, TerrainData.PerField),
            };
        }
        for (int level = 1; level < Levels; level++)
            errors[level] = Math.Max(errors[level - 1], Error(1 << level));
        float skirt = errors[^1] + step;
        for (int edge = 0; edge < 4; edge++)
        for (int i = 0; i < Row; i++)
        {
            var v = vertices[Edge(edge, i)];
            v.Position.Y -= skirt;
            vertices[Row * Row + edge * Row + i] = v;
        }
    }

    private static Color Part(byte[] w, int point, int from)
    {
        int at = point * TerrainData.Layers + from;
        return new Color(w[at], w[at + 1], w[at + 2], w[at + 3]);
    }

    /// <summary>На сколько метров упрощённая земля расходится с настоящей.</summary>
    private float Error(int stride)
    {
        float worst = 0;
        for (int z = 0; z < Row; z++)
        for (int x = 0; x < Row; x++)
        {
            int x0 = Math.Min(x / stride * stride, Cells - stride), z0 = Math.Min(z / stride * stride, Cells - stride);
            float fx = (float)(x - x0) / stride, fz = (float)(z - z0) / stride;
            float H(int ax, int az) => vertices[az * Row + ax].Position.Y;
            float a = H(x0, z0), b = H(x0 + stride, z0), d = H(x0, z0 + stride), e = H(x0 + stride, z0 + stride);
            float flat = fx + fz <= 1 ? a + (b - a) * fx + (d - a) * fz : e + (d - e) * (1 - fx) + (b - e) * (1 - fz);
            worst = Math.Max(worst, MathF.Abs(H(x, z) - flat));
        }
        return worst;
    }

    /// <summary>Землю копнули в игре: та же сетка, новые вершины.</summary>
    public void Refresh(GraphicsDevice device)
    {
        if (Mesh is null) return;
        var old = buffer;
        buffer = Buffer.Vertex.New(device, vertices);
        Mesh.Draw.VertexBuffers[0] = new VertexBufferBinding(buffer, Layout, vertices.Length);
        var box = Box();
        (Mesh.BoundingBox, Mesh.BoundingSphere) = (box, BoundingSphere.FromBox(box));
        old?.Dispose();
    }

    private BoundingBox Box()
    {
        var box = BoundingBox.Empty;
        foreach (var v in vertices)
        {
            box.Minimum = Vector3.Min(box.Minimum, v.Position);
            box.Maximum = Vector3.Max(box.Maximum, v.Position);
        }
        return box;
    }

    public void Upload(GraphicsDevice device, Buffer indices)
    {
        buffer?.Dispose();
        buffer = Buffer.Vertex.New(device, vertices);
        var box = Box();
        Mesh = new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers = [new VertexBufferBinding(buffer, Layout, vertices.Length)],
                IndexBuffer = new IndexBufferBinding(indices, false, Triangles.Length),
                StartLocation = Ranges[0].Start, DrawCount = Ranges[0].Count,
            },
            BoundingBox = box, BoundingSphere = BoundingSphere.FromBox(box),
        };
    }

    /// <summary>eye — где камера относительно земли, pixels — сколько точек экрана занимает метр на расстоянии метра.</summary>
    public void Choose(Vector3 eye, float pixels, float step)
    {
        if (Mesh is null) return;
        var near = Vector3.Clamp(eye, Mesh.BoundingBox.Minimum, Mesh.BoundingBox.Maximum);
        float scale = pixels / Math.Max(.1f, (eye - near).Length());
        int level = Levels - 1;
        // ошибка формы незаметна, а краска и свет не расплываются
        while (level > 0 && (errors[level] * scale > 1.5f || step * (1 << level) * scale > 14f)) level--;
        (Mesh.Draw.StartLocation, Mesh.Draw.DrawCount) = Ranges[level];
    }

    public void Dispose() => buffer?.Dispose();

    private static int Edge(int edge, int i) => edge switch { 0 => i, 1 => Cells * Row + i, 2 => i * Row, _ => i * Row + Cells };

    /// <summary>Треугольники всех уровней подряд. По краям — юбка вниз: она закрывает щели между соседями разной подробности.</summary>
    private static ushort[] AllTriangles()
    {
        var all = new List<ushort>();
        void Add(params ReadOnlySpan<int> points) { foreach (int p in points) all.Add((ushort)p); }
        for (int level = 0; level < Levels; level++)
        {
            int start = all.Count, s = 1 << level;
            for (int z = 0; z < Cells; z += s)
            for (int x = 0; x < Cells; x += s)
            {
                int a = z * Row + x, b = a + s, d = a + s * Row, e = d + s;
                Add(a, b, d, b, e, d);
            }
            for (int edge = 0; edge < 4; edge++)
            for (int i = 0; i < Cells; i += s)
            {
                int a = Edge(edge, i), b = Edge(edge, i + s), c = Row * Row + edge * Row + i, d = c + s;
                Add(a, b, c, b, d, c, a, c, b, b, c, d);        // видно с обеих сторон
            }
            Ranges[level] = (start, all.Count - start);
        }
        return [.. all];
    }
}

using PG.Rendering.Assets;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views;

/// <summary>
/// Сетки одного пучка травы — два уровня подробности (LOD), как LOD Group в Unity:
/// <list type="bullet">
/// <item>ближний — 5 изогнутых травинок веером, 30 треугольников;</item>
/// <item>дальний — 2 скрещённые травинки по одному треугольнику, 4 треугольника. Издали изгибов не видно,
/// а треугольников в 7 раз меньше — их и рисует видеокарта сотнями тысяч.</item>
/// </list>
/// Высота пучка 1, толщина травинки 1: настоящие размеры каждого пучка знает шейдер (PgGrass, TransformationSkinning).
/// </summary>
internal static class GrassMeshes
{
    private const int NearBlades = 5;

    /// <summary>Ближний пучок: (сетка, сколько индексов рисовать).</summary>
    public static (Mesh Mesh, int Indices) Near(GraphicsDevice device)
    {
        var vertices = new List<VertexPositionNormalTexture>();
        var indices = new List<int>();
        for (int n = 0; n < NearBlades; n++)
        {
            float angle = n * 2.4f;
            float tall = 1 - n * .11f;
            var (sin, cos) = MathF.SinCos(angle);
            Vector3 side = new(cos, 0, sin);
            Vector3 root = new Vector3(-sin, 0, cos) * (n == 0 ? 0 : 1.6f + n * .35f);
            int first = vertices.Count;
            Add(vertices, root - side * .5f, 0);
            Add(vertices, root + side * .5f, 0);
            Add(vertices, root * 1.3f - side * .4f + Vector3.UnitY * tall * .5f, tall * .5f);
            Add(vertices, root * 1.3f + side * .4f + Vector3.UnitY * tall * .5f, tall * .5f);
            Add(vertices, root * 2f + Vector3.UnitY * tall, tall);
            // вторая сторона — отдельные треугольники: на обороте Stride переворачивает свет, и травинка темнеет
            foreach (int i in (ReadOnlySpan<int>)[0, 2, 1, 1, 2, 3, 2, 4, 3, 0, 1, 2, 1, 3, 2, 2, 3, 4])
                indices.Add(first + i);
        }
        return Build(device, vertices, indices);
    }

    /// <summary>Дальний пучок: две травинки крест-накрест, каждая — треугольник с двух сторон, пошире ближней.</summary>
    public static (Mesh Mesh, int Indices) Far(GraphicsDevice device)
    {
        var vertices = new List<VertexPositionNormalTexture>();
        var indices = new List<int>();
        for (int n = 0; n < 2; n++)
        {
            var (sin, cos) = MathF.SinCos(n * MathF.PI / 2 + .4f);
            Vector3 side = new(cos, 0, sin);
            int first = vertices.Count;
            Add(vertices, -side * 1.6f, 0);
            Add(vertices, side * 1.6f, 0);
            Add(vertices, Vector3.UnitY, 1);
            foreach (int i in (ReadOnlySpan<int>)[0, 2, 1, 0, 1, 2])
                indices.Add(first + i);
        }
        return Build(device, vertices, indices);
    }

    /// <summary>Вершина травинки: up — доля высоты (0 у корня, 1 у кончика), по ней берётся цвет из градиента.</summary>
    private static void Add(List<VertexPositionNormalTexture> vertices, Vector3 at, float up) =>
        vertices.Add(new(at, Vector3.UnitY, new Vector2(.5f, 1 - up)));

    private static (Mesh, int) Build(GraphicsDevice device, List<VertexPositionNormalTexture> vertices, List<int> indices)
    {
        var skin = new SkinVertex[vertices.Count];
        var vertexBuffer = Buffer.Vertex.New(device, vertices.ToArray());
        var skinBuffer = Buffer.Vertex.New(device, skin);
        var mesh = new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers =
                [
                    new(vertexBuffer, VertexPositionNormalTexture.Layout, vertices.Count),
                    new(skinBuffer, SkinVertex.Layout, skin.Length),
                ],
                IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, indices.ToArray()), true, indices.Count),
                DrawCount = 0,      // сколько рисовать, скажет видеокарта
            },
        };
        ModelLoader.UseSkin(mesh);
        return (mesh, indices.Count);
    }
}

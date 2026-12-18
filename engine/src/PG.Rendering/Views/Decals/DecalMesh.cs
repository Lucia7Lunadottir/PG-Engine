using System.Runtime.InteropServices;
using PG.Core.Meshes;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Stride.Rendering;
using Buffer = Stride.Graphics.Buffer;

namespace PG.Rendering.Views.Decals;

/// <summary>
/// Вырезанная декаль — в простую сетку Stride, без скелета: она одна и неподвижна, пачка ей не нужна. С касательной —
/// чтобы у материала декали работала карта нормалей (касательная — вдоль X картинки).
/// </summary>
internal static class DecalMesh
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Corner
    {
        public Vector3 Place;
        public Vector3 Normal;
        public Vector4 Tangent;
        public Vector2 Uv;

        public static readonly VertexDeclaration Layout = new(VertexElement.Position<Vector3>(), VertexElement.Normal<Vector3>(),
            VertexElement.Tangent<Vector4>(), VertexElement.TextureCoordinate<Vector2>());
    }

    /// <summary>across — направление X картинки в мире.</summary>
    public static Mesh Build(GraphicsDevice device, RuntimeMesh cut, System.Numerics.Vector3 across)
    {
        var corners = new Corner[cut.Positions.Length];
        for (int i = 0; i < corners.Length; i++)
        {
            var normal = cut.Normals[i];
            var tangent = System.Numerics.Vector3.Normalize(across - normal * System.Numerics.Vector3.Dot(across, normal));
            corners[i] = new Corner
            {
                Place = new Vector3(cut.Positions[i].X, cut.Positions[i].Y, cut.Positions[i].Z),
                Normal = new Vector3(normal.X, normal.Y, normal.Z),
                Tangent = new Vector4(tangent.X, tangent.Y, tangent.Z, 1),
                Uv = new Vector2(cut.Uvs[i].X, cut.Uvs[i].Y),
            };
        }
        var box = new BoundingBox(new Vector3(cut.Min.X, cut.Min.Y, cut.Min.Z), new Vector3(cut.Max.X, cut.Max.Y, cut.Max.Z));
        return new Mesh
        {
            Draw = new MeshDraw
            {
                PrimitiveType = PrimitiveType.TriangleList,
                VertexBuffers = [new VertexBufferBinding(Buffer.Vertex.New(device, corners), Corner.Layout, corners.Length)],
                IndexBuffer = new IndexBufferBinding(Buffer.Index.New(device, cut.Indices), true, cut.Indices.Length),
                DrawCount = cut.Indices.Length,
            },
            BoundingBox = box,
            BoundingSphere = BoundingSphere.FromBox(box),
        };
    }

    /// <summary>Вернуть видеопамять.</summary>
    public static void Free(Mesh mesh)
    {
        foreach (var stream in mesh.Draw.VertexBuffers) stream.Buffer.Dispose();
        mesh.Draw.IndexBuffer.Buffer.Dispose();
    }
}

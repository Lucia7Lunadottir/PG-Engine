using System.Numerics;
using System.Runtime.InteropServices;
using SharpGLTF.Schema2;
using Stride.Core.Mathematics;
using Stride.Graphics;
using Matrix4x4 = System.Numerics.Matrix4x4;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

namespace PG.Rendering.Assets;

/// <summary>За какими четырьмя костями и насколько сильно идёт вершина.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SkinVertex
{
    public ushort Bone0, Bone1, Bone2, Bone3;
    public Vector4 Weights;

    public static readonly VertexDeclaration Layout = new(
        new VertexElement("BLENDINDICES", 0, PixelFormat.R16G16B16A16_UInt, 0),
        new VertexElement("BLENDWEIGHT", 0, PixelFormat.R32G32B32A32_Float, 8));
}

/// <summary>Вершины и треугольники одной детали модели, ещё не в видеокарте.</summary>
public sealed class MeshShape
{
    private MeshShape(VertexPositionNormalTexture[] vertices, int[] indices, SkinVertex[]? skin) => (Vertices, Indices, Skin) = (vertices, indices, skin);

    public VertexPositionNormalTexture[] Vertices { get; }

    /// <summary>Та же форма на одной кости (весь вес — ей): так готовые формы (куб, шар) идут тем же путём, что модели, — и мех на них растёт.</summary>
    public MeshShape OnOneBone()
    {
        var bones = new SkinVertex[Vertices.Length];
        Array.Fill(bones, new SkinVertex { Weights = new System.Numerics.Vector4(1, 0, 0, 0) });
        return new MeshShape(Vertices, Indices, bones);
    }
    public int[] Indices { get; }
    public SkinVertex[]? Skin { get; }

    /// <summary>Мимика: название -> сдвиги вершин.</summary>
    public Dictionary<string, (Vector3 Position, Vector3 Normal)[]> Shapes { get; } = [];

    /// <summary>Готовая форма: куб, капсула. Кость у неё одна — она сама.</summary>
    public static MeshShape Of(VertexPositionNormalTexture[] vertices, int[] indices)
    {
        var skin = new SkinVertex[vertices.Length];
        Array.Fill(skin, new SkinVertex { Weights = Vector4.UnitX });
        return new MeshShape(vertices, indices, skin);
    }

    /// <summary>null, если в детали нет треугольников.</summary>
    public static MeshShape? Read(MeshPrimitive primitive, SharpGLTF.Schema2.Node node, RigReader? rig, Matrix4x4 adjust)
    {
        var positions = primitive.GetVertexAccessor("POSITION")?.AsVector3Array();
        var triangles = primitive.GetTriangleIndices().ToArray();
        if (positions is null || triangles.Length == 0) return null;
        // подвижную модель ставит на место скелет
        var world = rig is null ? node.WorldMatrix * adjust : Matrix4x4.Identity;
        bool mirrored = node.Skin is null && node.WorldMatrix.GetDeterminant() < 0;
        var result = new MeshShape(ReadVertices(primitive, positions, world), ReadTriangles(triangles, mirrored),
                                   rig is null ? null : ReadSkin(primitive, positions.Count, rig.BonesOf(node)));
        result.ReadShapes(primitive, node.Mesh);
        return result;
    }

    private void ReadShapes(MeshPrimitive primitive, SharpGLTF.Schema2.Mesh mesh)
    {
        for (int n = 0; n < primitive.MorphTargetsCount; n++)
        {
            var target = primitive.GetMorphTargetAccessors(n);
            if (!target.TryGetValue("POSITION", out var accessor)) continue;
            var positions = accessor.AsVector3Array();
            var normals = target.TryGetValue("NORMAL", out var other) ? other.AsVector3Array() : null;
            Shapes[NameOf(mesh, n)] = Enumerable.Range(0, positions.Count).Select(i => (positions[i], normals is null ? Vector3.Zero : normals[i])).ToArray();
        }
    }

    /// <summary>Blender кладёт названия в extras.targetNames.</summary>
    public static string NameOf(SharpGLTF.Schema2.Mesh mesh, int number) =>
        mesh.Extras is System.Text.Json.Nodes.JsonObject extras && extras["targetNames"] is System.Text.Json.Nodes.JsonArray names && number < names.Count
            ? names[number]?.ToString() ?? $"Shape {number + 1}" : $"Shape {number + 1}";

    /// <summary>Расширить коробку так, чтобы деталь в исходной позе в неё влезла.</summary>
    public void Measure(Matrix4x4[]? pose, ref Vector3 min, ref Vector3 max)
    {
        foreach (var p in Placed(pose))
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
    }

    /// <summary>Вершины в этой позе.</summary>
    public IEnumerable<Vector3> Placed(Matrix4x4[]? pose)
    {
        for (int i = 0; i < Vertices.Length; i++) yield return PlacedAt(i, pose);
    }

    /// <summary>Одна вершина в этой позе: частицам с двигающейся модели нужны только вершины выбранного треугольника.</summary>
    public Vector3 PlacedAt(int i, Matrix4x4[]? pose)
    {
        var v = Vertices[i].Position;
        var p = new Vector3(v.X, v.Y, v.Z);
        if (pose is null || Skin is null || pose.Length == 0) return p;
        var s = Skin[i];
        return Vector3.Transform(p, pose[s.Bone0]) * s.Weights.X + Vector3.Transform(p, pose[s.Bone1]) * s.Weights.Y
             + Vector3.Transform(p, pose[s.Bone2]) * s.Weights.Z + Vector3.Transform(p, pose[s.Bone3]) * s.Weights.W;
    }

    /// <summary>Нормаль вершины в этой позе (повёрнутая костями так же, как вершина).</summary>
    public Vector3 NormalAt(int i, Matrix4x4[]? pose)
    {
        var v = Vertices[i].Normal;
        var n = new Vector3(v.X, v.Y, v.Z);
        if (pose is null || Skin is null || pose.Length == 0) return n;
        var s = Skin[i];
        return Vector3.TransformNormal(n, pose[s.Bone0]) * s.Weights.X + Vector3.TransformNormal(n, pose[s.Bone1]) * s.Weights.Y
             + Vector3.TransformNormal(n, pose[s.Bone2]) * s.Weights.Z + Vector3.TransformNormal(n, pose[s.Bone3]) * s.Weights.W;
    }

    private static VertexPositionNormalTexture[] ReadVertices(MeshPrimitive primitive, IList<Vector3> positions, Matrix4x4 world)
    {
        var normals = primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
        var uvs = primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
        Matrix4x4.Invert(world, out var inverse);
        var turn = Matrix4x4.Transpose(inverse);
        var result = new VertexPositionNormalTexture[positions.Count];
        for (int i = 0; i < result.Length; i++)
        {
            var p = Vector3.Transform(positions[i], world);
            var n = normals is null ? Vector3.UnitY : Vector3.Normalize(Vector3.TransformNormal(normals[i], turn));
            var uv = uvs is null ? Vector2.Zero : uvs[i];
            result[i] = new VertexPositionNormalTexture(new(p.X, p.Y, p.Z), new(n.X, n.Y, n.Z), new(uv.X, uv.Y));
        }
        return result;
    }

    /// <summary>В glTF лицевая сторона против часовой стрелки, в Stride — по часовой; зеркальный размер переворачивает ещё раз.</summary>
    private static int[] ReadTriangles((int A, int B, int C)[] triangles, bool mirrored)
    {
        var result = new int[triangles.Length * 3];
        for (int i = 0; i < triangles.Length; i++)
        {
            var (a, b, c) = triangles[i];
            result[i * 3] = a;
            result[i * 3 + 1] = mirrored ? b : c;
            result[i * 3 + 2] = mirrored ? c : b;
        }
        return result;
    }

    private static SkinVertex[] ReadSkin(MeshPrimitive primitive, int count, int[] bones)
    {
        var joints = primitive.GetVertexAccessor("JOINTS_0")?.AsVector4Array();
        var weights = primitive.GetVertexAccessor("WEIGHTS_0")?.AsVector4Array();
        var result = new SkinVertex[count];
        ushort Bone(float joint) => (ushort)bones[Math.Clamp((int)joint, 0, bones.Length - 1)];
        for (int i = 0; i < count; i++)
        {
            var w = joints is null || weights is null ? Vector4.Zero : weights[i];
            float sum = w.X + w.Y + w.Z + w.W;
            var j = joints is null ? Vector4.Zero : joints[i];
            // самая сильная кость — первой: вдали считается только она
            Span<(float Weight, float Joint)> four = [(w.X, j.X), (w.Y, j.Y), (w.Z, j.Z), (w.W, j.W)];
            if (sum > 1e-5f) four.Sort(static (a, b) => b.Weight.CompareTo(a.Weight));
            else (sum, four[0].Weight) = (1, 1);
            result[i] = new SkinVertex
            {
                Bone0 = Bone(four[0].Joint),
                Bone1 = Bone(four[1].Joint),
                Bone2 = Bone(four[2].Joint),
                Bone3 = Bone(four[3].Joint),
                Weights = new Vector4(four[0].Weight, four[1].Weight, four[2].Weight, four[3].Weight) / sum,
            };
        }
        return result;
    }
}

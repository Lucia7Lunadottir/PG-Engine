using PG.Emitters;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using N = System.Numerics;

namespace PG.Rendering.Views;

/// <summary>
/// Частицы рождаются на поверхности модели (её 12.12: «частицам нельзя Mesh как Shape, особенно динамический»).
/// Треугольник выбирается по площади (в позе покоя), его вершины ставятся в позу сейчас: у двигающейся модели — по костям,
/// той же позой, что видит видеокарта (PoseBank.Current). Вершины всей модели при этом не считаются — только три.
/// </summary>
public sealed class MeshEmitSurface : IEmitSurface
{
    private readonly IReadOnlyList<MeshShape> pieces;
    private readonly (int Piece, int A, int B, int C)[] triangles;
    private readonly float[] reach;            // площадь всех треугольников до этого включительно
    private readonly Func<SkinPose?> pose;
    private N.Matrix4x4[] bones = [];
    private (N.Vector4, N.Vector4) shown = (new(float.NaN), default);

    /// <summary>pose — поза объекта сейчас; null — модель стоит (из файла или без костей).</summary>
    public MeshEmitSurface(IReadOnlyList<MeshShape> pieces, Func<SkinPose?> pose)
    {
        (this.pieces, this.pose) = (pieces, pose);
        var found = new List<(int, int, int, int)>();
        var areas = new List<float>();
        float sum = 0;
        for (int p = 0; p < pieces.Count; p++)
        {
            var rest = pieces[p].Placed(null).ToArray();
            var ids = pieces[p].Indices;
            for (int i = 0; i + 2 < ids.Length; i += 3)
            {
                float area = N.Vector3.Cross(rest[ids[i + 1]] - rest[ids[i]], rest[ids[i + 2]] - rest[ids[i]]).Length() / 2;
                if (area <= 1e-9f) continue;
                found.Add((p, ids[i], ids[i + 1], ids[i + 2]));
                areas.Add(sum += area);
            }
        }
        (triangles, reach) = (found.ToArray(), areas.ToArray());
    }

    public (N.Vector3 Place, N.Vector3 Normal)? Sample(Random random)
    {
        if (triangles.Length == 0) return null;
        var now = Pose();
        int t = Array.BinarySearch(reach, random.NextSingle() * reach[^1]);
        var (piece, a, b, c) = triangles[t < 0 ? Math.Min(~t, triangles.Length - 1) : t];
        var shape = pieces[piece];
        var (pa, pb, pc) = (shape.PlacedAt(a, now), shape.PlacedAt(b, now), shape.PlacedAt(c, now));
        float u = random.NextSingle(), v = random.NextSingle();
        if (u + v > 1) (u, v) = (1 - u, 1 - v);                       // точка внутри треугольника, равномерно
        // нормаль — из вершин модели, а не по обходу треугольника: у разных файлов он в разную сторону, и частицы летели внутрь
        var (na, nb, nc) = (shape.NormalAt(a, now), shape.NormalAt(b, now), shape.NormalAt(c, now));
        var normal = na + (nb - na) * u + (nc - na) * v;
        return (pa + (pb - pa) * u + (pc - pa) * v, normal.LengthSquared() > 1e-12f ? N.Vector3.Normalize(normal) : N.Vector3.UnitY);
    }

    /// <summary>Кости сейчас; считаются заново, только если поза сменилась (кадр рождает много частиц).</summary>
    private N.Matrix4x4[]? Pose()
    {
        if (pose() is not { } skin) return null;
        if (bones.Length != skin.Bank.Bones) bones = new N.Matrix4x4[skin.Bank.Bones];
        var key = (skin.Frames, skin.FrameWeights);
        if (key != shown || skin.Frames.X < 0)
        {
            skin.Bank.Current(skin, bones);
            shown = key;
        }
        return bones;
    }
}

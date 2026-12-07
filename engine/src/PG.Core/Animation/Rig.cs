using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Узел модели. Joint — настоящая кость, а не папка вроде Armature.</summary>
public sealed record RigNode(string Name, int Parent, Vector3 Position, Quaternion Rotation, Vector3 Scale, bool Joint);

/// <summary>Кость, за которой идут вершины. Bind переводит вершину в координаты кости.</summary>
public readonly record struct RigBone(int Node, Matrix4x4 Bind);

/// <summary>Скелет. Узлы идут так, что родитель всегда раньше ребёнка.</summary>
public sealed class Rig(IReadOnlyList<RigNode> nodes, IReadOnlyList<RigBone> bones, Matrix4x4 adjust)
{
    // так Blender поворачивает скелет, сохраняя FBX
    private static readonly Quaternion BlenderUp = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);

    private struct Local { public Vector3 Position; public Quaternion Rotation; public Vector3 Scale; }

    private sealed record Bound(int Node, ClipTrack Track, Quaternion[]? Rotations);

    public int BoneCount => bones.Count;

    /// <summary>Исходная поза: матрица каждой кости.</summary>
    public Matrix4x4[] Rest()
    {
        var result = new Matrix4x4[bones.Count];
        Solve(RestLocals(), result);
        return result;
    }

    /// <summary>Все кадры клипа подряд, в каждом — матрицы всех костей.</summary>
    public Matrix4x4[] Bake(Clip clip)
    {
        var bound = Bind(clip);
        var result = new Matrix4x4[clip.Frames * bones.Count];
        for (int frame = 0; frame < clip.Frames; frame++) Pose(bound, frame, result.AsSpan(frame * bones.Count, bones.Count));
        return result;
    }

    /// <summary>Один кадр клипа.</summary>
    public Matrix4x4[] Bake(Clip clip, int frame)
    {
        var result = new Matrix4x4[bones.Count];
        Pose(Bind(clip), Math.Clamp(frame, 0, clip.Frames - 1), result);
        return result;
    }

    /// <summary>Названия костей, от корня к концам.</summary>
    public IEnumerable<string> Joints => nodes.Where(n => n.Joint).Select(n => n.Name);

    private void Pose(List<Bound> bound, int frame, Span<Matrix4x4> result)
    {
        var locals = RestLocals();
        foreach (var (node, track, rotations) in bound)
        {
            if (rotations is not null) locals[node].Rotation = rotations[frame];
            if (track.Turns is { } turns) locals[node].Rotation *= turns[frame];
            if (track.Positions is { } p) locals[node].Position = p[frame];
            if (track.Scales is { } s) locals[node].Scale = s[frame];
        }
        Solve(locals, result);
    }

    /// <summary>Сколько дорожек клипа нашли себе кость.</summary>
    public int Matches(Clip clip) => Bind(clip).Count;

    private Local[] RestLocals() =>
        nodes.Select(n => new Local { Position = n.Position, Rotation = n.Rotation, Scale = n.Scale }).ToArray();

    private void Solve(Local[] locals, Span<Matrix4x4> result)
    {
        var world = new Matrix4x4[nodes.Count];
        for (int i = 0; i < world.Length; i++)
        {
            var local = Matrix4x4.CreateScale(locals[i].Scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(locals[i].Rotation))
                      * Matrix4x4.CreateTranslation(locals[i].Position);
            world[i] = local * (nodes[i].Parent < 0 ? adjust : world[nodes[i].Parent]);
        }
        for (int i = 0; i < bones.Count; i++) result[i] = bones[i].Bind * world[bones[i].Node];
    }

    private List<Bound> Bind(Clip clip)
    {
        var result = new List<Bound>();
        var byPath = clip.Tracks.Where(t => t.Rotations is not null).GroupBy(t => t.Path).ToDictionary(g => g.Key, g => g.First().Rotations!);
        foreach (var track in clip.Tracks)
        {
            var (parentPath, name) = Split(track.Path);
            int node = Find(name);
            if (node < 0) continue;
            if (!clip.FromUnity) result.Add(new Bound(node, track, track.Rotations));
            else if (!nodes[node].Joint) result.Add(new Bound(node, track, null));      // поворот «папки» достанется корневым костям
            else result.Add(new Bound(node, track with { Positions = null, Scales = null }, Unity(node, track.Rotations, parentPath, byPath)));
        }
        return result;
    }

    /// <summary>
    /// В Unity корневая кость лежит в повёрнутой папке Armature, а в glTF этот поворот уже внутри кости.
    /// </summary>
    private Quaternion[]? Unity(int node, Quaternion[]? rotations, string parentPath, Dictionary<string, Quaternion[]> byPath)
    {
        int holder = Find(Split(parentPath).Name);
        if (rotations is null || parentPath.Length == 0 || (holder >= 0 && nodes[holder].Joint)) return rotations;
        var known = byPath.GetValueOrDefault(parentPath);
        var back = nodes[node].Parent < 0 ? Quaternion.Identity : Quaternion.Inverse(nodes[nodes[node].Parent].Rotation);
        var rest = nodes[node].Rotation;
        var fallback = Near(back * BlenderUp * rotations[0], rest) > Near(back * rotations[0], rest) ? BlenderUp : Quaternion.Identity;
        return rotations.Select((q, i) => back * (known is null ? fallback : known[i]) * q).ToArray();
    }

    private static float Near(Quaternion a, Quaternion b) => MathF.Abs(Quaternion.Dot(a, b));

    /// <summary>Кость с этим именем; если так зовут и деталь модели, главнее кость.</summary>
    private int Find(string name)
    {
        int found = -1;
        for (int i = 0; i < nodes.Count; i++)
            if (nodes[i].Name == name)
            {
                if (nodes[i].Joint) return i;
                if (found < 0) found = i;
            }
        return found;
    }

    private static (string Parent, string Name) Split(string path)
    {
        int cut = path.LastIndexOf('/');
        return cut < 0 ? ("", path) : (path[..cut], path[(cut + 1)..]);
    }
}

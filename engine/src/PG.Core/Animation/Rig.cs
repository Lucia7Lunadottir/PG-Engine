using System.Collections.Concurrent;
using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Узел модели. Joint — настоящая кость, а не папка вроде Armature.</summary>
public sealed record RigNode(string Name, int Parent, Vector3 Position, Quaternion Rotation, Vector3 Scale, bool Joint);

/// <summary>Кость, за которой идут вершины. Bind переводит вершину в координаты кости.</summary>
public readonly record struct RigBone(int Node, Matrix4x4 Bind);

/// <summary>Скелет. Узлы идут так, что родитель всегда раньше ребёнка.</summary>
public sealed partial class Rig(IReadOnlyList<RigNode> nodes, IReadOnlyList<RigBone> bones, Matrix4x4 adjust)
{
    // так Blender поворачивает скелет, сохраняя FBX
    private static readonly Quaternion BlenderUp = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);

    private struct Local { public Vector3 Position; public Quaternion Rotation; public Vector3 Scale; }

    private sealed record Bound(int Node, ClipTrack Track, Quaternion[]? Rotations);

    public int BoneCount => bones.Count;

    public IReadOnlyList<RigNode> Nodes => nodes;

    private RigMap? map;

    /// <summary>Карта цепочек для переноса анимаций; без правок — угаданная по именам.</summary>
    public RigMap Map
    {
        get => map ??= RigMap.Guess(nodes);
        set
        {
            (map, kind) = (value, null);
            bindings.Clear();
        }
    }

    /// <summary>Исходная поза: место, поворот, масштаб каждого узла относительно родителя.</summary>
    public (Vector3 Position, Quaternion Rotation, Vector3 Scale)[] RestPose() => [.. nodes.Select(n => (n.Position, n.Rotation, n.Scale))];

    /// <summary>Поза кадра frame клипа этого же скелета — по именам костей.</summary>
    public (Vector3 Position, Quaternion Rotation, Vector3 Scale)[] PoseOf(Clip clip, int frame) =>
        [.. Locals(Known(clip), Math.Clamp(frame, 0, clip.Frames - 1)).Select(l => (l.Position, l.Rotation, l.Scale))];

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
        var bound = Known(clip);                // из кэша: тот же Bind, что у Matches и MovesBones (17.12)
        var result = new Matrix4x4[clip.Frames * bones.Count];
        for (int frame = 0; frame < clip.Frames; frame++)
            Pose(bound, frame, result.AsSpan(frame * bones.Count, bones.Count));
        return result;
    }

    /// <summary>Один кадр клипа.</summary>
    public Matrix4x4[] Bake(Clip clip, int frame)
    {
        var result = new Matrix4x4[bones.Count];
        Pose(Known(clip), Math.Clamp(frame, 0, clip.Frames - 1), result);     // из кэша: окно «Анимация» зовёт это на каждом шаге прокрутки
        return result;
    }

    // толпу считают несколько ядер сразу
    private readonly ConcurrentDictionary<Clip, List<Bound>> bindings = new(ReferenceEqualityComparer.Instance);

    private List<Bound> Known(Clip clip) => bindings.GetOrAdd(clip, static (c, rig) => rig.Bind(c), this);

    /// <summary>Двигает ли клип хоть одну кость.</summary>
    public bool MovesBones(Clip clip) => Known(clip).Count > 0;

    /// <summary>
    /// Смешать слои прямо по костям: рука машет, пока ноги идут. Слой меняет только те кости, которые есть в его клипах и маске.
    /// </summary>
    public void Mix(IReadOnlyList<MixLayer> layers, Span<Matrix4x4> result, Action<BonePose>? correct = null)
    {
        var locals = RestLocals();
        var turns = new Quaternion[nodes.Count];
        var moves = new Vector3[nodes.Count];
        var turned = new float[nodes.Count];
        var moved = new float[nodes.Count];
        foreach (var layer in layers)
        {
            Array.Clear(turns);
            Array.Clear(moves);
            Array.Clear(turned);
            Array.Clear(moved);
            foreach (var (clip, part, weight) in layer.Clips)
                foreach (var (node, track, rotations) in Known(clip))
                {
                    if (layer.Mask is not null && !layer.Mask.Contains(nodes[node].Name)) continue;
                    float at = part * (clip.Frames - 1);
                    int low = Math.Clamp((int)at, 0, clip.Frames - 1), high = Math.Min(low + 1, clip.Frames - 1);
                    if (rotations is not null || track.Turns is not null)
                    {
                        var q = rotations is not null ? Quaternion.Slerp(rotations[low], rotations[high], at - low) : nodes[node].Rotation;
                        if (track.Turns is { } turn) q *= Quaternion.Slerp(turn[low], turn[high], at - low);
                        if (Quaternion.Dot(q, locals[node].Rotation) < 0) q = -q;       // один и тот же поворот бывает записан двумя способами
                        turns[node] += q * weight;
                        turned[node] += weight;
                    }
                    if (track.Positions is not null || track.Moves is not null)
                    {
                        var place = track.Positions is { } p ? Vector3.Lerp(p[low], p[high], at - low) : nodes[node].Position;
                        if (track.Moves is { } m) place += Vector3.Lerp(m[low], m[high], at - low);
                        moves[node] += place * weight;
                        moved[node] += weight;
                    }
                }
            for (int i = 0; i < locals.Length; i++)
            {
                if (turned[i] > 1e-4f)
                    locals[i].Rotation = Quaternion.Slerp(locals[i].Rotation, Quaternion.Normalize(turns[i]), Math.Min(1, turned[i]) * layer.Weight);
                if (moved[i] > 1e-4f)
                    locals[i].Position = Vector3.Lerp(locals[i].Position, moves[i] / moved[i], Math.Min(1, moved[i]) * layer.Weight);
            }
        }
        Solve(locals, result, correct);
    }

    /// <summary>Названия костей, от корня к концам.</summary>
    public IEnumerable<string> Joints => nodes.Where(n => n.Joint).Select(n => n.Name);

    private void Pose(List<Bound> bound, int frame, Span<Matrix4x4> result) => Solve(Locals(bound, frame), result);

    private Local[] Locals(List<Bound> bound, int frame)
    {
        var locals = RestLocals();
        foreach (var (node, track, rotations) in bound)
        {
            if (rotations is not null) locals[node].Rotation = rotations[frame];
            if (track.Turns is { } turns) locals[node].Rotation *= turns[frame];
            if (track.Positions is { } p) locals[node].Position = p[frame];
            if (track.Scales is { } s) locals[node].Scale = s[frame];
            if (track.Moves is { } m) locals[node].Position += m[frame];
        }
        return locals;
    }

    /// <summary>Сколько дорожек клипа нашли себе кость.</summary>
    public int Matches(Clip clip) => Known(clip).Count;      // из кэша: Bind заново (с переносом со скелета на скелет) стоил 1,9 с при запуске Play её Main (17.12)

    private Local[] RestLocals() =>
        nodes.Select(n => new Local { Position = n.Position, Rotation = n.Rotation, Scale = n.Scale }).ToArray();

    /// <summary>Где каждый узел в пространстве модели (с поправкой модели adjust).</summary>
    private Matrix4x4[] Worlds(Local[] locals)
    {
        var world = new Matrix4x4[nodes.Count];
        for (int i = 0; i < world.Length; i++)
        {
            var local = Matrix4x4.CreateScale(locals[i].Scale) * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(locals[i].Rotation))
                      * Matrix4x4.CreateTranslation(locals[i].Position);
            world[i] = local * (nodes[i].Parent < 0 ? adjust : world[nodes[i].Parent]);
        }
        return world;
    }

    private void Solve(Local[] locals, Span<Matrix4x4> result, Action<BonePose>? correct = null)
    {
        var world = Worlds(locals);
        correct?.Invoke(new BonePose(nodes, FindOrChain, world) { Kind = Kind, Map = Map });
        for (int i = 0; i < bones.Count; i++) result[i] = bones[i].Bind * world[bones[i].Node];
    }

    /// <summary>
    /// У кости — одна запись: поворот из клипа и свои поворот и сдвиг (Turn, Place окна «Анимация») вместе. Были бы две — смесь
    /// слоёв усреднила бы их, и вместо «повернуть ещё на 80°» вышла бы полупоза (её 10.12: «анимировать кости нельзя никак»).
    /// </summary>
    private List<Bound> Bind(Clip clip)
    {
        var raw = BindByName(clip);
        if (clip.Source is { } source && !ReferenceEquals(source, this) && !source.Joints.ToHashSet().SetEquals(Joints))
            foreach (var track in clip.Tracks.Where(t => t.Turns is not null || t.Moves is not null))       // свои правки — по именам этого скелета
                if (Find(Split(track.Path).Name) is var node and >= 0)
                    raw.Add(new Bound(node, new ClipTrack(track.Path) { Turns = track.Turns, Moves = track.Moves }, null));
        return [.. raw.GroupBy(b => b.Node).Select(g => g.Count() == 1 ? g.First() : new Bound(g.Key, g.First().Track with
        {
            Turns = g.Select(b => b.Track.Turns).FirstOrDefault(t => t is not null),
            Moves = g.Select(b => b.Track.Moves).FirstOrDefault(t => t is not null),
            Positions = g.Select(b => b.Track.Positions).FirstOrDefault(t => t is not null),
            Scales = g.Select(b => b.Track.Scales).FirstOrDefault(t => t is not null),
        }, g.Select(b => b.Rotations).FirstOrDefault(r => r is not null)))];
    }

    private List<Bound> BindByName(Clip clip)
    {
        // клип другого скелета: по карте цепочек; тот же скелет из другого файла (имена совпадают) — по именам, как раньше
        if (clip.Source is { } source && !ReferenceEquals(source, this) && !source.Joints.ToHashSet().SetEquals(Joints))
            return [.. Retarget.Bind(source, this, clip).Select(b => new Bound(b.Node, new ClipTrack(nodes[b.Node].Name) { Positions = b.Positions }, b.Rotations))];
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
        if (rotations is null || parentPath.Length == 0 || (holder >= 0 && nodes[holder].Joint))
            return rotations;
        var known = byPath.GetValueOrDefault(parentPath);
        var back = nodes[node].Parent < 0 ? Quaternion.Identity : Quaternion.Inverse(nodes[nodes[node].Parent].Rotation);
        var rest = nodes[node].Rotation;
        var fallback = Near(back * BlenderUp * rotations[0], rest) > Near(back * rotations[0], rest) ? BlenderUp : Quaternion.Identity;
        return rotations.Select((q, i) => back * (known is null ? fallback : known[i]) * q).ToArray();
    }

    private static float Near(Quaternion a, Quaternion b) => MathF.Abs(Quaternion.Dot(a, b));

    /// <summary>
    /// Для IK и предметов в руках: имя кости или цепочки карты («RightArm» — конец правой руки или передней ноги).
    /// Так один и тот же меч держит и пони, и человек, хотя кости у них зовутся по-разному.
    /// </summary>
    public int FindOrChain(string name) => Find(name) is var found and >= 0 ? found
        : name == "Hips" && Map.Of.TryGetValue("Spine", out var spine) ? spine[0]          // «Hips» — начало спины, если такой кости нет
        : Map.Of.TryGetValue(name, out var chain) ? chain[^1] : -1;

    private string? kind;

    /// <summary>Какой это скелет (RigMap.KindOf): угадан по карте цепочек.</summary>
    public string Kind => kind ??= Map.KindOf(nodes);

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

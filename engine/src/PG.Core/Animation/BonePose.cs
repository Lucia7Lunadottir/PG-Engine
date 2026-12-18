using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Поза, которую можно поправить до показа: дотянуть ногу до земли, повернуть голову. Всё — в координатах модели.</summary>
public sealed class BonePose(IReadOnlyList<RigNode> nodes, Func<string, int> find, Matrix4x4[] world)
{
    private const float Straight = .999f;       // нога не вытягивается до конца: иначе колено щёлкало бы

    private readonly bool[] moved = new bool[nodes.Count];

    /// <summary>Какой это скелет (RigMap): пони, человек…</summary>
    public string Kind { get; init; } = RigMap.Generic;

    public Vector3? Place(string bone) => find(bone) is var n && n >= 0 ? world[n].Translation : null;

    /// <summary>Цепочки скелета с её правками (карточка Rig); null — угадать по именам.</summary>
    public RigMap? Map { get; init; }

    /// <summary>Узлы скелета: родитель всегда раньше ребёнка.</summary>
    public IReadOnlyList<RigNode> Nodes => nodes;

    /// <summary>Поставить кость точно сюда (в координатах модели); висящие на ней едут вместе с ней.</summary>
    public void Set(int n, in Matrix4x4 place)
    {
        if (n >= 0 && n < world.Length && Matrix4x4.Invert(world[n], out var back)) Apply(n, back * place);
    }

    /// <summary>Номер кости; меньше нуля — такой нет.</summary>
    public int Find(string bone) => find(bone);

    public Vector3 At(int bone) => world[bone].Translation;

    public Matrix4x4 PlaceOf(int bone) => world[bone];

    public int ParentOf(int bone) => nodes[bone].Parent;

    public IEnumerable<int> Children(int bone)
    {
        for (int i = bone + 1; i < nodes.Count; i++)
            if (nodes[i].Parent == bone && nodes[i].Joint) yield return i;
    }

    /// <summary>Сдвинуть кость вместе со всеми, кто на ней висит.</summary>
    public void Move(string bone, Vector3 way)
    {
        int n = find(bone);
        if (n >= 0) Apply(n, Matrix4x4.CreateTranslation(way));
    }

    /// <summary>Дотянуться костью до точки, сгибая две кости над ней. Сама она смотрит куда смотрела.</summary>
    /// <remarks>hint — куда смотрит колено или локоть; null — как в анимации.</remarks>
    public void Reach(string bone, Vector3 target, float weight, Vector3? hint = null)
    {
        int end = find(bone), middle = end < 0 ? -1 : nodes[end].Parent, root = middle < 0 ? -1 : nodes[middle].Parent;
        if (root < 0 || weight <= 0) return;
        Vector3 a = world[root].Translation, b = world[middle].Translation, c = world[end].Translation;
        target = Vector3.Lerp(c, target, Math.Min(1, weight));
        float upper = (b - a).Length(), lower = (c - b).Length();
        if (upper < 1e-5f || lower < 1e-5f) return;
        float far = Math.Clamp((target - a).Length(), MathF.Abs(upper - lower) + 1e-4f, (upper + lower) * Straight);
        float wanted = MathF.Acos(Math.Clamp((upper * upper + lower * lower - far * far) / (2 * upper * lower), -1, 1));
        Vector3 up = Vector3.Normalize(a - b), down = Vector3.Normalize(c - b), axis = Vector3.Cross(up, down);
        if (axis.Length() < 1e-3f) axis = Vector3.Cross(up, MathF.Abs(up.X) < .9f ? Vector3.UnitX : Vector3.UnitZ);       // совсем прямая: куда сгибать, не видно
        var bend = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), wanted - MathF.Acos(Math.Clamp(Vector3.Dot(up, down), -1, 1)));
        Turn(middle, bend);
        var aim = Rotations.Between(world[end].Translation - a, target - a);
        Turn(root, aim);
        var swing = hint is { } at ? Swing(root, middle, end, at, Math.Min(1, weight)) : Quaternion.Identity;
        Turn(end, Quaternion.Conjugate(swing * aim * bend));
    }

    /// <summary>Провернуть конечность вокруг линии от корня до конца, чтобы сустав посередине смотрел на hint.</summary>
    private Quaternion Swing(int root, int middle, int end, Vector3 hint, float weight)
    {
        Vector3 a = world[root].Translation, axis = world[end].Translation - a;
        if (axis.LengthSquared() < 1e-10f) return Quaternion.Identity;
        axis = Vector3.Normalize(axis);
        Vector3 now = Side(world[middle].Translation - a), wanted = Side(hint - a);
        if (now.LengthSquared() < 1e-8f || wanted.LengthSquared() < 1e-8f) return Quaternion.Identity;
        var turn = Quaternion.CreateFromAxisAngle(axis, MathF.Atan2(Vector3.Dot(Vector3.Cross(now, wanted), axis), Vector3.Dot(now, wanted)) * weight);
        Turn(root, turn);
        return turn;

        Vector3 Side(Vector3 v) => v - axis * Vector3.Dot(v, axis);
    }

    /// <summary>Дотянуться длинной цепочкой костей — шеей, хвостом, щупальцем: гнутся все кости от root до tip (способ FABRIK).</summary>
    public void ReachChain(string root, string tip, Vector3 target, float weight)
    {
        var way = Way(find(root), find(tip));
        if (way.Count < 2 || weight <= 0) return;
        var points = way.Select(n => world[n].Translation).ToArray();
        var lengths = points.Skip(1).Select((p, i) => (p - points[i]).Length()).ToArray();
        target = Vector3.Lerp(points[^1], target, Math.Min(1, weight));
        Bend(points, lengths, target);
        for (int i = 0; i + 1 < way.Count; i++)
            Turn(way[i], Rotations.Between(world[way[i + 1]].Translation - world[way[i]].Translation, points[i + 1] - points[i]));
    }

    private List<int> Way(int root, int tip)
    {
        var way = new List<int>();
        for (int at = tip; root >= 0 && at >= root; at = nodes[at].Parent)
        {
            way.Insert(0, at);
            if (at == root) return way;
        }
        return [];
    }

    private static void Bend(Vector3[] points, float[] lengths, Vector3 target)
    {
        const int Rounds = 16;
        const float Close = 1e-4f;
        var start = points[0];
        for (int n = 0; n < Rounds && (points[^1] - target).Length() > Close; n++)
        {
            points[^1] = target;
            for (int i = points.Length - 2; i >= 0; i--)
                points[i] = points[i + 1] + Toward(points[i + 1], points[i]) * lengths[i];
            points[0] = start;
            for (int i = 1; i < points.Length; i++)
                points[i] = points[i - 1] + Toward(points[i - 1], points[i]) * lengths[i - 1];
        }

        static Vector3 Toward(Vector3 from, Vector3 to) => (to - from).Length() is var far && far > 1e-6f ? (to - from) / far : Vector3.UnitY;
    }

    /// <summary>Повернуть кость так, как повёрнута цель; turn — в координатах модели.</summary>
    public void Face(string bone, Quaternion turn, float weight)
    {
        int n = find(bone);
        if (n < 0 || weight <= 0 || !Matrix4x4.Decompose(world[n], out _, out var now, out _)) return;
        Turn(n, Quaternion.Slerp(Quaternion.Identity, Rotations.Shortest(turn * Quaternion.Conjugate(now)), Math.Min(1, weight)));
    }

    /// <summary>Повернуть кость к точке. forward — куда модель смотрит сама, limit — дальше этого угла (в радианах) шея не гнётся.</summary>
    public void Look(string bone, Vector3 target, Vector3 forward, float weight, float limit)
    {
        int n = find(bone);
        if (n < 0 || weight <= 0 || (target - world[n].Translation).LengthSquared() < 1e-8f) return;
        var turn = Rotations.Between(forward, target - world[n].Translation);
        float angle = 2 * MathF.Acos(Math.Clamp(MathF.Abs(turn.W), 0, 1));
        Turn(n, Quaternion.Slerp(Quaternion.Identity, turn, Math.Min(1, weight) * (angle > limit ? limit / angle : 1)));
    }

    /// <summary>Повернуть кость вместе со всеми, кто на ней висит.</summary>
    public void Turn(int n, Quaternion turn)
    {
        var at = world[n].Translation;
        Apply(n, Matrix4x4.CreateTranslation(-at) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(at));
    }

    private void Apply(int n, in Matrix4x4 change)
    {
        Array.Clear(moved);
        for (int i = n; i < world.Length; i++)      // родитель всегда раньше ребёнка
        {
            if (i != n && (nodes[i].Parent < n || !moved[nodes[i].Parent])) continue;
            moved[i] = true;
            world[i] *= change;
        }
    }
}

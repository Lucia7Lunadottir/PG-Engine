using System.Numerics;

namespace PG.Core.Animation;

/// <summary>Поза, которую можно поправить до показа: дотянуть ногу до земли, повернуть голову. Всё — в координатах модели.</summary>
public sealed class BonePose(IReadOnlyList<RigNode> nodes, Func<string, int> find, Matrix4x4[] world)
{
    private const float Straight = .999f;       // нога не вытягивается до конца: иначе колено щёлкало бы

    private readonly bool[] moved = new bool[nodes.Count];

    public Vector3? Place(string bone) => find(bone) is var n && n >= 0 ? world[n].Translation : null;

    /// <summary>Сдвинуть кость вместе со всеми, кто на ней висит.</summary>
    public void Move(string bone, Vector3 way)
    {
        int n = find(bone);
        if (n >= 0) Apply(n, Matrix4x4.CreateTranslation(way));
    }

    /// <summary>Дотянуться костью до точки, сгибая две кости над ней. Сама она смотрит куда смотрела.</summary>
    public void Reach(string bone, Vector3 target, float weight)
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
        var aim = Between(world[end].Translation - a, target - a);
        Turn(root, aim);
        Turn(end, Quaternion.Conjugate(aim * bend));
    }

    /// <summary>Повернуть кость к точке. forward — куда модель смотрит сама, limit — дальше этого угла (в радианах) шея не гнётся.</summary>
    public void Look(string bone, Vector3 target, Vector3 forward, float weight, float limit)
    {
        int n = find(bone);
        if (n < 0 || weight <= 0 || (target - world[n].Translation).LengthSquared() < 1e-8f) return;
        var turn = Between(forward, target - world[n].Translation);
        float angle = 2 * MathF.Acos(Math.Clamp(MathF.Abs(turn.W), 0, 1));
        Turn(n, Quaternion.Slerp(Quaternion.Identity, turn, Math.Min(1, weight) * (angle > limit ? limit / angle : 1)));
    }

    private void Turn(int n, Quaternion turn)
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

    private static Quaternion Between(Vector3 from, Vector3 to)
    {
        if (from.LengthSquared() < 1e-10f || to.LengthSquared() < 1e-10f) return Quaternion.Identity;
        (from, to) = (Vector3.Normalize(from), Vector3.Normalize(to));
        float dot = Vector3.Dot(from, to);
        if (dot > .99999f) return Quaternion.Identity;
        var axis = dot < -.9999f ? Vector3.Cross(from, MathF.Abs(from.Y) < .9f ? Vector3.UnitY : Vector3.UnitX) : Vector3.Cross(from, to);
        return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(dot, -1, 1)));
    }
}

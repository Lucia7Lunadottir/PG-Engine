using System.Numerics;

namespace PG.Core.Animation;

/// <summary>
/// Кость в позе клипа — для гизмо «Сцены» (её 10.12: «как в Unity: кость в сцене»). World — где она и как повёрнута;
/// ParentWorld — то же у родителя; Base — поворот и место от клипа без своих Turn и Place, Turn и Move — свои.
/// Матрицы — в том пространстве, в котором их попросили (у команды движка — в мире сцены).
/// </summary>
public readonly record struct BoneLook(string Name, int Parent, bool Joint, Matrix4x4 World, Matrix4x4 ParentWorld, Quaternion Base, Vector3 BasePosition);

public sealed partial class Rig
{
    /// <summary>Все узлы в кадре frame клипа (null — обычная поза). place — где стоит модель.</summary>
    public BoneLook[] Look(Clip? clip, int frame, Matrix4x4 place)
    {
        var (plain, posed) = Posed(clip, frame);
        var world = Worlds(posed);
        return [.. nodes.Select((n, i) => new BoneLook(n.Name, n.Parent, n.Joint, world[i] * place, (n.Parent < 0 ? adjust : world[n.Parent]) * place,
            plain[i].Rotation, plain[i].Position))];
    }
}

public sealed partial class Rig
{
    /// <summary>
    /// Поза клипа в кадре: без своих Turn и Place (plain) и с ними (posed). Без кэша привязок: клип в окне «Анимация» —
    /// новый на каждую правку, кэш копил бы их все.
    /// </summary>
    private (Local[] Plain, Local[] Posed) Posed(Clip? clip, int frame)
    {
        var bound = clip is null ? [] : Bind(clip);
        frame = clip is null ? 0 : Math.Clamp(frame, 0, clip.Frames - 1);
        var plain = RestLocals();
        foreach (var (node, track, rotations) in bound)
        {
            if (rotations is not null) plain[node].Rotation = rotations[frame];
            if (track.Positions is { } p) plain[node].Position = p[frame];
            if (track.Scales is { } s) plain[node].Scale = s[frame];
        }
        return (plain, clip is null ? (Local[])plain.Clone() : Locals(bound, frame));
    }

    /// <summary>
    /// Auto IK, как в Blender (её 10.12): кость тянут к точке target (мир сцены), а поворачиваются её родители — chain костей
    /// вверх по скелету, сама кость остаётся повёрнутой как была. Решается CCD: по очереди от ближнего родителя к дальнему
    /// каждый поворачивается так, чтобы кость смотрела на цель, несколько кругов. Ответ — новые Turn (градусы) каждого.
    /// </summary>
    public (string Name, Vector3 Turn)[] Reach(Clip? clip, int frame, Matrix4x4 place, string bone, Vector3 target, int chain, Vector3? hint = null)
    {
        int end = Find(bone);
        if (end < 0) return [];
        var (plain, posed) = Posed(clip, frame);
        var before = posed.Select(l => l.Rotation).ToArray();
        var joints = new List<int>();
        for (int n = nodes[end].Parent; n >= 0 && joints.Count < Math.Max(1, chain); n = nodes[n].Parent)
            if (nodes[n].Joint) joints.Add(n);
        for (int round = 0; round < 16; round++)
        {
            foreach (var j in joints)
            {
                var world = Worlds(posed);
                Vector3 effector = Vector3.Transform(Vector3.Zero, world[end] * place), pivot = Vector3.Transform(Vector3.Zero, world[j] * place);
                var spin = Rotations.Between(effector - pivot, target - pivot);
                var parent = RotationOf((nodes[j].Parent < 0 ? adjust : world[nodes[j].Parent]) * place);
                posed[j].Rotation = Quaternion.Normalize(Quaternion.Inverse(parent) * spin * parent * posed[j].Rotation);
            }
            if (Vector3.Distance(Vector3.Transform(Vector3.Zero, Worlds(posed)[end] * place), target) < 1e-4f)
                break;
        }
        if (hint is { } pole && joints.Count >= 2) Bend(posed, place, end, joints, pole);
        return [.. joints.Select(j => (nodes[j].Name, Angles.Near(Angles.Of(Quaternion.Inverse(plain[j].Rotation) * posed[j].Rotation),
            Angles.Of(Quaternion.Inverse(plain[j].Rotation) * before[j]))))];
    }

    /// <summary>
    /// Hint, как pole target в Blender и Hint у Two Bone IK в Unity (её 10.12): вся цепочка поворачивается вокруг оси
    /// «верхний сустав → конец», пока ближний к концу сустав (колено, локоть) не посмотрит в сторону hint. Конец лежит на оси —
    /// он остаётся, где был.
    /// </summary>
    private void Bend(Local[] posed, Matrix4x4 place, int end, List<int> joints, Vector3 hint)
    {
        var world = Worlds(posed);
        int top = joints[^1], knee = joints[0];
        Vector3 At(int n) => Vector3.Transform(Vector3.Zero, world[n] * place);
        var (root, tip, middle) = (At(top), At(end), At(knee));
        var axis = tip - root;
        if (axis.LengthSquared() < 1e-10f) return;
        axis = Vector3.Normalize(axis);
        Vector3 Flat(Vector3 p) => (p - root) - axis * Vector3.Dot(p - root, axis);
        var (now, wanted) = (Flat(middle), Flat(hint));
        if (now.LengthSquared() < 1e-10f || wanted.LengthSquared() < 1e-10f) return;     // прямая цепочка или hint на оси
        var spin = Rotations.Between(now, wanted);
        var parent = RotationOf((nodes[top].Parent < 0 ? adjust : world[nodes[top].Parent]) * place);
        posed[top].Rotation = Quaternion.Normalize(Quaternion.Inverse(parent) * spin * parent * posed[top].Rotation);
    }

    private static Quaternion RotationOf(Matrix4x4 m) =>
        Matrix4x4.Decompose(m, out _, out var rotation, out _) ? Quaternion.Normalize(rotation) : Quaternion.Identity;
}

/// <summary>
/// Гизмо крутит или двигает кость в мире сцены — какой тогда свой поворот (Turn, градусы) или сдвиг (Place) записать в ключ.
/// Turn — поворот в осях кости поверх позы клипа (Base · Turn), Place — сдвиг в осях родителя.
/// </summary>
public static class BoneHandles
{
    /// <summary>start — Turn в начале перетаскивания; повернули вокруг оси мира axis на angle градусов.</summary>
    public static Vector3 Rotated(BoneLook bone, Vector3 start, Vector3 axis, float angle)
    {
        var parent = RotationOf(bone.ParentWorld);
        var before = parent * bone.Base * Angles.ToQuaternion(start);
        var after = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle * MathF.PI / 180) * before;
        var turn = Quaternion.Inverse(bone.Base) * Quaternion.Inverse(parent) * after;
        return Angles.Near(Angles.Of(turn), start);
    }

    /// <summary>start — Place в начале перетаскивания; сдвинули на shift в мире сцены.</summary>
    public static Vector3 Moved(BoneLook bone, Vector3 start, Vector3 shift) =>
        Matrix4x4.Invert(bone.ParentWorld, out var back) ? start + Vector3.TransformNormal(shift, back) : start;

    private static Quaternion RotationOf(Matrix4x4 m) =>
        Matrix4x4.Decompose(m, out _, out var rotation, out _) ? Quaternion.Normalize(rotation) : Quaternion.Identity;
}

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
        var bound = clip is null ? [] : Known(clip);
        frame = clip is null ? 0 : Math.Clamp(frame, 0, clip.Frames - 1);
        var plain = RestLocals();
        foreach (var (node, track, rotations) in bound)
        {
            if (rotations is not null) plain[node].Rotation = rotations[frame];
            if (track.Positions is { } p) plain[node].Position = p[frame];
            if (track.Scales is { } s) plain[node].Scale = s[frame];
        }
        var world = Worlds(clip is null ? plain : Locals(bound, frame));
        return [.. nodes.Select((n, i) => new BoneLook(n.Name, n.Parent, n.Joint, world[i] * place, (n.Parent < 0 ? adjust : world[n.Parent]) * place,
            plain[i].Rotation, plain[i].Position))];
    }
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

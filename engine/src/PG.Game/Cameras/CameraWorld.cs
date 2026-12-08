using System.Numerics;

namespace PG.Cameras;

/// <summary>Место объекта в мире.</summary>
public readonly record struct Place(Vector3 Position, Quaternion Rotation);

/// <summary>Что камеры знают о мире. Графика и физика спрятаны за функциями.</summary>
public sealed class CameraWorld(Func<string, Place?> where)
{
    public Place? Where(string id) => id.Length == 0 ? null : where(id);

    /// <summary>Дети объекта: точки пути или участники группы.</summary>
    public Func<string, IReadOnlyList<string>> Children { get; init; } = _ => [];

    /// <summary>Размер коробки объекта в мире; null — нет.</summary>
    public Func<string, Vector3?> Size { get; init; } = _ => null;

    /// <summary>Провести шар из точки: какую долю пути он прошёл. Второй — чьё тело не замечать.</summary>
    public Func<Vector3, string, Vector3, float, float> Sweep { get; init; } = (_, _, _, _) => 1f;

    /// <summary>На сколько градусов игрок повернул взгляд за этот кадр: X — вправо, Y — вверх.</summary>
    public Vector2 Look { get; set; }

    /// <summary>На сколько градусов цель расширяет свою камеру: герой на бегу.</summary>
    public Func<string, float> Widen { get; init; } = _ => 0;

    public float Aspect { get; set; } = 16f / 9f;

    /// <summary>Есть дети у группы — её место посередине между ними.</summary>
    public Place? Target(string id)
    {
        if (Where(id) is not { } own) return null;
        if (!Groups.Contains(id)) return own;
        var members = Children(id).Select(Where).OfType<Place>().ToList();
        return members.Count == 0 ? own : own with { Position = members.Aggregate(Vector3.Zero, (sum, m) => sum + m.Position) / members.Count };
    }

    /// <summary>Имя объекта и состояние его аниматора.</summary>
    public Func<string, string> NameOf { get; init; } = id => id;
    public Func<string, string> StateOf { get; init; } = _ => "";

    /// <summary>Где сейчас стоит камера; null — ещё не двигалась.</summary>
    internal Func<string, Vector3?> PoseOf { get; set; } = _ => null;

    /// <summary>Насколько широка группа: расстояние от середины до самого дальнего участника с его радиусом.</summary>
    public float GroupRadius(string id) => Target(id) is not { } middle ? 0
        : Children(id).Select(Where).OfType<Place>().Select(m => Vector3.Distance(m.Position, middle.Position)).DefaultIfEmpty(0).Max() + MemberRadius(id);

    /// <summary>Рельсы замкнуты в кольцо.</summary>
    public Func<string, bool> IsClosed { get; init; } = _ => false;

    public Func<string, float> MemberRadius { get; init; } = _ => 1;

    /// <summary>Объекты с компонентом TargetGroup.</summary>
    public IReadOnlySet<string> Groups { get; set; } = new HashSet<string>();
}

internal static class CameraMath
{
    public const float Degrees = MathF.PI / 180f;

    /// <summary>Доля пути за кадр, не зависящая от частоты кадров.</summary>
    public static float Part(float delta, float damping) => damping <= 0 ? 1 : 1 - MathF.Exp(-delta / damping);

    public static float YawOf(Quaternion q)
    {
        var f = Vector3.Transform(-Vector3.UnitZ, q);
        return MathF.Atan2(-f.X, -f.Z);
    }

    public static float PitchOf(Quaternion q) => MathF.Asin(Math.Clamp(Vector3.Transform(-Vector3.UnitZ, q).Y, -1, 1));

    public static Quaternion Yaw(float angle) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);

    public static Quaternion YawPitch(float yaw, float pitch) => Quaternion.CreateFromYawPitchRoll(yaw, pitch, 0);

    /// <summary>Смотреть в эту сторону, стоя ровно.</summary>
    public static Quaternion Look(Vector3 way, Quaternion fallback) =>
        way.LengthSquared() < 1e-8f ? fallback : YawPitch(MathF.Atan2(-way.X, -way.Z), MathF.Asin(Math.Clamp(way.Y / way.Length(), -.9999f, .9999f)));

    public static float Turn(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);
}

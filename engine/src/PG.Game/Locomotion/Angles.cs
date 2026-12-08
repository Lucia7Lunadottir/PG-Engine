using System.Numerics;

namespace PG;

/// <summary>Углы и плавность, как в Mathf. Углы в радианах.</summary>
internal static class Angles
{
    public const float Degrees = MathF.PI / 180f;

    public static Vector3 Way(float yaw) => new(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));

    public static float Yaw(Vector3 way) => MathF.Atan2(-way.X, -way.Z);

    /// <summary>Кратчайший поворот: DeltaAngle.</summary>
    public static float Delta(float from, float to) => MathF.IEEERemainder(to - from, MathF.Tau);

    public static float Lerp(float from, float to, float part) => from + Delta(from, to) * part;

    /// <summary>SmoothDampAngle: разгоняется и тормозит, а не дёргается с места.</summary>
    public static float SmoothDamp(float now, float target, ref float speed, float time, float delta)
    {
        if (time <= 0)
        {
            speed = 0;
            return target;
        }
        float omega = 2 / time, fade = MathF.Exp(-omega * delta), change = -Delta(now, target);
        float push = (speed + omega * change) * delta;
        speed = (speed - omega * push) * fade;
        return now - change + (change + push) * fade;
    }

    public static Vector3 MoveTowards(Vector3 from, Vector3 to, float step)
    {
        var way = to - from;
        float length = way.Length();
        return length <= step ? to : from + way / length * step;
    }

    /// <summary>Доля пути за кадр, не зависящая от частоты кадров.</summary>
    public static float Part(float delta, float time) => time <= 0 ? 1 : 1 - MathF.Exp(-delta / time);
}

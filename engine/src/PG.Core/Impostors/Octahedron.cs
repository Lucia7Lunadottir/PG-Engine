using System.Numerics;

namespace PG.Core.Impostors;

/// <summary>
/// Октаэдр: любое направление из центра модели ↔ точка квадрата 0…1. Квадрат делится на кадры атласа impostor
/// (Frames × Frames): кадр — снимок модели с одного направления. Сферу кадры покрывают равномернее, чем широта-долгота,
/// и у соседних кадров соседние направления — между ними можно плавно смешивать. Тот же счёт в шейдере (ImpostorShader.Code).
/// </summary>
public static class Octahedron
{
    /// <summary>Направление (не обязательно длины 1) → точка квадрата 0…1.</summary>
    public static Vector2 Encode(Vector3 direction)
    {
        var d = direction / (MathF.Abs(direction.X) + MathF.Abs(direction.Y) + MathF.Abs(direction.Z) + 1e-12f);
        var p = new Vector2(d.X, d.Z);
        if (d.Y < 0)                    // нижняя половина сферы — в углы квадрата
            p = new Vector2((1 - MathF.Abs(p.Y)) * Sign(p.X), (1 - MathF.Abs(p.X)) * Sign(p.Y));
        return p * .5f + new Vector2(.5f);
    }

    /// <summary>Точка квадрата 0…1 → направление длины 1.</summary>
    public static Vector3 Decode(Vector2 point)
    {
        var p = point * 2 - Vector2.One;
        var d = new Vector3(p.X, 1 - MathF.Abs(p.X) - MathF.Abs(p.Y), p.Y);
        if (d.Y < 0)
            (d.X, d.Z) = ((1 - MathF.Abs(p.Y)) * Sign(p.X), (1 - MathF.Abs(p.X)) * Sign(p.Y));
        return Vector3.Normalize(d);
    }

    /// <summary>
    /// Направление кадра (x, y) атласа из frames × frames кадров. Кадры стоят в узлах сетки, от края до края: крайние смотрят
    /// ровно сверху и вдоль горизонта, а точка между узлами смешивает три соседних кадра.
    /// </summary>
    public static Vector3 FrameDirection(int x, int y, int frames) => Decode(new Vector2(x, y) / (frames - 1));

    /// <summary>Оси снимка с направления d (на зрителя): вправо, вверх. Тот же счёт в шейдере, иначе кадры повернутся.</summary>
    public static (Vector3 Right, Vector3 Up) Axes(Vector3 d)
    {
        var side = Vector3.Cross(Vector3.UnitY, d);
        var right = side.LengthSquared() > 1e-8f ? Vector3.Normalize(side) : Vector3.UnitX;       // ровно сверху или снизу
        return (right, Vector3.Cross(d, right));
    }

    private static float Sign(float v) => v >= 0 ? 1 : -1;
}

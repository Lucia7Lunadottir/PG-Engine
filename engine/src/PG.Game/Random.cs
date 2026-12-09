using System.Numerics;

namespace PG;

/// <summary>
/// Случайное: <c>Random.Range(1, 10)</c>, <c>center + Random.insideUnitSphere * 5</c>. Звать можно из любой системы, в том числе многопоточной.
/// Есть и имена с маленькой буквы — привычные по другим движкам.
/// </summary>
public static class Random
{
    private static System.Random? fixedSeed;

    private static System.Random Now => fixedSeed ?? System.Random.Shared;

    /// <summary>Одинаковая случайность при каждом запуске: для проверок. Только из одного потока.</summary>
    public static void InitState(int seed) => fixedSeed = new System.Random(seed);

    /// <summary>От 0 до 1.</summary>
    public static float value => Now.NextSingle();

    /// <summary>Дробное от min до max.</summary>
    public static float Range(float min, float max) => min + (max - min) * value;

    /// <summary>Целое от min до max, сам max не выпадает: <c>list[Random.Range(0, list.Count)]</c>.</summary>
    public static int Range(int min, int max) => max > min ? Now.Next(min, max) : min;

    /// <summary>Да с такой вероятностью: <c>if (Random.Chance(0.1f))</c> — в одном случае из десяти.</summary>
    public static bool Chance(float part) => value < part;

    /// <summary>Что-нибудь одно из списка.</summary>
    public static T Pick<T>(IReadOnlyList<T> list) => list[Range(0, list.Count)];

    /// <summary>Точка внутри круга радиусом 1.</summary>
    public static Vector2 insideUnitCircle
    {
        get
        {
            var (sin, cos) = MathF.SinCos(value * MathF.Tau);
            return new Vector2(cos, sin) * MathF.Sqrt(value);
        }
    }

    /// <summary>Точка на поверхности шара радиусом 1: случайное направление.</summary>
    public static Vector3 onUnitSphere
    {
        get
        {
            float up = value * 2 - 1, side = MathF.Sqrt(Math.Max(0, 1 - up * up));
            var (sin, cos) = MathF.SinCos(value * MathF.Tau);
            return new Vector3(cos * side, up, sin * side);
        }
    }

    /// <summary>Точка внутри шара радиусом 1.</summary>
    public static Vector3 insideUnitSphere => onUnitSphere * MathF.Cbrt(value);

    /// <summary>Точка вокруг center на той же высоте: <c>transform.Position = Random.Around(home, 10)</c>.</summary>
    public static Vector3 Around(Vector3 center, float radius)
    {
        var flat = insideUnitCircle * radius;
        return center + new Vector3(flat.X, 0, flat.Y);
    }

    /// <summary>Любой поворот.</summary>
    public static Quaternion rotation
    {
        get
        {
            float a = value, b = value * MathF.Tau, c = value * MathF.Tau;
            float low = MathF.Sqrt(1 - a), high = MathF.Sqrt(a);
            return new Quaternion(low * MathF.Sin(b), low * MathF.Cos(b), high * MathF.Sin(c), high * MathF.Cos(c));
        }
    }

    /// <summary>Любой цвет.</summary>
    public static Vector3 color => new(value, value, value);
}

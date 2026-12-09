namespace PG;

/// <summary>Математика, как в Unity: <c>Mathf.Lerp</c>, <c>Mathf.Clamp01</c>, <c>Mathf.PingPong</c>. Всё во float.</summary>
public static class Mathf
{
    public const float PI = MathF.PI, Deg2Rad = MathF.PI / 180, Rad2Deg = 180 / MathF.PI, Epsilon = float.Epsilon, Infinity = float.PositiveInfinity, NegativeInfinity = float.NegativeInfinity;

    public static float Sin(float f) => MathF.Sin(f);
    public static float Cos(float f) => MathF.Cos(f);
    public static float Tan(float f) => MathF.Tan(f);
    public static float Asin(float f) => MathF.Asin(f);
    public static float Acos(float f) => MathF.Acos(f);
    public static float Atan(float f) => MathF.Atan(f);
    public static float Atan2(float y, float x) => MathF.Atan2(y, x);
    public static float Sqrt(float f) => MathF.Sqrt(f);
    public static float Abs(float f) => MathF.Abs(f);
    public static int Abs(int f) => Math.Abs(f);
    public static float Min(float a, float b) => MathF.Min(a, b);
    public static float Min(params float[] values) => values.Length == 0 ? 0 : values.Min();
    public static int Min(int a, int b) => Math.Min(a, b);
    public static float Max(float a, float b) => MathF.Max(a, b);
    public static float Max(params float[] values) => values.Length == 0 ? 0 : values.Max();
    public static int Max(int a, int b) => Math.Max(a, b);
    public static float Pow(float f, float p) => MathF.Pow(f, p);
    public static float Exp(float p) => MathF.Exp(p);
    public static float Log(float f) => MathF.Log(f);
    public static float Log(float f, float p) => MathF.Log(f, p);
    public static float Log10(float f) => MathF.Log10(f);
    public static float Ceil(float f) => MathF.Ceiling(f);
    public static float Floor(float f) => MathF.Floor(f);
    public static float Round(float f) => MathF.Round(f, MidpointRounding.ToEven);
    public static int CeilToInt(float f) => (int)MathF.Ceiling(f);
    public static int FloorToInt(float f) => (int)MathF.Floor(f);
    public static int RoundToInt(float f) => (int)MathF.Round(f, MidpointRounding.ToEven);

    /// <summary>1 или -1; у нуля — 1, как в Unity.</summary>
    public static float Sign(float f) => f >= 0 ? 1 : -1;

    public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
    public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    public static float Clamp01(float value) => Clamp(value, 0, 1);

    /// <summary>Часть пути t от a к b: t = 0 — a, t = 1 — b. t обрезается до 0…1.</summary>
    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;

    /// <summary>Где value между a и b: 0 — в a, 1 — в b.</summary>
    public static float InverseLerp(float a, float b, float value) => a == b ? 0 : Clamp01((value - a) / (b - a));

    /// <summary>Как Lerp, но для углов в градусах: идёт коротким путём через 360.</summary>
    public static float LerpAngle(float a, float b, float t) => a + DeltaAngle(a, b) * Clamp01(t);

    /// <summary>Шагнуть от current к target не дальше, чем на maxDelta.</summary>
    public static float MoveTowards(float current, float target, float maxDelta) => MathF.Abs(target - current) <= maxDelta ? target : current + MathF.Sign(target - current) * maxDelta;

    public static float MoveTowardsAngle(float current, float target, float maxDelta)
    {
        float delta = DeltaAngle(current, target);
        return -maxDelta < delta && delta < maxDelta ? target : MoveTowards(current, current + delta, maxDelta);
    }

    /// <summary>Самая короткая разница углов в градусах, от -180 до 180.</summary>
    public static float DeltaAngle(float current, float target)
    {
        float delta = Repeat(target - current, 360);
        return delta > 180 ? delta - 360 : delta;
    }

    /// <summary>Плавно от from к to: в начале и конце медленнее.</summary>
    public static float SmoothStep(float from, float to, float t)
    {
        t = Clamp01(t);
        t = t * t * (3 - 2 * t);
        return from + (to - from) * t;
    }

    /// <summary>Плавно догнать target, как пружина без раскачки. velocity храни в поле компонента между кадрами.</summary>
    public static float SmoothDamp(float current, float target, ref float velocity, float smoothTime, float deltaTime, float maxSpeed = float.PositiveInfinity)
    {
        smoothTime = MathF.Max(.0001f, smoothTime);
        float omega = 2 / smoothTime, x = omega * deltaTime, exp = 1 / (1 + x + .48f * x * x + .235f * x * x * x);
        float change = Clamp(current - target, -maxSpeed * smoothTime, maxSpeed * smoothTime), goal = current - change;
        float temp = (velocity + omega * change) * deltaTime;
        velocity = (velocity - omega * temp) * exp;
        float result = goal + (change + temp) * exp;
        if (target - current > 0 == result > target)
        {
            result = target;
            velocity = (result - target) / deltaTime;
        }
        return result;
    }

    /// <summary>По кругу от 0 до length: 0, 1, 2, 0, 1, 2…</summary>
    public static float Repeat(float t, float length) => Clamp(t - MathF.Floor(t / length) * length, 0, length);

    /// <summary>Туда и обратно между 0 и length: 0, 1, 2, 1, 0, 1…</summary>
    public static float PingPong(float t, float length)
    {
        t = Repeat(t, length * 2);
        return length - MathF.Abs(t - length);
    }

    /// <summary>Почти равны: разница меньше миллионной доли.</summary>
    public static bool Approximately(float a, float b) => MathF.Abs(b - a) < MathF.Max(1e-6f * MathF.Max(MathF.Abs(a), MathF.Abs(b)), Epsilon * 8);

    public static bool IsPowerOfTwo(int value) => value > 0 && (value & (value - 1)) == 0;
}

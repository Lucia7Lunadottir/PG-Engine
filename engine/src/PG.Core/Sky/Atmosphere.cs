using System.Numerics;

namespace PG.Core.Sky;

/// <summary>
/// Небо по законам рассеяния света в воздухе (как Sky Atmosphere в Unreal): синее днём, рыжее на закате, ореол у солнца.
/// Луч от глаза делится на шаги; на каждом шаге часть солнечного света, дошедшего туда сквозь воздух, рассеивается к глазу.
/// Рэлей — мелкие молекулы воздуха, рассеивают синий сильнее красного (отсюда синее небо и рыжий закат).
/// Ми — дымка и пыль, рассеивают все цвета почти одинаково и больше всего вперёд (отсюда белёсый ореол у солнца).
/// Те же формулы — в шейдере PgAtmosphere: он рисует небо, а этот код считает из него рассеянный свет. Менять вместе.
/// </summary>
public static class Atmosphere
{
    public const float PlanetRadius = 6360e3f;          // радиус Земли, метров
    public const float TopRadius = 6420e3f;             // где кончается воздух
    public const float EyeHeight = 2f;                  // глаз над землёй: мир игры меньше этих расстояний
    public const float SunPower = 20f;                  // сила солнца в единицах неба
    public const float Scale = 1.9f;                    // подобрано: в полдень небо под 45° от солнца по силе как верх неба Gradient
    private const float RayleighHeight = 8000f;         // на этой высоте воздуха в e раз меньше
    private const float MieHeight = 1200f;              // дымка держится ниже
    private const float MieBase = 21e-6f;               // дымка при Haze = 0,25
    private const float MieShape = .76f;                // насколько дымка светит вперёд, к солнцу
    private const float MieExtinction = 1.1f;           // дымка ещё и поглощает
    private const int ViewSteps = 16;
    private const int SunSteps = 8;

    private static readonly Vector3 Rayleigh = new(5.8e-6f, 13.5e-6f, 33.1e-6f);
    private static readonly Vector3 Night = new(.002f, .003f, .008f);           // ночью небо не совсем чёрное: тёмно-синее

    /// <summary>Сколько дымки: Haze 0…1 из компонента Sky.</summary>
    public static float MieOf(float haze) => MieBase * (.2f + Math.Clamp(haze, 0f, 1f) * 3.2f);

    /// <summary>
    /// Яркость неба в направлении way (единичный вектор). sun — куда смотреть, чтобы увидеть солнце (единичный).
    /// ground — цвет земли (линейный) для направлений ниже горизонта. Солнечного диска здесь нет: только рассеянное.
    /// </summary>
    public static Vector3 Radiance(Vector3 way, Vector3 sun, float haze, Vector3 ground)
    {
        float mie = MieOf(haze);
        var eye = new Vector3(0, PlanetRadius + EyeHeight, 0);
        float groundHit = Hit(eye, way, PlanetRadius);
        float length = groundHit > 0 ? groundHit : Hit(eye, way, TopRadius);
        float step = length / ViewSteps;
        float viewRayleigh = 0;
        float viewMie = 0;
        var gatheredRayleigh = Vector3.Zero;
        var gatheredMie = Vector3.Zero;
        for (int i = 0; i < ViewSteps; i++)
        {
            var point = eye + way * ((i + .5f) * step);
            float height = point.Length() - PlanetRadius;
            float rayleighHere = MathF.Exp(-height / RayleighHeight) * step;
            float mieHere = MathF.Exp(-height / MieHeight) * step;
            viewRayleigh += rayleighHere;
            viewMie += mieHere;
            if (!ToSun(point, sun, out float sunRayleigh, out float sunMie))
                continue;                                               // солнце здесь за планетой
            var thickness = Rayleigh * (viewRayleigh + sunRayleigh) + new Vector3(mie * MieExtinction * (viewMie + sunMie));
            var through = Exp(-thickness);
            gatheredRayleigh += through * rayleighHere;
            gatheredMie += through * mieHere;
        }
        float cosine = Vector3.Dot(way, sun);
        var sky = gatheredRayleigh * Rayleigh * RayleighPhase(cosine) + gatheredMie * mie * MiePhase(cosine);
        var result = sky * SunPower;
        if (groundHit > 0)
        {
            var viewThrough = Exp(-(Rayleigh * viewRayleigh + new Vector3(mie * MieExtinction * viewMie)));
            result += ground * (SunPower * .03f * MathF.Max(sun.Y, 0)) * viewThrough;
        }
        return result * Scale + Night;
    }

    /// <summary>
    /// Какая доля солнечного света доходит сквозь воздух до высоты height (метров): днём почти белый, на закате рыжий,
    /// ночью 0. Облакам на 2–3 км солнце светит дольше и ярче, чем земле: воздуха над ними меньше.
    /// </summary>
    public static Vector3 SunThrough(Vector3 sun, float haze, float height = EyeHeight)
    {
        var eye = new Vector3(0, PlanetRadius + height, 0);
        if (!ToSun(eye, sun, out float rayleigh, out float mie))
            return Vector3.Zero;
        return Exp(-(Rayleigh * rayleigh + new Vector3(MieOf(haze) * MieExtinction * mie)));
    }

    /// <summary>Рассеянный свет неба тремя полосами: верх, горизонт, низ — как SkyPicture.Bands у неба картинкой.</summary>
    public static (Vector3 Top, Vector3 Horizon, Vector3 Ground) Bands(Vector3 sun, float haze, Vector3 ground)
    {
        var top = Vector3.Zero;
        var horizon = Vector3.Zero;
        const int Around = 8;
        for (int i = 0; i < Around; i++)
        {
            float angle = i * MathF.Tau / Around;
            var side = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle));
            top += Radiance(Vector3.Normalize(side * .5f + Vector3.UnitY), sun, haze, ground);
            horizon += Radiance(Vector3.Normalize(side + new Vector3(0, .08f, 0)), sun, haze, ground);
        }
        top /= Around;
        horizon /= Around;
        var lit = ground * (SunPower * Scale * .03f * MathF.Max(sun.Y, 0)) + horizon * .3f;      // земля: солнце на ней и небо над ней
        return (top, horizon, lit);
    }

    /// <summary>
    /// Небо таблицей 64×32 (по кругу × от низа до верха): для запечки, которая спрашивает небо миллионы раз, — посчитать
    /// один раз, дальше брать ближайшую клетку.
    /// </summary>
    public static Func<Vector3, Vector3> Table(Vector3 sun, float haze, Vector3 ground)
    {
        const int Across = 64;
        const int Up = 32;
        var cells = new Vector3[Across * Up];
        for (int row = 0; row < Up; row++)
        {
            float height = (row + .5f) / Up * 2 - 1;
            float flat = MathF.Sqrt(1 - height * height);
            for (int column = 0; column < Across; column++)
            {
                float angle = (column + .5f) / Across * MathF.Tau;
                var way = new Vector3(MathF.Cos(angle) * flat, height, MathF.Sin(angle) * flat);
                cells[row * Across + column] = Radiance(way, sun, haze, ground);
            }
        }
        return way =>
        {
            float angle = MathF.Atan2(way.Z, way.X);
            int column = (int)((angle / MathF.Tau + 1) % 1 * Across) % Across;
            int row = Math.Clamp((int)((Math.Clamp(way.Y, -1, 1) + 1) / 2 * Up), 0, Up - 1);
            return cells[row * Across + column];
        };
    }

    /// <summary>Сколько воздуха (Рэлей и Ми) на пути от точки к солнцу; false — солнце за планетой.</summary>
    private static bool ToSun(Vector3 point, Vector3 sun, out float rayleigh, out float mie)
    {
        rayleigh = 0;
        mie = 0;
        if (Hit(point, sun, PlanetRadius) > 0)
            return false;
        float step = Hit(point, sun, TopRadius) / SunSteps;
        for (int i = 0; i < SunSteps; i++)
        {
            var at = point + sun * ((i + .5f) * step);
            float height = at.Length() - PlanetRadius;
            rayleigh += MathF.Exp(-height / RayleighHeight) * step;
            mie += MathF.Exp(-height / MieHeight) * step;
        }
        return true;
    }

    /// <summary>Расстояние вдоль луча до сферы радиуса radius с центром в середине планеты (дальняя сторона для сферы вокруг, ближняя — для планеты); 0 — мимо.</summary>
    private static float Hit(Vector3 start, Vector3 way, float radius)
    {
        float along = Vector3.Dot(start, way);
        float rest = start.LengthSquared() - radius * radius;
        float inside = along * along - rest;
        if (inside < 0)
            return 0;
        float root = MathF.Sqrt(inside);
        float near = -along - root;
        float far = -along + root;
        if (near > 0)
            return near;
        return far > 0 && rest < 0 ? far : 0;
    }

    private static float RayleighPhase(float cosine) => 3f / (16f * MathF.PI) * (1 + cosine * cosine);

    private static float MiePhase(float cosine)
    {
        const float Shape = MieShape * MieShape;
        float top = 3f / (8f * MathF.PI) * (1 - Shape) * (1 + cosine * cosine);
        float bottom = (2 + Shape) * MathF.Pow(1 + Shape - 2 * MieShape * cosine, 1.5f);
        return top / bottom;
    }

    private static Vector3 Exp(Vector3 value) => new(MathF.Exp(value.X), MathF.Exp(value.Y), MathF.Exp(value.Z));
}

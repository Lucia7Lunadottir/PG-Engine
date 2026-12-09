using System.Numerics;

namespace PG.Core;

/// <summary>
/// Свет в настоящих величинах, как в Unity HDRP: цвет по температуре (кельвины) и яркость в люксах, люменах, канделах, EV100.
/// Сколько из этого увидит камера, решает экспозиция EV100 (PostProcessing → Physical Exposure): 15 — солнечный день,
/// 12 — пасмурно, 8–10 — комната, 5 — ночь при луне. При 15 солнце в 100 000 лк выглядит как наше обычное солнце.
/// </summary>
public static class LightPhysics
{
    public const float DayEv100 = 15;

    /// <summary>Цвет чёрного тела этой температуры, самый яркий канал = 1 (как Mathf.CorrelatedColorTemperatureToRGB в Unity).</summary>
    public static Vector3 Temperature(float kelvin)
    {
        double t = Math.Clamp(kelvin, 1000, 40000);
        // точка на кривой чёрного тела в координатах CIE 1960 (приближение Кристека, 1985)
        double u = (0.860117757 + 1.54118254e-4 * t + 1.28641212e-7 * t * t) / (1 + 8.42420235e-4 * t + 7.08145163e-7 * t * t);
        double v = (0.317398726 + 4.22806245e-5 * t + 4.20481691e-8 * t * t) / (1 - 2.89741816e-5 * t + 1.61456053e-7 * t * t);
        double x = 3 * u / (2 * u - 8 * v + 4), y = 2 * v / (2 * u - 8 * v + 4);
        double X = x / y, Y = 1, Z = (1 - x - y) / y;
        // XYZ -> линейный sRGB
        var rgb = new Vector3(
            (float)(3.2404542 * X - 1.5371385 * Y - 0.4985314 * Z),
            (float)(-0.9692660 * X + 1.8760108 * Y + 0.0415560 * Z),
            (float)(0.0556434 * X - 0.2040259 * Y + 1.0572252 * Z));
        rgb = Vector3.Max(rgb, Vector3.Zero);
        return rgb / MathF.Max(1e-6f, MathF.Max(rgb.X, MathF.Max(rgb.Y, rgb.Z)));
    }

    /// <summary>
    /// Яркость для видеокарты из настоящих величин. units: Lux (солнце), Lumen, Candela, EV100 (лампы).
    /// Солнце в люксах, лампа — в канделах (люмены делятся на полную сферу, как в HDRP без «Reflector»).
    /// </summary>
    public static float Exposed(float value, string units, float ev100)
    {
        float amount = units switch
        {
            "Lumen" => value / (4 * MathF.PI),
            "EV100" => MathF.Pow(2, value - 3),
            _ => value,                             // Lux и Candela как есть
        };
        return Math.Max(0, amount) / (1.2f * MathF.Pow(2, ev100));       // экспозиция камеры: 1 / (1.2 · 2^EV100)
    }
}

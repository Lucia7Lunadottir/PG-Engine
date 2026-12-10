using System.Numerics;

namespace PG.Rendering.Assets;

/// <summary>
/// Пороги LOD, как у LOD Group в Unity (её 10.12: «LOD я не могу настроить, ибо есть модели с их LOD»): уровень k рисуется,
/// пока модель занимает на экране не меньше Edges[k] его высоты (0,25 — четверть). Ниже последнего порога модель не рисуется
/// вовсе (Culled). Пусто — уровни выбирает сам движок по числу треугольников (Auto).
/// Высота модели на экране = её наибольший размер / (2 · расстояние · tg половины угла камеры), как считает Unity.
/// </summary>
public sealed record LodScreens(float[] Edges)
{
    public static readonly LodScreens Auto = new([]);

    /// <summary>Обратно к подробному — чуть позже: на границе модель не мигает.</summary>
    private const float Calm = 1.1f;

    public bool On => Edges.Length > 0;

    /// <summary>
    /// Пороги в долях, которыми мерит движок: радиус / (расстояние · tg). radius — каким радиусом мерит место вызова
    /// (у копий он с запасом на анимацию), extent — наибольший размер модели.
    /// </summary>
    public float[] InParts(float radius, Vector3 extent)
    {
        float size = Math.Max(1e-4f, Math.Max(extent.X, Math.Max(extent.Y, extent.Z)));
        return [.. Edges.Select(edge => edge * 2 * radius / size)];
    }

    /// <summary>Какой уровень рисовать; -1 — не рисовать. part — в тех же долях, что InParts; now — уровень сейчас.</summary>
    public static int Level(ReadOnlySpan<float> parts, float part, int levels, int now)
    {
        for (int k = 0; k < parts.Length; k++)
            if (part >= parts[k] * (k < now || now < 0 ? Calm : 1f)) return Math.Min(k, levels - 1);
        return -1;
    }
}

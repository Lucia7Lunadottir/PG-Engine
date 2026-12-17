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
    /// Список уровней из настроек модели (её 17.12: «LOD настроить невозможно»): Edges — пороги строк, Triangles — доля
    /// треугольников каждой строки от полной модели, Impostor — ниже последней строки рисовать импостор, Cull — ниже этой доли
    /// экрана не рисовать (0 — рисовать всегда). Без списка (старые настройки) — прежнее: ниже последнего порога не рисуется.
    /// </summary>
    public bool Planned { get; init; }

    public float[] Triangles { get; init; } = [];

    public bool Impostor { get; init; } = true;

    public float Cull { get; init; }

    /// <summary>Детали (узлы модели) каждой строки, как Renderers у LOD Group; пусто — по именам _LODn (AuthoredLods).</summary>
    public string[][] Parts { get; init; } = [];

    public bool HasParts => Parts.Any(p => p.Length > 0);

    /// <summary>
    /// Пороги в долях, которыми мерит движок: радиус / (расстояние · tg). radius — каким радиусом мерит место вызова
    /// (у копий он с запасом на анимацию), extent — наибольший размер модели.
    /// </summary>
    public float[] InParts(float radius, Vector3 extent) => [.. Edges.Select(edge => Part(edge, radius, extent))];

    /// <summary>Одна доля высоты экрана → в доли, которыми мерит движок.</summary>
    public static float Part(float edge, float radius, Vector3 extent)
    {
        float size = Math.Max(1e-4f, Math.Max(extent.X, Math.Max(extent.Y, extent.Z)));
        return edge * 2 * radius / size;
    }

    /// <summary>Ниже какой доли (в долях движка) не рисовать; без списка — ниже последнего порога.</summary>
    public float CullIn(float radius, Vector3 extent) => Planned ? Part(Cull, radius, extent) : float.MaxValue;

    /// <summary>
    /// Какой уровень рисовать; -1 — не рисовать. part — в тех же долях, что InParts; now — уровень сейчас. cull — из CullIn:
    /// ниже последнего порога, но не ниже cull — последний уровень (по списку), иначе не рисуется (старое).
    /// </summary>
    public static int Level(ReadOnlySpan<float> parts, float part, int levels, int now, float cull = float.MaxValue)
    {
        for (int k = 0; k < parts.Length; k++)
            if (part >= parts[k] * (k < now || now < 0 ? Calm : 1f)) return Math.Min(k, levels - 1);
        return part >= cull ? levels - 1 : -1;
    }
}

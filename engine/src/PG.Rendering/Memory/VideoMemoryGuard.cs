using PG.Core;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace PG.Rendering.Memory;

/// <summary>
/// Защита от нехватки видеопамяти: свободно меньше черты — снизить качество на ступень и написать в «Консоль».
/// Ступени — от того, что берёт много памяти и мало заметно, к заметному. Назад качество само не поднимается: иначе
/// оно скакало бы вверх-вниз. Ступени держатся до перезапуска; игрок меняет качество — они ложатся поверх нового.
/// </summary>
public sealed class VideoMemoryGuard
{
    /// <summary>Одна ступень: что снижает и как.</summary>
    private sealed record Step(string Name, Func<Quality, Quality> Lower);

    private static readonly Step[] Ladder =
    [
        new("сглаживание", quality => quality.Antialiasing is "X8" or "X4" ? quality with { Antialiasing = "X2" } : quality),
        new("подробность Plasma", quality => quality with { PlasmaDetail = "Low" }),
        new("чёткость отражений", quality => quality.ReflectionLevel == "Full" ? quality with { ReflectionLevel = "Half" } : quality),
        new("тени", quality => quality.Shadows == "High" ? quality with { Shadows = "Low" } : quality),
        new("лучи в тумане", quality => quality.FogRays == "High" ? quality with { FogRays = "Low" } : quality),
        new("вода", quality => quality with { Water = "Low" }),
        new("сглаживание", quality => quality with { Antialiasing = "Off" }),
        new("отражения", quality => quality with { Reflections = false }),
        new("живой свет", quality => quality with { LiveLight = false }),
        new("разрешение", quality => quality.Upscaling is "Off" or "Quality" ? quality with { Upscaling = "Performance" } : quality),
    ];

    private readonly VideoMemoryPressure pressure = new();
    private int steps;
    private bool exhaustedSaid;

    /// <summary>Сколько ступеней уже пройдено.</summary>
    public int Steps => steps;

    /// <summary>Качество, которое просили, со всеми пройденными ступенями.</summary>
    public Quality Fit(Quality asked)
    {
        var result = asked;
        for (int index = 0; index < steps; index++)
            result = Ladder[index].Lower(result);
        return result;
    }

    /// <summary>
    /// Раз в кадр. true — пройдена новая ступень: качество надо применить заново (Fit от того, что просили).
    /// asked — качество, которое просили, чтобы пропускать ступени, которые ничего не меняют.
    /// </summary>
    public bool Watch(Quality asked)
    {
        long? free = VideoMemory.Free;
        double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        if (pressure.Judge(free, now) != MemoryVerdict.Lower) return false;
        var before = Fit(asked);
        while (steps < Ladder.Length)
        {
            var step = Ladder[steps];
            steps++;
            var after = step.Lower(before);
            if (after == before) continue;
            VideoMemory.Warn($"Мало видеопамяти (свободно {VideoMemory.Described(free)}): снижено качество — {step.Name}. " +
                             "Чтобы вернуть, закройте другие программы с 3D и перезапустите игру.");
            return true;
        }
        if (!exhaustedSaid)
            VideoMemory.Error($"Видеопамяти почти нет (свободно {VideoMemory.Described(free)}), а снижать качество больше некуда. " +
                              "Закройте другие программы с 3D: иначе видеокарта может упасть.");
        exhaustedSaid = true;
        return false;
    }
}

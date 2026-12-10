using PG.Core;

namespace PG;

/// <summary>
/// Общие числа управления из «Настроек проекта» → «Управление: настройки», как Input Settings: мёртвая зона стиков (от и до),
/// с какой силы нажатие считается кнопкой и при какой доле от неё отпускается, обычное время жестов. У назначения, действия
/// и жеста можно поставить своё — тогда берётся оно.
/// </summary>
public sealed record InputDefaults(float DeadzoneMin = .125f, float DeadzoneMax = .925f, float PressPoint = .5f, float ReleaseThreshold = .75f,
    float TapTime = .2f, float SlowTapTime = .5f, float HoldTime = .4f, float MultiTapDelay = .75f, float TapRadius = 5)
{
    /// <summary>Сейчас действуют. Меняются, когда редактор присылает настройки или игра читает их из сборки.</summary>
    public static InputDefaults Now { get; set; } = new();

    public static InputDefaults Read(ComponentReader c)
    {
        float min = Math.Clamp(c.Float("DeadzoneMin", c.Float("DefaultDeadzone", .125f)), 0, .95f);
        return new(min, Math.Clamp(c.Float("DeadzoneMax", .925f), min + .01f, 1), Math.Clamp(c.Float("PressPoint", .5f), .05f, 1),
            Math.Clamp(c.Float("ReleaseThreshold", .75f), .05f, 1), Time("TapTime", .2f), Time("SlowTapTime", .5f), Time("HoldTime", .4f),
            Time("MultiTapDelay", .75f), Math.Max(0, c.Float("TapRadius", 5)));
        float Time(string name, float usual) => Math.Max(.01f, c.Float(name, usual));
    }
}

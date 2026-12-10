using PG.Core;

namespace PG;

/// <summary>
/// Общие числа управления из «Настроек проекта» → «Управление: настройки»: мёртвая зона стиков, с какой силы нажатый курок
/// считается кнопкой, обычное время жестов. У назначения и действия можно поставить своё — тогда берётся оно.
/// </summary>
public sealed record InputDefaults(float Deadzone = .15f, float PressPoint = .5f, float HoldTime = .4f, float TapTime = .2f, float MultiTapDelay = .3f)
{
    /// <summary>Сейчас действуют. Меняются, когда редактор присылает настройки или игра читает их из сборки.</summary>
    public static InputDefaults Now { get; set; } = new();

    public static InputDefaults Read(ComponentReader c) => new(
        Math.Clamp(c.Float("DefaultDeadzone", .15f), 0, .95f), Math.Clamp(c.Float("PressPoint", .5f), .05f, 1),
        Math.Max(.01f, c.Float("HoldTime", .4f)), Math.Max(.01f, c.Float("TapTime", .2f)), Math.Max(.01f, c.Float("MultiTapDelay", .3f)));
}

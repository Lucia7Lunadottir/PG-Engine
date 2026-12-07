namespace PG;

/// <summary>Управление из кода игры: наборы действий, переназначение кнопок, вибрация. Срабатывает в начале следующего кадра.</summary>
public static class Controls
{
    private static InputActions? Input => World.Current?.Input;

    /// <summary>Включить только этот набор действий: <c>Controls.Use("Menu");</c></summary>
    public static void Use(string map) => Input?.Later(i =>
    {
        i.Enable(map, true);
        if (!i.Maps.Contains(map)) return;          // опечатка не отключит всё управление
        foreach (var other in i.Maps.Where(m => m != map).ToList()) i.Enable(other, false);
    });

    /// <summary>Включить или выключить набор, не трогая остальные.</summary>
    public static void Enable(string map, bool on = true) => Input?.Later(i => i.Enable(map, on));

    /// <summary>Включён ли набор.</summary>
    public static bool IsEnabled(string map) => Input?.Maps.Contains(map) == true;

    /// <summary>Чем вызвать действие на устройстве, которым играют: «Space», «A», «✕».</summary>
    public static string Label(string action) => Input?.Label(action) ?? "";

    /// <summary>Ждать от игрока новую кнопку для действия, на том устройстве, которым он играет. Escape отменяет.</summary>
    /// <param name="action">Имя действия.</param>
    /// <param name="part">Для четырёх клавиш — сторона: up, down, left, right.</param>
    public static void Rebind(string action, string part = "") => Input?.Later(i => i.Rebinds.Start(action, i.Now.Device != DeviceKind.Keyboard, part));

    /// <summary>Ждём новую кнопку.</summary>
    public static bool IsRebinding => Input?.Rebinds.Waiting == true;

    /// <summary>Больше не ждать новую кнопку.</summary>
    public static void CancelRebind() => Input?.Later(i => i.Rebinds.Stop());

    /// <summary>Вернуть все кнопки, как задумано.</summary>
    public static void ResetBindings() => Input?.Later(i => i.Rebinds.Reset());

    /// <summary>Вибрация геймпада, которым играют. Сила от 0 до 1.</summary>
    /// <param name="low">Тяжёлый мотор: взрыв.</param>
    /// <param name="high">Лёгкий мотор: щелчок.</param>
    /// <param name="seconds">Сколько длится.</param>
    public static void Rumble(float low, float high, float seconds) => Input?.Later(i => i.Rumble = (low, high, seconds));
}

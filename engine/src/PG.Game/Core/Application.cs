namespace PG;

/// <summary>Сама программа игры.</summary>
public static class Application
{
    /// <summary>Компания со страницы Game настроек проекта, как Application.companyName. Задаёт движок.</summary>
    public static string Company { get; internal set; } = "";

    /// <summary>Версия игры со страницы Game настроек проекта, как Application.version. Задаёт движок.</summary>
    public static string Version { get; internal set; } = "1.0";

    /// <summary>Выйти из игры. В редакторе — остановить её.</summary>
    public static void Quit() => Quitting?.Invoke();

    internal static event Action? Quitting;

    internal static void AddTo(GameCode code) => code.AddCall("Object", "Quit", "", static (_, _) => Quit());
}

namespace PG;

/// <summary>Сама программа игры.</summary>
public static class Application
{
    /// <summary>Выйти из игры. В редакторе — остановить её.</summary>
    public static void Quit() => Quitting?.Invoke();

    internal static event Action? Quitting;

    internal static void AddTo(GameCode code) => code.AddCall("Object", "Quit", "", static (_, _) => Quit());
}

namespace PG;

/// <summary>
/// Сообщения в «Консоль», как Debug.Log в Unity. Предупреждения и ошибки там выделены цветом.
/// В собранной игре всё это пишется в её журнал (Player.log).
/// </summary>
public static class Debug
{
    /// <summary>Так помечено начало строки: редактор узнаёт по нему предупреждение и ошибку.</summary>
    public const string WarningMark = "[Warning] ", ErrorMark = "[Error] ";

    public static void Log(object? message) => Console.WriteLine(message);

    public static void LogWarning(object? message) => Console.WriteLine(WarningMark + message);

    public static void LogError(object? message) => Console.WriteLine(ErrorMark + message);

    /// <summary>Условие не выполнено — ошибка в «Консоли». Игра при этом не останавливается.</summary>
    public static void Assert(bool condition, object? message = null)
    {
        if (!condition) LogError($"Assert: {message ?? "условие не выполнено"}");
    }
}

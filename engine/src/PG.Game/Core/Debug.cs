namespace PG;

/// <summary>
/// Сообщения в «Консоль». Предупреждения и ошибки там выделены цветом.
/// В собранной игре всё это пишется в её журнал (Player.log).
/// </summary>
public static class Debug
{
    /// <summary>Так помечено начало строки: редактор узнаёт по нему предупреждение и ошибку.</summary>
    public const string WarningMark = "[Warning] ", ErrorMark = "[Error] ";

    public static void Log(object? message) => Console.WriteLine(message);

    public static void LogWarning(object? message) => Console.WriteLine(WarningMark + message);

    public static void LogError(object? message) => Console.WriteLine(ErrorMark + message);

    /// <summary>Отрезок в мире, как Debug.DrawLine в Unity. duration — секунд; 0 — один кадр. Виден в окне игры и «Сцене».</summary>
    public static void DrawLine(System.Numerics.Vector3 start, System.Numerics.Vector3 end) => DebugDraw.Add(start, end, Color.white);

    public static void DrawLine(System.Numerics.Vector3 start, System.Numerics.Vector3 end, Color color, float duration = 0, bool depthTest = true) =>
        DebugDraw.Add(start, end, color, duration, !depthTest);

    /// <summary>Луч из точки: direction — и направление, и длина.</summary>
    public static void DrawRay(System.Numerics.Vector3 start, System.Numerics.Vector3 direction) => DrawLine(start, start + direction);

    public static void DrawRay(System.Numerics.Vector3 start, System.Numerics.Vector3 direction, Color color, float duration = 0, bool depthTest = true) =>
        DrawLine(start, start + direction, color, duration, depthTest);

    /// <summary>Условие не выполнено — ошибка в «Консоли». Игра при этом не останавливается.</summary>
    public static void Assert(bool condition, object? message = null)
    {
        if (!condition) LogError($"Assert: {message ?? "условие не выполнено"}");
    }
}

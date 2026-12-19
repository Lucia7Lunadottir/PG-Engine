namespace PG;

/// <summary>
/// Флаги сюжета: «поговорила с Твайлайт», «взяла ключ». Общие для всех диалогов, «Поведения» и кода:
/// <c>Story.SetFlag("Ключ")</c>, <c>if (Story.Flag("Ключ"))</c>. Новый запуск игры — флаги чистые.
/// </summary>
public static class Story
{
    private static readonly HashSet<string> flags = [];

    /// <summary>Флаг поменялся: имя и новое значение.</summary>
    public static event Action<string, bool>? FlagChanged;

    /// <summary>Все поставленные флаги.</summary>
    public static IReadOnlyCollection<string> Flags => flags;

    /// <summary>Стоит ли флаг. Пустое имя — стоит всегда (условие не задано).</summary>
    public static bool Flag(string name) => name.Length == 0 || flags.Contains(name);

    /// <summary>Поставить флаг или снять его.</summary>
    public static void SetFlag(string name, bool value = true)
    {
        if (name.Length == 0) return;
        bool changed = value ? flags.Add(name) : flags.Remove(name);
        if (changed) FlagChanged?.Invoke(name, value);
    }

    /// <summary>Новый запуск игры: все флаги сняты.</summary>
    internal static void Forget() => flags.Clear();
}

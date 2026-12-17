namespace PG.Pages;

/// <summary>
/// Сделать позже, по времени: «через 250 мс, если за это время не отменили». Проверяет хозяин окон после каждого события и
/// такта (ExtensionHost.Flush): после последнего действия такты идут ещё 400 мс, так что срок до этого — сработает.
/// </summary>
public static class UiLater
{
    private static readonly Dictionary<object, (DateTime When, Action Do)> waiting = [];

    /// <summary>Через after сделать act; тот же key заново — срок с начала (прошлое дело заменяется).</summary>
    public static void After(object key, TimeSpan after, Action act)
    {
        lock (waiting) waiting[key] = (DateTime.UtcNow + after, act);
    }

    public static void Cancel(object key)
    {
        lock (waiting) waiting.Remove(key);
    }

    /// <summary>Сделать всё, чей срок пришёл.</summary>
    public static void Run()
    {
        List<Action> due = [];
        lock (waiting)
        {
            var now = DateTime.UtcNow;
            foreach (var (key, (when, act)) in waiting.ToArray())
            {
                if (when > now) continue;
                waiting.Remove(key);
                due.Add(act);
            }
        }
        foreach (var act in due) act();
    }
}

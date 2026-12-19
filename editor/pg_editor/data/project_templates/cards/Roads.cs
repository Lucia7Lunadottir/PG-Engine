using System.Collections.Concurrent;
using PG;

/// <summary>Все связи Edge сцены: кто с кем связан. Система раз в кадр записывает каждую связь.</summary>
public static class Roads
{
    private static readonly ConcurrentDictionary<ObjectLink, (ObjectLink From, ObjectLink To)> all = new();

    [System]
    public static void Note(ObjectLink self, in Edge edge)
    {
        all[self] = (edge.From, edge.To);
    }

    /// <summary>Новая игра: связи прошлой забыть (их снова запишет Note).</summary>
    public static void Forget() => all.Clear();

    /// <summary>Есть ли связь между a и b (в любую сторону).</summary>
    public static bool Link(ObjectLink a, ObjectLink b)
    {
        foreach (var road in all.Values)
            if (road.From.Is(a) && road.To.Is(b) || road.From.Is(b) && road.To.Is(a))
                return true;
        return false;
    }
}

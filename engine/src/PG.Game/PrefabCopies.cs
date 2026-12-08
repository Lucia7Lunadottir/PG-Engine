using System.Collections.Concurrent;

namespace PG;

/// <summary>
/// Копии префабов служат много раз: убранная ждёт следующего Instantiate. Поэтому стрельба не создаёт мусора.
/// Просить копию можно из любого потока, возвращает их мир в конце кадра.
/// </summary>
public sealed class PrefabCopies
{
    private const int MaxWaiting = 1024;        // столько копий одного префаба хватит любому бою

    private sealed class Copy(string prefab)
    {
        public readonly string Prefab = prefab;
        public int Life = 1;
    }

    private readonly ConcurrentDictionary<string, Copy> all = new();
    private readonly ConcurrentDictionary<string, ConcurrentQueue<string>> waiting = new();

    /// <summary>id для новой копии: свободный или новый.</summary>
    internal string Take(string prefab)
    {
        if (waiting.TryGetValue(prefab, out var queue) && queue.TryDequeue(out var ready)) return ready;
        var id = Guid.NewGuid().ToString("N")[..12];
        all[id] = new Copy(prefab);
        return id;
    }

    /// <summary>Старые ссылки на прошлую жизнь копии новую не увидят.</summary>
    internal int LifeOf(string id) => all.TryGetValue(id, out var copy) ? copy.Life : -1;

    internal void Return(string id)
    {
        if (!all.TryGetValue(id, out var copy)) return;
        copy.Life++;
        var queue = waiting.GetOrAdd(copy.Prefab, static _ => new());
        if (queue.Count < MaxWaiting) queue.Enqueue(id);
        else all.TryRemove(id, out _);
    }
}

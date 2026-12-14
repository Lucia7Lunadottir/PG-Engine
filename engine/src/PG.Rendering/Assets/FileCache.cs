using PG.Core;
namespace PG.Rendering.Assets;

/// <summary>Загруженные файлы. Помнит время файла, чтобы заметить, что его пересохранили.</summary>
public sealed class FileCache<T>(ProjectFiles files, Func<string, string, T?> load) where T : class
{
    private readonly Dictionary<string, (T? Value, DateTime Time)> loaded = [];

    /// <summary>null, если файла нет или он испорчен. load получает имя и полный путь.</summary>
    public T? Get(string name)
    {
        if (loaded.TryGetValue(name, out var known)) return known.Value;
        T? value = null;
        var path = files.Find(name);
        if (path is not null)
        {
            try
            {
                value = load(name, path);
            }
            catch (Exception e)     // чужой файл может быть испорчен как угодно, движок из-за него падать не должен
            {
                Console.Error.WriteLine($"{name}: {e.Message}");
            }
        }
        loaded[name] = (value, TimeOf(path));
        return value;
    }

    /// <summary>Забыть всё, чего нет в списке нужного. Возвращает забытое.</summary>
    public List<T> Keep(IReadOnlySet<string> needed)
    {
        var gone = loaded.Where(p => !needed.Contains(p.Key)).ToList();
        foreach (var (name, _) in gone) loaded.Remove(name);
        return gone.Select(p => p.Value.Value).OfType<T>().ToList();
    }

    public void Forget(string name) => loaded.Remove(name);

    /// <summary>Уже загруженное, не загружая заново; null — ещё не загружали.</summary>
    public T? Peek(string name) => loaded.TryGetValue(name, out var known) ? known.Value : null;

    public void Clear() => loaded.Clear();

    /// <summary>Забыть файлы, которые изменились на диске. true, если такие были.</summary>
    public bool ForgetChanged()
    {
        var stale = loaded.Where(pair => TimeOf(files.Find(pair.Key)) != pair.Value.Time).Select(pair => pair.Key).ToList();
        stale.ForEach(Forget);
        return stale.Count > 0;
    }

    private static DateTime TimeOf(string? path) => path is null ? default : GameFiles.Time(path);
}

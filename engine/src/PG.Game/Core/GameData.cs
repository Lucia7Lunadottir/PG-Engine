using System.Collections.Concurrent;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>
/// Данные в файле .pgdata, как ScriptableObject. Класс пишут в Scripts: <c>public sealed class EnemyData : GameData</c>.
/// Один файл — один экземпляр на всю игру. Правки в редакторе видны прямо во время игры.
/// </summary>
public abstract class GameData
{
    /// <summary>Файл в проекте.</summary>
    public string Path { get; internal set; } = "";
}

/// <summary>Ссылка на файл .pgdata. В «Свойствах» — поле, куда его перетаскивают. В коде: <c>Stats.Value.Health</c>.</summary>
[AssetFiles("pgdata")]
public readonly struct DataLink<T>(string path) : IAssetLink where T : GameData, new()
{
    private static readonly T Empty = new();

    public string Path => path ?? "";

    /// <summary>Файл выбран и подходит.</summary>
    public bool Exists => World.Current?.Data.Find(path) is T;

    /// <summary>Данные. Файл не выбран — значения по умолчанию.</summary>
    public T Value => World.Current?.Data.Find(path) as T ?? Empty;
}

/// <summary>Загруженные файлы данных.</summary>
public sealed class DataStore(IReadOnlyDictionary<string, Type> types)
{
    private readonly ConcurrentDictionary<string, GameData?> loaded = new();       // системы игры работают в нескольких потоках

    /// <summary>Откуда читать файл.</summary>
    public Func<string, JsonElement?> Read { get; set; } = _ => null;

    public GameData? Find(string? path) => path is not { Length: > 0 } ? null : loaded.TryGetValue(path, out var found) ? found : loaded.GetOrAdd(path, Load);

    private GameData? Load(string path) => Read(path) is { } json ? Make(path, json) : null;

    private GameData? Make(string path, JsonElement json)
    {
        if (!types.TryGetValue(new ComponentReader(json).Text("type", ""), out var type)) return null;
        var data = (GameData)Activator.CreateInstance(type)!;
        data.Path = path;
        Fill(data, json);
        return data;
    }

    private static void Fill(GameData data, JsonElement json)
    {
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("values", out var values))
            ScriptFields.Fill(data, new ComponentReader(values));
    }

    /// <summary>Файл поправили в редакторе: меняется тот же экземпляр, игра видит новое сразу.</summary>
    public void Change(string path, JsonElement json)
    {
        if (loaded.TryGetValue(path, out var old) && old is not null && types.GetValueOrDefault(new ComponentReader(json).Text("type", "")) == old.GetType())
            Fill(old, json);
        else loaded[path] = Make(path, json);
    }
}

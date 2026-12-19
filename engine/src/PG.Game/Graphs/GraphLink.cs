using System.Collections.Concurrent;
using System.Text.Json;
using PG.Core;

namespace PG;

/// <summary>
/// Ссылка на файл графа своего вида. В «Свойствах» — поле, куда его перетаскивают (файлы только этого вида);
/// в коде — <c>Talk.Value.First&lt;DialogueGraph.Start&gt;()</c>. Файл читается один раз на игру.
/// </summary>
public readonly struct GraphLink<T>(string path) : IAssetLink where T : NodeGraph, new()
{
    private static readonly T Empty = new();

    public string Path => path ?? "";

    /// <summary>Файл выбран и читается.</summary>
    public bool Exists => World.Current?.Graphs.Find<T>(Path) is not null;

    /// <summary>Граф. Файл не выбран или не читается — пустой граф (без узлов).</summary>
    public T Value => World.Current?.Graphs.Find<T>(Path) ?? Empty;
}

/// <summary>Прочитанные графы игры.</summary>
public sealed class GraphStore(Func<string, JsonElement?> read)
{
    private readonly ConcurrentDictionary<string, NodeGraph?> loaded = new();       // системы игры работают в нескольких потоках

    public T? Find<T>(string path) where T : NodeGraph, new()
    {
        if (path is not { Length: > 0 }) return null;
        return loaded.GetOrAdd(path, key => read(key) is { } json ? NodeGraph.Read<T>(key, json) : null) as T;
    }

    /// <summary>Файл поправили в редакторе: следующий Find прочитает его заново.</summary>
    public void Forget(string path) => loaded.TryRemove(path, out _);
}

/// <summary>Свои виды графов: найдены в коде игры и движка.</summary>
public static class GraphKinds
{
    /// <summary>Расширение файла вида без точки: из [GraphKind(File = …)] или "pg" + имя класса маленькими буквами.</summary>
    public static string FileOf(Type graph)
    {
        var about = Attribute.GetCustomAttribute(graph, typeof(GraphKindAttribute)) as GraphKindAttribute;
        return about?.File is { Length: > 0 } own ? own.TrimStart('.') : "pg" + graph.Name.ToLowerInvariant();
    }

    /// <summary>Вид графа: наследник NodeGraph с [GraphKind] и конструктором без параметров.</summary>
    public static bool IsKind(Type type) =>
        !type.IsAbstract && type.IsSubclassOf(typeof(NodeGraph)) && type.GetConstructor(Type.EmptyTypes) is not null
        && Attribute.IsDefined(type, typeof(GraphKindAttribute));
}

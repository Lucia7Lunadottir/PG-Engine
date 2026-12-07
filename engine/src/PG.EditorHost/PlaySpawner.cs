using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Core;

namespace PG.EditorHost;

/// <summary>Находит префабы и готовит их копии для идущей игры.</summary>
public sealed class PlaySpawner(Func<string?> folder, Messages messages)
{
    private readonly Dictionary<string, JsonElement?> known = [];
    private readonly HashSet<string> told = [];

    /// <summary>Префабы, открытые в редакторе: они новее файлов.</summary>
    public void Use(JsonElement prefabs)
    {
        if (prefabs.ValueKind != JsonValueKind.Object) return;
        foreach (var p in prefabs.EnumerateObject()) known[p.Name] = p.Value.ValueKind == JsonValueKind.Object ? p.Value.Clone() : null;
    }

    /// <summary>Все копии разом: {id: запись}.</summary>
    public JsonObject Make(IEnumerable<SpawnOrder> orders)
    {
        var all = new JsonObject();
        foreach (var order in orders)
        {
            if (Find(order.Prefab) is { } prefab && PrefabCopy.Make(prefab, order.Id, order.Position) is { } copy)
                foreach (var (id, record) in copy.ToList())
                {
                    copy.Remove(id);
                    all[id] = record;
                }
            else if (told.Add(order.Prefab)) messages.Send(new { type = "error", key = "prefab.bad", text = order.Prefab });
        }
        return all;
    }

    private JsonElement? Find(string name)
    {
        if (known.TryGetValue(name, out var found)) return found;
        var files = new PG.Rendering.Assets.ProjectFiles();
        if (folder() is { } home) files.Open(home);
        try
        {
            if (files.Find(name) is { } path)
            {
                using var json = JsonDocument.Parse(File.ReadAllBytes(path));
                return known[name] = json.RootElement.Clone();
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{name}: {e.Message}");
        }
        return known[name] = null;
    }
}

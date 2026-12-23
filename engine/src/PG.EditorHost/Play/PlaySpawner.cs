using System.Text.Json;
using PG.Core;

namespace PG.EditorHost;

/// <summary>Находит префабы и файлы данных для идущей игры.</summary>
public sealed class PlaySpawner(Func<string?> folder, Messages messages)
{
    private readonly Dictionary<string, JsonElement?> known = [];
    private readonly HashSet<string> told = [];
    private readonly Dictionary<string, SpawnCopy> copies = [];
    private readonly HashSet<string> simple = [];

    /// <summary>Префабы, открытые в редакторе: они новее файлов.</summary>
    public void Use(JsonElement prefabs)
    {
        if (prefabs.ValueKind != JsonValueKind.Object) return;
        copies.Clear();         // префаб могли изменить
        lock (known)
            foreach (var p in prefabs.EnumerateObject())
                known[p.Name] = p.Value.ValueKind == JsonValueKind.Object ? p.Value.Clone() : null;
    }

    /// <summary>Копия для этого заказа; в прошлый раз сделанная берётся готовой. null — префаба нет.</summary>
    public SpawnCopy? Get(in SpawnOrder order)
    {
        if (copies.TryGetValue(order.Id, out var ready)) return ready;
        if (Find(order.Prefab) is not { } prefab || PrefabCopy.Make(prefab, order.Id, order.Position) is not { } made)
        {
            if (told.Add(order.Prefab))
                messages.Send(new { type = "error", key = "prefab.bad", text = order.Prefab });
            return null;
        }
        var copy = new SpawnCopy(JsonSerializer.SerializeToElement(made), order.Id);
        if (!copy.Simple) return copy;
        copies[order.Id] = copy;
        foreach (var id in copy.Ids) simple.Add(id);
        return copy;
    }

    /// <summary>Часть простой копии: её можно не выбрасывать, а спрятать.</summary>
    public bool Keeps(string id) => simple.Contains(id);

    /// <summary>Содержимое файла проекта; null — нет или испорчен.</summary>
    public JsonElement? Find(string name)
    {
        lock (known) return known.TryGetValue(name, out var found) ? found : known[name] = Read(name);      // данные просят из разных потоков
    }

    private JsonElement? Read(string name)
    {
        var files = new PG.Rendering.Assets.ProjectFiles();
        if (folder() is { } home) files.Open(home);
        try
        {
            if (files.Find(name) is { } path)
            {
                using var json = JsonDocument.Parse(GameFiles.ReadAllBytes(path));
                return json.RootElement.Clone();
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{name}: {e.Message}");
        }
        return null;
    }
}

/// <summary>Готовая копия префаба.</summary>
public sealed class SpawnCopy
{
    /// <summary>От места этих частей зависят соседи или камера: такую копию каждый раз собираем заново.</summary>
    private static readonly string[] Complex = ["Terrain", "Sky", "VolumetricFog", "Clouds", "PostProcessing", "Light", "Camera", "VirtualCamera", "CameraManager", "TargetGroup", "CameraPath", .. PG.Simulation.JointReader.Names];

    public SpawnCopy(JsonElement json, string root)
    {
        Json = json;
        Ids = [.. json.EnumerateObject().Select(p => p.Name)];
        Records = [.. json.EnumerateObject().Select(p => EntityRecord.Parse(p.Value))];
        // тело ребёнка привязано к месту корня, а оно каждый раз другое
        Simple = Records.Select((r, i) => (r, Ids[i])).All(p => !Complex.Any(p.r.Components.ContainsKey) && (p.Item2 == root || !p.r.Components.ContainsKey("Collider")));
        Character = [.. Records.Select(r => Characters.Bodies.Any(r.Components.ContainsKey))];
    }

    public JsonElement Json { get; }
    public string[] Ids { get; }
    public EntityRecord[] Records { get; }
    public bool[] Character { get; }
    public bool Simple { get; }
}

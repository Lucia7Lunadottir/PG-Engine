using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>Одна копия префаба в сцене.</summary>
public sealed class PrefabInstance
{
    private readonly Document doc;

    public PrefabInstance(Document doc, string root)
    {
        this.doc = doc;
        Root = root;
        Path = Prefabs.Text(Prefabs.Scene(doc)[root]!["source"]!["prefab"])!;
    }

    public string Root { get; }

    public string Path { get; }

    public JsonObject Prefab => (JsonObject)doc.Data["prefabs"][Path]!;

    private JsonObject Items => (JsonObject)Prefab["items"]!;

    private string PrefabRoot => Prefabs.Text(Prefab["root"])!;

    /// <summary>{id в образце: id в сцене} и добавленные вручную объекты.</summary>
    public (Dictionary<string, string> Known, List<string> Extra) Members()
    {
        var scene = Prefabs.Scene(doc);
        var known = new Dictionary<string, string>();
        var extra = new List<string>();
        foreach (var i in Sections.All["scene"].WithDependents(scene, [Root]))
        {
            var source = scene[i]!["source"] as JsonObject;
            var inner = source is not null && Prefabs.Text(source["prefab"]) == Path ? Prefabs.Text(source["id"]) : null;
            if (inner is not null && Items.ContainsKey(inner) && !known.ContainsKey(inner) && (inner != PrefabRoot || i == Root)) known[inner] = i;
            else extra.Add(i);
        }
        known[PrefabRoot] = Root;
        return (known, extra.Where(i => i != Root).ToList());
    }

    /// <summary>Запись без того, что у каждой копии своё (у корня — и без имени и места).</summary>
    public JsonObject Comparable(string inner, JsonObject item)
    {
        var result = new JsonObject();
        foreach (var (k, v) in item)
            if (!Prefabs.OwnKeys.Contains(k)) result[k] = v?.DeepClone();
        if (inner == PrefabRoot)
        {
            result.Remove("name");
            if (result["components"]?["Transform"] is JsonObject transform)
                foreach (var key in Prefabs.Place) transform.Remove(key);
        }
        return result;
    }

    public bool IsModified()
    {
        var (known, extra) = Members();
        var scene = Prefabs.Scene(doc);
        return extra.Count > 0 || !known.Keys.ToHashSet().SetEquals(Items.Select(e => e.Key))
            || known.Any(p => !JsonNode.DeepEquals(Comparable(p.Key, (JsonObject)scene[p.Value]!), Comparable(p.Key, (JsonObject)Items[p.Key]!)));
    }

    /// <summary>Правки сцены, переводящие эту копию с нынешнего образца на fresh.</summary>
    public Dictionary<string, JsonObject?> ChangesFor(JsonObject fresh)
    {
        var scene = Prefabs.Scene(doc);
        var old = Items;
        var (known, _) = Members();
        var deletedHere = old.Select(e => e.Key).Where(k => !known.ContainsKey(k)).ToHashSet();
        var freshItems = (JsonObject)fresh["items"]!;
        var ids = new Dictionary<string, string>(known);
        foreach (var (p, _) in freshItems)
            if (!known.ContainsKey(p) && !deletedHere.Contains(p)) ids[p] = Document.NewId();
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var (inner, node) in freshItems)
        {
            var record = (JsonObject)node!;
            if (known.TryGetValue(inner, out var i))
            {
                var merged = Prefabs.Merge((true, Comparable(inner, (JsonObject)old[inner]!)), (true, Comparable(inner, record)), (true, Comparable(inner, (JsonObject)scene[i]!)));
                changes[i] = Prefabs.PutBack((JsonObject)scene[i]!, (JsonObject)merged.Value!);
            }
            else if (ids.TryGetValue(inner, out var made) && Prefabs.Text(record["parent"]) is { } parent && ids.TryGetValue(parent, out var newParent))
            {
                var copy = (JsonObject)record.DeepClone();
                copy["parent"] = newParent;
                copy["source"] = new JsonObject { ["prefab"] = Path, ["id"] = inner };
                changes[made] = copy;
            }
        }
        var removed = known.Where(p => !freshItems.ContainsKey(p.Key)).Select(p => p.Value);
        foreach (var gone in Sections.All["scene"].WithDependents(scene, removed)) changes[gone] = null;
        return changes;
    }
}

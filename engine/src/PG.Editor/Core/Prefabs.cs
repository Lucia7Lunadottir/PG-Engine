using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>Нельзя: текст — ключ перевода (prefab.folder, prefab.nested).</summary>
public sealed class PrefabException(string key) : Exception(key);

/// <summary>
/// Префабы: образец и его копии в сцене (перенос с editor core/prefabs.py). Копия — обычные объекты с пометкой
/// source: {"prefab": путь, "id": кто это в образце}. Образец лежит в разделе prefabs, поэтому правки префаба тоже
/// отменяются по Ctrl+Z. Образец изменился — в копиях меняется всё, кроме того, что в них поправили вручную.
/// </summary>
public static class Prefabs
{
    /// <summary>Место в дереве у каждой копии своё.</summary>
    internal static readonly string[] OwnKeys = ["parent", "order", "source"];

    /// <summary>Корень копии стоит там, куда его поставили.</summary>
    internal static readonly string[] Place = ["Position", "Rotation"];

    internal static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    internal static JsonObject Scene(Document doc) => doc.Data["scene"];

    /// <summary>Трёхсторонне: нетронутое в mine получает новое значение, тронутое остаётся. Нет значения — null в Missing.</summary>
    internal static (bool Has, JsonNode? Value) Merge((bool Has, JsonNode? Value) @base, (bool Has, JsonNode? Value) @new, (bool Has, JsonNode? Value) mine)
    {
        if (@base is { Has: true, Value: JsonObject b } && @new is { Has: true, Value: JsonObject n } && mine is { Has: true, Value: JsonObject m })
        {
            var result = new JsonObject();
            foreach (var key in m.Select(e => e.Key).Concat(n.Select(e => e.Key).Where(k => !m.ContainsKey(k))).ToList())
            {
                var merged = Merge(Get(b, key), Get(n, key), Get(m, key));
                if (merged.Has) result[key] = merged.Value;
            }
            return (true, result);
        }
        var same = mine.Has == @base.Has && (!mine.Has || JsonNode.DeepEquals(mine.Value, @base.Value));
        var chosen = same ? @new : mine;
        return (chosen.Has, chosen.Value?.DeepClone());
    }

    private static (bool, JsonNode?) Get(JsonObject o, string key) => o.TryGetPropertyValue(key, out var v) ? (true, v) : (false, null);

    /// <summary>Вернуть в запись сравнённую часть, сохранив своё место.</summary>
    internal static JsonObject PutBack(JsonObject item, JsonObject compared)
    {
        var result = (JsonObject)item.DeepClone();
        foreach (var (k, v) in compared)
            if (k != "components") result[k] = v?.DeepClone();
        result["components"] = compared["components"]?.DeepClone();
        if (item["components"]?["Transform"] is JsonObject mine && result["components"]?["Transform"] is JsonObject transform)
            foreach (var key in Place)
                if (mine.ContainsKey(key) && !transform.ContainsKey(key)) transform[key] = mine[key]?.DeepClone();
        return result;
    }

    // --- поиск копий --------------------------------------------------------------------------------
    public static bool IsRoot(Document doc, string id)
    {
        if (Scene(doc)[id]?["source"] is not JsonObject source || Text(source["prefab"]) is not { } path) return false;
        return doc.Data["prefabs"][path] is JsonObject prefab && Text(source["id"]) == Text(prefab["root"]);
    }

    /// <summary>Копия, в которую входит объект, или null.</summary>
    public static PrefabInstance? Find(Document doc, string? id)
    {
        var scene = Scene(doc);
        while (id is not null && scene.ContainsKey(id))
        {
            if (IsRoot(doc, id)) return new PrefabInstance(doc, id);
            id = Text(scene[id]!["parent"]);
        }
        return null;
    }

    public static List<PrefabInstance> Instances(Document doc, string path) =>
        [.. Scene(doc).Select(e => e.Key).Where(i => IsRoot(doc, i) && Text(Scene(doc)[i]!["source"]!["prefab"]) == path).Select(i => new PrefabInstance(doc, i))];

    // --- действия -----------------------------------------------------------------------------------
    /// <summary>Образец из объектов сцены; ids: {id в сцене: id в образце}.</summary>
    private static JsonObject Snapshot(JsonObject scene, string root, IReadOnlyDictionary<string, string> ids)
    {
        var items = new JsonObject();
        foreach (var (i, inner) in ids)
        {
            var record = new JsonObject();
            foreach (var (k, v) in (JsonObject)scene[i]!)
                if (k != "source") record[k] = v?.DeepClone();
            record["parent"] = i != root ? ids[Text(record["parent"])!] : null;
            items[inner] = record;
        }
        return new JsonObject { ["root"] = ids[root], ["items"] = items };
    }

    private static JsonObject WithSource(JsonObject record, string path, string inner)
    {
        var copy = (JsonObject)record.DeepClone();
        copy["source"] = new JsonObject { ["prefab"] = path, ["id"] = inner };
        return copy;
    }

    /// <summary>Сделать объект префабом; сам он становится первой копией.</summary>
    public static void Create(Document doc, string root, string path)
    {
        var scene = Scene(doc);
        var members = Sections.All["scene"].WithDependents(scene, [root]);
        if (scene[root]!["folder"] is JsonValue f && f.TryGetValue<bool>(out var folder) && folder) throw new PrefabException("prefab.folder");
        if (Find(doc, root) is not null || members.Any(i => IsRoot(doc, i))) throw new PrefabException("prefab.nested");
        var ids = members.ToDictionary(i => i, _ => Document.NewId());
        var content = Snapshot(scene, root, ids);
        doc.Undo.BeginMacro("prefab.create");
        doc.Edit("prefab.create", "prefabs", new Dictionary<string, JsonObject?> { [path] = content });
        doc.Edit("prefab.create", "scene", ids.ToDictionary(p => p.Key, p => (JsonObject?)WithSource(doc.Copy("scene", p.Key), path, p.Value)));
        doc.Undo.EndMacro();
    }

    /// <summary>Поставить копию в сцену (position — место корня). Возвращает id корня копии.</summary>
    public static string Instantiate(Document doc, string path, JsonObject content, double[]? position = null)
    {
        var items = (JsonObject)content["items"]!;
        var ids = items.ToDictionary(e => e.Key, _ => Document.NewId());
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var (inner, node) in items)
        {
            var record = WithSource((JsonObject)node!, path, inner);
            record["parent"] = Text(node!["parent"]) is { } p && ids.TryGetValue(p, out var mapped) ? mapped : null;
            changes[ids[inner]] = record;
        }
        var root = ids[Text(content["root"])!];
        var top = changes[root]!;
        double order = doc.NextOrder("scene");
        top["order"] = order % 1 == 0 ? (long)order : order;
        if (position is not null)
            top["components"]!["Transform"]!["Position"] = new JsonArray([.. position.Select(v => (JsonNode)Math.Round(v, 5))]);
        doc.Undo.BeginMacro("prefab.place");
        if (!JsonNode.DeepEquals(doc.Data["prefabs"][path], content)) Update(doc, path, content);
        doc.Edit("prefab.place", "scene", changes);
        doc.Undo.EndMacro();
        doc.Select("scene", [root]);
        return root;
    }

    /// <summary>Новый образец: обновить все копии в сцене.</summary>
    public static void Update(Document doc, string path, JsonObject content)
    {
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var instance in Instances(doc, path))
            foreach (var (k, v) in instance.ChangesFor(content)) changes[k] = v;
        doc.Undo.BeginMacro("prefab.update");
        doc.Edit("prefab.update", "prefabs", new Dictionary<string, JsonObject?> { [path] = (JsonObject)content.DeepClone() });
        doc.Edit("prefab.update", "scene", changes);
        doc.Undo.EndMacro();
    }

    /// <summary>Изменения этой копии — в образец, а оттуда во все остальные.</summary>
    public static void Apply(Document doc, string id)
    {
        if (Find(doc, id) is not { } instance) return;
        var scene = Scene(doc);
        var (known, extra) = instance.Members();
        if (extra.Any(i => IsRoot(doc, i))) throw new PrefabException("prefab.nested");
        var ids = known.ToDictionary(p => p.Value, p => p.Key);
        foreach (var i in extra) ids[i] = Document.NewId();
        var content = Snapshot(scene, instance.Root, ids);
        var oldRoot = (JsonObject)instance.Prefab["items"]![Text(instance.Prefab["root"])!]!;
        var newRoot = (JsonObject)content["items"]![Text(content["root"])!]!;
        newRoot["name"] = oldRoot["name"]?.DeepClone();
        newRoot["order"] = oldRoot["order"]?.DeepClone();
        foreach (var key in Place)
            if (newRoot["components"]?["Transform"] is JsonObject t) t[key] = oldRoot["components"]?["Transform"]?[key]?.DeepClone();
        doc.Undo.BeginMacro("prefab.apply");
        doc.Edit("prefab.apply", "scene", extra.ToDictionary(i => i, i => (JsonObject?)WithSource(doc.Copy("scene", i), instance.Path, ids[i])));
        UpdateOthers(doc, instance, content);
        doc.Undo.EndMacro();
    }

    private static void UpdateOthers(Document doc, PrefabInstance instance, JsonObject content)
    {
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var other in Instances(doc, instance.Path))
            if (other.Root != instance.Root)
                foreach (var (k, v) in other.ChangesFor(content)) changes[k] = v;
        doc.Edit("prefab.apply", "prefabs", new Dictionary<string, JsonObject?> { [instance.Path] = content });
        doc.Edit("prefab.apply", "scene", changes);
    }

    /// <summary>Вернуть копию к образцу. Добавленные в неё объекты остаются.</summary>
    public static void Revert(Document doc, string id)
    {
        if (Find(doc, id) is not { } instance) return;
        var scene = Scene(doc);
        var (known, _) = instance.Members();
        var items = (JsonObject)instance.Prefab["items"]!;
        var root = Text(instance.Prefab["root"])!;
        var ids = items.ToDictionary(e => e.Key, e => known.GetValueOrDefault(e.Key) ?? Document.NewId());
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var (inner, node) in items)
        {
            var record = (JsonObject)node!;
            var i = ids[inner];
            if (known.ContainsKey(inner))
            {
                var back = PutBack((JsonObject)scene[i]!, instance.Comparable(inner, record));
                if (inner != root)
                {
                    back["components"] = record["components"]?.DeepClone();
                    back["parent"] = ids[Text(record["parent"])!];
                }
                changes[i] = back;
            }
            else
            {
                var copy = WithSource(record, instance.Path, inner);
                copy["parent"] = ids[Text(record["parent"])!];
                changes[i] = copy;
            }
        }
        doc.Edit("prefab.revert", "scene", changes);
    }

    /// <summary>Отвязать копию от префаба: дальше это обычные объекты.</summary>
    public static void Unpack(Document doc, string id)
    {
        if (Find(doc, id) is not { } instance) return;
        var (known, _) = instance.Members();
        doc.Edit("prefab.unpack", "scene", known.Values.ToDictionary(i => i, i =>
        {
            var copy = doc.Copy("scene", i);
            copy.Remove("source");
            return (JsonObject?)copy;
        }));
    }
}

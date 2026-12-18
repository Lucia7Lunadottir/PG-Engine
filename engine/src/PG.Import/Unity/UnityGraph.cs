using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Import.Unity;

/// <summary>Запись Unity после раскрытия: вид (1 — объект, 4 — место, 114 — скрипт…), данные и все (файл, номер) на всех уровнях вложенности.</summary>
public sealed class UnityNode(string kind, JsonObject data, IEnumerable<(string Guid, long Id)> sources)
{
    public string Kind { get; } = kind;
    public JsonObject Data { get; set; } = data;
    public HashSet<(string Guid, long Id)> Sources { get; } = [.. sources];
}

/// <summary>
/// Файл Unity (сцена или префаб) со всеми вложенными префабами: раскрыты, правки поверх, удалённое убрано.
/// Раскрытый объект получает номер «номер вставки XOR номер в префабе». Внешний файл упоминает объекты вставки заглушками
/// (stripped): какой это объект — говорят вставка и пара (файл префаба, номер в нём); все ссылки на заглушку переводятся на
/// раскрытый объект. Модель (FBX) Unity вставляет как префаб; её внутренности в файле не описаны — она один объект с моделью.
/// Python-предшественник: core/unity/unity_graph.py.
/// </summary>
public sealed partial class UnityGraph(Func<string, string?> find)
{
    public const long Mask = long.MaxValue;
    public const string Instance = "1001", Object = "1", Place = "4", Rect = "224";
    /// <summary>Не вид Unity: объект — вставленная модель (FBX), в Data["guid"] её файл.</summary>
    public const string Model = "model";
    /// <summary>Так Unity нумерует корень модели.</summary>
    public const long ModelObject = 919132149155446097, ModelPlace = -8679921383154817045;

    [GeneratedRegex(@"^--- !u!(\d+) &(-?\d+)([^\n]*)\n[^\n]*\n", RegexOptions.Multiline)]
    private static partial Regex Header();

    [GeneratedRegex(@"^m_Materials\.Array\.data\[(\d+)\]$")]
    private static partial Regex PartMaterial();

    [GeneratedRegex(@"^data\[(\d+)\]$")]
    private static partial Regex Index();

    private readonly Dictionary<string, Dictionary<long, UnityNode>> cache = [];

    /// <summary>Номер записи из ссылки {fileID: …}; 0 — ссылки нет.</summary>
    public static long Ref(JsonNode? value) => value is JsonObject o ? Long(o["fileID"]) : 0;

    private static long Long(JsonNode? value) => long.TryParse(UnityYaml.Text(value), out var n) ? n : 0;

    public Dictionary<long, UnityNode> Load(string path, string guid = "")
    {
        if (!cache.TryGetValue(path, out var nodes))
        {
            cache[path] = [];               // от циклов: префаб внутри самого себя
            cache[path] = nodes = Read(path, guid);
        }
        return nodes;
    }

    private Dictionary<long, UnityNode> Read(string path, string guid)
    {
        var nodes = new Dictionary<long, UnityNode>();
        var instances = new List<(long Number, JsonObject Data)>();
        var stubs = new List<(string Kind, long Number, JsonObject Data)>();
        var text = File.ReadAllText(path);
        var marks = Header().Matches(text);
        for (int n = 0; n < marks.Count; n++)
        {
            var mark = marks[n];
            int end = n + 1 < marks.Count ? marks[n + 1].Index : text.Length;
            var body = UnityYaml.Parse(text[(mark.Index + mark.Length)..end]) as JsonObject ?? [];
            var (kind, number) = (mark.Groups[1].Value, long.Parse(mark.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
            if (kind == Instance) instances.Add((number, body));
            else if (mark.Groups[3].Value.Contains("stripped")) stubs.Add((kind, number, body));
            else nodes[number] = new UnityNode(kind, body, [(guid, number)]);
        }
        var indexes = new Dictionary<long, Dictionary<(string, long), long>>();
        var models = new Dictionary<long, (long Object, long Place)>();
        foreach (var (number, data) in instances) indexes[number] = Expand(nodes, number, data, guid, models);
        var alias = Stubs(stubs, indexes, models);
        if (alias.Count > 0)
            foreach (var node in nodes.Values) node.Data = (JsonObject)Alias(node.Data, alias)!;
        foreach (var (number, data) in instances) PlaceAdded(nodes, indexes[number], data);
        return nodes;
    }

    /// <summary>Номер заглушки → номер раскрытого объекта.</summary>
    private static Dictionary<long, long> Stubs(List<(string Kind, long Number, JsonObject Data)> stubs, Dictionary<long, Dictionary<(string, long), long>> indexes,
        Dictionary<long, (long Object, long Place)> models)
    {
        var alias = new Dictionary<long, long>();
        foreach (var (kind, number, data) in stubs)
        {
            var source = data["m_CorrespondingSourceObject"] as JsonObject ?? [];
            long instance = Ref(data["m_PrefabInstance"]);
            long? found = indexes.TryGetValue(instance, out var index) && index.TryGetValue((UnityYaml.Text(source["guid"]), Long(source["fileID"])), out var at) ? at : null;
            if (found is null && models.TryGetValue(instance, out var model)) found = kind == Object ? model.Object : model.Place;     // часть модели (кость): пока — сама модель
            if (found is { } f) alias[number] = f;
        }
        return alias;
    }

    private Dictionary<(string, long), long> Expand(Dictionary<long, UnityNode> nodes, long instance, JsonObject data, string guid, Dictionary<long, (long, long)> models)
    {
        var source = UnityYaml.Text((data["m_SourcePrefab"] as JsonObject)?["guid"]);
        var index = new Dictionary<(string, long), long>();
        if (find(source) is not { } path) return index;
        var inner = Path.GetExtension(path).ToLowerInvariant() is ".prefab" or ".unity" ? Load(path, source) : ModelNodes(path, source);
        foreach (var (number, node) in inner)
        {
            long fresh = (instance ^ number) & Mask;
            nodes[fresh] = new UnityNode(node.Kind, (JsonObject)Remap(node.Data.DeepClone(), inner, instance)!, [.. node.Sources, (guid, fresh)]);
            foreach (var s in nodes[fresh].Sources) index[s] = fresh;
        }
        var change = data["m_Modification"] as JsonObject ?? [];
        nodes.TryGetValue((instance ^ ModelObject ^ 1) & Mask, out var marker);
        foreach (var mod in (change["m_Modifications"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var target = mod["target"] as JsonObject ?? [];
            bool known = index.TryGetValue((UnityYaml.Text(target["guid"]), Long(target["fileID"])), out var at);
            if (!known && marker is { Kind: Model }) PartMaterialOf(marker.Data, target, mod);   // материал части модели — по её номеру
            if (known && UnityYaml.Text(mod["propertyPath"]) is { Length: > 0 } property)
            {
                var reference = mod["objectReference"] as JsonObject ?? [];
                SetPath(nodes[at].Data, property, Ref(reference) != 0 ? reference.DeepClone() : mod["value"]?.DeepClone() ?? "");
            }
        }
        foreach (var gone in (change["m_RemovedComponents"] as JsonArray ?? []).Concat(change["m_RemovedGameObjects"] as JsonArray ?? []).OfType<JsonObject>())
            if (index.TryGetValue((UnityYaml.Text(gone["guid"]), Ref(gone)), out var removed)) nodes.Remove(removed);
        Attach(nodes, inner, instance, change["m_TransformParent"]);
        if (inner.Values.Any(n => n.Kind == Model)) models[instance] = ((instance ^ ModelObject) & Mask, (instance ^ ModelPlace) & Mask);
        return index;
    }

    /// <summary>
    /// Объекты, добавленные поверх вставки (в варианте префаба или в сцене), встают среди детей на своё место (insertIndex),
    /// а не в конец: от порядка зависит, что рисуется поверх (фон кнопок — под кнопками).
    /// </summary>
    private static void PlaceAdded(Dictionary<long, UnityNode> nodes, Dictionary<(string, long), long> index, JsonObject instance)
    {
        var change = instance["m_Modification"] as JsonObject ?? [];
        foreach (var added in (change["m_AddedGameObjects"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var target = added["targetCorrespondingSourceObject"] as JsonObject ?? [];
            var key = (UnityYaml.Text(target["guid"]), Long(target["fileID"]));
            if (!index.TryGetValue(key, out var parent) || !nodes.TryGetValue(parent, out var parentPlace)) continue;
            if (parentPlace.Data["m_Children"] is not JsonArray children) continue;
            long child = Ref(added["addedObject"]);
            var existing = children.FirstOrDefault(entry => Ref(entry) == child);
            if (existing is not null) children.Remove(existing);
            int insertAt = (int)Long(added["insertIndex"]);
            var entry = new JsonObject { ["fileID"] = child.ToString() };
            if (insertAt < 0 || insertAt > children.Count) children.Add(entry);
            else children.Insert(insertAt, entry);
        }
    }

    /// <summary>Модель как префаб: объект с именем файла, его место и запись «что за модель».</summary>
    private static Dictionary<long, UnityNode> ModelNodes(string path, string guid)
    {
        long marker = ModelObject ^ 1;
        return new()
        {
            [ModelObject] = new(Object, new JsonObject
            {
                ["m_Name"] = Path.GetFileNameWithoutExtension(path), ["m_IsActive"] = "1",
                ["m_Component"] = new JsonArray(new JsonObject { ["component"] = new JsonObject { ["fileID"] = ModelPlace.ToString() } },
                                                new JsonObject { ["component"] = new JsonObject { ["fileID"] = marker.ToString() } }),
            }, [(guid, ModelObject)]),
            [ModelPlace] = new(Place, new JsonObject
            {
                ["m_GameObject"] = new JsonObject { ["fileID"] = ModelObject.ToString() }, ["m_LocalPosition"] = new JsonObject(),
                ["m_LocalRotation"] = new JsonObject { ["w"] = "1" }, ["m_LocalScale"] = new JsonObject { ["x"] = "1", ["y"] = "1", ["z"] = "1" },
                ["m_Father"] = new JsonObject { ["fileID"] = "0" }, ["m_Children"] = new JsonArray(),
            }, [(guid, ModelPlace)]),
            [marker] = new(Model, new JsonObject { ["m_GameObject"] = new JsonObject { ["fileID"] = ModelObject.ToString() }, ["guid"] = guid, ["path"] = path }, [(guid, marker)]),
        };
    }

    /// <summary>Префаб поменял материал части вставленной модели (листва, ствол): {номер рисовальщика: {слот: ссылка}}.</summary>
    private static void PartMaterialOf(JsonObject model, JsonObject target, JsonObject mod)
    {
        var found = PartMaterial().Match(UnityYaml.Text(mod["propertyPath"]));
        if (!found.Success || Ref(mod["objectReference"]) == 0) return;
        var all = model["part_materials"] as JsonObject ?? (JsonObject)(model["part_materials"] = new JsonObject());
        var key = Long(target["fileID"]).ToString();
        var slots = all[key] as JsonObject ?? (JsonObject)(all[key] = new JsonObject());
        slots[found.Groups[1].Value] = mod["objectReference"]!.DeepClone();
    }

    /// <summary>Ссылки внутри префаба ({fileID} без guid) — на номера во внешнем файле.</summary>
    private static JsonNode? Remap(JsonNode? value, Dictionary<long, UnityNode> inner, long instance) => value switch
    {
        JsonObject o when o["fileID"] is not null && UnityYaml.Text(o["guid"]).Length == 0 && inner.ContainsKey(Long(o["fileID"])) =>
            With(o, "fileID", ((instance ^ Long(o["fileID"])) & Mask).ToString()),
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(p.Key, Remap(p.Value, inner, instance)))),
        JsonArray a => new JsonArray([.. a.Select(v => Remap(v, inner, instance))]),
        _ => value?.DeepClone(),
    };

    private static JsonNode? Alias(JsonNode? value, Dictionary<long, long> alias) => value switch
    {
        JsonObject o when o["fileID"] is not null && UnityYaml.Text(o["guid"]).Length == 0 && alias.TryGetValue(Long(o["fileID"]), out var to) =>
            With(o, "fileID", to.ToString()),
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(p.Key, Alias(p.Value, alias)))),
        JsonArray a => new JsonArray([.. a.Select(v => Alias(v, alias))]),
        _ => value?.DeepClone(),
    };

    private static JsonObject With(JsonObject o, string key, string value)
    {
        var copy = (JsonObject)o.DeepClone();
        copy[key] = value;
        return copy;
    }

    /// <summary>Корень вставки встаёт к родителю, которого назвал внешний файл.</summary>
    private static void Attach(Dictionary<long, UnityNode> nodes, Dictionary<long, UnityNode> inner, long instance, JsonNode? parent)
    {
        foreach (var (number, node) in inner)
            if (node.Kind is Place or Rect && Ref(node.Data["m_Father"]) == 0 && nodes.TryGetValue((instance ^ number) & Mask, out var root))
                root.Data["m_Father"] = parent?.DeepClone() ?? new JsonObject { ["fileID"] = "0" };
    }

    /// <summary>Правка Unity: «m_LocalPosition.x», «m_Materials.Array.data[1]», «m_Children.Array.size».</summary>
    public static void SetPath(JsonObject data, string path, JsonNode? value)
    {
        var parts = path.Split('.');
        JsonNode at = data;
        for (int n = 0; n < parts.Length; n++)
        {
            var part = parts[n];
            bool last = n == parts.Length - 1;
            if (part == "Array") continue;
            var index = Index().Match(part);
            if (index.Success || part == "size")
            {
                if (at is not JsonArray list) return;
                if (part == "size")
                {
                    int size = (int)Long(value);
                    while (list.Count > size) list.RemoveAt(list.Count - 1);
                    while (list.Count < size) list.Add(new JsonObject());
                    return;
                }
                int i = int.Parse(index.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                while (list.Count < i + 1) list.Add(new JsonObject());
                if (last) list[i] = value?.DeepClone();
                else if (list[i] is not (JsonObject or JsonArray)) list[i] = new JsonObject();
                at = list[i]!;
                continue;
            }
            if (at is not JsonObject map) return;
            if (last) map[part] = value?.DeepClone();
            else
            {
                if (map[part] is not (JsonObject or JsonArray)) map[part] = parts[n + 1] == "Array" ? new JsonArray() : new JsonObject();
                at = map[part]!;
            }
        }
    }
}

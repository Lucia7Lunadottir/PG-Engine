using PG.Core;
using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>Что нужно переводу из Unity: проект Unity, наш проект, описание схемы (его пишет движок), перевод моделей в .glb.</summary>
/// <param name="Convert">Модель (FBX, OBJ, BLEND, уже скопированная в наш проект) → путь к .glb или null. Через Blender; зовёт редактор.</param>
public sealed record ImportSetup(UnityFiles Files, string Project, ComponentSchema Components, FieldDefaults Material, FieldDefaults? Model = null, Func<string, string?>? Convert = null);

/// <summary>
/// Сцена Unity (.unity) или префаб без частиц → записи нашей сцены. Вложенные префабы раскрыты (<see cref="UnityGraph"/>),
/// компоненты переводят классы <see cref="UnityParts"/> и <see cref="UiParts"/>. Что не перевелось, собирается в Lost:
/// «имя компонента: сколько раз». Ничего не теряется молча. Python-предшественник: core/unity/unity_scene.py.
/// </summary>
public sealed class SceneConverter
{
    public const string Script = "114";

    private readonly ImportSetup setup;
    private readonly Bringer bringer;
    private readonly Dictionary<long, UnityNode> nodes;
    private readonly Dictionary<string, string> scripts = [];
    private readonly Dictionary<long, string> ids = [];

    public SceneConverter(string scene, ImportSetup setup)
    {
        this.setup = setup;
        bringer = new Bringer(setup.Files, setup.Project, setup.Convert, setup.Model);
        Context = new SceneContext(bringer, setup.Project, setup.Components, setup.Material, ScriptName, unity => ids.GetValueOrDefault(unity));
        nodes = new UnityGraph(setup.Files.Find).Load(scene, "scene");
    }

    public SceneContext Context { get; }

    /// <summary>Новый id записи: 12 букв и цифр (как в редакторе: document.new_id).</summary>
    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    /// <summary>({id: запись нашей сцены}, что потеряно: имя → сколько раз).</summary>
    public (JsonObject Items, Dictionary<string, int> Lost) Run()
    {
        var places = nodes.Where(p => p.Value.Kind is UnityGraph.Place or UnityGraph.Rect).ToDictionary(p => p.Key, p => p.Value);
        var objects = nodes.Where(p => p.Value.Kind == UnityGraph.Object).ToDictionary(p => p.Key, p => p.Value);
        var parts = new Dictionary<long, List<UnityNode>>();
        foreach (var node in nodes.Values)
            if (node.Data.ContainsKey("m_GameObject") && node.Kind is not (UnityGraph.Place or UnityGraph.Rect))
            {
                long owner = UnityGraph.Ref(node.Data["m_GameObject"]);
                if (!parts.TryGetValue(owner, out var list)) parts[owner] = list = [];
                list.Add(node);
            }
        var order = Ordered(places);
        Context.ChildAt = (owner, path) => ChildAt(places, objects, owner, path);
        foreach (var place in order)                // номера раздаются заранее: ссылки бывают и на тех, кто ниже
        {
            long own = UnityGraph.Ref(places[place].Data["m_GameObject"]);
            if (objects.ContainsKey(own)) ids[place] = ids[own] = NewId();
        }
        foreach (var (key, node) in nodes)                  // ссылки на компонент (Selectable.Select, Toggle.graphic) — на его объект
            if (node.Data.ContainsKey("m_GameObject") && !ids.ContainsKey(key) && ids.TryGetValue(UnityGraph.Ref(node.Data["m_GameObject"]), out var owner))
                ids[key] = owner;
        var items = new JsonObject();
        for (int n = 0; n < order.Count; n++)
        {
            long own = UnityGraph.Ref(places[order[n]].Data["m_GameObject"]);
            if (!objects.TryGetValue(own, out var obj)) continue;
            var parent = ids.GetValueOrDefault(UnityGraph.Ref(places[order[n]].Data["m_Father"]));
            items[ids[order[n]]] = Item(obj, places[order[n]], parts.GetValueOrDefault(own) ?? [], parent, n);
        }
        foreach (var (_, item) in items)
            if (UnityYaml.Text(item!["parent"]) is var parent && (parent.Length == 0 || items[parent] is null)) item["parent"] = null;
        Lods(items);
        if (items.Any(p => p.Value!["components"]!.AsObject().ContainsKey("LocalizeText"))) bringer.BringTables();
        var lost = new Dictionary<string, int>(Context.Lost);
        foreach (var name in Context.LostNames) lost[name] = lost.GetValueOrDefault(name) + 1;
        return (items, lost);
    }

    /// <summary>Пороги LODGroup — моделям этого объекта и его детей (у префаба WWT модель часто у ребёнка).</summary>
    private void Lods(JsonObject items)
    {
        foreach (var (components, edges) in Context.LodGroups)
        {
            var root = items.FirstOrDefault(p => ReferenceEquals(p.Value!["components"], components)).Key;
            var family = new HashSet<string?> { root };
            for (bool grew = true; grew;)
            {
                var more = items.Where(p => family.Contains(UnityYaml.Text(p.Value!["parent"], "\0")) && !family.Contains(p.Key)).Select(p => p.Key).ToList();
                foreach (var m in more) family.Add(m);
                grew = more.Count > 0;
            }
            foreach (var id in family.OfType<string>())
                if (UnityYaml.Text(items[id]?["components"]?["MeshRenderer"]?["Model"]) is { Length: > 0 } model)
                    UnityLods.Apply(Path.Combine(setup.Project, model), edges, setup.Model);
        }
    }

    /// <summary>Родители раньше детей, дети — в порядке Unity.</summary>
    private static List<long> Ordered(Dictionary<long, UnityNode> places)
    {
        var children = new Dictionary<long, List<long>>();
        foreach (var (i, node) in places)
        {
            long father = UnityGraph.Ref(node.Data["m_Father"]);
            if (!children.TryGetValue(father, out var list)) children[father] = list = [];
            list.Add(i);
        }
        foreach (var (father, kids) in children)
        {
            var listed = places.TryGetValue(father, out var f) ? (f.Data["m_Children"] as JsonArray ?? []).Select(UnityGraph.Ref).ToList() : [];
            var sorted = kids.OrderBy(k => listed.IndexOf(k) is var at && at >= 0 ? at : listed.Count).ToList();     // устойчиво, как sort в Python
            kids.Clear();
            kids.AddRange(sorted);
        }
        var result = new List<long>();
        var pending = new List<long>(Enumerable.Reverse(children.GetValueOrDefault(0) ?? []));
        while (pending.Count > 0)
        {
            long i = pending[^1];
            pending.RemoveAt(pending.Count - 1);
            result.Add(i);
            pending.AddRange(Enumerable.Reverse(children.GetValueOrDefault(i) ?? []));
        }
        return result;
    }

    private JsonObject Item(UnityNode obj, UnityNode place, List<UnityNode> parts, string? parent, int order)
    {
        var data = place.Data;
        var p = UnityYaml.Vector(data["m_LocalPosition"]);
        var q = UnityYaml.Vector(data["m_LocalRotation"], "xyzw");
        var rotation = q.Any(v => v != 0) ? Turns.FromUnity(q) : Turn.None;
        var components = new JsonObject
        {
            ["Transform"] = new JsonObject
            {
                ["Position"] = new JsonArray(p[0], p[1], -p[2]), ["Rotation"] = new JsonArray([.. Turn.Rounded(rotation.Euler()).Select(v => (JsonNode)v)]),
                ["Scale"] = UiParts.Numbers(UnityYaml.Vector(data["m_LocalScale"], fallback: 1)),
            },
        };
        if (place.Kind == UnityGraph.Rect) components["RectTransform"] = UiParts.Rect(data);
        Context.Neighbors = parts.GroupBy(n => n.Kind).ToDictionary(g => g.Key, g => g.Last().Data);
        Context.Nodes = parts;
        foreach (var node in parts) Component(node, components);
        foreach (var name in components.Select(c => c.Key).ToList())
            if (setup.Components.Has(name)) components[name] = setup.Components.Of(name).Fill((JsonObject)components[name]!);
        var title = UnityYaml.Text(obj.Data["m_Name"]);
        return new JsonObject
        {
            ["name"] = title.Length > 0 ? title : "Object", ["parent"] = parent, ["active"] = UnityYaml.Number(obj.Data["m_IsActive"], 1) > .5,
            ["folder"] = false, ["order"] = order, ["components"] = components,
        };
    }

    private void Component(UnityNode node, JsonObject components)
    {
        if (UnityParts.QuietKinds.Contains(node.Kind)) return;
        var name = node.Kind == Script ? ScriptName(node) : "";
        if (UnityParts.QuietScripts.Contains(name)) return;
        var part = UnityParts.All.Concat(UiParts.All).FirstOrDefault(p => p.Kinds.Contains(node.Kind) || name.Length > 0 && p.Scripts.Contains(name));
        if (part is null) Context.Lose(name.Length > 0 ? name : $"Unity {node.Kind}");
        else part.Put(Context, components, node.Data);
    }

    /// <summary>Ребёнок объекта по пути имён, как path в клипе Unity.</summary>
    private string? ChildAt(Dictionary<long, UnityNode> places, Dictionary<long, UnityNode> objects, long owner, string path)
    {
        long current = owner;
        foreach (var name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var place = places.FirstOrDefault(p => UnityGraph.Ref(p.Value.Data["m_GameObject"]) == current).Value;
            var children = (place?.Data["m_Children"] as JsonArray ?? []).Select(UnityGraph.Ref);
            var found = children.Select(child => places.GetValueOrDefault(child)).OfType<UnityNode>()
                .Select(child => UnityGraph.Ref(child.Data["m_GameObject"]))
                .FirstOrDefault(child => objects.TryGetValue(child, out var obj) && UnityYaml.Text(obj.Data["m_Name"]) == name);
            if (found == 0) return null;
            current = found;
        }
        return ids.GetValueOrDefault(current);
    }

    private string ScriptName(UnityNode node)
    {
        var guid = (node.Data["m_Script"] as JsonObject)?["guid"] is { } g ? UnityYaml.Text(g) : "";
        if (!scripts.TryGetValue(guid, out var name))
            scripts[guid] = name = guid.Length > 0 && setup.Files.Find(guid) is { } path ? Path.GetFileNameWithoutExtension(path) : "";
        return name;
    }
}

/// <summary>Повороты Unity ↔ наши: у Unity ось Z смотрит от камеры, у нас — к ней.</summary>
public static class Turns
{
    /// <summary>Кватернион Unity (x, y, z, w) → наш поворот (как unity_prefab.turn).</summary>
    public static Turn FromUnity(double[] q) => new((float)q[3], -(float)q[0], -(float)q[1], (float)q[2]);

    /// <summary>Углы Unity (градусы): сначала Z, потом X, потом Y → наш поворот.</summary>
    public static Turn FromUnityEuler(double x, double y, double z)
    {
        var q = Turn.AroundAxis(0, 1, 0, (float)y) * Turn.AroundAxis(1, 0, 0, (float)x) * Turn.AroundAxis(0, 0, 1, (float)z);
        return FromUnity([q.X, q.Y, q.Z, q.W]);
    }
}

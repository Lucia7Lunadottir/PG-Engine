using PG.Core;
using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>
/// Префаб Unity с частицами → наш префаб. Переводятся объекты, их места и Particle System; остальные компоненты — в lost.
/// У Unity ось Z смотрит от камеры, у нас — к ней: места и повороты отражаются. Струя в Unity летит вдоль Z, у нас — вдоль Y.
/// Python-предшественник: core/unity/unity_prefab.py (Converter).
/// </summary>
public sealed class ParticlePrefab
{
    private const string Object = "1", Place = "4", System = "198", Renderer = "199", Rect = "224";

    /// <summary>Наша струя вверх → вперёд, как в Unity.</summary>
    private static readonly Turn Jet = Turn.AroundAxis(1, 0, 0, -90);

    private readonly string path;
    private readonly Dictionary<string, UnityYaml.Document> records;
    private readonly ParticleLooks looks;
    private readonly FieldDefaults particles, transform;
    private readonly JsonObject items = [];
    private readonly Dictionary<string, string> ids = [];
    private readonly Dictionary<string, string> systems = [];

    public ParticlePrefab(string path, ImportSetup setup)
    {
        this.path = path;
        records = UnityYaml.Documents(File.ReadAllText(path));
        looks = new ParticleLooks(setup.Files, setup.Project, Lost);
        (particles, transform) = (setup.Components.Of("ParticleSystem"), setup.Components.Of("Transform"));
    }

    /// <summary>Что не перевелось (по разу).</summary>
    public HashSet<string> Lost { get; } = [];

    /// <summary>Есть ли в префабе система частиц (её переводит этот класс); нет — это модель, её переводит <see cref="SceneConverter"/>.</summary>
    public static bool HasParticles(string path)
    {
        try
        {
            return UnityYaml.Documents(File.ReadAllText(path), System).Count > 0;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private Dictionary<string, JsonObject> Of(string kind) =>
        records.Where(p => p.Value.Kind == kind && p.Value.Body is JsonObject).ToDictionary(p => p.Key, p => (JsonObject)p.Value.Body);

    private static string Owner(JsonObject raw) => UnityYaml.Link(raw["m_GameObject"]).FileId;

    /// <summary>Содержимое .pgprefab ({root, items}). InvalidDataException — частиц в файле нет.</summary>
    public JsonObject Run()
    {
        var objects = Of(Object);
        var places = Of(Place).Concat(Of(Rect)).ToDictionary(p => p.Key, p => p.Value);
        var owner = places.ToDictionary(p => p.Key, p => Owner(p.Value));
        var found = Of(System).GroupBy(p => Owner(p.Value)).ToDictionary(g => g.Key, g => (Number: g.Last().Key, Raw: g.Last().Value));
        var renderers = Of(Renderer).GroupBy(p => Owner(p.Value)).ToDictionary(g => g.Key, g => g.Last().Value);
        if (found.Count == 0) throw new InvalidDataException("no particles in this prefab");
        foreach (var o in objects.Keys) ids[o] = SceneConverter.NewId();
        int order = 0;
        foreach (var (i, raw) in places)
        {
            var own = owner[i];
            if (objects.TryGetValue(own, out var obj)) AddObject(own, obj, raw, owner.GetValueOrDefault(UnityYaml.Link(raw["m_Father"]).FileId), order);
            order++;
        }
        foreach (var (own, (number, raw)) in found)
            if (ids.TryGetValue(own, out var id) && items[id] is not null) AddSystem(own, number, raw, renderers.GetValueOrDefault(own) ?? []);
        LinkChildren(found);
        var root = OneRoot();
        items[root]!["components"]!["Transform"]!["Position"] = new JsonArray(0.0, 0.0, 0.0);      // где префаб лежал в сцене Unity, неважно
        return new JsonObject { ["root"] = root, ["items"] = items };
    }

    private void AddObject(string own, JsonObject raw, JsonObject place, string? parent, int order)
    {
        var p = UnityYaml.Vector(place["m_LocalPosition"]);
        var q = UnityYaml.Vector(place["m_LocalRotation"], "xyzw");
        var rotation = q.Any(v => v != 0) ? Turns.FromUnity(q) : Turn.None;
        var title = UnityYaml.Text(raw["m_Name"]);
        items[ids[own]] = new JsonObject
        {
            ["name"] = title.Length > 0 ? title : "Object", ["parent"] = parent is not null ? ids.GetValueOrDefault(parent) : null,
            ["active"] = UnityYaml.Number(raw["m_IsActive"], 1) > .5, ["folder"] = false, ["order"] = order,
            ["components"] = new JsonObject
            {
                ["Transform"] = new JsonObject
                {
                    ["Position"] = new JsonArray(p[0], p[1], -p[2]), ["Rotation"] = Numbers(Turn.Rounded(rotation.Euler())),
                    ["Scale"] = Numbers(UnityYaml.Vector(place["m_LocalScale"], fallback: 1)),
                },
            },
        };
    }

    private static JsonArray Numbers(double[] values) => new([.. values.Select(v => (JsonNode)v)]);

    private void AddSystem(string own, string number, JsonObject raw, JsonObject renderer)
    {
        var item = items[ids[own]]!.AsObject();
        var (converted, place, angles) = UnityParticles.Convert(raw, renderer, looks.Of(renderer), Lost, particles);
        var values = particles.Fill(converted);
        values["StartSize"] = (double)values["StartSize"]! * Scale(ids[own], whole: UnityYaml.Number(raw["scalingMode"]) == 0);
        var aim = Turns.FromUnityEuler(angles[0], angles[1], angles[2]) * ((string?)values["Shape"] is "Sphere" or "Box" ? Turn.None : Jet);
        systems[number] = ids[own];
        if (!items.Any(p => (string?)p.Value!["parent"] == ids[own]))
        {
            var t = item["components"]!["Transform"]!;            // детей нет: поворачиваем сам объект
            var r = t["Rotation"]!.AsArray().Select(v => (float)(double)v!).ToArray();
            var now = Turn.FromEuler(r[0], r[1], r[2]);
            t["Rotation"] = Numbers(Turn.Rounded((now * aim).Euler()));
            var (x, y, z) = now.Rotate((float)place[0], (float)place[1], -(float)place[2]);
            var shift = Turn.Rounded(x, y, z);
            var at = t["Position"]!.AsArray().Select(v => (double)v!).ToArray();
            t["Position"] = new JsonArray(at[0] + shift[0], at[1] + shift[1], at[2] + shift[2]);
            item["components"]!["ParticleSystem"] = values;
            return;
        }
        var child = systems[number] = SceneConverter.NewId();      // детей повернуть нельзя: источник — отдельным объектом
        items[child] = new JsonObject
        {
            ["name"] = "Particles", ["parent"] = ids[own], ["active"] = true, ["folder"] = false, ["order"] = -1,
            ["components"] = new JsonObject
            {
                ["Transform"] = new JsonObject
                {
                    ["Position"] = new JsonArray(place[0], place[1], -place[2]), ["Rotation"] = Numbers(Turn.Rounded(aim.Euler())), ["Scale"] = new JsonArray(1.0, 1.0, 1.0),
                },
                ["ParticleSystem"] = values,
            },
        };
    }

    /// <summary>Во сколько раз Unity увеличивала частицы: размер самого объекта или вместе с родителями.</summary>
    private double Scale(string? item, bool whole)
    {
        double scale = 1;
        for (int depth = 0; item is not null && items[item] is JsonObject found && depth < 64; depth++)
        {
            scale *= found["components"]!["Transform"]!["Scale"]!.AsArray().Max(v => Math.Abs((double)v!));
            item = whole ? (string?)found["parent"] : null;
        }
        return scale;
    }

    private void LinkChildren(Dictionary<string, (string Number, JsonObject Raw)> found)
    {
        foreach (var (number, raw) in found.Values)
        {
            var child = UnityParticles.ChildrenOnDeath(raw).Select(n => systems.GetValueOrDefault(n.ToString())).FirstOrDefault(s => s is not null);
            if (child is not null && systems.TryGetValue(number, out var source)) items[source]!["components"]!["ParticleSystem"]!["OnDeath"] = child;
        }
    }

    /// <summary>У префаба один корень; потерянные родители — тоже корни.</summary>
    private string OneRoot()
    {
        foreach (var (_, item) in items)
            if ((string?)item!["parent"] is not { } parent || items[parent] is null) item["parent"] = null;
        var roots = items.Where(p => p.Value!["parent"] is null).Select(p => p.Key).ToList();
        if (roots.Count == 1) return roots[0];
        var top = SceneConverter.NewId();
        foreach (var i in roots) items[i]!["parent"] = top;
        items[top] = new JsonObject
        {
            ["name"] = Path.GetFileNameWithoutExtension(path), ["parent"] = null, ["active"] = true, ["folder"] = false, ["order"] = 0,
            ["components"] = new JsonObject { ["Transform"] = transform.Defaults() },
        };
        return top;
    }
}

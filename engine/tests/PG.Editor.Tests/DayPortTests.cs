using System.Text.Json.Nodes;
using PG.Editor.Core;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Сверка переноса 16.12 днём с Python (Data/day.python.json): ответы Python посчитаны на файлах её игры (Peace in the Abyss PG,
/// только чтение). Нет её проекта — тесты молчат. Каждый тест собирает все расхождения и показывает их разом.
/// </summary>
public class DayPortTests
{
    private const string Game = "/mnt/Main/Git Projects/Peace in the Abyss PG";
    private static string Here([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;
    private static readonly Lazy<JsonObject> Py = new(() => (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(Here(), "Data", "day.python.json")))!);
    private static readonly Lazy<SchemaRules> Rules = new(() => new SchemaRules(Path.GetFullPath(Path.Combine(Here(), "../../../editor/pg_editor/data/generated"))));
    private static readonly Lazy<JsonObject> Scene = new(() => SceneFile.Read(File.ReadAllText(Path.Combine(Game, "Assets/Scenes/Main.pgscene")), Rules.Value)["scene"]);

    private static bool Have => Directory.Exists(Game);

    /// <summary>Числа — с допуском (Python считает лучи во float32 у QVector3D), остальное — точно.</summary>
    private static string? Diff(JsonNode? a, JsonNode? b, double tol, string at = "")
    {
        if (a is JsonValue va && b is JsonValue vb && va.TryGetValue<double>(out var x) && vb.TryGetValue<double>(out var y))
            return Math.Abs(x - y) <= tol * Math.Max(1, Math.Abs(x)) ? null : $"{at}: {x} ≠ {y}";
        if (a is JsonArray aa && b is JsonArray ab)
        {
            if (aa.Count != ab.Count) return $"{at}: длина {aa.Count} ≠ {ab.Count}";
            for (int i = 0; i < aa.Count; i++) if (Diff(aa[i], ab[i], tol, $"{at}[{i}]") is { } d) return d;
            return null;
        }
        if (a is JsonObject oa && b is JsonObject ob)
        {
            var keys = oa.Select(k => k.Key).Union(ob.Select(k => k.Key));
            foreach (var k in keys) if (Diff(oa[k], ob[k], tol, $"{at}.{k}") is { } d) return d;
            return null;
        }
        return JsonNode.DeepEquals(a, b) ? null : $"{at}: {a?.ToJsonString()} ≠ {b?.ToJsonString()}";
    }

    private static void None(List<string> bad) => Assert.True(bad.Count == 0, $"{bad.Count} расхождений:\n" + string.Join("\n", bad.Take(30)));

    private static string? Pixels(string expected, byte[] actual)
    {
        var e = Convert.FromBase64String(expected);
        if (e.Length != actual.Length) return $"размер {e.Length} ≠ {actual.Length}";
        int worst = 0, many = 0;
        for (int i = 0; i < e.Length; i++)
        {
            int d = Math.Abs(e[i] - actual[i]);
            worst = Math.Max(worst, d);
            if (d > 2) many++;
        }
        return many == 0 ? null : $"{many} байт расходятся больше чем на 2 (худший — на {worst})";
    }

    [Fact]
    public void Land_splines_heights_and_rays_like_python()
    {
        if (!Have) return;
        var bad = new List<string>();
        var scene = Scene.Value;
        foreach (var (id, lines) in Py.Value["splines"]!.AsObject())
            if (Diff(lines, LandGround.ForTerrain(scene, id), 1e-9, $"splines {id}") is { } d) bad.Add(d);
        var points = Py.Value["points"]!.AsArray();
        var lands = LandGround.Terrains(scene);
        for (int i = 0; i < points.Count; i++)
        {
            double x = (double)points[i]![0]!, z = (double)points[i]![1]!, h = LandGround.Height(lands, x, z), e = (double)Py.Value["heights"]![i]!;
            if (Math.Abs(h - e) > 1e-3) bad.Add($"высота в ({x}, {z}): {e} ≠ {h}");
        }
        var picking = new Picking(Rules.Value);
        foreach (var ray in Py.Value["rays"]!.AsArray())
        {
            var s = ray!["start"]!.AsArray();
            var v = ray["dir"]!.AsArray();
            var start = ((double)s[0]!, (double)s[1]!, (double)s[2]!);
            var dir = ((double)v[0]!, (double)v[1]!, (double)v[2]!);
            var g = LandGround.Raycast(scene, start, dir, 5000);
            if (Diff(ray["ground"], g is { } p ? new JsonArray(p.X, p.Y, p.Z) : null, 1e-3, $"луч {start} до земли") is { } d1) bad.Add(d1);
            var l = Picking.Land(scene, start, dir);
            if (Diff(ray["land"], l is { } h ? new JsonArray(h.Id, h.Point.X, h.Point.Y, h.Point.Z, h.Distance) : null, 1e-3, $"луч {start} в землю") is { } d2) bad.Add(d2);
            if (Records.Text(ray["near"]) != picking.Nearest(scene, start, dir)?.Id) bad.Add($"луч {start}: ближе {ray["near"]} ≠ {picking.Nearest(scene, start, dir)?.Id}");
        }
        foreach (var body in Py.Value["bodies"]!.AsArray())
        {
            var s = body!["start"]!.AsArray();
            var hit = picking.Cast(scene, ((double)s[0]!, (double)s[1]!, (double)s[2]!), (0, -1, 0));
            var actual = hit is { } h ? new JsonArray(h.Id, h.Point.X, h.Point.Y, h.Point.Z, h.Normal.X, h.Normal.Y, h.Normal.Z, h.Distance) : null;
            if (Diff(body["hit"], actual, 1e-3, "тело") is { } d) bad.Add(d);
        }
        None(bad);
    }

    [Fact]
    public void Glb_materials_like_python()
    {
        if (!Have) return;
        var bad = new List<string>();
        foreach (var (file, expected) in Py.Value["models"]!.AsObject())
        {
            var (materials, images) = GlbInfo.Read(Path.Combine(Game, file));
            var m = new JsonArray([.. materials.Select(x => (JsonNode)new JsonArray(x.Name, x.Values.DeepClone(), x.Image))]);
            if (PyJson.Write(expected!["materials"]) != PyJson.Write(m)) bad.Add($"{file}: материалы\n  py {PyJson.Line(expected["materials"])}\n  cs {PyJson.Line(m)}");
            var i = new JsonObject();
            foreach (var (k, (suffix, data)) in images.OrderBy(p => p.Key))
                i[k.ToString()] = new JsonArray(suffix, Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(data)));
            if (PyJson.Write(expected["images"]) != PyJson.Write(i)) bad.Add($"{file}: картинки");
        }
        None(bad);
    }

    [Fact]
    public void Unity_controllers_like_python()
    {
        if (!Have) return;
        var bad = new List<string>();
        foreach (var (file, expected) in Py.Value["controllers"]!.AsObject())
        {
            if (expected!["error"] is not null)
            {
                if (!Throws(() => UnityController.Convert(Path.Combine(Game, file), Game))) bad.Add($"{file}: Python не прочёл, C# прочёл");
                continue;
            }
            var (controller, lost) = UnityController.Convert(Path.Combine(Game, file), Game);
            foreach (var one in new[] { expected["controller"]!, controller })        // id стрелок случайны и у Python
                foreach (var layer in one["layers"]!.AsArray())
                    foreach (var t in layer!["transitions"]!.AsArray()) t!.AsObject().Remove("id");
            if (PyJson.Write(expected["controller"]) != PyJson.Write(controller)) bad.Add($"{file}: {Diff(expected["controller"], controller, 0)}");
            var l = new JsonArray([.. lost.Select(x => (JsonNode)x)]);
            if (PyJson.Write(expected["lost"]) != PyJson.Write(l)) bad.Add($"{file}: не перевелось {PyJson.Line(expected["lost"])} ≠ {PyJson.Line(l)}");
        }
        None(bad);
    }

    private static bool Throws(Action a)
    {
        try { a(); return false; }
        catch (FormatException) { return true; }
    }

    private static JsonObject Kinds(JsonObject fields, params string[] keep) =>
        new(fields.Select(f => KeyValuePair.Create(f.Key, (JsonNode?)new JsonObject(keep.Where(k => f.Value![k] is not null || k == "default").Select(k => KeyValuePair.Create(k, f.Value![k]?.DeepClone()))))));

    [Fact]
    public void Graph_fields_and_shader_code_like_python()
    {
        if (!Have) return;
        var bad = new List<string>();
        var assets = new GraphAssets(Rules.Value);
        var graph = Py.Value["graph"]!.AsObject();
        void Same(string what, JsonNode? e, JsonNode? a)
        {
            if (PyJson.Write(e) != PyJson.Write(a)) bad.Add($"{what}: {Diff(e, a, 0)}");
        }
        Same("поля графа", Py.Value["graph_fields"], Kinds(assets.ShaderFields(graph), "kind", "default"));
        Same("поверхность графа", Py.Value["graph_surface"], Kinds(assets.Surface(graph), "default", "locked"));
        var old = Py.Value["upgraded"]!.AsObject();
        var oldInput = (JsonObject)old.DeepClone();
        var surface = oldInput.First(n => Records.Text(n.Value!["type"]) == "Surface").Key;
        oldInput[surface]!["values"]!["EmissionPower"] = 0;
        Same("обновление старого графа", old, GraphAssets.Upgraded(oldInput));
        Same("поля VFX", Py.Value["vfx_fields"], Kinds(assets.VfxFields(assets.LoadVfx(Path.Combine(Game, "Assets/ScriptableData/Teleport.pgvfx"))), "kind", "default"));
        foreach (var (name, text) in new[] { ("Water", File.ReadAllText(Path.Combine(Game, "Assets/Shaders/Water/Water.pgsl"))), ("starter", ShaderCodeFiles.Starter) })
        {
            var e = Py.Value["pgsl"]![name]!;
            Same($"{name}.pgsl Properties", e["properties"], Kinds(ShaderCodeFiles.Properties(text), "kind", "default"));
            Same($"{name}.pgsl Options", e["options"], ShaderCodeFiles.Options(text));
            Same($"{name}.pgsl Surface", e["surface"], Kinds(ShaderCodeFiles.Surface(Rules.Value, text), "default", "locked"));
        }
        None(bad);
    }

    [Fact]
    public void Previews_like_python()
    {
        if (!Have) return;
        var bad = new List<string>();
        var graph = Py.Value["graph"]!.AsObject();
        var preview = new GraphPreview(Rules.Value, graph, Game);
        foreach (var (id, expected) in Py.Value["graph_images"]!.AsObject())
        {
            var actual = preview.Image(id);
            if (actual is null) bad.Add($"нода {graph[id]!["type"]}: у C# нет картинки");
            else if (Pixels((string)expected!, actual) is { } d) bad.Add($"нода {graph[id]!["type"]}: {d}");
        }
        foreach (var (file, expected) in Py.Value["materials"]!.AsObject())
        {
            var path = Path.Combine(Game, file);
            var values = (JsonObject)JsonNode.Parse(File.ReadAllText(path))!;
            if (Pixels((string)expected!, GraphPreview.MaterialBall(Rules.Value, values, path, 64)) is { } d) bad.Add($"{file}: {d}");
        }
        None(bad);
    }

    [Fact]
    public void Field_rules_panel_video_like_python()
    {
        if (!Have) return;
        var bad = new List<string>();
        foreach (var (name, label) in Py.Value["labels"]!.AsObject())
            if (FieldRules.Label(name) != (string)label!) bad.Add($"подпись {name}: «{label}» ≠ «{FieldRules.Label(name)}»");
        foreach (var (pair, ok) in Py.Value["compatible"]!.AsObject())
        {
            var p = pair.Split('|');
            if (FieldRules.Compatible(p[0], p[1]) != (bool)ok!) bad.Add($"провод {pair}: {ok}");
        }
        foreach (var (key, ok) in Py.Value["visible"]!.AsObject())
        {
            var p = key.Split('|');
            var spec = Rules.Value.ComponentSpec(p[0])!;
            var values = p[2] == "0" ? [] : new JsonObject(spec.Select(f => KeyValuePair.Create(f.Key, f.Value!["default"]?.DeepClone())));
            if (FieldRules.Visible(p[1], spec[p[1]]!.AsObject(), values) != (bool)ok!) bad.Add($"видимость {key}: {ok}");
        }
        JsonNode Tree(PanelFile.Node n) => new JsonArray(n.Kind, new JsonObject(n.Values.Select(v => KeyValuePair.Create(v.Key, (JsonNode?)v.Value))), new JsonArray([.. n.Children.Select(Tree)]));
        if (PyJson.Write(Py.Value["panel"]) != PyJson.Write(Tree(PanelFile.Parse(PanelFile.Template)))) bad.Add("панель: дерево другое");
        var commands = new JsonArray([.. PanelFile.Commands("create preset=cube name=\"Мой куб\"; set id=$each value=[1,2]; play", ["a", "b"]).Select(c => (JsonNode)new JsonArray(c.Name, c.Values))]);
        if (PyJson.Write(Py.Value["commands"]) != PyJson.Write(commands)) bad.Add($"команды панели: {PyJson.Line(Py.Value["commands"])} ≠ {PyJson.Line(commands)}");
        foreach (var (size, expected) in Py.Value["video"]!.AsObject())
        {
            var wh = size.Split('x').Select(int.Parse).ToArray();
            var (w, h) = VideoPack.Size(wh[0], wh[1]);
            if ((int)expected![0]! != w || (int)expected[1]! != h) bad.Add($"видео {size}: {expected.ToJsonString()} ≠ [{w},{h}]");
        }
        None(bad);
    }
}

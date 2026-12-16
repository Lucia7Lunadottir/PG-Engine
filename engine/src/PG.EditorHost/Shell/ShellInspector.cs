using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Editor;
using PG.Editor.Core;

namespace PG.EditorHost.Shell;

/// <summary>
/// Окно «Свойства» в хозяине окон — перенос с editor app/inspector_link.py, remote_inspector.py, remote_edits.py и
/// extensions.send_schema. Описание компонентов (сообщение schema) собирается из тех же data/generated, что читает Python;
/// правки — через документ ядра (Ctrl+Z). Пока только сцена; разделы-файлы (материал, модель…) — section_get/section_set.
/// </summary>
public sealed class ShellInspector(ShellScene scene, Func<IReadOnlyList<string>, Dictionary<string, string>> words)
{
    private static readonly Dictionary<string, Dictionary<string, string>> BuiltInCalls = new()
    {
        ["Object"] = new() { ["Destroy"] = "", ["LoadScene"] = "asset:Scene", ["SetLanguage"] = "str", ["PlayVideo"] = "asset:Video", ["Quit"] = "" },
        ["Animator"] = new() { ["SetTrigger"] = "str", ["Play"] = "int" },
        ["NavAgent"] = new() { ["ResetPath"] = "" },
        ["ParticleSystem"] = new() { ["Play"] = "", ["Stop"] = "", ["Emit"] = "int" },
        ["AudioSource"] = new() { ["Play"] = "", ["Stop"] = "", ["Pause"] = "", ["UnPause"] = "", ["PlayClip"] = "asset:AudioClip" },
    };

    private (string Section, List<string> Ids)? locked;
    private Document Doc => scene.Doc;
    private JsonObject Scene => Doc.Data["scene"];
    private static JsonObject Load(string folder, string name) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(folder, name))) as JsonObject ?? [];

    /// <summary>Сообщение schema для окон — как extensions.send_schema у Python: компоненты, группы, вызовы, ассеты, наборы.</summary>
    public object Schema(string generated)
    {
        var components = Load(generated, "components.json");
        var groupsOf = Load(generated, "component_groups.json");
        var assets = Load(generated, "assets.json");
        var presets = Load(generated, "component_presets.json");
        var groupKeys = components.Select(c => "component.group_" + (Records.Text(groupsOf[c.Key]) ?? "other")).ToList();
        var readyKeys = presets.SelectMany(p => (p.Value as JsonObject ?? []).Select(s => "ready." + s.Key)).ToList();
        var said = words([.. groupKeys, .. readyKeys]);
        return new
        {
            type = "schema",
            components = components.ToDictionary(c => c.Key, c => (c.Value as JsonObject ?? []).Select(f => Plain(f.Key, f.Value!.AsObject(), assets)).ToList()),
            groups = components.ToDictionary(c => c.Key, c =>
            {
                var group = Records.Text(groupsOf[c.Key]) ?? "other";
                return new[] { group, said.GetValueOrDefault("component.group_" + group, group) };
            }),
            calls = BuiltInCalls,
            assets = assets.ToDictionary(a => a.Key, a => a.Value!["files"]),
            presets = presets.ToDictionary(p => p.Key, p => (p.Value as JsonObject ?? []).Select(s => new object?[] { said.GetValueOrDefault("ready." + s.Key, s.Key), s.Value }).ToList()),
        };
    }

    /// <summary>Поле так, как его описывает schema.plain у Python: значения по умолчанию у Field — здесь же.</summary>
    private static JsonObject Plain(string name, JsonObject spec, JsonObject assets)
    {
        var kind = Records.Text(spec["kind"]) ?? "float";
        if (assets[kind] is JsonObject asset)         // ссылка на ассет — выбор файлов этого вида
            spec = Records.With(spec, ("kind", "file"), ("default", ""), ("options", asset["files"]?.DeepClone()), ("link", asset["link"]?.DeepClone()));
        var plain = new JsonObject
        {
            ["name"] = name, ["kind"] = Records.Text(spec["kind"]), ["default"] = spec["default"]?.DeepClone(),
            ["min"] = spec["min"]?.DeepClone() ?? -1e6, ["max"] = spec["max"]?.DeepClone() ?? 1e6,
            ["options"] = spec["options"]?.DeepClone() ?? new JsonArray(), ["slider"] = spec["slider"]?.DeepClone() ?? false,
            ["tip"] = spec["tip"]?.DeepClone() ?? "", ["do"] = spec["do"]?.DeepClone() ?? "",
        };
        if (spec["item"] is JsonObject item) plain["item"] = new JsonArray([.. item.Select(i => (JsonNode)Plain(i.Key, i.Value!.AsObject(), assets))]);
        foreach (var rule in new[] { "when", "unless" })
            if (spec[rule] is JsonObject r)
                plain[rule] = new JsonObject(r.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)(p.Value is JsonArray a ? a.DeepClone() : new JsonArray(p.Value?.DeepClone())))));
        return plain;
    }

    public void Teach(ShellAnswers answers)
    {
        answers.On("inspected", _ => Inspected());
        answers.On("inspector_lock", w =>
        {
            locked = ShellAnswers.Flag(w, "on") ? ("scene", Doc.Selection["scene"].Where(Scene.ContainsKey).ToList()) : null;
            return null;
        });
        answers.On("scene", _ => Doc.Ordered("scene").Select(r => new
        {
            id = r.Id, name = Records.Text(r.Record["name"]), parent = r.Record["parent"]?.DeepClone(), active = r.Record["active"]?.DeepClone(),
            folder = r.Record["folder"]?.DeepClone(), components = (r.Record["components"] as JsonObject ?? []).Select(c => c.Key).ToList(),
        }).ToList());
        answers.On("get", w => Entity(ShellAnswers.Text(w, "id")));
        answers.On("set", w =>
        {
            var (id, component, field) = (ShellAnswers.Text(w, "id"), ShellAnswers.Text(w, "component"), ShellAnswers.Text(w, "field"));
            if (Entity(id)["components"]?[component] is null) throw new EditorException($"entity has no {component}; use add_component");
            Doc.Patch("agent", "scene", id, ["components", component, field], Checked(component, field, Value(w, "value")), Merge(w));
            return null;
        });
        answers.On("set_many", w => { SetMany(w); return null; });
        answers.On("set_fields", w =>
        {
            var (id, component) = (ShellAnswers.Text(w, "id"), ShellAnswers.Text(w, "component"));
            if (Entity(id)["components"]?[component] is null) throw new EditorException($"entity has no {component}; use add_component");
            var values = Value(w, "values") as JsonObject ?? [];
            ComponentOps.Write(Doc, [id], component, new JsonObject(values.Select(v => KeyValuePair.Create(v.Key, Checked(component, v.Key, v.Value)))));
            return null;
        });
        answers.On("add_component", w =>
        {
            var (id, component) = (ShellAnswers.Text(w, "id"), ShellAnswers.Text(w, "component"));
            if (!scene.Rules.Knows(component)) throw new EditorException($"unknown component {component}");
            if (Entity(id)["components"]?[component] is null) ComponentOps.Add(Doc, scene.Rules, [id], component);
            return null;
        });
        answers.On("remove_component", w =>
        {
            var (id, component) = (ShellAnswers.Text(w, "id"), ShellAnswers.Text(w, "component"));
            if (component == "Transform" || Entity(id)["components"]?[component] is null) throw new EditorException($"cannot remove {component}");
            ComponentOps.Remove(Doc, [id], component);
            return null;
        });
        answers.On("reset_component", w => { ComponentOps.Reset(Doc, scene.Rules, [Entity2(w)], ShellAnswers.Text(w, "component")); return null; });
        answers.On("switch_component", w => { ComponentOps.Switch(Doc, [Entity2(w)], ShellAnswers.Text(w, "component"), ShellAnswers.Flag(w, "on")); return null; });
        answers.On("move_component", w => { ComponentOps.Move(Doc, [Entity2(w)], ShellAnswers.Text(w, "component"), (int)(Number(w, "step") ?? 0)); return null; });
        answers.On("section_get", w => Doc.Data.GetValueOrDefault(ShellAnswers.Text(w, "section"))?[ShellAnswers.Text(w, "id")]
            ?? throw new EditorException($"no {ShellAnswers.Text(w, "id")} in {ShellAnswers.Text(w, "section")}"));
        answers.On("section_set", w => { SectionSet(w); return null; });
        answers.On("prefab_state", w => Prefabs.Find(Doc, ShellAnswers.Text(w, "id")) is null ? null : new { name = "", modified = Array.Empty<string>() });
        answers.On("missing_script", w => new { name = ShellAnswers.Text(w, "component"), file = "" });
    }

    private object Inspected()
    {
        var ids = (locked?.Ids ?? Doc.Selection["scene"]).Where(Scene.ContainsKey).ToList();
        return new { kind = "scene", ids, locked = locked is not null, scripts_broken = false };
    }

    private JsonObject Entity(string id) => Scene[id] as JsonObject ?? throw new EditorException($"no entity {id}");

    private string Entity2(Dictionary<string, object?> w) => Entity(ShellAnswers.Text(w, "id")) is not null ? ShellAnswers.Text(w, "id") : "";

    private static object? Merge(Dictionary<string, object?> w) => ShellAnswers.Text(w, "merge") is { Length: > 0 } m ? "remote|" + m : null;

    private static JsonNode? Value(Dictionary<string, object?> w, string name) => w.GetValueOrDefault(name) switch
    {
        JsonElement json => JsonNode.Parse(json.GetRawText()),
        null => null,
        var other => JsonSerializer.SerializeToNode(other),
    };

    private static double? Number(Dictionary<string, object?> w, string name) => Value(w, name) is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;

    /// <summary>Подходит ли значение к полю (как _checked у Python): целое — целым, вектор — без хвостов, выбор — из вариантов.</summary>
    private JsonNode? Checked(string component, string field, JsonNode? value)
    {
        if (scene.Rules.ComponentSpec(component)?[field] is not JsonObject spec) throw new EditorException($"no field {component}.{field}");
        var kind = Records.Text(spec["kind"]) ?? "";
        if (kind == "int" && value is JsonValue n && n.TryGetValue<double>(out var d) && d == Math.Floor(d)) value = (long)d;
        if (kind == "vec3" && value is JsonArray v) value = new JsonArray([.. v.Select(x => x is JsonValue xv && xv.TryGetValue<double>(out var xd) ? (JsonNode)Math.Round(xd, 5) : x?.DeepClone())]);
        bool ok = kind switch
        {
            "float" or "int" => value is JsonValue num && num.TryGetValue<double>(out _),
            "bool" => value is JsonValue b && (b.GetValueKind() is JsonValueKind.True or JsonValueKind.False),
            "vec2" or "vec3" => value is JsonArray a && a.Count == (kind == "vec2" ? 2 : 3),
            "list" => value is JsonArray,
            "enum" => value is JsonValue e && e.GetValueKind() == JsonValueKind.String && (spec["options"] is not JsonArray o || o.Count == 0 || o.Any(x => Records.Text(x) == (string)e!)),
            "str" or "file" or "color" or "entity" => value is JsonValue s && s.GetValueKind() == JsonValueKind.String,
            _ => true,
        };
        if (!ok) throw new EditorException($"{component}.{field} is {kind}");
        return value;
    }

    /// <summary>Одно поле у многих объектов — одна отмена; у вектора — только поменянные числа, остальные оси у каждого свои.</summary>
    private void SetMany(Dictionary<string, object?> w)
    {
        var ids = (Value(w, "ids") as JsonArray ?? []).Select(i => (string)i!).ToList();
        var (component, field) = (ShellAnswers.Text(w, "component"), ShellAnswers.Text(w, "field"));
        var value = Checked(component, field, Value(w, "value"));
        var last = Entity(ids[^1])["components"]?[component]?[field];
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var i in ids)
        {
            var item = Entity(i);
            if (item["components"]?[component] is not JsonObject own) throw new EditorException($"entity {i} has no {component}");
            var fresh = value?.DeepClone();
            if (Several.IsVector(own[field]) && Several.IsVector(last) && Several.IsVector(value) && own[field]!.AsArray().Count == last!.AsArray().Count && last.AsArray().Count == value!.AsArray().Count)
                fresh = Several.OnlyChanged(last.AsArray(), value.AsArray(), own[field]!.AsArray());
            changes[i] = Replaced(item, ["components", component, field], fresh);
        }
        Doc.Edit("agent", "scene", changes, Merge(w));
    }

    /// <summary>Копия записи, где по пути — новое значение (как replaced у Python): по дороге объекты копируются, чужое не трогается.</summary>
    private static JsonObject Replaced(JsonObject record, IReadOnlyList<string> path, JsonNode? value)
    {
        var copy = (JsonObject)record.DeepClone();
        JsonObject at = copy;
        for (int i = 0; i < path.Count - 1; i++)
        {
            if (at[path[i]] is not JsonObject next) at[path[i]] = next = [];
            at = next;
        }
        at[path[^1]] = value?.DeepClone();
        return copy;
    }

    private void SectionSet(Dictionary<string, object?> w)
    {
        var section = ShellAnswers.Text(w, "section");
        var records = Doc.Data.GetValueOrDefault(section) ?? throw new EditorException($"no section {section}");
        var ids = (Value(w, "ids") as JsonArray ?? []).Select(i => (string)i!).ToList();
        var path = (Value(w, "path") as JsonArray ?? []).Select(p => (string)p!).ToList();
        if (ids.Count == 0 || ids.Any(i => !records.ContainsKey(i))) throw new EditorException($"no {string.Join(",", ids)} in {section}");
        Doc.Edit($"change {path[^1]}", section, ids.ToDictionary(i => i, i => (JsonObject?)Replaced(records[i]!.AsObject(), path, Value(w, "value"))), Merge(w));
    }
}

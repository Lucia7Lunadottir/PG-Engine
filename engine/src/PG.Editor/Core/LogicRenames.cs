using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>Правило переименования: узел и его соседи по файлу графа → новые значения узла или null (не трогать).</summary>
public delegate JsonObject? LogicRule(JsonObject node, IReadOnlyList<JsonObject> siblings);

/// <summary>
/// Переименовала переменную, метод, свой тип, значение перечисления, интерфейс или его метод — ссылки едут следом
/// (перенос с editor core/logic/rename.py, type_rename.py, interface_rename.py). Открытые графы правятся в документе
/// (Ctrl+Z), остальные — в своих файлах. Свои C#-скрипты не трогаем: имя в них только называем (FindInScripts).
/// </summary>
public static class LogicRenames
{
    private static readonly Dictionary<string, string> Named = new() { ["Variable"] = "variables", ["Method"] = "methods" };
    private static readonly string[] Typed = ["Variable", "EnumValue", "Make", "Split"];
    private static readonly string[] Uses = ["Implements", "SendMessage", "DoesImplementInterface"];

    private static JsonObject Values(JsonObject node) => node["values"] as JsonObject ?? [];

    private static string? Text(JsonNode? n) => Records.Text(n);

    /// <summary>{тип узла: [поля]}, которые ссылаются на variables… или methods (Field.Choice с source).</summary>
    private static Dictionary<string, List<string>> Refs(SchemaRules rules, string kind)
    {
        var found = new Dictionary<string, List<string>>();
        foreach (var (node, spec) in rules.LogicSpecs)
            foreach (var (name, field) in spec["fields"] as JsonObject ?? [])
                if (Text(field?["kind"]) == "choice" && (Text(field!["source"]) ?? "").Split(':')[0] == kind)
                {
                    if (!found.TryGetValue(node, out var list)) found[node] = list = [];
                    list.Add(name);
                }
        return found;
    }

    /// <summary>{узел: (тип, файл, имя)} у переменных и методов: что сравнивать после правки.</summary>
    public static Dictionary<string, (string Type, string File, string Name)> Names(JsonObject items) =>
        items.Where(e => Named.ContainsKey(Text(e.Value!["type"]) ?? "")).ToDictionary(e => e.Key,
            e => ((string)e.Value!["type"]!, Text(e.Value["file"]) ?? "", Text(Values(e.Value.Map())["Name"]) ?? ""));

    /// <summary>before — Names() до правки, items — раздел logic после. Правки ссылающихся узлов того же файла: {id: запись}.</summary>
    public static Dictionary<string, JsonObject> Follow(SchemaRules rules, Dictionary<string, (string Type, string File, string Name)> before, JsonObject items)
    {
        var changes = new Dictionary<string, JsonObject>();
        foreach (var (i, (kind, file, old)) in before)
        {
            var now = items[i] as JsonObject;
            var fresh = now is null ? old : Text(Values(now)["Name"]) ?? "";
            if (now is null || old.Length == 0 || fresh == old) continue;
            var refs = Refs(rules, Named[kind]);
            foreach (var (j, node) in items)
            {
                var v = node!.Map();
                if ((Text(v["file"]) ?? "") != file || !refs.TryGetValue(Text(v["type"]) ?? "", out var fields)) continue;
                var current = changes.GetValueOrDefault(j) ?? v;
                var values = Records.Merge(Values(current));
                var touched = fields.Where(f => Text(values[f]) == old).ToList();
                if (touched.Count == 0) continue;
                foreach (var f in touched) values[f] = fresh;
                changes[j] = Records.With(current, ("values", values));
            }
        }
        return changes;
    }

    // --- правила ----------------------------------------------------------------------------------
    public static LogicRule TypeRule(string old, string fresh) => (node, _) =>
    {
        var values = Values(node);
        var kind = Text(node["type"]);
        var changed = new JsonObject();
        if (Typed.Contains(kind) && Text(values["Type"]) == old) changed["Type"] = fresh;
        if (kind == "Method")
        {
            if (values["Params"] is JsonArray ps && ps.Any(p => p is JsonObject o && Text(o["Type"]) == old))
                changed["Params"] = new JsonArray([.. ps.Select(p => p is JsonObject o && Text(o["Type"]) == old ? Records.With(o, ("Type", fresh)) : p?.DeepClone())]);
            if (Text(values["Returns"]) == old) changed["Returns"] = fresh;
        }
        return changed.Count > 0 ? Records.Merge(values, changed) : null;
    };

    public static LogicRule ValueRule(string enumName, string old, string fresh) => (node, _) =>
        Text(node["type"]) == "EnumValue" && Text(Values(node)["Type"]) == enumName && Text(Values(node)["Value"]) == old ? Records.With(Values(node), ("Value", fresh)) : null;

    public static LogicRule InterfaceRule(string old, string fresh) => (node, _) =>
        Uses.Contains(Text(node["type"])) && Text(Values(node)["Interface"]) == old ? Records.With(Values(node), ("Interface", fresh)) : null;

    public static LogicRule MethodRule(string face, string old, string fresh) => (node, siblings) =>
    {
        var values = Values(node);
        var kind = Text(node["type"]);
        if (kind == "SendMessage" && Text(values["Interface"]) == face && Text(values["Method"]) == old) return Records.With(values, ("Method", fresh));
        bool promised = siblings.Any(s => Text(s["type"]) == "Implements" && Text(Values(s)["Interface"]) == face);
        return kind == "Method" && promised && Text(values["Name"]) == old ? Records.With(values, ("Name", fresh)) : null;
    };

    /// <summary>Правки узлов документа по правилу: {id: новая запись}. siblings — узлы того же файла графа.</summary>
    public static Dictionary<string, JsonObject> ChangesIn(JsonObject items, LogicRule rule)
    {
        var byFile = items.Select(e => e.Value!.Map()).GroupBy(v => Text(v["file"]) ?? "").ToDictionary(g => g.Key, g => (IReadOnlyList<JsonObject>)g.ToList());
        var found = new Dictionary<string, JsonObject>();
        foreach (var (i, node) in items)
        {
            var v = node!.Map();
            if (Text(v["type"]) != "link" && rule(v, byFile[Text(v["file"]) ?? ""]) is { } values) found[i] = Records.With(v, ("values", values));
        }
        return found;
    }

    /// <summary>Графы на диске, которых нет в документе: поправить их файлы. Возвращает, сколько файлов.</summary>
    public static int RewriteFiles(string project, IReadOnlySet<string> opened, LogicRule rule, IRecordRules rules)
    {
        int count = 0;
        foreach (var path in Directory.EnumerateFiles(project, "*" + LogicFiles.Suffix, SearchOption.AllDirectories))
        {
            if (opened.Contains(Path.GetRelativePath(project, path).Replace('\\', '/'))) continue;
            JsonObject nodes;
            try { nodes = LogicFiles.Load(path, rules); }
            catch (Exception e) when (e is IOException or FormatException) { continue; }
            var siblings = nodes.Select(n => n.Value!.Map()).ToList();
            bool touched = false;
            foreach (var (i, node) in nodes.ToList())
                if (Text(node!["type"]) != "link" && rule(node.Map(), siblings) is { } values)
                {
                    nodes[i] = Records.With(node.Map(), ("values", values));
                    touched = true;
                }
            if (!touched) continue;
            LogicFiles.Save(path, nodes);
            count++;
        }
        return count;
    }

    /// <summary>Свои C#-скрипты, где встречается имя (кроме собранных из «Логики»): их человек правит сам.</summary>
    public static List<string> FindInScripts(string project, string name)
    {
        var generated = Path.GetFullPath(Path.Combine(project, LogicCatalog.CodeFolder));
        return [.. Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(p => !Path.GetFullPath(p).StartsWith(generated + Path.DirectorySeparatorChar) && File.ReadAllText(p).Contains(name))
            .Select(p => Path.GetRelativePath(project, p).Replace('\\', '/'))];
    }

    /// <summary>Файл типа → новое имя (старый .cs убрать), поля других структур этого типа — следом. null — имя занято.</summary>
    public static string? RenameTypeFile(LogicCatalog catalog, string project, string path, string fresh)
    {
        var old = Path.GetFileNameWithoutExtension(path);
        fresh = LogicCatalog.Clean(fresh);
        var target = Path.Combine(Path.GetDirectoryName(path)!, fresh + LogicCatalog.TypeSuffix);
        if (File.Exists(target)) return null;
        File.Move(path, target);
        File.Delete(Path.Combine(project, LogicCatalog.CodeFolder, LogicCatalog.Clean(old) + ".cs"));
        foreach (var other in Directory.EnumerateFiles(project, "*" + LogicCatalog.TypeSuffix, SearchOption.AllDirectories))
        {
            var data = LogicCatalog.LoadType(other);
            if (Text(data["kind"]) != "struct" || !data["fields"]!.AsArray().Any(f => Text(f!["Type"]) == old)) continue;
            LogicCatalog.SaveType(other, Records.With(data, ("fields", new JsonArray([.. data["fields"]!.AsArray().Select(f => Text(f!["Type"]) == old ? Records.With(f.Map(), ("Type", fresh)) : f.DeepClone())]))));
        }
        catalog.CompileTypes(project);
        return target;
    }

    /// <summary>Файл интерфейса → новое имя; его C# — заново, старый .cs убрать. null — имя занято.</summary>
    public static string? RenameInterfaceFile(LogicCatalog catalog, string project, string path, string fresh)
    {
        fresh = ComponentRename.NameOf(fresh);
        var target = Path.Combine(Path.GetDirectoryName(path)!, fresh + LogicCatalog.InterfaceSuffix);
        if (File.Exists(target)) return null;
        var oldCode = Path.Combine(project, LogicCatalog.CodeFolder, ComponentRename.NameOf(Path.GetFileNameWithoutExtension(path)) + ".cs");
        File.Move(path, target);
        File.Delete(oldCode);
        catalog.CompileInterfaces(project);
        return target;
    }
}

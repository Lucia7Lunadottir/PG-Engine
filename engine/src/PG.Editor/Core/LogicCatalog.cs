using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Что «Логика» знает о проекте (перенос с editor core/logic/types.py, interfaces.py и реестров ports.py): свои типы
/// (перечисления и структуры из .pgtype и из кода проекта), интерфейсы (.pginterface) и методы чужих графов и скриптов —
/// по ним узлы Make, Split, Method, CallOn знают свои кружки. У Python это были глобальные словари модулей; здесь —
/// один объект, который держит редактор проекта.
/// </summary>
public sealed partial class LogicCatalog
{
    public const string TypeSuffix = ".pgtype", InterfaceSuffix = ".pginterface", CodeFolder = "Scripts/Logic";
    public const int Format = 1;
    public static readonly string[] Kinds = ["enum", "struct"];
    public static readonly string[] MemberTypes = ["float", "bool", "Text", "Vector3", "Color", "Object"];
    private static readonly Dictionary<string, string> MemberCSharp = new() { ["float"] = "float", ["bool"] = "bool", ["Text"] = "string", ["Vector3"] = "Vector3", ["Color"] = "Color", ["Object"] = "ObjectLink" };
    public static readonly IReadOnlyDictionary<string, string> Maps = new[] { "float", "bool", "Text", "Vector3", "Object" }.ToDictionary(t => $"Text→{t}", t => t);
    public static readonly string[] Takes = ["none", "float", "bool", "Text", "Object"];
    private static readonly Dictionary<string, string> TakesCSharp = new() { ["none"] = "", ["float"] = "float", ["bool"] = "bool", ["Text"] = "string", ["Object"] = "ObjectLink" };

    private readonly Dictionary<string, JsonObject> files = [], code = [];

    /// <summary>Свои типы проекта: из кода, а поверх — из .pgtype (их «Логика» собирает сама — они главнее).</summary>
    public Dictionary<string, JsonObject> Types { get; } = [];

    /// <summary>Интерфейсы проекта: имя → методы [{Name, Takes}].</summary>
    public Dictionary<string, JsonArray> Interfaces { get; } = [];

    /// <summary>Методы других логик и скриптов: компонент → {метод: (параметры, результат, «script»?)}.</summary>
    public Dictionary<string, Dictionary<string, (List<(string Name, string Type)> Args, string Result, bool Script)>> Foreign { get; } = [];

    private readonly HashSet<string> scriptComponents = [];

    [GeneratedRegex(@"\W")]
    private static partial Regex NotWord();

    /// <summary>Имя для C#: буквы, цифры, _; не с цифры.</summary>
    public static string Clean(string text, string fallback = "Value")
    {
        var name = NotWord().Replace(text, "");
        if (name.Length == 0) name = fallback;
        return char.IsDigit(name[0]) ? "_" + name : name;
    }

    private static string Str(JsonNode? n) => Records.Text(n) ?? n?.ToJsonString() ?? "None";

    // --- свои типы ----------------------------------------------------------------------------------
    /// <summary>Те же правила, что у файла: чистые имена, без пустых и повторов.</summary>
    public static JsonObject TypeFrom(JsonObject data)
    {
        if (Records.Text(data["kind"]) == "enum")
            return new JsonObject { ["kind"] = "enum", ["values"] = new JsonArray([.. (data["values"] as JsonArray ?? []).Select(Str).Where(v => v.Trim().Length > 0).Select(v => Clean(v)).Distinct().Select(v => (JsonNode)v)]) };
        return new JsonObject { ["kind"] = "struct", ["fields"] = Fields(data) };
    }

    private static JsonArray Fields(JsonObject data) =>
        [.. (data["fields"] as JsonArray ?? []).OfType<JsonObject>().Select(f => (JsonNode)new JsonObject { ["Name"] = Clean(Str(f["Name"] ?? "")), ["Type"] = f["Type"]?.DeepClone() ?? "float" })];

    /// <summary>Тип из файла; испорченный — пустое перечисление, а не падение.</summary>
    public static JsonObject LoadType(string path)
    {
        var data = ProjectJson.Read(path);
        var kind = Records.Text(data["kind"]) is { } k && Kinds.Contains(k) ? k : "enum";
        if (kind == "enum")
            return new JsonObject { ["kind"] = kind, ["values"] = new JsonArray([.. (data["values"] as JsonArray ?? []).Select(Str).Where(v => v.Trim().Length > 0).Select(v => Clean(v)).Distinct().Select(v => (JsonNode)v)]) };
        return new JsonObject { ["kind"] = kind, ["fields"] = Fields(data) };
    }

    public static void SaveType(string path, JsonObject data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, PyJson.Write(Records.Merge(new JsonObject { ["format"] = Format }, data)) + "\n");
    }

    private static IEnumerable<string> FilesIn(string project, string suffix) =>
        Directory.EnumerateFiles(project, "*" + suffix, SearchOption.AllDirectories).Order(Records.PathOrder);

    /// <summary>Свои типы из файлов .pgtype; типы из кода остаются.</summary>
    public Dictionary<string, JsonObject> TypesIn(string? project)
    {
        files.Clear();
        if (project is not null)
            foreach (var path in FilesIn(project, TypeSuffix)) files[Clean(Path.GetFileNameWithoutExtension(path))] = LoadType(path);
        Merge();
        return new Dictionary<string, JsonObject>(files);
    }

    /// <summary>Сборка скриптов рассказала о public struct и enum проекта («type:Имя»). Тип с тем же именем из .pgtype главнее.</summary>
    public void UseCode(JsonObject raw)
    {
        code.Clear();
        foreach (var (key, node) in raw)
        {
            if (!key.StartsWith("type:") || node is not JsonObject about) continue;
            var entry = TypeFrom(about);
            if (Records.Text(entry["kind"]) == "struct")       // поля из кода: и int, и вложенные структуры — как есть
                entry["fields"] = new JsonArray([.. (about["fields"] as JsonArray ?? []).Select(f => (JsonNode)new JsonObject { ["Name"] = f!["Name"]!.DeepClone(), ["Type"] = f["Type"]!.DeepClone() })]);
            code[key["type:".Length..]] = Records.With(entry, ("code", true), ("namespace", about["namespace"]?.DeepClone() ?? ""));
        }
        Merge();
    }

    private void Merge()
    {
        Types.Clear();
        foreach (var (k, v) in code) Types[k] = v;
        foreach (var (k, v) in files) Types[k] = v;
    }

    public List<string> Namespaces() => [.. Types.Values.Where(t => t["code"] is JsonValue c && (bool)c && (Records.Text(t["namespace"]) ?? "").Length > 0)
        .Select(t => (string)t["namespace"]!).Distinct().Order(StringComparer.Ordinal)];

    public List<string> Enums() => [.. Types.Where(t => Records.Text(t.Value["kind"]) == "enum").Select(t => t.Key).Order(StringComparer.Ordinal)];

    public List<string> Structs() => [.. Types.Where(t => Records.Text(t.Value["kind"]) == "struct").Select(t => t.Key).Order(StringComparer.Ordinal)];

    /// <summary>Поля структуры: [(имя, тип)].</summary>
    public List<(string Name, string Type)> Members(string name) =>
        Types.TryGetValue(name, out var t) && Records.Text(t["kind"]) == "struct" ? [.. t["fields"]!.AsArray().Select(f => ((string)f!["Name"]!, (string)f["Type"]!))] : [];

    /// <summary>Тип C# поля структуры или значения словаря: обычный, тип проекта или незнакомый (float).</summary>
    public string MemberType(string kind) => MemberCSharp.TryGetValue(kind, out var c) ? c : kind == "int" ? "int" : Types.ContainsKey(kind) ? Clean(kind) : "float";

    public string TypeCode(string name, JsonObject data)
    {
        var lines = new List<string> { $"// Собрано из типа «Логики» {name}{TypeSuffix} — правь его на вкладке «Логика», а не этот файл.", "using System.Numerics;", "using PG;", "" };
        if (Records.Text(data["kind"]) == "enum")
        {
            var values = data["values"]!.AsArray().Select(v => (string)v!).ToList();
            return string.Join("\n", [.. lines, $"public enum {Clean(name)}", "{", .. (values.Count > 0 ? values : ["None"]).Select(v => $"    {v},"), "}", ""]);
        }
        var fields = data["fields"]!.AsArray().Select(f => $"    public {MemberType((string)f!["Type"]!)} {f["Name"]};");
        return string.Join("\n", [.. lines, $"public struct {Clean(name)}", "{", .. fields, "}", ""]);
    }

    // --- интерфейсы ---------------------------------------------------------------------------------
    /// <summary>Заголовок метода — один для интерфейса, логики и её пустых заглушек.</summary>
    public static string Head(string name, string takes)
    {
        var kind = TakesCSharp.GetValueOrDefault(takes, "");
        return $"void {ComponentRename.NameOf(name)}(ObjectLink self{(kind.Length > 0 ? $", {kind} value" : "")})";
    }

    /// <summary>Методы файла: [{Name, Takes}]. Испорченный файл — пустой список.</summary>
    public static JsonArray LoadInterface(string path)
    {
        JsonNode? data;
        try { data = JsonNode.Parse(File.ReadAllText(path)); }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { return []; }
        var rows = (data as JsonObject)?["methods"] as JsonArray ?? [];
        return [.. rows.OfType<JsonObject>().Where(r => r["Name"] is { } n && (Records.Text(n) is not "" and not null || Records.Text(n) is null && n is not JsonValue))
            .Select(r => (JsonNode)new JsonObject { ["Name"] = Str(r["Name"]), ["Takes"] = Records.Text(r["Takes"]) is { } t && Takes.Contains(t) ? t : "none" })];
    }

    public static void SaveInterface(string path, JsonArray methods)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, PyJson.Write(new JsonObject { ["format"] = Format, ["methods"] = methods.DeepClone() }) + "\n");
    }

    public Dictionary<string, JsonArray> InterfacesIn(string? project)
    {
        Interfaces.Clear();
        if (project is not null)
            foreach (var path in FilesIn(project, InterfaceSuffix)) Interfaces[ComponentRename.NameOf(Path.GetFileNameWithoutExtension(path))] = LoadInterface(path);
        return new Dictionary<string, JsonArray>(Interfaces);
    }

    /// <summary>Что обещает узел Implements: [(метод, нарисован ли узлом Method в том же графе)].</summary>
    public List<(string Method, bool Drawn)> Promised(JsonObject items, JsonObject node)
    {
        var face = Records.Text(node["values"]?["Interface"]) ?? "";
        var file = Records.Text(node["file"]) ?? "";
        var drawn = items.Select(i => i.Value!.Map()).Where(v => Records.Text(v["type"]) == "Method" && (Records.Text(v["file"]) ?? "") == file)
            .Select(v => Records.Text(v["values"]?["Name"]) ?? "").ToHashSet();
        return Interfaces.TryGetValue(ComponentRename.NameOf(face), out var methods) ? [.. methods.Select(m => ((string)m!["Name"]!, drawn.Contains((string)m["Name"]!)))] : [];
    }

    public static string InterfaceCode(string name, JsonArray methods) =>
        string.Join("\n", [$"// Собрано из интерфейса «Логики» {name}{InterfaceSuffix} — правь его на вкладке «Логика», а не этот файл.", "using PG;", "",
            $"public interface {ComponentRename.NameOf(name)}", "{", .. methods.Select(m => $"    {Head((string)m!["Name"]!, (string)m["Takes"]!)};"), "}", ""]);

    private static string Put(string project, string name, string text)
    {
        var path = Path.Combine(project, CodeFolder, name + ".cs");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text);       // тот же текст — не трогать: лишняя пересборка
        return path;
    }

    /// <summary>Каждый тип → Scripts/Logic/Имя.cs. Возвращает собранные пути.</summary>
    public List<string> CompileTypes(string project) => [.. TypesIn(project).Select(t => Put(project, t.Key, TypeCode(t.Key, t.Value)))];

    /// <summary>Каждый интерфейс → Scripts/Logic/Имя.cs. Возвращает собранные пути.</summary>
    public List<string> CompileInterfaces(string project) => [.. InterfacesIn(project).Select(f => Put(project, f.Key, InterfaceCode(f.Key, f.Value)))];

    // --- методы чужих графов и скриптов -------------------------------------------------------------
    /// <summary>Методы скриптов проекта (присылает движок после сборки); прежние забыть. Логика с тем же именем главнее.</summary>
    public void UseScripts(JsonObject methods)
    {
        foreach (var name in scriptComponents) Foreign.Remove(name);
        scriptComponents.Clear();
        foreach (var (name, found) in methods)
        {
            if (Foreign.ContainsKey(name)) continue;
            Foreign[name] = found!.Map().ToDictionary(m => m.Key, m => (
                m.Value![0]!.AsArray().Select(a => ((string)a![0]!, (string)a[1]!)).ToList(), (string)m.Value[1]!, true));
            scriptComponents.Add(name);
        }
    }

    /// <summary>Запомнить методы графа component (узлы Method). true — поменялись (кружки CallOn пора перерисовать).</summary>
    public bool Remember(string component, JsonObject nodes)
    {
        var methods = new Dictionary<string, (List<(string, string)>, string, bool)>();
        foreach (var (_, node) in nodes)
        {
            var v = node!.Map();
            if (Records.Text(v["type"]) != "Method") continue;
            var values = v["values"] as JsonObject ?? [];
            methods[Records.Text(values["Name"]) ?? ""] = (LogicPorts.Params(values), LogicPorts.Returns(values), false);
        }
        bool changed = !Foreign.TryGetValue(component, out var old) || old.Count != methods.Count
            || old.Any(m => !methods.TryGetValue(m.Key, out var x) || x.Item2 != m.Value.Result || !x.Item1.SequenceEqual(m.Value.Args));
        scriptComponents.Remove(component);
        Foreign[component] = methods;
        return changed;
    }
}

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.LogicGraph;

/// <summary>
/// Что сборщику надо знать о проекте, кроме самого графа: описания узлов, свои типы и интерфейсы, методы других графов
/// (для CallOn), имена компонентов (переменная типа Director — объект с ним), виды ассетов. Всё это присылает редактор.
/// </summary>
public sealed partial class Project
{
    /// <summary>Тип параметра или переменной → кружок узла.</summary>
    private readonly Dictionary<string, string> port = new()
    {
        ["float"] = "float", ["bool"] = "bool", ["Text"] = "string", ["Vector3"] = "vector3", ["Color"] = "color",
        ["Object"] = "object", ["float[]"] = "array", ["bool[]"] = "array", ["Text[]"] = "array", ["Vector3[]"] = "array",
        ["Object[]"] = "array",
    };

    /// <summary>Тип параметра или переменной → тип C#.</summary>
    private readonly Dictionary<string, string> csharp = new()
    {
        ["float"] = "float", ["bool"] = "bool", ["Text"] = "string", ["Vector3"] = "Vector3", ["Color"] = "Color",
        ["Object"] = "ObjectLink", ["float[]"] = "float[]", ["bool[]"] = "bool[]", ["Text[]"] = "string[]",
        ["Vector3[]"] = "Vector3[]", ["Object[]"] = "ObjectLink[]",
    };

    /// <summary>Словари «Логики»: тип переменной → тип значения.</summary>
    public static readonly Dictionary<string, string> Maps = new()
    {
        ["Text→float"] = "float", ["Text→bool"] = "bool", ["Text→Text"] = "Text", ["Text→Vector3"] = "Vector3", ["Text→Object"] = "Object",
    };

    /// <summary>Поля своей структуры и словаря: тип → тип C#.</summary>
    private static readonly Dictionary<string, string> MemberCsharp = new()
    {
        ["float"] = "float", ["bool"] = "bool", ["Text"] = "string", ["Vector3"] = "Vector3", ["Color"] = "Color", ["Object"] = "ObjectLink",
    };

    public Project(JsonObject specs, JsonObject types, JsonObject foreign, JsonObject interfaces, IEnumerable<string> components, JsonObject assets)
    {
        Specs = specs;
        Types = types;
        Foreign = foreign;
        Interfaces = interfaces;
        Components = [.. components];
        Assets = assets;
        foreach (var (kind, about) in assets)
        {
            string name = kind["asset:".Length..];
            port[name] = kind;
            csharp[name] = about!["link"]!.GetValue<string>();
        }
    }

    public JsonObject Specs { get; }

    public JsonObject Types { get; }

    public JsonObject Foreign { get; }

    public JsonObject Interfaces { get; }

    public HashSet<string> Components { get; }

    public JsonObject Assets { get; }

    /// <summary>Описание узла по его виду; незнакомый — пустое.</summary>
    public JsonObject Spec(string kind) => Specs[kind] as JsonObject ?? [];

    public string? Port(string kind) => port.GetValueOrDefault(kind);

    /// <summary>Тип переменной — имя компонента (Director, Light…): объект с этим компонентом.</summary>
    public bool IsComponentObject(string kind)
    {
        bool plain = port.ContainsKey(kind) || kind is "Event" or "Prefab" or "Transform";
        return Components.Contains(kind) && !plain && !Types.ContainsKey(kind);
    }

    /// <summary>Кружок переменной по её типу: массив — array, объект (и с компонентом) — object; незнакомый — otherwise.</summary>
    public string VariablePort(string kind, string otherwise)
    {
        if (kind.EndsWith("[]", StringComparison.Ordinal))
            return "array";
        if (IsComponentObject(kind))
            return "object";
        return port.GetValueOrDefault(kind, otherwise);
    }

    /// <summary>Тип C# параметра или результата: обычный, словарь, свой тип проекта; незнакомый — float.</summary>
    public string Csharp(string kind)
    {
        if (csharp.TryGetValue(kind, out var known))
            return known;
        if (Maps.TryGetValue(kind, out var value))
            return $"System.Collections.Generic.Dictionary<string, {MemberType(value)}>";
        if (IsData(kind))
            return $"global::PG.DataLink<{Clean(kind)}>";
        return Types.ContainsKey(kind) ? Clean(kind) : "float";
    }

    /// <summary>Класс файлов .pgdata (свой тип вида data или GameData из скриптов): переменная — ссылка на файл.</summary>
    public bool IsData(string kind) => Types[kind] is JsonObject type && Text(type["kind"]) == "data";

    /// <summary>Тип C# поля своей структуры или значения словаря.</summary>
    public string MemberType(string kind) =>
        MemberCsharp.GetValueOrDefault(kind) ?? (kind == "int" ? "int" : Types.ContainsKey(kind) ? Clean(kind) : "float");

    [GeneratedRegex(@"\W")]
    private static partial Regex NotWord();

    /// <summary>Имя для C#: буквы, цифры, _; не с цифры.</summary>
    public static string Clean(string text, string fallback = "Value")
    {
        string name = NotWord().Replace(text, "");
        if (name.Length == 0)
            name = fallback;
        return char.IsDigit(name[0]) ? "_" + name : name;
    }

    /// <summary>Поля своей структуры: [(имя, тип)].</summary>
    public List<(string Name, string Type)> Members(string name)
    {
        if (Types[name] is not JsonObject type || Text(type["kind"]) is not ("struct" or "data"))
            return [];
        return [.. (type["fields"] as JsonArray ?? []).Select(f => (Text(f!["Name"]), Text(f["Type"])))];
    }

    public List<string> Structs() => [.. Types.Where(t => Text(t.Value!["kind"]) == "struct").Select(t => t.Key).Order(StringComparer.Ordinal)];

    /// <summary>Пространства имён типов из кода проекта — их using в собранном C#.</summary>
    public List<string> Namespaces() =>
        [.. Types.Select(t => t.Value as JsonObject).Where(t => t is not null && PyText.Truthy(t["code"]) && PyText.Truthy(t["namespace"]))
            .Select(t => Text(t!["namespace"])).Distinct().Order(StringComparer.Ordinal)];

    /// <summary>Строка из JSON; нет — пусто.</summary>
    public static string Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : "";

    /// <summary>Вид ассета по имени типа «Логики»: Timeline → asset:Timeline; не ассет — null.</summary>
    public string? Asset(string name) => Assets.ContainsKey("asset:" + name) ? "asset:" + name : null;

    public string AssetLink(string kind) => Text(Assets[kind]!["link"]);
}

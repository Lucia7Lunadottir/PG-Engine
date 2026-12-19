using System.Numerics;
using System.Reflection;
using System.Text.Json;

namespace PG.EditorHost;

/// <summary>Рассказывает редактору, какие компоненты есть в коде игры и какие у них поля.</summary>
public static class Describer
{
    /// <summary>Так редактор отличает скрипт состояния от компонента.</summary>
    private const string GraphPrefix = "graph:";
    private const string StatePrefix = "state:", DataPrefix = "data:", CallPrefix = "calls:", MethodPrefix = "methods:", NodePrefix = "node:", NodeProblems = "nodeproblems:", TypePrefix = "type:";

    public static string Describe(GameCode code)
    {
        var result = new Dictionary<string, Dictionary<string, object>>();
        foreach (var component in code.Components)
            result[component.Name] = Fields(component.Type, component.Type.GetFields(BindingFlags.Public | BindingFlags.Instance));
        foreach (var (name, type) in code.Behaviours)
            result[StatePrefix + name] = Fields(type, ScriptFields.Of(type));
        foreach (var (name, type) in code.DataTypes)
            result[DataPrefix + name] = Fields(type, ScriptFields.Of(type));
        foreach (var (name, type) in code.GraphKinds)
            result[GraphPrefix + name] = GraphKindDescriber.Describe(type);
        // PgLater_… и PgLoop_… — продолжения после Delay и круги циклов «Логики»: служебные, в «Что вызвать» их не показываем
        foreach (var group in code.Calls.Values.Where(c => !c.Method.StartsWith("PgLater_", StringComparison.Ordinal) && !c.Method.StartsWith("PgLoop_", StringComparison.Ordinal)).GroupBy(c => c.Component))
            result[CallPrefix + group.Key] = group.ToDictionary(c => c.Method, object (c) => c.Kind);
        foreach (var component in code.Components)
            if (ScriptMethods.Of(component.Type) is { Count: > 0 } methods)
                result[MethodPrefix + component.Name] = methods;
        foreach (var (name, about) in LogicTypes.Describe(code.Source)) result[TypePrefix + name] = about;
        var problems = new List<string>();
        foreach (var (name, about) in LogicNodes.Describe(code.Source, problems))
            result[NodePrefix + name] = about;
        if (problems.Count > 0)
            result[NodeProblems] = problems.Select((p, i) => (p, i)).ToDictionary(x => x.i.ToString(), object (x) => x.p);
        return JsonSerializer.Serialize(result);
    }

    internal static Dictionary<string, object> Fields(Type type, IEnumerable<FieldInfo> list)
    {
        var fields = new Dictionary<string, object>();
        var sample = Activator.CreateInstance(type)!;
        foreach (var field in list)
        {
            if (field.IsInitOnly || field.GetCustomAttribute<HideInInspectorAttribute>() is not null || Field(field, field.GetValue(sample)) is not { } about)
                continue;
            if (field.GetCustomAttribute<HeaderAttribute>() is { } header)
                fields[header.Text] = new Dictionary<string, object> { ["kind"] = "header", ["default"] = "" };
            if (field.GetCustomAttribute<TooltipAttribute>() is { } tip) about["tip"] = tip.Text;
            fields[field.Name] = about;
        }
        return fields;
    }

    private static Dictionary<string, object>? Field(FieldInfo field, object? value)
    {
        Dictionary<string, object> About(string kind, object start) => new() { ["kind"] = kind, ["default"] = start };
        if (field.FieldType == typeof(string))
            return field.GetCustomAttribute<AssetAttribute>() is { } asset
                ? new Dictionary<string, object>(About("file", value ?? "")) { ["options"] = asset.Extensions } : About("str", value ?? "");
        if (field.FieldType.IsArray && Element(field.FieldType.GetElementType()!) is { } item)      // массив — список строк с полем Value
            return new Dictionary<string, object>(About("list", Array.Empty<object>())) { ["item"] = new Dictionary<string, object> { ["Value"] = item } };
        if (field.FieldType.IsEnum)
            return new Dictionary<string, object>(About("enum", value!.ToString()!)) { ["options"] = Enum.GetNames(field.FieldType) };
        if (ScriptFields.IsAssetLink(field.FieldType))          // любой ассет — выбор файла подходящих расширений
            return new Dictionary<string, object>(About("file", "")) { ["options"] = ScriptFields.FilesOf(field.FieldType) };
        var about = value switch
        {
            float f => About("float", f),
            int i => About("int", i),
            bool b => About("bool", b),
            Vector3 v => About("vec3", new[] { v.X, v.Y, v.Z }),
            PG.Color c => About("color", c.ToHex()),
            ObjectLink => About("entity", ""),
            GameEvent => About("event", Array.Empty<object>()),
            _ => null,
        };
        if (about is not null && field.GetCustomAttribute<RangeAttribute>() is { } range)
            (about["min"], about["max"], about["slider"]) = (range.Min, range.Max, true);
        if (about is not null && field.GetCustomAttribute<OnlyWithAttribute>() is { } with)
            about["options"] = with.Components;        // в «Свойствах» — только объекты с этими компонентами
        return about;
    }

    /// <summary>Поле одной строки списка для элемента массива.</summary>
    private static Dictionary<string, object>? Element(Type type) =>
        type == typeof(float) ? new() { ["kind"] = "float", ["default"] = 0f }
        : type == typeof(int) ? new() { ["kind"] = "int", ["default"] = 0 }
        : type == typeof(bool) ? new() { ["kind"] = "bool", ["default"] = false }
        : type == typeof(string) ? new() { ["kind"] = "str", ["default"] = "" }
        : type == typeof(Vector3) ? new() { ["kind"] = "vec3", ["default"] = new[] { 0f, 0f, 0f } }
        : type == typeof(ObjectLink) ? new() { ["kind"] = "entity", ["default"] = "" }
        : ScriptFields.IsAssetLink(type) ? new() { ["kind"] = "file", ["default"] = "", ["options"] = ScriptFields.FilesOf(type) }      // PrefabLink[] — список файлов
        : null;
}

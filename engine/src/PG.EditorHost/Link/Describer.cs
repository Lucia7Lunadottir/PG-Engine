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

    /// <summary>Поля скрипта для «Свойств» — тот же описатель, что у встроенных компонентов. Непонятные поля скриптов не показываются.</summary>
    private static Dictionary<string, object> Fields(Type type, IEnumerable<FieldInfo> list) => FieldDescriber.Fields(type, list, []);
}

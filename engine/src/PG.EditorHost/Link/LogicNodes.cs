using System.Numerics;
using System.Reflection;

namespace PG.EditorHost;

/// <summary>
/// Методы игры с [LogicNode] — для редактора: из них «Логика» делает узлы (её 12.12: «можно ли делать кастомные ноды
/// для отдельного проекта»). Сами узлы зовут метод напрямую в собранном C#, без поиска по имени во время игры.
/// </summary>
public static class LogicNodes
{
    /// <summary>Тип C# → тип «Логики» (как у переменных). Чего нет — метод не узел.</summary>
    private static readonly Dictionary<Type, string> Kinds = new()
    {
        [typeof(float)] = "float", [typeof(int)] = "int", [typeof(bool)] = "bool", [typeof(string)] = "Text",
        [typeof(Vector3)] = "Vector3", [typeof(Color)] = "Color", [typeof(ObjectLink)] = "Object",
        [typeof(float[])] = "float[]", [typeof(bool[])] = "bool[]", [typeof(string[])] = "Text[]",
        [typeof(Vector3[])] = "Vector3[]", [typeof(ObjectLink[])] = "Object[]",
    };

    /// <summary>Узлы по именам «Класс.Метод»; problems — помеченные, но неподходящие методы (их редактор называет в «Консоли»).</summary>
    public static Dictionary<string, Dictionary<string, object>> Describe(Assembly? game, List<string> problems)
    {
        var found = new Dictionary<string, Dictionary<string, object>>();
        if (game is null) return found;
        foreach (var type in game.GetTypes())
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                if (method.GetCustomAttribute<LogicNodeAttribute>() is { } mark)
                    if (About(type, method, mark, out var why) is { } about)
                        found[$"{type.Name}.{method.Name}"] = about;
                    else problems.Add($"{type.Name}.{method.Name}: {why}");
        return found;
    }

    private static Dictionary<string, object>? About(Type type, MethodInfo method, LogicNodeAttribute mark, out string why)
    {
        why = "";
        if (!method.IsStatic || !method.IsPublic || !(type.IsPublic || type.IsNestedPublic))
        {
            why = "узел — только public static метод public класса";
            return null;
        }
        var args = new List<string[]>();
        foreach (var p in method.GetParameters())
        {
            if (p.ParameterType.IsByRef || !Kinds.TryGetValue(p.ParameterType, out var kind))
            {
                why = $"параметр {p.Name}: тип {p.ParameterType.Name} узел не понимает";
                return null;
            }
            args.Add([p.Name ?? "Value", kind]);
        }
        string returns = "none";
        if (method.ReturnType != typeof(void) && !Kinds.TryGetValue(method.ReturnType, out returns!))
        {
            why = $"результат {method.ReturnType.Name} узел не понимает";
            return null;
        }
        return new Dictionary<string, object>
        {
            ["call"] = $"global::{type.FullName!.Replace('+', '.')}.{method.Name}", ["category"] = mark.Category.Length > 0 ? mark.Category : type.Name,
            ["tip"] = mark.Tip, ["params"] = args, ["returns"] = returns,
        };
    }
}

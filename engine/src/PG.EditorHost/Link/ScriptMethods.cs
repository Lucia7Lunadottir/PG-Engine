using System.Numerics;
using System.Reflection;

namespace PG.EditorHost;

/// <summary>
/// Открытые методы компонента-скрипта для «Логики» (её 14.12: «с двумя или больше параметрами не вызвать — ущербно»):
/// сколько угодно параметров и результат, как у функций C++ в Blueprint. Узел CallOn рисует кружок на каждый параметр.
/// <para>
/// Метод подходит, если все его параметры и результат — типы, которые «Логика» умеет вести по проводу:
/// число, галочка, текст, Vector3, Color, объект (ObjectLink), ассет (TimelineLink…) и массивы простых типов.
/// </para>
/// </summary>
public static class ScriptMethods
{
    /// <summary>Тип C# → имя типа «Логики» (editor: core/logic/ports.py, PORT).</summary>
    private static readonly Dictionary<Type, string> Known = new()
    {
        [typeof(float)] = "float",
        [typeof(double)] = "float",
        [typeof(int)] = "int",
        [typeof(bool)] = "bool",
        [typeof(string)] = "Text",
        [typeof(Vector3)] = "Vector3",
        [typeof(Color)] = "Color",
        [typeof(ObjectLink)] = "Object",
        [typeof(float[])] = "float[]",
        [typeof(bool[])] = "bool[]",
        [typeof(string[])] = "Text[]",
        [typeof(Vector3[])] = "Vector3[]",
        [typeof(ObjectLink[])] = "Object[]",
    };

    /// <summary>Имя метода → [[[имя параметра, тип], …], тип результата ("none" — ничего не отдаёт), "script"].</summary>
    public static Dictionary<string, object> Of(Type component)
    {
        var found = new Dictionary<string, object>();
        var flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var method in component.GetMethods(flags))
        {
            if (method.IsSpecialName || method.IsGenericMethod || found.ContainsKey(method.Name)) continue;      // свойства и перегрузки — мимо
            if (method.Name.StartsWith("PgLater_", StringComparison.Ordinal) || method.Name.StartsWith("PgLoop_", StringComparison.Ordinal)) continue;
            var takes = method.GetParameters();
            if (takes.Any(p => p.ParameterType.IsByRef || p.Name is null || TypeOf(p.ParameterType) is null)) continue;
            string? gives = method.ReturnType == typeof(void) ? "none" : TypeOf(method.ReturnType);
            if (gives is null) continue;
            var args = takes.Select(p => new[] { p.Name!, TypeOf(p.ParameterType)! }).ToArray();
            found[method.Name] = new object[] { args, gives, "script" };
        }
        return found;
    }

    private static string? TypeOf(Type type)
    {
        if (Known.TryGetValue(type, out var name)) return name;
        bool asset = type.IsValueType && typeof(IAssetLink).IsAssignableFrom(type) && !type.IsGenericType;
        return asset ? type.Name.Replace("Link", "") : null;          // TimelineLink → Timeline, как в списке типов «Логики»
    }
}

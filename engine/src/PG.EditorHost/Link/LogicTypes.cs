using System.Numerics;
using System.Reflection;

namespace PG.EditorHost;

/// <summary>
/// Структуры и перечисления из кода игры — для «Логики» (её 12.12: «а я что, другие штуки из кода не смогу использовать?»):
/// в списках типов (Make, Split, FromJson, тип переменной, EnumValue) они стоят рядом со «Своими типами» (.pgtype).
/// Берутся <c>public struct</c> (кроме компонентов) с их public полями, <c>public enum</c> и классы файлов .pgdata
/// (<c>: GameData</c>, её 19.12) — у них в «Логике» переменная-ссылка на файл и узел Split по полям.
/// </summary>
public static class LogicTypes
{
    private static readonly Dictionary<Type, string> Plain = new()
    {
        [typeof(float)] = "float", [typeof(int)] = "int", [typeof(bool)] = "bool", [typeof(string)] = "Text",
        [typeof(Vector3)] = "Vector3", [typeof(Color)] = "Color", [typeof(ObjectLink)] = "Object",
    };

    private static readonly Dictionary<Type, string> DataOnly = new()
    {
        [typeof(int)] = "int", [typeof(PrefabLink)] = "Prefab", [typeof(PrefabLink[])] = "Prefab[]",
    };

    public static Dictionary<string, Dictionary<string, object>> Describe(Assembly? game)
    {
        var found = new Dictionary<string, Dictionary<string, object>>();
        if (game is null) return found;
        var types = game.GetTypes().Where(Wanted).ToList();
        var names = types.ToDictionary(t => t, t => t.Name);
        foreach (var type in types)
            found[type.Name] = type.IsEnum
                ? new() { ["kind"] = "enum", ["values"] = Enum.GetNames(type), ["namespace"] = type.Namespace ?? "" }
                : new() { ["kind"] = IsData(type) ? "data" : "struct", ["fields"] = Fields(type, names), ["namespace"] = type.Namespace ?? "" };
        return found;
    }

    private static bool IsData(Type t) => t.IsClass && !t.IsAbstract && t.IsSubclassOf(typeof(GameData));

    private static bool Wanted(Type t) =>
        (t.IsPublic || t.IsNestedPublic) && !t.IsNested && !t.IsGenericType && !t.Name.Contains('<')
        && (t.IsEnum || IsData(t) || (t.IsValueType && !t.IsPrimitive && !typeof(IComponent).IsAssignableFrom(t)))
        && t.Namespace?.StartsWith("PG.Generated", StringComparison.Ordinal) != true
        && !t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IGameInput<>));      // управление — не данные

    private static List<Dictionary<string, string>> Fields(Type type, Dictionary<Type, string> names)
    {
        var fields = new List<Dictionary<string, string>>();
        foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => !f.IsInitOnly))
            if ((IsData(type) && DataOnly.TryGetValue(f.FieldType, out var extra) ? extra : Kind(f.FieldType, names)) is { } kind)
                fields.Add(new() { ["Name"] = f.Name, ["Type"] = kind });
        return fields;
    }

    private static string? Kind(Type t, Dictionary<Type, string> names) =>
        Plain.TryGetValue(t, out var plain) ? plain
        : names.TryGetValue(t, out var own) ? own
        : t.IsArray && t.GetElementType() is { } e && Plain.TryGetValue(e, out var item) && e != typeof(int) && e != typeof(Color) ? item + "[]"
        : null;
}

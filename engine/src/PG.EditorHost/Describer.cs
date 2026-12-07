using System.Numerics;
using System.Reflection;
using System.Text.Json;

namespace PG.EditorHost;

/// <summary>Рассказывает редактору, какие компоненты есть в коде игры и какие у них поля.</summary>
public static class Describer
{
    public static string Describe(GameCode code)
    {
        var result = new Dictionary<string, Dictionary<string, object>>();
        foreach (var component in code.Components)
        {
            var fields = new Dictionary<string, object>();
            var sample = Activator.CreateInstance(component.Type)!;
            foreach (var field in component.Type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                if (Field(field.GetValue(sample)) is { } description) fields[field.Name] = description;
            result[component.Name] = fields;
        }
        return JsonSerializer.Serialize(result);
    }

    private static object? Field(object? value) => value switch
    {
        float f => new { kind = "float", @default = f },
        int i => new { kind = "int", @default = i },
        bool b => new { kind = "bool", @default = b },
        Vector3 v => new { kind = "vec3", @default = new[] { v.X, v.Y, v.Z } },
        _ => null,
    };
}

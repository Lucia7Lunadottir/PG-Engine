using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PG;

/// <summary>
/// Объект ↔ текст JSON, как JsonUtility в Unity (её 12.12): <c>JsonUtility.ToJson(stats, true)</c>,
/// <c>JsonUtility.FromJson&lt;Stats&gt;(text)</c>. Вместе с <see cref="Files"/> — свои файлы данных игры.
/// <para>Как в Unity: пишутся поля <c>public</c> и с <c>[SerializeField]</c> (и скрытые [HideInInspector]); свойства и
/// <c>[NonSerialized]</c> — нет. Числа, текст, галочки, Vector3, Color, перечисления (именами), массивы, списки,
/// словари с текстовым ключом и вложенные структуры. Ссылки на объекты сцены (ObjectLink) не пишутся: после загрузки
/// игры их нет, как и в Unity.</para>
/// Испорченный текст игру не роняет: FromJson вернёт пустое значение, а «Консоль» скажет, что не так.
/// </summary>
public static class JsonUtility
{
    private static readonly JsonSerializerOptions Plain = Make(false), Pretty = Make(true);

    public static string ToJson(object? value, bool prettyPrint = false) =>
        value is null ? "" : JsonSerializer.Serialize(value, value.GetType(), prettyPrint ? Pretty : Plain);

    public static T FromJson<T>(string json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json) ? default! : JsonSerializer.Deserialize<T>(json, Plain) ?? default!;
        }
        catch (JsonException e)
        {
            Debug.LogWarning($"JsonUtility.FromJson<{typeof(T).Name}>: {e.Message}");
            return default!;
        }
    }

    /// <summary>Поменять в value только поля, которые есть в тексте; остальные — как были.</summary>
    public static void FromJsonOverwrite<T>(string json, ref T value)
    {
        JsonObject? given;
        try
        {
            given = JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException e)
        {
            Debug.LogWarning($"JsonUtility.FromJsonOverwrite<{typeof(T).Name}>: {e.Message}");
            return;
        }
        if (given is null || value is null) return;
        object boxed = value;                           // у структуры поля меняются в копии, потом она — обратно
        foreach (var field in Fields(boxed.GetType()))
            if (given.TryGetPropertyValue(field.Name, out var node))
                try
                {
                    field.SetValue(boxed, node.Deserialize(field.FieldType, Plain));
                }
                catch (JsonException e)
                {
                    Debug.LogWarning($"JsonUtility.FromJsonOverwrite: {field.Name} — {e.Message}");
                }
        value = (T)boxed;
    }

    /// <summary>Какие поля пишутся: public или [SerializeField], не readonly, не [NonSerialized], не ссылки на сцену.</summary>
    private static IEnumerable<FieldInfo> Fields(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Where(f => !f.IsInitOnly
            && (f.IsPublic || f.GetCustomAttribute<SerializeFieldAttribute>() is not null)
            && !f.IsDefined(typeof(NonSerializedAttribute)) && f.FieldType != typeof(ObjectLink) && f.FieldType != typeof(ObjectLink[]));

    private static JsonSerializerOptions Make(bool indented) => new()
    {
        WriteIndented = indented,
        IncludeFields = true,
        Converters = { new JsonStringEnumConverter() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { UnityRules } },
    };

    /// <summary>Свои типы игры — по правилам Unity; Vector3, Color и прочее из .NET — как есть (поля X, Y, Z и r, g, b, a).</summary>
    private static void UnityRules(JsonTypeInfo info)
    {
        if (info.Kind != JsonTypeInfoKind.Object || info.Type.Namespace?.StartsWith("System", StringComparison.Ordinal) == true)
            return;
        info.Properties.Clear();
        foreach (var field in Fields(info.Type))
        {
            var property = info.CreateJsonPropertyInfo(field.FieldType, field.Name);
            property.Get = field.GetValue;
            property.Set = field.SetValue;
            info.Properties.Add(property);
        }
    }
}

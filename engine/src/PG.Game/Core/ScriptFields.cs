using System.Numerics;
using System.Reflection;
using PG.Core;

namespace PG;

/// <summary>Поля классов игры, которые показывает редактор: скрипты состояний и файлы данных.</summary>
public static class ScriptFields
{
    /// <summary>public или с пометкой [SerializeField].</summary>
    public static IEnumerable<FieldInfo> Of(Type type) => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
        .Where(f => !f.IsInitOnly && (f.IsPublic || f.GetCustomAttribute<SerializeFieldAttribute>() is not null) && f.GetCustomAttribute<HideInInspectorAttribute>() is null);

    /// <summary>Ссылка на ассет (PrefabLink, TimelineLink, AudioClipLink, DataLink…): в сцене — путь к файлу.</summary>
    public static bool IsAssetLink(Type type) => type.IsValueType && typeof(IAssetLink).IsAssignableFrom(type);

    /// <summary>Какие файлы подходят ссылке: [AssetFiles] на её типе.</summary>
    public static string[] FilesOf(Type link) =>
        link.IsGenericType && link.GetGenericTypeDefinition() == typeof(GraphLink<>) ? [GraphKinds.FileOf(link.GetGenericArguments()[0])]
        : link.GetCustomAttribute<AssetFilesAttribute>()?.Extensions ?? [];

    public static void Fill(object target, ComponentReader r)
    {
        foreach (var f in Of(target.GetType()))
        {
            object? value = f.GetValue(target) switch
            {
                float v => r.Float(f.Name, v),
                int v => (int)r.Float(f.Name, v),
                bool v => r.Bool(f.Name, r.Float(f.Name, v ? 1 : 0) > .5f),      // из Unity «да» приходит числом
                Vector3 v => r.Vector(f.Name, v),
                Color v => new Color(r.Color(f.Name, v.RGB), v.a),
                ObjectLink => new ObjectLink(r.Text(f.Name, "")),
                Enum v => Enum.TryParse(f.FieldType, r.Text(f.Name, ""), out var chosen) ? chosen : v,
                var v when f.FieldType == typeof(string) => r.Text(f.Name, v as string ?? ""),
                _ when IsAssetLink(f.FieldType) => Activator.CreateInstance(f.FieldType, r.Text(f.Name, "")),
                _ when f.FieldType.GetElementType() is { } item && f.FieldType.IsArray => Items(r, f.Name, item),
                _ => null,
            };
            if (value is not null) f.SetValue(target, value);
        }
    }

    /// <summary>Список (её 19.12: «что выпадает с орка» — PrefabLink[]): в файле — [{"Value": …}], как в сцене.</summary>
    private static Array? Items(ComponentReader r, string name, Type item)
    {
        var read = r.List(name, row => One(row, item));
        if (read.Any(value => value is null)) return null;                  // такой список пока не читается — не трогать
        var array = Array.CreateInstance(item, read.Length);
        for (int index = 0; index < read.Length; index++) array.SetValue(read[index], index);
        return array;
    }

    private static object? One(ComponentReader row, Type item) => item switch
    {
        _ when item == typeof(float) => row.Float("Value", 0),
        _ when item == typeof(int) => (int)row.Float("Value", 0),
        _ when item == typeof(bool) => row.Bool("Value", false),
        _ when item == typeof(string) => row.Text("Value", ""),
        _ when item == typeof(Vector3) => row.Vector("Value", default),
        _ when item == typeof(ObjectLink) => new ObjectLink(row.Text("Value", "")),
        _ when IsAssetLink(item) => Activator.CreateInstance(item, row.Text("Value", "")),
        _ => null,
    };
}

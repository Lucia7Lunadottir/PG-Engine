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
    public static string[] FilesOf(Type link) => link.GetCustomAttribute<AssetFilesAttribute>()?.Extensions ?? [];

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
                _ => null,
            };
            if (value is not null) f.SetValue(target, value);
        }
    }
}

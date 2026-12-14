using System.Reflection;
using System.Text.Json;

namespace PG.EditorHost;

/// <summary>
/// Виды ассетов движка для редактора (её правило 14.12: ассеты — ссылками, не текстом): все struct с IAssetLink в PG.Game.
/// Для каждого: тип в «Логике» (asset:Timeline), ссылка C# и какие файлы подходят. Пишется при сборке движка
/// (<c>--assets путь</c>, engine/build.sh) в editor/pg_editor/data/assets.generated.json.
/// </summary>
public static class Assets
{
    /// <summary>Тип ассета в «Логике» и событиях: TimelineLink → asset:Timeline.</summary>
    public static string KindOf(Type link) => "asset:" + link.Name.Replace("Link", "");

    /// <summary>Все виды ассетов: {asset:Timeline: {link, files}}. DataLink&lt;T&gt; — у каждого скрипта свой, здесь его нет.</summary>
    public static string Describe()
    {
        var found = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var type in typeof(IAssetLink).Assembly.GetTypes().Where(t => ScriptFields.IsAssetLink(t) && !t.IsGenericType))
        {
            var about = new Dictionary<string, object> { ["link"] = $"global::{type.FullName}", ["files"] = ScriptFields.FilesOf(type) };
            if (type.GetCustomAttribute<ImportSettingsAttribute>() is { } import)
                about["settings"] = BuiltinComponents.Fields(import.Fields, []);        // настройки файла в «Свойствах»
            found[KindOf(type)] = about;
        }
        return JsonSerializer.Serialize(found, new JsonSerializerOptions { WriteIndented = true });
    }
}

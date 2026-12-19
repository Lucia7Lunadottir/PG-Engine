using System.Numerics;
using System.Reflection;
using System.Text.Json;

namespace PG.EditorHost;

/// <summary>
/// Встроенные компоненты движка для «Свойств» редактора (её решение 14.12: компоненты на C#, а не в components.json).
/// Компонент — struct с [AddComponentMenu]; поле «Свойств» — открытое поле struct, как оно выглядит — атрибуты
/// (PG.Game/Core/InspectorAttributes.cs). Отсюда пишется описание для редактора при сборке движка
/// (<c>--components путь</c>, engine/build.sh) — тот же вид, что был в components.json.
/// </summary>
public static class BuiltinComponents
{
    /// <summary>Описание всех встроенных компонентов текстом JSON; problems — поля, которые «Свойства» не поймут.</summary>
    public static string Describe(List<string> problems)
    {
        var components = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (var type in Marked())
            components[type.Name] = FieldDescriber.Fields(type, problems);
        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        return JsonSerializer.Serialize(components, options);
    }

    /// <summary>Страницы настроек ([SettingsPage]): {страница: поля}, как у компонентов. problems — поля, которых «Свойства» не поймут.</summary>
    public static string Pages(List<string> problems)
    {
        var pages = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (var type in typeof(SettingsPageAttribute).Assembly.GetTypes())
            if (type.GetCustomAttribute<SettingsPageAttribute>() is { } page)
                pages[page.Page] = FieldDescriber.Fields(type, problems);
        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        return JsonSerializer.Serialize(pages, options);
    }

    /// <summary>Готовые наборы значений ([ComponentPreset]): {компонент: {набор: {поле: значение}}}, по порядку в файле.</summary>
    public static string Presets()
    {
        var presets = new Dictionary<string, Dictionary<string, object>>();
        foreach (var type in typeof(ComponentPresetAttribute).Assembly.GetTypes())
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static).OrderBy(f => f.MetadataToken))
                if (field.GetCustomAttribute<ComponentPresetAttribute>() is { } mark && field.GetValue(null) is { } values)
                {
                    if (!presets.TryGetValue(mark.Component, out var known))
                        presets[mark.Component] = known = [];
                    known[mark.Name] = values;
                }
        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        return JsonSerializer.Serialize(presets, options);
    }

    /// <summary>Что добавляется вместе с компонентом ([RequireComponent]): {компонент: [нужные]}.</summary>
    public static string Needs()
    {
        var needs = new SortedDictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var type in Marked())
            if (type.GetCustomAttribute<RequireComponentAttribute>() is { } require)
                needs[type.Name] = require.Components;
        return JsonSerializer.Serialize(needs, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Группы меню «Добавить компонент»: {компонент: группа из [AddComponentMenu("…")]}, без группы — не пишется.</summary>
    public static string Groups()
    {
        var groups = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in Marked())
            if (type.GetCustomAttribute<AddComponentMenuAttribute>()!.Group is { Length: > 0 } group)
                groups[type.Name] = group;
        return JsonSerializer.Serialize(groups, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Все struct с [AddComponentMenu] в PG.Game.</summary>
    private static IEnumerable<Type> Marked() =>
        typeof(AddComponentMenuAttribute).Assembly.GetTypes()
            .Where(t => t.IsValueType && t.GetCustomAttribute<AddComponentMenuAttribute>() is not null);
}

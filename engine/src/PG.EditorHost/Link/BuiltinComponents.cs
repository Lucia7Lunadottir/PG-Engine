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
            components[type.Name] = Fields(type, problems);
        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        return JsonSerializer.Serialize(components, options);
    }

    /// <summary>Страницы настроек ([SettingsPage]): {страница: поля}, как у компонентов. problems — поля, которых «Свойства» не поймут.</summary>
    public static string Pages(List<string> problems)
    {
        var pages = new SortedDictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        foreach (var type in typeof(SettingsPageAttribute).Assembly.GetTypes())
            if (type.GetCustomAttribute<SettingsPageAttribute>() is { } page)
                pages[page.Page] = Fields(type, problems);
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

    /// <summary>Поля одного struct по порядку; заголовок [Header] — отдельная строка перед своим полем. Так же — настройки файлов (Assets).</summary>
    internal static Dictionary<string, object> Fields(Type type, List<string> problems)
    {
        var fields = new Dictionary<string, object>();
        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.GetCustomAttribute<HideInInspectorAttribute>() is not null)
                continue;
            if (field.GetCustomAttribute<HeaderAttribute>() is { } header)
                fields[header.Text] = Header(header);
            var about = Field(field);
            if (about is null)
                problems.Add($"{type.Name}.{field.Name}: тип {field.FieldType.Name} «Свойства» не понимают — нужен [Kind]");
            else
                fields[field.Name] = about;
        }
        return fields;
    }

    /// <summary>Строка-заголовок: без значения; может прятаться, пока другое поле заполнено.</summary>
    private static Dictionary<string, object> Header(HeaderAttribute header)
    {
        var about = new Dictionary<string, object> { ["kind"] = "header", ["default"] = "" };
        if (header.ShowIfEmpty.Length > 0)
            about["when"] = new Dictionary<string, object[]> { [header.ShowIfEmpty] = [""] };
        return about;
    }

    /// <summary>Одно поле: вид, значение по умолчанию и всё, что задают атрибуты. null — вид не понять.</summary>
    private static Dictionary<string, object>? Field(FieldInfo field)
    {
        string? kind = KindOf(field);
        if (kind is null)
            return null;
        var about = new Dictionary<string, object>
        {
            ["kind"] = kind,
            ["default"] = DefaultOf(field, kind),
        };
        if (OptionsOf(field, kind) is { } options)
            about["options"] = options;
        AddLimits(field, about);
        AddRules(field, about);
        AddLooks(field, about);
        if (kind == "list")
            about["item"] = ItemOf(field);
        return about;
    }

    /// <summary>Вид поля: из [Kind] / [InspectorButton], иначе по типу C#.</summary>
    private static string? KindOf(FieldInfo field)
    {
        if (field.GetCustomAttribute<KindAttribute>() is { } kind)
            return kind.Kind;
        if (field.GetCustomAttribute<InspectorButtonAttribute>() is not null)
            return "button";
        var type = field.FieldType;
        return type switch
        {
            _ when type == typeof(string) && field.GetCustomAttribute<AssetAttribute>() is not null => "file",
            _ when type == typeof(string) && field.GetCustomAttribute<ChoiceAttribute>() is not null => "enum",
            _ when type == typeof(string) => "str",
            _ when type == typeof(float) => "float",
            _ when type == typeof(int) => "int",
            _ when type == typeof(bool) => "bool",
            _ when type == typeof(Vector3) => "vec3",
            _ when type == typeof(Vector2) => "vec2",
            _ when type == typeof(Color) => "color",
            _ when type == typeof(ObjectLink) => "entity",
            _ when type == typeof(GameEvent) => "event",
            _ when ScriptFields.IsAssetLink(type) => "file",
            { IsEnum: true } => "enum",
            { IsArray: true } => "list",
            _ => null,
        };
    }

    /// <summary>Значение по умолчанию: из атрибутов, иначе «ноль» этого вида.</summary>
    private static object DefaultOf(FieldInfo field, string kind)
    {
        if (field.GetCustomAttribute<DefaultAttribute>() is { } given)
            return given.Value;
        if (field.GetCustomAttribute<CurveDefaultAttribute>() is { } curve)
            return curve.Pairs.Chunk(2).ToArray();
        if (field.GetCustomAttribute<GradientDefaultAttribute>() is { } gradient)
            return gradient.Triples.Chunk(3).ToArray();
        if (field.GetCustomAttribute<DefaultListAttribute>() is { } list)
            return list.Values.Select(v => new Dictionary<string, object> { ["Value"] = v }).ToArray();
        return Zero(field, kind);
    }

    /// <summary>«Ноль» вида: 0, false, пустая строка, первый вариант списка, пустой список.</summary>
    private static object Zero(FieldInfo field, string kind) => kind switch
    {
        "float" or "int" => 0,
        "bool" => false,
        "vec3" => new[] { 0, 0, 0 },
        "vec2" => new[] { 0, 0 },
        "color" => "#ffffff",
        "enum" => OptionsOf(field, kind)![0],
        "list" or "event" or "ramp" or "gradient" => Array.Empty<object>(),
        "materials" or "shapes" => new Dictionary<string, object>(),
        "hidden" => HiddenZero(field.FieldType),
        _ => "",
    };

    /// <summary>Скрытое поле: ноль по типу C#.</summary>
    private static object HiddenZero(Type type) =>
        type == typeof(float) || type == typeof(int) ? 0
        : type == typeof(string) ? ""
        : new Dictionary<string, object>();

    /// <summary>Варианты: [Choice], расширения файлов [Asset], нужные компоненты [OnlyWith], имена enum или файлы ассета.</summary>
    private static string[]? OptionsOf(FieldInfo field, string kind)
    {
        if (field.GetCustomAttribute<ChoiceAttribute>() is { } choice)
            return choice.Options;
        if (field.GetCustomAttribute<AssetAttribute>() is { } asset)
            return asset.Extensions;
        if (field.GetCustomAttribute<OnlyWithAttribute>() is { } with)
            return with.Components;
        if (kind == "enum" && field.FieldType.IsEnum)
            return Enum.GetNames(field.FieldType);
        if (ScriptFields.IsAssetLink(field.FieldType))
            return ScriptFields.FilesOf(field.FieldType);
        return null;
    }

    /// <summary>Пределы: [Range] — с ползунком, [Min] / [Max] — без.</summary>
    private static void AddLimits(FieldInfo field, Dictionary<string, object> about)
    {
        if (field.GetCustomAttribute<RangeAttribute>() is { } range)
        {
            about["min"] = range.Min;
            about["max"] = range.Max;
            about["slider"] = true;
        }
        if (field.GetCustomAttribute<MinAttribute>() is { } min)
            about["min"] = min.Value;
        if (field.GetCustomAttribute<MaxAttribute>() is { } max)
            about["max"] = max.Value;
    }

    /// <summary>Когда поле видно: [ShowIf] → when, [HideIf] → unless.</summary>
    private static void AddRules(FieldInfo field, Dictionary<string, object> about)
    {
        var show = field.GetCustomAttributes<ShowIfAttribute>().ToDictionary(a => a.Field, a => a.Values);
        var hide = field.GetCustomAttributes<HideIfAttribute>().ToDictionary(a => a.Field, a => a.Values);
        if (show.Count > 0)
            about["when"] = show;
        if (hide.Count > 0)
            about["unless"] = hide;
    }

    /// <summary>Остальное: подсказка, большое поле, кнопка, полоса цветов, «видно, пока заполнено».</summary>
    private static void AddLooks(FieldInfo field, Dictionary<string, object> about)
    {
        if (field.GetCustomAttribute<TooltipAttribute>() is { } tip)
            about["tip"] = tip.Text;
        if (field.GetCustomAttribute<TextAreaAttribute>() is not null)
            about["lines"] = true;
        if (field.GetCustomAttribute<InspectorButtonAttribute>() is { } button)
            about["do"] = button.Command;
        if (field.GetCustomAttribute<ColorStripAttribute>() is { } strip)
            about["ramp"] = strip.Kind;
        if (field.GetCustomAttribute<KeepShownAttribute>() is not null)
            about["keep"] = true;
    }

    /// <summary>
    /// Поля одной строки списка: у массива struct — её открытые поля; у массива строк или чисел — одно поле Value,
    /// новая строка получает первое значение из [DefaultList].
    /// </summary>
    private static Dictionary<string, object> ItemOf(FieldInfo list)
    {
        var element = list.FieldType.GetElementType()!;
        var item = new Dictionary<string, object>();
        if (Plain(element) is { } kind)
        {
            object empty = kind == "str" ? "" : 0;
            object first = list.GetCustomAttribute<DefaultListAttribute>()?.Values.FirstOrDefault() ?? empty;
            item["Value"] = new Dictionary<string, object> { ["kind"] = kind, ["default"] = first };
            return item;
        }
        foreach (var field in element.GetFields(BindingFlags.Public | BindingFlags.Instance))
            if (Field(field) is { } about)
                item[field.Name] = about;
        return item;
    }

    /// <summary>Строка или число — строка списка из одного поля.</summary>
    private static string? Plain(Type type) =>
        type == typeof(string) ? "str" : type == typeof(float) ? "float" : type == typeof(int) ? "int" : null;
}

using System.Numerics;
using System.Reflection;

namespace PG.EditorHost;

/// <summary>
/// Одно описание полей для «Свойств» — у всего, что их показывает: встроенные компоненты, скрипты проекта, скрипты
/// состояний, файлы данных, настройки проекта и файлов, узлы графов (её 19.12: «единое API, а не вариации с разными
/// багами» — раньше у скриптов и узлов графов был свой урезанный описатель, и [Kind], [Min], [ShowIf] там молча не работали).
/// <para>
/// Вид поля — по типу C# или [Kind]; значение по умолчанию — [Default], иначе то, что стоит в поле у нового объекта
/// (<c>public float Speed = 2;</c>), иначе «ноль» вида.
/// </para>
/// </summary>
public static class FieldDescriber
{
    /// <summary>Все открытые поля типа по порядку. problems — поля, которых «Свойства» не поймут.</summary>
    public static Dictionary<string, object> Fields(Type type, List<string> problems) =>
        Fields(type, type.GetFields(BindingFlags.Public | BindingFlags.Instance), problems);

    /// <summary>Эти поля типа по порядку; заголовок [Header] — отдельная строка перед своим полем.</summary>
    public static Dictionary<string, object> Fields(Type type, IEnumerable<FieldInfo> list, List<string> problems)
    {
        var fields = new Dictionary<string, object>();
        var sample = Sample(type);
        foreach (var field in list)
        {
            if (field.IsInitOnly || field.GetCustomAttribute<HideInInspectorAttribute>() is not null)
                continue;
            var about = Field(field, sample);
            if (about is null)
            {
                problems.Add($"{type.Name}.{field.Name}: тип {field.FieldType.Name} «Свойства» не понимают — нужен [Kind]");
                continue;
            }
            if (field.GetCustomAttribute<HeaderAttribute>() is { } header)
                fields[header.Text] = Header(header);
            fields[field.Name] = about;
        }
        return fields;
    }

    /// <summary>Новый объект этого типа — из него берутся значения, вписанные в поля; null — создать нельзя.</summary>
    private static object? Sample(Type type)
    {
        try
        {
            return Activator.CreateInstance(type);
        }
        catch (Exception problem) when (problem is MissingMethodException or TargetInvocationException or MemberAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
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
    private static Dictionary<string, object>? Field(FieldInfo field, object? sample)
    {
        string? kind = KindOf(field);
        if (kind is null)
            return null;
        var about = new Dictionary<string, object>
        {
            ["kind"] = kind,
            ["default"] = DefaultOf(field, kind, sample),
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

    /// <summary>Значение по умолчанию: из атрибутов, иначе вписанное в поле, иначе «ноль» этого вида.</summary>
    private static object DefaultOf(FieldInfo field, string kind, object? sample)
    {
        if (field.GetCustomAttribute<DefaultAttribute>() is { } given)
            return given.Value;
        if (field.GetCustomAttribute<CurveDefaultAttribute>() is { } curve)
            return curve.Pairs.Chunk(2).ToArray();
        if (field.GetCustomAttribute<GradientDefaultAttribute>() is { } gradient)
            return gradient.Triples.Chunk(3).ToArray();
        if (field.GetCustomAttribute<DefaultListAttribute>() is { } list)
            return list.Values.Select(v => new Dictionary<string, object> { ["Value"] = v }).ToArray();
        if (Written(field, sample) is { } written)
            return written;
        return Zero(field, kind);
    }

    /// <summary>
    /// Что вписано в поле у нового объекта (<c>public float Speed = 2;</c>) — числом, текстом, цветом, как в файле.
    /// null — ничего не вписано (стоит ноль типа) или такой вид так не описать.
    /// </summary>
    private static object? Written(FieldInfo field, object? sample)
    {
        if (sample is null)
            return null;
        var value = field.GetValue(sample);
        if (value is null)
            return null;
        var nothing = field.FieldType.IsValueType ? Activator.CreateInstance(field.FieldType) : null;
        if (value.Equals(nothing) || value is "")
            return null;
        return value switch
        {
            float number => number,
            int number => number,
            bool flag => flag,
            string text => text,
            Vector3 vector => new[] { vector.X, vector.Y, vector.Z },
            Vector2 vector => new[] { vector.X, vector.Y },
            Color color => color.ToHex(),
            Enum choice => choice.ToString(),
            _ => null,
        };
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
        if (field.GetCustomAttribute<ChoiceFromAttribute>() is { } from)
            about["source"] = from.Source;
    }

    /// <summary>
    /// Поля одной строки списка: у массива struct — её открытые поля; у массива простых значений (число, текст, да/нет,
    /// вектор, объект, файл) — одно поле Value, новая строка получает первое значение из [DefaultList].
    /// </summary>
    private static Dictionary<string, object> ItemOf(FieldInfo list)
    {
        var element = list.FieldType.GetElementType()!;
        var item = new Dictionary<string, object>();
        if (Plain(element) is { } value)
        {
            if (list.GetCustomAttribute<DefaultListAttribute>()?.Values.FirstOrDefault() is { } first)
                value["default"] = first;
            item["Value"] = value;
            return item;
        }
        var sample = Sample(element);
        foreach (var field in element.GetFields(BindingFlags.Public | BindingFlags.Instance))
            if (Field(field, sample) is { } about)
                item[field.Name] = about;
        return item;
    }

    /// <summary>Простое значение — строка списка из одного поля; null — это struct со своими полями.</summary>
    private static Dictionary<string, object>? Plain(Type type) =>
        type == typeof(string) ? new() { ["kind"] = "str", ["default"] = "" }
        : type == typeof(float) ? new() { ["kind"] = "float", ["default"] = 0 }
        : type == typeof(int) ? new() { ["kind"] = "int", ["default"] = 0 }
        : type == typeof(bool) ? new() { ["kind"] = "bool", ["default"] = false }
        : type == typeof(Vector3) ? new() { ["kind"] = "vec3", ["default"] = new[] { 0, 0, 0 } }
        : type == typeof(ObjectLink) ? new() { ["kind"] = "entity", ["default"] = "" }
        : ScriptFields.IsAssetLink(type) ? new() { ["kind"] = "file", ["default"] = "", ["options"] = ScriptFields.FilesOf(type) }
        : null;
}

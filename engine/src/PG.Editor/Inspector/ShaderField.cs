using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Шейдер материала одним списком с поиском: встроенные (Lit, Toon, Skin…) и шейдеры проекта (.pgshader — граф, .pgsl — код) вместе,
/// как в старых «Свойствах». В записи материала это два поля: Style — встроенный, Shader — файл шейдера (пусто — встроенный).
/// Выбор встроенного пишет оба поля одной отменой.
/// </summary>
public sealed class ShaderField : VisualElement
{
    /// <summary>Строка списка: встроенный шейдер, а не файл.</summary>
    private const string BuiltIn = "built-in:";

    private readonly DropdownField list;
    private readonly Func<string, string> read;

    /// <param name="styles">Встроенные шейдеры: варианты поля Style.</param>
    /// <param name="read">Значение поля материала по имени: Style или Shader.</param>
    /// <param name="write">Записать поле материала: имя, значение, метка одной правки.</param>
    public ShaderField(IReadOnlyList<string> styles, Func<string, string> read, Action<string, object, string> write)
    {
        this.read = read;
        EditorWords.Load(["material.built_in", "material.code_shader", "material.shader_tip"]);
        string builtIn = EditorWords.Of("material.built_in");
        string code = EditorWords.Of("material.code_shader");
        var files = Files();
        string now = read("Shader");
        if (now.Length > 0 && !files.Contains(now)) files.Add(now);         // файл пропал — выбор всё равно виден
        list = new SearchDropdown(Schema.Label("Shader"), [.. styles.Select(s => BuiltIn + s), .. files])
        {
            tooltip = EditorWords.Of("material.shader_tip"),
            formatListItemCallback = value => value.StartsWith(BuiltIn, StringComparison.Ordinal)
                ? $"{value[BuiltIn.Length..]}  ({builtIn})"
                : Path.GetFileNameWithoutExtension(value) + (value.EndsWith(".pgsl", StringComparison.Ordinal) ? $"  ({code})" : ""),
        };
        list.RegisterValueChangedCallback(e =>
        {
            string merge = EditMerge.Key($"material shader {e.newValue}");      // два поля — одна отмена
            if (e.newValue.StartsWith(BuiltIn, StringComparison.Ordinal))
            {
                write("Shader", "", merge);
                write("Style", e.newValue[BuiltIn.Length..], merge);
            }
            else write("Shader", e.newValue, merge);
        });
        Add(list);
        Load();
        Bindings.Watch(this, Load);
    }

    private void Load()
    {
        string file = read("Shader");
        string style = read("Style");
        list.SetValueWithoutNotify(file.Length > 0 ? file : BuiltIn + (style.Length > 0 ? style : "Lit"));
    }

    /// <summary>Шейдеры проекта: графы и код, без скрытых папок.</summary>
    private static List<string> Files()
    {
        var folder = ExtensionHost.Current?.Folder ?? "";
        if (!Directory.Exists(folder)) return [];
        return [.. new[] { "*.pgshader", "*.pgsl" }
            .SelectMany(mask => Directory.EnumerateFiles(folder, mask, SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/'))
            .Where(file => !file.Split('/').Any(part => part.StartsWith('.')))
            .Order()];
    }
}

/// <summary>Длинный список: в редакторе (виджеты Qt) — с поиском по мере набора, как у шейдеров и клипов в старых «Свойствах».</summary>
public sealed class SearchDropdown : DropdownField
{
    public SearchDropdown(string? label, List<string> choices) : base(label, choices, -1)
    {
        Field.Set("type", "search");
    }
}

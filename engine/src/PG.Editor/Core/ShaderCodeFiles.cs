using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Шейдеры кодом: файлы *.pgsl (перенос с editor core/assets/shader_code.py). Переводит их движок (PG.Core Graphs/ShaderCode.cs);
/// редактору нужно знать поля, которые шейдер отдаёт материалу (Properties), и настройки поверхности (Options).
/// </summary>
public static class ShaderCodeFiles
{
    public const string Suffix = ".pgsl";
    private static readonly string[] Images = ["png", "jpg", "jpeg", "bmp", "tga"];
    private static readonly string[] Outputs = ["Color", "Normal", "Metallic", "Roughness", "Emission", "Alpha"];

    public const string Starter = """
        // Шейдер кодом. Справка — docs/SHADERS.md, раздел «Шейдер кодом».
        // Поля из Properties видны в материале: один шейдер — много материалов.
        Properties
        {
            Color Tint = #ffffff;
            Float Speed = 0.2;
            Texture Main;
        }
        Options
        {
            Style = Lit;            // Lit, Toon, Skin, Cloth, Hair, Eye, Unlit
            Blend = Opaque;         // Opaque или Transparent
        }
        Surface
        {
            float2 uv = UV + float2(Time * Speed, 0);
            Color = Main.Sample(uv).rgb * Tint;
            Roughness = 0.6;
        }

        """;

    /// <summary>Текст внутри «name { … }» верхнего уровня; null — блока нет.</summary>
    public static string? Block(string text, string name)
    {
        var clean = Regex.Replace(text, @"//[^\n]*|/\*.*?\*/", "", RegexOptions.Singleline);
        var found = Regex.Match(clean, $@"(?<![\w.]){name}\s*\{{");
        if (!found.Success) return null;
        int depth = 0, start = found.Index + found.Length - 1;
        for (int i = start; i < clean.Length; i++)
        {
            depth += clean[i] == '{' ? 1 : clean[i] == '}' ? -1 : 0;
            if (depth == 0) return clean[(start + 1)..i];
        }
        return null;
    }

    /// <summary>Поля материала из Properties: Float → число, Color → цвет, Texture и Normal → картинка.</summary>
    public static JsonObject Properties(string text)
    {
        var fields = new JsonObject();
        foreach (var line in (Block(text, "Properties") ?? "").Replace("\n", ";").Split(';'))
        {
            var m = Regex.Match(line, @"^\s*(Float|Color|Texture|Normal)\s+([A-Za-z_]\w*)\s*(?:=\s*(.+?))?\s*$");
            if (!m.Success || fields.ContainsKey(m.Groups[2].Value)) continue;
            var value = m.Groups[3].Value.Trim().Trim('"');
            fields[m.Groups[2].Value] = m.Groups[1].Value switch
            {
                "Float" => new JsonObject { ["kind"] = "float", ["default"] = double.TryParse(value.TrimEnd('f') is { Length: > 0 } v ? v : "0", NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0.0 },
                "Color" => new JsonObject { ["kind"] = "color", ["default"] = Regex.IsMatch(value, "^#[0-9a-fA-F]{6}$") ? value : "#ffffff" },
                _ => new JsonObject { ["kind"] = "file", ["default"] = value, ["options"] = new JsonArray([.. Images.Select(i => (JsonNode)i)]) },
            };
        }
        return fields;
    }

    /// <summary>Options { Style = Toon; } → {"Style": "Toon"}.</summary>
    public static JsonObject Options(string text)
    {
        var result = new JsonObject();
        foreach (Match m in Regex.Matches(Block(text, "Options") ?? "", @"([A-Za-z_]\w*)\s*=\s*([^;\n]+)"))
        {
            var value = m.Groups[2].Value.Trim().Trim('"');
            result[m.Groups[1].Value] = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : value;
        }
        return result;
    }

    /// <summary>Настройки поверхности, как у графа: значения из Options; то, что задаёт код, — заперто.</summary>
    public static JsonObject Surface(SchemaRules rules, string text)
    {
        var given = Options(text);
        var code = Block(text, "Surface") ?? "";
        var made = Outputs.Where(o => Regex.IsMatch(code, $@"(?<![\w.]){o}\s*[-+*/]?=(?!=)")).ToHashSet();
        var result = new JsonObject();
        foreach (var (name, spec) in rules.Node("shader", "Surface")?["fields"] as JsonObject ?? [])
            result[name] = Records.With(spec!.AsObject(), ("default", given.ContainsKey(name) ? given[name]!.DeepClone() : spec["default"]?.DeepClone()), ("locked", made.Contains(name)));
        return result;
    }

    /// <summary>Прочитать файл и запомнить поля: файл правят в другой программе — читать каждый раз.</summary>
    public static void Learn(GraphAssets store, SchemaRules rules, string project, string key)
    {
        string text;
        try { text = File.ReadAllText(Path.Combine(project, key)); }
        catch (IOException) { return; }
        store.Shaders[key] = Properties(text);
        store.Surfaces[key] = Surface(rules, text);
    }

    /// <summary>Новый файл с заготовкой; null — не удалось.</summary>
    public static string? New(string folder, string name = "Shader")
    {
        var path = Path.Combine(folder, name + Suffix);
        for (int number = 2; File.Exists(path); number++) path = Path.Combine(folder, $"{name}{number}{Suffix}");
        try
        {
            File.WriteAllText(path, Starter);
            return path;
        }
        catch (IOException) { return null; }
    }
}

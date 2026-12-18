using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PG.Core;

/// <summary>
/// Шейдер кодом: файл .pgsl. Переводится в то же, что Shader Graph (<see cref="ShaderGraph"/>): материал, Plasma и тени
/// работают с ним так же. Блоки:
/// <code>
/// Properties { Color Tint = #ff7a30; Float Speed = 0.4; Texture Main = "lava.png"; Normal Bumps; }
/// Options    { Style = Lit; Blend = Opaque; }
/// Surface    { Color = Main.Sample(UV + Time * Speed).rgb * Tint; Emission = Color * 2; }
/// Vertex     { Offset = float3(0, sin(Time + WorldPosition.x) * 0.1, 0); }
/// </code>
/// Внутри Surface и Vertex — обычный HLSL. Свойства — переменные с их именами; Time, UV, WorldPosition, WorldNormal, ViewDirection;
/// Noise, Voronoi, Checker, Fresnel; при Blend = Transparent — SceneColor(сдвиг), SceneDepth и SceneReflection(сдвиг) (снимок отражения, a — есть ли он), как узлы графа. Выходы Surface: Color, Normal, Metallic, Roughness, Emission, Alpha. Vertex: Offset.
/// </summary>
public static partial class ShaderCode
{
    public const string Suffix = ".pgsl";

    private static readonly (string Name, string Type, string Usual)[] Outputs =
    [
        ("Color", "float3", "float3(1, 1, 1)"), ("Normal", "float3", "float3(0, 0, 1)"), ("Metallic", "float", "0"),
        ("Roughness", "float", "0.5f"), ("Emission", "float3", "float3(0, 0, 0)"), ("Alpha", "float", "1"),
    ];

    private sealed record Property(string Name, string Kind, int Slot);

    // с какой строки собранного шейдера (GraphLook.Register) начинается её код: шапка, выходы, «{»
    private const int SurfaceStarts = 12, VertexStarts = 7;

    /// <summary>Перевести; problems — что не понято, со строкой файла. null — нет блока Surface и Vertex.</summary>
    public static ShaderGraph? Read(string text, List<string> problems)
    {
        var blocks = Blocks(text, problems);
        var (values, pictures, properties) = (new List<GraphValue>(), new List<GraphPicture>(), new List<Property>());
        if (blocks.TryGetValue("Properties", out var list)) ReadProperties(list, values, pictures, properties, problems);
        var options = blocks.TryGetValue("Options", out var o) ? Options(o.Body) : JsonSerializer.SerializeToElement(new Dictionary<string, object>());
        bool transparent = new ComponentReader(options).Text("Blend", "") == "Transparent";
        var sources = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var lines = new Dictionary<string, int>();
        if (blocks.TryGetValue("Surface", out var surface))
        {
            var code = Screen(Rewrite(surface.Body, properties, vertex: false), transparent, surface.Line, problems);
            var made = Outputs.Where(p => Assigns(surface.Body, p.Name)).Select(p => p.Name).ToHashSet();
            if (made.Contains("Alpha")) made.Add("Color");                 // прозрачность едет вместе с цветом, как в графе
            var start = string.Concat(Outputs.Select(p => $"        {p.Type} {p.Name} = {p.Usual};\n"));
            foreach (var port in made)
            {
                sources[port] = $"{start}        {{\n{code}\n        }}\n        return {Result(port)};\n";
                lines[port] = surface.Line - SurfaceStarts;
            }
        }
        if (blocks.TryGetValue("Vertex", out var vertex) && Assigns(vertex.Body, "Offset"))
        {
            sources[ShaderGraph.Offset] = $"        float3 Offset = float3(0, 0, 0);\n        {{\n{Rewrite(vertex.Body, properties, vertex: true)}\n        }}\n        return Offset;\n";
            lines[ShaderGraph.Offset] = vertex.Line - VertexStarts;
        }
        foreach (var unknown in blocks.Keys.Except(["Properties", "Options", "Surface", "Vertex"]))
            problems.Add($"{blocks[unknown].Line}: {unknown}?");
        if (sources.Count == 0) return null;
        var all = string.Concat(sources.Select(s => s.Key + s.Value));
        var id = "C" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all)))[..15];
        var glow = sources.ContainsKey("Emission") && blocks.TryGetValue("Surface", out var lit)      // живой свет и запекание видят свечение кода (CodeGlow)
            ? CodeGlow.For(lit.Body, [.. properties.Where(p => p.Kind is not ("Texture" or "Normal")).Select(p => (p.Name, p.Kind == "Color", p.Slot))])
            : _ => Vector3.Zero;
        return new ShaderGraph(id, sources, values, pictures, new ComponentReader(options)) { CodeLines = lines, Glow = glow };
    }

    private static string Result(string port) => port switch
    {
        "Color" => "float4(Color, Alpha)",
        "Emission" => "float4(Emission, Alpha)",
        "Normal" => "float4(Normal * 0.5f + 0.5f, 1)",                // Stride сам переводит нормаль из 0…1 в −1…1
        "Roughness" => "float4(1.0f - saturate(Roughness), 0, 0, 1)", // Stride ждёт гладкость
        _ => $"float4({port}, 0, 0, 1)",
    };

    private static bool Assigns(string code, string name) => Regex.IsMatch(code, $@"(?<![\w.]){name}\s*[-+*/]?=(?!=)");

    // --- блоки ----------------------------------------------------------------------------------------
    internal readonly record struct Block(string Body, int Line);

    /// <summary>Имя { … } верхнего уровня. Комментарии и вложенные скобки не мешают.</summary>
    internal static Dictionary<string, Block> Blocks(string text, List<string> problems)
    {
        var found = new Dictionary<string, Block>(StringComparer.Ordinal);
        var clean = Uncomment(text);
        int at = 0;
        while (at < clean.Length)
        {
            var head = BlockHead().Match(clean, at);
            if (!head.Success) break;
            int open = head.Index + head.Length - 1, depth = 0, end = open;
            for (; end < clean.Length; end++)
            {
                if (clean[end] == '{') depth++;
                else if (clean[end] == '}' && --depth == 0) break;
            }
            int line = LineOf(clean, head.Index);
            if (end >= clean.Length)
            {
                problems.Add($"{line}: {head.Groups[1].Value} — no closing }}");
                break;
            }
            found[head.Groups[1].Value] = new Block(text[(open + 1)..end], LineOf(clean, open + 1));
            at = end + 1;
        }
        return found;
    }

    private static int LineOf(string text, int index) => 1 + text.AsSpan(0, index).Count('\n');

    /// <summary>Комментарии — пробелами той же длины: номера строк и места не сдвигаются.</summary>
    internal static string Uncomment(string text) => Comment().Replace(text, m => Regex.Replace(m.Value, @"[^\n]", " "));

    // --- свойства --------------------------------------------------------------------------------------
    private static void ReadProperties(Block block, List<GraphValue> values, List<GraphPicture> pictures, List<Property> properties, List<string> problems)
    {
        var lines = Uncomment(block.Body).Split('\n');
        for (int i = 0; i < lines.Length; i++)
            foreach (var one in lines[i].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var m = PropertyLine().Match(one);
                if (!m.Success)
                {
                    problems.Add($"{block.Line + i}: {one}");
                    continue;
                }
                var (kind, name, value) = (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value.Trim());
                if (kind is "Texture" or "Normal")
                {
                    if (pictures.Count >= ShaderGraph.MostPictures) problems.Add($"{block.Line + i}: > {ShaderGraph.MostPictures} textures");
                    else
                    {
                        properties.Add(new Property(name, kind, pictures.Count));
                        pictures.Add(new GraphPicture(name, value.Trim('"'), kind == "Normal"));
                    }
                    continue;
                }
                if (values.Count >= ShaderGraph.MostValues) problems.Add($"{block.Line + i}: > {ShaderGraph.MostValues} values");
                properties.Add(new Property(name, kind, values.Count));
                values.Add(kind == "Color" ? new GraphValue(name, true, Colour(value)) : new GraphValue(name, false, new Vector4(Number(value, 0), 0, 0, 0)));
            }
    }

    internal static float Number(string text, float usual) => float.TryParse(text.TrimEnd('f'), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : usual;

    private static Vector4 Colour(string text)
    {
        var hex = text.Trim('"').TrimStart('#');
        if (hex.Length is not (6 or 8) || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb)) return Vector4.One;
        if (hex.Length == 6) rgb = (rgb << 8) | 0xff;
        // как цвета в узлах графа: как на экране (sRGB); в линейный переводит материал
        return new Vector4((rgb >> 24) / 255f, ((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f);
    }

    /// <summary>Style = Toon; Blend = Transparent; Roughness = 0.3 → поля Surface.</summary>
    private static JsonElement Options(string body)
    {
        var all = new Dictionary<string, object>();
        foreach (Match m in OptionLine().Matches(Uncomment(body)))
        {
            var value = m.Groups[2].Value.Trim().Trim('"');
            all[m.Groups[1].Value] = float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n
                : bool.TryParse(value, out bool b) ? b : value;
        }
        return JsonSerializer.SerializeToElement(all);
    }

    // --- код -------------------------------------------------------------------------------------------
    private static string Rewrite(string code, List<Property> properties, bool vertex)
    {
        foreach (var p in properties.Where(p => p.Kind is "Texture" or "Normal"))
            code = Samples(code, p, vertex);
        foreach (var p in properties.Where(p => p.Kind is "Float" or "Color"))
            code = Word(code, p.Name, p.Kind == "Color" ? $"PgValues[{p.Slot}].xyz" : $"PgValues[{p.Slot}].x");
        code = Word(code, "Time", "PgClock.x");
        code = Word(code, "UV", "streams.TexCoord");
        code = Word(code, "WorldPosition", "streams.PositionWS.xyz");
        code = Word(code, "WorldNormal", vertex ? "PgVertexNormal()" : "normalize(streams.normalWS)");
        code = Word(code, "ViewDirection", "normalize(Eye.xyz - streams.PositionWS.xyz)");
        code = Word(code, "InstanceData", "streams.PgData");      // числа копии, как узел InstanceData графа (у impostor — куда смотрит камера)
        return code;
    }

    /// <summary>
    /// Что за поверхностью: SceneColor(сдвиг) — картинка позади (преломление), SceneDepth — метров до дна (её вода 10.12),
    /// SceneReflection(сдвиг) — снимок отражения плоскости (Mirrors), a = 1 — он есть.
    /// Видны только прозрачному: непрозрачное рисуется раньше, чем есть «позади», — тогда ноль и строка в «Консоли».
    /// </summary>
    private static string Screen(string code, bool transparent, int line, List<string> problems)
    {
        bool used = Regex.IsMatch(code, @"(?<![\w.])Scene(Color|Depth|Reflection)\b");
        if (used && !transparent) problems.Add($"{line}: SceneColor, SceneDepth, SceneReflection — Blend = Transparent");
        code = Regex.Replace(code, @"(?<![\w.])SceneColor\s*\(", transparent ? "PgBehind(" : "0 * float3(1, 1, 1) * length(");
        code = Regex.Replace(code, @"(?<![\w.])SceneReflection\s*\(", transparent ? "PgReflected(" : "0 * float4(1, 1, 1, 1) * length(");
        return Word(code, "SceneDepth", transparent ? "PgThickness()" : "0.0f");
    }

    /// <summary>Целое слово, не поле чего-то другого (x.UV не трогать).</summary>
    private static string Word(string code, string word, string with) => Regex.Replace(code, $@"(?<![\w.]){word}\b", with);

    /// <summary>Main.Sample(uv) → PgPicture0.Sample(LinearRepeatSampler, uv); в вершинах — SampleLevel(…, 0). Карта нормалей — сразу нормаль.</summary>
    private static string Samples(string code, Property p, bool vertex)
    {
        var head = $"{p.Name}.Sample(";
        for (int at = code.IndexOf(head, StringComparison.Ordinal); at >= 0; at = code.IndexOf(head, at + 1, StringComparison.Ordinal))
        {
            if (at > 0 && (char.IsLetterOrDigit(code[at - 1]) || code[at - 1] is '_' or '.')) continue;
            int open = at + head.Length - 1, depth = 0, close = open;
            for (; close < code.Length; close++)
                if (code[close] == '(') depth++;
                else if (code[close] == ')' && --depth == 0) break;
            if (close >= code.Length) break;
            var uv = code[(open + 1)..close];
            var sample = vertex ? $"PgPicture{p.Slot}.SampleLevel(LinearRepeatSampler, {uv}, 0)" : $"PgPicture{p.Slot}.Sample(LinearRepeatSampler, {uv})";
            if (p.Kind == "Normal") sample = $"PgBump({sample}, 1)";
            code = code[..at] + sample + code[(close + 1)..];
        }
        return code;
    }

    [GeneratedRegex(@"(?<![\w.])([A-Z]\w*)\s*\{")]
    private static partial Regex BlockHead();

    [GeneratedRegex(@"//[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();

    [GeneratedRegex(@"^(Float|Color|Texture|Normal)\s+([A-Za-z_]\w*)\s*(?:=\s*(.+))?$")]
    private static partial Regex PropertyLine();

    [GeneratedRegex(@"([A-Za-z_]\w*)\s*=\s*([^;\n]+)")]
    private static partial Regex OptionLine();
}

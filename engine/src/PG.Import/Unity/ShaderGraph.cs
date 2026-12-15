using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Import.Unity;

/// <summary>
/// Что материалу нужно знать о Shader Graph из Unity, не переводя сам граф (её деревья и трава WWT, 10.12).
/// Настройки цели графа решают, как рисовать: вырезать ли дырки по прозрачности (Alpha Clip) и с каким порогом, обе ли
/// стороны (Render Face = Both), прозрачный ли. И какие свойства граф объявил: старые цвета остаются в .mat зря.
/// Python-предшественник: core/unity/unity_shadergraph.py.
/// </summary>
public sealed partial record ShaderGraph(IReadOnlySet<string> Properties, bool AlphaClip, double Threshold, double Smoothness, double Metallic, bool TwoSided, bool Transparent)
{
    private const int BothFaces = 0, TransparentSurface = 1;   // RenderFace.Both и SurfaceType.Transparent в URP

    [GeneratedRegex(@"""m_(?:DefaultReferenceName|OverrideReferenceName)"": ""(_\w+)""")]
    private static partial Regex Property();

    /// <summary>null — не граф или не читается.</summary>
    public static ShaderGraph? Read(string? path)
    {
        if (path is null || !Path.GetExtension(path).Equals(".shadergraph", StringComparison.OrdinalIgnoreCase)) return null;
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        var objects = Objects(text);
        return new ShaderGraph(Property().Matches(text).Select(m => m.Groups[1].Value).ToHashSet(), text.Contains("\"m_AlphaClip\": true"),
            Slot(objects, "AlphaClipThreshold", .5), Slot(objects, "Smoothness", .5), Slot(objects, "Metallic", 0),
            Whole(text, "m_RenderFace", 2) == BothFaces, Whole(text, "m_SurfaceType", 0) == TransparentSurface);
    }

    /// <summary>Порог вырезки: свойство _AlphaCutoff, если граф его объявил, иначе число в узле графа.</summary>
    public double Cutoff(JsonObject floats) => Own(floats, "_AlphaCutoff", Threshold);

    public double Roughness(JsonObject floats) => 1 - Own(floats, "_Smoothness", Smoothness);

    public double Metal(JsonObject floats) => Own(floats, "_Metallic", Metallic);

    /// <summary>Свойство материала, если граф его объявил; иначе число в узле графа — в .mat оно бывает старым.</summary>
    private double Own(JsonObject floats, string name, double inGraph) => Properties.Contains(name) ? UnityYaml.Number(floats[name], inGraph) : inGraph;

    private static int Whole(string text, string key, int usual)
    {
        var found = Regex.Match(text, $"\"{key}\": (-?\\d+)");
        return found.Success ? int.Parse(found.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : usual;
    }

    /// <summary>Файл графа — JSON-объекты подряд через пустую строку: {номер объекта: объект}.</summary>
    private static Dictionary<string, JsonElement> Objects(string text)
    {
        var found = new Dictionary<string, JsonElement>();
        foreach (var chunk in text.Replace("\r\n", "\n").Split("\n\n"))
        {
            try
            {
                using var item = JsonDocument.Parse(chunk);
                if (item.RootElement.ValueKind == JsonValueKind.Object && item.RootElement.TryGetProperty("m_ObjectId", out var id))
                    found[id.ToString()] = item.RootElement.Clone();
            }
            catch (JsonException)
            {
            }
        }
        return found;
    }

    /// <summary>Число во входе Surface (блок SurfaceDescription.&lt;name&gt; → его слот → m_Value). Провод к нему — не число: usual.</summary>
    private static double Slot(Dictionary<string, JsonElement> objects, string name, double usual)
    {
        var block = objects.Values.FirstOrDefault(o => o.TryGetProperty("m_Name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == $"SurfaceDescription.{name}");
        if (block.ValueKind != JsonValueKind.Object || !block.TryGetProperty("m_Slots", out var slots) || slots.GetArrayLength() == 0) return usual;
        var first = slots[0].TryGetProperty("m_Id", out var sid) && objects.TryGetValue(sid.ToString(), out var slot) ? slot : default;
        return first.ValueKind == JsonValueKind.Object && first.TryGetProperty("m_Value", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : usual;
    }
}

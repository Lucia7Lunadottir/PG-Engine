using PG.Core;
using System.Text.Json.Nodes;

namespace PG.Import.Unity;

/// <summary>
/// Материал Unity (.mat) → наш .pgmat рядом с тем местом, где он лежал у Unity. Картинки копируются в проект.
/// Значения по умолчанию — со страницы «material» схемы (<see cref="FieldDefaults"/>).
/// Python-предшественник: core/unity/unity_materials.py.
/// </summary>
public sealed class UnityMaterials(Bringer bringer, string project, FieldDefaults material)
{
    private readonly Dictionary<string, string> done = [];

    /// <summary>Путь .pgmat внутри проекта; "" — материала нет или он не читается.</summary>
    public string Make(string guid)
    {
        if (!done.TryGetValue(guid, out var made)) done[guid] = made = guid.Length > 0 ? Create(guid) : "";
        return made;
    }

    /// <summary>Материалы частей модели из её .meta: {имя материала в модели: .pgmat}.</summary>
    public Dictionary<string, string> OfModel(string modelGuid)
    {
        var result = new Dictionary<string, string>();
        if (bringer.Files.Find(modelGuid) is not { } source || !File.Exists(source + ".meta")) return result;
        var raw = UnityYaml.Parse(File.ReadAllText(source + ".meta"));
        var importer = (raw as JsonObject)?.Select(p => p.Value).OfType<JsonObject>().FirstOrDefault() ?? [];
        foreach (var pair in importer["externalObjects"] as JsonArray ?? [])
        {
            if (pair?["first"] is not JsonObject first) continue;
            if (!UnityYaml.Text(first["type"]).Contains("Material") || Make(UnityYaml.Link(pair["second"]).Guid) is not { Length: > 0 } made) continue;
            result[UnityYaml.Text(first["name"])] = made;
        }
        return result;
    }

    private string Create(string guid)
    {
        if (bringer.Files.Find(guid) is not { } source || !Path.GetExtension(source).Equals(".mat", StringComparison.OrdinalIgnoreCase)) return "";
        Dictionary<string, UnityYaml.Document> documents;
        try
        {
            documents = UnityYaml.Documents(File.ReadAllText(source), "21");
        }
        catch (IOException)
        {
            return "";
        }
        if (documents.Count == 0 || documents.Values.First().Body is not JsonObject raw) return "";
        var where = Path.ChangeExtension(bringer.Files.Relative(source), ".pgmat");
        ProjectJson.Write(Path.Combine(project, where), material.Fill(Values(raw)));
        return where;
    }

    private static JsonObject Table(JsonObject props, string name)
    {
        var result = new JsonObject();
        foreach (var item in props[name] as JsonArray ?? [])
            if (item is JsonObject o)
                foreach (var (k, v) in o) result[k] = v?.DeepClone();
        return result;
    }

    /// <summary>Цвет «#rrggbb» и его сила: свечение бывает ярче единицы — цвет отдельно, сила отдельно (как QColor.name()).</summary>
    private static (string Hex, double Top) Hex(JsonNode? value)
    {
        var c = UnityYaml.Vector(value, "rgba", 1);
        double top = Math.Max(Math.Max(c[0], c[1]), Math.Max(c[2], 1));
        static int Byte(double v)
        {
            int wide = (int)(Math.Max(0, Math.Min(1, v)) * 65535 + .5);       // Qt хранит 16 бит и отдаёт 8 (qt_div_257)
            return (wide - (wide >> 8) + 0x80) >> 8;
        }
        return ($"#{Byte(c[0] / top):x2}{Byte(c[1] / top):x2}{Byte(c[2] / top):x2}", top);
    }

    private JsonObject Values(JsonObject raw)
    {
        var props = raw["m_SavedProperties"] as JsonObject ?? [];
        var (pictures, floats, colors) = (Table(props, "m_TexEnvs"), Table(props, "m_Floats"), Table(props, "m_Colors"));
        (string File, double Tiling) Picture(params string[] names)
        {
            foreach (var n in names)
                if (pictures[n] is JsonObject slot && UnityYaml.Link(slot["m_Texture"]).Guid is { Length: > 0 } g)
                    return (bringer.Bring(g), UnityYaml.Vector(slot["m_Scale"], "xy", 1)[0]);
            return ("", 1);
        }
        var (texture, tiling) = Picture("_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo", "_MainTexture");
        var normal = Picture("_BumpMap", "_NormalMap", "_Normal").File;
        var glowMap = Picture("_EmissionMap", "_EmissiveMap", "_EmissionTex").File;
        var shader = bringer.Files.Find(UnityYaml.Link(raw["m_Shader"]).Guid);
        var graph = ShaderGraph.Read(shader);       // у Shader Graph — только свойства, которые граф объявил: старые остаются в .mat зря
        var tint = new[] { "_BaseColor", "_Color", "_MainColor" }.Where(n => colors[n] is not null && (graph is null || graph.Properties.Contains(n))).Select(n => colors[n]).FirstOrDefault();
        var color = tint is not null ? Hex(tint).Hex : "#ffffff";
        var (emission, power) = colors["_EmissionColor"] is { } glow ? Hex(glow) : ("#000000", 0);
        var name = shader is null ? "" : Path.GetFileNameWithoutExtension(shader).ToLowerInvariant();
        var style = name.Contains("toon") || name.Contains("cel") ? "Toon" : name.Contains("unlit") ? "Unlit" : "Lit";
        double F(string key, double fallback = 0) => UnityYaml.Number(floats[key], fallback);
        // у Shader Graph вырезку и стороны решает сам граф, а _AlphaClip и _Cull в .mat часто старые
        bool clip = graph?.AlphaClip ?? F("_AlphaClip") == 1;
        bool seeThrough = graph?.Transparent ?? F("_Surface") == 1;
        return new JsonObject
        {
            ["Style"] = style, ["Color"] = color, ["Texture"] = texture, ["Tiling"] = tiling == 0 ? 1 : tiling, ["NormalMap"] = normal, ["EmissionMap"] = glowMap,
            ["Metallic"] = graph?.Metal(floats) ?? F("_Metallic"),
            ["Roughness"] = graph?.Roughness(floats) ?? 1 - UnityYaml.Number(floats["_Smoothness"] ?? floats["_Glossiness"], .4),
            ["Emission"] = emission, ["EmissionPower"] = power > 0 && emission != "#000000" ? power : 0,
            ["Blend"] = seeThrough ? "Transparent" : clip ? "Cutout" : "Opaque",
            ["Opacity"] = tint is not null ? UnityYaml.Vector(tint, "rgba", 1)[3] : 1.0,
            ["Cutoff"] = graph?.Cutoff(floats) ?? F("_Cutoff", .5),
            ["TwoSided"] = graph?.TwoSided ?? F("_Cull", 2) == 0,
        };
    }
}

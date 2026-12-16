using PG.Core;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Import.Unity;

/// <summary>
/// Пороги LOD из Unity → настройки нашей модели (LodMode = Screen, Lod0…Lod3 в процентах; движок — LodScreens.cs).
/// У модели FBX — из её .meta (lODScreenPercentages: 0.25, 0.125, 0.01 у деревьев WWT), у префаба — из LODGroup
/// (screenRelativeHeight каждого уровня). Настройки, которые она уже поменяла сама (LodMode не Auto), не трогаются.
/// Python-предшественник: core/unity/unity_lods.py.
/// </summary>
public static partial class UnityLods
{
    /// <summary>Столько порогов у нас в «Свойствах».</summary>
    public const int Most = 4;

    [GeneratedRegex(@"lODScreenPercentages:\s*\n((?:\s*-\s*[\d.eE+-]+\s*\n)+)")]
    private static partial Regex Block();

    [GeneratedRegex(@"-\s*([\d.eE+-]+)")]
    private static partial Regex Value();

    /// <summary>Пороги из .meta модели FBX; пусто — нет.</summary>
    public static List<double> FromFbxMeta(string source)
    {
        string text;
        try
        {
            text = File.ReadAllText(source + ".meta");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
        var block = Block().Match(text);
        return block.Success ? [.. Value().Matches(block.Groups[1].Value).Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))] : [];
    }

    /// <summary>Пороги из записи LODGroup.</summary>
    public static List<double> FromLodGroup(JsonNode? data) =>
        data is JsonObject o && o["m_LODs"] is JsonArray lods ? [.. lods.OfType<JsonObject>().Select(l => UnityYaml.Number(l["screenRelativeHeight"]))] : [];

    /// <summary>Записать пороги в настройки модели (паспорт .meta, часть import; остальное — по странице схемы «model»). true — записаны.</summary>
    public static bool Apply(string model, IReadOnlyList<double> edges, FieldDefaults? defaults = null)
    {
        var kept = edges.Take(Most).Where(e => e > 0).ToList();
        if (kept.Count == 0 || !File.Exists(model)) return false;
        var stored = AssetMeta.Read(model)["import"] as JsonObject ?? [];
        var links = stored["Materials"] as JsonObject;
        var settings = defaults?.Fill(stored) ?? stored;
        if (links is not null || defaults is not null) settings["Materials"] = links?.DeepClone() ?? new JsonObject();
        if (UnityYaml.Text(settings["LodMode"], "Auto") != "Auto") return false;
        settings = (JsonObject)settings.DeepClone();       // как model_import.read_settings / write_settings
        settings["LodMode"] = "Screen";
        for (int k = 0; k < Most; k++) settings[$"Lod{k}"] = k < kept.Count ? Math.Round(kept[k] * 100, 4) : 0;
        AssetMeta.Write(model, new Dictionary<string, JsonNode?> { ["import"] = settings });
        return true;
    }
}

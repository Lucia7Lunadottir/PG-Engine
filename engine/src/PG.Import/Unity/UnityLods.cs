using PG.Core;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Import.Unity;

/// <summary>
/// Пороги LOD из Unity → настройки нашей модели (список Lods, Impostor, Cull в процентах; движок — LodScreens.cs).
/// У модели FBX — из её .meta (lODScreenPercentages: 0.25, 0.125, 0.01 у деревьев WWT), у префаба — из LODGroup
/// (screenRelativeHeight каждого уровня). Настройки, которые она уже поменяла сама (свой список Lods), не трогаются.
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
        if (stored["Lods"] is JsonArray { Count: > 0 } || UnityYaml.Text(stored["LodMode"], "Auto") is not ("Auto" or "")) return false;    // её LOD уже свой
        settings = (JsonObject)settings.DeepClone();       // как model_import.read_settings / write_settings
        // с 17.12 — списком Lods, как LOD Group: последний порог Unity — «не рисовать ниже» (Cull), выше него — импостор;
        // доли треугольников — 100, 50, 25 % (тот же перевод, что editor/pg_editor/core/assets/model_import.py, lods_from_old)
        var rows = new JsonArray();
        var shown = kept.Count > 1 ? kept.Take(kept.Count - 1).ToList() : kept;
        for (int k = 0; k < shown.Count; k++)
            rows.Add(new JsonObject { ["Screen"] = Math.Round(shown[k] * 100, 4), ["Triangles"] = Math.Round(100 * Math.Pow(.5, k), 1) });
        settings["Lods"] = rows;
        settings["Impostor"] = true;
        settings["Cull"] = kept.Count > 1 ? Math.Round(kept[^1] * 100, 4) : 0;
        AssetMeta.Write(model, new Dictionary<string, JsonNode?> { ["import"] = settings });
        return true;
    }
}

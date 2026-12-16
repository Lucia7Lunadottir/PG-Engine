using System.Text.Json.Nodes;
using PG.Core.Terrains;

namespace PG.Editor.Core;

/// <summary>
/// Слои краски земли для палитры в «Свойствах» (перенос с editor core/land/terrain_layers.py): сколько их, что за слой,
/// добавить и убрать. Слоёв до восьми; поля слоя n — Layer{n}, Texture{n}, Tiling{n}, Softness{n} компонента Terrain;
/// краска слоёв 1–4 — в Paint, 5–8 — в Paint2 (распаковка и упаковка — те же, что у игры и кисти: PG.Core TerrainData, TerrainBrush).
/// </summary>
public sealed class TerrainLayers(SchemaRules rules)
{
    public static readonly string[] Parts = ["Color", "Texture", "Tiling", "Softness"];
    public const int Usual = 4;                    // столько слоёв у новой земли
    private static readonly Dictionary<string, string> Field = new() { ["Color"] = "Layer{0}", ["Texture"] = "Texture{0}", ["Tiling"] = "Tiling{0}", ["Softness"] = "Softness{0}" };

    /// <summary>Имя поля компонента: номер слоя с 1.</summary>
    public static string FieldName(int number, string part) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Field[part], number);

    public static int Count(JsonObject values) => Math.Min(Math.Max((int)(Section.Number(values["LayerCount"]) ?? Usual), 1), TerrainData.Layers);

    private JsonNode? Default(string name) => rules.Defaults("Terrain")[name]?.DeepClone();

    /// <summary>[{Color, Texture, Tiling, Softness}] по порядку, сколько их в палитре.</summary>
    public JsonArray LayersOf(JsonObject values) =>
        [.. Enumerable.Range(1, Count(values)).Select(n =>
        {
            var layer = new JsonObject();
            foreach (var part in Parts) layer[part] = values.ContainsKey(FieldName(n, part)) ? values[FieldName(n, part)]?.DeepClone() : Default(FieldName(n, part));
            return (JsonNode)layer;
        })];

    /// <summary>Ещё один слой в конце палитры; восемь — больше некуда.</summary>
    public static JsonObject Added(JsonObject values) => Records.With(values, ("LayerCount", Math.Min(Count(values) + 1, TerrainData.Layers)));

    /// <summary>Убрать слой number (с 1): следующие сдвигаются на его место, его краска уходит первому оставшемуся слою.</summary>
    public JsonObject Removed(JsonObject values, int number)
    {
        int total = Count(values);
        if (total <= 1 || number < 1 || number > total) return values;
        var result = Records.Merge(values);
        for (int n = number; n <= TerrainData.Layers; n++)          // сдвинуть поля, последний — как у новой земли
            foreach (var part in Parts)
            {
                var name = FieldName(n, part);
                var next = FieldName(n + 1, part);
                result[name] = n < TerrainData.Layers && values.ContainsKey(next) ? values[next]?.DeepClone() : Default(name);
            }
        int side = int.TryParse(Records.Text(values["Resolution"]), out var s) && TerrainData.Sides.Contains(s) ? s : TerrainData.Resolution;
        var weights = TerrainData.Join(TerrainData.Paint(Records.Text(values["Paint"]) ?? "", side), TerrainData.Paint(Records.Text(values["Paint2"]) ?? "", side, first: false));
        int layers = TerrainData.Layers;
        var fresh = new byte[weights.Length];
        for (int point = 0; point < side * side; point++)
        {
            int at = point * layers, gone = weights[at + number - 1];
            for (int l = 0, to = 0; l < layers; l++)
                if (l != number - 1) fresh[at + to++] = weights[at + l];
            fresh[at] = (byte)Math.Min(255, fresh[at] + gone);
        }
        result["LayerCount"] = total - 1;
        var (low, high) = TerrainData.Split(fresh);
        result["Paint"] = TerrainBrush.Encode(low, side, TerrainData.PerField);
        if (high.Any(b => b != 0) || (Records.Text(values["Paint2"]) ?? "").Length > 0) result["Paint2"] = TerrainBrush.Encode(high, side, TerrainData.PerField);
        return result;
    }
}

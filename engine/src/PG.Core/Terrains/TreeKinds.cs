using System.Text.Json;

namespace PG.Core.Terrains;

/// <summary>Вид дерева в лесу: какую модель сажать, каким материалом и как часто (Weight — доля среди видов).</summary>
public sealed record TreeKind(string Model, string Material, JsonElement Materials, float Weight);

/// <summary>
/// Виды деревьев компонента Trees. Строка списка Kinds — модель (Model) или префаб (Prefab): у префаба берётся его
/// MeshRenderer — модель и материалы (сначала у корня, потом у первой части, где он есть). Так же Unity сажает
/// дерево-префаб: только его сетку, без скриптов. Список пуст — один вид из старых полей Model/Material/Materials.
/// </summary>
public static class TreeKinds
{
    public static List<TreeKind> Of(ComponentReader trees, Func<string, JsonElement?> prefab)
    {
        List<TreeKind> all = [];
        if (trees.Json("Kinds") is { ValueKind: JsonValueKind.Array } rows)
            foreach (var row in rows.EnumerateArray())
            {
                var r = new ComponentReader(row);
                float weight = Math.Max(0, r.Float("Weight", 1));
                var path = r.Text("Prefab", "");
                if (path.Length > 0 && prefab(path) is { } file && MeshOf(file) is { } mesh)
                {
                    var m = new ComponentReader(mesh);
                    string material = r.Text("Material", "");
                    all.Add(new TreeKind(m.Text("Model", ""), material.Length > 0 ? material : m.Text("Material", ""), m.Json("Materials"), weight));
                }
                else
                {
                    var model = path.Length > 0 ? "" : r.Text("Model", "");
                    // материалы по частям (хвоя, ствол) — у старой модели леса, перенесённой в первый вид
                    var slots = model.Length > 0 && model == trees.Text("Model", "") ? trees.Json("Materials") : default;
                    all.Add(new TreeKind(model, r.Text("Material", ""), slots, weight));
                }
            }
        if (all.Count == 0)
            all.Add(new TreeKind(trees.Text("Model", ""), trees.Text("Material", ""), trees.Json("Materials"), 1));
        return all;
    }

    /// <summary>MeshRenderer префаба: у корня, иначе у первой части, где он есть.</summary>
    private static JsonElement? MeshOf(JsonElement prefab)
    {
        if (!prefab.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Object) return null;
        var root = new ComponentReader(prefab).Text("root", "");
        var order = items.EnumerateObject().OrderBy(p => p.Name == root ? 0 : 1);
        foreach (var item in order)
            if (item.Value.TryGetProperty("components", out var parts) && parts.TryGetProperty("MeshRenderer", out var mesh))
                return mesh;
        return null;
    }

    /// <summary>Номер вида по случайному числу 0…1 с учётом весов (у всех вес 0 — первый).</summary>
    public static int Pick(IReadOnlyList<float> weights, float random)
    {
        float sum = weights.Sum();
        if (sum <= 0) return 0;
        float at = random * sum;
        for (int i = 0; i < weights.Count; i++)
            if ((at -= weights[i]) < 0) return i;
        return weights.Count - 1;
    }
}

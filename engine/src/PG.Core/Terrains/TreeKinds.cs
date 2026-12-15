using System.Text.Json;

namespace PG.Core.Terrains;

/// <summary>Вид дерева в лесу: какую модель сажать, каким материалом и как часто (Weight — доля среди видов).</summary>
public sealed record TreeKind(string Model, string Material, JsonElement Materials, float Weight);

/// <summary>
/// Виды деревьев компонента Trees. Строка списка Kinds — модель или префаб в одном поле Model: у префаба берётся его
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
                all.Add(KindOf(trees, new ComponentReader(row), prefab));
        if (all.Count == 0)
            all.Add(new TreeKind(trees.Text("Model", ""), trees.Text("Material", ""), trees.Json("Materials"), 1));
        return all;
    }

    /// <summary>
    /// Один вид. Model — модель или префаб (.pgprefab — берётся его MeshRenderer). Материалы: свой Material строки главнее,
    /// по частям — свои Materials строки поверх префабных; у старого леса — его прежние Materials.
    /// </summary>
    private static TreeKind KindOf(ComponentReader trees, ComponentReader r, Func<string, JsonElement?> prefab)
    {
        float weight = Math.Max(0, r.Float("Weight", 1));
        var source = r.Text("Model", "");
        if (source.Length == 0) source = r.Text("Prefab", "");             // строки 16.12 до одного поля
        string material = r.Text("Material", "");
        var own = r.Json("Materials");
        if (source.EndsWith(".pgprefab", StringComparison.OrdinalIgnoreCase))
        {
            if (prefab(source) is not { } file || MeshOf(file) is not { } mesh) return new TreeKind("", material, default, weight);
            var m = new ComponentReader(mesh);
            return new TreeKind(m.Text("Model", ""), material.Length > 0 ? material : m.Text("Material", ""), Merge(m.Json("Materials"), own), weight);
        }
        if (own.ValueKind != JsonValueKind.Object && source.Length > 0 && source == trees.Text("Model", "")) own = trees.Json("Materials");
        return new TreeKind(source, material, own, weight);
    }

    /// <summary>Материалы по частям: свои поверх префабных.</summary>
    private static JsonElement Merge(JsonElement under, JsonElement over)
    {
        if (over.ValueKind != JsonValueKind.Object) return under;
        if (under.ValueKind != JsonValueKind.Object) return over;
        var all = new Dictionary<string, JsonElement>();
        foreach (var p in under.EnumerateObject()) all[p.Name] = p.Value;
        foreach (var p in over.EnumerateObject()) all[p.Name] = p.Value;
        return JsonSerializer.SerializeToElement(all);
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

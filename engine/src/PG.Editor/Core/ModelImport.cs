using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Импорт модели (перенос с editor core/assets/model_import.py): рядом с Models/Pony.glb появляются паспорт с настройками
/// и составом, материалы Materials/Pony/*.pgmat и картинки Textures/Pony/*. Готовое не перезаписывается: правки человека главнее.
/// Слот материала — номер в модели «#n» (имена повторяются); деталь без материала — слот по имени узла.
/// </summary>
public sealed class ModelImport(SchemaRules rules, MeshMaterials materials)
{
    public static bool Imported(string model) => File.Exists(AssetMeta.PathOf(model));

    public static void WriteSettings(string model, JsonObject settings) => AssetMeta.Write(model, new Dictionary<string, JsonNode?> { ["import"] = settings });

    public static string Safe(string name)
    {
        var safe = new string([.. name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')]).Trim();
        return safe.Length > 0 ? safe : "Material";
    }

    private static string Relative(string project, string path) => Path.GetRelativePath(project, path).Replace('\\', '/');

    private JsonObject MaterialDefaults() => SchemaRules.DefaultsOf(rules.MaterialFields);

    /// <summary>Достать из модели материалы и картинки. Возвращает, что создано. Испорчена — FormatException.</summary>
    public List<string> Import(string project, string model)
    {
        var made = new List<string>();
        var (glbMaterials, images) = GlbInfo.Read(model);
        var settings = materials.ReadSettings(model);
        var links = (JsonObject)settings["Materials"]!;
        var legacy = Records.Merge(links);                 // записи до 14.12 — по имени материала
        var names = glbMaterials.Select(m => m.Name).ToList();
        var stem = Safe(Path.GetFileNameWithoutExtension(model));
        for (int number = 0; number < glbMaterials.Count; number++)
        {
            var material = glbMaterials[number];
            var key = $"#{number}";
            links.Remove(material.Name);
            var linked = Records.Text(legacy[key]) is { Length: > 0 } byKey ? byKey : Records.Text(legacy[material.Name]);
            if (!string.IsNullOrEmpty(linked) && File.Exists(Path.Combine(project, linked)))
            {
                links[key] = linked;
                continue;
            }
            var file = names.Count(n => n == material.Name) > 1 ? $"{Safe(material.Name)} {number}" : Safe(material.Name);
            var path = Path.Combine(project, "Materials", stem, file + ".pgmat");
            if (!File.Exists(path))
            {
                var values = Records.Merge(MaterialDefaults(), material.Values);
                if (material.Image is int image && images.TryGetValue(image, out var picture))
                    values["Texture"] = SaveImage(project, stem, material.Name, picture, made);
                ProjectJson.Write(path, values);
                made.Add(path);
            }
            links[key] = Relative(project, path);
        }
        var contents = GlbInfo.Contents(model);
        foreach (var node in contents["bare"]!.AsArray().Select(b => (string)b!))       // деталь без материала: свой белый материал, слот по узлу
        {
            if (Records.Text(links[node]) is { Length: > 0 } had && File.Exists(Path.Combine(project, had))) continue;
            var path = Path.Combine(project, "Materials", stem, Safe(node) + ".pgmat");
            if (!File.Exists(path))
            {
                ProjectJson.Write(path, MaterialDefaults());
                made.Add(path);
            }
            links[node] = Relative(project, path);
        }
        WriteSettings(model, settings);
        AssetMeta.Write(model, new Dictionary<string, JsonNode?> { ["contents"] = contents });
        return made;
    }

    private static string SaveImage(string project, string stem, string material, (string Suffix, byte[] Data) image, List<string> made)
    {
        var path = Path.Combine(project, "Textures", stem, Safe(material) + image.Suffix);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, image.Data);
            made.Add(path);
        }
        return Relative(project, path);
    }
}

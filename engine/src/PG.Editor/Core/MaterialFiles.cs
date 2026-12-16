using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Материалы, настройки моделей и картинок, файлы данных на диске (перенос с editor core/assets/asset_files.py). Правятся
/// через документ (разделы materials, models, textures, data) — работает Ctrl+Z; пишутся вместе со сценой.
/// </summary>
public sealed class MaterialFiles(SchemaRules rules, MeshMaterials meshes)
{
    public const string Suffix = ".pgmat";
    public string? Project { get; private set; }

    public void OpenProject(string folder) => Project = Path.GetFullPath(folder);

    public string Key(string path) => Path.GetRelativePath(Project!, Path.GetFullPath(path)).Replace('\\', '/');

    public void Create(string path) => ProjectJson.Write(path, SchemaRules.DefaultsOf(rules.MaterialFields));

    private string Show(Document doc, string section, string path, Func<JsonObject> read)
    {
        var key = Key(path);
        if (!doc.Data[section].ContainsKey(key)) doc.Data[section][key] = read();
        return key;
    }

    /// <summary>Показать материал документу; возвращает его имя. Испорчен — FormatException.</summary>
    public string Open(Document doc, string path) => Show(doc, "materials", path, () =>
        JsonNode.Parse(File.ReadAllText(path)) is JsonObject raw ? SchemaRules.Fill(raw, rules.MaterialFields) : throw new FormatException("bad material"));

    public string OpenModel(Document doc, string path) => Show(doc, "models", path, () => meshes.ReadSettings(path));

    public string OpenTexture(Document doc, string path) => Show(doc, "textures", path, () =>
        SchemaRules.Fill(AssetMeta.Read(path)["import"], rules.ImportFields("asset:Texture")));

    public string OpenData(Document doc, string path) => Show(doc, "data", path, () => DataFiles.Load(rules, path));

    public void Save(Document doc)
    {
        if (Project is null) return;
        foreach (var (key, item) in doc.Data["data"]) DataFiles.Save(Path.Combine(Project, key), item!.AsObject());
        foreach (var (key, values) in doc.Data["materials"]) ProjectJson.Write(Path.Combine(Project, key), values!);
        foreach (var (key, values) in doc.Data["models"]) ModelImport.WriteSettings(Path.Combine(Project, key), values!.AsObject());
        foreach (var (key, values) in doc.Data["textures"]) AssetMeta.Write(Path.Combine(Project, key), new Dictionary<string, JsonNode?> { ["import"] = values!.DeepClone() });
    }
}

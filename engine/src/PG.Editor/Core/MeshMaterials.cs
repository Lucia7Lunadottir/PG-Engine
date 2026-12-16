using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Из каких материалов состоит объект: по одному на каждый слот его модели (перенос с editor core/assets/mesh_materials.py,
/// model_import.read_settings). Что главнее: слот объекта (MeshRenderer.Materials) → общий материал (Material) → материал
/// из настроек модели. Ключ слота «#2» — номер материала в модели (имена могут повторяться), у детали без материала — имя узла.
/// </summary>
public sealed class MeshMaterials(SchemaRules rules)
{
    /// <summary>Слот: ключ, подпись (как в модели), что нарисовано, что было бы без правки слота.</summary>
    public sealed record Slot(string Key, string Name, string File, string Base);

    public const string OldSuffix = ".pgmodel";         // так настройки назывались до паспортов
    private readonly Dictionary<string, (DateTime, DateTime, List<(string Key, string Name)> Parts, JsonObject Links)> cache = [];

    /// <summary>Настройки модели (из паспорта, а у старых — из .pgmodel). Нет или испорчены — обычные.</summary>
    public JsonObject ReadSettings(string model)
    {
        var meta = AssetMeta.Read(model);
        JsonNode? raw = meta.ContainsKey("import") ? meta["import"] : ProjectJson.Read(model + OldSuffix);
        var values = raw as JsonObject ?? [];
        var links = new JsonObject();
        if (values["Materials"] is JsonObject old)
            foreach (var (k, v) in old) if (Records.Text(v) is { } file) links[k] = file;
        var rest = new JsonObject();
        foreach (var (k, v) in values) if (k != "Materials") rest[k] = v?.DeepClone();
        return Records.With(SchemaRules.Fill(rest, rules.ModelFields), ("Materials", links));
    }

    private (List<(string Key, string Name)> Parts, JsonObject Links) Model(string path)
    {
        DateTime Stamp(string p) => File.Exists(p) ? File.GetLastWriteTimeUtc(p) : default;
        var (model, meta) = (Stamp(path), Stamp(AssetMeta.PathOf(path)));
        if (cache.TryGetValue(path, out var seen) && seen.Item1 == model && seen.Item2 == meta) return (seen.Parts, seen.Links);
        var links = (JsonObject)ReadSettings(path)["Materials"]!;
        List<(string, string)> parts;
        try
        {
            var inside = GlbInfo.Contents(path);
            // детали без материала — слотом по имени узла (у сосны ствол без материала, и его нельзя было покрасить)
            parts = [.. inside["materials"]!.AsArray().Select((m, n) => ($"#{n}", (string)m!)), .. inside["bare"]!.AsArray().Select(b => ((string)b!, (string)b!))];
            if (parts.Count == 0) parts = [("Material 0", "Material 0")];
        }
        catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException)
        {
            parts = [.. links.Select(l => (l.Key, l.Key))];
        }
        cache[path] = (model, meta, parts, links);
        return (parts, links);
    }

    /// <summary>Материал слота: по ключу «#номер»; записи до 14.12 были по имени — их тоже понимаем.</summary>
    public static string Find(JsonObject links, string key, string name) =>
        Records.Text(links[key]) is { Length: > 0 } byKey ? byKey : Records.Text(links[name]) ?? "";

    /// <summary>Слоты компонента MeshRenderer. У готовой формы (куб, шар) слот один — поле Material, и здесь пусто.</summary>
    public List<Slot> Slots(Document doc, string? project, JsonObject mesh)
    {
        var model = Records.Text(mesh["Model"]) ?? "";
        if (model.Length == 0 || project is null) return [];
        var (parts, links) = Model(Path.Combine(project, model));
        if (doc.Data["models"][model]?["Materials"] is JsonObject editing) links = editing;           // настройки модели правят прямо сейчас
        var own = mesh["Materials"] as JsonObject ?? [];
        var common = Records.Text(mesh["Material"]) ?? "";
        return [.. parts.Select(p =>
        {
            var b = common.Length > 0 ? common : Find(links, p.Key, p.Name);
            var mine = Find(own, p.Key, p.Name);
            return new Slot(p.Key, p.Name, mine.Length > 0 ? mine : b, b);
        })];
    }

    /// <summary>Чьи части показывает поле материалов: MeshRenderer объекта, компонент с полем Model или строка списка; префаб — его MeshRenderer.</summary>
    public JsonObject MeshOf(Document doc, string? project, string id, string component = "MeshRenderer", string field = "Materials", int row = -1)
    {
        var values = doc.Data["scene"][id]?["components"]?[component] as JsonObject ?? [];
        if (row >= 0)
        {
            var rows = (values[field] as JsonArray ?? []).OfType<JsonObject>().ToList();
            values = row < rows.Count ? rows[row] : [];
        }
        var source = Records.Text(values["Model"]) is { Length: > 0 } m ? m : Records.Text(values["Prefab"]) ?? "";
        if (!source.EndsWith(".pgprefab")) return values;
        var under = PrefabMesh(doc, project, source);
        var materials = Records.Merge(under["Materials"] as JsonObject ?? [], values["Materials"] as JsonObject ?? []);
        var material = Records.Text(values["Material"]) is { Length: > 0 } own ? own : Records.Text(under["Material"]) ?? "";
        return Records.With(under, ("Material", material), ("Materials", materials));
    }

    private JsonObject PrefabMesh(Document doc, string? project, string key)
    {
        var content = doc.Data["prefabs"][key] as JsonObject;
        if (content is null && project is not null)
            try { content = new PrefabFiles(rules).Parse(File.ReadAllText(Path.Combine(project, key))); }
            catch (Exception e) when (e is IOException or FormatException or System.Text.Json.JsonException) { return []; }
        var items = content?["items"] as JsonObject ?? [];
        var root = Records.Text(content?["root"]);
        foreach (var (_, item) in items.OrderBy(i => i.Key != root))
            if (item?["components"]?["MeshRenderer"] is JsonObject mesh && mesh.Count > 0) return mesh;
        return [];
    }

    /// <summary>Слоты модели: [(ключ, подпись)]. Модели нет или испорчена — пусто.</summary>
    public List<(string Key, string Name)> PartsOf(string? project, string? model) =>
        project is null || string.IsNullOrEmpty(model) ? [] : Model(Path.Combine(project, model)).Parts;

    /// <summary>Те же назначения, но по ключам: старые записи по имени переходят на «#номер» каждого слота с этим именем.</summary>
    public static JsonObject Keyed(JsonObject links, IReadOnlyList<(string Key, string Name)> parts)
    {
        var result = Records.Merge(links);
        foreach (var (key, name) in parts)
            if (key != name && !result.ContainsKey(key) && result.ContainsKey(name)) result[key] = result[name]!.DeepClone();
        foreach (var (key, name) in parts)
            if (key != name) result.Remove(name);
        return result;
    }

    /// <summary>Файлы материалов, которыми нарисован объект, без повторов.</summary>
    public List<string> Used(Document doc, string? project, JsonObject mesh)
    {
        var files = Slots(doc, project, mesh).Select(s => s.File).ToList();
        if (files.Count == 0) files = [Records.Text(mesh["Material"]) ?? ""];
        return [.. files.Distinct().Where(f => f.Length > 0 && project is not null && File.Exists(Path.Combine(project, f)))];
    }
}

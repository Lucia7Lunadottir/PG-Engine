using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Префабы на диске: Prefabs/*.pgprefab, пишутся вместе со сценой (перенос с editor core/assets/prefab_files.py).
/// Помнит, что лежит на диске, чтобы писать только изменившееся.
/// </summary>
public sealed class PrefabFiles(IRecordRules rules)
{
    public const string Suffix = ".pgprefab", Folder = "Prefabs";
    public const int Format = 1;
    private readonly Dictionary<string, JsonObject> onDisk = [];

    public string? Project { get; private set; }

    public void OpenProject(string folder)
    {
        Project = folder;
        onDisk.Clear();
    }

    /// <summary>Содержимое файла → проверенный образец. Испорчен — FormatException.</summary>
    public JsonObject Parse(string text)
    {
        if (JsonNode.Parse(text) is not JsonObject raw || Section.Number(raw["format"]) != Format) throw new FormatException("unknown prefab format");
        var holder = new JsonObject { ["prefab"] = new JsonObject { ["root"] = raw["root"]?.DeepClone(), ["items"] = raw["items"]?.DeepClone() } };
        try
        {
            Sections.All["prefabs"].Repair(holder, rules);
        }
        catch (Exception e) when (e is InvalidOperationException or NullReferenceException or KeyNotFoundException)
        {
            throw new FormatException($"bad prefab: {e.Message}", e);
        }
        return (JsonObject)holder["prefab"]!;
    }

    /// <summary>Имя префаба внутри проекта: Prefabs/Tree.pgprefab.</summary>
    public string Key(string path) => Path.GetRelativePath(Path.GetFullPath(Project!), Path.GetFullPath(path)).Replace('\\', '/');

    public string FreeKey(string name, IReadOnlyCollection<string> taken)
    {
        var safe = new string([.. name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_')]).Trim();
        if (safe.Length == 0) safe = "Prefab";
        var key = $"{Folder}/{safe}{Suffix}";
        for (int number = 2; taken.Contains(key) || File.Exists(Path.Combine(Project!, key)); number++) key = $"{Folder}/{safe} {number}{Suffix}";
        return key;
    }

    public JsonObject Read(string key)
    {
        var content = Parse(File.ReadAllText(Path.Combine(Project!, key)));
        onDisk[key] = (JsonObject)content.DeepClone();
        return content;
    }

    public void Write(string key, JsonObject content)
    {
        ProjectJson.Write(Path.Combine(Project!, key), Records.Merge(new JsonObject { ["format"] = Format }, content));
        onDisk[key] = (JsonObject)content.DeepClone();
    }

    /// <summary>Записать только то, что изменилось.</summary>
    public void Save(Document doc)
    {
        if (Project is null) return;
        foreach (var (key, content) in doc.Data["prefabs"])
            if (!onDisk.TryGetValue(key, out var was) || !JsonNode.DeepEquals(was, content)) Write(key, (JsonObject)content!);
    }

    /// <summary>Сцена открыта: подтянуть префабы, изменённые в других сценах. Возвращает ошибки (чужой испорченный файл не затираем).</summary>
    public List<string> Refresh(Document doc)
    {
        var errors = new List<string>();
        if (Project is null) return errors;
        foreach (var key in doc.Data["prefabs"].Select(p => p.Key).ToList())
        {
            JsonObject content;
            try
            {
                content = Read(key);
            }
            catch (Exception e) when (e is IOException or FormatException or System.Text.Json.JsonException)
            {
                errors.Add($"{key}: {e.Message}");
                onDisk[key] = (JsonObject)doc.Data["prefabs"][key]!.DeepClone();
                continue;
            }
            if (!JsonNode.DeepEquals(content, doc.Data["prefabs"][key])) Prefabs.Update(doc, key, content);
        }
        return errors;
    }
}

/// <summary>Файлы данных .pgdata — наш ScriptableObject: {"format", "type": класс C#, "values"} (перенос с data_files.py).</summary>
public static class DataFiles
{
    public const string Suffix = ".pgdata";
    public const int Format = 1;

    public static JsonObject Make(SchemaRules rules, string kind) => new() { ["type"] = kind, ["values"] = SchemaRules.DefaultsOf(rules.DataFields(kind)) };

    /// <summary>Испорчен — FormatException. Поля, которых класс не знает, остаются.</summary>
    public static JsonObject Load(SchemaRules rules, string path)
    {
        if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject raw || Records.Text(raw["type"]) is not { } type || raw["values"] is not JsonObject values)
            throw new FormatException("bad data file");
        return new JsonObject { ["type"] = type, ["values"] = SchemaRules.Fill(values, rules.DataFields(type)) };
    }

    public static void Save(string path, JsonObject item) => ProjectJson.Write(path, Records.Merge(new JsonObject { ["format"] = Format }, item));

    /// <summary>Класс получил новые поля: дописать их открытым файлам.</summary>
    public static JsonObject Refresh(SchemaRules rules, Document doc)
    {
        var result = new JsonObject();
        foreach (var (key, node) in doc.Data["data"])
        {
            var item = node!.Map();
            result[key] = Records.With(item, ("values", SchemaRules.Fill(item["values"], rules.DataFields((string)item["type"]!))));
        }
        return result;
    }
}

/// <summary>Какие компоненты объявлены в скриптах проекта и в каком файле (перенос с script_files.py); помнится в Library.</summary>
public static class ScriptFiles
{
    public const string File = "scripts.json";

    /// <summary>{компонент: файл от папки проекта} по всем .cs в Scripts. Последние известные файлы запоминаются.</summary>
    public static Dictionary<string, string> Declared(string project)
    {
        var found = new Dictionary<string, string>();
        var scripts = Path.Combine(project, "Scripts");
        if (Directory.Exists(scripts))
            foreach (var path in Directory.EnumerateFiles(scripts, "*.cs", SearchOption.AllDirectories).Order(Records.PathOrder))
            {
                string text;
                try { text = System.IO.File.ReadAllText(path); }
                catch (IOException) { continue; }
                foreach (System.Text.RegularExpressions.Match m in ComponentRename.Declared().Matches(text))
                    found.TryAdd(m.Groups[1].Value, Path.GetRelativePath(project, path).Replace('\\', '/'));
            }
        var known = Known(project);
        foreach (var (k, v) in found) known[k] = v;
        ProjectJson.Write(Path.Combine(ProjectLayout.LibraryOf(project), File), known);
        return found;
    }

    /// <summary>Файл, где компонент был в последний раз; не знаем — «Scripts/Имя.cs».</summary>
    public static string LastFile(string project, string name) => Records.Text(Known(project)[name]) ?? $"Scripts/{name}.cs";

    private static JsonObject Known(string project) => ProjectJson.Read(Path.Combine(ProjectLayout.LibraryOf(project), File));
}

/// <summary>Графы на диске: {"format", "nodes": {id: узел или провод}} (перенос с graph_files.py). У записи в документе поле file — из какого она файла.</summary>
public static class GraphFiles
{
    /// <summary>(номер формата, узлы). Испорчен — FormatException.</summary>
    public static (JsonNode Format, JsonObject Nodes) Read(string path, string section, IRecordRules rules)
    {
        try
        {
            var raw = JsonNode.Parse(File.ReadAllText(path))!.Map();
            var nodes = raw["nodes"]!.Map();
            Sections.All[section].Repair(nodes, rules);
            return (raw["format"]?.DeepClone() ?? 1, nodes);
        }
        catch (Exception e) when (e is NullReferenceException or InvalidOperationException or KeyNotFoundException or System.Text.Json.JsonException or ArgumentException)
        {
            throw new FormatException($"bad graph: {e.Message}", e);
        }
    }

    public static void Write(string path, JsonObject nodes, JsonNode version) => ProjectJson.Write(path, new JsonObject { ["format"] = version.DeepClone(), ["nodes"] = nodes.DeepClone() });

    /// <summary>Записи файла для документа. Номера свои: два файла — копии друг друга — не перепутаются.</summary>
    public static JsonObject WithFile(JsonObject nodes, string key)
    {
        var names = nodes.ToDictionary(n => n.Key, _ => Document.NewId());
        var result = new JsonObject();
        foreach (var (i, node) in nodes)
        {
            var v = node!.Map();
            var copy = Records.Merge(v);
            if (Records.Text(v["type"]) == "link")
                foreach (var end in new[] { "from", "to" }) copy[end] = new JsonArray(names[(string)v[end]![0]!], v[end]![1]!.DeepClone());
            copy["file"] = key;
            result[names[i]] = copy;
        }
        return result;
    }

    /// <summary>{файл: его записи} по разделу документа.</summary>
    public static Dictionary<string, JsonObject> ByFile(JsonObject items)
    {
        var result = new Dictionary<string, JsonObject>();
        foreach (var (i, node) in items)
        {
            if (Records.Text(node!["file"]) is not { Length: > 0 } key) continue;
            if (!result.TryGetValue(key, out var mine)) result[key] = mine = [];
            var copy = new JsonObject();
            foreach (var (k, x) in node.Map()) if (k != "file") copy[k] = x?.DeepClone();
            mine[i] = copy;
        }
        return result;
    }
}

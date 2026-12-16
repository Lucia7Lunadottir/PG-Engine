using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Слои и теги проекта (перенос с editor core/layers.py): файл Layers.pglayers и код C#, который по ним пишется.
/// {"layers": [имена], "ignore": [[слой, слой]] — кто с кем не сталкивается, "tags": [имена]}.
/// </summary>
public static partial class ProjectLayers
{
    public const string File = "Layers.pglayers", Code = "GameLayers.g.cs", Usual = "Default";
    public const int Most = 60;

    public static JsonObject Empty() => new() { ["layers"] = new JsonArray(), ["ignore"] = new JsonArray(), ["tags"] = new JsonArray() };

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$")]
    private static partial Regex Word();

    /// <summary>Имя станет словом в C#.</summary>
    public static bool ValidName(string name, IEnumerable<string>? taken = null) => Word().IsMatch(name) && name != Usual && taken?.Contains(name) != true;

    private static List<string> Names(JsonNode? node) => node is JsonArray a ? [.. a.Select(v => (string)v!)] : [];

    private static JsonArray Array(IEnumerable<string> names) => new([.. names.Select(n => (JsonNode)n)]);

    /// <summary>Испорченный файл — пустой список: игра важнее.</summary>
    public static JsonObject Load(string? project)
    {
        try
        {
            var raw = project is null ? new JsonObject() : JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(ProjectLayout.SettingsOf(project), File))) as JsonObject;
            if (raw is null) return Empty();
            static List<string> Valid(JsonNode? node) =>
                node is JsonArray a ? [.. a.Select(v => v is JsonValue s && s.TryGetValue<string>(out var t) ? t : null).OfType<string>().Distinct().Where(n => ValidName(n))] : [];
            var names = Valid(raw["layers"]).Take(Most).ToList();
            var known = new HashSet<string>(names) { Usual };
            var ignore = new JsonArray();
            if (raw["ignore"] is JsonArray pairs)
                foreach (var pair in pairs.OfType<JsonArray>())
                    if (pair.Count == 2 && pair.All(p => p is JsonValue v && v.TryGetValue<string>(out var n) && known.Contains(n))) ignore.Add(pair.DeepClone());
            return new JsonObject { ["layers"] = Array(names), ["ignore"] = ignore, ["tags"] = Array(Valid(raw["tags"])) };
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return Empty();
        }
    }

    public static List<string> AllLayers(JsonObject data) => [Usual, .. Names(data["layers"])];

    private static List<(string, string)> Ignored(JsonObject data) => [.. data["ignore"]!.AsArray().Select(p => ((string)p![0]!, (string)p[1]!))];

    public static bool Collides(JsonObject data, string a, string b) => !Ignored(data).Any(p => p == (a, b) || p == (b, a));

    public static JsonObject SetCollides(JsonObject data, string a, string b, bool on)
    {
        var pair = new[] { a, b }.Order(StringComparer.Ordinal).ToArray();
        var rest = Ignored(data).Where(p => !new[] { p.Item1, p.Item2 }.Order(StringComparer.Ordinal).SequenceEqual(pair)).ToList();
        if (!on) rest.Add((a, b));
        var result = (JsonObject)data.DeepClone();
        result["ignore"] = new JsonArray([.. rest.Select(p => (JsonNode)new JsonArray(p.Item1, p.Item2))]);
        return result;
    }

    public static JsonObject RemoveLayer(JsonObject data, string name)
    {
        var result = (JsonObject)data.DeepClone();
        result["layers"] = Array(Names(data["layers"]).Where(n => n != name));
        result["ignore"] = new JsonArray([.. Ignored(data).Where(p => p.Item1 != name && p.Item2 != name).Select(p => (JsonNode)new JsonArray(p.Item1, p.Item2))]);
        return result;
    }

    /// <summary>Код C#: классы Layers и Tags со статическими полями — по ним пишут Layers.Enemy, Tags.Player.</summary>
    public static string CSharp(JsonObject data)
    {
        static string Block(string title, string kind, IEnumerable<string> names, string about) =>
            $"/// <summary>{about}</summary>\npublic static class {title}\n{{\n{string.Concat(names.Select(n => $"    public static readonly PG.{kind} {n} = new(\"{n}\");\n"))}}}\n";
        return "// Написано редактором: «Правка → Слои и теги». Не править: файл перезаписывается.\n\n"
            + Block("Layers", "Layer", AllLayers(data), "Слои: <c>Physics.Raycast(from, way, out var hit, 10, Layers.Enemy)</c>") + "\n"
            + Block("Tags", "Tag", Names(data["tags"]), "Метки: <c>if (other.HasTag(Tags.Player))</c>");
    }

    /// <summary>Записать код по файлу; тот же — не трогать: лишняя запись — лишняя пересборка.</summary>
    public static void WriteCode(string project)
    {
        var path = Path.Combine(ProjectLayout.LibraryOf(project), Code);
        var text = CSharp(Load(project));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!System.IO.File.Exists(path) || System.IO.File.ReadAllText(path) != text) System.IO.File.WriteAllText(path, text);
    }

    public static void Save(string project, JsonObject data)
    {
        var path = Path.Combine(ProjectLayout.SettingsOf(project), File);
        System.IO.File.WriteAllText(path + ".saving", PyJson.Write(data), new System.Text.UTF8Encoding(false));
        System.IO.File.Move(path + ".saving", path, overwrite: true);
        WriteCode(project);
    }
}

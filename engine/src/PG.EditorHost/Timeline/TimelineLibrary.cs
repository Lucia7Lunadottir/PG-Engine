using System.Text.Json;
using PG.Core;
using PG.Core.Timeline;
using PG.Rendering;
using PG.Rendering.Assets;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Файлы .pgtimeline проекта: читает один раз и помнит. Общая для всех Director и для вложенных Timeline (SubTimelineTrackPlayer).
/// И что записано в Director объекта сцены: его Timeline и подмены объектов дорожек (Bindings).
/// </summary>
public sealed class TimelineLibrary(AssetLibrary assets, SceneView view)
{
    private readonly Dictionary<string, TimelineFile> files = [];

    /// <summary>Timeline из файла проекта. Нет имени, нет файла или он не читается — пустой.</summary>
    public TimelineFile Load(string name)
    {
        if (name.Length == 0) return TimelineFile.Empty;
        if (files.TryGetValue(name, out var known)) return known;
        var project = new ProjectFiles();
        if (assets.Folder is { } home) project.Open(home);
        try
        {
            return files[name] = project.Find(name) is { } path ? TimelineFile.Read(GameFiles.ReadAllText(path)) : TimelineFile.Empty;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return TimelineFile.Empty;
        }
    }

    /// <summary>Файлы проекта поменялись: перечитать.</summary>
    public void Forget() => files.Clear();

    /// <summary>Director объекта сцены: его Timeline и подмены объектов дорожек; null — у объекта нет Director.</summary>
    public (TimelineFile Timeline, Dictionary<string, string> Bindings)? DirectorOf(string id)
    {
        if (id.Length == 0 || !view.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue("Director", out var json))
            return null;
        var c = new ComponentReader(json);
        return (Load(c.Text("Timeline", "")), ReadBindings(c.Json("Bindings")));
    }

    public static Dictionary<string, string> ReadBindings(JsonElement json) =>
        json.ValueKind == JsonValueKind.Object ? json.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!) : [];
}

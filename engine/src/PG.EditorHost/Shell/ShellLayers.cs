using System.Text.Json.Nodes;
using PG.Editor;
using PG.Editor.Core;

namespace PG.EditorHost.Shell;

/// <summary>
/// Окно «Слои и теги» в хозяине окон (перенос с editor app/layers_link.py и remote_layers.py): списки проекта, добавить,
/// убрать, кто с кем сталкивается. Пишется сразу в файл проекта (Layers.pglayers и код GameLayers.g.cs) — это настройка
/// проекта, а не правка сцены: Ctrl+Z её не отменяет. После перемены окнам — «changed», они перечитывают.
/// </summary>
public sealed class ShellLayers(Func<string?> project, Action changed)
{
    private static readonly string[] Kinds = ["layers", "tags"];

    private JsonObject Data => project() is { } p ? ProjectLayers.Load(p) : ProjectLayers.Empty();

    private static List<string> Names(JsonNode? list) => [.. (list as JsonArray ?? []).Select(n => (string)n!)];

    public void Teach(ShellAnswers answers)
    {
        answers.On("layers_state", _ => State());
        answers.On("layers_and_tags", _ => new { layers = ProjectLayers.AllLayers(Data), tags = Names(Data["tags"]) });
        answers.On("layers_add", w => Add(Kind(w), ShellAnswers.Text(w, "name").Trim()));
        answers.On("layers_remove", w => Remove(Kind(w), ShellAnswers.Text(w, "name")));
        answers.On("layers_collide", w => Collide(ShellAnswers.Text(w, "a"), ShellAnswers.Text(w, "b"), ShellAnswers.Flag(w, "on")));
        answers.On("edit_layers", _ => null);         // окно «Слои и теги» и так на экране хозяина
    }

    private static string Kind(Dictionary<string, object?> w) =>
        ShellAnswers.Text(w, "kind") is var kind && Kinds.Contains(kind) ? kind : throw new EditorException($"no list {kind}: layers or tags");

    /// <summary>Всё, что показывает окно: встроенный слой отдельно (его не убрать), списки, пары, которые не сталкиваются.</summary>
    private object State()
    {
        var data = Data;
        return new
        {
            project = project() is not null, @fixed = new[] { ProjectLayers.Usual }, layers = Names(data["layers"]), tags = Names(data["tags"]),
            ignore = (data["ignore"] as JsonArray ?? []).Select(p => Names(p)).ToList(),
        };
    }

    private void Use(JsonObject data)
    {
        ProjectLayers.Save(project()!, data);
        changed();
    }

    /// <summary>Новый слой или тег. false — имя не годится (станет словом в C#, повторять нельзя) или слоёв уже Most.</summary>
    private bool Add(string kind, string name)
    {
        var data = Data;
        var list = Names(data[kind]);
        if (project() is null || !ProjectLayers.ValidName(name, list) || kind == "layers" && list.Count >= ProjectLayers.Most) return false;
        data[kind] = new JsonArray([.. list.Append(name).Select(n => (JsonNode)n)]);
        Use(data);
        return true;
    }

    private bool Remove(string kind, string name)
    {
        var data = Data;
        var list = Names(data[kind]);
        if (project() is null || !list.Contains(name)) return false;
        if (kind == "layers") data = ProjectLayers.RemoveLayer(data, name);
        else data["tags"] = new JsonArray([.. list.Where(t => t != name).Select(n => (JsonNode)n)]);
        Use(data);
        return true;
    }

    private bool Collide(string a, string b, bool on)
    {
        var data = Data;
        var known = ProjectLayers.AllLayers(data);
        if (project() is null || !known.Contains(a) || !known.Contains(b)) return false;
        Use(ProjectLayers.SetCollides(data, a, b, on));
        return true;
    }
}

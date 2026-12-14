using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Pages;
using PG.UI;

namespace PG.EditorHost;

/// <summary>Для дизайнера холста: где какой элемент и что рисовать. Туда: {"canvas": id, "entities": {id: запись}, "width", "height"}.</summary>
public static class CanvasServer
{
    public static object Lay(JsonElement request, IUiMeasure ruler, Func<string, string?> find)
    {
        var c = new ComponentReader(request);
        var root = c.Text("canvas", "");
        var scene = new SceneRecords();
        scene.Apply(request.GetProperty("entities"));
        var children = scene.All.Where(r => r.Value.Parent is not null && r.Value.Components.ContainsKey(nameof(RectTransform))).GroupBy(r => r.Value.Parent!)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.OrderBy(r => r.Value.Order).Select(r => r.Key).ToList());
        if (request.TryGetProperty("words", out var words))
            Localization.Use(words.EnumerateObject().ToDictionary(w => w.Name, w => w.Value.ToString()));
        var tree = new CanvasTree(root, _ => 1, ruler);
        tree.Build(id => children.GetValueOrDefault(id, []), id => CanvasParts.Read(scene.All[id]), id => scene.All[id].Name);
        tree.Sync(id => scene.All.TryGetValue(id, out var r) ? CanvasParts.Read(r) : default);
        var draws = tree.Document.Draw(new Vector2(c.Float("width", 1920), c.Float("height", 1080)));
        return new
        {
            n = c.Float("n", 0), canvas = root, boxes = tree.Ids.ToDictionary(id => id, id => PageServer.Box(tree.Element(id).Box)),
            shown = tree.Ids.Where(id => Shown(tree.Element(id))), placed = tree.Ids.Where(id => tree.Element(id) is { Parent.Rect.Group: not UiGroup.None, Rect.Ignore: false }),
            draws = draws.Select(d => PageServer.Show(d, find)),
        };
    }

    private static bool Shown(UiElement? e)
    {
        for (; e is not null; e = e.Parent)
            if (e.Style.Hidden) return false;
        return true;
    }
}

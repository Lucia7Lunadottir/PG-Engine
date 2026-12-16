using System.Text.Json.Nodes;
using PG.Core;

namespace PG.Editor.Core;

/// <summary>
/// Действия над объектами сцены (перенос с editor core/scene_ops.py): дерево, папки, включение, выравнивание, буфер обмена.
/// Не знают ни про окна, ни про мышь.
/// </summary>
public static class SceneOps
{
    private static readonly Dictionary<string, (float X, float Y, float Z)> Axes = new() { ["x"] = (1, 0, 0), ["y"] = (0, 1, 0), ["z"] = (0, 0, 1) };

    private static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static JsonObject Scene(Document doc) => doc.Data["scene"];

    private static bool Flag(JsonNode? node) => node is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    /// <summary>Объекты ids и все их дети, внуки…</summary>
    public static HashSet<string> Descendants(Document doc, IEnumerable<string> ids) => Sections.All["scene"].WithDependents(Scene(doc), ids);

    /// <summary>Родитель, дед… объекта — снизу вверх.</summary>
    private static IEnumerable<string> Parents(Document doc, string id)
    {
        var scene = Scene(doc);
        while (Text(scene[id]!["parent"]) is { } parent && scene.ContainsKey(parent)) yield return id = parent;
    }

    /// <summary>Без тех, чей родитель тоже в списке: они поедут вместе с ним. В порядке дерева.</summary>
    public static List<string> Roots(Document doc, IEnumerable<string> ids)
    {
        var set = ids.ToHashSet();
        return [.. doc.Ordered("scene").Select(e => e.Id).Where(i => set.Contains(i) && !Parents(doc, i).Any(set.Contains))];
    }

    /// <summary>Что на самом деле двигать: вместо папки — её содержимое.</summary>
    public static List<string> Movable(Document doc, IEnumerable<string> ids)
    {
        var scene = Scene(doc);
        var result = new List<string>();
        var queue = new List<string>(Roots(doc, ids));
        while (queue.Count > 0)
        {
            var i = queue[0];
            queue.RemoveAt(0);
            if (Flag(scene[i]!["folder"])) queue.AddRange(doc.Ordered("scene").Where(e => Text(e.Record["parent"]) == i).Select(e => e.Id));
            else result.Add(i);
        }
        return result;
    }

    // --- порядок в дереве ---------------------------------------------------------------------------
    /// <summary>Положить объекты в target (into) или рядом с ним (above, below). target null — в корень сцены.</summary>
    public static void Reparent(Document doc, IEnumerable<string> ids, string? target, string where = "into")
    {
        var scene = Scene(doc);
        var moving = Roots(doc, ids);
        if (moving.Count == 0 || target is not null && Descendants(doc, moving).Contains(target)) return;       // в самого себя нельзя
        var parent = where == "into" ? target : Text(scene[target!]!["parent"]);
        var siblings = doc.Ordered("scene").Where(e => Text(e.Record["parent"]) == parent && !moving.Contains(e.Id)).Select(e => e.Id).ToList();
        int at = where == "into" ? siblings.Count : siblings.IndexOf(target!) + (where == "below" ? 1 : 0);
        siblings.InsertRange(at, moving);
        var changes = new Dictionary<string, JsonObject?>();
        for (int order = 0; order < siblings.Count; order++)
        {
            var i = siblings[order];
            var record = !moving.Contains(i) ? doc.Copy("scene", i)
                : Rects.IsElement((JsonObject)scene[i]!) ? Rects.WithParent(scene, i, parent) : Transforms.WithParent(scene, i, parent);
            record["order"] = order;
            changes[i] = record;
        }
        doc.Edit("edit.move", "scene", changes);
    }

    /// <summary>Запись папки: только для порядка в редакторе, в игре её не существует (presets.make_folder).</summary>
    public static JsonObject Folder(Document doc, string name, string? parent) => new()
    {
        ["name"] = name, ["parent"] = parent, ["active"] = true, ["folder"] = true, ["order"] = Document.OrderValue(doc.NextOrder("scene"), doc.WholeOrders("scene")), ["components"] = new JsonObject(),
    };

    /// <summary>Положить запись в сцену (одна отмена) и выделить. Возвращает id (presets.add).</summary>
    public static string Add(Document doc, JsonObject record)
    {
        var id = Document.NewId();
        doc.Edit("edit.create", "scene", new Dictionary<string, JsonObject?> { [id] = record });
        doc.Select("scene", [id]);
        return id;
    }

    /// <summary>Новая папка; выделенные объекты сразу складываются в неё. Одна отмена на всё.</summary>
    public static string CreateFolder(Document doc, string name, IEnumerable<string>? ids = null)
    {
        var moving = Roots(doc, ids ?? []);
        var parents = moving.Select(i => Text(Scene(doc)[i]!["parent"])).Distinct().ToList();
        doc.Undo.BeginMacro("edit.group");
        var folder = Add(doc, Folder(doc, name, parents.Count == 1 ? parents[0] : null));
        Reparent(doc, moving, folder);
        doc.Undo.EndMacro();
        doc.Select("scene", [folder]);
        return folder;
    }

    /// <summary>Разобрать папки: содержимое остаётся, папка исчезает.</summary>
    public static void Ungroup(Document doc, IEnumerable<string> ids)
    {
        var folders = ids.Where(i => Flag(Scene(doc)[i]!["folder"])).ToList();
        if (folders.Count == 0) return;
        doc.Undo.BeginMacro("edit.ungroup");
        foreach (var folder in folders)
        {
            Reparent(doc, doc.Ordered("scene").Where(e => Text(e.Record["parent"]) == folder).Select(e => e.Id).ToList(), folder, "below");
            doc.Delete("edit.ungroup", "scene", [folder]);
        }
        doc.Undo.EndMacro();
    }

    /// <summary>Включить или выключить объекты (если хоть один выключен — включить все).</summary>
    public static void ToggleActive(Document doc, IReadOnlyList<string> ids)
    {
        bool value = !ids.All(i => Flag(Scene(doc)[i]!["active"]));
        doc.Edit("edit.active", "scene", ids.ToDictionary(i => i, i =>
        {
            var copy = doc.Copy("scene", i);
            copy["active"] = value;
            return (JsonObject?)copy;
        }));
    }

    // --- расстановка --------------------------------------------------------------------------------
    private static float Dot((float X, float Y, float Z) a, (float X, float Y, float Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    /// <summary>Сдвинуть каждый объект на свой вектор — одной отменой.</summary>
    private static void ShiftEach(Document doc, Dictionary<string, (float X, float Y, float Z)> shifts)
    {
        var scene = Scene(doc);
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var (i, shift) in shifts)
            if (Transforms.Moved(scene, (JsonObject)scene[i]!, shift) is { } moved) changes[i] = moved;
        doc.Edit("edit.move", "scene", changes);
    }

    /// <summary>Выстроить по последнему выделенному.</summary>
    public static void Align(Document doc, IEnumerable<string> ids, string axis)
    {
        var (moving, d) = (Movable(doc, ids), Axes[axis]);
        if (moving.Count < 2) return;
        var scene = Scene(doc);
        var anchor = doc.Selection["scene"].LastOrDefault();
        float goal = Dot(Transforms.Origin(scene, anchor is not null && moving.Contains(anchor) ? anchor : moving[^1]), d);
        ShiftEach(doc, moving.ToDictionary(i => i, i =>
        {
            float k = goal - Dot(Transforms.Origin(scene, i), d);
            return (d.X * k, d.Y * k, d.Z * k);
        }));
    }

    /// <summary>Сделать одинаковые промежутки между крайними объектами.</summary>
    public static void Distribute(Document doc, IEnumerable<string> ids, string axis)
    {
        var (moving, d, scene) = (Movable(doc, ids), Axes[axis], Scene(doc));
        if (moving.Count < 3) return;
        var at = moving.ToDictionary(i => i, i => Dot(Transforms.Origin(scene, i), d));
        var line = moving.OrderBy(i => at[i]).ToList();
        float step = (at[line[^1]] - at[line[0]]) / (line.Count - 1);
        ShiftEach(doc, line.Select((i, n) => (i, n)).ToDictionary(p => p.i, p =>
        {
            float k = at[line[0]] + step * p.n - at[p.i];
            return (d.X * k, d.Y * k, d.Z * k);
        }));
    }

    // --- буфер обмена -------------------------------------------------------------------------------
    /// <summary>Объекты с детьми текстом для буфера обмена (Ctrl+C), чтобы вставить в другую сцену.</summary>
    public static string ToText(Document doc, string section, IReadOnlyList<string> ids)
    {
        var keep = Sections.All[section].WithDependents(doc.Data[section], ids);
        var items = new JsonObject();
        foreach (var (i, v) in doc.Data[section])
            if (keep.Contains(i)) items[i] = v!.DeepClone();
        return PyJson.Line(new JsonObject { ["pg-engine"] = section, ["items"] = items, ["ids"] = new JsonArray([.. ids.Select(i => (JsonNode)i)]) });
    }

    /// <summary>Вставить из буфера; false — в буфере не наши данные.</summary>
    public static bool PasteText(Document doc, string section, string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject raw || Text(raw["pg-engine"]) != section) return false;
            var items = (JsonObject)raw["items"]!.DeepClone();
            var ids = raw["ids"]!.AsArray().Select(Text).OfType<string>().Where(items.ContainsKey).ToList();
            Sections.All[section].Repair(items, doc.Rules);
            return doc.InsertCopies("edit.paste", section, items, ids).Count > 0;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or FormatException or InvalidOperationException or NullReferenceException or KeyNotFoundException)
        {
            return false;
        }
    }
}

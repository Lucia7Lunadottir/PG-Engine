using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Из чего выбирать в поле компонента (перенос с editor core/field_choices.py): клипы проекта, кости модели (деревом),
/// слоты материалов, формы мимики, элементы страницы, группы микшера. Один источник для всех «Свойств».
/// </summary>
public sealed partial class FieldChoices(MeshMaterials materials)
{
    public const string WholePage = "*";            // PageEvent.WholePage в движке: событие любого элемента страницы

    [GeneratedRegex("""<([a-zA-Z][\w-]*)\b[^>]*?\bid\s*=\s*["']([^"']+)["'][^>]*>([^<]*)""")]
    private static partial Regex PageElement();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Кости модели объекта, а если её нет — ближайшего родителя с моделью.</summary>
    public static List<(string Bone, string? Parent)> BonesNear(JsonObject scene, string? id, string? project)
    {
        for (var item = id is null ? null : scene[id] as JsonObject; item is not null; item = Records.Text(item["parent"]) is { } p ? scene[p] as JsonObject : null)
        {
            var model = Records.Text(item["components"]?["MeshRenderer"]?["Model"]) ?? "";
            if (model.Length > 0 && project is not null)
                try { return GlbInfo.Bones(Path.Combine(project, model)); }
                catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { return []; }
        }
        return [];
    }

    /// <summary>Формы (blend shapes) модели самого объекта.</summary>
    public static List<string> ShapesOf(JsonObject scene, string id, string? project)
    {
        var model = Records.Text(scene[id]?["components"]?["MeshRenderer"]?["Model"]) ?? "";
        if (model.Length == 0 || project is null) return [];
        try { return GlbInfo.Shapes(Path.Combine(project, model)); }
        catch (Exception e) when (e is IOException or FormatException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Элементы страницы объекта с UiDocument, у которых есть id: первой — вся страница.</summary>
    public static List<(string Value, string Title)> PageElements(Document doc, string? project, string id)
    {
        var key = Records.Text(doc.Data["scene"][id]?["components"]?["UiDocument"]?["Page"]) ?? "";
        var found = new List<(string, string)> { (WholePage, "вся страница") };
        if (key.Length == 0) return found;
        var html = Records.Text(doc.Data["pages"][key]?["html"]);         // открыта в дизайнере — берём то, что сейчас в нём
        if (html is null)
            try { html = project is not null ? File.ReadAllText(Path.Combine(project, key)) : ""; }
            catch (IOException) { html = ""; }
        foreach (Match m in PageElement().Matches(html))
        {
            var (tag, name, text) = (m.Groups[1].Value, m.Groups[2].Value, Spaces().Replace(m.Groups[3].Value, " ").Trim());
            found.Add((name, $"{name}  ·  {tag}" + (text.Length > 0 ? $" «{text}»" : "")));
        }
        return found;
    }

    /// <summary>[(значение, как показать[, база])] для полей-списков; null — у этого вида поля своего списка нет.</summary>
    public List<string[]>? Choices(Document doc, string? project, string id, string kind, string component = "MeshRenderer", string field = "Materials", int row = -1)
    {
        switch (kind)
        {
            case "clip":
                return [["", ""], .. (project is null ? [] : ProjectClips.InProject(project)).Select(c => new[] { c, ProjectClips.Title(c) })];
            case "bone" or "bones":
                var depth = new Dictionary<string, int>();
                foreach (var (bone, parent) in BonesNear(doc.Data["scene"], id, project)) depth[bone] = (parent is not null && depth.TryGetValue(parent, out var d) ? d : -1) + 1;
                return [["", ""], .. depth.Select(b => new[] { b.Key, new string(' ', 3 * b.Value) + b.Key })];     // отступ — как дерево костей
            case "materials":
                var mesh = materials.MeshOf(doc, project, id, component, field, row);
                return mesh.Count == 0 ? [] : [.. materials.Slots(doc, project, mesh).Select(s => new[] { s.Key, s.Base, s.Name })];
            case "shapes":
                return [.. ShapesOf(doc.Data["scene"], id, project).Select(n => new[] { n, n })];
            case "page_element":
                return [.. PageElements(doc, project, id).Select(p => new[] { p.Value, p.Title })];
            case "audio_group":
                return [.. AudioMixer.Names(doc.Data["mixer"]).Select(n => new[] { n, n })];
            default:
                return null;
        }
    }
}

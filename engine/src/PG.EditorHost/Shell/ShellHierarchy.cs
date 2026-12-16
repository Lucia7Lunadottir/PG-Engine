using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Editor;
using PG.Editor.Core;

namespace PG.EditorHost.Shell;

/// <summary>
/// Окно «Объекты» (иерархия) в хозяине окон — перенос с editor app/hierarchy.py и remote_hierarchy.py, плюс общие вопросы
/// о сцене из remote_edits.py (selection, select, exists, rename, delete, set_active, set_parent). Всё через документ: Ctrl+Z.
/// </summary>
public sealed class ShellHierarchy(ShellScene scene)
{
    /// <summary>Компонент → (значок, цвет): у объекта значок первого подходящего сверху (как widgets/component_icons.py).</summary>
    private static readonly (string Component, string Icon, string Color)[] Icons =
    [
        ("Camera", "camera", "#5c9ded"), ("VirtualCamera", "camera", "#45b8ac"), ("TargetGroup", "crowd", "#45b8ac"), ("CameraManager", "camera", "#b07ee0"),
        ("CameraPath", "transform", "#45b8ac"), ("ImpulseSource", "sparkle", "#e8925a"), ("Light", "light", "#e0b030"), ("Sky", "sky", "#5c9ded"),
        ("VolumetricFog", "fog", "subtext"), ("PostProcessing", "sparkle", "#b07ee0"), ("Terrain", "terrain", "#5fb56a"), ("ParticleSystem", "sparkle", "#e8925a"),
        ("VisualEffect", "sparkle", "#b07ee0"), ("LightProbes", "light", "#f0c94a"), ("UiDocument", "grid", "#b07ee0"), ("NavMesh", "grid", "#5cb0f0"),
        ("NavAgent", "hero", "#5cb0f0"), ("NavObstacle", "zone", "#5cb0f0"), ("Grass", "tree", "#8fc24f"), ("Trees", "tree", "#5fa36a"), ("Scatter", "tree", "#9a8f6a"),
        ("TerrainSpline", "terrain", "#c9a46a"), ("Water", "fog", "#4fb3d9"), ("GroundTracks", "terrain", "#c9b48a"), ("LightZone", "zone", "#e0b030"),
        ("Crowd", "crowd", "#e8925a"), ("ThirdPersonMovement", "hero", "#5fb56a"), ("FirstPersonMovement", "hero", "#5fb56a"), ("CharacterController", "hero", "#5fb56a"),
        ("GravityCharacter", "hero", "#5fb56a"), ("JumpController", "hero", "#5fb56a"), ("DashController", "hero", "#5fb56a"), ("FlyController", "hero", "#5fb56a"),
        ("MovementCameraFOV", "hero", "#5fb56a"), ("Canvas", "scene", "#8bd5ca"), ("Button", "select", "#f0b45a"), ("Slider", "scale", "#f0b45a"), ("Toggle", "select", "#f0b45a"),
        ("InputField", "key", "#f0b45a"), ("Dropdown", "list", "#f0b45a"), ("ScrollRect", "list", "#f0b45a"), ("HorizontalLayoutGroup", "align", "#8bd5ca"),
        ("VerticalLayoutGroup", "list", "#8bd5ca"), ("GridLayoutGroup", "grid", "#8bd5ca"), ("Image", "image", "#7fb0f0"), ("Text", "script", "#e6e0d0"),
        ("RectTransform", "transform", "#8bd5ca"), ("AudioSource", "audio", "#e8925a"), ("MusicZone", "audio", "#b08ae0"), ("ReverbZone", "audio", "#6fb0d8"),
        ("MeshRenderer", "cube", "text"), ("Door", "collider", "#c9822f"), ("Joint", "body", "#c9822f"), ("Material", "material", "#b07ee0"), ("Model", "mesh", "#5c9ded"),
    ];

    private string? dragged;
    private string pointed = "";
    private Document Doc => scene.Doc;
    private JsonObject Scene => Doc.Data["scene"];

    public void Teach(ShellAnswers answers)
    {
        answers.On("hierarchy", _ => new { rows = Rows(), selection = Selected(), bones = new { entity = "", names = Array.Empty<object>(), chosen = "" }, pointed, prefab = "" });
        answers.On("entity_icons", _ => Scene.ToDictionary(e => e.Key, e => Icon(e.Value!.AsObject())));
        answers.On("hierarchy_select", w => { Doc.Select("scene", Ids(w).Where(Scene.ContainsKey)); return null; });
        answers.On("hierarchy_focus", _ => null);         // «показать в сцене» — когда у хозяина будет «Сцена» (шаг 5)
        answers.On("hierarchy_rename", w => { Rename(ShellAnswers.Text(w, "id"), ShellAnswers.Text(w, "name"), "edit.rename"); return null; });
        answers.On("hierarchy_drop", w =>
        {
            var place = ShellAnswers.Text(w, "place");
            if (place is not ("into" or "above" or "below")) throw new EditorException("place is into, above or below");
            var target = ShellAnswers.Text(w, "target");
            SceneOps.Reparent(Doc, Ids(w).Where(Scene.ContainsKey), target.Length > 0 ? target : null, place);
            return null;
        });
        answers.On("hierarchy_drag", w => { dragged = string.Join(",", Ids(w)); return null; });
        answers.On("prefab_close", _ => false);
        answers.On("selection", _ => Selected().Where(i => !(Scene[i]!["folder"] is JsonValue f && (bool)f)).ToList());
        answers.On("select", w => { Doc.Select("scene", Ids(w).Where(Scene.ContainsKey)); return null; });
        answers.On("exists", w => Scene.ContainsKey(ShellAnswers.Text(w, "id")));
        answers.On("rename", w => { Rename(ShellAnswers.Text(w, "id"), ShellAnswers.Text(w, "name"), "agent"); return null; });
        answers.On("delete", w => { Doc.Delete("agent", "scene", [Entity(ShellAnswers.Text(w, "id"))]); return null; });
        answers.On("set_active", w => { Doc.Patch("agent", "scene", Entity(ShellAnswers.Text(w, "id")), ["active"], ShellAnswers.Flag(w, "active")); return null; });
        answers.On("set_parent", w =>
        {
            var parent = ShellAnswers.Text(w, "parent");
            SceneOps.Reparent(Doc, [Entity(ShellAnswers.Text(w, "id"))], parent.Length > 0 ? Entity(parent) : null, "into");
            return null;
        });
    }

    private string Entity(string id) => Scene.ContainsKey(id) ? id : throw new EditorException($"no entity {id}");

    private void Rename(string id, string name, string text)
    {
        Entity(id);
        if (name.Trim().Length > 0) Doc.Patch(text, "scene", id, ["name"], name.Trim());
    }

    private List<string> Selected() => [.. Doc.Selection["scene"].Where(Scene.ContainsKey)];

    private static IEnumerable<string> Ids(Dictionary<string, object?> with) => with.GetValueOrDefault("ids") switch
    {
        JsonElement { ValueKind: JsonValueKind.Array } json => json.EnumerateArray().Select(e => e.GetString() ?? ""),
        IEnumerable<string> list => list,
        System.Collections.IEnumerable any and not string => any.Cast<object?>().Select(o => o?.ToString() ?? ""),
        _ => [],
    };

    /// <summary>Включён сам и все родители: только тогда объект есть в игре.</summary>
    private bool Working(string? id)
    {
        var seen = new HashSet<string>();
        for (; id is not null && Scene[id] is JsonObject e && seen.Add(id); id = Records.Text(e["parent"]) is { Length: > 0 } p ? p : null)
            if (e["active"] is JsonValue a && !(bool)a) return false;
        return true;
    }

    private static string Icon(JsonObject e)
    {
        if (e["folder"] is JsonValue f && (bool)f) return ShellIcons.File("folder", "subtext");
        if (e.ContainsKey("source")) return ShellIcons.File("prefab", "#5c9ded");
        var components = e["components"] as JsonObject ?? [];
        var (_, icon, color) = Icons.FirstOrDefault(i => components.ContainsKey(i.Component));      // в таблице только «главные»: как _PLAIN у Python
        return ShellIcons.File(icon ?? "cube", color ?? "text");
    }

    private List<object> Rows() =>
        [.. Doc.Ordered("scene").Select(r => (object)new
        {
            id = r.Id, name = Records.Text(r.Record["name"]) ?? "", parent = Records.Text(r.Record["parent"]) ?? "", working = Working(r.Id),
            folder = r.Record["folder"] is JsonValue f && (bool)f, prefab = r.Record.ContainsKey("source"), icon = Icon(r.Record),
        })];
}

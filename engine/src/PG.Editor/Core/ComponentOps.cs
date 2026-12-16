using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Что можно сделать с компонентом (перенос с editor core/component_ops.py): выключить, добавить, убрать, сбросить,
/// переставить, скопировать. Выключенные перечислены в записи объекта: "off": ["RigidBody"] — значения целы, движок их не видит.
/// </summary>
public static class ComponentOps
{
    private static readonly HashSet<string> NeverOff = ["Transform"];

    public const string ClipKind = "pg-component";

    private static JsonObject Scene(Document doc) => doc.Data["scene"];

    private static List<string> Off(JsonObject item) => item["off"] is JsonArray a ? [.. a.Select(n => (string)n!)] : [];

    public static bool IsOn(JsonObject item, string name) => !Off(item).Contains(name);

    /// <summary>Копия записи без off, потом off в конце (как {**без off, **{"off": …}} у Python), потом поправка.</summary>
    private static JsonObject WithOff(JsonObject item, List<string> off)
    {
        var result = new JsonObject();
        foreach (var (k, v) in item)
            if (k != "off") result[k] = v?.DeepClone();
        if (off.Count > 0) result["off"] = new JsonArray([.. off.Select(n => (JsonNode)n)]);
        return result;
    }

    /// <summary>Включить или выключить компонент у объектов (галочка карточки). Transform не выключается.</summary>
    public static void Switch(Document doc, IEnumerable<string> ids, string name, bool on)
    {
        var scene = Scene(doc);
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var i in ids)
        {
            if (scene[i] is not JsonObject item || item["components"] is not JsonObject c || !c.ContainsKey(name) || NeverOff.Contains(name)) continue;
            var off = Off(item).Where(n => n != name).ToList();
            if (!on) off.Add(name);
            off.Sort(StringComparer.Ordinal);
            changes[i] = WithOff(item, off);
        }
        doc.Edit("component.switch", "scene", changes);
    }

    /// <summary>Добавить компонент объектам, у которых его ещё нет, — вместе с тем, что ему нужно.</summary>
    public static void Add(Document doc, SchemaRules rules, IEnumerable<string> ids, string name)
    {
        var scene = Scene(doc);
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var i in ids)
        {
            var item = doc.Copy("scene", i);
            var owned = (JsonObject)item["components"]!;
            if (owned.ContainsKey(name)) continue;
            foreach (var n in new[] { name }.Concat(rules.Needs(name)).Where(n => !owned.ContainsKey(n)).ToList())
                owned[n] = rules.Defaults(n);
            changes[i] = item;
        }
        doc.Edit("add component", "scene", changes);
    }

    /// <summary>Убрать компонент у объектов (пункт «Убрать компонент» в меню карточки).</summary>
    public static void Remove(Document doc, IEnumerable<string> ids, string name)
    {
        var scene = Scene(doc);
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var i in ids.Where(scene.ContainsKey))
        {
            var item = (JsonObject)scene[i]!;
            var result = WithOff(item, Off(item).Where(n => n != name).ToList());
            ((JsonObject)result["components"]!).Remove(name);
            changes[i] = result;
        }
        doc.Edit("inspector.remove_component", "scene", changes);
    }

    /// <summary>Подменить значения; те, что не показывают (высоты ландшафта), остаются.</summary>
    public static void Write(Document doc, IEnumerable<string> ids, string name, JsonObject values)
    {
        var scene = Scene(doc);
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var i in ids)
        {
            if (scene[i]?["components"]?[name] is not JsonObject) continue;
            var item = doc.Copy("scene", i);
            var part = (JsonObject)item["components"]![name]!;
            foreach (var (k, v) in values) part[k] = v?.DeepClone();
            changes[i] = item;
        }
        doc.Edit("change", "scene", changes);
    }

    /// <summary>Все поля компонента — к значениям по умолчанию (как Reset в Unity), кроме скрытых.</summary>
    public static void Reset(Document doc, SchemaRules rules, IEnumerable<string> ids, string name) => Write(doc, ids, name, rules.Defaults(name, withHidden: false));

    /// <summary>Выше или ниже в списке; Transform всегда первый.</summary>
    public static void Move(Document doc, IEnumerable<string> ids, string name, int step)
    {
        var scene = Scene(doc);
        var changes = new Dictionary<string, JsonObject?>();
        foreach (var i in ids)
        {
            var item = (JsonObject)scene[i]!;
            var parts = (JsonObject)item["components"]!;
            var names = parts.Select(p => p.Key).ToList();
            int at = names.IndexOf(name), to = at + step;
            if (!(0 < to && to < names.Count && at > 0)) continue;
            (names[at], names[to]) = (names[to], names[at]);
            var result = (JsonObject)item.DeepClone();
            var moved = new JsonObject();
            foreach (var n in names) moved[n] = parts[n]?.DeepClone();
            result["components"] = moved;
            changes[i] = result;
        }
        if (changes.Count > 0) doc.Edit("component.move", "scene", changes, force: true);
    }

    /// <summary>Компонент текстом для буфера обмена (Copy Component).</summary>
    public static string ToText(JsonObject item, string name) =>
        PyJson.Line(new JsonObject { [ClipKind] = name, ["values"] = item["components"]![name]!.DeepClone() });

    /// <summary>Значения из буфера обмена для такого же компонента (только видимые поля) или null.</summary>
    public static JsonObject? FromText(SchemaRules rules, string text, string name)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject raw || (string?)raw[ClipKind] != name || !rules.Knows(name)) return null;
            var known = rules.Shown(name).ToHashSet();
            var result = new JsonObject();
            foreach (var (k, v) in rules.FillComponent(name, raw["values"]))
                if (known.Contains(k)) result[k] = v?.DeepClone();
            return result;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}

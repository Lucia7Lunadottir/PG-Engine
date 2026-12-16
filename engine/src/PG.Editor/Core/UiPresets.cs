using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Готовые элементы интерфейса, как в меню UI (перенос с editor core/ui_presets.py). Элемент — дерево (имя, компоненты,
/// дети); «@Имя» в поле-ссылке — ребёнок с этим именем. Холста нет — сначала он. И перевод интерфейса старых сцен.
/// </summary>
public sealed class UiPresets(SchemaRules rules)
{
    /// <summary>Дерево → {id: запись}; первый — корень.</summary>
    private Dictionary<string, JsonObject> RecordsOf(JsonArray spec, string? parent, double order, bool whole)
    {
        var (name, parts, children) = ((string)spec[0]!, spec[1]!.Map(), spec[2]!.AsArray());
        var root = Document.NewId();
        var components = new JsonObject();
        foreach (var (c, values) in Records.Merge(new JsonObject { ["Transform"] = new JsonObject() }, parts)) components[c] = Records.Merge(rules.Defaults(c), values!.Map());
        var result = new Dictionary<string, JsonObject>
        {
            [root] = new JsonObject { ["name"] = name, ["parent"] = parent, ["active"] = true, ["folder"] = false, ["order"] = Document.OrderValue(order, whole), ["components"] = components },
        };
        var named = new Dictionary<string, string>();
        int n = 0;
        foreach (var child in children)
        {
            var own = RecordsOf(child!.AsArray(), root, order + n + 1, whole);
            named[(string)child[0]!] = own.Keys.First();
            foreach (var (k, v) in own) result[k] = v;
            n++;
        }
        foreach (var (_, values) in components)
            foreach (var (field, value) in values!.Map().ToList())
                if (Records.Text(value) is { } text && text.StartsWith('@')) values![field] = named.GetValueOrDefault(text[1..], "");
        return result;
    }

    /// <summary>Button, Button 2, Button 3…: по имени элемент ищут из кода.</summary>
    public static string FreeName(Document doc, string name, string? parent)
    {
        var taken = doc.Data["scene"].Where(e => Records.Text(e.Value!["parent"]) == parent).Select(e => Records.Text(e.Value!["name"])).ToHashSet();
        var result = name;
        for (int n = 2; taken.Contains(result); n++) result = $"{name} {n}";
        return result;
    }

    private static List<string> Canvases(JsonObject scene) =>
        [.. scene.Where(e => e.Value!["components"]!.AsObject().ContainsKey(Rects.Canvas)).OrderBy(e => Section.Number(e.Value!["order"]) ?? 0).Select(e => e.Key)];

    /// <summary>Создать элемент в parent или в выделенном; холста нет — сначала он. Одна отмена на всё.</summary>
    public string Create(Document doc, string preset, string? parent = null, JsonObject? values = null)
    {
        var scene = doc.Data["scene"];
        var changes = new Dictionary<string, JsonObject>();
        bool whole = doc.WholeOrders("scene");
        if (preset != "canvas")
        {
            var chosen = parent ?? doc.Selection["scene"].LastOrDefault();
            parent = chosen is not null && scene.ContainsKey(chosen) && Rects.CanvasOf(scene, chosen) is not null ? chosen : Canvases(scene).FirstOrDefault();
            if (parent is null)
            {
                changes = RecordsOf(Presets.Elements["canvas"]!.AsArray(), null, doc.NextOrder("scene"), whole);
                parent = changes.Keys.First();
            }
            else if (!Rects.IsElement((JsonObject)scene[parent]!)) parent = Rects.CanvasOf(scene, parent);
        }
        var made = RecordsOf(Presets.Elements[preset]!.AsArray(), parent, doc.NextOrder("scene") + changes.Count, whole);
        var root = made.Keys.First();
        made[root]["name"] = FreeName(doc, (string)made[root]["name"]!, parent);
        foreach (var (component, fields) in values ?? [])
            foreach (var (k, v) in fields!.Map()) made[root]["components"]![component]![k] = v?.DeepClone();
        var all = new Dictionary<string, JsonObject?>();
        foreach (var (k, v) in changes) all[k] = v;
        foreach (var (k, v) in made) all[k] = v;
        doc.Edit("edit.create", "scene", all);
        doc.Select("scene", [root]);
        return root;
    }

    // --- старый холст -------------------------------------------------------------------------------
    /// <summary>До 08.12.2026 интерфейс лежал отдельно от сцены (раздел ui). Переводим его в объекты: {id: запись}.</summary>
    public static JsonObject FromOld(JsonObject items, int nextOrder)
    {
        var result = new JsonObject();
        if (items.Count == 0) return result;
        var canvas = Document.NewId();
        result[canvas] = Entity("Canvas", null, nextOrder, new JsonObject { ["RectTransform"] = new JsonObject(), ["Canvas"] = new JsonObject { ["Reference"] = new JsonArray(1280.0, 800.0), ["Match"] = 1.0 } });
        foreach (var (id, node) in items)
        {
            if (node is not JsonObject old || Records.Text(old["type"]) is not { } type || !Old.ContainsKey(type)) continue;
            var parent = Records.Text(old["parent"]);
            var parts = Records.Merge(new JsonObject { ["RectTransform"] = OldRect(old) }, Old[type](old));
            var name = Records.Text(old["name"]) is { Length: > 0 } n ? n : type;
            var item = Entity(name, parent is not null && items.ContainsKey(parent) ? parent : canvas, JsonValue.Create(nextOrder + 1 + Num(old["order"], 0)), parts);
            item["active"] = !(old["active"] is JsonValue a && a.GetValueKind() == System.Text.Json.JsonValueKind.False);
            result[id] = item;
            if (type == "Button")
                result[Document.NewId()] = Entity("Text", id, 0, new JsonObject
                {
                    ["RectTransform"] = new JsonObject { ["AnchorMin"] = new JsonArray(0.0, 0.0), ["AnchorMax"] = new JsonArray(1.0, 1.0), ["Size"] = new JsonArray(-0.0, -0.0), ["Position"] = new JsonArray(0.0, 0.0) },
                    ["Text"] = OldText(old),
                });
        }
        return result;
    }

    private static double Num(JsonNode? n, double fallback) => n is null ? fallback : Section.Number(n) ?? (Records.Text(n) is { Length: > 0 } s ? double.Parse(s, System.Globalization.CultureInfo.InvariantCulture) : fallback);

    private static JsonObject Entity(string name, string? parent, JsonNode order, JsonObject parts) => new()
        { ["name"] = name, ["parent"] = parent, ["active"] = true, ["folder"] = false, ["order"] = order, ["components"] = Records.Merge(new JsonObject { ["Transform"] = new JsonObject() }, parts) };

    private static JsonObject OldRect(JsonObject old)
    {
        static (double, double, double, double) Axis(string anchor, double offset, double size, string far) => anchor switch
        {
            "Stretch" => (0, 1, 0, -2 * offset),
            "Center" => (.5, .5, offset, size),
            _ => anchor == far ? (1, 1, -(offset + size / 2), size) : (0, 0, offset + size / 2, size),
        };
        double N(string k) => old[k] is { } v && (Section.Number(v) is not (null or 0) || Records.Text(v) is { Length: > 0 }) ? Num(v, 0) : 0;
        var (ax, bx, px, w) = Axis(Records.Text(old["anchor_x"]) ?? "Left", N("x"), N("w"), "Right");
        var anchorY = Records.Text(old["anchor_y"]) ?? "Top";
        var (ay, by, py, h) = Axis(anchorY switch { "Top" => "Bottom", "Bottom" => "Top", _ => anchorY }, N("y"), N("h"), "Bottom");     // у старого холста ось вниз, у нового вверх
        return new JsonObject
        {
            ["AnchorMin"] = new JsonArray(ax, ay), ["AnchorMax"] = new JsonArray(bx, by), ["Pivot"] = new JsonArray(.5, .5),
            ["Position"] = new JsonArray(px, Records.Text(old["anchor_y"]) == "Center" ? -py : py), ["Size"] = new JsonArray(w, h),
        };
    }

    private static JsonObject OldImage(JsonObject o) => new()
        { ["Color"] = o["color"]?.DeepClone() ?? "#ffffff", ["Alpha"] = Num(o["opacity"], 1), ["Radius"] = Num(o["radius"], 0), ["Sprite"] = o["source"]?.DeepClone() ?? "" };

    private static JsonObject OldText(JsonObject o) => new()
    {
        ["Value"] = o["text"]?.DeepClone() ?? "", ["FontSize"] = Num(o["font_size"], 24), ["Color"] = o["text_color"]?.DeepClone() ?? "#ffffff",
        ["Bold"] = o["bold"] is JsonValue b && (b.GetValueKind() == System.Text.Json.JsonValueKind.True || Section.Number(b) is not (null or 0) || Records.Text(b) is { Length: > 0 }),
    };

    private static readonly Dictionary<string, Func<JsonObject, JsonObject>> Old = new()
    {
        ["Empty"] = _ => [], ["Panel"] = o => new() { ["Image"] = OldImage(o) }, ["Image"] = o => new() { ["Image"] = OldImage(o) }, ["Text"] = o => new() { ["Text"] = OldText(o) },
        ["Button"] = o => new() { ["Image"] = OldImage(o), ["Button"] = new JsonObject { ["OnClick"] = o["on_click"]?.DeepClone() ?? new JsonArray() } },
        ["ProgressBar"] = o => new() { ["Image"] = Records.With(OldImage(o), ("Type", "Filled"), ("FillAmount", Num(o["value"], 1))) },
    };
}

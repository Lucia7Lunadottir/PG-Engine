using System.Text.Json.Nodes;

namespace PG.Editor.Core;

/// <summary>
/// Правила раздела документа (перенос с editor core/sections.py): как удалять, копировать и чинить свои записи.
/// Новый раздел = новый класс + строка в <see cref="Sections.All"/>; Document при этом не меняется.
/// </summary>
public abstract class Section
{
    /// <summary>Хранить ли раздел внутри файла сцены.</summary>
    public virtual bool InSceneFile => true;

    /// <summary>Что из раздела пишется в файл сцены.</summary>
    public virtual JsonObject Saved(JsonObject items) => items;

    /// <summary>Что ещё исчезнет вместе с ids.</summary>
    public virtual HashSet<string> WithDependents(JsonObject items, IEnumerable<string> ids) => [.. ids];

    /// <summary>Копии записей: (новые записи, старый id → новый).</summary>
    public abstract (JsonObject Copies, Dictionary<string, string> Mapping) Clone(JsonObject items, IReadOnlyList<string> ids, Func<string> makeId);

    /// <summary>Проверить и починить записи из файла. Нельзя — <see cref="FormatException"/>.</summary>
    public abstract void Repair(JsonObject items, IRecordRules rules);

    protected static JsonObject Obj(JsonNode? node) => node as JsonObject ?? throw new FormatException("record is not an object");

    protected static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>
    /// Число записи, откуда бы оно ни пришло: из файла (JsonElement) или из кода (int, long, double…). TryGetValue&lt;double&gt;
    /// у числа, созданного из int, отвечает false — поэтому через запись числа.
    /// </summary>
    public static double? Number(JsonNode? node) =>
        node is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number
            ? double.Parse(v.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture) : null;
}

/// <summary>Объекты сцены: удаляются и копируются вместе с детьми; из файла чинится всё, что могло испортиться.</summary>
public sealed class SceneSection : Section
{
    public override HashSet<string> WithDependents(JsonObject items, IEnumerable<string> ids)
    {
        var result = new HashSet<string>(ids);
        for (bool grew = true; grew;)
        {
            var more = items.Where(e => Text(Obj(e.Value)["parent"]) is { } p && result.Contains(p) && !result.Contains(e.Key)).Select(e => e.Key).ToList();
            result.UnionWith(more);
            grew = more.Count > 0;
        }
        return result;
    }

    public override (JsonObject, Dictionary<string, string>) Clone(JsonObject items, IReadOnlyList<string> ids, Func<string> makeId)
    {
        var mapping = WithDependents(items, ids).Where(items.ContainsKey).ToDictionary(i => i, _ => makeId());
        var copies = new JsonObject();
        foreach (var (old, fresh) in mapping)
        {
            var item = Obj(items[old]!.DeepClone());
            if (Text(item["parent"]) is { } parent && mapping.TryGetValue(parent, out var newParent)) item["parent"] = newParent;
            copies[fresh] = item;
        }
        return (copies, mapping);
    }

    public override void Repair(JsonObject items, IRecordRules rules)
    {
        foreach (var (_, node) in items)
        {
            var item = Obj(node);
            FillBasics(item);
            DropBadLinks(item);
            rules.Migrate(item);
            RepairSwitchedOff(item);
            RepairComponents(item, rules);
        }
        foreach (var (start, node) in items) BreakBadParent(items, start, Obj(node));
    }

    /// <summary>Родитель, включён, порядок, папка — если в файле их нет; имя — всегда строкой.</summary>
    private static void FillBasics(JsonObject item)
    {
        if (!item.ContainsKey("parent")) item["parent"] = null;
        if (!item.ContainsKey("active")) item["active"] = true;
        if (!item.ContainsKey("order")) item["order"] = 0;
        if (!item.ContainsKey("folder")) item["folder"] = false;
        if (!item.TryGetPropertyValue("name", out var name)) throw new FormatException("object without name");
        if (Text(name) is null) item["name"] = name?.ToJsonString() ?? "None";
        if (item["components"] is not JsonObject) throw new FormatException("object without components");
    }

    /// <summary>Связь с префабом, слой и теги неверного вида — убрать (объект останется, без них).</summary>
    private static void DropBadLinks(JsonObject item)
    {
        if (item.TryGetPropertyValue("source", out var source) && source is not null
            && !(source is JsonObject s && Text(s["prefab"]) is not null && Text(s["id"]) is not null)) item.Remove("source");
        if (item.TryGetPropertyValue("layer", out var layer) && Text(layer) is null) item.Remove("layer");
        if (item.TryGetPropertyValue("tags", out var tags) && !(tags is JsonArray list && list.All(t => Text(t) is not null))) item.Remove("tags");
    }

    /// <summary>Список выключенных компонентов: только те, что у объекта есть, без Transform, по алфавиту.</summary>
    private static void RepairSwitchedOff(JsonObject item)
    {
        if (!item.TryGetPropertyValue("off", out var off)) return;
        item.Remove("off");
        if (off is not JsonArray list) return;
        var components = Obj(item["components"]);
        var kept = list.Select(Text).OfType<string>().Where(n => components.ContainsKey(n) && n != "Transform").Order(StringComparer.Ordinal).ToList();
        if (kept.Count > 0) item["off"] = new JsonArray([.. kept.Select(k => (JsonNode)k)]);
    }

    /// <summary>Transform у каждого объекта (кроме папки); известные компоненты — в новый вид и с полями по умолчанию.</summary>
    private static void RepairComponents(JsonObject item, IRecordRules rules)
    {
        var components = Obj(item["components"]);
        if (!(item["folder"] is JsonValue f && f.TryGetValue<bool>(out var folder) && folder) && !components.ContainsKey("Transform"))
            components["Transform"] = new JsonObject();
        foreach (var name in components.Select(c => c.Key).ToList())
            if (rules.Component(name, components[name]) is { } fixedValues) components[name] = fixedValues;
    }

    /// <summary>Потерянный родитель или круг: объект становится корневым.</summary>
    private static void BreakBadParent(JsonObject items, string start, JsonObject item)
    {
        var seen = new HashSet<string> { start };
        for (var parent = Text(item["parent"]); parent is not null; parent = Text(Obj(items[parent])["parent"]))
        {
            if (!items.ContainsKey(parent) || !seen.Add(parent))
            {
                item["parent"] = null;
                return;
            }
        }
    }
}

/// <summary>Копии встают чуть в стороне (узлы графа).</summary>
public abstract class ShiftedSection : Section
{
    public const int Shift = 24;

    public override (JsonObject, Dictionary<string, string>) Clone(JsonObject items, IReadOnlyList<string> ids, Func<string> makeId)
    {
        var mapping = ids.ToDictionary(i => i, _ => makeId());
        var copies = new JsonObject();
        foreach (var (old, fresh) in mapping)
        {
            var item = Obj(items[old]!.DeepClone());
            item["x"] = Coordinate(item["x"]) + Shift;
            item["y"] = Coordinate(item["y"]) + Shift;
            copies[fresh] = item;
        }
        return (copies, mapping);
    }

    protected static double Coordinate(JsonNode? node) => Number(node) ?? throw new FormatException("not a number");
}

/// <summary>Узлы и провода графа (Shader Graph, VFX Graph, «Логика»). Провод — тоже запись: type "link", from и to.</summary>
public sealed class GraphSection(string section) : ShiftedSection
{
    private static bool IsLink(JsonObject item) => Text(item["type"]) == "link";

    private static (string Node, string Port) End(JsonNode? end) => end is JsonArray a && a.Count == 2 && Text(a[0]) is { } n && Text(a[1]) is { } p ? (n, p) : throw new FormatException("bad link end");

    /// <summary>Графы из своих файлов живут в этих файлах.</summary>
    public override JsonObject Saved(JsonObject items)
    {
        var kept = new JsonObject();
        foreach (var (id, node) in items)
            if (!(Obj(node)["file"] is { } file && (Text(file) is { Length: > 0 } || file is JsonValue v && v.TryGetValue<bool>(out var b) && b))) kept[id] = node!.DeepClone();
        return kept;
    }

    public override HashSet<string> WithDependents(JsonObject items, IEnumerable<string> ids)
    {
        var result = new HashSet<string>(ids);
        var nodes = new HashSet<string>(result);
        foreach (var (id, node) in items)
            if (IsLink(Obj(node)) && (nodes.Contains(End(node!["from"]).Node) || nodes.Contains(End(node["to"]).Node))) result.Add(id);
        return result;
    }

    /// <summary>Копии узлов и проводов между ними (провод к нескопированному узлу не копируется).</summary>
    public override (JsonObject, Dictionary<string, string>) Clone(JsonObject items, IReadOnlyList<string> ids, Func<string> makeId)
    {
        var (copies, mapping) = base.Clone(items, [.. ids.Where(i => !IsLink(Obj(items[i])))], makeId);
        foreach (var (_, node) in items.ToList())
        {
            var item = Obj(node);
            if (!IsLink(item)) continue;
            var (from, to) = (End(item["from"]), End(item["to"]));
            if (!mapping.ContainsKey(from.Node) || !mapping.ContainsKey(to.Node)) continue;
            var copy = Obj(item.DeepClone());
            copy["from"] = new JsonArray(mapping[from.Node], from.Port);
            copy["to"] = new JsonArray(mapping[to.Node], to.Port);
            copies[makeId()] = copy;
        }
        return (copies, mapping);
    }

    /// <summary>
    /// Граф из файла: переименованные узлы — под новым именем, значения полей — по описанию узла, провода к пропавшим
    /// узлам или портам — убрать. Узел «Логики», которого нет, остаётся пустышкой (правила решают через LinkFits).
    /// </summary>
    public override void Repair(JsonObject items, IRecordRules rules)
    {
        foreach (var (_, node) in items)
        {
            var item = Obj(node);
            item["type"] = rules.NodeType(Text(item["type"]) ?? throw new FormatException("node without type"));
        }
        if (section == "logic")             // узел, которого нет: пустышка с кружками по его проводам — граф откроется, провода целы
        {
            var links = items.Select(e => Obj(e.Value)).Where(IsLink).ToList();
            foreach (var (id, node) in items)
            {
                var item = Obj(node);
                if (IsLink(item)) continue;
                rules.UnknownNode(section, Text(item["type"])!, links.Where(l => End(l["to"]).Node == id).Select(l => End(l["to"]).Port).Distinct(),
                    links.Where(l => End(l["from"]).Node == id).Select(l => End(l["from"]).Port).Distinct());
            }
        }
        foreach (var (_, node) in items)
        {
            var item = Obj(node);
            if (IsLink(item)) continue;
            item["x"] = Coordinate(item["x"]);
            item["y"] = Coordinate(item["y"]);
            if (rules.NodeValues(section, Text(item["type"])!, item["values"]) is { } values) item["values"] = values;
        }
        foreach (var id in items.Where(e => IsLink(Obj(e.Value)) && !LinkOk(items, Obj(e.Value), rules)).Select(e => e.Key).ToList())
            items.Remove(id);
    }

    private bool LinkOk(JsonObject items, JsonObject link, IRecordRules rules)
    {
        var (from, to) = (End(link["from"]), End(link["to"]));
        return items.ContainsKey(from.Node) && items.ContainsKey(to.Node) && rules.LinkFits(section, items, link);
    }
}

/// <summary>Образцы префабов, которые использует сцена: {путь: {root, items}}.</summary>
public sealed class PrefabSection : Section
{
    private static readonly SceneSection Scene = new();

    /// <summary>Образцы префабов не копируют: копируют объекты сцены, ссылающиеся на них.</summary>
    public override (JsonObject, Dictionary<string, string>) Clone(JsonObject items, IReadOnlyList<string> ids, Func<string> makeId) => ([], []);

    /// <summary>У каждого образца — ровно один корень, и это не папка. Иначе файл испорчен.</summary>
    public override void Repair(JsonObject items, IRecordRules rules)
    {
        foreach (var (_, node) in items)
        {
            var prefab = Obj(node);
            var inside = Obj(prefab["items"]);
            Scene.Repair(inside, rules);
            var roots = inside.Where(e => Obj(e.Value)["parent"] is null).Select(e => e.Key).ToList();
            var root = Text(prefab["root"]);
            if (roots.Count != 1 || roots[0] != root || Obj(inside[root!])["folder"] is JsonValue f && f.TryGetValue<bool>(out var folder) && folder)
                throw new FormatException("prefab must have one root");
        }
    }
}

/// <summary>Раздел, у записей которого свои файлы (материалы, анимации, страницы…): в сцену не пишется и из неё не читается.</summary>
public sealed class OwnFilesSection : Section
{
    public override bool InSceneFile => false;

    /// <summary>Не копируются: такие копируют файлом в «Проекте».</summary>
    public override (JsonObject, Dictionary<string, string>) Clone(JsonObject items, IReadOnlyList<string> ids, Func<string> makeId) => ([], []);

    public override void Repair(JsonObject items, IRecordRules rules) => items.Clear();
}

/// <summary>Имя раздела документа → его правила (порядок — как в Python: так же идут разделы в файле сцены).</summary>
public static class Sections
{
    public static IReadOnlyDictionary<string, Section> All { get; } = Make();

    private static Dictionary<string, Section> Make()
    {
        var all = new Dictionary<string, Section>();
        foreach (var name in new[] { "mixer", "texts", "data", "pages", "controllers", "clips", "models", "textures", "input", "materials" })
            all[name] = new OwnFilesSection();
        all["scene"] = new SceneSection();
        all["prefabs"] = new PrefabSection();
        foreach (var graph in new[] { "shader", "vfx", "logic" }) all[graph] = new GraphSection(graph);
        return all;
    }
}

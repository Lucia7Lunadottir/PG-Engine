using System.Text.Json.Nodes;
using static PG.Editor.Core.Records;

namespace PG.Editor.Core;

/// <summary>
/// Группы состояний аниматора, Sub-State Machine (перенос с editor core/anim/controller_groups.py). Группа лежит в
/// layer["groups"][id]: name, x, y, parent ("" — сам слой), default, behaviours. Стрелка может начинаться у состояния,
/// группы, any или «entry:группа», а вести к состоянию, группе или exit.
/// </summary>
public static class AnimGroups
{
    public const string Exit = "exit", Up = "up", Entry = "entry:";
    private const int Depth = 32;

    public static JsonObject Group(string name, double x = 0, double y = 0, string parent = "") =>
        new() { ["name"] = name, ["x"] = x, ["y"] = y, ["parent"] = parent, ["default"] = "", ["behaviours"] = new JsonArray() };

    private static JsonObject States(JsonObject one) => one["states"]!.Map();

    private static JsonObject Groups(JsonObject one) => one["groups"]!.Map();

    /// <summary>В какой группе лежит состояние или группа.</summary>
    public static string Home(JsonObject one, string key) =>
        States(one).ContainsKey(key) ? Text(States(one)[key]!["group"]) ?? "" : Text(Groups(one)[key]?["parent"]) ?? "";

    /// <summary>Группы от самого слоя до key включительно: ["", "air", "fall"].</summary>
    public static List<string> Chain(JsonObject one, string key)
    {
        var path = new List<string>();
        while (key.Length > 0 && !path.Contains(key) && path.Count < Depth)
        {
            path.Insert(0, key);
            key = Home(one, key);
        }
        return ["", .. path];
    }

    /// <summary>Чем состояние или группа видны внутри группы current: сами, группой, где лежат, или «снаружи» (up).</summary>
    public static string Shown(JsonObject one, string key, string current)
    {
        var path = Chain(one, key);
        int at = path.Take(path.Count - 1).ToList().IndexOf(current);
        return at < 0 ? Up : path[at + 1];
    }

    /// <summary>(начало, конец) стрелки внутри группы current или null, если её отсюда не видно.</summary>
    public static (string, string)? Ends(JsonObject one, JsonObject t, string current)
    {
        var start = Text(t["from"])!;
        string? a = start.StartsWith(Entry) ? (start[Entry.Length..] == current ? Entry : null) : start == AnimController.Any ? start : Shown(one, start, current);
        var to = Text(t["to"])!;
        string? b = to == Exit
            ? (!start.StartsWith(Entry) && start != AnimController.Any && Home(one, start) == current ? Exit : null)
            : Shown(one, to, current);
        return a is null || b is null || a == b || a == AnimController.Any && b == Up ? null : (a, b);
    }

    /// <summary>Оба конца стрелки существуют.</summary>
    public static bool Known(JsonObject one, JsonObject t)
    {
        bool Place(string? k) => k is not null && (States(one).ContainsKey(k) || Groups(one).ContainsKey(k));
        var (start, end) = (Text(t["from"]), Text(t["to"]));
        bool begins = Place(start) || start == AnimController.Any || start is not null && start.StartsWith(Entry) && (start == Entry || Groups(one).ContainsKey(start[Entry.Length..]));
        return begins && (Place(end) || end == Exit && Place(start));
    }

    /// <summary>После удаления: стрелки без концов и начала, которых больше нет.</summary>
    public static JsonObject Clean(JsonObject one)
    {
        bool Place(string? k) => k is not null && (States(one).ContainsKey(k) || Groups(one).ContainsKey(k));
        var groups = new JsonObject();
        foreach (var (i, g) in Groups(one))
            groups[i] = With(g!.Map(), ("default", Place(Text(g!["default"])) ? g["default"]!.DeepClone() : First(one, i)));
        var start = Place(Text(one["default"])) ? Text(one["default"])! : First(one, "") is { Length: > 0 } first ? first : States(one).Select(s => s.Key).FirstOrDefault() ?? "";
        return With(one, ("groups", groups), ("transitions", new JsonArray([.. one["transitions"]!.AsArray().Where(t => Known(one, t!.Map())).Select(t => t!.DeepClone())])),
            ("default", start));
    }

    private static string First(JsonObject one, string where) =>
        States(one).Select(s => s.Key).Concat(Groups(one).Select(g => g.Key)).FirstOrDefault(i => Home(one, i) == where) ?? "";

    public static (JsonObject Layer, string Id) Add(JsonObject one, JsonObject fresh)
    {
        var i = Document.NewId();
        return (With(one, ("groups", With(Groups(one), (i, fresh)))), i);
    }

    public static JsonObject Change(JsonObject one, string i, params (string Key, JsonNode? Value)[] values) =>
        With(one, ("groups", With(Groups(one), (i, With(Groups(one)[i]!.Map(), values)))));

    /// <summary>Сдвинуть состояние или группу.</summary>
    public static JsonObject Move(JsonObject one, string key, params (string Key, JsonNode? Value)[] values) =>
        States(one).ContainsKey(key) ? AnimController.SetState(one, key, values) : Change(one, key, values);

    /// <summary>Переложить в группу where.</summary>
    public static JsonObject PutInto(JsonObject one, string key, string where)
    {
        if (States(one).ContainsKey(key)) return AnimController.SetState(one, key, ("group", where));
        return Chain(one, where).Contains(key) ? one : Change(one, key, ("parent", where));
    }

    public static JsonObject SetDefault(JsonObject one, string where, string key) => where.Length > 0 ? Change(one, where, ("default", key)) : With(one, ("default", key));

    /// <summary>Сложить в новую группу. Возвращает слой и id группы.</summary>
    public static (JsonObject Layer, string Id) Gather(JsonObject one, IReadOnlyList<string> keys, string current, string name)
    {
        var items = keys.Select(k => (States(one)[k] ?? Groups(one)[k])!.Map()).ToList();
        var x = items.Select(i => i["x"]!).MinBy(n => Section.Number(n))!;
        var y = items.Select(i => i["y"]!).MinBy(n => Section.Number(n))!;
        var start = current.Length > 0 ? Text(Groups(one)[current]!["default"]) : Text(one["default"]);
        var group = Group(name, 0, 0, current);
        group["x"] = x.DeepClone();
        group["y"] = y.DeepClone();
        (one, var i) = Add(one, group);
        foreach (var key in keys) one = PutInto(one, key, i);
        var inner = start is not null && keys.Contains(start) ? start : keys[0];
        one = Change(one, i, ("default", inner));
        return (start is not null && keys.Contains(start) ? SetDefault(one, current, i) : one, i);
    }

    /// <summary>Разобрать группу: всё, что внутри, — наружу. Стрелки к группе ведут теперь к её первому состоянию.</summary>
    public static JsonObject Dissolve(JsonObject one, string i)
    {
        var gone = Groups(one)[i]!.Map();
        var parent = Home(one, i);
        foreach (var key in States(one).Select(s => s.Key).Concat(Groups(one).Select(g => g.Key)).Where(k => Home(one, k) == i).ToList())
            one = PutInto(one, key, parent);
        var start = Text(gone["default"]) ?? "";
        JsonNode Swap(JsonNode? key) => Text(key) == i ? start : key!.DeepClone();
        var links = new JsonArray([.. one["transitions"]!.AsArray().Where(t => Text(t!["from"]) != i && Text(t["from"]) != Entry + i)
            .Select(t => (JsonNode)With(t!.Map(), ("to", Swap(t!["to"]))))]);
        var groups = new JsonObject();
        foreach (var (k, g) in Groups(one)) if (k != i) groups[k] = With(g!.Map(), ("default", Swap(g!["default"])));
        return Clean(With(one, ("groups", groups), ("transitions", links), ("default", Swap(one["default"]))));
    }

    /// <summary>Убрать группу со всем, что внутри.</summary>
    public static JsonObject Remove(JsonObject one, string i)
    {
        var inside = States(one).Select(s => s.Key).Concat(Groups(one).Select(g => g.Key)).Where(k => Chain(one, k).Contains(i)).ToHashSet();
        var result = Merge(one);
        foreach (var kind in new[] { "states", "groups" })
        {
            var kept = new JsonObject();
            foreach (var (k, v) in one[kind]!.Map()) if (!inside.Contains(k)) kept[k] = v!.DeepClone();
            result[kind] = kept;
        }
        return Clean(result);
    }
}

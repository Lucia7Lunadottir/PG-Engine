using System.Text.Json;

namespace PG.Core.Animation;

/// <summary>Читает слой контроллера: состояния, группы, стрелки. Испорченное пропускает.</summary>
internal sealed class LayerReader(Controller controller, JsonElement json)
{
    private const string AnyState = "any", ExitNode = "exit", EntryPrefix = "entry:";

    private readonly Dictionary<string, int> stateIds = [], groupIds = new() { [""] = 0 };
    private readonly List<ControllerState> states = [];
    private readonly List<StateGroup> groups = [];

    public ControllerLayer Read()
    {
        var c = new ComponentReader(json);
        ReadGroups(c.Text("name", ""));
        foreach (var (id, value) in Items("states"))
        {
            stateIds[id] = states.Count;
            states.Add(controller.ReadState(value, groupIds.GetValueOrDefault(new ComponentReader(value).Text("group", ""))));
        }
        groups[0].Start = Find(c.Text("default", "")) ?? FirstIn(0);
        foreach (var (id, value) in Items("groups"))
            groups[groupIds[id]].Start = Find(new ComponentReader(value).Text("default", "")) ?? FirstIn(groupIds[id]);
        var any = ReadTransitions();
        var mask = json.ValueKind == JsonValueKind.Object && json.TryGetProperty("mask", out var m) && m.ValueKind == JsonValueKind.Array
            ? m.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToHashSet() : null;
        return new ControllerLayer(c.Text("name", ""), Math.Clamp(c.Float("weight", 1), 0, 1), mask, states, groups, any);
    }

    private void ReadGroups(string name)
    {
        var list = Items("groups").ToList();
        for (int i = 0; i < list.Count; i++) groupIds[list[i].Id] = i + 1;
        groups.Add(new StateGroup(name, -1));
        foreach (var (id, value) in list)
        {
            var c = new ComponentReader(value);
            int parent = groupIds.GetValueOrDefault(c.Text("parent", ""));
            groups.Add(new StateGroup(c.Text("name", ""), parent == groupIds[id] ? 0 : parent) { Scripts = Controller.ReadScripts(value) });
        }
    }

    private int FirstIn(int group)
    {
        int i = states.FindIndex(s => s.Group == group);
        return i >= 0 ? i : 0;
    }

    private int? Find(string id) => stateIds.TryGetValue(id, out int s) ? s : id.Length > 0 && groupIds.TryGetValue(id, out int g) ? Target.Group(g) : id == ExitNode ? Target.Exit : null;

    private List<Transition> ReadTransitions()
    {
        var any = new List<Transition>();
        var fromState = states.Select(_ => new List<Transition>()).ToArray();
        var fromGroup = groups.Select(_ => new List<Transition>()).ToArray();
        var entry = groups.Select(_ => new List<Transition>()).ToArray();
        foreach (var t in Controller.List(json, "transitions"))
        {
            var r = new ComponentReader(t);
            var from = r.Text("from", "");
            if (Find(r.Text("to", "")) is not { } to) continue;
            var transition = new Transition(to, controller.ReadConditions(t),
                t.TryGetProperty("exitTime", out var e) && e.ValueKind == JsonValueKind.Number ? e.GetSingle() : null,
                Math.Max(0, r.Float("duration", .25f)), r.Bool("fixed", true), r.Float("offset", 0))
            {
                ToSelf = r.Bool("toSelf", false),
            };
            if (from == AnyState) any.Add(transition);
            else if (from.StartsWith(EntryPrefix, StringComparison.Ordinal) && groupIds.TryGetValue(from[EntryPrefix.Length..], out int g))
                entry[g].Add(transition);
            else if (stateIds.TryGetValue(from, out int s)) fromState[s].Add(transition);
            else if (from.Length > 0 && groupIds.TryGetValue(from, out g)) fromGroup[g].Add(transition);
        }
        for (int i = 0; i < states.Count; i++) states[i].Out = fromState[i];
        for (int i = 0; i < groups.Count; i++) (groups[i].Out, groups[i].Entry) = (fromGroup[i], entry[i]);
        return any;
    }

    private IEnumerable<(string Id, JsonElement Value)> Items(string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var all) && all.ValueKind == JsonValueKind.Object
            ? all.EnumerateObject().Select(p => (p.Name, p.Value)) : [];
}

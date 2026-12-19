using System.Numerics;
using System.Text.Json;

namespace PG.Core.Animation;

/// <summary>
/// Читает .pgcontroller вида «Аниматор» на общем API графов (<c>PG.Game/Graphs/Animator/AnimatorGraph.cs</c>) в тот же
/// <see cref="Controller"/>, что и старый вид: параметры — поле графа, слои — "layers", состояния, группы, Entry,
/// Any State и Exit — узлы, переходы — провода с полями. Порядок состояний и переходов — как в файле.
/// </summary>
internal sealed class GraphControllerReader(JsonElement json)
{
    public const string Kind = "AnimatorGraph";

    public static bool Is(JsonElement json) => json.ValueKind == JsonValueKind.Object && new ComponentReader(json).Text("kind", "") == Kind;

    public Controller Read()
    {
        var values = new ComponentReader(json).Json("values");
        var parameters = Controller.List(values, "Parameters").Select(p => new ComponentReader(p)).Where(p => p.Text("Name", "").Length > 0)
            .Select(p => new Parameter(p.Text("Name", ""), Controller.Choice(p.Text("Type", ""), ParameterKind.Float), p.Float("Default", 0))).ToList();
        var bare = new Controller(parameters, []);
        var file = GraphFile.Read(new ComponentReader(json).Json("nodes"));
        return bare with { Layers = Controller.List(json, "layers").Select(layer => new GraphLayerReader(bare, layer, file).Read()).ToList() };
    }
}

/// <summary>Один слой вида «Аниматор»: узлы и провода этого слоя — в состояния, группы и стрелки.</summary>
internal sealed class GraphLayerReader(Controller controller, JsonElement layer, GraphFile file)
{
    private readonly Dictionary<string, int> stateIds = [];
    private readonly Dictionary<string, int> groupIds = new() { [""] = 0 };
    private readonly Dictionary<string, GraphFileNode> mine = [];
    private readonly List<GraphFileNode> order = [];          // узлы слоя в порядке файла: номера состояний и групп — по нему
    private readonly List<ControllerState> states = [];
    private readonly List<StateGroup> groups = [];

    public ControllerLayer Read()
    {
        var about = new ComponentReader(layer);
        var values = new ComponentReader(about.Json("values"));
        string id = about.Text("id", "");
        foreach (var node in file.Nodes.Where(node => new ComponentReader(node.Record).Text("layer", "") == id))
        {
            mine[node.Id] = node;
            order.Add(node);
        }
        ReadGroups(about.Text("name", ""));
        foreach (var node in Of("State"))
        {
            stateIds[node.Id] = states.Count;
            states.Add(ReadState(node));
        }
        groups[0].Start = Find(values.Text("Default", "")) ?? FirstIn(0);
        foreach (var node in Of("Group"))
            groups[groupIds[node.Id]].Start = Find(node.Values.Text("Default", "")) ?? FirstIn(groupIds[node.Id]);
        var any = ReadTransitions();
        var mask = values.Bool("Masked", false)
            ? Controller.List(about.Json("values"), "Mask").Where(bone => bone.ValueKind == JsonValueKind.String).Select(bone => bone.GetString()!).ToHashSet()
            : null;
        return new ControllerLayer(about.Text("name", ""), Math.Clamp(values.Float("Weight", 1), 0, 1), mask, states, groups, any);
    }

    private IEnumerable<GraphFileNode> Of(string type) => order.Where(node => node.Type == type);

    private int GroupOf(GraphFileNode node) => groupIds.GetValueOrDefault(new ComponentReader(node.Record).Text("group", ""));

    private void ReadGroups(string name)
    {
        var list = Of("Group").ToList();
        for (int index = 0; index < list.Count; index++)
            groupIds[list[index].Id] = index + 1;
        groups.Add(new StateGroup(name, -1));
        foreach (var node in list)
        {
            int parent = GroupOf(node);
            groups.Add(new StateGroup(node.Values.Text("Name", ""), parent == groupIds[node.Id] ? 0 : parent) { Scripts = Controller.ReadScripts(node.Record) });
        }
    }

    private ControllerState ReadState(GraphFileNode node)
    {
        var values = node.Values;
        var motions = values.List("Motions", motion => new MotionChild(motion.Text("Clip", ""), motion.Float("Threshold", 0), motion.Float("Speed", 1))
        {
            Place = new Vector2(motion.Float("X", 0), motion.Float("Y", 0)),
        });
        var names = new Controller.StateNames(values.Text("Name", ""), values.Text("Tree", ""), values.Text("Blend", ""), values.Text("BlendY", ""), values.Text("SpeedParameter", ""));
        return controller.MakeState(names, motions, values.Float("Speed", 1), Controller.ReadScripts(node.Record), GroupOf(node));
    }

    private int FirstIn(int group)
    {
        int index = states.FindIndex(state => state.Group == group);
        return index >= 0 ? index : 0;
    }

    /// <summary>Куда ведёт стрелка: номер состояния, группа или выход; null — такого узла в слое нет.</summary>
    private int? Find(string id)
    {
        if (stateIds.TryGetValue(id, out int state)) return state;
        if (id.Length > 0 && groupIds.TryGetValue(id, out int group)) return Target.Group(group);
        if (mine.TryGetValue(id, out var node) && node.Type == "Exit") return Target.Exit;
        return null;
    }

    private List<Transition> ReadTransitions()
    {
        var any = new List<Transition>();
        var fromState = states.Select(_ => new List<Transition>()).ToArray();
        var fromGroup = groups.Select(_ => new List<Transition>()).ToArray();
        var entry = groups.Select(_ => new List<Transition>()).ToArray();
        foreach (var wire in file.Wires)
        {
            if (!mine.TryGetValue(wire.FromNode, out var from) || Find(wire.ToNode) is not { } to)
                continue;
            var transition = ReadTransition(wire, to);
            if (from.Type == "AnyState") any.Add(transition);
            else if (from.Type == "Entry") entry[GroupOf(from)].Add(transition);
            else if (stateIds.TryGetValue(from.Id, out int state)) fromState[state].Add(transition);
            else if (groupIds.TryGetValue(from.Id, out int group) && group > 0) fromGroup[group].Add(transition);
        }
        for (int index = 0; index < states.Count; index++) states[index].Out = fromState[index];
        for (int index = 0; index < groups.Count; index++) (groups[index].Out, groups[index].Entry) = (fromGroup[index], entry[index]);
        return any;
    }

    private Transition ReadTransition(GraphFileWire wire, int to)
    {
        var values = wire.Values;
        var conditions = values.List("Conditions", condition => new Condition(controller.Find(condition.Text("Parameter", "")),
            Controller.Choice(condition.Text("Mode", ""), ConditionMode.If), condition.Float("Value", 0))).Where(condition => condition.Parameter >= 0).ToList();
        float? exitTime = values.Bool("HasExitTime", false) ? values.Float("ExitTime", .9f) : null;
        return new Transition(to, conditions, exitTime, Math.Max(0, values.Float("Duration", .25f)), values.Bool("Fixed", true), values.Float("Offset", 0))
        {
            ToSelf = values.Bool("ToSelf", false),
        };
    }
}

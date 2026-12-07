using System.Text.Json;

namespace PG.Core.Animation;

public enum ParameterKind { Float, Int, Bool, Trigger }

public enum ConditionMode { If, IfNot, Greater, Less, Equals, NotEqual }

public sealed record Parameter(string Name, ParameterKind Kind, float Default);

/// <summary>Условие перехода. Parameter — номер параметра.</summary>
public readonly record struct Condition(int Parameter, ConditionMode Mode, float Value);

/// <summary>Стрелка. ExitTime — доля клипа, после которой она срабатывает; null — сразу.</summary>
public sealed record Transition(int To, IReadOnlyList<Condition> Conditions, float? ExitTime, float Duration, bool Fixed, float Offset);

/// <summary>Клип состояния. В Blend Tree их несколько, у каждого свой порог параметра.</summary>
public sealed record MotionChild(string Clip, float Threshold, float Speed);

/// <summary>Состояние: «Стоит», «Бежит». Blend — номер параметра Blend Tree или −1.</summary>
public sealed record ControllerState(string Name, IReadOnlyList<MotionChild> Motions, int Blend, float Speed, int SpeedParameter)
{
    public IReadOnlyList<Transition> Out { get; set; } = [];
}

/// <summary>Слой. Mask — какие кости он двигает; null — все, что есть в клипах.</summary>
public sealed record ControllerLayer(string Name, float Weight, IReadOnlySet<string>? Mask, IReadOnlyList<ControllerState> States, int Start, IReadOnlyList<Transition> Any);

/// <summary>Контроллер анимаций, как Animator Controller в Unity: файл .pgcontroller.</summary>
public sealed record Controller(IReadOnlyList<Parameter> Parameters, IReadOnlyList<ControllerLayer> Layers)
{
    public int Find(string parameter)
    {
        for (int i = 0; i < Parameters.Count; i++)
            if (Parameters[i].Name == parameter) return i;
        return -1;
    }

    public IEnumerable<string> Clips => Layers.SelectMany(l => l.States).SelectMany(s => s.Motions).Select(m => m.Clip).Where(c => c.Length > 0).Distinct();

    public static Controller Read(JsonElement json)
    {
        var parameters = List(json, "parameters").Select(p => new ComponentReader(p)).Where(c => c.Text("name", "").Length > 0)
            .Select(c => new Parameter(c.Text("name", ""), Choice(c.Text("type", ""), ParameterKind.Float), c.Float("default", 0))).ToList();
        var bare = new Controller(parameters, []);
        return bare with { Layers = List(json, "layers").Select(bare.ReadLayer).ToList() };
    }

    private ControllerLayer ReadLayer(JsonElement json)
    {
        var c = new ComponentReader(json);
        var ids = new Dictionary<string, int>();
        var states = new List<ControllerState>();
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("states", out var all) && all.ValueKind == JsonValueKind.Object)
            foreach (var pair in all.EnumerateObject())
            {
                ids[pair.Name] = states.Count;
                states.Add(ReadState(pair.Value));
            }
        var any = new List<Transition>();
        var from = states.Select(_ => new List<Transition>()).ToArray();
        foreach (var t in List(json, "transitions"))
        {
            var r = new ComponentReader(t);
            if (!ids.TryGetValue(r.Text("to", ""), out int to)) continue;
            var transition = new Transition(to, List(t, "conditions").Select(ReadCondition).Where(x => x.Parameter >= 0).ToList(),
                t.TryGetProperty("exitTime", out var e) && e.ValueKind == JsonValueKind.Number ? e.GetSingle() : null,
                Math.Max(0, r.Float("duration", .25f)), r.Bool("fixed", true), r.Float("offset", 0));
            if (r.Text("from", "") == "any") any.Add(transition);
            else if (ids.TryGetValue(r.Text("from", ""), out int index)) from[index].Add(transition);
        }
        for (int i = 0; i < states.Count; i++) states[i].Out = from[i];
        var mask = json.TryGetProperty("mask", out var m) && m.ValueKind == JsonValueKind.Array
            ? m.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToHashSet() : null;
        return new ControllerLayer(c.Text("name", ""), Math.Clamp(c.Float("weight", 1), 0, 1), mask, states, ids.GetValueOrDefault(c.Text("default", ""), 0), any);
    }

    private ControllerState ReadState(JsonElement json)
    {
        var c = new ComponentReader(json);
        var motions = List(json, "motions").Select(m => new ComponentReader(m)).Select(m => new MotionChild(m.Text("clip", ""), m.Float("threshold", 0), m.Float("speed", 1)))
            .OrderBy(m => m.Threshold).ToList();
        return new ControllerState(c.Text("name", ""), motions, motions.Count > 1 ? Find(c.Text("blend", "")) : -1, c.Float("speed", 1), Find(c.Text("speedParameter", "")));
    }

    private Condition ReadCondition(JsonElement json)
    {
        var c = new ComponentReader(json);
        return new Condition(Find(c.Text("parameter", "")), Choice(c.Text("mode", ""), ConditionMode.If), c.Float("value", 0));
    }

    private static T Choice<T>(string text, T fallback) where T : struct, Enum => Enum.TryParse<T>(text, out var value) ? value : fallback;

    private static IEnumerable<JsonElement> List(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];
}

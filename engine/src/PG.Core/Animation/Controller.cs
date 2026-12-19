using System.Numerics;
using System.Text.Json;

namespace PG.Core.Animation;

public enum ParameterKind { Float, Int, Bool, Trigger }

public enum ConditionMode { If, IfNot, Greater, Less, Equals, NotEqual }

public sealed record Parameter(string Name, ParameterKind Kind, float Default);

/// <summary>Условие перехода. Parameter — номер параметра.</summary>
public readonly record struct Condition(int Parameter, ConditionMode Mode, float Value);

/// <summary>Куда ведут стрелки, кроме состояний: выход из группы или сама группа.</summary>
public static class Target
{
    public const int Exit = -1;

    public static int Group(int index) => -2 - index;

    public static int GroupOf(int target) => -2 - target;
}

/// <summary>Скрипт состояния: класс и значения его полей.</summary>
public sealed record StateScript(string Type, JsonElement Values);

/// <summary>Стрелка. To — номер состояния или Target. ExitTime — доля клипа, после которой она срабатывает; null — сразу.</summary>
public sealed record Transition(int To, IReadOnlyList<Condition> Conditions, float? ExitTime, float Duration, bool Fixed, float Offset)
{
    /// <summary>
    /// Только у стрелок из Any State: можно ли войти в состояние, которое уже играет (оно начнётся заново), —
    /// как Can Transition To Self. false — пока состояние играет, эта стрелка в него не ведёт.
    /// </summary>
    public bool ToSelf { get; init; }
}

/// <summary>Клип состояния. В Blend Tree их несколько, у каждого свой порог параметра.</summary>
public sealed record MotionChild(string Clip, float Threshold, float Speed)
{
    /// <summary>Место клипа в Blend Tree по двум параметрам.</summary>
    public Vector2 Place { get; init; }
}

/// <summary>Состояние: «Стоит», «Бежит». Blend — номер параметра Blend Tree или −1.</summary>
public sealed record ControllerState(string Name, IReadOnlyList<MotionChild> Motions, int Blend, float Speed, int SpeedParameter)
{
    public IReadOnlyList<Transition> Out { get; set; } = [];
    public IReadOnlyList<StateScript> Scripts { get; init; } = [];
    public int Group { get; init; }
    public TreeKind Tree { get; init; }

    /// <summary>Второй параметр Blend Tree или −1.</summary>
    public int BlendY { get; init; } = -1;
}

/// <summary>Группа состояний (Sub-State Machine). Нулевая — сам слой. Start — с чего начинать, Entry — с чего начинать при условии, Out — куда после выхода.</summary>
public sealed record StateGroup(string Name, int Parent)
{
    public int Start { get; set; }
    public IReadOnlyList<Transition> Entry { get; set; } = [];
    public IReadOnlyList<Transition> Out { get; set; } = [];
    public IReadOnlyList<StateScript> Scripts { get; init; } = [];
}

/// <summary>Слой. Mask — какие кости он двигает; null — все, что есть в клипах.</summary>
public sealed record ControllerLayer(string Name, float Weight, IReadOnlySet<string>? Mask, IReadOnlyList<ControllerState> States, IReadOnlyList<StateGroup> Groups, IReadOnlyList<Transition> Any);

/// <summary>Контроллер анимаций, как Animator Controller: файл .pgcontroller.</summary>
public sealed record Controller(IReadOnlyList<Parameter> Parameters, IReadOnlyList<ControllerLayer> Layers)
{
    public int Find(string parameter)
    {
        for (int i = 0; i < Parameters.Count; i++)
            if (Parameters[i].Name == parameter) return i;
        return -1;
    }

    public IEnumerable<string> Clips => Layers.SelectMany(l => l.States).SelectMany(s => s.Motions).Select(m => m.Clip).Where(c => c.Length > 0).Distinct();

    /// <summary>Прочитать файл: вид «Аниматор» на общем API графов (GraphControllerReader) или старый вид (до 20.12.2026).</summary>
    public static Controller Read(JsonElement json)
    {
        if (GraphControllerReader.Is(json))
            return new GraphControllerReader(json).Read();
        var parameters = List(json, "parameters").Select(p => new ComponentReader(p)).Where(c => c.Text("name", "").Length > 0)
            .Select(c => new Parameter(c.Text("name", ""), Choice(c.Text("type", ""), ParameterKind.Float), c.Float("default", 0))).ToList();
        var bare = new Controller(parameters, []);
        return bare with { Layers = List(json, "layers").Select(bare.ReadLayer).ToList() };
    }

    private ControllerLayer ReadLayer(JsonElement json) => new LayerReader(this, json).Read();

    internal ControllerState ReadState(JsonElement json, int group)
    {
        var c = new ComponentReader(json);
        var motions = List(json, "motions").Select(m => new ComponentReader(m)).Select(m => new MotionChild(m.Text("clip", ""), m.Float("threshold", 0), m.Float("speed", 1)) { Place = new Vector2(m.Float("x", 0), m.Float("y", 0)) });
        var names = new StateNames(c.Text("name", ""), c.Text("tree", ""), c.Text("blend", ""), c.Text("blendY", ""), c.Text("speedParameter", ""));
        return MakeState(names, motions, c.Float("speed", 1), ReadScripts(json), group);
    }

    /// <summary>Имена в состоянии: его имя, вид Blend Tree и параметры по именам.</summary>
    internal readonly record struct StateNames(string Name, string Tree, string Blend, string BlendY, string SpeedParameter);

    /// <summary>Состояние из прочитанного — одно для старого и нового вида файла: клипы по порогу, параметры по номерам.</summary>
    internal ControllerState MakeState(StateNames names, IEnumerable<MotionChild> read, float speed, IReadOnlyList<StateScript> scripts, int group)
    {
        var motions = read.OrderBy(m => m.Threshold).ToList();
        return new ControllerState(names.Name, motions, motions.Count > 1 ? Find(names.Blend) : -1, speed, Find(names.SpeedParameter))
        {
            Scripts = scripts,
            Group = group,
            Tree = Choice(names.Tree, TreeKind.Line),
            BlendY = Find(names.BlendY),
        };
    }

    internal static IReadOnlyList<StateScript> ReadScripts(JsonElement json) => List(json, "behaviours")
        .Where(b => new ComponentReader(b).Text("type", "").Length > 0)
        .Select(b => new StateScript(new ComponentReader(b).Text("type", ""), b.TryGetProperty("values", out var v) ? v : default)).ToList();

    internal IReadOnlyList<Condition> ReadConditions(JsonElement transition) => List(transition, "conditions").Select(ReadCondition).Where(x => x.Parameter >= 0).ToList();

    private Condition ReadCondition(JsonElement json)
    {
        var c = new ComponentReader(json);
        return new Condition(Find(c.Text("parameter", "")), Choice(c.Text("mode", ""), ConditionMode.If), c.Float("value", 0));
    }

    internal static T Choice<T>(string text, T fallback) where T : struct, Enum => Enum.TryParse<T>(text, out var value) ? value : fallback;

    internal static IEnumerable<JsonElement> List(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];
}

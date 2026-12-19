using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.LogicGraph;

/// <summary>
/// Граф «Логики» (Blueprint) и то, как из его узлов получаются выражения и строки кода. Граф не исполняется по узлам, а
/// собирается в обычный компонент C#, поэтому не медленнее написанного руками. Белые провода (flow) — порядок действий,
/// цветные — значения. Здесь — провода и отметки для отладки; значения — GraphValues.cs, порядок — GraphFlow.cs,
/// вызовы — GraphCalls.cs, циклы с ожиданием — GraphWaits.cs, весь компонент — ComponentWriter.cs.
/// </summary>
public sealed partial class Graph
{
    public const string Indent = "    ";

    public Graph(Nodes nodes, Project project)
    {
        Nodes = nodes;
        Project = project;
        ports = new Ports(project);
    }

    private readonly Ports ports;

    public Nodes Nodes { get; }

    public Project Project { get; }

    /// <summary>Что не так в графе: показывается в редакторе, код всё равно пишется.</summary>
    public List<string> Problems { get; } = [];

    /// <summary>Имя компонента: в него зовут продолжения после Delay.</summary>
    public string Owner { get; set; } = "Logic";

    /// <summary>Узлы Delay и Walk (и Merge): их продолжения станут методами. Хвост — что дописать в конце (цикл по шагам).</summary>
    public List<(string Node, string? Tail)> Later { get; } = [];

    /// <summary>Узлы с галочкой «сработал» (LogicTrace: подсветка в редакторе).</summary>
    public List<string> Traced { get; } = [];

    /// <summary>Сейчас собирается метод с результатом: Return отдаёт значение.</summary>
    public bool Returning { get; set; }

    /// <summary>Что дописать в конце пути: вызов следующего круга цикла по шагам; null — ничего.</summary>
    public List<string?> Tails { get; } = [];

    public List<(string Node, string? Tail)> Loops { get; } = [];

    public HashSet<string> Stepped { get; } = [];

    /// <summary>Служебные поля компонента: имя → тип C#.</summary>
    public Dictionary<string, string> FieldsExtra { get; } = [];

    public JsonObject Data(string node) => Nodes[node];

    public JsonObject ValuesOf(string node) => Ports.Values(Nodes[node]);

    public string Kind(string node) => Project.Text(Nodes[node]["type"]);

    public JsonObject Spec(string node) => Project.Spec(Kind(node));

    public (PortList In, PortList Out) PortsOf(string node) => ports.Of(Nodes[node], Nodes);

    // --- провода ----------------------------------------------------------------------------

    /// <summary>Кто подключён ко входу: (узел, выход) или null.</summary>
    public (string Node, string Port)? Into(string node, string port)
    {
        foreach (var wire in Nodes.Wires)
            if (wire.ToNode == node && wire.Input == port && Nodes.Has(wire.FromNode))
                return (wire.FromNode, wire.Output);
        return null;
    }

    /// <summary>Кому идёт выход и в какой вход: [(узел, вход)].</summary>
    public List<(string Node, string Port)> OutTo(string node, string port) =>
        [.. Nodes.Wires.Where(w => w.FromNode == node && w.Output == port && Nodes.Has(w.ToNode)).Select(w => (w.ToNode, w.Input))];

    /// <summary>Кому идёт выход flow.</summary>
    public List<string> Out(string node, string port) => [.. OutTo(node, port).Select(p => p.Node)];

    // --- отладка ----------------------------------------------------------------------------

    /// <summary>Строка «узел сработал»: одна запись в массив, в кадре почти ничего не стоит; и точка остановки.</summary>
    public string Hit(string node, string pad)
    {
        if (!Traced.Contains(node))
            Traced.Add(node);
        int k = Traced.IndexOf(node);
        bool wires = WiresKnown().Count > 0;
        string call = wires ? "StopWith" : "Stop";
        string wireList = wires ? ", PgWires()" : "";
        string watched = string.Concat(Watch(node).Select(p => ", " + p));
        string stop = $"if (PgBreak[{k}]) LogicTrace.{call}(PgGraph, \"{node}\"{wireList}{watched});";
        return $"{pad}if (!PgTrace[{k}]) PgTrace[{k}] = true; {stop} // @{node}";
    }

    [GeneratedRegex(@"\b(self|transform|time|input|contact|part|(item|index|i|guard|arg|result|spawned|pgItems|pgAt)_\w+)\b")]
    private static partial Regex Local();

    private List<(string Wire, string Text)>? wiresKnown;

    /// <summary>
    /// Провода-значения, которые можно посчитать в любой миг (переменные и математика над ними): [(номер, выражение)].
    /// Им не нужны ни объект, ни его место, ни время. Считается один раз — при первой отметке.
    /// </summary>
    public List<(string Wire, string Text)> WiresKnown()
    {
        if (wiresKnown is not null)
            return wiresKnown;
        wiresKnown = [];
        var problems = new List<string>(Problems);
        foreach (var drawn in Nodes.Drawn)                    // и отрезки до перегиба: значение видно на каждом
        {
            if (Nodes.FromSource(drawn) is not { } wire || !Nodes.Has(wire.FromNode))
                continue;
            string? kind = PortsOf(wire.FromNode).Out.Get(wire.Output);
            if (kind is null or "flow")
                continue;
            string text = Expr(wire.FromNode, wire.Output);
            if (!Local().IsMatch(text) && !text.Contains('%'))
                wiresKnown.Add((wire.Id, text));
        }
        Problems.Clear();
        Problems.AddRange(problems);                  // пробные выражения не должны добавлять ошибок
        return wiresKnown;
    }

    /// <summary>Что показать при остановке на узле: имя входа и его значение — у подключённых и у входов с полем.</summary>
    private List<string> Watch(string node)
    {
        var pairs = new List<string>();
        var fields = Spec(node)["fields"] as JsonObject ?? [];
        foreach (var (port, kind) in PortsOf(node).In)
            if (kind != "flow" && (Into(node, port) is not null || fields.ContainsKey(port)))
            {
                pairs.Add($"\"{port}\"");
                pairs.Add($"(object)({Input(node, port)})");
            }
        return pairs;
    }
}

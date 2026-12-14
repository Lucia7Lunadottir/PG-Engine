namespace PG.LogicGraph;

/// <summary>Свой метод и текст файла .cs целиком.</summary>
public sealed partial class ComponentWriter
{
    /// <summary>
    /// Свой метод: параметров сколько угодно, результат — по узлу Return; интерфейс решает, что метод принимает.
    /// Место объекта берётся в начале и кладётся обратно в finally: и после return тоже.
    /// </summary>
    private List<string> Method(string node, string method, List<(string Name, string Takes)> promised)
    {
        var v = graph.ValuesOf(node);
        var args = Ports.Params(v);
        string result = Ports.Returns(v);
        if (promised.FindIndex(p => p.Name == method) is var at and >= 0)
        {
            string takes = promised[at].Takes;
            args = takes != "none" ? [("Value", takes)] : [];
            result = "none";
        }
        string signature = string.Join(", ", args.Select(a => $"{Project.Csharp(a.Type)} arg_{Names.NameOf(a.Name)}").Prepend("ObjectLink self"));
        string kind = result != "none" ? Project.Csharp(result) : "void";
        graph.Returning = kind != "void";
        var body = Run(node, "Do", 3);
        graph.Returning = false;
        return ["", $"    public {kind} {method}({signature})", "    {", "        var transform = self.Get<Transform>();",
                "        var time = World.Current?.Time ?? default;", "        try", "        {", .. body, "        }",
                "        finally", "        {", "            self.Set(transform);", "        }",
                .. (kind != "void" ? new[] { "        return default;" } : []), "    }"];
    }

    /// <summary>Текст файла .cs. Тело — сначала: какие узлы отмечать, становится известно, когда оно собрано.</summary>
    public string Code(string source = "")
    {
        List<string> body = [.. Start(), .. Update(), .. ContactMethods(), .. Methods()];
        var extra = graph.FieldsExtra.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"    private {p.Value} {p.Key}{(p.Value.EndsWith("[]", StringComparison.Ordinal) ? " = []" : "")};").ToList();
        var wires = graph.WiresKnown();
        if (wires.Count > 0)                                // значения проводов при остановке
            extra.Add("    private object?[] PgWires() => [" + string.Join(", ", wires.Select(w => $"\"{w.Wire}\", (object)({w.Text})")) + "];");
        string nodes = string.Join(", ", graph.Traced.Select(n => $"\"{n}\""));
        List<string> trace = nodes.Length > 0
            ? [$"    private const string PgGraph = \"{(source.Length > 0 ? source : name)}\";",
               $"    private static readonly bool[] PgTrace = LogicTrace.Register(PgGraph, [{nodes}]);",
               $"    private static readonly bool[] PgBreak = LogicTrace.Breaks(PgGraph, [{nodes}]);"]
            : [];
        string head = $"public partial struct {name} : {string.Join(", ", Implemented().Prepend("IComponent"))}";
        var fields = Fields();                              // после заголовка: так их ошибки шли и в прежнем сборщике
        List<string> lines =
        [
            $"// Собрано из графа «Логика» {source} — правь граф, а не этот файл: он пишется заново при сохранении.",
            "#pragma warning disable CS0162 // после return в методе с результатом — запасной return default",
            "using System;",
            "using System.Numerics;",
            "using PG;",
            .. Project.Namespaces().Select(ns => $"using {ns};"),
            "",
            head,
            "{",
            .. fields,
            .. trace,
            .. extra,
            .. body,
            "}",
            "",
        ];
        return string.Join("\n", lines);
    }
}

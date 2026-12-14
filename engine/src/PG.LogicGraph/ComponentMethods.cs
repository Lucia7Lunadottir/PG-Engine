using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PG.LogicGraph;

/// <summary>Методы собранного компонента: Start, Update, касания, свои методы, продолжения после ожиданий; файл целиком.</summary>
public sealed partial class ComponentWriter
{
    private static string Head(string method, string takes)
    {
        string kind = takes switch { "float" => "float", "bool" => "bool", "Text" => "string", "Object" => "ObjectLink", _ => "" };
        return $"void {Names.NameOf(method)}(ObjectLink self{(kind.Length > 0 ? $", {kind} value" : "")})";
    }

    /// <summary>Методы всех обещанных интерфейсов: имя → Takes. Что принимает метод, решает интерфейс.</summary>
    private List<(string Name, string Takes)> Promised()
    {
        var found = new List<(string, string)>();
        foreach (var face in Implemented())
            foreach (var m in faces[face] as JsonArray ?? [])
            {
                string method = Names.NameOf(Project.Text(m!["Name"]));
                int at = found.FindIndex(p => p.Item1 == method);   // одно имя дважды: место — первого, что принимает — последнего
                if (at >= 0)
                    found[at] = (method, Project.Text(m["Takes"]));
                else
                    found.Add((method, Project.Text(m["Takes"])));
            }
        return found;
    }

    private List<string> Update()
    {
        var body = new List<string>();
        foreach (var node in Events("update"))
            body.AddRange(Run(node, "Do", 2));
        foreach (var node in Events("button"))
        {
            var v = graph.ValuesOf(node);
            string action = Names.NameOf(v.ContainsKey("Action") ? Project.Text(v["Action"]) : "Jump");
            string when = v.ContainsKey("When") ? PyText.Str(v["When"]) : "Pressed";
            body.AddRange([$"        if (input.{action}.{when})", "        {", .. Run(node, "Do", 3), "        }"]);
        }
        return body.Count > 0 ? ["", $"    void Update({Params(body)})", "    {", .. body, "    }"] : [];
    }

    /// <summary>OnStart — настоящий Start движка: один раз, когда объект появился.</summary>
    private List<string> Start()
    {
        var body = Events("start").SelectMany(node => Run(node, "Do", 2)).ToList();
        return body.Count > 0 ? ["", $"    void Start({Params(body)})", "    {", .. body, "    }"] : [];
    }

    /// <summary>Касания: зона (Collider с IsTrigger) или удар. Выходы Other — кто, Point — где.</summary>
    private List<string> ContactMethods()
    {
        var lines = new List<string>();
        foreach (var method in Contacts)
        {
            var nodes = Events("contact").Where(i => graph.Kind(i) == method).ToList();
            if (nodes.Count == 0)
                continue;
            var body = nodes.SelectMany(node => Run(node, "Do", 2)).ToList();
            bool waits = body.Any(b => b.Contains("CallLater") || b.Contains("Grid.Walk") || b.Contains("PgLoop_") || b.Contains("PgLater_"));
            List<string> keep = waits ? ["        pgContact = contact;"] : [];
            if (waits)                                      // после ожидания касание берётся из поля
                graph.FieldsExtra["pgContact"] = "Contact";
            string extra = Params(body);
            string args = extra.Length > 0 ? "Contact contact, " + extra : "Contact contact";
            lines.AddRange(["", $"    void {method}({args})", "    {", .. keep, .. body, "    }"]);
        }
        return lines;
    }

    /// <summary>Свои методы: public — их видно в событиях других объектов; затем методы, которые зовёт движок.</summary>
    private List<string> Methods()
    {
        var lines = new List<string>();
        var seen = new HashSet<string>();
        var promised = Promised();
        foreach (var node in Events("method"))
        {
            var v = graph.ValuesOf(node);
            string method = Names.NameOf(v.ContainsKey("Name") ? Project.Text(v["Name"]) : "Method");
            if (!seen.Add(method))
            {
                graph.Problems.Add($"Method {method}: два метода с одним именем");
                continue;
            }
            lines.AddRange(Method(node, method, promised));
        }
        foreach (var node in Events("callback"))            // методы, которые зовёт движок: OnTurnStart, OnTurnEnd
        {
            string method = Project.Text(graph.Spec(node)["method"]);
            if (seen.Add(method))
                lines.AddRange(Method(node, method, []));
        }
        lines.AddRange(Waiting());
        foreach (var (method, takes) in promised)           // обещанное, но не нарисованное — пустым: интерфейс выполнен
            if (!seen.Contains(method))
                lines.AddRange(["", $"    public {Head(method, takes)} {{ }}"]);
        return lines;
    }

    /// <summary>Продолжения после Delay и Walk и круги циклов по шагам. Каждое может добавить новые — до конца.</summary>
    private List<string> Waiting()
    {
        var lines = new List<string>();
        (int Later, int Loops) done = (0, 0);
        while (done != (graph.Later.Count, graph.Loops.Count))
        {
            var (later, loops) = done;
            done = (graph.Later.Count, graph.Loops.Count);
            foreach (var (node, tail) in graph.Later.Skip(later).Take(done.Later - later).ToList())
            {
                graph.Tails.Add(tail);
                var body = graph.Chain(node, "Completed", 2);
                graph.Tails.RemoveAt(graph.Tails.Count - 1);
                if (tail is not null && tail.Contains("PgLoop_"))       // дождались — стек чистый, счёт кругов заново
                    body = [$"        pgDepth_{tail.Split("PgLoop_")[1].Split('(')[0]} = 0;", .. body];
                lines.AddRange(AfterWait(Names.LaterName(node), body));
            }
            foreach (var (node, tail) in graph.Loops.Skip(loops).ToList())     // и циклы, что появились в продолжениях выше
                lines.AddRange(AfterWait(Names.LoopName(node), graph.LoopBody(node, tail)));
        }
        return lines;
    }

    /// <summary>Метод, который зовёт движок позже: место объекта, время; касание и кнопки — те, что были.</summary>
    private List<string> AfterWait(string method, List<string> body)
    {
        string text = string.Join("\n", body);
        var saved = new List<string>();
        if (Regex.IsMatch(text, @"\bcontact\b"))
        {
            saved.Add("        var contact = pgContact;");
            graph.FieldsExtra["pgContact"] = "Contact";
        }
        if (Regex.IsMatch(text, @"\binput\b"))
            saved.Add("        var input = InputValue<GameInput>.Current;");
        return ["", $"    public void {method}(ObjectLink self)", "    {", "        var transform = self.Get<Transform>();",
                "        var time = World.Current?.Time ?? default;", .. saved, .. body, "        self.Set(transform);", "    }"];
    }
}

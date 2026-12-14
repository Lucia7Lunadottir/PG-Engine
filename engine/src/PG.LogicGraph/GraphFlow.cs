using System.Text.Json.Nodes;

namespace PG.LogicGraph;

/// <summary>Порядок действий: что идёт после выхода узла, ветвление, циклы, Sequence, ожидания.</summary>
public sealed partial class Graph
{
    /// <summary>Циклы: заголовок; While с предохранителем — бесконечный цикл не повесит игру.</summary>
    private static readonly Dictionary<string, string> LoopHeads = new()
    {
        ["ForEach"] = "int index_@ = 0; foreach (var item_@ in $Array)",
        ["ForLoop"] = "for (int i_@ = (int)$First; i_@ <= (int)$Last; i_@++)",
        ["While"] = "for (int guard_@ = 0; guard_@ < 100000 && ($If); guard_@++)",
    };

    private static string Pad(int depth) => string.Concat(Enumerable.Repeat(Indent, depth));

    /// <summary>Строки кода всего, что идёт после выхода port узла node.</summary>
    public List<string> Chain(string node, string port, int depth, IReadOnlyList<string>? seen = null)
    {
        seen ??= [];
        var lines = new List<string>();
        var targets = Out(node, port);
        foreach (var (target, came) in OutTo(node, port))
            if (!seen.Contains(target))
                lines.AddRange(Step(target, depth, seen.Append(target).ToList(), came));
        if (targets.Count == 0 && Tails.Count > 0 && Tails[^1] is { } tail)     // конец пути в теле цикла по шагам — следующий круг
            lines.Add(Pad(depth) + tail);
        return lines;
    }

    /// <summary>Собрать кусок без хвоста: его путь не последний (Sequence.First, тело обычного цикла C#).</summary>
    private List<string> Quiet(Func<List<string>> make)
    {
        Tails.Add(null);
        try
        {
            return make();
        }
        finally
        {
            Tails.RemoveAt(Tails.Count - 1);
        }
    }

    /// <summary>came — в какой вход пришёл белый провод (у Merge их несколько).</summary>
    private List<string> Step(string node, int depth, List<string> seen, string came)
    {
        if (Kind(node) == "Merge")
            return [Hit(node, Pad(depth)), .. Merge(node, came, Pad(depth))];
        return [Hit(node, Pad(depth)), .. StepBody(node, depth, seen)];
    }

    private List<string> StepBody(string node, int depth, List<string> seen)
    {
        string kind = Kind(node);
        string pad = Pad(depth);
        var spec = Spec(node);
        if (PyText.Truthy(spec["missing"]))                // метод [LogicNode] удалили: узел-пустышка
        {
            Problems.Add($"{kind}: такого метода с [LogicNode] больше нет в скриптах проекта");
            return [];
        }
        if (kind == "Branch" || PyText.Truthy(spec["branch"]))
            return Branch(node, kind, depth, seen);
        if (kind is "ForEach" or "ForLoop" or "While" && Waits(node, "Body"))     // в теле ждут — цикл по шагам
        {
            Stepped.Add(node);
            return Stepwise(node, pad);
        }
        if (LoopHeads.TryGetValue(kind, out var head))
            return Loop(node, Fill(head, node), depth, seen);
        return kind switch
        {
            "Reroute" => Chain(node, "Out", depth, seen),    // перегиб провода порядка: просто дальше
            "Sequence" => [.. Quiet(() => Chain(node, "First", depth, seen)), .. Chain(node, "Then", depth, seen)],
            "Walk" or "Delay" => Wait(node, pad),            // продолжение — свой метод, его потом зовёт движок
            "Break" when StopLoop(pad) is { } stop => stop,
            "Return" => GiveBack(node, pad),
            _ => [.. Own(node, kind, pad), .. Chain(node, "Then", depth, seen)],
        };
    }

    /// <summary>Branch и узлы «получилось?» (SpendAction): if по входу If или по шаблону branch.</summary>
    private List<string> Branch(string node, string kind, int depth, List<string> seen)
    {
        string pad = Pad(depth);
        string test = kind == "Branch" ? Input(node, "If") : Fill(Project.Text(Spec(node)["branch"]), node);
        var otherwise = Chain(node, "False", depth + 1, seen);
        List<string> lines = [$"{pad}if ({test})", $"{pad}{{", .. Chain(node, "True", depth + 1, seen), $"{pad}}}"];
        if (otherwise.Count > 0)
            lines.AddRange([$"{pad}else", $"{pad}{{", .. otherwise, $"{pad}}}"]);
        return lines;
    }

    /// <summary>Обычный цикл C#: заголовок, тело (без хвоста), у ForEach — счёт номера; потом Completed.</summary>
    private List<string> Loop(string node, string head, int depth, List<string> seen)
    {
        string pad = Pad(depth);
        var body = Quiet(() => Chain(node, "Body", depth + 1, seen));
        List<string> count = Kind(node) == "ForEach" ? [$"{Pad(depth + 1)}index_{Names.Safe(node)}++;"] : [];
        return [$"{pad}{head}", $"{pad}{{", .. body, .. count, $"{pad}}}", .. Chain(node, "Completed", depth, seen)];
    }

    /// <summary>Строка самого узла: вызов (Call, CallOn, SendMessage) или его шаблон code.</summary>
    private List<string> Own(string node, string kind, string pad)
    {
        switch (kind)
        {
            case "Call":
                return CallOwn(node, pad);
            case "CallOn":
                return CallOn(node, pad);
            case "SendMessage":
                return Send(node, pad);
        }
        var code = Spec(node)["code"];
        return PyText.Truthy(code) ? [pad + Fill(Project.Text(code), node)] : [];
    }
}

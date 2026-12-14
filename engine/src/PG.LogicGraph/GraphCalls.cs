using System.Text.Json.Nodes;

namespace PG.LogicGraph;

/// <summary>Узлы-вызовы: Delay и Walk (продолжение — свой метод), Merge, Return, свой метод, метод чужой логики, интерфейс.</summary>
public sealed partial class Graph
{
    private static readonly string[] MergeInputs = ["A", "B", "C", "D"];

    /// <summary>Delay и Walk: продолжение — метод LaterName, его зовёт движок (CallLater, Grid.Walk).</summary>
    private List<string> Wait(string node, string pad)
    {
        Later.Add((node, Tails.Count > 0 ? Tails[^1] : null));
        if (Kind(node) == "Walk")
            return [$"{pad}Grid.Walk(self, {Input(node, "Path")}, {Input(node, "Speed")}, \"{Owner}.{Names.LaterName(node)}\");"];
        return [$"{pad}self.CallLater(\"{Owner}.{Names.LaterName(node)}\", {Input(node, "Duration")});"];
    }

    /// <summary>
    /// Merge (её 12.12, как AndMerge в её Story Graph): идти дальше, когда пришли все подключённые входы A–D. Что пришло —
    /// биты в поле pgMerge_&lt;узел&gt;; Reset — забыть. Продолжение — свой метод, как после Delay.
    /// </summary>
    private List<string> Merge(string node, string came, string pad)
    {
        string flag = "pgMerge_" + Names.Safe(node);
        FieldsExtra[flag] = "int";
        if (came == "Reset")
            return [$"{pad}{flag} = 0;"];
        int wired = 0;
        for (int i = 0; i < MergeInputs.Length; i++)
            if (Into(node, MergeInputs[i]) is not null)
                wired |= 1 << i;
        if (Later.All(l => l.Node != node))
            Later.Add((node, null));
        int bit = 1 << Array.IndexOf(MergeInputs, came);
        return [$"{pad}{flag} |= {bit};", $"{pad}if (({flag} & {wired}) == {wired})", $"{pad}{{",
                $"{pad}    {flag} = 0;", $"{pad}    self.Set(transform);", $"{pad}    {Names.LaterName(node)}(self);",
                $"{pad}    transform = self.Get<Transform>();", $"{pad}}}"];
    }

    /// <summary>Return: из метода с результатом — значение, иначе просто выйти.</summary>
    private List<string> GiveBack(string node, string pad)
    {
        string? value = Into(node, "Value") is not null ? Input(node, "Value") : null;
        if (!string.IsNullOrEmpty(value) && !Returning)
            Problems.Add("Return: метод ничего не возвращает (Returns = none), значение не передать");
        if (!string.IsNullOrEmpty(value) && Returning)
            return [$"{pad}return {value};"];
        return [Returning ? $"{pad}return default;" : $"{pad}return;"];
    }

    /// <summary>Интерфейс: значение — если к Value подведён провод.</summary>
    private List<string> Send(string node, string pad)
    {
        var v = ValuesOf(node);
        string value = Into(node, "Value") is not null ? ", " + Input(node, "Value") : "";
        string face = Names.NameOf(Project.Text(v["Interface"]));
        string method = Names.NameOf(Project.Text(v["Method"]));
        return [$"{pad}{Input(node, "Target")}.Send(\"{face}\", \"{method}\"{value});"];
    }

    /// <summary>Свой метод: все параметры (без провода — пустое значение), результат — в result_&lt;узел&gt;.</summary>
    private List<string> CallOwn(string node, string pad)
    {
        var method = Ports.MethodOf(Data(node), Nodes);
        string wanted = Project.Text(ValuesOf(node)["Name"]);
        string name = Names.NameOf(ValuesOf(node).ContainsKey("Name") ? wanted : "Method");
        if (method is null)
        {
            Problems.Add($"Call {name}: нет узла Method с таким именем");
            return [];
        }
        var values = Ports.Values(method);
        var args = new List<string> { "self" };
        foreach (var (port, _) in Ports.Params(values))
            args.Add(Into(node, port) is not null ? Input(node, port) : "default");
        string call = $"{name}({string.Join(", ", args)});";
        return [Ports.Returns(values) != "none" ? $"{pad}var result_{Names.Safe(node)} = {call}" : pad + call];
    }

    /// <summary>
    /// Метод логики другого объекта: сразу, с результатом. Компонент берётся, зовётся и кладётся обратно — его поля
    /// меняются по-настоящему. Нет у объекта этой логики — пропускаем, результат пустой.
    /// </summary>
    private List<string> CallOn(string node, string pad)
    {
        var v = ValuesOf(node);
        string logic = Project.Text(v["Logic"]);
        string wanted = Project.Text(v["Method"]);
        string comp = Names.NameOf(logic.Length > 0 ? logic : "Logic");
        string method = Names.NameOf(wanted.Length > 0 ? wanted : "Method");
        if (Project.Foreign[logic]?[wanted] is not JsonArray found)
        {
            Problems.Add($"CallOn {comp}.{method}: нет такой логики или метода");
            return [];
        }
        var args = (found[0] as JsonArray ?? []).Select(a => (Name: Project.Text(a![0]), Type: Project.Text(a[1]))).ToList();
        string result = Project.Text(found[1]);
        string target = Input(node, "Target");
        bool script = found.Count > 2;                  // метод скрипта (ScriptMethods): объект первым параметром ему не нужен
        List<string> values = script ? [] : [target];
        foreach (var (port, type) in args)
        {
            string value = Into(node, port) is not null ? Input(node, port) : "default";
            values.Add(type == "int" && value != "default" ? $"(int)({value})" : value);       // число по проводу — float
        }
        string call = $"part.{method}({string.Join(", ", values)})";
        string keep = result != "none" ? $"result_{Names.Safe(node)} = {call};" : $"{call};";
        List<string> head = result != "none" ? [$"{pad}{Project.Csharp(result)} result_{Names.Safe(node)} = default;"] : [];
        return [.. head, $"{pad}if ({target}.Has<{comp}>()) {{ var part = {target}.Get<{comp}>(); {keep} {target}.Set(part); }}"];
    }
}

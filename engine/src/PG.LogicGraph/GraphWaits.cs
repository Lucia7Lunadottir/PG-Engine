namespace PG.LogicGraph;

/// <summary>
/// Ожидание внутри цикла (её 11.12). Delay и Walk не ждут на месте: продолжение — отдельный метод, его потом зовёт движок.
/// Обычный цикл C# так не умеет, поэтому цикл с Delay в теле собирается «по шагам»: где он (массив и номер) — в полях
/// компонента, тело — метод PgLoop_&lt;узел&gt;, в конце каждого пути тела — снова он («хвост», Tails).
/// Больше 50 кругов подряд без ожидания — следующий через кадр: длинный массив не переполнит стек. Break — «хватит».
/// </summary>
public sealed partial class Graph
{
    private static readonly string[] WaitKinds = ["Delay", "Walk"];

    /// <summary>Тип элемента массива по типу переменной → тип C#.</summary>
    private static readonly Dictionary<string, string> Element = new()
    {
        ["float[]"] = "float", ["bool[]"] = "bool", ["Text[]"] = "string", ["Vector3[]"] = "Vector3", ["Object[]"] = "ObjectLink",
    };

    /// <summary>Следующий круг сразу: место объекта — записать до и прочитать после (круг его мог подвинуть).</summary>
    public static string CallLoop(string node) => $"self.Set(transform); {Names.LoopName(node)}(self); transform = self.Get<Transform>();";

    /// <summary>Есть ли Delay или Walk на пути из выхода port (до конца цепочки, внутрь Branch и Sequence).</summary>
    private bool Waits(string node, string port, IReadOnlyList<string>? seen = null)
    {
        seen ??= [];
        foreach (var target in Out(node, port))
        {
            if (seen.Contains(target))
                continue;
            if (WaitKinds.Contains(Kind(target)))
                return true;
            var deeper = seen.Append(target).ToList();
            foreach (var (p, kind) in PortsOf(target).Out)
                if (kind == "flow" && Waits(target, p, deeper))
                    return true;
        }
        return false;
    }

    /// <summary>Тип C# элемента массива у ForEach; null — не знаем (тогда по шагам не собрать).</summary>
    private string? ElementType(string node)
    {
        var source = Into(node, "Array");
        if (source is { } from && Kind(from.Node) == "Variable")
            return Element.GetValueOrDefault(Project.Text(ValuesOf(from.Node)["Type"]));
        if (source is null)
            return null;
        return ItemsOf(node) switch { "object" => "ObjectLink", "vector3" => "Vector3", _ => null };
    }

    /// <summary>Начало цикла по шагам: поля, первый круг. Сами круги — метод (LoopBody).</summary>
    private List<string> Stepwise(string node, string pad)
    {
        string tag = Names.Safe(node);
        string kind = Kind(node);
        List<string> start;
        if (kind == "While")
            start = [];
        else if (kind == "ForEach")
        {
            if (ElementType(node) is not { } element)
            {
                Problems.Add("ForEach с Delay: не знаю, что в массиве — подключи переменную-массив");
                return [];
            }
            FieldsExtra[$"pgItems_{tag}"] = element + "[]";
            start = [$"{pad}pgItems_{tag} = {Input(node, "Array")};", $"{pad}pgAt_{tag} = 0;"];
        }
        else
        {
            FieldsExtra[$"pgEnd_{tag}"] = "int";
            start = [$"{pad}pgAt_{tag} = (int){Input(node, "First")};", $"{pad}pgEnd_{tag} = (int){Input(node, "Last")};"];
        }
        FieldsExtra[$"pgAt_{tag}"] = "int";
        FieldsExtra[$"pgDepth_{tag}"] = "int";
        FieldsExtra[$"pgStop_{tag}"] = "bool";
        Loops.Add((node, Tails.Count > 0 ? Tails[^1] : null));
        return [.. start, $"{pad}pgDepth_{tag} = 0;", pad + CallLoop(node)];
    }

    /// <summary>Break в теле цикла по шагам: «хватит» и круг, который уйдёт в Completed. null — обычный цикл (break;).</summary>
    private List<string>? StopLoop(string pad)
    {
        string? tail = Tails.Count > 0 ? Tails[^1] : null;
        if (string.IsNullOrEmpty(tail) || !tail.Contains("PgLoop_"))
            return null;
        string tag = tail.Split("PgLoop_")[1].Split('(')[0];
        return [$"{pad}pgStop_{tag} = true;", pad + tail];
    }

    /// <summary>Элемент и номер цикла по шагам — из полей: верны и после ожидания.</summary>
    private string StepwiseExpr(string node, string port)
    {
        string tag = Names.Safe(node);
        if (Kind(node) == "ForEach")
            return port == "Item" ? $"pgItems_{tag}[pgAt_{tag} - 1]" : $"(pgAt_{tag} - 1)";
        return $"(pgAt_{tag} - 1)";
    }

    /// <summary>
    /// Строки метода одного круга: кончились (или Break) — Completed и хвост того, где цикл стоит; иначе — тело, в конце —
    /// снова круг. Много кругов подряд без ожидания — следующий через кадр.
    /// </summary>
    public List<string> LoopBody(string node, string? tail)
    {
        string tag = Names.Safe(node);
        string over = Kind(node) switch
        {
            "ForEach" => $"pgAt_{tag} >= pgItems_{tag}.Length",
            "ForLoop" => $"pgAt_{tag} > pgEnd_{tag}",
            _ => $"!({Input(node, "If")})",
        };
        Tails.Add(tail);
        var finish = Chain(node, "Completed", 3);
        Tails.RemoveAt(Tails.Count - 1);
        Tails.Add(CallLoop(node));
        var body = Chain(node, "Body", 2);
        Tails.RemoveAt(Tails.Count - 1);
        string later = $"self.CallLater(\"{Owner}.{Names.LoopName(node)}\", 0f);";
        return [$"        if (++pgDepth_{tag} > 50)", "        {", $"            pgDepth_{tag} = 0;", $"            {later}", "            return;", "        }",
                $"        if (pgStop_{tag} || {over})", "        {", $"            pgStop_{tag} = false;", .. finish, "            self.Set(transform);",
                "            return;", "        }", $"        pgAt_{tag}++;", .. body];
    }
}

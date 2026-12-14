using System.Text.Json.Nodes;

namespace PG.LogicGraph;

/// <summary>Входы и выходы узла: {имя: тип кружка}, по порядку.</summary>
public sealed class PortList : List<KeyValuePair<string, string>>
{
    public string? Get(string name) => this.FirstOrDefault(p => p.Key == name).Value;

    public void Add(string name, string kind) => Add(new KeyValuePair<string, string>(name, kind));

    public static PortList From(JsonObject? spec)
    {
        var list = new PortList();
        foreach (var (name, kind) in spec ?? [])
            list.Add(name, Project.Text(kind));
        return list;
    }
}

/// <summary>
/// Порты узла, которые зависят от его настроек: у своего метода столько выходов, сколько параметров; у вызова — столько
/// входов, сколько параметров у вызываемого метода; у своей структуры — кружок на поле. Остальные — из описания узла.
/// </summary>
public sealed class Ports(Project project)
{
    /// <summary>Параметры метода: [(имя, тип)]. Старый метод с одним Takes — один параметр Value.</summary>
    public static List<(string Name, string Type)> Params(JsonObject values)
    {
        if (values["Params"] is JsonArray rows && rows.Count > 0)
        {
            var found = new List<(string, string)>();
            int n = 0;
            foreach (var row in rows)
            {
                if (row is JsonObject r)
                {
                    string name = PyText.Truthy(r["Name"]) ? PyText.Str(r["Name"]) : $"Arg{n + 1}";
                    found.Add((name, r.ContainsKey("Type") ? Project.Text(r["Type"]) : "float"));
                }
                n++;
            }
            return found;
        }
        string takes = values.ContainsKey("Takes") ? Project.Text(values["Takes"]) : "none";
        return takes.Length > 0 && takes != "none" ? [("Value", takes)] : [];
    }

    /// <summary>Что метод возвращает: тип или «none».</summary>
    public static string Returns(JsonObject values)
    {
        string result = values.ContainsKey("Returns") ? Project.Text(values["Returns"]) : "none";
        return result.Length > 0 ? result : "none";
    }

    /// <summary>Узел Method, который зовёт узел Call: с тем же именем, в том же файле графа.</summary>
    public static JsonObject? MethodOf(JsonObject call, Nodes nodes)
    {
        string name = Project.Text(Values(call)["Name"]);
        string file = Project.Text(call["file"]);
        return nodes.All.Select(n => n.Value).FirstOrDefault(v => Project.Text(v["type"]) == "Method" && Project.Text(v["file"]) == file
            && Project.Text(Values(v)["Name"]) == name);
    }

    /// <summary>Параметры, которые обещает интерфейс (узел Implements в том же графе); null — не обещан.</summary>
    public List<(string, string)>? Promised(JsonObject method, Nodes nodes)
    {
        string name = Project.Text(Values(method)["Name"]);
        string file = Project.Text(method["file"]);
        foreach (var (_, v) in nodes.All)
        {
            if (Project.Text(v["type"]) != "Implements" || Project.Text(v["file"]) != file)
                continue;
            var face = project.Interfaces[Project.Text(Values(v)["Interface"])] as JsonArray ?? [];
            if (face.FirstOrDefault(m => Project.Text(m!["Name"]) == name) is { } found)
                return Project.Text(found["Takes"]) != "none" ? [("Value", Project.Text(found["Takes"]))] : [];
        }
        return null;
    }

    public static JsonObject Values(JsonObject data) => data["values"] as JsonObject ?? [];

    /// <summary>Кружок для типа; целое число (параметр метода скрипта) идёт по проводу как обычное число.</summary>
    private string PortOf(string type) => project.Port(type) ?? (type == "int" ? "float" : "any");

    /// <summary>(входы, выходы) узла.</summary>
    public (PortList In, PortList Out) Of(JsonObject data, Nodes nodes)
    {
        string type = Project.Text(data["type"]);
        var spec = project.Spec(type);
        var inputs = PortList.From(spec["in"] as JsonObject);
        var outputs = PortList.From(spec["out"] as JsonObject);
        var values = Values(data);
        switch (type)
        {
            case "Method":
                outputs = [new("Do", "flow"), .. Named(Promised(data, nodes) ?? Params(values))];
                break;
            case "CallOn":
                (inputs, outputs) = Foreign(values);
                break;
            case "Make" or "Split":
                var own = Named(project.Members(Project.Text(values["Type"])).Select(m => (m.Name, m.Type == "int" ? "float" : m.Type)).ToList());
                var value = new PortList { new("Value", "any") };
                if (type == "Make")
                    (inputs, outputs) = (own, value);
                else
                    (inputs, outputs) = (value, own);
                break;
            case "Call":
                (inputs, outputs) = Call(data, nodes);
                break;
        }
        return (inputs, outputs);
    }

    private PortList Named(List<(string Name, string Type)> list)
    {
        var ports = new PortList();
        foreach (var (name, type) in list)
            ports.Add(name, PortOf(type));
        return ports;
    }

    /// <summary>Метод чужого объекта: кружки — по его логике (методы других графов проекта).</summary>
    private (PortList, PortList) Foreign(JsonObject values)
    {
        var method = project.Foreign[Project.Text(values["Logic"])]?[Project.Text(values["Method"])] as JsonArray;
        var args = method is null ? [] : (method[0] as JsonArray ?? []).Select(a => (Project.Text(a![0]), Project.Text(a[1]))).ToList();
        string result = method is null ? "none" : Project.Text(method[1]);
        var inputs = new PortList { new("Do", "flow"), new("Target", "object") };
        inputs.AddRange(Named(args));
        var outputs = new PortList { new("Then", "flow") };
        if (result != "none")
            outputs.Add("Result", PortOf(result));
        return (inputs, outputs);
    }

    private (PortList, PortList) Call(JsonObject data, Nodes nodes)
    {
        var method = MethodOf(data, nodes);
        var mine = method is null ? [] : Values(method);
        var own = method is null ? null : Promised(method, nodes);
        var inputs = new PortList { new("Do", "flow") };
        inputs.AddRange(Named(own ?? Params(mine)));
        var outputs = new PortList { new("Then", "flow") };
        if (Returns(mine) != "none")
            outputs.Add("Result", PortOf(Returns(mine)));
        return (inputs, outputs);
    }
}

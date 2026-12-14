using System.Text.Json.Nodes;

namespace PG.LogicGraph;

/// <summary>
/// Сборщик графа «Логика» в компонент C# (её решение 14.12: сборщик — на C#, как и всё остальное). Редактор присылает
/// граф и всё, что надо знать о проекте; в ответ — текст .cs и что не так в графе.
/// </summary>
public static class Compiler
{
    /// <summary>Запрос: name — имя файла графа, nodes — узлы и провода, source — путь графа в проекте, остальное — о проекте.</summary>
    public static (string Code, List<string> Problems) Compile(JsonObject request)
    {
        var project = new Project(Obj(request, "specs"), Obj(request, "types"), Obj(request, "foreign"), Obj(request, "interfaces"),
            (request["components"] as JsonArray ?? []).Select(c => Project.Text(c)), Obj(request, "assets"));
        var graph = new Graph(new Nodes(Obj(request, "nodes")), project);
        string name = Names.NameOf(Project.Text(request["name"]));
        graph.Owner = name;
        var writer = new ComponentWriter(graph, name, Obj(request, "faces"));
        string code = writer.Code(Project.Text(request["source"]));
        Unwired(graph);
        return (code, graph.Problems);
    }

    private static JsonObject Obj(JsonObject request, string key) => request[key] as JsonObject ?? [];

    /// <summary>
    /// Действие без белого провода в Do не выполнится никогда (её 12.12: Branch → Log не срабатывал, потому что от
    /// OnTriggerEnter к Branch не было провода, а сборка молчала).
    /// </summary>
    private static void Unwired(Graph graph)
    {
        foreach (var node in graph.Nodes.Ids)
            if (graph.PortsOf(node).In.Get("Do") == "flow" && graph.Into(node, "Do") is null)
                graph.Problems.Add($"{graph.Kind(node)}: к входу Do не подходит белый провод — узел не сработает");
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;

namespace PG.EditorHost;

/// <summary>
/// Сборщик графов «Логики» для редактора (её решение 14.12: сборщик на C#, PG.LogicGraph). Редактор держит один такой
/// процесс (<c>--logic</c>) и шлёт строку JSON на граф: узлы и всё, что надо знать о проекте. В ответ — строка
/// {"code", "problems"}. Строка {"convert": true} — какие пары типов провод переводит сам (для проверки редактора).
/// </summary>
public static class LogicServer
{
    public static int Run(TextReader input, TextWriter output)
    {
        while (input.ReadLine() is { } line)
        {
            output.WriteLine(Answer(line));
            output.Flush();
        }
        return 0;
    }

    private static string Answer(string line)
    {
        try
        {
            var request = JsonNode.Parse(line)!.AsObject();
            if (request.ContainsKey("convert"))
                return JsonSerializer.Serialize(new { convert = PG.LogicGraph.Graph.Conversions() });
            var (code, problems) = PG.LogicGraph.Compiler.Compile(request);
            return JsonSerializer.Serialize(new { code, problems });
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
        {
            return JsonSerializer.Serialize(new { code = "", problems = new[] { $"сборщик «Логики»: {e.Message}" } });
        }
    }
}

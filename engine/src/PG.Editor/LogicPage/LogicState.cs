using System.Text.Json;

namespace PG.Editor.LogicPage;

/// <summary>Переменная открытого графа: узел Variable. On — выделена.</summary>
public sealed record LogicVariable(string Id, string Name, string Type, bool On);

/// <summary>Файл интерфейса или своего типа в проекте. Kind у типа — enum или struct, у интерфейса пусто.</summary>
public sealed record LogicFile(string Path, string Name, string Kind);

/// <summary>Строка списка: метод интерфейса (Type — что принимает), поле структуры (Type — его тип) или значение перечисления (Type пуст).</summary>
public sealed record NamedRow(string Name, string Type);

/// <summary>
/// Список файлов проекта (интерфейсы или свои типы) и то, что внутри выбранного.
/// RowTypes — из чего выбирать Type у строки; пусто — у строки только имя (значения перечисления).
/// </summary>
public sealed record LogicFiles(IReadOnlyList<LogicFile> Items, string Chosen, string Kind, IReadOnlyList<NamedRow> Rows, IReadOnlyList<string> RowTypes)
{
    public static readonly LogicFiles Empty = new([], "", "", [], []);
}

/// <summary>Что вкладка «Логика» показывает вокруг графа: ответ команды logic_page_state.</summary>
public sealed class LogicState
{
    public static readonly LogicState Empty = new();

    /// <summary>Открытый граф; пусто — граф ещё без файла.</summary>
    public string File { get; private init; } = "";

    /// <summary>Открыт ли проект: без него не создать ни интерфейс, ни тип.</summary>
    public bool Project { get; private init; }

    /// <summary>Строка рядом с «Собрать»: что сейчас происходит.</summary>
    public string Status { get; private init; } = "";

    public IReadOnlyList<LogicVariable> Variables { get; private init; } = [];

    public LogicFiles Interfaces { get; private init; } = LogicFiles.Empty;

    public LogicFiles Types { get; private init; } = LogicFiles.Empty;

    /// <summary>Открытый граф реализует выбранный интерфейс.</summary>
    public bool Uses { get; private init; }

    /// <summary>Галочку «реализует» можно менять: у графа есть файл.</summary>
    public bool CanUse { get; private init; }

    public static LogicState Read(JsonElement answer)
    {
        var interfaces = answer.GetProperty("interfaces");
        var types = answer.GetProperty("types");
        bool isStruct = Text(types, "kind") is "struct" or "data";            // у строк есть Type
        return new LogicState
        {
            File = Text(answer, "file"),
            Project = answer.GetProperty("project").GetBoolean(),
            Status = Text(answer, "status"),
            Variables = [.. answer.GetProperty("variables").EnumerateArray().Select(Variable)],
            Interfaces = Files(interfaces, "methods", "Takes", Names(interfaces, "takes")),
            Types = Files(types, "rows", "Type", isStruct ? Names(types, "member_types") : []),
            Uses = interfaces.GetProperty("uses").GetBoolean(),
            CanUse = interfaces.GetProperty("can_use").GetBoolean(),
        };
    }

    private static LogicVariable Variable(JsonElement v) => new(Text(v, "id"), Text(v, "name"), Text(v, "type"), v.GetProperty("on").GetBoolean());

    /// <summary>Список файлов из ответа: rows — как в нём названы строки выбранного файла, type — как в строке названо то, что выбирают из списка.</summary>
    private static LogicFiles Files(JsonElement from, string rows, string type, IReadOnlyList<string> rowTypes)
    {
        List<LogicFile> items = [.. from.GetProperty("items").EnumerateArray().Select(i => new LogicFile(Text(i, "path"), Text(i, "name"), Text(i, "kind")))];
        List<NamedRow> shown = [.. from.GetProperty(rows).EnumerateArray().Select(r => new NamedRow(Text(r, "Name"), Text(r, type)))];
        return new LogicFiles(items, Text(from, "chosen"), Text(from, "kind"), shown, rowTypes);
    }

    private static List<string> Names(JsonElement from, string name) => [.. from.GetProperty(name).EnumerateArray().Select(n => n.GetString() ?? "")];

    private static string Text(JsonElement from, string name) =>
        from.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
}

/// <summary>Кому части вкладки «Логика» говорят, что сделали: окно передаёт просьбу редактору и перечитывает показанное.</summary>
public interface ILogicEdits
{
    /// <summary>Просьба редактору. Возвращает его ответ; null — редактор отказал.</summary>
    JsonElement? Call(string command, Dictionary<string, object?> with);
}

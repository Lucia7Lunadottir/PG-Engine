using System.Numerics;
using System.Text.Json;

namespace PG.Editor;

/// <summary>Редактор отказался выполнить просьбу: объяснение внутри.</summary>
public sealed class EditorException(string message) : Exception(message);

/// <summary>
/// Редактор, который отвечает окнам внутри того же процесса — хозяин окон на C# (Shell), без Python. Вопросы — те же, что
/// окна задавали Python («inspected», «profiler_reports»…), ответы — тот же JSON.
/// </summary>
public interface IEditorAnswers
{
    /// <summary>Ответ на вопрос окна; отказ — EditorException.</summary>
    JsonElement Answer(string name, Dictionary<string, object?> with);

    /// <summary>Сообщение окна редактору (нарисовано, ошибка, «откройте файл»…).</summary>
    void Post(object message);
}

/// <summary>Разговор с редактором: по строке JSON туда и обратно — или, у хозяина окон на C#, прямо в том же процессе.</summary>
public sealed class Bridge
{
    private readonly Queue<JsonElement> waiting = new();
    private readonly TextReader? input;
    private readonly TextWriter? output;
    private readonly IEditorAnswers? local;
    private int number;

    public Bridge(TextReader input, TextWriter output) => (this.input, this.output) = (input, output);

    /// <summary>Внутри процесса: вопросы — local, а сообщения хозяину кладутся в очередь Next.</summary>
    public Bridge(IEditorAnswers local) => this.local = local;

    /// <summary>Хозяин окон кладёт сообщение для окон (ввод, «открыть окно»).</summary>
    public void Put(JsonElement message) => waiting.Enqueue(message);

    /// <summary>Следующее сообщение; null — редактор закрылся (у хозяина окон — очередь пуста).</summary>
    public JsonElement? Next() => waiting.TryDequeue(out var first) ? first : local is null ? Read() : null;

    public void Send(object message)
    {
        if (local is not null)
        {
            local.Post(message);
            return;
        }
        output!.WriteLine(JsonSerializer.Serialize(message));
        output.Flush();
    }

    /// <summary>Попросить редактор и дождаться ответа. Что придёт тем временем, подождёт своей очереди.</summary>
    public JsonElement Call(string name, Dictionary<string, object?>? with = null)
    {
        if (local is not null) return local.Answer(name, with ?? []);
        int id = ++number;
        Send(new Dictionary<string, object?> { ["type"] = "call", ["id"] = id, ["do"] = name, ["with"] = with ?? [] });
        while (Read() is { } message)
        {
            if (message.GetProperty("type").GetString() != "reply" || message.GetProperty("id").GetInt32() != id)
            {
                waiting.Enqueue(message);
                continue;
            }
            if (message.GetProperty("ok").GetBoolean()) return message.GetProperty("result");
            throw new EditorException(message.GetProperty("error").GetString() ?? "?");
        }
        throw new EditorException("Редактор закрылся");
    }

    private JsonElement? Read() => input!.ReadLine() is { } line ? JsonDocument.Parse(line).RootElement.Clone() : null;

    // --- значения ----------------------------------------------------------------------
    /// <summary>Значение C# в виде, понятном редактору.</summary>
    public static object? Plain(object? value) => value switch
    {
        Vector3 v => List(v),
        Vector2 v => new[] { v.X, v.Y },
        Enum e => e.ToString(),
        SceneObject o => o.Id,
        null => "",
        _ => value,
    };

    public static float[] List(Vector3 v) => [v.X, v.Y, v.Z];

    public static Vector3 Vector(JsonElement json) => json.ValueKind == JsonValueKind.Array && json.GetArrayLength() == 3
        ? new Vector3(json[0].GetSingle(), json[1].GetSingle(), json[2].GetSingle()) : throw new InvalidOperationException("Это не Vector3");
}

using System.Numerics;
using System.Text.Json;

namespace PG.Editor;

/// <summary>Редактор отказался выполнить просьбу: объяснение внутри.</summary>
public sealed class EditorException(string message) : Exception(message);

/// <summary>Разговор с редактором: по строке JSON туда и обратно.</summary>
public sealed class Bridge(TextReader input, TextWriter output)
{
    private readonly Queue<JsonElement> waiting = new();
    private int number;

    /// <summary>Следующее сообщение; null — редактор закрылся.</summary>
    /// <summary>В очереди уже ждёт сообщение этого вида: «сцена поменялась» второй раз подряд разбирать незачем.</summary>
    public bool Waiting(string type) => waiting.Any(m => m.GetProperty("type").GetString() == type);

    public JsonElement? Next() => waiting.TryDequeue(out var first) ? first : Read();

    public void Send(object message)
    {
        output.WriteLine(JsonSerializer.Serialize(message));
        output.Flush();
    }

    /// <summary>Попросить редактор и дождаться ответа. Что придёт тем временем, подождёт своей очереди.</summary>
    public JsonElement Call(string name, Dictionary<string, object?>? with = null)
    {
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

    private JsonElement? Read() => input.ReadLine() is { } line ? JsonDocument.Parse(line).RootElement.Clone() : null;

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

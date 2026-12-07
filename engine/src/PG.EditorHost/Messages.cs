using System.Collections.Concurrent;
using System.Text.Json;

namespace PG.EditorHost;

/// <summary>
/// Разговор с редактором: по одной строке JSON. Редактор закрылся — приходит null.
/// Список сообщений описан в docs/PROTOCOL.md.
/// </summary>
public sealed class Messages
{
    private readonly BlockingCollection<JsonElement?> inbox = [];
    private readonly TextWriter output;

    public Messages(TextReader input, TextWriter output)
    {
        this.output = output;
        new Thread(() => Read(input)) { IsBackground = true, Name = "Editor messages" }.Start();
    }

    /// <summary>Ждать следующее сообщение.</summary>
    public JsonElement? Take() => inbox.Take();

    public void Send(object message)
    {
        output.WriteLine(JsonSerializer.Serialize(message));
        output.Flush();
    }

    private void Read(TextReader input)
    {
        while (input.ReadLine() is { } line)
        {
            try
            {
                using var json = JsonDocument.Parse(line);
                inbox.Add(json.RootElement.Clone());
            }
            catch (JsonException e)
            {
                Console.Error.WriteLine($"bad message: {e.Message}");
            }
        }
        inbox.Add(null);
    }
}

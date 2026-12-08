using System.Text.Json;

namespace PG.EditorHost;

/// <summary>
/// Собранной игре редактор не нужен: сообщения она пишет себе сама. Первое — «вот сцена», дальше каждый кадр «вот что нажато» и «рисуй».
/// </summary>
public sealed class PlayerMessages(PlayerSetup setup, PlayerWindow? window) : Messages
{
    private readonly Queue<JsonElement> waiting = new([setup.Start]);
    private (int Width, int Height) size;
    private JsonElement frame;

    public Stride.Engine.Game? Game { get; set; }

    /// <summary>Что делать перед каждым кадром; false — пора закончить.</summary>
    public Func<bool> Going { get; set; } = static () => true;

    public bool Failed { get; private set; }

    public override JsonElement? Take()
    {
        if (waiting.TryDequeue(out var first)) return first;
        if (!Going()) return null;
        if (window?.Pressed() is { } input) waiting.Enqueue(input);
        waiting.Enqueue(Frame());
        return waiting.Dequeue();
    }

    private JsonElement Frame()
    {
        var back = Game!.GraphicsDevice.Presenter.BackBuffer;
        if (size != (back.Width, back.Height)) (size, frame) = ((back.Width, back.Height), JsonSerializer.SerializeToElement(new { type = "frame", width = back.Width, height = back.Height }));
        return frame;
    }

    public override void Send(object message)
    {
        var json = JsonSerializer.SerializeToElement(message);
        if (json.GetProperty("type").GetString() != "error") return;        // остальное интересно только редактору
        Failed = true;
        Console.Error.WriteLine($"error: {(json.TryGetProperty("key", out var key) ? key + " " : "")}{(json.TryGetProperty("text", out var text) ? text : "")}");
    }
}

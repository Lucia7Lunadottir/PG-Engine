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

    /// <summary>Игрок ушёл в другое окно: игра ждёт.</summary>
    public bool Asleep
    {
        get => asleep;
        set
        {
            if (asleep == value) return;
            asleep = value;
            Console.Error.WriteLine(value ? "window: waiting" : "window: going");
            waiting.Enqueue(JsonSerializer.SerializeToElement(new { type = "pause", on = value }));
        }
    }

    private bool asleep;

    /// <summary>Что делать перед каждым кадром; false — пора закончить.</summary>
    public Func<bool> Going { get; set; } = static () => true;

    public bool Failed { get; private set; }

    /// <summary>Последний отчёт профайлера: часть кадра — [в среднем, худший раз].</summary>
    public JsonElement Profile { get; private set; }

    /// <summary>Включить профайлер.</summary>
    public void Measure() => waiting.Enqueue(JsonSerializer.SerializeToElement(new { type = "profile", on = true }));

    public override JsonElement? Take()
    {
        if (waiting.TryDequeue(out var first)) return first;
        if (!Going()) return null;
        if (asleep) Thread.Sleep(50);       // на паузе незачем занимать видеокарту
        if (window?.Pressed() is { } input) waiting.Enqueue(input);
        waiting.Enqueue(Frame());
        return waiting.Dequeue();
    }

    /// <summary>Повернуть камеру, будто мышью.</summary>
    public void Turn(float by) => waiting.Enqueue(JsonSerializer.SerializeToElement(new { type = "input", pressed = Array.Empty<string>(), dx = by, dy = 0f }));

    private JsonElement Frame()
    {
        var back = Game!.GraphicsDevice.Presenter.BackBuffer;
        if (size != (back.Width, back.Height)) (size, frame) = ((back.Width, back.Height), JsonSerializer.SerializeToElement(new { type = "frame", width = back.Width, height = back.Height }));
        return frame;
    }

    public override void Send(object message)
    {
        var json = JsonSerializer.SerializeToElement(message);
        if (json.GetProperty("type").GetString() == "profile") Profile = json.GetProperty("parts");
        if (json.GetProperty("type").GetString() != "error") return;        // остальное интересно только редактору
        Failed = true;
        Console.Error.WriteLine($"error: {(json.TryGetProperty("key", out var key) ? key + " " : "")}{(json.TryGetProperty("text", out var text) ? text : "")}");
    }
}

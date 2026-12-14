using System.Text.Json;
using PG.Core;
using PG.Sounds;

namespace PG.EditorHost;

/// <summary>
/// Послушать файл в редакторе. Туда: {"look": путь} — длина и картинка звука; {"play": путь, "from": секунды, "loop", "start", "end"}; {"stop": true}.
/// Обратно: {"look", "length", "rate", "channels", "peaks"} и, пока играет, {"at": секунды}.
/// </summary>
public static class SoundServer
{
    private const int Peaks = 400, Period = 40;

    public static void Run(TextReader input, TextWriter output)
    {
        using var lines = new System.Collections.Concurrent.BlockingCollection<string>();
        new Thread(() =>
        {
            while (input.ReadLine() is { } line) lines.Add(line);
            lines.CompleteAdding();
        }) { IsBackground = true }.Start();
        void Say(object answer)
        {
            output.WriteLine(JsonSerializer.Serialize(answer));
            output.Flush();
        }
        using var listen = new ListenOnce(Environment.GetEnvironmentVariable("PG_SILENT") == "1");
        while (!lines.IsCompleted)
        {
            if (lines.TryTake(out var line, listen.Playing ? Period : Timeout.Infinite))
                Obey(line, listen, Say);
            if (listen.Step(Period / 1000f) is { } at) Say(new { at });
        }
    }

    private static void Obey(string line, ListenOnce listen, Action<object> say)
    {
        using var json = JsonDocument.Parse(line);
        var c = new ComponentReader(json.RootElement);
        if (c.Text("look", "") is { Length: > 0 } file)
        {
            var found = AudioDevice.Look(file, Peaks);
            say(new { look = file, length = found?.Length ?? 0, rate = found?.Rate ?? 0, channels = found?.Channels ?? 0, peaks = found?.Peaks ?? [] });
        }
        if (c.Bool("stop", false)) listen.Stop();
        if (c.Text("play", "") is { Length: > 0 } play)
            listen.Play(play, c.Float("from", 0), c.Bool("loop", false) ? (c.Float("start", 0), c.Float("end", 0)) : null);
    }
}

using System.Diagnostics;
using System.Text.Json;

namespace PG.Editor;

/// <summary>
/// Окна на C# отвечали дольше Slow: какое сообщение, сколько миллисекунд и какое окно дольше всех рисовалось.
/// Пишется в тот же журнал, что и зависания Python-части: ~/.cache/pg-engine/stalls.log.
/// </summary>
public static class StallLog
{
    public const double Slow = 250;

    private static readonly string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "pg-engine", "stalls.log");

    /// <summary>Сообщение message разобрано за elapsed; slowest — окно и сколько оно рисовалось.</summary>
    public static void Note(JsonElement message, Stopwatch elapsed, (string View, double Ms) slowest)
    {
        double ms = elapsed.Elapsed.TotalMilliseconds;
        if (ms < Slow) return;
        string type = message.TryGetProperty("type", out var kind) ? kind.GetString() ?? "" : "";
        string view = message.TryGetProperty("view", out var named) ? named.GetString() ?? "" : "";
        try
        {
            System.IO.File.AppendAllText(File, $"[C# окна] {DateTime.Now:HH:mm:ss} {type} {view}: {ms:0} мс; дольше всех рисовалось {slowest.View} — {slowest.Ms:0} мс\n");
        }
        catch (IOException)
        {
        }
    }
}

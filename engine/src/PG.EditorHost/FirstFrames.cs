using System.Diagnostics;

namespace PG.EditorHost;

/// <summary>
/// Первые кадры после запуска: на что уходит время, по шагам — в журнал (stderr). Её 17.12: Play «бесконечно грузится» —
/// первый кадр 49 с в энергосбережении; профайлер его не видит, отчёты идут только после первого кадра.
/// </summary>
public sealed class FirstFrames
{
    private const int Count = 3;
    private static int done;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly List<string> steps = [];
    private long last;

    public static FirstFrames Current { get; private set; } = new();

    public static FirstFrames Start() => Current = new FirstFrames();

    public void Note(string step)
    {
        if (done >= Count) return;
        long now = clock.ElapsedMilliseconds;
        steps.Add($"{step} {now - last} ms");
        last = now;
    }

    public void Done()
    {
        if (done >= Count) return;
        done++;
        Console.Error.WriteLine($"first frame {done}: " + string.Join(", ", steps));
    }
}

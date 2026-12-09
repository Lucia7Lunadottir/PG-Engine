using System.Collections.Concurrent;

namespace PG.Sounds;

/// <summary>Звуки Timeline в игре.</summary>
public sealed unsafe partial class AudioPlayer
{
    private readonly ConcurrentQueue<TimedSound> timed = new();
    private readonly List<TimedSound> timedNow = [];
    private TimedVoices? timedVoices;

    public void Timed(TimedSound sound) => timed.Enqueue(sound);

    private void TimedVoices(Ears listener, float delta)
    {
        timedNow.Clear();
        while (timed.TryDequeue(out var s)) timedNow.Add(s);
        (timedVoices ??= new TimedVoices(Open)).Step(timedNow, listener, delta);
    }
}

using System.Collections.Concurrent;

namespace PG.Sounds;

/// <summary>Звуки Timeline: их называют каждый кадр, поэтому пауза, перемотка и смена скорости работают сами.</summary>
public sealed unsafe partial class AudioPlayer
{
    /// <summary>Насколько голос может разойтись с Timeline, прежде чем его переставят: чаще — слышны щелчки.</summary>
    private const float Drift = .2f;

    private readonly ConcurrentQueue<TimedSound> timed = new();
    private readonly Dictionary<string, (Voice? Voice, string Clip)> timedVoices = [];
    private readonly HashSet<string> heard = [];

    public void Timed(TimedSound sound) => timed.Enqueue(sound);

    private void TimedVoices(Ears listener, float delta)
    {
        heard.Clear();
        while (timed.TryDequeue(out var s))
        {
            heard.Add(s.Key);
            if (!timedVoices.TryGetValue(s.Key, out var o) || o.Clip != s.Clip)
            {
                o.Voice?.Dispose();
                timedVoices[s.Key] = o = (Open(s.Clip, string.IsNullOrEmpty(s.Group) ? Mixer.Usual : s.Group), s.Clip);
                o.Voice?.Seek(s.At);
            }
            if (o.Voice is not { } voice) continue;
            if (MathF.Abs(voice.Time - s.At) > Drift) voice.Seek(s.At);
            (voice.Volume, voice.Spatial, voice.Position) = (s.Volume, s.Position is not null, s.Position ?? default);
            if (s.Playing && !voice.Playing && !voice.Ended) voice.Play();
            else if (!s.Playing && voice.Playing) voice.Pause();
            voice.Update(listener, delta);
        }
        foreach (var key in timedVoices.Keys.Where(k => !heard.Contains(k)).ToList())
        {
            timedVoices[key].Voice?.Dispose();
            timedVoices.Remove(key);
        }
    }
}

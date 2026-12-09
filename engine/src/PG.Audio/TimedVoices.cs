namespace PG.Sounds;

/// <summary>
/// Голоса Timeline: их называют каждый кадр, поэтому пауза, перемотка и смена скорости работают сами. О ком в кадре не сказали — замолкает.
/// Один и тот же для звука игры (AudioPlayer) и для окна Timeline в редакторе (PreviewSounds).
/// </summary>
internal sealed class TimedVoices(Func<string, string, Voice?> open)
{
    /// <summary>Насколько голос может разойтись с Timeline, прежде чем его переставят: чаще — слышны щелчки.</summary>
    private const float Drift = .2f;

    private readonly Dictionary<string, (Voice? Voice, string Clip)> voices = [];
    private readonly HashSet<string> heard = [];

    public bool Any => voices.Count > 0;

    /// <summary>Сколько звучит прямо сейчас.</summary>
    public int Playing => voices.Values.Count(v => v.Voice is { Playing: true });

    public void Step(IEnumerable<TimedSound> asked, Ears listener, float delta)
    {
        heard.Clear();
        foreach (var s in asked)
        {
            heard.Add(s.Key);
            if (!voices.TryGetValue(s.Key, out var o) || o.Clip != s.Clip)
            {
                o.Voice?.Dispose();
                voices[s.Key] = o = (open(s.Clip, s.Group), s.Clip);
                o.Voice?.Seek(s.At);
            }
            if (o.Voice is not { } voice) continue;
            if (MathF.Abs(voice.Time - s.At) > Drift) voice.Seek(s.At);
            (voice.Volume, voice.Spatial, voice.Position) = (s.Volume, s.Position is not null, s.Position ?? default);
            if (s.Playing && !voice.Playing && !voice.Ended) voice.Play();
            else if (!s.Playing && voice.Playing) voice.Pause();
            voice.Update(listener, delta);
        }
        foreach (var key in voices.Keys.Where(k => !heard.Contains(k)).ToList())
        {
            voices[key].Voice?.Dispose();
            voices.Remove(key);
        }
    }
}

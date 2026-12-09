using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>Объект включён, пока идёт кусок, и выключен вне кусков. После остановки остаётся каким был.</summary>
public sealed class ActivationTrackPlayer : TrackPlayer<ActivationTrack>
{
    private readonly Dictionary<string, bool> shown = [];

    protected override void Play(ActivationTrack track, in TrackFrame frame)
    {
        string id = frame.Target(track), key = KeyOf(frame.Director, track);
        if (id.Length == 0) return;
        float time = frame.Time;
        bool on = track.Items.Any(i => time >= i.Start && time < i.End);
        if (shown.TryGetValue(key, out bool was) && was == on) return;
        shown[key] = on;
        new ObjectLink(id).SetActive(on);
    }

    protected override void Stop(ActivationTrack track, string director, string target) => shown.Remove(KeyOf(director, track));
}

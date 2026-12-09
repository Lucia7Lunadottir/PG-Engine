using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>Частицы и VFX: кусок начался — запустить (и выпустить Burst, послать Event, выставить числа), кончился — остановить.</summary>
public sealed class EffectTrackPlayer(World world) : TrackPlayer<EffectTrack>
{
    private readonly Dictionary<string, EffectItem?> running = [];

    protected override void Play(EffectTrack track, in TrackFrame frame)
    {
        string id = frame.Target(track), key = KeyOf(frame.Director, track);
        if (id.Length == 0) return;
        float time = frame.Time;
        var item = track.Items.FirstOrDefault(i => time >= i.Start && time < i.End);
        running.TryGetValue(key, out var before);
        if (ReferenceEquals(item, before)) return;
        running[key] = item;
        if (before is not null && item is null) Halt(track, id);
        if (item is not null && frame.Playing) Start(track, id, item);
    }

    private void Start(EffectTrack track, string id, EffectItem item)
    {
        if (track.Kind == "Vfx" && world.Vfx is { } vfx)
        {
            foreach (var (name, value) in item.Values) vfx.Set(id, name, value);
            vfx.Play(id);
            if (item.Event.Length > 0) vfx.Send(id, item.Event);
        }
        else if (world.Particles is { } particles)
        {
            particles.Play(id);
            if (item.Burst > 0) particles.Emit(id, item.Burst, null);
        }
    }

    private void Halt(EffectTrack track, string id)
    {
        if (track.Kind == "Vfx") world.Vfx?.Stop(id);
        else world.Particles?.Stop(id);
    }

    protected override void Stop(EffectTrack track, string director, string target)
    {
        if (running.Remove(KeyOf(director, track), out var item) && item is not null && target.Length > 0) Halt(track, target);
    }
}

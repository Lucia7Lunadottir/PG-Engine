using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>Частицы и VFX: кусок начался — запустить (и выпустить Burst, послать Event, выставить числа), кончился — остановить.</summary>
public sealed class EffectTrackPlayer(World world) : TrackPlayer<EffectTrack>
{
    private readonly Dictionary<string, int> running = [];        // какой по счёту кусок идёт; -1 — никакой. По номеру: окно редактора присылает файл заново каждый кадр

    protected override void Play(EffectTrack track, in TrackFrame frame)
    {
        string id = frame.Target(track), key = KeyOf(frame.Director, track);
        if (id.Length == 0) return;
        float time = frame.Time;
        int index = -1;
        for (int i = 0; i < track.Items.Count && index < 0; i++)
            if (time >= track.Items[i].Start && time < track.Items[i].End) index = i;
        bool same = running.TryGetValue(key, out int before) && before == index;
        running[key] = index;
        // вне кусков эффект держим выключенным каждый кадр: его могли пересоздать (поправили настройки), и он начал бы сам. Запуск — один раз на кусок
        if (index < 0) Halt(track, id);
        else if (!same) Start(track, id, track.Items[index]);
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
        if (running.Remove(KeyOf(director, track), out int index) && index >= 0 && target.Length > 0)
            Halt(track, target);
    }
}

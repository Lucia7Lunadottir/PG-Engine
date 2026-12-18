using PG.Cameras;
using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Дорожка «Камера»: пока идёт клип, снимает виртуальная камера дорожки — её важность не в счёт. Переход между камерами —
/// по настройкам Blend самой камеры, на которую переключились. Остановили Director — камеры снова выбираются по важности.
/// </summary>
public sealed class CameraTrackPlayer(World world) : TrackPlayer<CameraTrack>
{
    private readonly Dictionary<string, string> directing = [];         // ключ дорожки → камера, которой она сейчас велит снимать

    protected override void Play(CameraTrack track, in TrackFrame frame)
    {
        string id = frame.Target(track), key = KeyOf(frame.Director, track);
        float time = frame.Time;
        bool on = id.Length > 0 && track.Items.Any(i => time >= i.Start && time < i.End);
        directing.TryGetValue(key, out var was);
        if (on && was == id) return;
        if (was is not null) Release(key, was);
        if (!on) return;
        if (Control(id) is not { } entity) return;
        entity.GetComponent<CameraControl>().Directed++;
        directing[key] = id;
    }

    protected override void Stop(CameraTrack track, string director, string target)
    {
        var key = KeyOf(director, track);
        if (directing.TryGetValue(key, out var was)) Release(key, was);
    }

    private void Release(string key, string id)
    {
        directing.Remove(key);
        if (Control(id) is not { } entity) return;
        ref var control = ref entity.GetComponent<CameraControl>();
        control.Directed = Math.Max(0, control.Directed - 1);
    }

    private Friflo.Engine.ECS.Entity? Control(string id) =>
        world.Find(id) is { IsNull: false } entity && entity.HasComponent<CameraControl>() ? entity : null;
}

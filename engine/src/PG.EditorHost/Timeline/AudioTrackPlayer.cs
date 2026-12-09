using PG.Core.Timeline;
using PG.Rendering;

namespace PG.EditorHost.Timeline;

/// <summary>Звуки дорожки: называет плееру каждый кадр, что звучит, с какой секунды файла и как громко. Перекрытие — плавный переход.</summary>
/// <remarks>sounds — куда называть звуки: в игре звук мира, в редакторе — свой (PreviewSounds).</remarks>
public sealed class AudioTrackPlayer(Func<ITimedSounds?> sounds, SceneView view) : TrackPlayer<AudioTrack>
{
    protected override void Play(AudioTrack track, in TrackFrame frame)
    {
        if (sounds() is not { } sound) return;
        string id = frame.Target(track);
        System.Numerics.Vector3? place = null;
        for (int i = 0; i < track.Items.Count; i++)
        {
            var item = track.Items[i];
            if (frame.Time < item.Start || frame.Time >= item.End || item.Sound.Length == 0) continue;
            if (item.Spatial && place is null && id.Length > 0 && view.Find(id) is { } entity)
            {
                entity.Transform.UpdateWorldMatrix();
                var m = entity.Transform.WorldMatrix;
                place = new System.Numerics.Vector3(m.M41, m.M42, m.M43);
            }
            float at = item.Offset + (frame.Time - item.Start);
            sound.Timed(new TimedSound($"{KeyOf(frame.Director, track)}/{i}", item.Sound, at, TimelineMath.Volume(track.Items, i, frame.Time), item.Group, item.Spatial ? place : null, frame.Playing));
        }
    }
}

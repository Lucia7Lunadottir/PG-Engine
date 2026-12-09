using System.Numerics;
using PG.Core.Animation;
using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>Любое поле по ключам: «Light.Intensity», «Material.Color», «VolumetricFog.Density», поля своих скриптов. Меняет так же, как клип анимации.</summary>
public sealed class PropertyTrackPlayer(FieldAnimation fields) : TrackPlayer<PropertyTrack>
{
    private readonly Dictionary<string, (Clip Clip, Vector3[] Value)> clips = [];

    protected override void Play(PropertyTrack track, in TrackFrame frame)
    {
        string id = frame.Target(track);
        if (id.Length == 0 || track.Field.IndexOf('.') <= 0 || track.Keys.Count == 0) return;
        var key = KeyOf(frame.Director, track);
        if (!clips.TryGetValue(key, out var made) || !made.Clip.Fields.ContainsKey(track.Field))
        {
            var value = new Vector3[1];
            clips[key] = made = (new Clip(track.Field, 1, false, []) { Fields = new Dictionary<string, Vector3[]> { [track.Field] = value } }, value);
        }
        made.Value[0] = TimelineMath.Sample(track.Keys, frame.Time);
        fields.Apply(id, made.Clip, 0);
    }

    protected override void Stop(PropertyTrack track, string director, string target) => clips.Remove(KeyOf(director, track));
}

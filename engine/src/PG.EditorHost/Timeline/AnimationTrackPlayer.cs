using System.Numerics;
using PG.Core.Animation;
using PG.Core.Timeline;
using PG.Rendering.Assets;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Клипы анимации. У персонажа с костями позу смешивает аниматор (клипы на перекрытии — с весами); у объекта без костей
/// (дверь, платформа) клип двигает его самого. Поля клипа (свет, материал) и дети в клипе родителя (меч в руке,
/// крыло) — от самого тяжёлого клипа. putBack — вернуть объект таким, как в сцене (в редакторе, когда Timeline встал).
/// </summary>
public sealed class AnimationTrackPlayer(World world, SceneAnimators animators, AssetLibrary assets, FieldAnimation fields,
    Action<string>? putBack = null) : TrackPlayer<AnimationTrack>
{
    private readonly Dictionary<string, MixLayer> layers = [];
    private readonly Dictionary<string, HashSet<string>> carried = [];      // дорожка → дети, которых двигал её клип
    private readonly List<(AnimationItem Item, float Weight)> now = [];

    protected override void Play(AnimationTrack track, in TrackFrame frame)
    {
        string id = frame.Target(track);
        if (id.Length == 0) return;
        var key = KeyOf(frame.Director, track);
        if (!layers.TryGetValue(key, out var layer)) layers[key] = layer = new MixLayer();
        layer.Clips.Clear();
        TimelineMath.Active(track.Items, frame.Time, now);
        (Clip Clip, float Part, float Weight) heaviest = default;
        foreach (var (item, weight) in now)
        {
            if (assets.Clip(item.Clip) is not { } clip) continue;
            float part = TimelineMath.LocalTime(item, frame.Time, clip.Length) / Math.Max(1e-4f, clip.Length);
            layer.Clips.Add((clip, part, weight));
            if (weight > heaviest.Weight) heaviest = (clip, part, weight);
        }
        if (track.Override)
        {
            // поверх: только кости маски и их дети (пустая маска — все), со своей силой; объект и поля не трогает
            (layer.Mask, layer.Weight) = (animators.MaskOf(id, track.Mask), track.Weight);
            animators.Layer(id, key, layer.Clips.Count > 0 ? layer : null);
            return;
        }
        animators.Override(id, layer.Clips.Count > 0 ? layer : null);
        if (heaviest.Clip is null) return;
        if (heaviest.Clip.Fields.Count > 0) fields.Apply(id, heaviest.Clip, heaviest.Part);
        if (heaviest.Clip.Own is { Positions: not null } or { Rotations: not null } or { Scales: not null })
            Move(id, layer);
        if (heaviest.Clip.Children.Count > 0)
        {
            if (!carried.TryGetValue(key, out var moved)) carried[key] = moved = [];
            ClipMotion.Children(heaviest.Clip, id, heaviest.Part * (heaviest.Clip.Frames - 1), fields.Child, world.Find, moved);
        }
    }

    /// <summary>Объект без костей: его клипы двигают его самого, со смешиванием.</summary>
    private void Move(string id, MixLayer layer)
    {
        if (world.Find(id) is not { IsNull: false } entity || !entity.HasComponent<Transform>()) return;
        ref var t = ref entity.GetComponent<Transform>();
        Vector3 position = default, scale = default;
        Quaternion turn = default;
        float positions = 0, turns = 0, scales = 0;
        foreach (var (clip, part, weight) in layer.Clips)
        {
            float at = part * (clip.Frames - 1);
            int low = (int)at, high = Math.Min(low + 1, clip.Frames - 1);
            float k = at - low;
            if (clip.Own.Positions is { } p)
                (position, positions) = (position + Vector3.Lerp(p[low], p[high], k) * weight, positions + weight);
            if (clip.Own.Scales is { } s)
                (scale, scales) = (scale + Vector3.Lerp(s[low], s[high], k) * weight, scales + weight);
            if (clip.Own.Rotations is { } r)
            {
                var q = Quaternion.Slerp(r[low], r[high], k);
                if (turns > 0 && Quaternion.Dot(turn, q) < 0) q = -q;
                (turn, turns) = (turn + q * weight, turns + weight);
            }
        }
        if (positions > 0) t.Position = position / positions;
        if (scales > 0) t.Scale = scale / scales;
        if (turns > 0) t.Rotation = Quaternion.Normalize(turn);
    }

    protected override void Stop(AnimationTrack track, string director, string target)
    {
        layers.Remove(KeyOf(director, track));
        if (carried.Remove(KeyOf(director, track), out var moved) && putBack is not null)
            foreach (var child in moved) putBack(child);
        if (target.Length == 0) return;
        if (track.Override) animators.Layer(target, KeyOf(director, track), null);
        else animators.Override(target, null);
    }
}

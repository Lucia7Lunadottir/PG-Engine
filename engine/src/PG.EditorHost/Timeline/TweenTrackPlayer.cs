using System.Numerics;
using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Перемещение по кривой. Откуда — From, а если его нет, то где объект был, когда кусок начался. Куда — To, объект ToObject или
/// To вдобавок к началу (Relative). После куска объект остаётся там, куда пришёл.
/// </summary>
public sealed class TweenTrackPlayer(World world) : TrackPlayer<TweenTrack>
{
    private readonly Dictionary<string, (int Item, Transform From)> started = [];        // какой по счёту кусок идёт и откуда он начал

    protected override void Play(TweenTrack track, in TrackFrame frame)
    {
        string id = frame.Target(track), key = KeyOf(frame.Director, track);
        if (id.Length == 0 || world.Find(id) is not { IsNull: false } entity || !entity.HasComponent<Transform>())
            return;
        ref var t = ref entity.GetComponent<Transform>();
        float time = frame.Time;
        int index = LastStarted(track, time);
        if (index < 0) return;
        var item = track.Items[index];
        // кусок узнаём по номеру, а не по ссылке: окно Timeline в редакторе присылает файл заново с каждым кадром
        if (!started.TryGetValue(key, out var s) || s.Item != index) started[key] = s = (index, t);
        float k = time >= item.End ? 1 : TimelineMath.Progress(item, time);
        var (from, to) = (Point(item.From, s.From, s.From, false), Target(item, entity, s.From));
        t.Position = Vector3.Lerp(from.Position, to.Position, k);
        t.Scale = Vector3.Lerp(from.Scale, to.Scale, k);
        t.Rotation = Quaternion.Normalize(Quaternion.Slerp(from.Rotation, to.Rotation, k));
    }

    private static int LastStarted(TweenTrack track, float time)
    {
        int found = -1;
        for (int i = 0; i < track.Items.Count; i++)
            if (time >= track.Items[i].Start) found = i;
        return found;
    }

    private Transform Target(TweenItem item, Friflo.Engine.ECS.Entity self, Transform start)
    {
        if (item.ToObject.Length > 0 && world.Find(item.ToObject) is { IsNull: false } other)
        {
            var place = world.PlaceOf(other);
            var parent = world.ParentOf(self);
            var local = parent.IsNull ? place.Translation : Vector3.Transform(place.Translation, Matrix4x4.Invert(world.PlaceOf(parent), out var back) ? back : Matrix4x4.Identity);
            var end = Point(item.To, start, start, item.Relative);
            return end with { Position = local + (item.To?.Position ?? Vector3.Zero) };
        }
        return Point(item.To, start, start, item.Relative);
    }

    /// <summary>Что в точке задано, то и берётся; остальное — как было в начале. relative — задано вдобавок к началу.</summary>
    private static Transform Point(TweenPoint? p, Transform start, Transform otherwise, bool relative)
    {
        if (p is null) return otherwise;
        var turn = p.Rotation is { } r ? Quaternion.Euler(r) : (Quaternion?)null;
        return otherwise with
        {
            Position = p.Position is { } at ? relative ? start.Position + at : at : otherwise.Position,
            Rotation = turn is { } q ? relative ? Quaternion.Normalize(start.Rotation * q) : q : otherwise.Rotation,
            Scale = p.Scale is { } size ? relative ? start.Scale * size : size : otherwise.Scale,
        };
    }

    protected override void Stop(TweenTrack track, string director, string target) => started.Remove(KeyOf(director, track));
}

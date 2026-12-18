using System.Numerics;
using System.Text.Json;

namespace PG.Core.Timeline;

/// <summary>Читает дорожку по её виду. Незнакомый вид — null: файл из новой версии движка не ломает старую.</summary>
internal static class TrackReader
{
    public static TimelineTrack? Read(JsonElement json)
    {
        var c = new ComponentReader(json);
        var (id, name, target, muted) = (c.Text("id", ""), c.Text("name", ""), c.Text("target", ""), c.Bool("muted", false));
        var clips = TimelineFile.Each(c.Json("clips"));
        return c.Text("type", "") switch
        {
            "Animation" => new AnimationTrack(id, name, target, muted, Sorted(clips, Animation))
            {
                Override = c.Bool("override", false), Weight = Math.Clamp(c.Float("weight", 1), 0, 1),
                Mask = [.. c.Text("mask", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
            },
            "Audio" => new AudioTrack(id, name, target, muted, Sorted(clips, Audio)),
            "Text" => new TextTrack(id, name, target, muted, c.Text("element", ""), Sorted(clips, Text)),
            "Particles" or "Vfx" => new EffectTrack(id, name, target, muted, c.Text("type", ""), Sorted(clips, Effect)),
            "Tween" => new TweenTrack(id, name, target, muted, Sorted(clips, Tween)),
            "Timeline" => new SubTimelineTrack(id, name, target, muted,
                Sorted(clips, j => Item(j, (s, l) => new SubTimelineItem(s, l, new ComponentReader(j).Text("timeline", ""), Math.Max(0, new ComponentReader(j).Float("offset", 0)))))),
            "Activation" => new ActivationTrack(id, name, target, muted, Sorted(clips, j => Item(j, (s, l) => new ActiveItem(s, l)))),
            "Camera" => new CameraTrack(id, name, target, muted, Sorted(clips, j => Item(j, (s, l) => new ActiveItem(s, l)))),
            "Property" => new PropertyTrack(id, name, target, muted, c.Text("field", ""), TimelineFile.Each(c.Json("keys")).Select(KeyOf).OrderBy(k => k.Time).ToList()),
            "Signal" => new SignalTrack(id, name, target, muted, TimelineFile.Each(c.Json("signals")).Select(SignalOf).OrderBy(s => s.Time).ToList()),
            _ => null,
        };
    }

    public static float EndOf(TimelineTrack track) => track switch
    {
        AnimationTrack t => Last(t.Items), AudioTrack t => Last(t.Items), TextTrack t => Last(t.Items), EffectTrack t => Last(t.Items),
        TweenTrack t => Last(t.Items), ActivationTrack t => Last(t.Items), SubTimelineTrack t => Last(t.Items), CameraTrack t => Last(t.Items),
        PropertyTrack t => t.Keys.Select(k => k.Time).DefaultIfEmpty(0).Max(),
        SignalTrack t => t.Signals.Select(s => s.Time).DefaultIfEmpty(0).Max(),
        _ => 0,
    };

    private static float Last<T>(IReadOnlyList<T> items) where T : TimelineItem => items.Select(i => i.End).DefaultIfEmpty(0).Max();

    private static List<T> Sorted<T>(IEnumerable<JsonElement> all, Func<JsonElement, T> read) where T : TimelineItem => all.Select(read).OrderBy(i => i.Start).ToList();

    private static T Item<T>(JsonElement json, Func<float, float, T> make) where T : TimelineItem
    {
        var c = new ComponentReader(json);
        var (start, length, blendIn, blendOut) = TimelineItem.Times(c);
        return make(start, length) with { BlendIn = blendIn, BlendOut = blendOut, BlendInCurve = c.Text("blendInCurve", ""), BlendOutCurve = c.Text("blendOutCurve", "") };
    }

    private static AnimationItem Animation(JsonElement j)
    {
        var c = new ComponentReader(j);
        return Item(j, (s, l) => new AnimationItem(s, l, c.Text("clip", ""), Math.Max(0, c.Float("offset", 0)), c.Float("speed", 1), c.Bool("loop", true)));
    }

    private static AudioItem Audio(JsonElement j)
    {
        var c = new ComponentReader(j);
        return Item(j, (s, l) => new AudioItem(s, l, c.Text("sound", ""), Math.Max(0, c.Float("offset", 0)), Math.Max(0, c.Float("volume", 1)), c.Text("group", "Effects"), c.Bool("spatial", false)));
    }

    private static TextItem Text(JsonElement j)
    {
        var c = new ComponentReader(j);
        return Item(j, (s, l) => new TextItem(s, l, c.Text("speaker", ""), c.Text("text", "")));
    }

    private static EffectItem Effect(JsonElement j)
    {
        var c = new ComponentReader(j);
        var values = new Dictionary<string, Vector4>();
        if (c.Json("values") is { ValueKind: JsonValueKind.Object } all)
            foreach (var p in all.EnumerateObject())
                values[p.Name] = p.Value.ValueKind == JsonValueKind.Number ? new Vector4(p.Value.GetSingle())
                    : new ComponentReader(all).Vector(p.Name, Vector3.Zero) is var v ? new Vector4(v, 1) : default;
        return Item(j, (s, l) => new EffectItem(s, l, (int)Math.Max(0, c.Float("burst", 0)), c.Text("event", ""), values));
    }

    private static TweenItem Tween(JsonElement j)
    {
        var c = new ComponentReader(j);
        return Item(j, (s, l) => new TweenItem(s, l, c.Text("ease", "InOutQuad"), TweenPoint.Read(c.Json("from")), TweenPoint.Read(c.Json("to")), c.Text("toObject", ""), c.Bool("relative", false)));
    }

    private static Key KeyOf(JsonElement j)
    {
        var c = new ComponentReader(j);
        var value = c.Json("value") is { ValueKind: JsonValueKind.Number } n ? new Vector3(n.GetSingle(), 0, 0) : c.Vector("value", Vector3.Zero);
        return new Key(c.Float("time", 0), value, c.Text("ease", "Smooth"));
    }

    private static Signal SignalOf(JsonElement j)
    {
        var c = new ComponentReader(j);
        return new Signal(c.Float("time", 0), c.Text("target", ""), c.Text("method", ""), c.Text("argument", ""));
    }
}

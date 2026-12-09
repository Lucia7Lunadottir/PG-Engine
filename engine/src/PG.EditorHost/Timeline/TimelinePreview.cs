using System.Numerics;
using System.Text.Json;
using PG.Core;
using PG.Core.Animation;
using PG.Core.Timeline;
using PG.Rendering;
using PG.Rendering.Animation;
using PG.Rendering.Assets;
using Stride.Engine;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Окно Timeline в редакторе: показать сцену в эту секунду, не запуская игру. Видны позы (со смешиванием), любые поля, Tween и
/// включение объектов. Звук, частицы, субтитры и сигналы — только в игре. Закрыли окно — всё возвращается как было в сцене.
/// </summary>
public sealed class TimelinePreview(SceneView view, AssetLibrary assets, FieldAnimation fields)
{
    private readonly HashSet<string> touched = [];
    private readonly List<(AnimationItem Item, float Weight)> now = [];
    private readonly Dictionary<string, (Clip Clip, Vector3[] Value)> keyed = [];

    /// <summary>{"timeline": {…}, "director": "id", "time": 1.5}; без timeline — вернуть всё.</summary>
    public void Show(JsonElement message)
    {
        var c = new ComponentReader(message);
        if (c.Json("timeline") is not { ValueKind: JsonValueKind.Object } json)
        {
            Restore();
            return;
        }
        var timeline = TimelineFile.Read(json);
        string director = c.Text("director", "");
        float time = Math.Clamp(c.Float("time", 0), 0, timeline.Length);
        foreach (var track in timeline.Tracks.Where(t => !t.Muted))
        {
            string id = track.Target.Length > 0 ? track.Target : director;
            if (id.Length == 0 || view.Find(id) is not { } entity) continue;
            touched.Add(id);
            switch (track)
            {
                case AnimationTrack a: Pose(id, entity, a, time); break;
                case PropertyTrack p when p.Keys.Count > 0 && p.Field.Contains('.'): Field(id, p, time); break;
                case TweenTrack t: Tween(id, entity, t, time); break;
                case ActivationTrack v: entity.EnableAll(v.Items.Any(i => time >= i.Start && time < i.End), true); break;
            }
        }
    }

    private void Pose(string id, Stride.Engine.Entity entity, AnimationTrack track, float time)
    {
        TimelineMath.Active(track.Items, time, now);
        var layer = new MixLayer();
        foreach (var (item, weight) in now)
            if (assets.Clip(item.Clip) is { } clip) layer.Clips.Add((clip, TimelineMath.LocalTime(item, time, clip.Length) / Math.Max(1e-4f, clip.Length), weight));
        if (layer.Clips.Count == 0) return;
        if (entity.Get<BatchedModel>() is { } model)
        {
            var bones = new Matrix4x4[model.Pose.Bank.Bones];
            model.Pose.Bank.Rig.Mix([layer], bones);
            model.Pose.ShowMixed(bones);
        }
        var (top, part, _) = layer.Clips.MaxBy(c => c.Weight);
        fields.Apply(id, top, part);
        int frame = (int)MathF.Round(part * (top.Frames - 1));
        if (top.Own.Positions is { } p) entity.Transform.Position = p[frame].ToStride();
        if (top.Own.Rotations is { } r) entity.Transform.Rotation = r[frame].ToStride();
        if (top.Own.Scales is { } s) entity.Transform.Scale = s[frame].ToStride();
    }

    private void Field(string id, PropertyTrack track, float time)
    {
        if (!keyed.TryGetValue(track.Field, out var made))
        {
            var value = new Vector3[1];
            keyed[track.Field] = made = (new Clip(track.Field, 1, false, []) { Fields = new Dictionary<string, Vector3[]> { [track.Field] = value } }, value);
        }
        made.Value[0] = TimelineMath.Sample(track.Keys, time);
        fields.Apply(id, made.Clip, 0);
    }

    private void Tween(string id, Stride.Engine.Entity entity, TweenTrack track, float time)
    {
        if (!view.Records.All.TryGetValue(id, out var record) || !record.Components.TryGetValue("Transform", out var json)) return;
        var start = PG.Core.Transform.Read(new ComponentReader(json));
        var t = start;
        foreach (var item in track.Items.Where(i => i.Start <= time))
        {
            float k = time >= item.End ? 1 : TimelineMath.Progress(item, time);
            var to = item.To;
            Vector3 Pos(Vector3 was) => to?.Position is { } p ? item.Relative ? was + p : p : was;
            Vector3 Size(Vector3 was) => to?.Scale is { } s ? item.Relative ? was * s : s : was;
            Quaternion Turn(Quaternion was) => to?.Rotation is { } r ? item.Relative ? was * Quaternion.Euler(r) : Quaternion.Euler(r) : was;
            var begin = item.From is { } f ? t with { Position = f.Position ?? t.Position, Scale = f.Scale ?? t.Scale, Rotation = f.Rotation is { } fr ? Quaternion.Euler(fr) : t.Rotation } : t;
            t = begin with { Position = Vector3.Lerp(begin.Position, Pos(begin.Position), k), Scale = Vector3.Lerp(begin.Scale, Size(begin.Scale), k), Rotation = Quaternion.Slerp(begin.Rotation, Turn(begin.Rotation), k) };
        }
        (entity.Transform.Position, entity.Transform.Rotation, entity.Transform.Scale) = (t.Position.ToStride(), t.Rotation.ToStride(), t.Scale.ToStride());
    }

    /// <summary>Вернуть объекты такими, какие они в сцене.</summary>
    public void Restore()
    {
        foreach (var id in touched)
        {
            if (view.Find(id) is { } entity)
            {
                entity.EnableAll(true, true);
                if (entity.Get<BatchedModel>() is { } model) model.Pose.Show(0);
            }
            fields.Restore(id);
            view.PlaceBack(id);
        }
        touched.Clear();
    }
}

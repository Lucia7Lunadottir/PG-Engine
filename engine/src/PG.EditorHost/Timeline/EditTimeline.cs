using System.Text.Json;
using PG.Core;
using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Окно Timeline в редакторе: та же сцена (один мир для «Сцены» и Game), те же проигрыватели дорожек, что в игре.
/// Время задаёт окно: бегунок или «играть». Звук — через звук редактора; сигналы не вызываются, код игры в редакторе не идёт.
/// Закрыли окно — объекты возвращаются такими, какими они в сцене.
/// </summary>
/// <remarks>touch — объект впервые попал под Timeline (запомнить, каким он был); restore — вернуть его.</remarks>
public sealed class EditTimeline(World world, IReadOnlyList<ITrackPlayer> players, Action<string> touch, Action<string> restore)
{
    private TimelineFile? shown;
    private string director = "";
    private float last;
    private readonly HashSet<string> touched = [];
    private readonly HashSet<string> now = [];

    /// <summary>{"timeline": {…}, "director": "id", "time": 1.5, "playing": true}; без timeline — вернуть сцену.</summary>
    public void Show(JsonElement message)
    {
        var c = new ComponentReader(message);
        if (c.Json("timeline") is not { ValueKind: JsonValueKind.Object } json)
        {
            Restore();
            return;
        }
        var timeline = TimelineFile.Read(json);
        director = c.Text("director", "");
        float time = Math.Clamp(c.Float("time", 0), 0, timeline.Length - 1e-4f);
        bool playing = c.Bool("playing", false);
        if (time < last || !playing) last = time;           // назад и перемотка бегунком — без сигналов и щелчков
        now.Clear();
        var frame = new TrackFrame("edit", time, last, playing, 0, Target);
        foreach (var track in timeline.Tracks)
        {
            if (track.Muted || track is SignalTrack || players.FirstOrDefault(p => p.Fits(track)) is not { } player)
                continue;
            if (now.Add(Target(track)) && !touched.Contains(Target(track)) && Target(track).Length > 0)
                touch(Target(track));
            if (track is SubTimelineTrack sub && player is SubTimelineTrackPlayer nested)       // вложенный Timeline двигает и свои объекты
                foreach (var id in nested.Targets(sub, time, Target(track)))
                    if (now.Add(id) && !touched.Contains(id)) touch(id);
            player.Play(track, frame);
        }
        Forget(shown, timeline);
        foreach (var id in touched.Where(id => !now.Contains(id)).ToList()) Put(id);
        touched.UnionWith(now);
        world.ApplySwitches();
        (shown, last) = (timeline, time);
    }

    private string Target(TimelineTrack track) => track.Target.Length > 0 ? track.Target : director;

    /// <summary>Дорожки, которых больше нет: отпустить то, что они держали.</summary>
    private void Forget(TimelineFile? before, TimelineFile after)
    {
        foreach (var track in before?.Tracks ?? [])
            if (!after.Tracks.Any(t => t.Id == track.Id && t.GetType() == track.GetType() && !t.Muted))
                players.FirstOrDefault(p => p.Fits(track))?.Stop(track, "edit", Target(track));
    }

    private void Put(string id)
    {
        touched.Remove(id);
        if (id.Length > 0) restore(id);
    }

    public void Restore()
    {
        Forget(shown, TimelineFile.Empty);
        foreach (var id in touched.ToList()) Put(id);
        world.ApplySwitches();
        (shown, last) = (null, 0);
    }
}

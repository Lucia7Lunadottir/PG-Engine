using System.Collections.Concurrent;
using System.Text.Json;
using PG.Core;
using PG.Core.Timeline;
using PG.Rendering;
using PG.Rendering.Assets;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Все Director идущей игры: время, команды из кода (self.Director.Play()), раздача кадра дорожкам.
/// Wrap: None (по умолчанию) — в конце останавливается и всё отпускает, Hold — стоит на последнем кадре, Loop — по кругу.
/// </summary>
public sealed class PlayTimelines : ITimelineControl
{
    private const float Edge = 1e-4f;          // «последний кадр»: кусок, кончающийся ровно в конце, ещё виден

    private sealed class Director(string id, TimelineFile timeline, ComponentReader settings)
    {
        public readonly string Id = id;
        public TimelineFile Timeline = timeline;
        public readonly string Wrap = settings.Text("Wrap", "None");
        public readonly Dictionary<string, string> Bindings = ReadBindings(settings.Json("Bindings"));
        public float Time, Previous, Speed = settings.Float("Speed", 1);
        public bool Playing, Started, AutoPlay = settings.Bool("PlayOnAwake", true);
        public EntityRecord? Record;
    }

    private readonly World world;
    private readonly SceneView view;
    private readonly AssetLibrary assets;
    private readonly IReadOnlyList<ITrackPlayer> players;
    private readonly Dictionary<string, Director> directors = [];
    private readonly Dictionary<string, TimelineFile> files = [];
    private readonly ConcurrentQueue<(string Id, string Command, float Value, string Text)> asked = new();
    private readonly ConcurrentDictionary<string, (float Time, float Length, bool Playing)> told = new();

    public PlayTimelines(World world, SceneView view, AssetLibrary assets, IReadOnlyList<ITrackPlayer> players)
    {
        (this.world, this.view, this.assets, this.players) = (world, view, assets, players);
        world.Timelines = this;
    }

    // --- для кода игры (из любого потока) -----------------------------------------------------------
    public void Play(string id) => asked.Enqueue((id, "play", 0, ""));
    public void Pause(string id) => asked.Enqueue((id, "pause", 0, ""));
    public void Stop(string id) => asked.Enqueue((id, "stop", 0, ""));
    public void Seek(string id, float seconds) => asked.Enqueue((id, "seek", seconds, ""));
    public void SetSpeed(string id, float speed) => asked.Enqueue((id, "speed", speed, ""));
    public void Use(string id, string timeline) => asked.Enqueue((id, "use", 0, timeline));
    public float TimeOf(string id) => told.TryGetValue(id, out var t) ? t.Time : 0;
    public float LengthOf(string id) => told.TryGetValue(id, out var t) ? t.Length : 0;
    public bool IsPlaying(string id) => told.TryGetValue(id, out var t) && t.Playing;

    // --- раз в кадр ---------------------------------------------------------------------------------
    public void Step(float delta)
    {
        Follow();
        while (asked.TryDequeue(out var a))
            if (directors.TryGetValue(a.Id, out var d))
            {
                if (a.Command == "use")
                    Swap(d, a.Text);
                else
                    Obey(d, a.Command, a.Value);
            }
        foreach (var d in directors.Values)
        {
            if (d.AutoPlay && !d.Started) Obey(d, "play", 0);
            d.AutoPlay = false;
            if (d.Started) Advance(d, delta);
            told[d.Id] = (d.Time, d.Timeline.Length, d.Playing);
        }
    }

    private void Obey(Director d, string command, float value)
    {
        switch (command)
        {
            case "play":
                if (!d.Playing && d.Time >= d.Timeline.Length - Edge) d.Time = d.Previous = 0;
                (d.Playing, d.Started) = (true, true);
                break;
            case "pause": d.Playing = false; break;
            case "stop": Release(d); break;
            case "seek":
                d.Time = d.Previous = Math.Clamp(value, 0, d.Timeline.Length);
                d.Started = true;
                break;
            case "speed": d.Speed = value; break;
        }
    }

    private void Advance(Director d, float delta)
    {
        float length = d.Timeline.Length;
        d.Previous = d.Time;
        if (d.Playing) d.Time += delta * d.Speed;
        if (d.Wrap == "Loop" && length > 0 && (d.Time >= length || d.Time < 0))
        {
            Evaluate(d, length - Edge, d.Previous, d.Playing);          // сигналы до конца круга
            d.Time = ((d.Time % length) + length) % length;
            d.Previous = 0;
        }
        else if (d.Time >= length && d.Wrap == "None")
        {
            Evaluate(d, length - Edge, d.Previous, d.Playing);
            Release(d);
            return;
        }
        d.Time = Math.Clamp(d.Time, 0, length);
        Evaluate(d, Math.Min(d.Time, length - Edge), Math.Min(d.Previous, length - Edge), d.Playing);
    }

    private void Evaluate(Director d, float time, float previous, bool playing)
    {
        var frame = new TrackFrame(d.Id, time, previous, playing, 0, track => Target(d, track));
        foreach (var track in d.Timeline.Tracks)
            if (!track.Muted && players.FirstOrDefault(p => p.Fits(track)) is { } player)
                player.Play(track, frame);
    }

    /// <summary>Другой Timeline: прежний отпустить (позы, звук, субтитры), новый — с нуля. Нет файла — пустой.</summary>
    private void Swap(Director d, string timeline)
    {
        Release(d);
        d.Timeline = Load(timeline);
        d.AutoPlay = false;
    }

    /// <summary>Остановить: вернуть позы, спрятать субтитры, заглушить звук.</summary>
    private void Release(Director d)
    {
        foreach (var track in d.Timeline.Tracks)
            players.FirstOrDefault(p => p.Fits(track))?.Stop(track, d.Id, Target(d, track));
        (d.Playing, d.Started, d.Time, d.Previous) = (false, false, 0, 0);
    }

    /// <summary>Кто стоит за дорожкой: подмена из Bindings, иначе объект дорожки, иначе сам Director.</summary>
    private static string Target(Director d, TimelineTrack track) =>
        d.Bindings.TryGetValue(track.Id, out var bound) && bound.Length > 0 ? bound : track.Target.Length > 0 ? track.Target : d.Id;

    private static Dictionary<string, string> ReadBindings(JsonElement json) =>
        json.ValueKind == JsonValueKind.Object ? json.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!) : [];

    // --- какие Director есть в сцене ----------------------------------------------------------------
    private void Follow()
    {
        var wanted = view.Records.With("Director").Where(r => view.Records.IsActive(r.Key)).ToDictionary(r => r.Key, r => r.Value);
        foreach (var (id, d) in directors.ToList())
            if (!wanted.TryGetValue(id, out var record) || !ReferenceEquals(record, d.Record))
            {
                Release(d);
                directors.Remove(id);
                told.TryRemove(id, out _);
            }
        foreach (var (id, record) in wanted)
        {
            if (directors.ContainsKey(id)) continue;
            var c = new ComponentReader(record.Components["Director"]);
            directors[id] = new Director(id, Load(c.Text("Timeline", "")), c) { Record = record };
        }
    }

    private TimelineFile Load(string name)
    {
        if (name.Length == 0) return TimelineFile.Empty;
        if (files.TryGetValue(name, out var known)) return known;
        var project = new ProjectFiles();
        if (assets.Folder is { } home) project.Open(home);
        try
        {
            return files[name] = project.Find(name) is { } path ? TimelineFile.Read(GameFiles.ReadAllText(path)) : TimelineFile.Empty;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return TimelineFile.Empty;
        }
    }

    /// <summary>Файлы проекта поменялись: перечитать.</summary>
    public void Forget() => files.Clear();
}

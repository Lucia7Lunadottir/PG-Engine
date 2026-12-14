using PG.Core.Timeline;

namespace PG.EditorHost.Timeline;

/// <summary>
/// Вложенные Timeline (её 14.12: «другие Timeline нельзя положить из других Director»): пока идёт клип дорожки, внутри
/// проигрывается другой Timeline — его файл или тот, что стоит в Director объекта дорожки. Время вложенного — от начала клипа.
/// <para>
/// Дорожки вложенного Timeline играют те же проигрыватели, что и обычные. Их объект: подмена из Director объекта дорожки
/// (Bindings), иначе объект самой вложенной дорожки, иначе объект этой дорожки. Вложенный может вкладывать ещё — до Deepest раз.
/// </para>
/// </summary>
public sealed class SubTimelineTrackPlayer(TimelineLibrary library, Func<IReadOnlyList<ITrackPlayer>> players) : TrackPlayer<SubTimelineTrack>
{
    /// <summary>Сколько раз Timeline может вложить Timeline: дальше — скорее всего круг (A вкладывает B, B вкладывает A).</summary>
    public const int Deepest = 4;

    private const float Edge = 1e-4f;          // «последний кадр» вложенного: клип длиннее него держит конец

    private sealed record Running(TimelineFile File, string Host, IReadOnlyDictionary<string, string> Bindings);

    private readonly Dictionary<string, Running> running = [];

    protected override void Play(SubTimelineTrack track, in TrackFrame frame)
    {
        string key = KeyOf(frame.Director, track);
        string host = frame.Target(track);
        float outer = frame.Time;                   // frame приходит по ссылке (in): в лямбду его не взять
        var item = track.Items.LastOrDefault(i => outer >= i.Start && outer < i.End);
        if (item is null || Depth(key) > Deepest)
        {
            Release(key);
            return;
        }
        var now = Source(item, host);
        if (running.TryGetValue(key, out var was) && !ReferenceEquals(was.File, now.File)) Release(key);       // начался клип с другим Timeline
        running[key] = now;
        float time = Local(item, frame.Time, now.File);
        float previous = Math.Min(time, Local(item, Math.Max(frame.Previous, item.Start), now.File));
        var inner = new TrackFrame(key, time, previous, frame.Playing, frame.Delta, nested => TargetOf(nested, now));
        foreach (var nested in now.File.Tracks)
            if (!nested.Muted && players().FirstOrDefault(p => p.Fits(nested)) is { } player)
                player.Play(nested, inner);
    }

    protected override void Stop(SubTimelineTrack track, string director, string target) => Release(KeyOf(director, track));

    /// <summary>Объекты, которые вложенные Timeline этой дорожки двигают в эту секунду: окну Timeline — чтобы потом вернуть их на место.</summary>
    public IEnumerable<string> Targets(SubTimelineTrack track, float time, string host)
    {
        var item = track.Items.LastOrDefault(i => time >= i.Start && time < i.End);
        if (item is null) return [];
        var now = Source(item, host);
        return now.File.Tracks.Where(nested => !nested.Muted).Select(nested => TargetOf(nested, now)).Where(id => id.Length > 0).Distinct();
    }

    /// <summary>Какой Timeline играет клип: его файл, а если файла нет — Timeline из Director объекта дорожки.</summary>
    private Running Source(SubTimelineItem item, string host)
    {
        var director = library.DirectorOf(host);
        var file = item.Timeline.Length > 0 ? library.Load(item.Timeline) : director?.Timeline ?? TimelineFile.Empty;
        return new Running(file, host, director?.Bindings ?? []);
    }

    private static float Local(SubTimelineItem item, float time, TimelineFile file) =>
        Math.Clamp(time - item.Start + item.Offset, 0, Math.Max(0, file.Length - Edge));

    private static string TargetOf(TimelineTrack nested, Running now) =>
        now.Bindings.TryGetValue(nested.Id, out var bound) && bound.Length > 0 ? bound : nested.Target.Length > 0 ? nested.Target : now.Host;

    /// <summary>Клип кончился или дорожку остановили: вложенные дорожки отпускают то, что держали (позы, звук, субтитры).</summary>
    private void Release(string key)
    {
        if (!running.Remove(key, out var was)) return;
        foreach (var nested in was.File.Tracks)
            players().FirstOrDefault(p => p.Fits(nested))?.Stop(nested, key, TargetOf(nested, was));
    }

    /// <summary>Сколько раз вложено: ключ растёт на «/дорожка» с каждым уровнем.</summary>
    private static int Depth(string key) => key.Count(c => c == '/');
}

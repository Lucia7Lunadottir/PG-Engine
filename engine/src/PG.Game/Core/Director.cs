using System.Collections.Concurrent;

namespace PG;

/// <summary>Timeline идущей игры. Мир о том, как он устроен, ничего не знает.</summary>
public interface ITimelineControl
{
    void Play(string id);
    void Pause(string id);
    void Stop(string id);
    void Seek(string id, float seconds);
    void SetSpeed(string id, float speed);
    float TimeOf(string id);
    float LengthOf(string id);
    bool IsPlaying(string id);

    /// <summary>Сменить Timeline у Director: файл проекта .pgtimeline; прежний отпускается, время — с нуля.</summary>
    void Use(string id, string timeline);
}

/// <summary>
/// Компонент Director объекта, как PlayableDirector: <c>self.Director.Play();</c>, <c>cutscene.Director.Time = 3;</c>.
/// Звать можно из любой системы: команды применятся в этом же кадре.
/// </summary>
public sealed class DirectorLink
{
    private static readonly ConcurrentDictionary<string, DirectorLink> known = new();
    private readonly string id;

    private DirectorLink(string id) => this.id = id;

    internal static DirectorLink Of(ObjectLink owner) => known.GetOrAdd(owner.Id, id => new DirectorLink(id));

    private static ITimelineControl? Control => World.Current?.Timelines;

    /// <summary>Играть: с начала, если Timeline стоял, или дальше, если был на паузе.</summary>
    public void Play() => Control?.Play(id);

    /// <summary>
    /// Поставить другой Timeline и играть его с начала: <c>self.Director.Play(Intro);</c>, где
    /// <c>public TimelineLink Intro;</c> — поле скрипта с выбранным файлом. Файл не выбран — играет свой Timeline.
    /// </summary>
    public void Play(TimelineLink timeline)
    {
        if (timeline.Exists)
            Control?.Use(id, timeline.Path);
        Control?.Play(id);
    }

    public void Pause() => Control?.Pause(id);

    /// <summary>Остановить и вернуть в начало.</summary>
    public void Stop() => Control?.Stop(id);

    /// <summary>Где сейчас, в секундах; записать — перемотать.</summary>
    public float Time
    {
        get => Control?.TimeOf(id) ?? 0;
        set => Control?.Seek(id, value);
    }

    /// <summary>Длина Timeline, в секундах.</summary>
    public float Length => Control?.LengthOf(id) ?? 0;

    public bool IsPlaying => Control?.IsPlaying(id) ?? false;

    /// <summary>1 — обычно, 2 — вдвое быстрее, отрицательная — назад.</summary>
    public float Speed { set => Control?.SetSpeed(id, value); }
}
